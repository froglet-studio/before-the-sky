namespace BeforeTheSky.Sim;

/// <summary>
/// Hooks for game code that sits on top of the prototype's sim (Koto-only powers such as shaping the land). They add
/// nothing to the prototype's own steps, so the parity traces are unchanged.
/// </summary>
public sealed partial class Mission
{
    /// <summary>Hurt a foe as the sim's own attacks do (score, death, events).</summary>
    /// <param name="f">The foe.</param>
    /// <param name="n">Damage.</param>
    /// <param name="how">What did it, for the events.</param>
    public void Strike(Foe f, double n, string how) => HurtFoe(f, n, how);

    /// <summary>Raise an event the view and HUD hear.</summary>
    /// <param name="kind">What.</param>
    /// <param name="x">Where.</param>
    /// <param name="y">Where.</param>
    /// <param name="z">Where.</param>
    /// <param name="n">A number.</param>
    public void Tell(EventKind kind, double x, double y, double z, double n = 0) => Emit(kind, x, y, z, n);
}
