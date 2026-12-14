using Koto.Math;

namespace Koto.Physics;

/// <summary>A beam of rigid segments welded end to end, so it can bend, stay bent, stretch and break.</summary>
/// <param name="Segments">The segments, from the beam's first end to its last.</param>
/// <param name="Welds">The welds between neighbours: weld i joins segment i to segment i + 1.</param>
public sealed record Beam(Body[] Segments, Joint[] Welds)
{
    /// <summary>How many welds have not broken.</summary>
    public int Intact
    {
        get
        {
            int n = 0;
            foreach (var w in Welds)
            {
                n += w.Broken ? 0 : 1;
            }

            return n;
        }
    }

    /// <summary>The bend it has kept for good, summed over its welds, radians.</summary>
    public double Bend
    {
        get
        {
            double sum = 0;
            foreach (var w in Welds)
            {
                sum += w.PlasticTurn;
            }

            return sum;
        }
    }

    /// <summary>The length it has gained or lost for good, summed over its welds, metres.</summary>
    public double Slip
    {
        get
        {
            double sum = 0;
            foreach (var w in Welds)
            {
                sum += w.PlasticSlip;
            }

            return sum;
        }
    }
}

/// <summary>
/// Strength for built things. A rigid body cannot deform, so a part that should bend or break is made of bodies
/// welded together, and each weld's strength comes from the material and the section it stands for:
/// force = stress × area, torque = stress × section modulus. A material that yields (a metal) gives at its yield
/// stress, hardens toward its break stress and parts when its plastic strain is used up; one that does not (glass,
/// stone, timber) holds until its break stress and then snaps.
/// </summary>
public static class Structure
{
    /// <summary>
    /// Give a weld (a fixed joint) the strength of a section of material.
    /// </summary>
    /// <param name="weld">The fixed joint.</param>
    /// <param name="material">The material it is made of.</param>
    /// <param name="width">The section's wider side, metres.</param>
    /// <param name="thickness">The section's thinner side, metres: it bends about this one.</param>
    /// <param name="gauge">The length of material the weld stands for, metres (a beam's segment length).</param>
    public static void Rate(Joint weld, PhysMaterial material, double width, double thickness, double gauge)
    {
        if (thickness > width)
        {
            (width, thickness) = (thickness, width);
        }

        double area = width * thickness;
        weld.Rated = weld.Kind == JointKind.Fixed;
        if (material.Yields)
        {
            // a section that has yielded right through carries stress × w·t² / 4
            double modulus = width * thickness * thickness / 4;
            weld.YieldForce = material.Yield * area;
            weld.YieldTorque = material.Yield * modulus;
            if (material.Break > 0)
            {
                weld.BreakForce = material.Break * area;
                weld.BreakTorque = material.Break * modulus;
            }

            // the outer fibre of a bend strains by angle × thickness / (2 × length)
            double plastic = material.PlasticStrain;
            weld.BreakSlip = plastic * gauge;
            weld.BreakTurn = 2 * plastic * gauge / thickness;
        }
        else if (material.Break > 0)
        {
            // a brittle section fails when its outer fibre reaches the break stress: stress × w·t² / 6
            weld.BreakForce = material.Break * area;
            weld.BreakTorque = material.Break * width * thickness * thickness / 6;
        }
    }

    /// <summary>
    /// Weld two bodies at a point with the strength of a section of the weaker body's material.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="a">The first body.</param>
    /// <param name="b">The second body, or null to weld to the world.</param>
    /// <param name="point">The shared world point.</param>
    /// <param name="width">The section's wider side, metres.</param>
    /// <param name="thickness">The section's thinner side, metres.</param>
    /// <param name="gauge">The length of material the weld stands for, metres.</param>
    public static Joint Weld(PhysicsWorld world, Body a, Body? b, Vec3d point, double width, double thickness, double gauge)
    {
        var j = world.Connect(JointKind.Fixed, a, b, point);
        Rate(j, b is null ? a.Material : Weaker(a.Material, b.Material), width, thickness, gauge);
        return j;
    }

    /// <summary>
    /// A straight beam from one point to another, cut into rigid segments welded end to end. Its thin side faces up
    /// when it lies level, so it bends most easily under weight.
    /// </summary>
    /// <param name="world">The world.</param>
    /// <param name="from">The centre of its first end.</param>
    /// <param name="to">The centre of its last end.</param>
    /// <param name="width">The section's wider side, metres.</param>
    /// <param name="thickness">The section's thinner side, metres.</param>
    /// <param name="segments">How many segments (at least 1); more bend more smoothly.</param>
    /// <param name="material">The material.</param>
    public static Beam Beam(PhysicsWorld world, Vec3d from, Vec3d to, double width, double thickness, int segments, PhysMaterial material)
    {
        var along = to - from;
        double length = QMath.Len(along);
        var dir = along * (1 / length);
        double seg = length / segments;
        var rot = PhysicsWorld.Between(Vec3d.Right, dir);
        int group = world.NewGroup();
        var bodies = new Body[segments];
        for (int i = 0; i < segments; i++)
        {
            var b = world.AddBody(Shape.Box(new Vec3d(seg / 2, thickness / 2, width / 2)), from + (dir * ((i + 0.5) * seg)), material, rotation: rot);
            b.Group = group;
            bodies[i] = b;
        }

        var welds = new Joint[segments - 1];
        for (int i = 0; i < segments - 1; i++)
        {
            welds[i] = Weld(world, bodies[i], bodies[i + 1], from + (dir * ((i + 1) * seg)), width, thickness, seg);
        }

        return new Beam(bodies, welds);
    }

    /// <summary>The material that fails at the lower stress.</summary>
    private static PhysMaterial Weaker(PhysMaterial a, PhysMaterial b) => Limit(a) <= Limit(b) ? a : b;

    private static double Limit(PhysMaterial m) =>
        m.Yields ? m.Yield : m.Break > 0 ? m.Break : double.PositiveInfinity;
}
