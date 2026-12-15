using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>P7: the narrow door for gadgets, the no-free-energy bar, and the energy layer's ledger.</summary>
public class EffectBars
{
    /// <summary>
    /// A busy closed world in plain gravity: balls bouncing on the ground and on each other, a pendulum, a hinged
    /// plank, crates tumbling. Its mechanical energy may only fall, except by what the logged effects add.
    /// </summary>
    [Fact]
    public void No_free_energy_except_what_logged_effects_add()
    {
        var w = Worlds.WithFlatLand();
        var g = new Vec3d(0, -9.81, 0);
        uint s = 5;
        for (int i = 0; i < 12; i++)
        {
            var b = w.AddBody(Shape.Sphere(0.3), new Vec3d((i % 4) - 1.5, 2 + (i / 4 * 1.5), (Koto.Sim.Mulberry32.Next(ref s) * 2) - 1), new PhysMaterial(800, Restitution: 0.7));
            b.Velocity = new Vec3d((Koto.Sim.Mulberry32.Next(ref s) * 4) - 2, 0, (Koto.Sim.Mulberry32.Next(ref s) * 4) - 2);
        }

        for (int i = 0; i < 3; i++)
        {
            var c = w.AddBody(Shape.Box(new Vec3d(0.3, 0.3, 0.3)), new Vec3d(4, 1 + i, 0), Worlds.Wood, null, QMath.AxisAngle(new Vec3d(1, 1, 0).Normalized, i));
            c.AngularVelocity = new Vec3d(0, 2, 1);
        }

        var bob = w.AddBody(Shape.Sphere(0.2), new Vec3d(-6, 4, 0), null, 5);
        var rope = w.Connect(JointKind.Rope, bob, null, new Vec3d(-6, 4, 0));
        rope.AnchorB = new Vec3d(-4, 6, 0);
        rope.RestLength = KMath.Sqrt(8);
        var plank = w.AddBody(Shape.Box(new Vec3d(1, 0.05, 0.2)), new Vec3d(-1, 6, 6), Worlds.Wood);
        w.Connect(JointKind.Hinge, plank, null, new Vec3d(-2, 6, 6), Vec3d.Forward);

        double e0 = w.KineticEnergy() + w.PotentialEnergy(g);
        double worst = 0;
        var target = w.Bodies[0];
        for (int t = 0; t < 120 * 20; t++)
        {
            // gadgets: every 2 s lift a ball 3 m (adds energy, logged), every 3 s stop one (takes it away, logged)
            if (t % 240 == 0)
            {
                Assert.True(w.Effects.Teleport(target, target.Position + new Vec3d(0, 3, 0), 1));
            }

            if (t % 360 == 0)
            {
                w.Effects.Hold(w.Bodies[3], 30, 1);
            }

            w.Step();
            double e = w.KineticEnergy() + w.PotentialEnergy(g);
            worst = KMath.Max(worst, e - (e0 + w.Effects.EnergyAdded));
        }

        Assert.True(w.Effects.EnergyAdded > 100, "the effects should have added energy");
        Assert.True(worst < 0.001 * e0 + 1, $"energy rose {worst:F3} J above what effects added (start {e0:F1} J)");
    }

    [Fact]
    public void An_effect_that_cannot_be_paid_for_is_refused_and_changes_nothing()
    {
        var w = new PhysicsWorld();
        var b = w.AddBody(Shape.Sphere(0.5), new Vec3d(0, 10, 0), null, 1);
        w.Effects.Balance = 3;
        Assert.True(w.Effects.Teleport(b, new Vec3d(0, 20, 0), 2));
        Assert.False(w.Effects.Teleport(b, new Vec3d(0, 30, 0), 2));
        Assert.Equal(20, b.Position.Y);
        Assert.Equal(1, w.Effects.Balance);
        Assert.Single(w.Effects.Log);
    }

    [Fact]
    public void Rewind_puts_a_body_back_where_it_was()
    {
        var w = new PhysicsWorld();
        var b = w.AddBody(Shape.Sphere(0.5), new Vec3d(0, 100, 0), null, 1);
        w.Effects.Track(b);
        Worlds.Run(w, 1);
        var p1 = b.Position;
        var v1 = b.Velocity;
        Worlds.Run(w, 1);
        Assert.True(w.Effects.Rewind(b, 120, 0));
        Assert.Equal(p1, b.Position);
        Assert.Equal(v1, b.Velocity);
    }

    [Fact]
    public void A_held_body_is_a_wall_until_the_hold_ends()
    {
        var w = new PhysicsWorld();
        var held = w.AddBody(Shape.Sphere(0.5), new Vec3d(0, 10, 0), null, 1);
        var faller = w.AddBody(Shape.Sphere(0.5), new Vec3d(0, 12, 0), null, 1);
        w.Effects.Hold(held, 240, 1);
        Worlds.Run(w, 1.5);
        Assert.Equal(10, held.Position.Y, 9);
        Assert.InRange(faller.Position.Y, 10.99, 11.01);
        Worlds.Run(w, 1);
        Assert.True(held.Position.Y < 9, "it falls once the hold ends");
    }

    [Fact]
    public void The_energy_layer_ledger_balances_while_bodies_charge_leak_and_are_removed()
    {
        var w = new PhysicsWorld();
        var layer = w.Energy;
        int crystal = layer.AddSource(10, 20, 30, 40);
        var bodies = Enumerable.Range(0, 6).Select(i => w.AddBody(Shape.Sphere(0.5), new Vec3d(i * 2, 0, 0), new PhysMaterial(1000, FieldResponse: 1), 1)).ToList();
        uint s = 1;
        for (int t = 0; t < 120 * 10; t++)
        {
            if (t % 30 == 0)
            {
                var b = bodies[(int)(Koto.Sim.Mulberry32.Next(ref s) * bodies.Count)];
                layer.Infuse(crystal, b, (Channel)(t / 30 % 4), 0.7);
            }

            if (t == 600)
            {
                w.RemoveBody(bodies[2]);
            }

            w.Step();
            foreach (Channel c in Enum.GetValues<Channel>())
            {
                Assert.Equal(layer.Created(c), layer.Total(c), 9);
            }
        }

        Assert.True(layer.Reservoir[0] > 0, "leaks should reach the reservoir");
    }

    [Fact]
    public void A_stretched_body_charged_in_time_runs_fast_and_charged_in_space_grows_and_both_fade()
    {
        var w = new PhysicsWorld(new PhysicsSettings { Field = new UniformField(Vec3d.Zero, Vec3d.Zero) });
        w.Energy.LeakPerSecond[2] = w.Energy.LeakPerSecond[3] = 0.1;
        int crystal = w.Energy.AddSource(0, 0, 60, 60);
        var b = w.AddBody(Shape.Sphere(0.5), Vec3d.Zero, new PhysMaterial(1000, FieldResponse: 1), 1);
        w.Energy.Infuse(crystal, b, Channel.Time, 60);
        w.Energy.Infuse(crystal, b, Channel.Space, 60);
        Worlds.Run(w, 1);
        Assert.Equal(1, b.ClockRate, 9);
        Assert.Equal(1, b.SizeScale, 9);
        w.Energy.Clamp(b, 1);
        Worlds.Run(w, 2);
        Assert.True(b.ClockRate > 1.4, $"clock {b.ClockRate:F2}");
        Assert.True(b.SizeScale > 1.4, $"size {b.SizeScale:F2}");
        Worlds.Run(w, 90);
        Assert.InRange(b.ClockRate, 1.0, 1.01);
        Assert.InRange(b.SizeScale, 1.0, 1.01);
    }
}
