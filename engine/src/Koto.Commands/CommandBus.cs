namespace Koto.Commands;

/// <summary>What happened to a command, as written to the journal.</summary>
public enum JournalKind
{
    /// <summary>The command ran for the first time.</summary>
    Do,

    /// <summary>The command was undone.</summary>
    Undo,

    /// <summary>The command ran again after an undo.</summary>
    Redo,
}

/// <summary>One line of the journal.</summary>
/// <param name="Sequence">Position in the journal, from 1.</param>
/// <param name="Kind">Do, undo or redo.</param>
/// <param name="Name">The command's tool name.</param>
/// <param name="Description">The command's line for people.</param>
/// <param name="Author">Who asked for it: <c>user</c> for the editor's own UI, <c>claude</c> for an MCP tool call,
/// or a script's name.</param>
public readonly record struct JournalEntry(long Sequence, JournalKind Kind, string Name, string Description, string Author = CommandBus.User);

/// <summary>
/// Runs commands and keeps the undo and redo stacks and an append-only journal. Single-threaded: the editor calls it
/// from its main thread, and the MCP server queues tool calls onto that thread.
/// </summary>
public sealed class CommandBus
{
    /// <summary>The author of changes made in the editor's own UI.</summary>
    public const string User = "user";

    private readonly List<(ICommand Command, string Author)> _undo = [];
    private readonly List<(ICommand Command, string Author)> _redo = [];
    private readonly List<JournalEntry> _journal = [];

    /// <summary>Raised after a command is done, undone or redone.</summary>
    public event Action<JournalEntry>? Changed;

    /// <summary>True when there is a command to undo.</summary>
    public bool CanUndo => _undo.Count > 0;

    /// <summary>True when there is a command to redo.</summary>
    public bool CanRedo => _redo.Count > 0;

    /// <summary>The command <see cref="Undo"/> would revert, or null.</summary>
    public ICommand? NextUndo => _undo.Count > 0 ? _undo[^1].Command : null;

    /// <summary>The command <see cref="Redo"/> would apply, or null.</summary>
    public ICommand? NextRedo => _redo.Count > 0 ? _redo[^1].Command : null;

    /// <summary>Who made the command <see cref="Undo"/> would revert, or null.</summary>
    public string? NextUndoAuthor => _undo.Count > 0 ? _undo[^1].Author : null;

    /// <summary>Every do, undo and redo since the bus was made, oldest first.</summary>
    public IReadOnlyList<JournalEntry> Journal => _journal;

    /// <summary>
    /// Runs a command and puts it on the undo stack. A new command clears the redo stack. If the command throws,
    /// nothing is recorded and the exception reaches the caller.
    /// </summary>
    /// <param name="command">The command.</param>
    /// <param name="author">Who asked for it (see <see cref="JournalEntry.Author"/>).</param>
    public void Execute(ICommand command, string author = User)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(author);
        command.Do();
        _undo.Add((command, author));
        _redo.Clear();
        Record(JournalKind.Do, command, author);
    }

    /// <summary>
    /// Forgets the undo and redo stacks, keeping the journal: the editor calls it when another scene is opened, since
    /// the old scene's commands no longer apply.
    /// </summary>
    public void ClearHistory()
    {
        _undo.Clear();
        _redo.Clear();
    }

    /// <summary>Reverts the last command. Returns false when there is nothing to undo.</summary>
    public bool Undo()
    {
        if (_undo.Count == 0)
        {
            return false;
        }

        var top = _undo[^1];
        top.Command.Undo();
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(top);
        Record(JournalKind.Undo, top.Command, top.Author);
        return true;
    }

    /// <summary>Applies the last undone command again. Returns false when there is nothing to redo.</summary>
    public bool Redo()
    {
        if (_redo.Count == 0)
        {
            return false;
        }

        var top = _redo[^1];
        top.Command.Do();
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(top);
        Record(JournalKind.Redo, top.Command, top.Author);
        return true;
    }

    private void Record(JournalKind kind, ICommand command, string author)
    {
        var entry = new JournalEntry(_journal.Count + 1, kind, command.Name, command.Description, author);
        _journal.Add(entry);
        Changed?.Invoke(entry);
    }
}
