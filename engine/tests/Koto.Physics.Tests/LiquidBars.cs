using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>P4: shallow water on the land, splash particles that settle back into it, buoyancy.</summary>
public class LiquidBars
{
    /// <summary>Flat land with a 4 m wide, 2 m deep trench along z, and a water grid of 2 m cells over it.</summary>
    private static (PhysicsWorld W, Water Water) Trench()
    {
        var w = Worlds.WithFlatLand();
        w.Edit(new LandEdit(LandOp.Dig, LandForm.Box, new Vec3d(0, 0, 0), new Vec3d(2, 2, 20)));
        w.Step();
        var water = new Water(32, 32, 2, -32, -32);
        w.SetWater(water);
        return (w, water);
    }

    [Fact]
    public void Water_poured_upstream_fills_the_trench_to_a_level_surface_and_keeps_its_volume()
    {
        var (w, water) = Trench();
        water.AddVolume(10, 0, 40);
        double start = water.Volume();
        Worlds.Run(w, 60);
        Assert.InRange(water.Volume(), start * 0.999, start * 1.001);

        // every wet cell's surface within 1 cm of the others: level
        double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
        for (int z = 0; z < water.Nz; z++)
        {
            for (int x = 0; x < water.Nx; x++)
            {
                if (water.Depth(x, z) > 0.01)
                {
                    lo = KMath.Min(lo, water.SurfaceAt(x, z));
                    hi = KMath.Max(hi, water.SurfaceAt(x, z));
                }
            }
        }

        Assert.True(hi - lo < 0.01, $"surface spans {lo:F3} to {hi:F3} m");

        // the trench holds it: the water sits in the trench (below the ground at 0 m)
        Assert.True(hi < 0, $"the water should sit in the trench, its top at {hi:F3} m");
        Assert.True(water.Depth(16, 16) > 0.1, "the trench's middle should be wet");
    }

    [Fact]
    public void Water_volume_is_kept_within_a_tenth_of_a_percent_while_the_land_is_dug_and_filled()
    {
        var (w, water) = Trench();
        water.AddVolume(0, 0, 100);
        double start = water.Volume();
        for (int i = 0; i < 20; i++)
        {
            w.Edit(new LandEdit(i % 2 == 0 ? LandOp.Dig : LandOp.Fill, LandForm.Ellipsoid, new Vec3d(-6, -0.5, (i % 5) - 2), new Vec3d(2, 1, 2), 1));
            Worlds.Run(w, 0.5);
        }

        Assert.InRange(water.Volume(), start * 0.999, start * 1.001);
    }

    [Fact]
    public void A_crate_half_as_dense_as_water_floats_half_under()
    {
        var (w, water) = Trench();
        water.AddVolume(0, 0, 160);
        Worlds.Run(w, 20);
        var crate = w.AddBody(Shape.Box(new Vec3d(0.5, 0.5, 0.5)), new Vec3d(0, water.SurfaceAt(16, 16) + 1, 1), new PhysMaterial(500));
        Worlds.Run(w, 20);
        Assert.InRange(crate.Submerged, 0.45, 0.55);
        Assert.True(QMath.Len(crate.Velocity) < 0.05, $"still bobbing at {QMath.Len(crate.Velocity):F3} m/s");
    }

    [Fact]
    public void A_rock_sinks()
    {
        var (w, water) = Trench();
        water.AddVolume(0, 0, 160);
        Worlds.Run(w, 20);
        var rock = w.AddBody(Shape.Sphere(0.3), new Vec3d(0, 0.5, 1), Worlds.Rock);
        Worlds.Run(w, 10);
        Assert.InRange(rock.Position.Y, -2 + 0.29, -2 + 0.31);
    }

    [Fact]
    public void A_splash_flies_lands_and_goes_back_into_the_water_with_no_volume_lost()
    {
        var (w, water) = Trench();
        water.AddVolume(0, 0, 160);
        Worlds.Run(w, 10);
        var fluid = new Fluid(0.2);
        w.SetFluid(fluid);
        double start = water.Volume();
        int made = fluid.Splash(water, new Vec3d(0, 0, 0), 200, new Vec3d(1.5, 4, 0));
        Assert.Equal(200, made);
        Assert.InRange(water.Volume() + fluid.Volume(), start - 1e-9, start + 1e-9);
        Worlds.Run(w, 0.3);
        Assert.True(fluid.Count > 150, "the splash is in the air");
        Assert.True(fluid.MeanDensityRatio() < 1.2, $"particles squashed together: density × {fluid.MeanDensityRatio():F2}");
        Worlds.Run(w, 15);
        Assert.Equal(0, fluid.Count);
        Assert.InRange(water.Volume(), start * 0.999, start * 1.001);
    }

    [Fact]
    public void A_block_of_particles_holds_together_as_liquid_and_does_not_explode()
    {
        var w = Worlds.WithFlatLand();
        var fluid = new Fluid(0.1);
        w.SetFluid(fluid);
        fluid.AddBlock(new Vec3d(-0.5, 0.05, -0.5), 10, 10, 10, Vec3d.Zero);
        Worlds.Run(w, 2);
        double maxV = 0, maxY = 0;
        foreach (var v in fluid.Velocities)
        {
            maxV = KMath.Max(maxV, QMath.Len(v));
        }

        foreach (var p in fluid.Positions)
        {
            maxY = KMath.Max(maxY, p.Y);
            Assert.True(p.Y > -0.01, "a particle fell through the ground");
        }

        Assert.True(maxV < 5, $"fastest particle {maxV:F2} m/s");
        Assert.True(maxY < 1.2, $"a particle flew up to {maxY:F2} m");
    }
}
