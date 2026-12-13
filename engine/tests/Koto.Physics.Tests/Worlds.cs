using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>Worlds the bars share. Plain names only (ground, crate, ball): no canon here.</summary>
internal static class Worlds
{
    public static readonly PhysMaterial Rock = new(2600, 5e10, 1e8, 1.5e8, 0.7, 0.6, 0.1);
    public static readonly PhysMaterial Wood = new(600, 1e10, 4e7, 6e7, 0.6, 0.5, 0.2);

    /// <summary>Flat land 64 m square, 1 m columns, top at y = 0: rock under 2 m of soil.</summary>
    public static Land FlatLand(int size = 64) =>
        new(size, size, 1, -size / 2.0, -size / 2.0, -20, (18, 1), (2, 2));

    public static PhysicsWorld WithFlatLand(int size = 64, PhysicsSettings? s = null)
    {
        var w = new PhysicsWorld(s);
        w.SetLand(FlatLand(size));
        return w;
    }

    public static void Run(PhysicsWorld w, double seconds)
    {
        int n = (int)KMath.Round(seconds * 120);
        for (int i = 0; i < n; i++)
        {
            w.Step();
        }
    }

    /// <summary>
    /// The bench world: land with a hill and a trench, water in the trench, four vessel-sized boxes, 24 balls (the
    /// foes), a ten-part jointed contraption, a soft block and a splash. Seeded, so the same seed builds the same world.
    /// </summary>
    public static PhysicsWorld Bench(uint seed, int foes = 24)
    {
        var w = new PhysicsWorld();
        var land = new Land(128, 128, 1, -64, -64, -20, (18, 1), (2, 2));
        uint s = seed;
        for (int z = 0; z < 128; z++)
        {
            for (int x = 0; x < 128; x++)
            {
                double dx = x - 90, dz = z - 64;
                double hill = 6 * KMath.Exp(-((dx * dx) + (dz * dz)) / 300);
                land.SetTop(x, z, hill + (0.05 * Koto.Sim.Mulberry32.Next(ref s)));
            }
        }

        land.Apply(new LandEdit(LandOp.Dig, LandForm.Box, new Vec3d(-20, 0, 0), new Vec3d(4, 1.5, 12)));
        w.SetLand(land);
        var water = new Water(64, 64, 2, -64, -64);
        w.SetWater(water);
        for (int z = -10; z <= 10; z += 2)
        {
            water.AddVolume(-20, z, 30);
        }

        for (int i = 0; i < 4; i++)
        {
            var v = w.AddBody(Shape.Box(new Vec3d(1.2, 0.6, 2.2)), new Vec3d(-30 + (i * 6), 1.5, 20), Worlds.Wood, 900);
            v.Velocity = new Vec3d(0, 0, -4 + i);
            v.DragArea = 2;
        }

        for (int i = 0; i < foes; i++)
        {
            double x = -40 + (80 * Koto.Sim.Mulberry32.Next(ref s));
            double z = -40 + (80 * Koto.Sim.Mulberry32.Next(ref s));
            var f = w.AddBody(Shape.Sphere(0.5), new Vec3d(x, 3 + (3 * Koto.Sim.Mulberry32.Next(ref s)), z), Rock, 120);
            f.Velocity = new Vec3d((Koto.Sim.Mulberry32.Next(ref s) * 6) - 3, 0, (Koto.Sim.Mulberry32.Next(ref s) * 6) - 3);
        }

        Contraption(w, new Vec3d(10, 0, -20));
        SoftBody.Block(w, new Vec3d(20, 0.2, 10), 3, 3, 3, 0.25, new PhysMaterial(1100, 2e6, 4e4, 3e5));
        var fluid = new Fluid(0.2);
        w.SetFluid(fluid);
        fluid.Splash(water, new Vec3d(-20, 0, 0), 64, new Vec3d(0, 3, 0));
        return w;
    }

    /// <summary>
    /// A ten-part contraption resting on the ground: a chassis plank, four wheels on hinges, two uprights and a beam
    /// welded on, a ramp plank on a hinge, and a counterweight on a rope.
    /// </summary>
    public static List<Body> Contraption(PhysicsWorld w, Vec3d at)
    {
        var parts = new List<Body>();
        var chassis = w.AddBody(Shape.Box(new Vec3d(2, 0.15, 1)), at + new Vec3d(0, 0.65, 0), Wood);
        parts.Add(chassis);
        foreach (var (x, z) in new[] { (-1.6, -1.15), (1.6, -1.15), (-1.6, 1.15), (1.6, 1.15) })
        {
            var wheel = w.AddBody(Shape.Box(new Vec3d(0.35, 0.35, 0.1)), at + new Vec3d(x, 0.35, z), Wood);
            w.Connect(JointKind.Hinge, chassis, wheel, at + new Vec3d(x, 0.35, z * 0.95), Vec3d.Forward);
            parts.Add(wheel);
        }

        var left = w.AddBody(Shape.Box(new Vec3d(0.1, 0.6, 0.1)), at + new Vec3d(-1, 1.4, 0), Wood);
        var right = w.AddBody(Shape.Box(new Vec3d(0.1, 0.6, 0.1)), at + new Vec3d(1, 1.4, 0), Wood);
        var beam = w.AddBody(Shape.Box(new Vec3d(1.2, 0.1, 0.1)), at + new Vec3d(0, 2.1, 0), Wood);
        w.Connect(JointKind.Fixed, chassis, left, at + new Vec3d(-1, 0.8, 0));
        w.Connect(JointKind.Fixed, chassis, right, at + new Vec3d(1, 0.8, 0));
        w.Connect(JointKind.Fixed, left, beam, at + new Vec3d(-1, 2.0, 0));
        w.Connect(JointKind.Fixed, right, beam, at + new Vec3d(1, 2.0, 0));
        parts.Add(left);
        parts.Add(right);
        parts.Add(beam);

        var ramp = w.AddBody(Shape.Box(new Vec3d(0.8, 0.05, 0.9)), at + new Vec3d(2.8, 0.66, 0), Wood);
        w.Connect(JointKind.Hinge, chassis, ramp, at + new Vec3d(2.0, 0.7, 0), Vec3d.Forward);
        parts.Add(ramp);

        var weight = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), at + new Vec3d(0, 1.6, 0), Rock);
        var rope = w.Connect(JointKind.Rope, beam, weight, at + new Vec3d(0, 2.0, 0));
        rope.AnchorB = new Vec3d(0, 0.2, 0);
        rope.RestLength = 0.2;
        parts.Add(weight);
        return parts;
    }
}
