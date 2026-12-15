using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>
/// Strength: every material breaks somewhere, and a metal yields first, so it bends and stays bent. Built things
/// are bodies welded together; each weld takes its strength from the material and its section.
/// </summary>
public class StrengthBars
{
    // a mild steel, a soft heavy metal and a glass, as plain numbers
    private static readonly PhysMaterial Steel = new(7850, Yield: 2.5e8, Break: 4e8, Stretch: 0.2);
    private static readonly PhysMaterial SoftMetal = new(11340, Yield: 1.2e7, Break: 1.8e7, Stretch: 0.3);
    private static readonly PhysMaterial Glass = new(2500, Break: 5e7);

    private const double Width = 0.05;

    /// <summary>
    /// A level beam 1 m long in four segments, its first end welded to the world. The weld to the world is its
    /// first weld, so the beam has four.
    /// </summary>
    private static Beam Cantilever(PhysicsWorld w, PhysMaterial m, double thickness = 0.01)
    {
        var from = new Vec3d(0, 5, 0);
        var beam = Structure.Beam(w, from, from + new Vec3d(1, 0, 0), Width, thickness, 4, m);
        var root = Structure.Weld(w, beam.Segments[0], null, from, Width, thickness, 0.25);
        return beam with { Welds = [root, .. beam.Welds] };
    }

    private static PhysicsWorld World() => new(new PhysicsSettings { Sleep = false });

    /// <summary>
    /// Press down on the beam's last segment for a while, easing the load on over the first half second: a load
    /// put on all at once strains a beam up to twice as hard for a moment, here as in a workshop.
    /// </summary>
    private static void Press(PhysicsWorld w, Beam beam, double newtons, double seconds)
    {
        var tip = beam.Segments[^1];
        int n = (int)KMath.Round(seconds * 120);
        for (int i = 0; i < n; i++)
        {
            tip.Force = new Vec3d(0, -newtons * KMath.Min(1, i / 60.0), 0);
            w.Step();
        }
    }

    /// <summary>The tip load at which the root of the cantilever reaches a moment, less the beam's own weight.</summary>
    private static double LoadFor(double moment, PhysMaterial m, double thickness = 0.01) =>
        (moment - (m.Density * Width * thickness * 1 * 9.81 * 0.5)) / 0.875;

    private static double YieldMoment(PhysMaterial m, double t) => m.Yield * Width * t * t / 4;

    [Fact]
    public void A_steel_beam_loaded_below_its_yield_keeps_its_shape()
    {
        var w = World();
        var beam = Cantilever(w, Steel);
        double start = beam.Segments[^1].Position.Y;
        Press(w, beam, 0.95 * LoadFor(YieldMoment(Steel, 0.01), Steel), 2);
        Assert.InRange(beam.Segments[^1].Position.Y, start - 0.01, start);
        Worlds.Run(w, 1);
        Assert.Equal(0, beam.Bend);
        Assert.Equal(4, beam.Intact);
        Assert.InRange(beam.Segments[^1].Position.Y, start - 0.002, start + 0.002);
    }

    [Fact]
    public void Past_its_yield_a_steel_beam_bends_and_stays_bent_when_the_load_comes_off()
    {
        var w = World();
        var beam = Cantilever(w, Steel);
        var tip = beam.Segments[^1];
        double start = tip.Position.Y;
        Press(w, beam, 1.15 * LoadFor(YieldMoment(Steel, 0.01), Steel), 2);
        double loaded = tip.Position.Y;
        Worlds.Run(w, 3);

        Assert.Equal(4, beam.Intact);
        Assert.True(beam.Bend > 0.2, $"it kept {beam.Bend:F3} rad of bend");
        Assert.True(start - tip.Position.Y > 0.15, $"the tip stayed {start - tip.Position.Y:F3} m down");
        Assert.InRange(tip.Position.Y, loaded - 0.01, loaded + 0.01);
        Assert.True(QMath.Len(tip.Velocity) < 0.01, $"still moving at {QMath.Len(tip.Velocity):F4} m/s");
    }

    [Fact]
    public void A_glass_beam_holds_below_its_break_and_snaps_above_it_without_bending()
    {
        double moment = Glass.Break * Width * 0.01 * 0.01 / 6;

        var w = World();
        var beam = Cantilever(w, Glass);
        Press(w, beam, 0.9 * LoadFor(moment, Glass), 2);
        Assert.Equal(4, beam.Intact);
        Assert.Equal(0, beam.Bend);

        Press(w, beam, 1.1 * LoadFor(moment, Glass), 2);
        Assert.True(beam.Welds[0].Broken, "it snaps at the root, where the moment is greatest");
        Assert.Equal(0, beam.Bend);
    }

    [Fact]
    public void A_beam_twice_as_thick_carries_four_times_the_load_before_it_bends()
    {
        double thin = LoadFor(YieldMoment(Steel, 0.01), Steel);

        var w = World();
        var thick = Cantilever(w, Steel, 0.02);
        Press(w, thick, 3 * thin, 2);
        Assert.Equal(0, thick.Bend);

        Press(w, thick, 1.1 * LoadFor(YieldMoment(Steel, 0.02), Steel, 0.02), 2);
        Assert.True(thick.Bend > 0.05, $"past four times the load it bent {thick.Bend:F3} rad");
    }

    [Fact]
    public void Bending_hardens_the_metal_and_bent_far_enough_it_breaks()
    {
        // a metal that can take 2% strain for good: a 2 cm beam in 25 cm segments breaks at half a radian
        var m = new PhysMaterial(7850, Yield: 2.5e8, Break: 4e8, Stretch: 0.02);
        var w = World();
        var beam = Cantilever(w, m, 0.02);
        var root = beam.Welds[0];
        Assert.Equal(0.5, root.BreakTurn, 9);

        Press(w, beam, 1.1 * LoadFor(YieldMoment(m, 0.02), m, 0.02), 2);
        Assert.Equal(4, beam.Intact);
        Assert.True(root.PlasticTurn > 0.02, $"the root bent {root.PlasticTurn:F3} rad");
        Assert.True(root.TorqueLimit > root.YieldTorque * 1.02, "a bent weld carries more than a fresh one");
        Assert.True(root.TorqueLimit < root.BreakTorque);

        bool yieldedFirst = false, broke = false;
        for (int i = 0; i < 600 && !broke; i++)
        {
            beam.Segments[^1].Force = new Vec3d(0, -2.2 * LoadFor(YieldMoment(m, 0.02), m, 0.02), 0);
            w.Step();
            yieldedFirst |= w.YieldedLastTick.Count > 0 && w.BrokenLastTick.Count == 0;
            broke = w.BrokenLastTick.Count > 0;
        }

        Assert.True(yieldedFirst, "it bends before it breaks");
        Assert.True(broke, "bent past its allowance it breaks");
        Assert.True(root.Broken && root.PlasticTurn >= 0.5, $"the root parted at {root.PlasticTurn:F3} rad");
    }

    [Fact]
    public void A_soft_metal_rod_pulled_past_its_yield_stays_longer_and_a_glass_rod_snaps()
    {
        // a rod hanging from the world, 2 cm square, pulled down at its free end
        static (PhysicsWorld W, Beam Rod) Hang(PhysMaterial m)
        {
            var w = World();
            var top = new Vec3d(0, 5, 0);
            var rod = Structure.Beam(w, top, top + new Vec3d(0, -0.75, 0), 0.02, 0.02, 3, m);
            var hook = Structure.Weld(w, rod.Segments[0], null, top, 0.02, 0.02, 0.25);
            return (w, rod with { Welds = [hook, .. rod.Welds] });
        }

        double area = 0.02 * 0.02;
        var (w, rod) = Hang(SoftMetal);
        double start = rod.Segments[^1].Position.Y;
        Press(w, rod, 0.9 * SoftMetal.Yield * area, 1);
        Assert.Equal(0, rod.Slip);

        Press(w, rod, 1.1 * SoftMetal.Yield * area, 1);
        Worlds.Run(w, 2);
        Assert.Equal(3, rod.Intact);
        Assert.True(rod.Slip > 0.005, $"it drew out {rod.Slip * 1000:F1} mm");
        Assert.True(start - rod.Segments[^1].Position.Y > 0.005, "and stayed longer with the pull gone");

        (w, rod) = Hang(Glass);
        Press(w, rod, 0.9 * Glass.Break * area, 1);
        Assert.Equal(3, rod.Intact);
        Press(w, rod, 1.1 * Glass.Break * area, 1);
        Assert.True(rod.Intact < 3, "the glass rod snaps");
        Assert.Equal(0, rod.Slip);
    }

    [Fact]
    public void A_weight_that_bends_its_beam_never_gains_energy_and_ends_with_less()
    {
        var w = World();
        var beam = Cantilever(w, SoftMetal);
        var tip = beam.Segments[^1];
        var block = w.AddBody(Shape.Box(new Vec3d(0.05, 0.05, 0.05)), tip.Position + new Vec3d(0, 0.055, 0), Steel);
        w.Connect(JointKind.Fixed, block, tip, tip.Position);
        var g = new Vec3d(0, -9.81, 0);
        double start = w.KineticEnergy() + w.PotentialEnergy(g), most = start;
        for (int i = 0; i < 120 * 4; i++)
        {
            w.Step();
            most = KMath.Max(most, w.KineticEnergy() + w.PotentialEnergy(g));
        }

        double end = w.KineticEnergy() + w.PotentialEnergy(g);
        Assert.True(beam.Bend > 0.3, $"the weight bent it {beam.Bend:F2} rad");
        Assert.True(most <= start + (0.001 * KMath.Abs(start - end)), $"energy rose {most - start:F3} J above its start");
        Assert.True(end < start - 10, $"bending took {start - end:F1} J");
    }

    [Fact]
    public void A_steel_crate_set_on_a_thin_steel_shelf_bends_it_for_good_and_a_wooden_one_leaves_it_straight()
    {
        // a shelf 1 m long, 30 cm wide and 5 mm thick: its end carries about 52 kg before it bends
        static (PhysicsWorld W, Beam Shelf, Body Crate) Load(PhysMaterial crate)
        {
            var w = World();
            var from = new Vec3d(0, 5, 0);
            var shelf = Structure.Beam(w, from, from + new Vec3d(1, 0, 0), 0.3, 0.005, 4, Steel);
            var root = Structure.Weld(w, shelf.Segments[0], null, from, 0.3, 0.005, 0.25);
            var body = w.AddBody(Shape.Box(new Vec3d(0.1, 0.1, 0.1)), new Vec3d(0.8, 5.0025 + 0.1 + 0.001, 0), crate);
            return (w, shelf with { Welds = [root, .. shelf.Welds] }, body);
        }

        var (w, shelf, crate) = Load(Worlds.Wood);
        Worlds.Run(w, 3);
        Assert.InRange(crate.Mass, 4.7, 4.9);
        Assert.Equal(0, shelf.Bend);
        Assert.InRange(crate.Position.Y, 5.09, 5.11);

        (w, shelf, crate) = Load(Steel);
        Worlds.Run(w, 3);
        Assert.InRange(crate.Mass, 62, 63);
        Assert.Equal(4, shelf.Intact);
        Assert.True(shelf.Bend > 0.3, $"the shelf kept {shelf.Bend:F2} rad of bend");
        Assert.True(crate.Position.Y < 4.5, "the crate slid off the bent shelf");
        Assert.True(shelf.Segments[^1].Position.Y < 4.8, $"the shelf's end stayed down at {shelf.Segments[^1].Position.Y:F2} m");
    }

    [Fact]
    public void A_bent_beam_replays_to_the_same_hash()
    {
        static ulong Play()
        {
            var w = World();
            var beam = Cantilever(w, Steel);
            Press(w, beam, 1.3 * LoadFor(YieldMoment(Steel, 0.01), Steel), 1);
            Worlds.Run(w, 1);
            return w.Hash();
        }

        Assert.Equal(Play(), Play());
    }
}
