using Koto.Math;
using Koto.NetTest.Bots;
using Koto.Sim;

namespace Koto.NetTest.Tests;

/// <summary>
/// Bars for the autopilot: a bot reaches where it is sent, digs and raises the strokes it is told, its shots at a
/// moving target hit when its aim is true, and the same seed and views give the same inputs bit for bit.
/// </summary>
public class BotBars
{
    /// <summary>
    /// A toy world standing in for M6's client: the bot moves at walking or driving speed, targets circle, and a
    /// shot "looks like a hit" if the ray (hitscan) or the projectile passes within half a metre of the target.
    /// </summary>
    private sealed class Playground(Vec3d start, double projectileSpeed = 0) : IBotHost
    {
        private const double Dt = 1.0 / 120;
        private long _tick;
        private Vec3d _pos = start;

        public List<BotInput> Inputs { get; } = [];

        public List<string> Acts { get; } = [];

        public int Hits { get; private set; }

        public int Shots { get; private set; }

        public Vec3d Position => _pos;

        private BotTarget Target(long tick)
        {
            double w = 4.0 / 6.0; // 4 m/s on a 6 m circle
            double a = w * tick * Dt;
            var p = new Vec3d(6 * KMath.Cos(a), 1.5, -25 + (6 * KMath.Sin(a)));
            var v = new Vec3d(-4 * KMath.Sin(a), 0, 4 * KMath.Cos(a));
            return new BotTarget("target-1", p, v);
        }

        public BotView Observe() => new(_tick, _pos, [Target(_tick), new BotTarget("rock", new Vec3d(0, 0, -5), Vec3d.Zero)]);

        public void Apply(in BotInput input)
        {
            Inputs.Add(input);
            if (input.Act is not null)
            {
                Acts.Add(input.Act);
            }

            double speed = (input.Buttons & BotButtons.Drive) != 0 ? 12 : 4;
            _pos = _pos.AddScaled(input.Move, speed * Dt);
            if ((input.Buttons & BotButtons.Fire) != 0)
            {
                Shots++;
                Assert.Equal("target-1", input.Target);
                Assert.Equal(Shots, input.Shot);
                if (Hit(input.Aim))
                {
                    Hits++;
                }
            }

            _tick++;
        }

        private bool Hit(Vec3d aim)
        {
            Vec3d dir = (aim - _pos).Normalized;
            if (projectileSpeed <= 0)
            {
                Vec3d to = Target(_tick).Position - _pos;
                Vec3d off = to - (dir * Vec3d.Dot(to, dir));
                return off.Length < 0.5;
            }

            Vec3d p = _pos;
            for (long t = _tick; t < _tick + (120 * 5); t++)
            {
                p = p.AddScaled(dir, projectileSpeed * Dt);
                if ((p - Target(t + 1).Position).Length < 0.5)
                {
                    return true;
                }
            }

            return false;
        }
    }

    private static BotScript Script(string json) => BotScript.Read("{ \"format\": \"koto.bot/0\", \"name\": \"bar\", \"steps\": " + json + " }");

    private static Playground Run(BotScript script, uint seed, Vec3d start, int ticks, double projectileSpeed = 0)
    {
        var host = new Playground(start, projectileSpeed);
        var brain = new BotBrain(script, seed);
        for (int i = 0; i < ticks && !brain.Done; i++)
        {
            BotRunner.Tick(brain, host);
        }

        return host;
    }

    [Fact]
    public void GotoArrivesAndDrivingIsFaster()
    {
        BotScript walk = Script("""[ { "do": "goto", "to": [0, 0, 30], "within": 1 } ]""");
        BotScript drive = Script("""[ { "do": "goto", "to": [0, 0, 30], "within": 1, "mode": "drive" } ]""");
        Playground w = Run(walk, 1, Vec3d.Zero, 120 * 60);
        Playground d = Run(drive, 1, Vec3d.Zero, 120 * 60);
        Assert.True((w.Position - new Vec3d(0, 0, 30)).Length <= 1.01);
        Assert.True(d.Inputs.Count < w.Inputs.Count / 2, $"drive {d.Inputs.Count} ticks, walk {w.Inputs.Count}");
        Assert.Equal(["walk"], w.Acts);
        Assert.Equal(["drive"], d.Acts);
    }

    [Fact]
    public void DigAndRaiseDoTheirStrokes()
    {
        BotScript s = Script("""
            [ { "do": "dig", "to": [0, 0, 5], "toward": [0, 0, 15], "strokes": 12, "interval": 0.5 },
              { "do": "raise", "to": [5, 0, 5], "strokes": 8, "interval": 0.25 } ]
            """);
        Playground p = Run(s, 1, Vec3d.Zero, 120 * 60);
        Assert.Equal(12, p.Acts.Count(a => a == "dig"));
        Assert.Equal(8, p.Acts.Count(a => a == "raise"));
        Assert.Equal(12, p.Inputs.Count(i => (i.Buttons & BotButtons.Dig) != 0));
        Assert.Equal(8, p.Inputs.Count(i => (i.Buttons & BotButtons.Raise) != 0));

        // strokes are an interval apart
        long[] dig = [.. p.Inputs.Where(i => (i.Buttons & BotButtons.Dig) != 0).Select(i => i.Tick)];
        Assert.All(dig.Zip(dig.Skip(1)), pair => Assert.Equal(60, pair.Second - pair.First));
    }

    [Fact]
    public void TrueAimHitsAMovingTarget()
    {
        BotScript s = Script("""[ { "do": "shoot", "targets": "target-", "shots": 20, "interval": 1 } ]""");
        Playground p = Run(s, 1, Vec3d.Zero, 120 * 60);
        Assert.Equal(20, p.Shots);
        Assert.Equal(20, p.Hits);
    }

    [Fact]
    public void ProjectilesAreLedOntoAMovingTarget()
    {
        BotScript led = Script("""[ { "do": "shoot", "targets": "target-", "shots": 20, "interval": 1, "projectileSpeed": 60 } ]""");
        BotScript unled = Script("""[ { "do": "shoot", "targets": "target-", "shots": 20, "interval": 1 } ]""");
        Assert.Equal(20, Run(led, 1, Vec3d.Zero, 120 * 60, projectileSpeed: 60).Hits);

        // aiming where the target is now (no lead) misses most shots: the bar would catch a broken lead
        Assert.True(Run(unled, 1, Vec3d.Zero, 120 * 60, projectileSpeed: 60).Hits < 5);
    }

    [Fact]
    public void AimErrorMissesSomeButNotAll()
    {
        BotScript s = Script("""[ { "do": "shoot", "targets": "target-", "shots": 200, "interval": 0.1, "aimError": 0.02 } ]""");
        Playground p = Run(s, 3, Vec3d.Zero, 120 * 60);
        Assert.Equal(200, p.Shots);
        Assert.InRange(p.Hits, 20, 180);
    }

    private static string InputHash(uint seed)
    {
        BotScript s = BotScript.Read(Repo.Text("nettest/bots/m7-player.kbot"));
        Playground p = Run(s, seed, new Vec3d(8, 0, 0), 120 * 400);
        var h = new StateHasher();
        foreach (BotInput i in p.Inputs)
        {
            i.HashInto(ref h);
        }

        return h.Hex;
    }

    [Fact]
    public void SameSeedSameInputs()
    {
        Assert.Equal(InputHash(5), InputHash(5));
        Assert.NotEqual(InputHash(5), InputHash(6));
    }

    [Fact]
    public void TheM7PlayerScriptDoesEverythingTheTestAsks()
    {
        BotScript s = BotScript.Read(Repo.Text("nettest/bots/m7-player.kbot"));
        var host = new Playground(new Vec3d(8, 0, 0));
        var brain = new BotBrain(s, 9);
        int loops = 0;
        int last = 0;
        for (int i = 0; i < 120 * 900 && loops < 2; i++)
        {
            BotRunner.Tick(brain, host);
            if (brain.StepIndex < last)
            {
                loops++;
            }

            last = brain.StepIndex;
        }

        Assert.Equal(2, loops);
        Assert.False(brain.Done);
        Assert.Contains("drive", host.Acts);
        Assert.Contains("walk", host.Acts);
        Assert.Contains("dig", host.Acts);
        Assert.Contains("raise", host.Acts);
        Assert.Equal(20, host.Shots);
    }
}
