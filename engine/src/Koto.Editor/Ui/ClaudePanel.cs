using System.Numerics;
using Hexa.NET.ImGui;
using Koto.Editor.Claude;
using Koto.Editor.Mcp;
using Koto.Editor.Model;

namespace Koto.Editor.Ui;

/// <summary>
/// The Claude panel's state: Claude Code as a child process (with the person's own sign-in), the editor's MCP server
/// in its config, and permission prompts answered here. The editor works fully without it.
/// </summary>
/// <param name="editor">The editor.</param>
/// <param name="approvals">Where permission prompts arrive.</param>
public sealed class ClaudePanel(EditorSession editor, ApprovalBroker approvals) : IDisposable
{
    private string? configFile;

    /// <summary>Where permission prompts arrive.</summary>
    public ApprovalBroker Approvals { get; } = approvals;

    /// <summary>The running session, or null.</summary>
    public ClaudeSession? Session { get; private set; }

    /// <summary>The MCP server Claude Code is pointed at.</summary>
    public McpHost? Mcp { get; set; }

    /// <summary>What the person is typing.</summary>
    public string Input = "";

    /// <summary>Where Claude Code is, or null when it is not installed.</summary>
    public string? ClaudePath { get; } = ClaudeSession.FindClaude();

    /// <summary>Start Claude Code in the project folder.</summary>
    public void Start()
    {
        if (ClaudePath is null || Mcp?.Endpoint is null)
        {
            throw new InvalidOperationException(ClaudePath is null ? "Claude Code is not installed" : "the MCP server is not running");
        }

        // one per session: each session's Claude talks to its own MCP server
        configFile = Path.Combine(Path.GetTempPath(), $"koto-mcp-{Environment.ProcessId}-{Mcp.Endpoint.Port}.json");
        File.WriteAllText(configFile, Mcp.McpConfig());
        Session?.Dispose();
        Session = new ClaudeSession { Resolve = wire => editor.Tools.All.FirstOrDefault(t => McpHost.WireName(t.Name) == wire)?.Name };
        Session.Start(ClaudePath, editor.Project.Root, ClaudeSession.Arguments(configFile, true), new Dictionary<string, string> { ["KOTO_MCP_TOKEN"] = Mcp.Token });
        editor.Log.Info("claude", "Claude Code started");
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Session?.Dispose();
        if (configFile is not null && File.Exists(configFile))
        {
            File.Delete(configFile);
        }
    }
}

public sealed partial class EditorUi
{
    private int claudeSeen;

    private void ClaudeView()
    {
        ClaudePanel c = Claude!;
        bool open = Open[ClaudeWindow];
        if (ImGui.Begin(ClaudeWindow, ref open))
        {
            ClaudeSession? s = c.Session;
            if (s is null || !s.Running)
            {
                ImGui.TextWrapped("Claude Code runs here with your own Claude sign-in, and drives this editor through its MCP server: every change it makes is in History and undoes like yours.");
                if (c.ClaudePath is null)
                {
                    Colored(Theme.Warning, "Claude Code is not installed (or not on PATH). Run KotoSetup again with Claude Code ticked, or set KOTO_CLAUDE to its path.");
                }
                else if (c.Mcp?.Endpoint is null)
                {
                    Colored(Theme.Warning, "The MCP server is off; start the editor with --mcp http (the default).");
                }
                else if (ImGui.Button("Start Claude"))
                {
                    try
                    {
                        c.Start();
                    }
                    catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
                    {
                        ed.Log.Error("claude", e.Message);
                    }
                }

                if (c.ClaudePath is string path)
                {
                    ImGui.SameLine();
                    if (ImGui.Button("Sign in..."))
                    {
                        try
                        {
                            ClaudeSession.SignIn(path);
                        }
                        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
                        {
                            ed.Log.Error("claude", e.Message);
                        }
                    }

                    if (ImGui.IsItemHovered())
                    {
                        ImGui.SetTooltip("Sign in to Claude Code with your own Claude account (once per PC): it opens your browser.");
                    }
                }

                Colored(Theme.Muted, c.Mcp?.Endpoint is Uri u ? $"MCP server: {u}" : "MCP server: off");
            }

            if (s is not null)
            {
                Transcript(s);
                Approvals(c);
                Composer(c, s);
            }
        }

        ImGui.End();
        Open[ClaudeWindow] = open;
    }

    private void Transcript(ClaudeSession s)
    {
        float composer = ImGui.GetFrameHeightWithSpacing() * 4.5f;
        ImGui.BeginChild("transcript", new Vector2(0, -composer), ImGuiChildFlags.Borders, ImGuiWindowFlags.None);
        IReadOnlyList<ClaudeItem> items = s.Items;
        for (int i = 0; i < items.Count; i++)
        {
            ClaudeItem it = items[i];
            ImGui.PushID(i);
            switch (it.Kind)
            {
                case ClaudeItemKind.User:
                    Colored(Theme.Muted, "You");
                    ImGui.TextWrapped(it.Text);
                    break;
                case ClaudeItemKind.Assistant:
                    Colored(Theme.Claude, "Claude");
                    ImGui.TextWrapped(it.Text);
                    break;
                case ClaudeItemKind.Thinking:
                    Colored(Theme.Muted, "thinking...");
                    break;
                case ClaudeItemKind.ToolUse:
                    ImGui.PushStyleColor(ImGuiCol.Text, Theme.Claude);
                    bool show = ImGui.TreeNodeEx($"> {it.Text}", ImGuiTreeNodeFlags.None);
                    ImGui.PopStyleColor();
                    if (show)
                    {
                        Colored(Theme.Muted, it.Detail ?? "");
                        ImGui.TreePop();
                    }

                    break;
                case ClaudeItemKind.ToolResult:
                    Colored(it.IsError ? Theme.Error : Theme.Muted, "  " + it.Text);
                    break;
                case ClaudeItemKind.Error:
                    Colored(Theme.Error, it.Text);
                    break;
                default:
                    Colored(Theme.Muted, it.Text);
                    break;
            }

            ImGui.PopID();
        }

        if (items.Count != claudeSeen)
        {
            claudeSeen = items.Count;
            ImGui.SetScrollHereY(1f);
        }

        ImGui.EndChild();
    }

    private void Approvals(ClaudePanel c)
    {
        foreach (Approval a in c.Approvals.Pending)
        {
            ImGui.PushID(a.Id);
            Colored(Theme.Warning, $"Claude wants to use {a.Tool}:");
            string input = a.Input.ToJsonString();
            Colored(Theme.Muted, input.Length > 300 ? input[..297] + "..." : input);
            if (ImGui.Button("Allow"))
            {
                c.Approvals.Decide(a.Id, true);
            }

            ImGui.SameLine();
            if (ImGui.Button("Deny"))
            {
                c.Approvals.Decide(a.Id, false);
            }

            ImGui.PopID();
        }
    }

    private void Composer(ClaudePanel c, ClaudeSession s)
    {
        ImGui.BeginDisabled(!s.Running);
        bool send = ImGui.InputTextMultiline("##ask", ref c.Input, 4000, new Vector2(-1, ImGui.GetFrameHeight() * 2.6f), ImGuiInputTextFlags.CtrlEnterForNewLine | ImGuiInputTextFlags.EnterReturnsTrue);
        if ((ImGui.Button(s.Busy ? "Working..." : "Send") || send) && !s.Busy && c.Input.Trim().Length > 0)
        {
            s.Send(c.Input.Trim());
            c.Input = "";
        }

        ImGui.EndDisabled();
        ImGui.SameLine();
        if (s.Running && ImGui.Button("Stop"))
        {
            s.Stop();
        }

        ImGui.SameLine();
        Colored(Theme.Muted, $"{s.Model ?? ""}{(s.CostUsd > 0 ? $"  ${s.CostUsd:0.00}" : "")}");
    }
}
