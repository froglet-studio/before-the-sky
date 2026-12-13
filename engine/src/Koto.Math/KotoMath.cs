namespace Koto.Math;

/// <summary>
/// Deterministic maths for the simulation. M0 only creates the project; M1 adds trig, vectors and quaternions
/// with a fixed operation order and no fused multiply-add (see docs/koto/ARCHITECTURE.md, rule 1).
/// </summary>
public static class KotoMath
{
    /// <summary>The layer name, used by the architecture bars.</summary>
    public const string Layer = "Koto.Math";
}
