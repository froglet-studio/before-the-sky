using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>
/// Lines: a body's state reaches other bodies only along a line aimed out of it. The line lends what its source
/// shows (mass, size, clock) to what lies along it. Each bar is a contraption someone would want to build.
/// </summary>
public class FieldLineBars
{
    private static readonly PhysMaterial Stone = new(2600, FieldResponse: 1);
    private static readonly PhysMaterial Felt = new(300, FieldResponse: 1, TakeMass: 0.3, TakeSpace: 1);
    private static readonly PhysMaterial Iron = new(7850, FieldResponse: 1, TakeMass: 1, TakeSpace: 0.3);

    private static PhysicsWorld World(bool gravity = false)
    {
        var w = new PhysicsWorld(new PhysicsSettings
        {
            Sleep = false,
            Field = gravity ? UniformField.Earth : new UniformField(Vec3d.Zero, Vec3d.Zero),
        });
        Still(w);
        return w;
    }

    /// <summary>No leak, so the numbers are exact.</summary>
    private static void Still(PhysicsWorld w)
    {
        for (int c = 0; c < 4; c++)
        {
            w.Energy.LeakPerSecond[c] = 0;
        }
    }

    /// <summary>A fixed stone that holds 60 units of a channel under a clamp, with a line aimed out of it.</summary>
    private static (Body Lamp, FieldLine Line) Lamp(PhysicsWorld w, Vec3d at, Vec3d aim, Channel c, double strain, bool confined = false)
    {
        var lamp = w.AddStatic(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), at, Stone);
        double[] amounts = new double[4];
        amounts[(int)c] = 60;
        w.Energy.Infuse(w.Energy.AddSource(amounts), lamp, c, 60);
        w.Energy.Clamp(lamp, strain);
        return (lamp, w.Energy.Aim(lamp, aim, confined));
    }

    [Fact]
    public void A_line_makes_a_far_boulder_light_enough_to_shove_and_it_is_heavy_again_when_the_line_is_cut()
    {
        var w = World();
        var (_, line) = Lamp(w, Vec3d.Zero, Vec3d.Right, Channel.Mass, -1);
        var boulder = w.AddBody(Shape.Sphere(0.4), new Vec3d(4, 0, 0), Stone, 500);
        Worlds.Run(w, 2);

        // the lamp shows exp(−0.03 × 60) of its own mass; at 4 m an open line lends half of that in the exponent
        Assert.InRange(boulder.Mass, 500 * KMath.Exp(-0.9) - 0.01, 500 * KMath.Exp(-0.9) + 0.01);
        Assert.Contains(boulder, line.Reached);

        for (int i = 0; i < 120; i++)
        {
            boulder.Force = new Vec3d(0, 0, 100);
            w.Step();
        }

        double light = boulder.Velocity.Z;
        Assert.InRange(light, 0.48, 0.5);

        double logged = w.Energy.EnergyAdded;
        line.Power = 0;
        Worlds.Run(w, 2);
        Assert.InRange(boulder.Mass, 499.99, 500.01);
        Assert.Equal(light, boulder.Velocity.Z, 9);

        // it kept its speed as it grew heavy: the energy that added is on the layer's log
        double gained = 0.5 * (500 - (500 * KMath.Exp(-0.9))) * light * light;
        Assert.InRange(w.Energy.EnergyAdded - logged, gained - 0.01, gained + 0.01);
    }

    [Fact]
    public void A_line_grows_what_it_points_at_and_leaves_alone_what_is_beside_or_behind_it()
    {
        var w = World();
        var (_, line) = Lamp(w, Vec3d.Zero, Vec3d.Right, Channel.Space, 1);
        var ahead = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(4, 0, 0), Felt);
        var beside = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(3, 0, 3), Felt);
        var behind = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(-4, 0, 0), Felt);
        Worlds.Run(w, 3);

        Assert.Equal(KMath.Exp(0.36), ahead.SizeScale, 5);
        Assert.Equal(1, beside.SizeScale);
        Assert.Equal(1, behind.SizeScale);
        Assert.Equal([ahead], line.Reached);
    }

    [Fact]
    public void Where_two_lines_cross_their_factors_multiply_and_different_channels_stack()
    {
        var w = World();
        Lamp(w, new Vec3d(-4, 0, 0), Vec3d.Right, Channel.Space, 1);
        Lamp(w, new Vec3d(0, 0, -4), new Vec3d(0, 0, 1), Channel.Space, 1);
        Lamp(w, new Vec3d(0, 4, 0), new Vec3d(0, -1, 0), Channel.Mass, -1);
        var crate = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), Vec3d.Zero, Stone, 100);
        Worlds.Run(w, 3);

        Assert.Equal(KMath.Exp(0.36) * KMath.Exp(0.36), crate.SizeScale, 5);
        Assert.InRange(crate.Mass, 100 * KMath.Exp(-0.9) - 0.01, 100 * KMath.Exp(-0.9) + 0.01);
    }

    [Fact]
    public void A_confined_line_reaches_far_where_an_open_one_has_faded()
    {
        var w = World();
        Lamp(w, Vec3d.Zero, Vec3d.Right, Channel.Space, 1);
        Lamp(w, new Vec3d(0, 0, 40), Vec3d.Right, Channel.Space, 1, confined: true);
        var open = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(30, 0, 0), Felt);
        var confined = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(30, 0, 40), Felt);
        Worlds.Run(w, 3);

        Assert.InRange(open.SizeScale, 1.01, 1.02);
        Assert.InRange(confined.SizeScale, 1.5, 1.6);

        // and the channel is narrow: a body a metre off its axis is missed
        var off = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(30, 1.5, 40), Felt);
        Worlds.Run(w, 1);
        Assert.Equal(1, off.SizeScale);
    }

    [Fact]
    public void What_a_line_lends_depends_on_what_the_target_is_made_of()
    {
        var w = World();
        Lamp(w, Vec3d.Zero, Vec3d.Right, Channel.Space, 1);
        var felt = w.AddBody(Shape.Box(new Vec3d(0.1, 0.1, 0.1)), new Vec3d(4, 0, 0.5), Felt);
        var iron = w.AddBody(Shape.Box(new Vec3d(0.1, 0.1, 0.1)), new Vec3d(4, 0, -0.5), Iron);
        var plain = w.AddBody(Shape.Box(new Vec3d(0.1, 0.1, 0.1)), new Vec3d(4, 0.5, 0), new PhysMaterial(1000));
        Worlds.Run(w, 3);

        Assert.True(felt.SizeScale > 1.4, $"felt takes size in full: ×{felt.SizeScale:F2}");
        Assert.InRange(iron.SizeScale, 1.1, 1.13);
        Assert.Equal(1, plain.SizeScale);
    }

    [Fact]
    public void A_ball_falling_down_a_slow_line_takes_twice_as_long_as_its_twin_beside_it()
    {
        var w = World(gravity: true);
        Lamp(w, Vec3d.Zero, Vec3d.Up, Channel.Time, -1, confined: true);
        var slow = w.AddBody(Shape.Sphere(0.2), new Vec3d(0, 12, 0), Stone);
        var free = w.AddBody(Shape.Sphere(0.2), new Vec3d(5, 12, 0), Stone);
        int slowTicks = 0, freeTicks = 0;
        for (int i = 0; i < 120 * 10 && (slow.Position.Y > 2 || free.Position.Y > 2); i++)
        {
            w.Step();
            slowTicks += slow.Position.Y > 2 ? 1 : 0;
            freeTicks += free.Position.Y > 2 ? 1 : 0;
        }

        Assert.InRange(freeTicks / 120.0, 1.40, 1.46);
        Assert.InRange((double)slowTicks / freeTicks, 1.7, 2.1);
        Assert.InRange(slow.ClockRate, 0.48, 0.56);
    }

    [Fact]
    public void A_line_turns_with_its_body_so_a_spinning_lamp_sweeps_its_target_once_a_turn()
    {
        var w = World();
        var lamp = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), Vec3d.Zero, Stone);
        w.Energy.Infuse(w.Energy.AddSource(0, 0, 60, 0), lamp, Channel.Space, 60);
        w.Energy.Clamp(lamp, 1);
        Worlds.Run(w, 2);
        var line = w.Energy.Aim(lamp, Vec3d.Right);
        lamp.AngularVelocity = new Vec3d(0, 2, 0);
        var target = w.AddBody(Shape.Sphere(0.2), new Vec3d(0, 0, 5), Felt);

        int reached = 0, sweeps = 0, ticks = 120 * 10;
        bool was = false;
        double biggest = 1;
        for (int i = 0; i < ticks; i++)
        {
            w.Step();
            bool now = line.Reached.Count > 0;
            reached += now ? 1 : 0;
            sweeps += now && !was ? 1 : 0;
            was = now;
            biggest = KMath.Max(biggest, target.SizeScale);
        }

        Assert.InRange(sweeps, 3, 4);
        Assert.InRange((double)reached / ticks, 0.05, 0.25);
        Assert.True(biggest > 1.05, $"the target swelled to ×{biggest:F2} as the line passed");

        // and it is its own size again once the line has moved on
        line.Power = 0;
        Worlds.Run(w, 1);
        Assert.Equal(1, target.SizeScale, 9);
    }

    [Fact]
    public void A_rock_that_sinks_floats_where_a_light_line_and_a_growing_line_cross_and_sinks_again_when_one_is_cut()
    {
        var w = Worlds.WithFlatLand();
        Still(w);
        w.Edit(new LandEdit(LandOp.Dig, LandForm.Box, new Vec3d(0, 0, 0), new Vec3d(2, 2, 20)));
        w.Step();
        var water = new Water(32, 32, 2, -32, -32);
        w.SetWater(water);
        water.AddVolume(0, 0, 160);
        Worlds.Run(w, 20);
        double surface = water.SurfaceAt(16, 16);

        var rock = w.AddBody(Shape.Sphere(0.3), new Vec3d(0, surface + 0.5, 1), new PhysMaterial(4000, FieldResponse: 1));
        var (_, light) = Lamp(w, new Vec3d(0, surface - 0.3, -3), new Vec3d(0, 0, 1), Channel.Mass, -1);
        var (_, grow) = Lamp(w, new Vec3d(0, surface - 0.3, 5), new Vec3d(0, 0, -1), Channel.Space, 1);
        light.Power = 0;
        grow.Power = 0;
        Worlds.Run(w, 10);
        Assert.InRange(rock.Position.Y, -2 + 0.29, -2 + 0.31);

        // either line alone leaves it denser than water
        light.Power = 1;
        Worlds.Run(w, 10);
        Assert.True(rock.Position.Y < -2 + 0.35, "lighter, it still sits on the bottom");
        light.Power = 0;
        grow.Power = 1;
        Worlds.Run(w, 10);
        Assert.True(rock.Submerged > 0.99 && rock.Position.Y < surface - 0.4, "bigger, it still sits under water");

        // both together: lighter and bigger, it comes up and floats
        light.Power = 1;
        Worlds.Run(w, 20);
        Assert.True(rock.Submerged < 0.9, $"it floats with {rock.Submerged:P0} under");
        Assert.True(rock.Position.Y > surface - 0.4, $"its centre is at {rock.Position.Y:F2} m, the surface at {surface:F2} m");

        grow.Power = 0;
        Worlds.Run(w, 10);
        Assert.InRange(rock.Position.Y, -2 + 0.29, -2 + 0.35);
    }

    [Fact]
    public void A_block_grown_by_a_line_between_two_glass_posts_snaps_them()
    {
        var w = World();
        var glass = new PhysMaterial(2500, Break: 5e7);
        var left = w.AddBody(Shape.Box(new Vec3d(0.05, 0.3, 0.1)), new Vec3d(-0.26, 0.3, 0), glass);
        var right = w.AddBody(Shape.Box(new Vec3d(0.05, 0.3, 0.1)), new Vec3d(0.26, 0.3, 0), glass);
        var a = Structure.Weld(w, left, null, new Vec3d(-0.26, 0, 0), 0.2, 0.02, 0.1);
        var b = Structure.Weld(w, right, null, new Vec3d(0.26, 0, 0), 0.2, 0.02, 0.1);
        var block = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.1)), new Vec3d(0, 0.35, 0), Felt);
        var (_, line) = Lamp(w, new Vec3d(0, 0.35, -4), new Vec3d(0, 0, 1), Channel.Space, 1);
        line.Power = 0;
        Worlds.Run(w, 1);
        Assert.False(a.Broken || b.Broken, "the posts stand while the block is its own size");

        line.Power = 1;
        Worlds.Run(w, 3);
        Assert.True(block.SizeScale > 1.3, $"the block grew to ×{block.SizeScale:F2}");
        Assert.True(a.Broken && b.Broken, "the growing block snapped both posts");
        Assert.Equal(0, a.PlasticTurn);
    }

    [Fact]
    public void A_world_of_lines_replays_to_the_same_hash()
    {
        static ulong Play()
        {
            var w = World(gravity: true);
            var lamp = w.AddBody(Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(0, 5, 0), Stone);
            w.Energy.Infuse(w.Energy.AddSource(0, 60, 60, 60), lamp, Channel.Space, 60);
            w.Energy.Clamp(lamp, 1);
            w.Energy.Aim(lamp, new Vec3d(1, -1, 0));
            lamp.AngularVelocity = new Vec3d(0.3, 1, 0);
            for (int i = 0; i < 6; i++)
            {
                w.AddBody(Shape.Sphere(0.2), new Vec3d(1 + i, 6 - i, 0.1 * i), i % 2 == 0 ? Felt : Iron);
            }

            Worlds.Run(w, 3);
            return w.Hash();
        }

        Assert.Equal(Play(), Play());
    }
}
