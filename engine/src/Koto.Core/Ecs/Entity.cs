namespace Koto.Core.Ecs;

/// <summary>
/// A handle to an entity in a <see cref="World"/>: a slot index and the slot's generation. A handle to a destroyed
/// entity goes stale when its slot is reused, so it can never reach the new occupant.
/// </summary>
/// <param name="Index">The slot.</param>
/// <param name="Generation">The slot's generation when the entity was made; never 0 for a live entity.</param>
public readonly record struct Entity(int Index, int Generation)
{
    /// <summary>No entity.</summary>
    public static readonly Entity None = default;

    /// <summary>Whether this is <see cref="None"/>.</summary>
    public bool IsNone => Generation == 0;

    /// <inheritdoc/>
    public override string ToString() => $"#{Index}.{Generation}";
}
