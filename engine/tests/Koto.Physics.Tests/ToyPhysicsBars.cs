using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>
/// The parts contraptions are made of beyond boxes and welds: wheels, spinning things that hold themselves up, air that
/// pushes on boards and lifts big light things, springs, pistons, servos and winches, mirrors for lines, and wells.
/// </summary>
public class ToyPhysicsBars
{
    private static readonly PhysMaterial Wood = new(600, FieldResponse: 1);
    private static readonly PhysMaterial Grippy = new(900, StaticFriction: 1.1, DynamicFriction: 0.9);

    private static PhysicsWorld World(bool gravity = true, bool land = false, bool air = false)
    {
        var w = new PhysicsWorld(new PhysicsSettings
        {
            Sleep = false,
            Gyroscopic = true,
            PanelAir = air,
            AirLift = air,
            Field = gravity ? UniformField.Earth : new UniformField(Vec3d.Zero, Vec3d.Zero),
        });
        for (int c = 0; c < 4; c++)
        {
            w.Energy.LeakPerSecond[c] = 0;
        }

        if (land)
        {
            w.SetLand(new Land(64, 64, 1, -32, -32, -10, (10, 1)));
        }

        return w;
    }

    [Fact]
    public void A_wheel_rolls_far_on_the_flat_and_a_disc_laid_down_stays_put()
    {
        var w = World(land: true);
        var wheel = w.AddBody(Shape.Cylinder(0.4, 0.08), new Vec3d(0, 0.4, -10), Grippy);
        wheel.Velocity = new Vec3d(0, 0, 4);
        wheel.AngularVelocity = new Vec3d(10, 0, 0);
        var disc = w.AddBody(Shape.Cylinder(0.4, 0.08), new Vec3d(8, 0.1, 0), Grippy, rotation: QMath.AxisAngle(Vec3d.Forward, KMath.PI / 2));
        Worlds.Run(w, 3);
        Assert.InRange(wheel.Position.Z, 0.5, 2.2);
        Assert.InRange(wheel.Position.Y, 0.38, 0.42);
        Assert.InRange(wheel.Position.X, -0.1, 0.1);
        Assert.InRange(disc.Position.Y, 0.07, 0.09);
        Assert.True(QMath.Len(disc.Velocity) < 0.02, $"the disc lies still: {QMath.Len(disc.Velocity):F3} m/s");
    }

    [Fact]
    public void Logs_rest_on_planks_and_on_each_other_and_a_drum_stands_on_its_end()
    {
        var w = World(land: true);
        w.AddStatic(Shape.Box(new Vec3d(2, 0.1, 2)), new Vec3d(0, 0.5, 0), Wood);
        foreach (double x in (ReadOnlySpan<double>)[-0.32, 0.32])
        {
            w.AddStatic(Shape.Box(new Vec3d(0.05, 0.2, 1)), new Vec3d(x * 1.95, 0.8, 0), Wood);
        }

        var turn = QMath.AxisAngle(Vec3d.Up, KMath.PI / 2);
        var a = w.AddBody(Shape.Cylinder(0.25, 0.8), new Vec3d(-0.27, 0.86, 0), Wood, rotation: turn);
        var b = w.AddBody(Shape.Cylinder(0.25, 0.8), new Vec3d(0.27, 0.86, 0), Wood, rotation: turn);
        var c = w.AddBody(Shape.Cylinder(0.25, 0.8), new Vec3d(0, 1.32, 0), Wood, rotation: turn);
        var drum = w.AddBody(Shape.Cylinder(0.3, 0.4), new Vec3d(1.4, 1.02, 0), Wood, rotation: QMath.AxisAngle(Vec3d.Forward, KMath.PI / 2));
        var crate = w.AddBody(Shape.Box(new Vec3d(0.15, 0.15, 0.15)), new Vec3d(1.4, 1.58, 0), Wood);
        Worlds.Run(w, 4);
        Assert.InRange(a.Position.Y, 0.83, 0.87);
        Assert.InRange(b.Position.Y, 0.83, 0.87);
        Assert.InRange(c.Position.Y, 1.2, 1.34);
        Assert.InRange(drum.Position.Y, 0.98, 1.02);
        Assert.InRange(crate.Position.Y, 1.5, 1.57);
        Assert.True(w.KineticEnergy() < 0.05, $"everything rests: {w.KineticEnergy():F3} J");
    }

    [Fact]
    public void A_spinning_top_stands_and_a_still_one_falls()
    {
        static double Lean(double spin)
        {
            var w = World();
            var tilt = QMath.Mul(QMath.AxisAngle(Vec3d.Right, 0.12), QMath.AxisAngle(Vec3d.Forward, KMath.PI / 2));
            var top = w.AddBody(Shape.Cylinder(0.3, 0.05), new Vec3d(0, 0.4, 0), Wood, rotation: tilt);
            w.AddJoint(JointKind.Rope, top, null, new Vec3d(-0.3, 0, 0), top.WorldPoint(new Vec3d(-0.3, 0, 0))).RestLength = 0;
            top.AngularVelocity = top.Rotation.Rotate(Vec3d.Right) * spin;
            double worst = 1;
            for (int i = 0; i < 480; i++)
            {
                w.Step();
                worst = KMath.Min(worst, KMath.Abs(top.Rotation.Rotate(Vec3d.Right).Y));
            }

            return KMath.Acos(worst) * 180 / KMath.PI;
        }

        double spun = Lean(60), still = Lean(0);
        Assert.True(spun < 25, $"spun, it leans {spun:F0} degrees at most");
        Assert.True(still > 60, $"still, it falls to {still:F0} degrees");
    }

    [Fact]
    public void A_tumbling_plank_keeps_its_spin_energy()
    {
        var w = World(gravity: false);
        var b = w.AddBody(Shape.Box(new Vec3d(0.6, 0.05, 0.2)), Vec3d.Zero, Wood);
        b.AngularVelocity = new Vec3d(0.2, 0.1, 9);
        b.AngularVelocity += new Vec3d(0, 6, 0);
        double e0 = b.KineticEnergy;
        Worlds.Run(w, 10);
        Assert.InRange(b.KineticEnergy / e0, 0.6, 1.001);
    }

    [Fact]
    public void A_board_falls_slowly_flat_and_fast_on_edge_and_a_glider_glides()
    {
        static double Fall(Quatd q)
        {
            var w = World(air: true);
            var b = w.AddBody(Shape.Box(new Vec3d(0.8, 0.01, 0.8)), new Vec3d(0, 100, 0), Wood, 10, q);
            b.LockRotation = false;
            for (int i = 0; i < 360; i++)
            {
                b.AngularVelocity = Vec3d.Zero;
                b.Rotation = q;
                w.Step();
            }

            return -b.Velocity.Y;
        }

        double flat = Fall(Quatd.Identity), edge = Fall(QMath.AxisAngle(Vec3d.Right, KMath.PI / 2));
        Assert.InRange(flat, 5, 11);
        Assert.True(edge > 2.3 * flat, $"flat {flat:F1} m/s, on edge {edge:F1} m/s");

        // a wing, a tail and a nose weight, let go level: it carries itself further than it falls
        var g = World(air: true);
        var body = g.AddBody(Shape.Box(new Vec3d(0.05, 0.05, 1.3)), new Vec3d(0, 60, -0.5), Wood, 2);
        var wing = g.AddBody(Shape.Box(new Vec3d(2.2, 0.02, 0.4)), new Vec3d(0, 60.05, 0), Wood, 5, QMath.AxisAngle(Vec3d.Right, -0.07));
        var nose = g.AddBody(Shape.Box(new Vec3d(0.1, 0.1, 0.1)), new Vec3d(0, 60, 0.6), Wood, 4);
        var tail = g.AddBody(Shape.Box(new Vec3d(0.8, 0.01, 0.2)), new Vec3d(0, 60.05, -1.7), Wood, 0.5, QMath.AxisAngle(Vec3d.Right, 0.08));
        var fin = g.AddBody(Shape.Box(new Vec3d(0.01, 0.3, 0.2)), new Vec3d(0, 60.3, -1.7), Wood, 0.3);
        foreach (var part in (Body[])[wing, nose, tail, fin])
        {
            g.Connect(JointKind.Fixed, part, body, part.Position);
        }

        foreach (var part in (Body[])[wing, body, nose, tail, fin])
        {
            part.Group = 1;
            part.Velocity = new Vec3d(0, 0, 14);
        }

        Worlds.Run(g, 6);
        double far = body.Position.Z, down = 60 - body.Position.Y;
        Assert.True(far > 40 && far > 2.5 * down, $"it glides {far:F0} m and falls {down:F0} m");
    }

    [Fact]
    public void A_thing_made_big_and_light_floats_away_and_eased_it_comes_down()
    {
        var w = World(air: true);
        var felt = new PhysMaterial(120, FieldResponse: 1);
        var bag = w.AddBody(Shape.Sphere(0.4), new Vec3d(0, 5, 0), felt, 4);
        w.Energy.Infuse(w.Energy.AddSource(0, 0, 90, 0), bag, Channel.Space, 90);
        w.Energy.Clamp(bag, 1);
        Worlds.Run(w, 4);
        Assert.InRange(bag.SizeScale, 2.8, 3);
        Assert.True(bag.Velocity.Y > 0.5, $"it rises at {bag.Velocity.Y:F1} m/s");
        w.Energy.Release(bag);
        Worlds.Run(w, 5);
        Assert.True(bag.Velocity.Y < -1, $"eased, it falls at {bag.Velocity.Y:F1} m/s");
    }

    [Fact]
    public void A_ball_hangs_in_a_fans_stream_and_the_fan_is_pushed_back()
    {
        var w = World(air: true);
        var fan = w.AddStatic(Shape.Cylinder(0.4, 0.1), Vec3d.Zero, Wood, QMath.AxisAngle(Vec3d.Forward, KMath.PI / 2));
        w.Air.Blow(fan, Vec3d.Right).Speed = 16;
        var ball = w.AddBody(Shape.Sphere(0.25), new Vec3d(0.1, 2, 0), Wood, 0.6);
        Worlds.Run(w, 12);
        Assert.InRange(ball.Position.Y, 0.8, 12);
        Assert.True(KMath.Hypot(ball.Position.X, ball.Position.Z) < 0.6, $"it stays in the stream: {ball.Position}");

        var free = World(gravity: false, air: true);
        var sled = free.AddBody(Shape.Box(new Vec3d(0.3, 0.3, 0.3)), Vec3d.Zero, Wood, 20);
        free.Air.Blow(sled, new Vec3d(0, 0, -1)).Speed = 12;
        Worlds.Run(free, 1);
        Assert.True(sled.Velocity.Z > 2, $"{sled.Velocity.Z:F2} m/s");
    }

    [Fact]
    public void Springs_pistons_servos_stops_and_winches_do_what_they_say()
    {
        var w = World();

        // a damped spring settles at rest length + m g / k
        var bob = w.AddBody(Shape.Sphere(0.1), new Vec3d(0, 4, 0), Wood, 10);
        var spring = w.AddJoint(JointKind.Link, bob, null, Vec3d.Zero, new Vec3d(0, 5, 0));
        spring.Compliance = 1.0 / 2000;
        spring.Damping = 120;

        // a piston lifts 50 kg half a metre and holds it
        var foot = w.AddStatic(Shape.Box(new Vec3d(0.2, 0.05, 0.2)), new Vec3d(3, 0, 0), Wood);
        var head = w.AddBody(Shape.Box(new Vec3d(0.2, 0.05, 0.2)), new Vec3d(3, 0.3, 0), Wood, 50);
        var piston = w.Connect(JointKind.Slider, foot, head, new Vec3d(3, 0.3, 0), Vec3d.Up);
        piston.Servo = true;
        piston.Target = 0.5;
        piston.MotorSpeed = 1;
        piston.MotorTorque = 2000;

        // a servo holds an arm at 1 radian; a stop keeps another from passing 0.4
        var arm = w.AddBody(Shape.Box(new Vec3d(0.05, 0.05, 0.5)), new Vec3d(6, 3, 0.5), Wood, 4);
        var servo = w.Connect(JointKind.Motor, arm, null, new Vec3d(6, 3, 0), Vec3d.Right);
        servo.Servo = true;
        servo.Target = 1;
        servo.MotorSpeed = 4;
        servo.MotorTorque = 200;
        var gate = w.AddBody(Shape.Box(new Vec3d(0.05, 0.05, 0.5)), new Vec3d(8, 3, 0.5), Wood, 4);
        var stop = w.Connect(JointKind.Hinge, gate, null, new Vec3d(8, 3, 0), Vec3d.Right);
        stop.MinAngle = -0.4;
        stop.MaxAngle = 0.4;

        // a winch lifts a load and stalls on one too heavy for it
        var load = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(11, 1, 0), Wood, 80);
        var winch = w.AddJoint(JointKind.Rope, load, null, Vec3d.Zero, new Vec3d(11, 5, 0));
        winch.ReelSpeed = -1;
        winch.ReelMin = 1;
        winch.ReelForce = 1500;
        Worlds.Run(w, 6);

        Assert.InRange(bob.Position.Y, 4 - (98.1 / 2000) - 0.01, 4 - (98.1 / 2000) + 0.01);
        Assert.InRange(head.Position.Y, 0.78, 0.82);
        Assert.InRange(servo.Angle, 0.97, 1.03);
        Assert.InRange(KMath.Abs(stop.Angle), 0.39, 0.41);
        Assert.InRange(load.Position.Y, 3.9, 4.05);
    }

    [Fact]
    public void Mirrors_turn_a_line_round_corners_and_nothing_behind_them_feels_it()
    {
        var w = World(gravity: false);
        var lamp = w.AddStatic(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), Vec3d.Zero, Wood);
        w.Energy.Infuse(w.Energy.AddSource(0, 100, 0, 0), lamp, Channel.Mass, 100);
        w.Energy.Clamp(lamp, -1);
        var line = w.Energy.Aim(lamp, Vec3d.Forward, true);
        var behind = w.AddBody(Shape.Box(new Vec3d(0.3, 0.3, 0.3)), new Vec3d(0, 0, 12), Wood, 100);
        var round = w.AddBody(Shape.Box(new Vec3d(0.3, 0.3, 0.3)), new Vec3d(8, 0, 6), Wood, 100);
        Worlds.Run(w, 2);
        Assert.True(behind.Mass < 15 && round.Mass > 99.9, $"straight on: {behind.Mass:F0} and {round.Mass:F0} kg");

        w.Energy.Mirror(w.AddStatic(Shape.Box(new Vec3d(0.8, 0.8, 0.02)), new Vec3d(0, 0, 6), Wood, Quatd.Yaw(-KMath.PI / 4)));
        Worlds.Run(w, 3);
        Assert.Equal(3, line.Path.Count);
        double moved = KMath.Max(round.Mass, behind.Mass);
        Assert.True(moved > 99.9 && KMath.Min(round.Mass, behind.Mass) < 15 == (line.Path[2].X > 0), $"turned: {behind.Mass:F0} and {round.Mass:F0} kg, to {line.Path[2]}");
        Assert.True(behind.Mass > 99.9, $"behind the mirror: {behind.Mass:F0} kg");
    }

    [Fact]
    public void A_well_holds_a_moon_in_orbit()
    {
        var w = World(gravity: false);
        w.Energy.WellPull = 0.01;
        var sun = w.AddStatic(Shape.Sphere(0.5), Vec3d.Zero, new PhysMaterial(2600, FieldResponse: 1));
        w.Energy.Infuse(w.Energy.AddSource(0, 100, 0, 0), sun, Channel.Mass, 100);
        w.Energy.Clamp(sun, 1);
        Worlds.Run(w, 3);
        double gained = 2600 * sun.Shape.Volume(1) * (w.Energy.Shown(sun, Channel.Mass) - 1);
        var moon = w.AddBody(Shape.Sphere(0.15), new Vec3d(4, 0, 0), Wood, 5);
        double pull = 0.01 * gained / (16 + 0.36);
        moon.Velocity = new Vec3d(0, 0, KMath.Sqrt(pull * 4));
        double near = 9, far = 0, turned = 0, was = 0;
        for (int i = 0; i < 1800; i++)
        {
            w.Step();
            double r = QMath.Len(moon.Position), a = KMath.Atan2(moon.Position.Z, moon.Position.X);
            near = KMath.Min(near, r);
            far = KMath.Max(far, r);
            double step = a - was;
            turned += step > KMath.PI ? step - (2 * KMath.PI) : step < -KMath.PI ? step + (2 * KMath.PI) : step;
            was = a;
        }

        Assert.True(near > 3.6 && far < 4.4, $"it stays between {near:F2} and {far:F2} m");
        Assert.True(KMath.Abs(turned) > 2 * KMath.PI * 3, $"it goes round {turned / (2 * KMath.PI):F1} times in 15 s");
    }

    [Fact]
    public void A_spring_that_holds_weight_grows_heavier_the_further_it_is_pulled()
    {
        var w = World(gravity: false);
        var a = w.AddStatic(Shape.Sphere(0.2), Vec3d.Zero, Wood);
        var b = w.AddBody(Shape.Sphere(0.2), new Vec3d(0, 0, 2), Wood, 10);
        var j = w.AddJoint(JointKind.Link, b, a, Vec3d.Zero, Vec3d.Zero);
        j.RestLength = 1;
        j.Compliance = 0.02;
        w.Energy.Infuse(w.Energy.AddSource(0, 60, 0, 0), b, Channel.Mass, 60);
        w.Energy.Feel(b, j, 1);
        double most = 0, least = 1e9;
        for (int i = 0; i < 600; i++)
        {
            w.Step();
            most = KMath.Max(most, b.Mass);
            least = KMath.Min(least, b.Mass);
        }

        Assert.True(most > 25 && least < 7, $"between {least:F0} and {most:F0} kg");
    }

    [Fact]
    public void A_clump_of_light_boards_on_a_heavy_hub_stays_rigid_and_calm()
    {
        // twelve one-kilo boards stuck round a hub that spins: joint by joint this shook itself apart
        var w = new PhysicsWorld(new PhysicsSettings { Sleep = false, Gyroscopic = true, Clumps = true, Field = new UniformField(Vec3d.Zero, Vec3d.Zero) });
        var hub = w.AddBody(Shape.Cylinder(0.2, 0.3), Vec3d.Zero, Wood, 60);
        var boards = new List<Body>();
        for (int i = 0; i < 12; i++)
        {
            Quatd q = QMath.AxisAngle(Vec3d.Right, i * KMath.PI / 6);
            var b = w.AddBody(Shape.Box(new Vec3d(0.3, 0.4, 0.02)), q.Rotate(new Vec3d(0, 0.7, 0)), Wood, 1, q);
            w.Connect(JointKind.Fixed, hub, b, b.Position, Vec3d.Right);
            boards.Add(b);
        }

        var spin = new Vec3d(6, 0, 0);
        foreach (var b in w.Bodies)
        {
            b.AngularVelocity = spin;
            b.Velocity = Vec3d.Cross(spin, b.Position);
        }

        double before = Energy(w);
        Worlds.Run(w, 4);
        foreach (var b in boards)
        {
            Assert.InRange(QMath.Len(b.Position - hub.Position), 0.6995, 0.7005);
        }

        Assert.InRange(Energy(w) / before, 0.95, 1.001);
    }

    private static double Energy(PhysicsWorld w)
    {
        double e = 0;
        foreach (var b in w.Bodies)
        {
            e += b.KineticEnergy;
        }

        return e;
    }

    [Fact]
    public void A_firm_servo_holds_a_heavy_arm_through_a_tiny_pin()
    {
        static double Sag(bool firm)
        {
            var w = World();
            var post = w.AddStatic(Shape.Box(new Vec3d(0.05, 0.05, 0.05)), new Vec3d(0, 2, 0), Wood);
            var pin = w.AddBody(Shape.Box(new Vec3d(0.03, 0.03, 0.03)), new Vec3d(0, 2, 0), Wood, 0.2);
            var arm = w.AddBody(Shape.Box(new Vec3d(0.05, 0.05, 0.6)), new Vec3d(0, 2, 0.6), Wood, 20);
            w.Connect(JointKind.Fixed, pin, arm, new Vec3d(0, 2, 0), Vec3d.Right);
            var servo = w.Connect(JointKind.Motor, post, pin, new Vec3d(0, 2, 0), Vec3d.Right);
            servo.Servo = true;
            servo.MotorSpeed = 6;
            servo.MotorTorque = 400;
            servo.Firm = firm;
            Worlds.Run(w, 2);
            return 2 - arm.Position.Y;
        }

        Assert.InRange(Sag(true), -0.02, 0.02);
    }

    [Fact]
    public void A_block_that_grows_under_a_ball_throws_it_and_harder_the_faster_it_grows()
    {
        static double Top(double rate)
        {
            var w = new PhysicsWorld(new PhysicsSettings { Sleep = false, EvenGrowth = true, EscapeSpeed = 3 });
            w.SetLand(new Land(64, 64, 1, -32, -32, -10, (10, 1)));
            w.Energy.MaxRatePerSecond[(int)Channel.Space] = rate;
            w.Energy.StrainSmoothing = 0.03;
            var block = w.AddBody(Shape.Box(new Vec3d(0.3, 0.3, 0.3)), new Vec3d(0, 0.3, 0), Wood, 40);
            var ball = w.AddBody(Shape.Sphere(0.15), new Vec3d(0, 0.75, 0), Wood, 2);
            w.Energy.Infuse(w.Energy.AddSource(0, 0, 90, 0), block, Channel.Space, 90);
            Worlds.Run(w, 0.5);
            w.Energy.Clamp(block, 0.8);
            double top = 0;
            for (int i = 0; i < 240; i++)
            {
                w.Step();
                top = KMath.Max(top, ball.Position.Y);
            }

            return top;
        }

        double slow = Top(1), fast = Top(14);
        Assert.InRange(slow, 1, 2.2);
        Assert.True(fast > slow + 1, $"grown fast it throws the ball to {fast:F1} m, slowly to {slow:F1} m");
    }

    [Fact]
    public void Things_put_inside_each_other_ease_apart_and_are_not_shot_out()
    {
        var w = new PhysicsWorld(new PhysicsSettings { Sleep = false, EscapeSpeed = 3, Field = new UniformField(Vec3d.Zero, Vec3d.Zero) });
        var a = w.AddBody(Shape.Box(new Vec3d(0.5, 0.5, 0.5)), Vec3d.Zero, Wood, 10);
        var b = w.AddBody(Shape.Box(new Vec3d(0.5, 0.5, 0.5)), new Vec3d(0.3, 0, 0), Wood, 10);
        double fastest = 0;
        for (int i = 0; i < 240; i++)
        {
            w.Step();
            fastest = KMath.Max(fastest, KMath.Max(QMath.Len(a.Velocity), QMath.Len(b.Velocity)));
        }

        Assert.True(QMath.Len(b.Position - a.Position) > 0.97, $"they come apart: {QMath.Len(b.Position - a.Position):F2} m");
        Assert.True(fastest < 6, $"at {fastest:F1} m/s at most");
    }

    [Fact]
    public void A_raft_tipped_on_its_side_comes_back_level()
    {
        var w = new PhysicsWorld(new PhysicsSettings { Sleep = false });
        var water = new Water(16, 16, 1, -8, -8) { MostDrag = 0.3, Rights = true };
        water.SetFlatGround(-2);
        for (int x = 0; x < 16; x++)
        {
            for (int z = 0; z < 16; z++)
            {
                water.AddVolume(x - 7.5, z - 7.5, 2);
            }
        }

        w.SetWater(water);
        var raft = w.AddBody(Shape.Box(new Vec3d(1, 0.12, 1.5)), new Vec3d(0, 0.1, 0), new PhysMaterial(300), rotation: QMath.AxisAngle(Vec3d.Forward, 0.9));
        Worlds.Run(w, 8);
        Assert.True(KMath.Abs(raft.Rotation.Rotate(Vec3d.Up).Y) > 0.98, $"it lies at {raft.Rotation.Rotate(Vec3d.Up).Y:F2}");
        Assert.InRange(raft.Position.Y, -0.2, 0.2);
    }

    [Fact]
    public void A_settled_body_shows_its_clamp_at_once_and_a_drained_one_shows_nothing()
    {
        var w = World(gravity: false);
        var b = w.AddBody(Shape.Sphere(0.2), Vec3d.Zero, Wood, 4);
        int bank = w.Energy.AddSource(0, 0, 60, 0);
        w.Energy.Infuse(bank, b, Channel.Space, 60);
        w.Energy.Clamp(b, 1);
        w.Energy.Settle(b);
        double big = b.SizeScale;
        Worlds.Run(w, 1);
        Assert.InRange(b.SizeScale, big - 0.01, big + 0.01);
        Assert.True(big > 1.5, $"size {big:F2}");
        Assert.Equal(60, w.Energy.Drain(bank, b, Channel.Space));
        Worlds.Run(w, 4);
        Assert.InRange(b.SizeScale, 0.99, 1.01);
        Assert.Equal(60, w.Energy.Total(Channel.Space), 6);
    }
}
