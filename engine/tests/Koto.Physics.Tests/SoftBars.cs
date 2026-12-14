using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>P3: soft and plastic material. Below yield it springs back; past yield a dent stays; past break it snaps.</summary>
public class SoftBars
{
    /// <summary>A rubbery test material: E = 1 MPa, yields at 2% strain, breaks at 10%.</summary>
    private static readonly PhysMaterial Putty = new(1000, 1e6, 2e4, 1e5);

    /// <summary>A bar of 6 × 2 × 2 particles at 10 cm, its left end pinned, pulled at its right end by a force.</summary>
    private static (PhysicsWorld W, SoftLattice Bar) PulledBar()
    {
        var w = new PhysicsWorld(new PhysicsSettings { Field = new UniformField(Vec3d.Zero, Vec3d.Zero) });
        var bar = SoftBody.Block(w, new Vec3d(0, 5, 0), 6, 2, 2, 0.1, Putty);
        for (int y = 0; y < 2; y++)
        {
            for (int z = 0; z < 2; z++)
            {
                var p = bar.At(0, y, z);
                w.Connect(JointKind.Fixed, p, null, p.Position);
            }
        }

        return (w, bar);
    }

    private static double Length(SoftLattice bar) => bar.At(bar.Nx - 1, 0, 0).Position.X - bar.At(0, 0, 0).Position.X;

    /// <summary>Pull the free end with a total force for 2 s, let go, let it settle for 3 s (with a little damping).</summary>
    private static double PullAndRelease(PhysicsWorld w, SoftLattice bar, double force)
    {
        for (int t = 0; t < 240; t++)
        {
            for (int y = 0; y < 2; y++)
            {
                for (int z = 0; z < 2; z++)
                {
                    var p = bar.At(bar.Nx - 1, y, z);
                    p.Force = new Vec3d(force / 4, 0, 0) - (p.Velocity * 2);
                }
            }

            Damp(bar);
            w.Step();
        }

        for (int t = 0; t < 360; t++)
        {
            Damp(bar);
            w.Step();
        }

        return Length(bar);
    }

    /// <summary>Light air drag on every particle so the bar stops ringing.</summary>
    private static void Damp(SoftLattice bar)
    {
        foreach (var p in bar.Particles)
        {
            p.Force -= p.Velocity * 0.5;
        }
    }

    [Fact]
    public void Below_yield_it_springs_back()
    {
        var (w, bar) = PulledBar();
        double rest = Length(bar);
        double after = PullAndRelease(w, bar, 200);
        Assert.Equal(bar.Links.Length, bar.Intact);
        Assert.InRange(after, rest - 0.001, rest + 0.001);
    }

    [Fact]
    public void Past_yield_a_dent_stays()
    {
        var (w, bar) = PulledBar();
        double rest = Length(bar);
        double after = PullAndRelease(w, bar, 1600);
        Assert.Equal(bar.Links.Length, bar.Intact);
        Assert.True(after > rest + 0.005, $"it should stay longer: {rest:F4} m before, {after:F4} m after");
    }

    [Fact]
    public void Past_break_it_snaps()
    {
        var (w, bar) = PulledBar();
        PullAndRelease(w, bar, 3000);
        Assert.True(bar.Intact < bar.Links.Length, "some links should have snapped");
        Assert.True(bar.At(bar.Nx - 1, 0, 0).Position.X > 2, "the free end should have come away");
    }

    [Fact]
    public void A_ball_dropped_on_a_soft_slab_leaves_a_dent()
    {
        var w = Worlds.WithFlatLand();
        var slab = SoftBody.Block(w, new Vec3d(-0.5, 0.1, -0.5), 6, 2, 6, 0.2, new PhysMaterial(1500, 2e7, 2e5, 4e6));
        Worlds.Run(w, 1);
        double before = slab.At(3, 1, 3).Position.Y;
        var ball = w.AddBody(Shape.Sphere(0.3), new Vec3d(0.1, 3, 0.1), null, 400);
        Worlds.Run(w, 3);
        w.RemoveBody(ball);
        Worlds.Run(w, 2);
        double after = slab.At(3, 1, 3).Position.Y;
        Assert.True(after < before - 0.005, $"the top should stay pushed in: {before:F3} m before, {after:F3} m after");
    }
}
