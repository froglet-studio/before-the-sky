namespace Koto.Math;

/// <summary>
/// The maths layer: <see cref="KMath"/> (deterministic scalar functions), <see cref="Vec3d"/> and
/// <see cref="Quatd"/>. Every operation has a fixed order and no fused multiply-add (docs/koto/ARCHITECTURE.md,
/// rule 1), so the same inputs give the same bits on every machine.
/// </summary>
public static class KotoMath
{
    /// <summary>The layer name, used by the architecture bars.</summary>
    public const string Layer = "Koto.Math";
}
