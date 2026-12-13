using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>P5: the gravity field, per-body clock rate and run-time size.</summary>
public class OddBars
{
    private static PhysicsWorld Space() => new(new PhysicsSettings { Field = new UniformField(Vec3d.Zero, Vec3d.Zero) });

    [Fact]
    public void Free_fall_is_within_one_percent_of_g_t_squared_over_2_in_each_field_cell()
    {
        // a 3 × 3 grid of 100 m cells from 0.1 g to 10 g, like the pole-to-rim range
        double[] gs = [0.981, 2.0, 4.0, 6.0, 9.81, 12.0, 30.0, 60.0, 98.1];
        var field = new GridField(0, 0, 100, 3, 3, [.. gs.Select(g => new Vec3d(0, -g, 0))]);
        var w = new PhysicsWorld(new PhysicsSettings { Field = field });
        var balls = new List<Body>();
        for (int i = 0; i < 9; i++)
        {
            balls.Add(w.AddBody(Shape.Sphere(0.1), new Vec3d(50 + (100 * (i % 3)), 0, 50 + (100 * (i / 3))), null, 1));
        }

        Worlds.Run(w, 1);
        for (int i = 0; i < 9; i++)
        {
            double want = 0.5 * gs[i] * 1 * 1;
            Assert.InRange(-balls[i].Position.Y, want * 0.99, want * 1.01);
        }
    }

    [Fact]
    public void The_latitude_field_runs_from_its_pole_strength_to_its_rim_strength()
    {
        var f = new LatitudeField(0, 1000, 98.1, 0.981);
        Assert.Equal(-98.1, f.Gravity(new Vec3d(0, 0, -10)).Y, 9);
        Assert.Equal(-0.981, f.Gravity(new Vec3d(0, 0, 2000)).Y, 9);
        Assert.Equal(-9.81, f.Gravity(new Vec3d(0, 0, 500)).Y, 6);
    }

    [Fact]
    public void A_body_at_04x_clock_travels_04x_as_far_as_its_neighbour()
    {
        var w = Space();
        var normal = w.AddBody(Shape.Sphere(0.5), new Vec3d(0, 0, 0), null, 1);
        var slow = w.AddBody(Shape.Sphere(0.5), new Vec3d(0, 0, 5), null, 1);
        normal.Velocity = new Vec3d(3, 0, 0);
        slow.Velocity = new Vec3d(3, 0, 0);
        slow.ClockRate = 0.4;
        Worlds.Run(w, 2);
        Assert.Equal(6, normal.Position.X, 9);
        Assert.Equal(2.4, slow.Position.X, 9);
    }

    [Fact]
    public void A_slow_body_falls_slowly_too()
    {
        var w = new PhysicsWorld();
        var slow = w.AddBody(Shape.Sphere(0.1), new Vec3d(0, 0, 0), null, 1);
        slow.ClockRate = 0.4;
        Worlds.Run(w, 1);

        // its own time is 0.4 s, so it falls ½ g (0.4 s)²
        double want = 0.5 * 9.81 * 0.16;
        Assert.InRange(-slow.Position.Y, want * 0.99, want * 1.01);
    }

    [Fact]
    public void A_frozen_body_holds_still_and_keeps_its_velocity_for_later()
    {
        var w = new PhysicsWorld();
        var b = w.AddBody(Shape.Sphere(0.1), new Vec3d(0, 10, 0), null, 1);
        b.Velocity = new Vec3d(1, 0, 0);
        b.ClockRate = 0;
        Worlds.Run(w, 1);
        Assert.Equal(new Vec3d(0, 10, 0), b.Position);
        Assert.Equal(new Vec3d(1, 0, 0), b.Velocity);
    }

    [Fact]
    public void Growing_a_body_scales_its_shape_inertia_and_joint_anchors_together()
    {
        var w = Worlds.WithFlatLand();
        var ball = w.AddBody(Shape.Sphere(0.5), new Vec3d(0, 0.5, 0), null, 10);
        var box = w.AddBody(Shape.Box(new Vec3d(0.5, 0.5, 0.5)), new Vec3d(5, 0.5, 0), null, 10);
        var hinge = w.Connect(JointKind.Hinge, box, null, new Vec3d(5, 1, 0), Vec3d.Forward);
        var i0 = box.InvInertia;
        Worlds.Run(w, 1);

        w.SetSize(ball, 2);
        w.SetSize(box, 2);
        Worlds.Run(w, 2);

        // the ball sits on its new radius
        Assert.InRange(ball.Position.Y, 0.99, 1.01);

        // same mass, twice the size: inertia ×4
        Assert.Equal(i0.X / 4, box.InvInertia.X, 12);
        Assert.Equal(10, box.Mass, 9);

        // the hinge's anchor sits twice as far from the centre, still at the box's top
        Assert.Equal(new Vec3d(0, 1, 0), QMath.Scale(hinge.AnchorA, box.SizeScale));
        Assert.True(QMath.Len(hinge.WorldAnchorA - hinge.WorldAnchorB) < 1e-3, "the hinge came apart");
    }

    [Fact]
    public void Wind_pushes_a_body_with_drag_toward_the_wind_speed()
    {
        var w = new PhysicsWorld(new PhysicsSettings { Field = new UniformField(Vec3d.Zero, new Vec3d(10, 0, 0)) });
        var kite = w.AddBody(Shape.Sphere(0.5), Vec3d.Zero, null, 1);
        kite.DragArea = 0.5;
        Worlds.Run(w, 30);
        Assert.InRange(kite.Velocity.X, 9.5, 10.0);
    }
}
