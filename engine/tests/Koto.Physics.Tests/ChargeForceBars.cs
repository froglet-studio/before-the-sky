using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>
/// Charged bodies push and pull each other, so charge gives a contraption a grip on things it does not touch:
/// a floor that floats a crate, a line that shoves, a plate that hauls in whatever a line has charged.
/// </summary>
public class ChargeForceBars
{
    private static readonly PhysMaterial Copper = new(8900, FieldResponse: 1);

    private static PhysicsWorld World(bool gravity = false)
    {
        var w = new PhysicsWorld(new PhysicsSettings
        {
            Sleep = false,
            Field = gravity ? UniformField.Earth : new UniformField(Vec3d.Zero, Vec3d.Zero),
        });
        for (int c = 0; c < 4; c++)
        {
            w.Energy.LeakPerSecond[c] = 0;
        }

        return w;
    }

    /// <summary>Give a body 60 units of charge and clamp it: stretched it shows +1.2e-4 C, squeezed −1.2e-4 C.</summary>
    private static void Charge(PhysicsWorld w, Body b, double strain)
    {
        w.Energy.Infuse(w.Energy.AddSource(60), b, Channel.Charge, 60);
        w.Energy.Clamp(b, strain);
    }

    [Fact]
    public void Like_charges_push_apart_and_unlike_pull_together_equally_and_oppositely()
    {
        var w = World();
        var a = w.AddBody(Shape.Sphere(0.1), new Vec3d(-1, 0, 0), Copper, 2);
        var b = w.AddBody(Shape.Sphere(0.1), new Vec3d(1, 0, 0), Copper, 6);
        Charge(w, a, 1);
        Charge(w, b, 1);
        Worlds.Run(w, 2);
        Assert.InRange(a.Charge, 1.19e-4, 1.2e-4);
        Assert.True(a.Velocity.X < -1 && b.Velocity.X > 0.3, $"they fly apart: {a.Velocity.X:F2} and {b.Velocity.X:F2} m/s");
        Assert.Equal(0, (a.Mass * a.Velocity.X) + (b.Mass * b.Velocity.X), 9);

        w = World();
        a = w.AddBody(Shape.Sphere(0.1), new Vec3d(-1, 0, 0), Copper, 2);
        b = w.AddBody(Shape.Sphere(0.1), new Vec3d(1, 0, 0), Copper, 6);
        Charge(w, a, 1);
        Charge(w, b, -1);
        Worlds.Run(w, 0.5);
        Assert.True(a.Velocity.X > 0.5 && b.Velocity.X < 0, $"they close: {a.Velocity.X:F2} and {b.Velocity.X:F2} m/s");
        Assert.Equal(0, (a.Mass * a.Velocity.X) + (b.Mass * b.Velocity.X), 9);
    }

    [Fact]
    public void The_push_follows_the_inverse_square_and_its_work_is_on_the_layers_log()
    {
        var w = World();
        var fixedOne = w.AddStatic(Shape.Sphere(0.1), Vec3d.Zero, Copper);
        var free = w.AddBody(Shape.Sphere(0.1), new Vec3d(2, 0, 0), Copper, 1);
        Charge(w, fixedOne, 1);
        Charge(w, free, 1);
        Worlds.Run(w, 2);
        double q = free.Charge;
        Assert.Equal(q, fixedOne.Charge, 12);

        // one tick's push at its place now
        double r = free.Position.X, before = free.Velocity.X;
        w.Step();
        double force = (free.Velocity.X - before) * 120;
        Assert.InRange(force / (w.Energy.ChargeForce * q * q / ((r * r) + 0.04)), 0.99, 1.01);

        // all its speed came from the push, and the layer logged it
        Worlds.Run(w, 3);
        Assert.InRange(free.KineticEnergy / w.Energy.EnergyAdded, 0.98, 1.02);
    }

    [Fact]
    public void A_charged_crate_floats_over_a_floor_plate_of_the_same_charge_at_the_height_its_weight_sets()
    {
        var w = World(gravity: true);
        var plate = w.AddStatic(Shape.Box(new Vec3d(0.3, 0.05, 0.3)), Vec3d.Zero, Copper);
        var crate = w.AddBody(Shape.Box(new Vec3d(0.1, 0.1, 0.1)), new Vec3d(0, 1.7, 0), Copper, 5);
        crate.DragArea = 2;
        Charge(w, plate, 1);
        Charge(w, crate, 1);
        Worlds.Run(w, 20);

        // k q² / (h² + s²) = m g; it bobs about that height, and the air damps the bobbing
        double q = crate.Charge;
        double h = KMath.Sqrt((w.Energy.ChargeForce * q * q / (5 * 9.81)) - 0.04);
        Assert.InRange(h, 1.55, 1.65);
        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        for (int i = 0; i < 120 * 10; i++)
        {
            w.Step();
            low = KMath.Min(low, crate.Position.Y);
            high = KMath.Max(high, crate.Position.Y);
        }

        Assert.True(low < h && h < high, $"it bobs between {low:F2} and {high:F2} m about {h:F2} m");
        Assert.True(high - low < 0.5, $"within {high - low:F2} m");

        // let the plate's charge go and the crate comes down on it
        w.Energy.Release(plate);
        Worlds.Run(w, 5);
        Assert.InRange(crate.Position.Y, 0.14, 0.16);
    }

    [Fact]
    public void A_line_that_lends_its_charge_shoves_what_it_points_at_and_a_plate_of_the_other_sign_hauls_it_in()
    {
        // the lamp is stretched (+); its line lends + to the far crate, so the lamp pushes the crate away
        var w = World();
        var lamp = w.AddStatic(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), Vec3d.Zero, Copper);
        Charge(w, lamp, 1);
        var line = w.Energy.Aim(lamp, Vec3d.Right, confined: true);
        line.Power = 0;
        var crate = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(5, 0, 0), Copper, 10);
        Worlds.Run(w, 2);
        Assert.Equal(0, crate.Charge);
        Assert.Equal(0, crate.Velocity.X);

        line.Power = 1;
        Worlds.Run(w, 2);
        Assert.True(crate.Charge > 1e-4, "the line charged it");
        Assert.True(crate.Velocity.X > 0.5, $"and the lamp shoves it away at {crate.Velocity.X:F2} m/s");

        // a squeezed (−) plate beside the lamp, nearer the crate: the charged crate is hauled toward it
        w = World();
        lamp = w.AddStatic(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), Vec3d.Zero, Copper);
        Charge(w, lamp, 1);
        w.Energy.Aim(lamp, Vec3d.Right, confined: true);
        var plate = w.AddStatic(Shape.Box(new Vec3d(0.05, 0.3, 0.3)), new Vec3d(2, 0, 0), new PhysMaterial(8900, FieldResponse: 1, TakeCharge: 1));
        w.Energy.Infuse(w.Energy.AddSource(240), plate, Channel.Charge, 240);
        w.Energy.Clamp(plate, -1);
        crate = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(5, 0, 0), Copper, 10);
        Worlds.Run(w, 0.75);
        Assert.True(crate.Velocity.X < -0.5, $"the plate hauls it in at {crate.Velocity.X:F2} m/s");

        // and holds it against its face
        Worlds.Run(w, 3);
        Assert.InRange(crate.Position.X, 2.2, 2.4);
    }

    [Fact]
    public void A_world_of_charged_bodies_replays_to_the_same_hash()
    {
        static ulong Play()
        {
            var w = World(gravity: true);
            var plate = w.AddStatic(Shape.Box(new Vec3d(1, 0.05, 1)), Vec3d.Zero, Copper);
            Charge(w, plate, 1);
            for (int i = 0; i < 5; i++)
            {
                var b = w.AddBody(Shape.Sphere(0.1), new Vec3d(0.3 * i, 1 + (0.4 * i), 0.1 * i), Copper, 1 + i);
                Charge(w, b, i % 2 == 0 ? 1 : -1);
            }

            Worlds.Run(w, 3);
            return w.Hash();
        }

        Assert.Equal(Play(), Play());
    }
}
