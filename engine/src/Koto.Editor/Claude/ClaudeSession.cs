using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Koto.Editor.Model;

namespace Koto.Editor.Claude;

/// <summary>What one line of the Claude panel's transcript is.</summary>
public enum ClaudeItemKind
{
    /// <summary>The person's message.</summary>
    User,

    /// <summary>Claude's text.</summary>
    Assistant,

    /// <summary>Claude's reasoning, when shown.</summary>
    Thinking,

    /// <summary>A tool Claude called.</summary>
    ToolUse,

    /// <summary>What the tool returned.</summary>
    ToolResult,

    /// <summary>Session news: started, model, the end of a turn.</summary>
    System,

    /// <summary>Something failed.</summary>
    Error,
}

/// <summary>One line of the transcript.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Text">The main text.</param>
/// <param name="Detail">More (a tool's input or output), or null.</param>
/// <param name="IsError">For tool results: whether the tool failed.</param>
public sealed record ClaudeItem(ClaudeItemKind Kind, string Text, string? Detail = null, bool IsError = false);

/// <summary>
/// The Claude panel's session: Claude Code started as a child process in the project folder, speaking stream-json
/// (<c>claude -p --input-format stream-json --output-format stream-json</c>), with the editor's MCP server in its
/// config. It uses the person's own Claude Code sign-in, so their Claude plan covers it; an API key in the environment
/// works too. Koto never sees or stores credentials.
/// </summary>
public sealed class ClaudeSession : IDisposable
{
    private readonly List<ClaudeItem> items = [];
    private readonly Lock gate = new();
    private Process? process;
    private TextWriter? input;

    /// <summary>The transcript so far.</summary>
    public IReadOnlyList<ClaudeItem> Items
    {
        get
        {
            lock (gate)
            {
                return [.. items];
            }
        }
    }

    /// <summary>Whether Claude Code is running.</summary>
    public bool Running { get; private set; }

    /// <summary>Whether Claude is working on a message (between a send and its result).</summary>
    public bool Busy { get; private set; }

    /// <summary>Claude Code's session id, once it has said.</summary>
    public string? SessionId { get; private set; }

    /// <summary>The model, once Claude Code has said.</summary>
    public string? Model { get; private set; }

    /// <summary>Total cost Claude Code reported for API-key use, in US dollars (0 on a Claude plan).</summary>
    public double CostUsd { get; private set; }

    /// <summary>Maps a tool's MCP wire name back to its dotted name (the editor sets it), or null.</summary>
    public Func<string, string?>? Resolve { get; set; }

    /// <summary>Raised when the transcript grows (on the reader's thread).</summary>
    public event Action? Changed;

    /// <summary>Find the <c>claude</c> command on PATH, or in KOTO_CLAUDE.</summary>
    /// <returns>The path, or null when Claude Code is not installed.</returns>
    public static string? FindClaude()
    {
        string? set = Environment.GetEnvironmentVariable("KOTO_CLAUDE");
        if (!string.IsNullOrEmpty(set))
        {
            return set;
        }

        string[] names = OperatingSystem.IsWindows() ? ["claude.exe", "claude.cmd"] : ["claude"];
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (string n in names)
            {
                string f = Path.Combine(dir, n);
                if (File.Exists(f))
                {
                    return f;
                }
            }
        }

        // the native installer's place (KotoSetup installs it there too): found even before a new PATH reaches us
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string native = Path.Combine(home, ".local", "bin", OperatingSystem.IsWindows() ? "claude.exe" : "claude");
        return File.Exists(native) ? native : null;
    }

    /// <summary>
    /// Open Claude Code's sign-in (<c>claude auth login</c>) in its own window: it opens the browser, and the window
    /// takes a pasted code if the browser shows one. Signing in once covers every later Claude session in the editor.
    /// </summary>
    /// <param name="claude">The command (from <see cref="FindClaude"/>).</param>
    public static void SignIn(string claude)
    {
        var psi = new ProcessStartInfo { UseShellExecute = true };
        if (claude.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase))
        {
            psi.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
            psi.Arguments = $"/c \"\"{claude}\" auth login\"";
        }
        else
        {
            psi.FileName = claude;
            psi.Arguments = "auth login";
        }

        using Process? p = Process.Start(psi);
    }

    /// <summary>The arguments the panel starts Claude Code with.</summary>
    /// <param name="mcpConfig">The MCP config file.</param>
    /// <param name="approvals">Whether permission prompts go to the panel.</param>
    public static List<string> Arguments(string mcpConfig, bool approvals)
    {
        List<string> a = ["-p", "--input-format", "stream-json", "--output-format", "stream-json", "--verbose", "--mcp-config", mcpConfig, "--allowedTools", "mcp__koto,Read,Grep,Glob"];
        if (approvals)
        {
            a.AddRange(["--permission-prompt-tool", "mcp__koto__" + Mcp.McpHost.ApproveTool]);
        }

        return a;
    }

    /// <summary>Start Claude Code.</summary>
    /// <param name="claude">The command (from <see cref="FindClaude"/>).</param>
    /// <param name="folder">The project folder it works in.</param>
    /// <param name="args">Its arguments (from <see cref="Arguments"/>).</param>
    /// <param name="env">Extra environment (the MCP token).</param>
    public void Start(string claude, string folder, IEnumerable<string> args, IReadOnlyDictionary<string, string> env)
    {
        var psi = new ProcessStartInfo
        {
            FileName = claude,
            WorkingDirectory = folder,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        if (claude.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase))
        {
            psi.FileName = Environment.GetEnvironmentVariable("ComSpec") ?? "cmd.exe";
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add(claude);
        }

        foreach (string a in args)
        {
            psi.ArgumentList.Add(a);
        }

        foreach ((string k, string v) in env)
        {
            psi.Environment[k] = v;
        }

        process = Process.Start(psi) ?? throw new InvalidOperationException($"could not start {claude}");
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) =>
        {
            Running = false;
            Busy = false;
            Add(new ClaudeItem(ClaudeItemKind.System, $"Claude Code stopped (exit code {process.ExitCode})"));
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
            {
                Add(new ClaudeItem(ClaudeItemKind.Error, e.Data));
            }
        };
        process.BeginErrorReadLine();
        Attach(process.StandardOutput, process.StandardInput);
        Add(new ClaudeItem(ClaudeItemKind.System, "Claude Code started in " + folder));
    }

    /// <summary>Talk to a stream-json peer over these streams (Claude Code's stdout and stdin, or a test's).</summary>
    /// <param name="output">What Claude Code writes.</param>
    /// <param name="send">Where messages for it go.</param>
    public void Attach(TextReader output, TextWriter send)
    {
        input = send;
        Running = true;
        var reader = new Thread(() =>
        {
            try
            {
                while (output.ReadLine() is string line)
                {
                    Feed(line);
                }
            }
            catch (IOException)
            {
            }

            Running = false;
            Busy = false;
            Changed?.Invoke();
        })
        { IsBackground = true, Name = "claude stream-json" };
        reader.Start();
    }

    /// <summary>Send the person's message.</summary>
    /// <param name="text">The message.</param>
    public void Send(string text)
    {
        if (input is null || !Running)
        {
            throw new InvalidOperationException("Claude Code is not running");
        }

        var msg = new JsonObject
        {
            ["type"] = "user",
            ["message"] = new JsonObject
            {
                ["role"] = "user",
                ["content"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = text }),
            },
        };
        Add(new ClaudeItem(ClaudeItemKind.User, text));
        Busy = true;
        input.WriteLine(msg.ToJsonString());
        input.Flush();
    }

    /// <summary>Read one stream-json line into the transcript. Lines that do not parse are shown as they are.</summary>
    /// <param name="line">The line.</param>
    public void Feed(string line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        JsonNode? n;
        try
        {
            n = JsonNode.Parse(line);
        }
        catch (JsonException)
        {
            Add(new ClaudeItem(ClaudeItemKind.System, line));
            return;
        }

        foreach (ClaudeItem item in Parse(n))
        {
            Add(item);
        }
    }

    private IEnumerable<ClaudeItem> Parse(JsonNode? n)
    {
        string? type = (string?)n?["type"];
        switch (type)
        {
            case "system" when (string?)n!["subtype"] == "init":
                SessionId = (string?)n["session_id"];
                Model = (string?)n["model"];
                yield return new ClaudeItem(ClaudeItemKind.System, $"Session started ({Model ?? "model unknown"})");
                break;
            case "assistant":
                foreach (JsonNode? c in n!["message"]?["content"] as JsonArray ?? [])
                {
                    switch ((string?)c?["type"])
                    {
                        case "text":
                            yield return new ClaudeItem(ClaudeItemKind.Assistant, (string?)c!["text"] ?? "");
                            break;
                        case "thinking":
                            yield return new ClaudeItem(ClaudeItemKind.Thinking, (string?)c!["thinking"] ?? "");
                            break;
                        case "tool_use":
                            yield return new ClaudeItem(ClaudeItemKind.ToolUse, ToolName((string?)c!["name"] ?? "?", Resolve), c["input"]?.ToJsonString(Indented));
                            break;
                    }
                }

                break;
            case "user":
                foreach (JsonNode? c in n!["message"]?["content"] as JsonArray ?? [])
                {
                    if ((string?)c?["type"] == "tool_result")
                    {
                        string text = c!["content"] switch
                        {
                            JsonValue v => (string?)v ?? "",
                            JsonArray a => string.Join("\n", a.Select(static x => (string?)x?["text"] ?? (x?["type"] is JsonNode t ? $"[{t}]" : ""))),
                            _ => "",
                        };
                        bool err = c["is_error"] is JsonValue e && e.TryGetValue(out bool b) && b;
                        yield return new ClaudeItem(ClaudeItemKind.ToolResult, Short(text), text, err);
                    }
                }

                break;
            case "result":
                Busy = false;
                if (n!["total_cost_usd"] is JsonValue cost && cost.TryGetValue(out double usd))
                {
                    CostUsd = usd;
                }

                bool failed = n["is_error"] is JsonValue ie && ie.TryGetValue(out bool fb) && fb;
                double secs = n["duration_ms"] is JsonValue d && d.TryGetValue(out double ms) ? ms / 1000 : 0;
                yield return new ClaudeItem(failed ? ClaudeItemKind.Error : ClaudeItemKind.System,
                    failed ? $"Turn failed: {(string?)n["result"] ?? (string?)n["subtype"]}" : $"Done in {secs:0.0} s");
                break;
        }
    }

    /// <summary>A tool name as people read it: <c>mcp__koto__entity_set</c> becomes <c>koto entity.set</c>.</summary>
    /// <param name="name">The name Claude Code used.</param>
    /// <param name="resolve">Maps a wire name to the dotted name, or null.</param>
    public static string ToolName(string name, Func<string, string?>? resolve = null)
    {
        if (name.StartsWith("mcp__koto__", StringComparison.Ordinal))
        {
            string wire = name["mcp__koto__".Length..];
            if (resolve?.Invoke(wire) is string dotted)
            {
                return "koto " + dotted;
            }

            int us = wire.IndexOf('_');
            return "koto " + (us < 0 ? wire : wire[..us] + "." + wire[(us + 1)..].Replace('_', '.'));
        }

        return name;
    }

    private static string Short(string s) => s.Length <= 160 ? s : s[..157] + "...";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private void Add(ClaudeItem item)
    {
        lock (gate)
        {
            items.Add(item);
        }

        Changed?.Invoke();
    }

    /// <summary>Stop Claude Code.</summary>
    public void Stop()
    {
        try
        {
            input?.Close();
            if (process is { HasExited: false })
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
        }

        Running = false;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Stop();
        process?.Dispose();
    }
}
