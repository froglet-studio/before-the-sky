using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>P2: rigid bodies and joints (fixed, hinge, slider, rope, motor), made and broken at run time.</summary>
public class RigidBars
{
    [Fact]
    public void A_crate_dropped_on_the_ground_comes_to_rest_on_its_face()
    {
        var w = Worlds.WithFlatLand();
        var crate = w.AddBody(Shape.Box(new Vec3d(0.5, 0.5, 0.5)), new Vec3d(0, 2, 0), Worlds.Wood);
        Worlds.Run(w, 3);
        Assert.InRange(crate.Position.Y, 0.49, 0.51);
        Assert.True(QMath.Len(crate.Velocity) < 0.01, $"still moving at {QMath.Len(crate.Velocity)} m/s");
    }

    [Fact]
    public void A_ball_bounces_lower_each_time_and_settles()
    {
        var w = Worlds.WithFlatLand();
        var ball = w.AddBody(Shape.Sphere(0.25), new Vec3d(0, 3, 0), new PhysMaterial(1000, Restitution: 0.6));
        double peak = 0, lastPeak = 3;
        bool rising = false;
        int bounces = 0;
        for (int i = 0; i < 120 * 6; i++)
        {
            w.Step();
            if (ball.Velocity.Y > 0)
            {
                rising = true;
                peak = KMath.Max(peak, ball.Position.Y);
            }
            else if (rising)
            {
                rising = false;
                Assert.True(peak < lastPeak, $"bounce {bounces} rose to {peak}, above {lastPeak}");
                lastPeak = peak;
                peak = 0;
                bounces++;
            }
        }

        Assert.True(bounces >= 2, "it should bounce");
        Assert.InRange(ball.Position.Y, 0.24, 0.26);
    }

    [Fact]
    public void A_stack_of_five_crates_stands_for_ten_seconds()
    {
        var w = Worlds.WithFlatLand(s: new PhysicsSettings { Sleep = false });
        var crates = new List<Body>();
        for (int i = 0; i < 5; i++)
        {
            crates.Add(w.AddBody(Shape.Box(new Vec3d(0.5, 0.5, 0.5)), new Vec3d(0, 0.5 + (i * 1.0), 0), Worlds.Wood));
        }

        Worlds.Run(w, 10);
        for (int i = 0; i < 5; i++)
        {
            Assert.True(KMath.Abs(crates[i].Position.X) < 0.02 && KMath.Abs(crates[i].Position.Z) < 0.02, $"crate {i} slid to {crates[i].Position}");
            Assert.InRange(crates[i].Position.Y, 0.5 + i - 0.03, 0.5 + i + 0.01);
        }
    }

    [Fact]
    public void A_ten_part_contraption_at_rest_stays_at_rest_for_60_seconds()
    {
        // sleeping off: the solver itself must hold it still, not the sleep that would stop it in a game
        var w = Worlds.WithFlatLand(s: new PhysicsSettings { Sleep = false });
        var parts = Worlds.Contraption(w, Vec3d.Zero);
        Assert.Equal(10, parts.Count);
        Worlds.Run(w, 3);
        var start = parts.Select(p => p.Position).ToArray();
        Worlds.Run(w, 60);
        for (int i = 0; i < parts.Count; i++)
        {
            double moved = QMath.Len(parts[i].Position - start[i]);
            Assert.True(moved < 0.01, $"part {i} moved {moved:F4} m");
            Assert.True(QMath.Len(parts[i].Velocity) < 0.02, $"part {i} still moving at {QMath.Len(parts[i].Velocity):F4} m/s");
        }

        Assert.Empty(w.BrokenLastTick);
    }

    [Theory]
    [InlineData(0.99, false)]
    [InlineData(1.01, true)]
    public void A_joint_rated_for_one_tonne_holds_099_and_breaks_at_101(double tonnes, bool breaks)
    {
        var w = new PhysicsWorld();
        var load = w.AddBody(Shape.Box(new Vec3d(0.3, 0.3, 0.3)), new Vec3d(0, 5, 0), null, tonnes * 1000);
        var j = w.Connect(JointKind.Fixed, load, null, new Vec3d(0, 5.3, 0));
        j.BreakForce = 1000 * 9.81;
        Worlds.Run(w, 2);
        Assert.Equal(breaks, j.Broken || !w.Joints.Contains(j));
        if (!breaks)
        {
            Assert.InRange(load.Position.Y, 4.999, 5.001);
        }
        else
        {
            Assert.True(load.Position.Y < 0, "a broken joint lets the load fall");
        }
    }

    [Fact]
    public void A_hinge_lets_a_pendulum_swing_only_about_its_axis()
    {
        var w = new PhysicsWorld();
        var bob = w.AddBody(Shape.Box(new Vec3d(0.1, 1, 0.1)), new Vec3d(0, 4, 0), null, 10, QMath.AxisAngle(Vec3d.Forward, 0.5));
        var pivot = new Vec3d(0, 4, 0) + QMath.AxisAngle(Vec3d.Forward, 0.5).Rotate(new Vec3d(0, 1, 0));
        w.Connect(JointKind.Hinge, bob, null, pivot, Vec3d.Forward);
        double minX = 0, maxX = 0;
        for (int i = 0; i < 240; i++)
        {
            w.Step();
            var tip = bob.WorldPoint(new Vec3d(0, -1, 0));
            minX = KMath.Min(minX, tip.X - pivot.X);
            maxX = KMath.Max(maxX, tip.X - pivot.X);
            Assert.True(KMath.Abs(tip.Z - pivot.Z) < 1e-3, "it left its plane");
            Assert.True(KMath.Abs(QMath.Len(bob.Position - pivot) - 1) < 1e-3, "the pivot came apart");
        }

        Assert.True(minX < -0.8 && maxX > 0.8, $"it should swing both ways: {minX:F2} to {maxX:F2}");
    }

    [Fact]
    public void A_slider_moves_only_along_its_axis_and_stops_at_its_limit()
    {
        var w = new PhysicsWorld();
        var car = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(0, 5, 0), null, 5);
        var axis = new Vec3d(1, -1, 0).Normalized;
        var j = w.Connect(JointKind.Slider, car, null, new Vec3d(0, 5, 0), axis);
        j.SlideMin = -2;
        j.SlideMax = 2;
        Worlds.Run(w, 3);
        var off = car.Position - new Vec3d(0, 5, 0);
        Assert.True(QMath.Len(off - (axis * Vec3d.Dot(off, axis))) < 1e-3, "it left the rail");

        // it slid down the rail: the anchor on the world (B) sits behind the car along the axis
        Assert.InRange(KMath.Abs(Vec3d.Dot(off, axis)), 1.98, 2.02);
        Assert.True(off.Y < 0);
    }

    [Fact]
    public void A_rope_is_slack_when_short_and_taut_when_long()
    {
        var w = new PhysicsWorld();
        // 3 m of rope from a hook at 8 m, the weight let go at 7 m: 2 m of slack, so it falls freely first
        var weight = w.AddBody(Shape.Sphere(0.1), new Vec3d(0, 7, 0), null, 1);
        var rope = w.Connect(JointKind.Rope, weight, null, new Vec3d(0, 8, 0));
        rope.AnchorA = Vec3d.Zero;
        rope.RestLength = 3;
        Worlds.Run(w, 0.25);
        Assert.True(weight.Velocity.Y < -2, "slack rope: free fall");
        Worlds.Run(w, 3);
        Assert.InRange(weight.Position.Y, 4.98, 5.02);
    }

    [Fact]
    public void A_motor_spins_a_wheel_at_its_set_speed()
    {
        var w = new PhysicsWorld(new PhysicsSettings { Field = new UniformField(Vec3d.Zero, Vec3d.Zero) });
        var wheel = w.AddBody(Shape.Box(new Vec3d(0.5, 0.5, 0.1)), new Vec3d(0, 2, 0), null, 20);
        var j = w.Connect(JointKind.Motor, wheel, null, new Vec3d(0, 2, 0), Vec3d.Forward);
        j.MotorSpeed = 3;
        j.MotorTorque = 50;
        Worlds.Run(w, 2);
        Assert.InRange(Vec3d.Dot(wheel.AngularVelocity, Vec3d.Forward), -3.05, -2.95);
    }

    [Fact]
    public void Joints_are_made_and_broken_while_playing()
    {
        var w = Worlds.WithFlatLand();
        var a = w.AddBody(Shape.Box(new Vec3d(0.5, 0.5, 0.5)), new Vec3d(0, 0.5, 0), Worlds.Wood);
        var b = w.AddBody(Shape.Box(new Vec3d(0.5, 0.5, 0.5)), new Vec3d(0, 3, 0), Worlds.Wood);
        Worlds.Run(w, 2);

        // weld b onto a where it landed, then lift a: b comes with it
        var weld = w.Connect(JointKind.Fixed, a, b, new Vec3d(0, 1, 0));
        a.Velocity = new Vec3d(0, 4, 0);
        Worlds.Run(w, 0.25);
        Assert.True(b.Position.Y > 1.6, "the weld carried b up");
        Assert.InRange(QMath.Len(b.Position - a.Position), 0.99, 1.01);

        // cut it: they part
        w.RemoveJoint(weld);
        Assert.DoesNotContain(weld, w.Joints);
        Worlds.Run(w, 3);
        Assert.InRange(a.Position.Y, 0.49, 0.51);
    }
}
