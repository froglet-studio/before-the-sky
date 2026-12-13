namespace Koto.Sim;

/// <summary>
/// The deterministic simulation. M0 only creates the project and the bars that guard it; M1 adds the fixed 120 Hz
/// tick, seeded streams, the state hash and the port of the prototype's sim.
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
}
