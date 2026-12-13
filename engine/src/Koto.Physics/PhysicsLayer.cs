namespace Koto.Physics;

/// <summary>The physics layer's name and fixed rates.</summary>
public static class PhysicsLayer
{
    /// <summary>The assembly's name, checked by the architecture bars.</summary>
    public const string Layer = "Koto.Physics";

    /// <summary>Solver substeps in one 120 Hz tick (XPBD prefers many small steps to many iterations).</summary>
    public const int DefaultSubsteps = 8;

    /// <summary>The shallow-water grid steps once every this many ticks (120 / 4 = 30 Hz).</summary>
    public const int WaterEveryTicks = 4;

    /// <summary>The state hash is taken every this many ticks (once a second).</summary>
    public const int HashEveryTicks = 120;
}
