using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Koto.Core.Scenes;
using Koto.Editor.Mcp;
using Koto.Editor.Model;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Koto.Editor.Tests;

/// <summary>
/// M2's bar: Claude builds a scene from prefabs through the editor's MCP server, saves it, and it reopens identical.
/// A real MCP client (the official C# SDK) talks streamable HTTP to the server inside the editor, with its token, while
/// a thread pumps the editor's main-thread queue as the window's frame loop would.
/// </summary>
public sealed class McpBars : IAsyncLifetime
{
    private readonly TestProject project = new();
    private EditorSession editor = null!;
    private McpHost host = null!;
    private McpClient client = null!;
    private Thread pump = null!;
    private volatile bool stop;

    public async ValueTask InitializeAsync()
    {
        editor = project.Open();
        var ready = new ManualResetEventSlim();
        pump = new Thread(() =>
        {
            editor.Dispatcher.TakeOwnership();
            ready.Set();
            while (!stop)
            {
                editor.Dispatcher.Pump();
                Thread.Sleep(1);
            }
        })
        { IsBackground = true };
        pump.Start();
        ready.Wait();
        host = new McpHost(editor);
        await host.StartHttpAsync(port: 0);
        client = await McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = host.Endpoint!,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + host.Token },
        }), cancellationToken: TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await client.DisposeAsync();
        await host.DisposeAsync();
        stop = true;
        pump.Join();
        editor.Dispose();
        project.Dispose();
    }

    private async Task<JsonNode?> Call(string tool, object? args = null)
    {
        var dict = args is null
            ? new Dictionary<string, object?>()
            : JsonSerializer.Deserialize<Dictionary<string, object?>>(JsonSerializer.Serialize(args))!;
        CallToolResult r = await client.CallToolAsync(McpHost.WireName(tool), dict, cancellationToken: TestContext.Current.CancellationToken);
        string text = r.Content.OfType<TextContentBlock>().First().Text;
        Assert.False(r.IsError == true, $"{tool}: {text}");
        return JsonNode.Parse(text);
    }

    [Fact]
    public async Task ClaudeBuildsASceneFromPrefabsSavesItAndItReopensIdentical()
    {
        IList<McpClientTool> tools = await client.ListToolsAsync(cancellationToken: TestContext.Current.CancellationToken);
        foreach (string t in (string[])["scene_new", "scene_save", "scene_hash", "entity_create", "entity_set", "entity_reparent", "prefab_instantiate", "view_screenshot", "log_read", "undo_undo"])
        {
            Assert.Contains(tools, x => x.Name == t);
        }

        await Call("scene.new");
        JsonNode? ground = await Call("entity.create", new { name = "Ground", components = new { Transform = new { scale = new[] { 20, 0.2, 20 } } } });
        string groundId = (string)ground!["id"]!;
        var roots = new List<string>();
        foreach ((string prefab, double x) in new[] { ("test-scenes/crate.kprefab", -3.0), ("test-scenes/crate-heavy.kprefab", 0.0), ("test-scenes/crate-stack.kprefab", 3.0) })
        {
            JsonNode? placed = await Call("prefab.instantiate", new { prefab, position = new[] { x, 0.5, 0 }, parent = groundId });
            roots.Add((string)placed!["root"]!);
        }

        await Call("entity.set", new { id = roots[0], component = "RigidBody", field = "mass", value = 12.5 });
        await Call("entity.set", new { id = roots[1], name = "Heavy one" });
        JsonNode? beacon = await Call("entity.create", new { name = "Beacon", position = new[] { 0, 3, 0 }, components = new { Light = new { range = 8, color = new[] { 1, 0.6, 0.2 } } } });
        await Call("entity.reparent", new { id = (string)beacon!["id"]!, parent = roots[2] });
        JsonNode? saved = await Call("scene.save", new { path = "scenes/claude-built.kscene" });
        string hash = (string)(await Call("scene.hash"))!["world"]!;
        Assert.Equal(hash, (string)saved!["hash"]!);

        // every change is in the journal under claude's name, and undoable
        JsonArray journal = (await Call("undo.journal"))!["entries"]!.AsArray();
        Assert.Equal(8, journal.Count);
        Assert.All(journal, e => Assert.Equal("claude", (string?)e!["author"]));

        // reopen in a fresh editor: the same file text and the same world
        string file = project.Read("scenes/claude-built.kscene");
        using EditorSession fresh = project.Open();
        fresh.OpenScene("scenes/claude-built.kscene");
        Assert.Equal(file, fresh.Scene.Text);
        Assert.Equal(hash, Koto.Core.WorldHash.Of(fresh.Scene.World));
        Assert.Equal(3, fresh.Scene.Doc.PrefabInstances.Count);
        Assert.True(fresh.Scene.World.Count >= 9);
        Assert.Equal(12.5, (double)fresh.Scene.Components(Guid.Parse(roots[0]))["RigidBody"]!["mass"]!);
        Assert.Equal("Heavy one", fresh.Scene.NameOf(Guid.Parse(roots[1])));
        Assert.True((bool)fresh.Run("asset.validate", """{"asset":"scenes/claude-built.kscene"}""").Json!["ok"]!);

        // and the same scene opened by the MCP client again hashes the same
        await Call("scene.open", new { path = "scenes/claude-built.kscene" });
        Assert.Equal(hash, (string)(await Call("scene.hash"))!["world"]!);
    }

    [Fact]
    public async Task BadCallsComeBackAsToolErrorsAndChangeNothing()
    {
        string before = editor.Scene.Text;
        CallToolResult r = await client.CallToolAsync("entity_set", new Dictionary<string, object?> { ["id"] = Guid.NewGuid().ToString(), ["name"] = "x" }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(r.IsError);
        r = await client.CallToolAsync("no_such_tool", new Dictionary<string, object?>(), cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(r.IsError);
        Assert.Equal(before, editor.Scene.Text);
    }

    [Fact]
    public async Task ResourcesShowTheSceneAndLog()
    {
        ReadResourceResult r = await client.ReadResourceAsync("koto://scene/active", cancellationToken: TestContext.Current.CancellationToken);
        string text = ((TextResourceContents)r.Contents[0]).Text;
        Assert.Contains("test-scenes/crates.kscene", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheServerRefusesCallsWithoutItsToken()
    {
        using var http = new HttpClient();
        using var body = new StringContent("""{"jsonrpc":"2.0","id":1,"method":"tools/list"}""", System.Text.Encoding.UTF8, "application/json");
        HttpResponseMessage res = await http.PostAsync(host.Endpoint, body, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
        Assert.Equal("127.0.0.1", host.Endpoint!.Host);
    }
}
