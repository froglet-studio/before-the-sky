using Koto.Math;
using Koto.Physics;

namespace Koto.Physics.Tests;

/// <summary>
/// The energy-field layer's law, held to the browser lab's readings (<c>labs/contraptions</c>, rounds 4 and 5): what a
/// body holds shows only as far as it is strained; a material takes each channel in its own measure and keeps it for
/// its own time; a clamp holds any strain and the hand is a force. Plain names only.
/// </summary>
public class FieldLawBars
{
    // the lab's stuffs: density, give (Pa at full strain), take (charge, mass, space, time), hold
    private static PhysMaterial Stuff(double density, double give, double c, double m, double s, double t, double hold = 1) =>
        new(density, FieldResponse: 1, Give: give, TakeCharge: c, TakeMass: m, TakeSpace: s, TakeTime: t, Hold: hold);

    private static readonly PhysMaterial Timber = Stuff(500, 2e5, 0.15, 1, 0.7, 0.7);
    private static readonly PhysMaterial Lead = Stuff(11340, 3e5, 0.3, 1.25, 0.2, 0.3, 0.4);
    private static readonly PhysMaterial Steel = Stuff(7850, 3e6, 0.8, 1, 0.3, 0.3);
    private static readonly PhysMaterial Copper = Stuff(8960, 1e6, 1, 0.6, 0.4, 0.4);
    private static readonly PhysMaterial Glass = Stuff(2500, 2e5, 0.5, 0.4, 0.4, 1, 0.1);
    private static readonly PhysMaterial Felt = Stuff(300, 5e3, 0.3, 0.3, 1, 0.6, 2);
    private static readonly PhysMaterial Reed = Stuff(150, 2e4, 0.15, 0.3, 1, 0.6, 10);
    private static readonly PhysMaterial Clay = Stuff(1900, 1e5, 0.2, 0.6, 0.5, 1, 0.1);

    private static PhysicsWorld Space() => new(new PhysicsSettings { Field = new UniformField(Vec3d.Zero, Vec3d.Zero) });

    private static Body Block(PhysicsWorld w, PhysMaterial m, double x, double half = 0.25) =>
        w.AddBody(Shape.Box(new Vec3d(half, half, half)), new Vec3d(x, 0, 0), m);

    private static Body Infused(PhysicsWorld w, PhysMaterial m, double x, Channel c, double units = 60)
    {
        var b = Block(w, m, x);
        int crystal = w.Energy.AddSource(units, units, units, units);
        w.Energy.Infuse(crystal, b, c, units);
        return b;
    }

    [Fact]
    public void At_rest_what_a_body_holds_shows_nothing()
    {
        var w = Space();
        var b = Block(w, Timber, 0);
        int crystal = w.Energy.AddSource(60, 60, 60, 60);
        foreach (Channel c in Enum.GetValues<Channel>())
        {
            w.Energy.Infuse(crystal, b, c, 60);
        }

        double m0 = b.Mass;
        Worlds.Run(w, 2);
        Assert.Equal(m0, b.Mass, 9);
        Assert.Equal(1, b.SizeScale, 12);
        Assert.Equal(1, b.ClockRate, 12);
        Assert.Equal(0, b.Charge, 12);
    }

    [Fact]
    public void Stretched_it_shows_more_and_squeezed_less_by_exp_of_rate_times_units_times_strain()
    {
        var w = Space();
        var b = Infused(w, Timber, 0, Channel.Mass);
        double m0 = b.Mass;
        w.Energy.LeakPerSecond[1] = 0;
        w.Energy.Clamp(b, 1);
        Worlds.Run(w, 3);
        Assert.Equal(KMath.Exp(0.03 * 60), b.Mass / m0, 6); // the lab's ×6.05
        w.Energy.Clamp(b, -1);
        Worlds.Run(w, 3);
        Assert.Equal(KMath.Exp(-0.03 * 60), b.Mass / m0, 6);
        w.Energy.Clamp(b, 0.5);
        Worlds.Run(w, 3);
        Assert.Equal(KMath.Exp(0.03 * 60 * 0.5), b.Mass / m0, 6);
        w.Energy.Release(b);
        Worlds.Run(w, 3);
        Assert.Equal(1, b.Mass / m0, 6);
    }

    [Fact]
    public void Each_material_takes_each_channel_in_its_own_measure_as_the_lab_measured()
    {
        var w = Space();
        for (int c = 0; c < 4; c++)
        {
            w.Energy.LeakPerSecond[c] = 0;
        }

        // the first lab's signatures: lead drinks mass, felt swells with space, glass and fired clay keep time
        var leadM = Infused(w, Lead, 0, Channel.Mass);
        var feltM = Infused(w, Felt, 2, Channel.Mass);
        var feltS = Infused(w, Felt, 4, Channel.Space);
        var leadS = Infused(w, Lead, 6, Channel.Space);
        var glassT = Infused(w, Glass, 8, Channel.Time);
        var clayT = Infused(w, Clay, 10, Channel.Time);
        var leadT = Infused(w, Lead, 12, Channel.Time);
        double lead0 = leadM.Mass, felt0 = feltM.Mass;
        foreach (var b in w.Bodies)
        {
            w.Energy.Clamp(b, 1);
        }

        Worlds.Run(w, 4);
        Assert.InRange(leadM.Mass / lead0, 9.45 * 0.99, 9.45 * 1.01); // lab: ×9.45
        Assert.InRange(feltM.Mass / felt0, 1.67 * 0.97, 1.67 * 1.04); // lab: ×1.67
        Assert.InRange(feltS.SizeScale, 1.98 * 0.98, 1.98 * 1.05); // lab: ×1.98
        Assert.InRange(leadS.SizeScale, 1.15 * 0.99, 1.15 * 1.01); // lab: ×1.15
        Assert.InRange(glassT.ClockRate, 2.04 * 0.99, 2.04 * 1.01); // lab: ×2.04
        Assert.InRange(clayT.ClockRate, 2.04 * 0.99, 2.04 * 1.01);
        Assert.InRange(leadT.ClockRate, 1.24 * 0.99, 1.24 * 1.01); // lab: ×1.24
    }

    [Fact]
    public void Each_material_keeps_what_it_holds_for_its_own_time_and_a_seal_keeps_it_32_times_as_long()
    {
        var w = Space();
        var reed = Infused(w, Reed, 0, Channel.Space, 1000);
        var timber = Infused(w, Timber, 2, Channel.Space, 1000);
        var clay = Infused(w, Clay, 4, Channel.Space, 1000);
        var sealedTimber = Infused(w, Timber, 6, Channel.Space, 1000);
        sealedTimber.Door = -1;
        Assert.Equal(23.1, w.Energy.HalfLife(reed, Channel.Space), 1); // the lab's 23 s
        Assert.Equal(231.0, w.Energy.HalfLife(timber, Channel.Space), 0); // 3.9 min
        Assert.InRange(w.Energy.HalfLife(clay, Channel.Space), 2300, 2320); // 39 min
        Assert.InRange(w.Energy.HalfLife(sealedTimber, Channel.Space), 32 * 230.5, 32 * 231.5);
        Worlds.Run(w, 23.1);
        Assert.InRange(w.Energy.HeldBy(reed, Channel.Space), 495, 505);
        Assert.InRange(w.Energy.HeldBy(timber, Channel.Space), 930, 936);
        Assert.InRange(w.Energy.HeldBy(clay, Channel.Space), 992, 994);
        Assert.InRange(w.Energy.HeldBy(sealedTimber, Channel.Space), 997.5, 998.5);
        foreach (Channel c in Enum.GetValues<Channel>())
        {
            Assert.Equal(w.Energy.Created(c), w.Energy.Total(c), 6);
        }
    }

    [Fact]
    public void The_hand_is_a_force_soft_and_thin_things_answer_it_and_stiff_blocks_need_a_clamp()
    {
        var w = Space();
        var e = w.Energy;
        var felt = Infused(w, Felt, 0, Channel.Space);
        var timber = Infused(w, Timber, 2, Channel.Space);
        var steel = Block(w, Steel, 4);
        var rod = w.AddBody(Shape.Box(new Vec3d(0.5, 0.05, 0.05)), new Vec3d(8, 0, 0), Copper);

        // half-metre blocks: felt in full, timber 5%, steel a third of a percent (the lab's readings)
        Assert.Equal(1, e.HandReach(felt, false), 12);
        Assert.Equal(2500 / (2e5 * 0.25), e.HandReach(timber, false), 12);
        Assert.Equal(2500 / (3e6 * 0.25), e.HandReach(steel, false), 12);

        // a thin copper rod: stretch a quarter of the way, bend in full (a bend is a lever over its length)
        Assert.Equal(0.25, e.HandReach(rod, false), 12);
        Assert.Equal(1, e.HandReach(rod, true), 12);

        e.Grip(felt, 1);
        e.Grip(timber, 1);
        Worlds.Run(w, 3);
        Assert.True(felt.SizeScale > 1.9, $"felt ×{felt.SizeScale:F2}");
        Assert.True(timber.SizeScale < 1.06, $"timber ×{timber.SizeScale:F3}");
        Assert.Equal(0.05, timber.Strain, 6);

        // a clamp does what the hand cannot, and the hand cannot undo it
        e.Clamp(timber, 1);
        e.Grip(timber, -1);
        Worlds.Run(w, 3);
        Assert.True(timber.SizeScale > 1.6, $"clamped timber ×{timber.SizeScale:F2}");
        e.LetGo(felt);
        Worlds.Run(w, 3);
        Assert.Equal(1, felt.SizeScale, 6);
    }

    [Fact]
    public void A_bent_body_shows_charge_on_two_unlike_faces()
    {
        var w = Space();
        var bar = w.AddBody(Shape.Box(new Vec3d(0.8, 0.08, 0.1)), Vec3d.Zero, Copper);
        int crystal = w.Energy.AddSource(200);
        w.Energy.Infuse(crystal, bar, Channel.Charge, 200);
        w.Energy.LeakPerSecond[0] = 0;
        Worlds.Run(w, 1);
        Assert.Equal(0, w.Energy.FaceCharge(bar, 0), 12);
        w.Energy.Clamp(bar, 0, 1);
        Worlds.Run(w, 2);
        Assert.Equal(2e-4, w.Energy.FaceCharge(bar, 0), 9); // 200 units × 2 µC, half on each face
        Assert.Equal(-2e-4, w.Energy.FaceCharge(bar, 1), 9);
        Assert.Equal(0, bar.Charge, 12); // bent, not stretched: no net charge
        w.Energy.Clamp(bar, 1);
        Worlds.Run(w, 2);
        Assert.Equal(4e-4, bar.Charge, 9);
    }

    [Fact]
    public void A_falling_body_that_grows_heavy_gains_only_the_energy_the_layer_logs()
    {
        var w = new PhysicsWorld();
        var g = new Vec3d(0, -9.81, 0);
        var b = Infused(w, Timber, 0, Channel.Mass);
        b.Position = new Vec3d(0, 10, 0); // (from rest at height 0 a faller's energy is 0 whatever it weighs)
        Worlds.Run(w, 0.5);
        double e0 = w.KineticEnergy() + w.PotentialEnergy(g);
        w.Energy.Clamp(b, 1);
        double worst = 0;
        for (int t = 0; t < 240; t++)
        {
            w.Step();
            double e = w.KineticEnergy() + w.PotentialEnergy(g);
            worst = KMath.Max(worst, KMath.Abs(e - (e0 + w.Energy.EnergyAdded)));
        }

        Assert.True(b.Mass > 5 * 62.5, $"mass {b.Mass:F1}");
        Assert.True(KMath.Abs(w.Energy.EnergyAdded) > 100, "the layer should have logged the change");
        // (the rest is the integrator's own drift on a faller: half a percent covers it)
        Assert.True(worst < 0.005 * KMath.Abs(w.Energy.EnergyAdded), $"unlogged energy {worst:E2} J of {w.Energy.EnergyAdded:E2} J logged");
    }

    [Fact]
    public void Two_runs_of_the_same_clamps_and_grips_hash_the_same()
    {
        static ulong Run()
        {
            var w = Worlds.WithFlatLand();
            var a = w.AddBody(Shape.Box(new Vec3d(0.25, 0.25, 0.25)), new Vec3d(0, 2, 0), Felt);
            var b = w.AddBody(Shape.Box(new Vec3d(0.25, 0.25, 0.25)), new Vec3d(2, 2, 0), Lead);
            int crystal = w.Energy.AddSource(100, 100, 100, 100);
            w.Energy.Infuse(crystal, a, Channel.Space, 60);
            w.Energy.Infuse(crystal, b, Channel.Mass, 60);
            for (int t = 0; t < 600; t++)
            {
                if (t == 100)
                {
                    w.Energy.Grip(a, 1);
                    w.Energy.Clamp(b, 1);
                }

                if (t == 400)
                {
                    w.Energy.LetGo(a);
                    w.Energy.Clamp(b, -1);
                }

                w.Step();
            }

            return w.Hash();
        }

        Assert.Equal(Run(), Run());
    }
}
