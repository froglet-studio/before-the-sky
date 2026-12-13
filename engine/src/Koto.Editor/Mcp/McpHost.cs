using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Koto.Editor.Claude;
using Koto.Editor.Model;
using Koto.Editor.Tools;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Koto.Editor.Mcp;

/// <summary>
/// The MCP server inside the editor. It lists every editor tool and runs each call on the editor's main thread, as
/// author <c>claude</c>, through the same command bus as a mouse click. Streamable HTTP on 127.0.0.1 with a bearer
/// token (the default, port 47800), or stdio for headless runs.
/// </summary>
/// <remarks>
/// MCP allows dots in tool names but Claude's API does not (letters, digits, <c>_</c> and <c>-</c> only), so on the
/// wire <c>entity.set</c> is <c>entity_set</c>. Everything else (journal, docs, the editor's own calls) uses the dotted
/// name.
/// </remarks>
public sealed class McpHost : IAsyncDisposable
{
    /// <summary>The default port.</summary>
    public const int DefaultPort = 47800;

    /// <summary>The author MCP calls are journaled under.</summary>
    public const string Author = "claude";

    /// <summary>The wire name of the Claude panel's permission tool.</summary>
    public const string ApproveTool = "claude_approve";

    private readonly EditorSession editor;
    private WebApplication? app;

    /// <summary>Make the server for an editor.</summary>
    /// <param name="editor">The editor.</param>
    /// <param name="approvals">Where permission prompts go (the Claude panel), or null.</param>
    public McpHost(EditorSession editor, ApprovalBroker? approvals = null)
    {
        this.editor = editor;
        Approvals = approvals;
    }

    /// <summary>Where permission prompts from Claude Code go, or null when no panel takes them.</summary>
    public ApprovalBroker? Approvals { get; }

    /// <summary>The HTTP endpoint once started, like <c>http://127.0.0.1:47800/mcp</c>.</summary>
    public Uri? Endpoint { get; private set; }

    /// <summary>The bearer token HTTP clients must send.</summary>
    public string Token { get; private set; } = "";

    /// <summary>A tool's name on the MCP wire.</summary>
    /// <param name="tool">The dotted name.</param>
    public static string WireName(string tool) => tool.Replace('.', '_');

    /// <summary>Serve over HTTP on 127.0.0.1.</summary>
    /// <param name="port">The port; 0 picks a free one.</param>
    /// <param name="token">The bearer token, or null to make one.</param>
    public async Task StartHttpAsync(int port = DefaultPort, string? token = null)
    {
        Token = token ?? Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        WebApplicationBuilder b = WebApplication.CreateSlimBuilder();
        b.Logging.ClearProviders();
        b.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, port));
        b.Services.AddMcpServer(Configure).WithHttpTransport();
        app = b.Build();
        string expected = "Bearer " + Token;
        app.Use(async (HttpContext ctx, RequestDelegate next) =>
        {
            if (!CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(ctx.Request.Headers.Authorization.ToString()), System.Text.Encoding.UTF8.GetBytes(expected)))
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            await next(ctx);
        });
        app.MapMcp("/mcp");
        await app.StartAsync();
        var addr = app.Urls.Select(static u => new Uri(u)).First();
        Endpoint = new Uri($"http://127.0.0.1:{addr.Port}/mcp");
        editor.Log.Info("mcp", $"MCP server on {Endpoint}");
    }

    /// <summary>Serve over stdin and stdout until they close (for <c>KotoEditor --headless --mcp stdio</c>).</summary>
    /// <param name="cancel">Stops the server.</param>
    public async Task RunStdioAsync(CancellationToken cancel)
    {
        HostApplicationBuilder b = Host.CreateEmptyApplicationBuilder(null);
        b.Services.AddMcpServer(Configure).WithStdioServerTransport();
        using IHost host = b.Build();
        await host.RunAsync(cancel);
    }

    /// <summary>The <c>.mcp.json</c> text that points Claude Code at this server.</summary>
    public string McpConfig() => Project.Text(new JsonObject
    {
        ["mcpServers"] = new JsonObject
        {
            ["koto"] = new JsonObject
            {
                ["type"] = "http",
                ["url"] = Endpoint?.ToString() ?? $"http://127.0.0.1:{DefaultPort}/mcp",
                ["headers"] = new JsonObject { ["Authorization"] = "Bearer ${KOTO_MCP_TOKEN}" },
            },
        },
    });

    /// <summary>The tools as MCP lists them.</summary>
    public IList<Tool> ListTools()
    {
        var list = editor.Tools.All.Select(t => new Tool
        {
            Name = WireName(t.Name),
            Title = t.Name,
            Description = $"{t.Summary} ({Kind(t.Kind)})",
            InputSchema = JsonSerializer.SerializeToElement(t.Schema),
            Annotations = new ToolAnnotations { ReadOnlyHint = t.Kind == ToolKind.Query, DestructiveHint = t.Kind == ToolKind.Command ? false : null },
        }).ToList();
        if (Approvals is not null)
        {
            list.Add(new Tool
            {
                Name = ApproveTool,
                Title = "claude.approve",
                Description = "Permission prompts from Claude Code in the editor's Claude panel: the person allows or denies in the panel.",
                InputSchema = JsonSerializer.SerializeToElement(S.Obj(["tool_name"], ("tool_name", S.Str("The tool Claude wants to use")), ("input", S.AnyObj("Its input")), ("tool_use_id", S.Str("The tool use")))),
            });
        }

        return list;
    }

    /// <summary>Run a call as MCP would: on the main thread, as <c>claude</c>; failures come back as tool errors.</summary>
    /// <param name="wireName">The tool's wire name.</param>
    /// <param name="args">Its arguments.</param>
    /// <param name="cancel">Cancels the wait for a permission answer.</param>
    public async Task<CallToolResult> CallAsync(string wireName, IDictionary<string, JsonElement>? args, CancellationToken cancel = default)
    {
        JsonElement json = JsonSerializer.SerializeToElement(args ?? new Dictionary<string, JsonElement>());
        if (wireName == ApproveTool && Approvals is not null)
        {
            JsonObject answer = await Approvals.RequestAsync(json, cancel);
            return Text(answer.ToJsonString(), false);
        }

        ToolInfo? tool = editor.Tools.All.FirstOrDefault(t => WireName(t.Name) == wireName);
        if (tool is null)
        {
            return Text($"no tool '{wireName}'", true);
        }

        try
        {
            ToolOutput output = await editor.Dispatcher.InvokeAsync(() => editor.Tools.Call(tool.Name, json, Author));
            var result = new CallToolResult { Content = [new TextContentBlock { Text = output.Json?.ToJsonString() ?? "{\"ok\":true}" }] };
            if (output.Png is not null)
            {
                result.Content.Add(ImageContentBlock.FromBytes(output.Png, "image/png"));
            }

            return result;
        }
        catch (ToolException e)
        {
            editor.Log.Warn("mcp", $"{tool.Name}: {e.Message}");
            return Text(e.Message, true);
        }
    }

    private static CallToolResult Text(string text, bool error) => new() { Content = [new TextContentBlock { Text = text }], IsError = error };

    private static string Kind(ToolKind k) => k switch
    {
        ToolKind.Command => "undoable command",
        ToolKind.Query => "read only",
        _ => "editor action",
    };

    private void Configure(McpServerOptions o)
    {
        o.ServerInfo = new Implementation { Name = "koto", Title = "Koto Engine editor", Version = typeof(McpHost).Assembly.GetName().Version?.ToString() ?? "0" };
        o.ServerInstructions = "You are driving the Koto Engine editor that a person is also using. Every change you make goes through the editor's command bus: it is undoable (undo.undo) and journaled under your name (undo.journal). " +
            "Start with project.info and scene.query. Entities and assets are named by GUID; prefabs by project path or GUID. Save scenes with scene.save when asked.";
        o.Capabilities = new ServerCapabilities { Tools = new ToolsCapability(), Resources = new ResourcesCapability() };
        o.Handlers = new McpServerHandlers
        {
            ListToolsHandler = (_, _) => ValueTask.FromResult(new ListToolsResult { Tools = ListTools() }),
            CallToolHandler = async (ctx, ct) => await CallAsync(ctx.Params!.Name, ctx.Params.Arguments, ct),
            ListResourcesHandler = (_, _) => ValueTask.FromResult(new ListResourcesResult
            {
                Resources =
                [
                    new Resource { Uri = "koto://scene/active", Name = "scene", Description = "The open scene's tree", MimeType = "application/json" },
                    new Resource { Uri = "koto://log/recent", Name = "log", Description = "The editor's last 200 log lines", MimeType = "application/json" },
                    new Resource { Uri = "koto://undo/journal", Name = "journal", Description = "The undo journal", MimeType = "application/json" },
                    new Resource { Uri = "koto://report/last", Name = "report", Description = "The newest session or crash report from the last build", MimeType = "application/json" },
                ],
            }),
            ReadResourceHandler = async (ctx, _) =>
            {
                string uri = ctx.Params!.Uri;
                (string tool, string args) = uri switch
                {
                    "koto://scene/active" => ("scene.query", "{}"),
                    "koto://log/recent" => ("log.read", "{\"last\":200}"),
                    "koto://undo/journal" => ("undo.journal", "{\"last\":200}"),
                    "koto://report/last" => ("report.last", "{}"),
                    _ => throw new ModelContextProtocol.McpException($"no resource {uri}"),
                };
                ToolOutput o = await editor.Dispatcher.InvokeAsync(() => editor.Run(tool, args, Author));
                return new ReadResourceResult { Contents = [new TextResourceContents { Uri = uri, MimeType = "application/json", Text = o.Json?.ToJsonString() ?? "null" }] };
            },
        };
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (app is not null)
        {
            await app.StopAsync();
            await app.DisposeAsync();
        }
    }
}
