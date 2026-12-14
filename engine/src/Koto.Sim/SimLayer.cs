namespace Koto.Sim;

/// <summary>
/// The deterministic simulation layer: the fixed tick (<see cref="SimClock"/>), seeded random streams
/// (<see cref="Mulberry32"/>) and state hashes (<see cref="StateHasher"/>, <see cref="JsonHash"/>).
/// </summary>
/// <remarks>
/// Rule 1 of docs/koto/ARCHITECTURE.md: this assembly may reference only the base library and Koto.Math. It never
/// references a window, GPU, editor, network or file system layer. Koto.Sim.Tests checks this on every build.
/// </remarks>
public static class SimLayer
{
    /// <summary>The layer name, used by the architecture bars.</summary>
    public const string Layer = "Koto.Sim";

    /// <summary>The sim step rate the engine is built around, in ticks per second (the prototype's rate).</summary>
    public const int TickHz = 120;

    /// <summary>One tick, in seconds: 1/120, the same double the prototype uses.</summary>
    public const double Dt = 1.0 / TickHz;
}
