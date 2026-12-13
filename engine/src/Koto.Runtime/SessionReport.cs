using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Koto.Runtime;

/// <summary>
/// A session report (<c>.kreport</c>, JSON, <c>engine/schemas/kreport.schema.json</c>): what ran, on what machine and
/// runtime, how far it got, and how it ended. Game.exe writes one on every exit and on a crash, beside a minidump,
/// so a tester's run can be debugged from home and Claude can read it.
/// </summary>
public sealed class SessionReport
{
    /// <summary>The format name and version.</summary>
    public const string Format = "koto.report/0";

    // readable reports: keep quotes, plus signs and non-ASCII as they are
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly List<string> log = [];
    private readonly Lock gate = new();

    /// <summary>The app: <c>Game</c>, <c>Server</c>, <c>KotoEditor</c>.</summary>
    public string App { get; set; } = "Game";

    /// <summary>The game's name.</summary>
    public string Project { get; set; } = "";

    /// <summary>The game's version.</summary>
    public string Version { get; set; } = "";

    /// <summary>The build's id (the pack's hash and the build time), or empty for an editor run.</summary>
    public string Build { get; set; } = "";

    /// <summary>When the session started (UTC).</summary>
    public DateTimeOffset Started { get; } = DateTimeOffset.UtcNow;

    /// <summary>The scene that ran.</summary>
    public string? Scene { get; set; }

    /// <summary>Ticks run.</summary>
    public long Ticks { get; set; }

    /// <summary>The state hash at the end.</summary>
    public string? Hash { get; set; }

    /// <summary>The most log lines a report keeps (the last ones).</summary>
    public int LogLimit { get; set; } = 200;

    /// <summary>Add a log line (the last <see cref="LogLimit"/> are kept).</summary>
    /// <param name="line">The line.</param>
    public void Log(string line)
    {
        lock (gate)
        {
            log.Add(line);
            if (log.Count > LogLimit)
            {
                log.RemoveRange(0, log.Count - LogLimit);
            }
        }
    }

    /// <summary>The report as JSON.</summary>
    /// <param name="outcome"><c>ok</c>, <c>error</c> (an exception was caught and the app exited) or <c>crash</c>.</param>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="error">The exception, if any.</param>
    /// <param name="minidump">The minidump written beside the report, or null.</param>
    public JsonObject ToJson(string outcome, int exitCode, Exception? error = null, string? minidump = null)
    {
        string[] lines;
        lock (gate)
        {
            lines = [.. log];
        }

        var o = new JsonObject
        {
            ["format"] = Format,
            ["app"] = App,
            ["project"] = Project,
            ["version"] = Version,
            ["build"] = Build,
            ["outcome"] = outcome,
            ["exitCode"] = exitCode,
            ["started"] = Started.ToString("O"),
            ["ended"] = DateTimeOffset.UtcNow.ToString("O"),
            ["machine"] = new JsonObject
            {
                ["os"] = RuntimeInformation.OSDescription,
                ["arch"] = RuntimeInformation.OSArchitecture.ToString(),
                ["cpus"] = Environment.ProcessorCount,
            },
            ["runtime"] = RuntimeFacts.Json(),
            ["scene"] = Scene,
            ["ticks"] = Ticks,
            ["hash"] = Hash,
            ["log"] = new JsonArray([.. lines.Select(static l => (JsonNode)l)]),
        };
        if (error is not null)
        {
            o["error"] = new JsonObject
            {
                ["type"] = error.GetType().FullName,
                ["message"] = error.Message,
                ["stack"] = error.ToString(),
            };
        }

        if (minidump is not null)
        {
            o["minidump"] = minidump;
        }

        return o;
    }

    /// <summary>Write the report to a file (folders made as needed).</summary>
    /// <param name="path">The <c>.kreport</c> file.</param>
    /// <param name="outcome">See <see cref="ToJson"/>.</param>
    /// <param name="exitCode">The exit code.</param>
    /// <param name="error">The exception, if any.</param>
    /// <param name="minidump">The minidump, or null.</param>
    public void Write(string path, string outcome, int exitCode, Exception? error = null, string? minidump = null)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, ToJson(outcome, exitCode, error, minidump).ToJsonString(Pretty) + "\n");
    }
}

/// <summary>What the process is running on: NativeAOT or the JIT, and whether a .NET install is on the machine.</summary>
public static class RuntimeFacts
{
    /// <summary>Whether this process was compiled ahead of time (NativeAOT): no JIT, no .NET runtime loaded.</summary>
    public static bool IsNativeAot => !RuntimeFeature.IsDynamicCodeSupported;

    /// <summary>
    /// The .NET installs this machine has, where a clean PC has none: <c>DOTNET_ROOT</c>, the standard install folders
    /// and any <c>dotnet</c> on the PATH. The clean-PC bar needs this list empty.
    /// </summary>
    public static IReadOnlyList<string> DotnetInstalls()
    {
        var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        string exe = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
        foreach (string var in (string[])["DOTNET_ROOT", "DOTNET_ROOT_X64", "DOTNET_ROOT(x86)"])
        {
            if (Environment.GetEnvironmentVariable(var) is { Length: > 0 } d && Directory.Exists(Path.Combine(d, "shared", "Microsoft.NETCore.App")))
            {
                found.Add(d);
            }
        }

        List<string> standard = [];
        if (OperatingSystem.IsWindows())
        {
            foreach (Environment.SpecialFolder f in (Environment.SpecialFolder[])[Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86])
            {
                standard.Add(Path.Combine(Environment.GetFolderPath(f), "dotnet"));
            }
        }
        else
        {
            standard.AddRange(["/usr/share/dotnet", "/usr/lib/dotnet", "/usr/local/share/dotnet", "/opt/dotnet"]);
        }

        foreach (string d in standard)
        {
            if (Directory.Exists(Path.Combine(d, "shared", "Microsoft.NETCore.App")))
            {
                found.Add(d);
            }
        }

        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                if (File.Exists(Path.Combine(dir, exe)))
                {
                    found.Add(dir);
                }
            }
            catch (ArgumentException)
            {
                // a malformed PATH entry
            }
        }

        return [.. found];
    }

    /// <summary>The facts as the report's <c>runtime</c> object.</summary>
    public static JsonObject Json() => new()
    {
        ["nativeAot"] = IsNativeAot,
        ["framework"] = RuntimeInformation.FrameworkDescription,
        ["dotnetInstalls"] = new JsonArray([.. DotnetInstalls().Select(static d => (JsonNode)d)]),
    };
}
