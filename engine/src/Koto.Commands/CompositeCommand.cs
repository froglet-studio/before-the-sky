namespace Koto.Commands;

/// <summary>
/// Several commands that do and undo as one step, such as "create entity, then set its transform". If one child
/// fails, the children already done are undone in reverse order before the exception goes on.
/// </summary>
public sealed class CompositeCommand : ICommand
{
    private readonly ICommand[] _children;

    /// <summary>Makes a group under one name and description.</summary>
    public CompositeCommand(string name, string description, IEnumerable<ICommand> children)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(children);
        Name = name;
        Description = description;
        _children = [.. children];
        if (_children.Length == 0)
        {
            throw new ArgumentException("A composite command needs at least one child.", nameof(children));
        }
    }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public string Description { get; }

    /// <summary>The children, in the order they are done.</summary>
    public IReadOnlyList<ICommand> Children => _children;

    /// <inheritdoc />
    public void Do()
    {
        var done = 0;
        try
        {
            for (; done < _children.Length; done++)
            {
                _children[done].Do();
            }
        }
        catch
        {
            for (var i = done - 1; i >= 0; i--)
            {
                _children[i].Undo();
            }

            throw;
        }
    }

    /// <inheritdoc />
    public void Undo()
    {
        for (var i = _children.Length - 1; i >= 0; i--)
        {
            _children[i].Undo();
        }
    }
}
