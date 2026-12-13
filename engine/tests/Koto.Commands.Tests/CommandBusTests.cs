using System.Text.Json;
using Koto.Commands;

namespace Koto.Commands.Tests;

/// <summary>A command that sets one slot in a shared list, for the bars.</summary>
internal sealed class SetSlot(List<int> state, int index, int value, bool fail = false) : ICommand
{
    private int _old;

    public string Name => "test.set_slot";

    public string Description => $"slot {index} = {value}";

    public void Do()
    {
        if (fail)
        {
            throw new InvalidOperationException("planned failure");
        }

        _old = state[index];
        state[index] = value;
    }

    public void Undo() => state[index] = _old;
}

public class CommandBusTests
{
    [Fact]
    public void Undo_and_redo_walk_back_and_forth_in_order()
    {
        var s = new List<int> { 0, 0 };
        var bus = new CommandBus();
        bus.Execute(new SetSlot(s, 0, 1));
        bus.Execute(new SetSlot(s, 1, 2));
        bus.Execute(new SetSlot(s, 0, 3));
        Assert.Equal([3, 2], s);

        Assert.True(bus.Undo());
        Assert.Equal([1, 2], s);
        Assert.True(bus.Undo());
        Assert.True(bus.Undo());
        Assert.Equal([0, 0], s);
        Assert.False(bus.Undo());

        Assert.True(bus.Redo());
        Assert.True(bus.Redo());
        Assert.True(bus.Redo());
        Assert.Equal([3, 2], s);
        Assert.False(bus.Redo());
    }

    [Fact]
    public void A_new_command_clears_redo()
    {
        var s = new List<int> { 0 };
        var bus = new CommandBus();
        bus.Execute(new SetSlot(s, 0, 1));
        bus.Undo();
        Assert.True(bus.CanRedo);
        bus.Execute(new SetSlot(s, 0, 5));
        Assert.False(bus.CanRedo);
        Assert.Equal([5], s);
    }

    [Fact]
    public void A_failed_command_is_not_recorded()
    {
        var s = new List<int> { 0 };
        var bus = new CommandBus();
        Assert.Throws<InvalidOperationException>(() => bus.Execute(new SetSlot(s, 0, 9, fail: true)));
        Assert.False(bus.CanUndo);
        Assert.Empty(bus.Journal);
        Assert.Equal([0], s);
    }

    [Fact]
    public void The_journal_records_every_do_undo_and_redo()
    {
        var s = new List<int> { 0 };
        var bus = new CommandBus();
        var seen = new List<JournalEntry>();
        bus.Changed += seen.Add;
        bus.Execute(new SetSlot(s, 0, 1));
        bus.Undo();
        bus.Redo();

        Assert.Equal([JournalKind.Do, JournalKind.Undo, JournalKind.Redo], bus.Journal.Select(e => e.Kind));
        Assert.Equal([1L, 2L, 3L], bus.Journal.Select(e => e.Sequence));
        Assert.All(bus.Journal, e => Assert.Equal("test.set_slot", e.Name));
        Assert.Equal(bus.Journal, seen);
    }

    [Fact]
    public void A_composite_rolls_back_its_done_children_when_one_fails()
    {
        var s = new List<int> { 0, 0, 0 };
        var group = new CompositeCommand("test.group", "three slots",
            [new SetSlot(s, 0, 1), new SetSlot(s, 1, 2), new SetSlot(s, 2, 3, fail: true)]);
        var bus = new CommandBus();
        Assert.Throws<InvalidOperationException>(() => bus.Execute(group));
        Assert.Equal([0, 0, 0], s);
        Assert.False(bus.CanUndo);
    }

    [Fact]
    public void A_composite_undoes_as_one_step()
    {
        var s = new List<int> { 0, 0 };
        var bus = new CommandBus();
        bus.Execute(new CompositeCommand("test.group", "two slots", [new SetSlot(s, 0, 1), new SetSlot(s, 1, 2)]));
        Assert.Equal([1, 2], s);
        bus.Undo();
        Assert.Equal([0, 0], s);
        Assert.Single(bus.Journal, e => e.Kind == JournalKind.Undo);
    }
}

public class CommandRegistryTests
{
    [Fact]
    public void A_registered_command_is_built_from_json_and_runs_on_the_bus()
    {
        var s = new List<int> { 0, 0 };
        var registry = new CommandRegistry();
        registry.Register("test.set_slot", "Sets one slot.",
            a => new SetSlot(s, a.GetProperty("index").GetInt32(), a.GetProperty("value").GetInt32()));

        using var args = JsonDocument.Parse("""{ "index": 1, "value": 42 }""");
        var bus = new CommandBus();
        bus.Execute(registry.Create("test.set_slot", args.RootElement));
        Assert.Equal([0, 42], s);
    }

    [Theory]
    [InlineData("Entity.Set")]
    [InlineData("entityset")]
    [InlineData("entity.")]
    [InlineData("entity set")]
    public void Tool_names_must_be_area_dot_verb(string name)
    {
        var registry = new CommandRegistry();
        Assert.Throws<ArgumentException>(() => registry.Register(name, "x", _ => throw new NotSupportedException()));
    }

    [Fact]
    public void Names_are_unique_and_unknown_names_fail()
    {
        var registry = new CommandRegistry();
        registry.Register("entity.set", "x", _ => throw new NotSupportedException());
        Assert.Throws<InvalidOperationException>(() => registry.Register("entity.set", "y", _ => throw new NotSupportedException()));
        using var args = JsonDocument.Parse("{}");
        Assert.Throws<KeyNotFoundException>(() => registry.Create("entity.get", args.RootElement));
    }

    [Fact]
    public void The_tool_list_is_sorted_by_name()
    {
        var registry = new CommandRegistry();
        registry.Register("scene.save", "x", _ => throw new NotSupportedException());
        registry.Register("entity.create", "x", _ => throw new NotSupportedException());
        Assert.Equal(["entity.create", "scene.save"], registry.All.Select(c => c.Name));
    }
}
