namespace Koto.Physics;

/// <summary>
/// A physics material, the runtime form of a <c>.kphys</c> file. SI units. Strains for yield and break come from
/// the stresses divided by the stiffness, so one file drives rigid joints, plastic dents and snapping alike.
/// </summary>
/// <param name="Density">kg/m³.</param>
/// <param name="Stiffness">Young's modulus, Pa; 0 means rigid.</param>
/// <param name="Yield">Stress where it starts to deform for good, Pa; 0 means it never yields.</param>
/// <param name="Break">Stress where it breaks, Pa; 0 means it never breaks.</param>
/// <param name="StaticFriction">Static friction coefficient.</param>
/// <param name="DynamicFriction">Dynamic friction coefficient.</param>
/// <param name="Restitution">0 (no bounce) to 1.</param>
/// <param name="Viscosity">For liquids, Pa·s.</param>
/// <param name="FieldResponse">How strongly it answers the game's energy-field layer; 0 is none.</param>
public sealed record PhysMaterial(
    double Density,
    double Stiffness = 0,
    double Yield = 0,
    double Break = 0,
    double StaticFriction = 0.6,
    double DynamicFriction = 0.5,
    double Restitution = 0,
    double Viscosity = 0,
    double FieldResponse = 0)
{
    /// <summary>A plain default: 1000 kg/m³, rigid, moderate friction, no bounce.</summary>
    public static readonly PhysMaterial Default = new(1000);

    /// <summary>The strain where it starts to yield (Yield / Stiffness), or +∞ when it never does.</summary>
    public double YieldStrain => Yield > 0 && Stiffness > 0 ? Yield / Stiffness : double.PositiveInfinity;

    /// <summary>The strain where it breaks (Break / Stiffness), or +∞ when it never does.</summary>
    public double BreakStrain => Break > 0 && Stiffness > 0 ? Break / Stiffness : double.PositiveInfinity;
}
