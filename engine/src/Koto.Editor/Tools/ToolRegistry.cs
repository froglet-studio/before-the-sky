using System.Text.Json;
using System.Text.Json.Nodes;
using Koto.Commands;
using Koto.Editor.Model;

namespace Koto.Editor.Tools;

/// <summary>What a tool does to the editor.</summary>
public enum ToolKind
{
    /// <summary>Changes the scene or project files through the command bus: undoable and journaled.</summary>
    Command,

    /// <summary>Reads only.</summary>
    Query,

    /// <summary>Changes editor state that is not a scene edit: opening or saving a scene, undo itself, the camera, the log.</summary>
    Action,
}

/// <summary>What a tool call hands back: JSON, and a PNG for screenshots.</summary>
/// <param name="Json">The result, or null.</param>
/// <param name="Png">An image, or null.</param>
public sealed record ToolOutput(JsonNode? Json, byte[]? Png = null);

/// <summary>A tool: its name, its line, its arguments' JSON Schema, and what it runs.</summary>
/// <param name="Name">The tool name, <c>area.verb</c>.</param>
/// <param name="Summary">One line, for the MCP tool list and TOOLS.md.</param>
/// <param name="Schema">The arguments' JSON Schema.</param>
/// <param name="Kind">Command, query or action.</param>
/// <param name="Run">Runs it with its arguments, as an author.</param>
public sealed record ToolInfo(string Name, string Summary, JsonObject Schema, ToolKind Kind, Func<Args, string, ToolOutput> Run);

/// <summary>A tool call that cannot run: bad arguments, or a state that does not allow it. Nothing changed.</summary>
/// <param name="message">What is wrong, for the caller to fix.</param>
public sealed class ToolException(string message) : Exception(message);

/// <summary>
/// Every tool the editor offers. Commands are registered in the <see cref="CommandRegistry"/> too and run on the
/// <see cref="CommandBus"/>; queries and actions run directly. The MCP server lists exactly these.
/// </summary>
public sealed class ToolRegistry
{
    private readonly EditorSession editor;
    private readonly Dictionary<string, ToolInfo> tools = new(StringComparer.Ordinal);

    internal ToolRegistry(EditorSession editor) => this.editor = editor;

    /// <summary>Every tool, sorted by name.</summary>
    public IReadOnlyList<ToolInfo> All => [.. tools.Values.OrderBy(static t => t.Name, StringComparer.Ordinal)];

    /// <summary>The tool with this name, or null.</summary>
    /// <param name="name">The tool name.</param>
    public ToolInfo? Find(string name) => tools.GetValueOrDefault(name);

    /// <summary>Add a command: the bus runs it, so it is undoable and journaled.</summary>
    /// <param name="name">The tool name.</param>
    /// <param name="summary">One line.</param>
    /// <param name="schema">Its arguments' schema.</param>
    /// <param name="make">Builds the edit from the arguments: a description and the change.</param>
    public void Command(string name, string summary, JsonObject schema, Func<Args, (string Description, Func<EditContext, JsonNode?> Change)> make)
    {
        editor.Commands.Register(name, summary, json =>
        {
            (string description, Func<EditContext, JsonNode?> change) = make(new Args(name, json, schema));
            return new EditCommand(editor, name, description, change);
        });
        Add(new ToolInfo(name, summary, schema, ToolKind.Command, (args, author) =>
        {
            ICommand c = editor.Commands.Create(name, args.Json);
            editor.Bus.Execute(c, author);
            editor.FixSelection();
            return new ToolOutput((c as ICommandResult)?.Result);
        }));
    }

    /// <summary>Add a query or an action.</summary>
    /// <param name="name">The tool name.</param>
    /// <param name="summary">One line.</param>
    /// <param name="schema">Its arguments' schema.</param>
    /// <param name="kind">Query or action.</param>
    /// <param name="run">Runs it.</param>
    public void Add(string name, string summary, JsonObject schema, ToolKind kind, Func<Args, ToolOutput> run) =>
        Add(new ToolInfo(name, summary, schema, kind, (a, _) => run(a)));

    /// <summary>Add a query or an action that needs to know who asks.</summary>
    /// <param name="name">The tool name.</param>
    /// <param name="summary">One line.</param>
    /// <param name="schema">Its arguments' schema.</param>
    /// <param name="kind">Query or action.</param>
    /// <param name="run">Runs it with its arguments, as an author.</param>
    public void Add(string name, string summary, JsonObject schema, ToolKind kind, Func<Args, string, ToolOutput> run) =>
        Add(new ToolInfo(name, summary, schema, kind, run));

    private void Add(ToolInfo t)
    {
        if (!tools.TryAdd(t.Name, t))
        {
            throw new InvalidOperationException($"the tool '{t.Name}' is already registered");
        }
    }

    /// <summary>Call a tool. Bad arguments and refused states throw <see cref="ToolException"/> with nothing changed.</summary>
    /// <param name="name">The tool name.</param>
    /// <param name="args">Its arguments: a JSON object.</param>
    /// <param name="author">Who asks: <c>user</c>, <c>claude</c>...</param>
    public ToolOutput Call(string name, JsonElement args, string author = CommandBus.User)
    {
        ToolInfo t = Find(name) ?? throw new ToolException($"no tool '{name}'");
        if (editor.Play.Active && (t.Kind == ToolKind.Command || name is "undo.undo" or "undo.redo" or "scene.new" or "scene.open"))
        {
            // the scene is what Stop goes back to; play.set pokes the running copy and play.keep saves a value on Stop
            throw new ToolException($"{name}: stop play first (play.stop); while playing, change the running copy with play.set and keep values with play.keep");
        }

        if (args.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            args = JsonDocument.Parse("{}").RootElement;
        }

        try
        {
            return t.Run(new Args(name, args, t.Schema), author);
        }
        catch (Exception e) when (e is KeyNotFoundException or FormatException or ArgumentException or InvalidOperationException or IOException or JsonException or UnauthorizedAccessException)
        {
            throw new ToolException(e.Message);
        }
    }
}
