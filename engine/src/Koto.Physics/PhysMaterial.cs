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
/// <param name="Give">The stress, Pa, at which the energy-field layer reads the part as fully strained; 0 means it cannot be strained by a force (only a clamp sets it).</param>
/// <param name="TakeCharge">How strongly a unit of the charge channel shows in it, 0 (refuses) to 1 (in full).</param>
/// <param name="TakeMass">How strongly a unit of the mass channel shows in it.</param>
/// <param name="TakeSpace">How strongly a unit of the space channel shows in it.</param>
/// <param name="TakeTime">How strongly a unit of the time channel shows in it.</param>
/// <param name="Hold">How fast what it holds leaks away, as a multiple of the layer's leak: under 1 keeps, over 1 fades.</param>
public sealed record PhysMaterial(
    double Density,
    double Stiffness = 0,
    double Yield = 0,
    double Break = 0,
    double StaticFriction = 0.6,
    double DynamicFriction = 0.5,
    double Restitution = 0,
    double Viscosity = 0,
    double FieldResponse = 0,
    double Give = 0,
    double TakeCharge = 1,
    double TakeMass = 1,
    double TakeSpace = 1,
    double TakeTime = 1,
    double Hold = 1)
{
    /// <summary>A plain default: 1000 kg/m³, rigid, moderate friction, no bounce.</summary>
    public static readonly PhysMaterial Default = new(1000);

    /// <summary>How strongly a unit of a channel shows in this material (its take), 0 to about 1.</summary>
    /// <param name="c">The channel.</param>
    public double Take(Channel c) => c switch
    {
        Channel.Charge => TakeCharge,
        Channel.Mass => TakeMass,
        Channel.Space => TakeSpace,
        _ => TakeTime,
    };

    /// <summary>The strain where it starts to yield (Yield / Stiffness), or +∞ when it never does.</summary>
    public double YieldStrain => Yield > 0 && Stiffness > 0 ? Yield / Stiffness : double.PositiveInfinity;

    /// <summary>The strain where it breaks (Break / Stiffness), or +∞ when it never does.</summary>
    public double BreakStrain => Break > 0 && Stiffness > 0 ? Break / Stiffness : double.PositiveInfinity;
}
