namespace Koto.Commands;

/// <summary>
/// One undoable change to a scene, prefab, asset or setting. Every change the editor, a script or Claude makes goes
/// through a command, so it can be undone, written to the journal and called as an MCP tool of the same name.
/// </summary>
public interface ICommand
{
    /// <summary>
    /// The command's tool name, <c>area.verb</c>, such as <c>entity.set</c>. It is the MCP tool's name too.
    /// </summary>
    string Name { get; }

    /// <summary>A short line for people, shown in the undo menu and the journal.</summary>
    string Description { get; }

    /// <summary>Applies the change. If it throws, it must leave everything as it found it.</summary>
    void Do();

    /// <summary>Reverts exactly what <see cref="Do"/> applied.</summary>
    void Undo();
}

/// <summary>
/// A command that hands something back once done, such as the GUID of the entity it made. The MCP server returns it
/// as the tool call's result.
/// </summary>
public interface ICommandResult
{
    /// <summary>The result of the last <see cref="ICommand.Do"/>, as JSON, or null.</summary>
    System.Text.Json.Nodes.JsonNode? Result { get; }
}
