using System.Text.Json;
using System.Text.RegularExpressions;

namespace Koto.Commands;

/// <summary>A command the registry knows: its tool name, its line for the tool list, and how to build it.</summary>
/// <param name="Name">Tool name, <c>area.verb</c>.</param>
/// <param name="Summary">One line for the MCP tool list and docs/koto/TOOLS.md.</param>
/// <param name="Create">Builds the command from the tool call's JSON arguments.</param>
public sealed record CommandInfo(string Name, string Summary, Func<JsonElement, ICommand> Create);

/// <summary>
/// Maps tool names to command factories. The MCP server (M2) lists these as its tools and turns each tool call into
/// a command run on the <see cref="CommandBus"/>, so Claude and the editor's own UI make changes the same way.
/// </summary>
public sealed partial class CommandRegistry
{
    private readonly Dictionary<string, CommandInfo> _commands = new(StringComparer.Ordinal);

    /// <summary>Every registered command, sorted by name.</summary>
    public IReadOnlyList<CommandInfo> All =>
        [.. _commands.Values.OrderBy(c => c.Name, StringComparer.Ordinal)];

    /// <summary>Adds a command. Names are <c>area.verb</c> in lower case, and each may be registered once.</summary>
    public void Register(string name, string summary, Func<JsonElement, ICommand> create)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        ArgumentNullException.ThrowIfNull(create);
        if (!ToolName().IsMatch(name))
        {
            throw new ArgumentException($"'{name}' is not a tool name; use area.verb in lower case, like entity.set.", nameof(name));
        }

        if (!_commands.TryAdd(name, new CommandInfo(name, summary, create)))
        {
            throw new InvalidOperationException($"The command '{name}' is already registered.");
        }
    }

    /// <summary>True when a command of this name is registered.</summary>
    public bool Contains(string name) => _commands.ContainsKey(name);

    /// <summary>Builds the named command from its JSON arguments.</summary>
    /// <exception cref="KeyNotFoundException">No command has that name.</exception>
    public ICommand Create(string name, JsonElement arguments)
    {
        if (!_commands.TryGetValue(name, out var info))
        {
            throw new KeyNotFoundException($"No command is registered as '{name}'.");
        }

        return info.Create(arguments);
    }

    [GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$")]
    private static partial Regex ToolName();
}
