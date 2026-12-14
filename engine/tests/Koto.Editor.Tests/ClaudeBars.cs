using System.Text.Json;
using System.Text.Json.Nodes;
using Koto.Editor.Claude;
using Koto.Editor.Mcp;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Koto.Editor.Tests;

/// <summary>
/// The Claude panel: it reads Claude Code's stream-json into a transcript people can follow, sends messages in the
/// shape Claude Code reads, starts Claude Code with the editor's tools allowed and its permission prompts routed to
/// the panel, and a prompt waits for the person's Allow or Deny. Claude Code itself is not needed: its side of the
/// stream is canned here, and the approval goes through the real MCP server.
/// </summary>
public class ClaudeBars
{
    private static readonly string[] Turn =
    [
        """{"type":"system","subtype":"init","session_id":"s-1","model":"claude-opus-5-5","tools":["mcp__koto__entity_create"]}""",
        """{"type":"assistant","message":{"role":"assistant","content":[{"type":"text","text":"Adding a crate."},{"type":"tool_use","id":"t1","name":"mcp__koto__entity_create","input":{"name":"Crate"}}]}}""",
        """{"type":"user","message":{"role":"user","content":[{"type":"tool_result","tool_use_id":"t1","content":[{"type":"text","text":"{\"id\":\"abc\"}"}]}]}}""",
        """{"type":"user","message":{"role":"user","content":[{"type":"tool_result","tool_use_id":"t2","content":"no such entity","is_error":true}]}}""",
        """{"type":"result","subtype":"success","is_error":false,"duration_ms":2500,"total_cost_usd":0.0123,"result":"Adding a crate."}""",
        "not json at all",
    ];

    [Fact]
    public void StreamJsonBecomesATranscript()
    {
        using var s = new ClaudeSession { Resolve = w => w == "entity_create" ? "entity.create" : null };
        foreach (string line in Turn)
        {
            s.Feed(line);
        }

        IReadOnlyList<ClaudeItem> items = s.Items;
        Assert.Equal(
            [ClaudeItemKind.System, ClaudeItemKind.Assistant, ClaudeItemKind.ToolUse, ClaudeItemKind.ToolResult, ClaudeItemKind.ToolResult, ClaudeItemKind.System, ClaudeItemKind.System],
            items.Select(static i => i.Kind));
        Assert.Equal("s-1", s.SessionId);
        Assert.Equal("claude-opus-5-5", s.Model);
        Assert.Equal("koto entity.create", items[2].Text);
        Assert.Contains("\"Crate\"", items[2].Detail);
        Assert.Equal("{\"id\":\"abc\"}", items[3].Text);
        Assert.False(items[3].IsError);
        Assert.True(items[4].IsError);
        Assert.Equal("Done in 2.5 s", items[5].Text);
        Assert.Equal(0.0123, s.CostUsd, 6);
        Assert.Equal("not json at all", items[6].Text);
        Assert.False(s.Busy);
    }

    [Fact]
    public void ToolNamesReadAsDottedNames()
    {
        Assert.Equal("koto view.camera.set", ClaudeSession.ToolName("mcp__koto__view_camera_set", w => w == "view_camera_set" ? "view.camera.set" : null));
        Assert.Equal("koto entity.set", ClaudeSession.ToolName("mcp__koto__entity_set"));
        Assert.Equal("Bash", ClaudeSession.ToolName("Bash"));
    }

    [Fact]
    public void MessagesGoOutAsStreamJsonAndRepliesComeBack()
    {
        var sent = new StringWriter();
        using var s = new ClaudeSession();
        var done = new ManualResetEventSlim();
        s.Changed += () =>
        {
            if (!s.Running)
            {
                done.Set();
            }
        };
        s.Attach(new StringReader(string.Join('\n', Turn)), sent);
        Assert.True(done.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
        Assert.Contains(s.Items, static i => i.Text == "Adding a crate.");

        // Running went false when the canned stream ended, so sending now is refused rather than lost
        Assert.Throws<InvalidOperationException>(() => s.Send("hello"));

        using var live = new ClaudeSession();
        var blocked = new BlockingReader();
        live.Attach(blocked, sent);
        live.Send("Build a tower of three crates.");
        Assert.True(live.Busy);
        JsonNode msg = JsonNode.Parse(sent.ToString().Trim())!;
        Assert.Equal("user", (string?)msg["type"]);
        Assert.Equal("Build a tower of three crates.", (string?)msg["message"]!["content"]![0]!["text"]);
        Assert.Equal(ClaudeItemKind.User, live.Items[^1].Kind);
        blocked.End();
    }

    [Fact]
    public void ClaudeCodeStartsWithTheEditorsToolsAndPromptsInThePanel()
    {
        List<string> a = ClaudeSession.Arguments("mcp.json", approvals: true);
        Assert.Equal(["-p", "--input-format", "stream-json", "--output-format", "stream-json"], a[..5]);
        Assert.Equal("mcp.json", a[a.IndexOf("--mcp-config") + 1]);
        Assert.Equal("mcp__koto,Read,Grep,Glob", a[a.IndexOf("--allowedTools") + 1]);
        Assert.Equal("mcp__koto__claude_approve", a[a.IndexOf("--permission-prompt-tool") + 1]);
        Assert.DoesNotContain("--permission-prompt-tool", ClaudeSession.Arguments("mcp.json", approvals: false));
    }

    [Fact]
    public async Task PermissionPromptsWaitForThePerson()
    {
        using var project = new TestProject();
        using var editor = project.Open();
        var broker = new ApprovalBroker();
        broker.Asked += ask => Task.Run(() => broker.Decide(ask.Id, (string?)ask.Input["command"] == "dotnet build"));
        await using var host = new McpHost(editor, broker);
        await host.StartHttpAsync(port: 0);
        await using McpClient client = await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = host.Endpoint!,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + host.Token },
        }), cancellationToken: TestContext.Current.CancellationToken);

        async Task<JsonNode> Ask(string command)
        {
            CallToolResult r = await client.CallToolAsync(McpHost.ApproveTool, new Dictionary<string, object?>
            {
                ["tool_name"] = "Bash",
                ["input"] = JsonSerializer.SerializeToElement(new { command }),
                ["tool_use_id"] = "t9",
            }, cancellationToken: TestContext.Current.CancellationToken);
            return JsonNode.Parse(r.Content.OfType<TextContentBlock>().First().Text)!;
        }

        JsonNode yes = await Ask("dotnet build");
        Assert.Equal("allow", (string?)yes["behavior"]);
        Assert.Equal("dotnet build", (string?)yes["updatedInput"]!["command"]);
        JsonNode no = await Ask("rm -rf /");
        Assert.Equal("deny", (string?)no["behavior"]);
        Assert.False(string.IsNullOrEmpty((string?)no["message"]));
        Assert.Empty(broker.Pending);
    }

    /// <summary>A stream that stays open until ended, like Claude Code waiting for input.</summary>
    private sealed class BlockingReader : TextReader
    {
        private readonly ManualResetEventSlim ended = new();

        public void End() => ended.Set();

        public override string? ReadLine()
        {
            ended.Wait();
            return null;
        }
    }
}
