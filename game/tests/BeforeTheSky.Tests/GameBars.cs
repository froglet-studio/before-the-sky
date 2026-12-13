using System.Diagnostics;
using BeforeTheSky.Sim;
using static Koto.Math.KMath;

namespace BeforeTheSky.Tests;

/// <summary>
/// The prototype's 32 game bars (checks/game.check.js), in C#: the sim's cost with a crowd, and whether missions
/// are winnable but not trivial, played by the autopilot over the same seeds with the same floors.
/// </summary>
public class GameBars
{
    private const double Dt = Plays.Dt;

    public static TheoryData<Pilot> Pilots => new(Defs.Pilots);

    public static TheoryData<string> Vehicles => new(CraftSpec.Keys);

    public static TheoryData<char> Elements => new('M', 'C', 'S', 'T');

    [Fact]
    public void StepWithTwentyFourFoesUnderHalfAMillisecond()
    {
        Mission m = Mission.Make(new MissionOptions { Seed = 3, Tier = 3, Pilot = Pilot.Charge });
        FoeType[] kinds = [FoeType.Melee, FoeType.Ranged, FoeType.Heavy];
        int k = 0;
        while (m.Foes.Count(static f => f.Alive) < 24)
        {
            FoeType t = kinds[k++ % 3];
            m.AddFoe(t, 100 + (k % 12 * 25), 120 + (Floor(k / 12.0) * 30));
        }

        var bot = new Bot();
        for (int i = 0; i < 240; i++)
        {
            m.Step(bot.Input(m, Dt), Dt);
        }

        const int n = 2400;
        long t0 = Stopwatch.GetTimestamp();
        for (int i = 0; i < n && !m.Over; i++)
        {
            m.Step(bot.Input(m, Dt), Dt);
        }

        double ms = Stopwatch.GetElapsedTime(t0).TotalMilliseconds / n;
        Assert.True(ms < 0.5, $"sim step with 24 foes: {ms:F3} ms (floor 0.5)");
    }

    [Theory]
    [MemberData(nameof(Pilots))]
    public void TierOneWinnable(Pilot pilot)
    {
        double w = Plays.Rate(Plays.Suite("tier1").Where(p => p.Options.Pilot == pilot));
        Assert.True(w >= 0.8, $"{pilot} tier 1: {Plays.Pct(w)}% (floor 80%)");
    }

    [Theory]
    [MemberData(nameof(Pilots))]
    public void TierThreeNotTrivial(Pilot pilot)
    {
        double w = Plays.Rate(Plays.Suite("tier3").Where(p => p.Options.Pilot == pilot));
        Assert.True(w is >= 0.3 and <= 0.85, $"{pilot} tier 3: {Plays.Pct(w)}% (floor 30–85%)");
    }

    private static double ExpRate(string suite, Pilot? pilot = null) =>
        Plays.Expeditions(suite).Where(e => pilot is null || e.Pilot == pilot).Average(static e => e.Won ? 1.0 : 0.0);

    // the per-pilot average, as the prototype sums it: w / 4 per pilot
    private static double PerPilot(string suite)
    {
        double sum = 0;
        foreach (Pilot p in Defs.Pilots)
        {
            sum += ExpRate(suite, p) / 4;
        }

        return sum;
    }

    [Theory]
    [MemberData(nameof(Pilots))]
    public void ExpeditionWinnableNotTrivial(Pilot pilot)
    {
        double w = ExpRate("base", pilot);
        Assert.True(w is >= 0.2 and <= 0.85, $"{pilot} expedition: {Plays.Pct(w)}% (floor 20–85%)");
    }

    [Fact]
    public void HardRoadWinnableAndNoEasier()
    {
        double hard = PerPilot("hard");
        double b = PerPilot("base");
        Assert.True(hard >= 0.15 && hard <= b + 0.05, $"hard road {Plays.Pct(hard)}% vs {Plays.Pct(b)}%");
    }

    [Fact]
    public void HeatThreeHarderButWinnable()
    {
        double hot = PerPilot("hot");
        double b = PerPilot("base");
        Assert.True(hot >= 0.1 && hot <= b - 0.15, $"heat 3 {Plays.Pct(hot)}% vs {Plays.Pct(b)}%");
    }

    /// <summary>Every second spell works: cast beside a foe, it does what its card says.</summary>
    [Theory]
    [MemberData(nameof(Elements))]
    public void VariantSpellWorks(char el)
    {
        var build = new Build();
        build.Variant.Add(el);
        Mission m = Mission.Make(new MissionOptions { Seed = 3, Tier = 2, Pilot = Pilot.Charge, Build = build });
        for (int i = 0; i < 1200; i++)
        {
            m.Step(new MissionInput { Throttle = 1 }, Dt);
        }

        m.Held.Add('O');
        Foe f = m.Foes.First(static x => x.Alive && x.Type != FoeType.Nest);
        f.X = m.Craft.P.X + 6;
        f.Z = m.Craft.P.Z + 6;
        double hp = f.Hp;
        Koto.Math.Vec3d p0 = m.Craft.P;
        bool ok = m.Act(el.ToString());
        bool did = el switch
        {
            'C' => m.Overload > 0,
            'T' => Hypot(m.Craft.P.X - p0.X, m.Craft.P.Z - p0.Z) > 1,
            _ => f.Hp < hp,
        };
        Assert.True(ok && did, $"variant {el}");
    }

    [Fact]
    public void ConvoyTierTwo()
    {
        double w = Plays.Rate(Plays.Suite("convoy"));
        Assert.True(w is >= 0.4 and <= 0.95, $"convoy tier 2: {Plays.Pct(w)}% (floor 40–95%)");
    }

    [Fact]
    public void RallyTierOneWinnable()
    {
        double w = Plays.Rate(Plays.Suite("rally1"));
        Assert.True(w >= 0.8, $"rally tier 1: {Plays.Pct(w)}% (floor 80%)");
    }

    [Fact]
    public void RallyTierThreeARealRace()
    {
        double w = Plays.Rate(Plays.Suite("rally3"));
        Assert.True(w is >= 0.25 and <= 0.85, $"rally tier 3: {Plays.Pct(w)}% (floor 25–85%)");
    }

    /// <summary>Shards at a haven: enough to buy something, not everything (the usual road, heat 0 and 3).</summary>
    [Fact]
    public void ShardsAtAHaven()
    {
        double[] all = [.. Plays.Expeditions("base").SelectMany(static e => e.HavenShards), .. Plays.Expeditions("hot").SelectMany(static e => e.HavenShards)];
        double avg = all.Sum() / System.Math.Max(1, all.Length);
        Assert.True(all.Length > 0 && avg is >= 10 and <= 60, $"shards at a haven: {avg:F1} (floor 10–60)");
    }

    [Theory]
    [MemberData(nameof(Vehicles))]
    public void EveryVehicleAFairPick(string vehicle)
    {
        double w = Plays.Rate(Plays.Suite("vehicles").Where(p => p.Options.Vehicle == vehicle));
        Assert.True(w is >= 0.25 and <= 0.85, $"{vehicle}, tier 3: {Plays.Pct(w)}% (floor 25–85%)");
    }

    [Theory]
    [MemberData(nameof(Pilots))]
    public void SurvivalMedianWave(Pilot pilot)
    {
        int[] waves = [.. Plays.Suite("survive").Where(p => p.Options.Pilot == pilot).Select(static p => p.Wave).Order()];
        Assert.True(waves[2] is >= 4 and <= 30, $"{pilot} survival: median wave {waves[2]} ({string.Join(' ', waves)})");
    }
}
