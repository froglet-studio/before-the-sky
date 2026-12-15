using System.Text.Json;
using BeforeTheSky.Sim;

namespace BeforeTheSky.Tests;

/// <summary>
/// Trace parity: every run the bars play reaches, tick by tick, the same state as the JS prototype, bit for bit.
/// The golden record is written by <c>node tools/koto-trace.js</c>; each hash chains every tick of a run.
/// </summary>
public class ParityBars
{
    public static TheoryData<string> MissionSuites => new("tier1", "tier3", "convoy", "rally1", "rally3", "vehicles", "survive");

    public static TheoryData<string> ExpeditionSuites => new("base", "hard", "hot");

    [Fact]
    public void GoldenRecordIsForTheseSeeds() => Assert.Equal(Plays.Seeds, Plays.Golden.GetProperty("seeds").GetInt32());

    [Fact]
    public void PhysicsRunsMatchTheJsSim()
    {
        const double dt = 1.0 / 120;
        var got = new Dictionary<string, string>();
        void Rec(string name, Craft c, Land land, Func<int, CraftInput> input, double secs)
        {
            uint h = TraceHash.Start;
            for (int i = 0; i < Koto.Math.KMath.Round(secs / dt); i++)
            {
                c.Step(land, input(i), dt);
                h = TraceHash.Craft(h, c);
            }

            got[name] = TraceHash.Hex(h);
        }

        var none = new CraftInput();
        var full = new CraftInput { Throttle = 1 };
        Rec("fall", Craft.Make(new CraftSpec(), new(256, 100, 256), 0), Land.Flat(-1000), _ => none, 1);
        foreach (string vk in CraftSpec.Keys)
        {
            CraftSpec s = CraftSpec.Of(vk);
            Rec($"{vk}.sag", Craft.Make(s, new(256, 1, 256), 0), Land.Flat(0), _ => none, 6);
            Rec($"{vk}.top", Craft.Make(s, new(256, 1, 20), 0), Land.Flat(0), _ => full, 41);
            Rec($"{vk}.brake", Craft.Make(s, new(256, 2.5, 256), 0), Land.Flat(0, 15), _ => none, 12);
            Craft e = Craft.Make(s, new(256, 3, 256), 0.3);
            e.W = new(0.6, 0.4, 0.8);
            e.V = new(1.5, 0, 2.5);
            Rec($"{vk}.energy", e, Land.Flat(0), _ => none, 20);
        }

        Land land = Land.Make(5);
        Rec("weave", Craft.Make(new CraftSpec(), new(256, land.H(256, 256) + 1.5, 256), 0), land,
            static i => new CraftInput { Throttle = 1, Steer = Koto.Math.KMath.Sin(i * 0.01), Handbrake = i % 600 < 40 }, 60);

        JsonElement runs = Plays.Golden.GetProperty("physics").GetProperty("runs");
        Assert.Equal(runs.GetArrayLength(), got.Count);
        foreach (JsonElement r in runs.EnumerateArray())
        {
            string name = r.GetProperty("name").GetString()!;
            Assert.Equal(r.GetProperty("hash").GetString(), got[name]);
        }
    }

    [Theory]
    [MemberData(nameof(MissionSuites))]
    public void MissionsMatchTheJsSim(string suite)
    {
        Played[] got = Plays.Suite(suite);
        JsonElement want = Plays.Golden.GetProperty("missions").GetProperty(suite);
        Assert.Equal(want.GetArrayLength(), got.Length);
        int i = 0;
        foreach (JsonElement w in want.EnumerateArray())
        {
            Played p = got[i++];
            string at = $"{suite} #{i}: seed {p.Options.Seed} tier {p.Options.Tier} {p.Options.Pilot} {p.Options.Kind} {p.Options.Vehicle}";
            Assert.Equal(w.GetProperty("seed").GetInt32(), p.Options.Seed);
            Assert.Equal(w.GetProperty("pilot").GetString(), p.Options.Pilot.ToString());
            Assert.True(w.GetProperty("hash").GetString() == p.Hash, $"{at}: hash {p.Hash}, JS {w.GetProperty("hash").GetString()}");
            Assert.Equal(w.GetProperty("ticks").GetInt32(), p.Ticks);
            Assert.Equal(w.GetProperty("won").GetBoolean(), p.Won);
            Assert.Equal(w.GetProperty("beat").GetInt32(), p.Beat);
        }
    }

    [Theory]
    [MemberData(nameof(ExpeditionSuites))]
    public void ExpeditionsMatchTheJsSim(string suite)
    {
        Expedition[] got = Plays.Expeditions(suite);
        JsonElement want = Plays.Golden.GetProperty("expeditions").GetProperty(suite);
        Assert.Equal(want.GetArrayLength(), got.Length);
        int i = 0;
        foreach (JsonElement w in want.EnumerateArray())
        {
            Expedition e = got[i++];
            string at = $"{suite}: {e.Pilot} seed {e.Seed}";
            Assert.Equal(w.GetProperty("pilot").GetString(), e.Pilot.ToString());
            Assert.Equal(w.GetProperty("seed").GetInt32(), e.Seed);
            string[] legs = [.. w.GetProperty("legs").EnumerateArray().Select(static x => x.GetString()!)];
            Assert.True(legs.SequenceEqual(e.Legs), $"{at}: legs {string.Join(' ', e.Legs)}, JS {string.Join(' ', legs)}");
            double[] shards = [.. w.GetProperty("havens").EnumerateArray().Select(static x => x.GetProperty("shards").GetDouble())];
            Assert.True(shards.SequenceEqual(e.HavenShards), $"{at}: shards differ");
            Assert.Equal(w.GetProperty("won").GetBoolean(), e.Won);
        }
    }

    /// <summary>The run stays plain data through a haven: it round-trips through JSON unchanged.</summary>
    [Fact]
    public void RunIsPlainData()
    {
        var opts = new JsonSerializerOptions { IncludeFields = true };
        int checkedHavens = 0;
        Plays.PlayRun(Pilot.Mass, 2, 0, false, r =>
        {
            string a = JsonSerializer.Serialize(r, opts);
            string b = JsonSerializer.Serialize(JsonSerializer.Deserialize<Run>(a, opts), opts);
            Assert.Equal(a, b);
            checkedHavens++;
        });
        Assert.True(checkedHavens > 0);
    }
}

/// <summary>Rule 1 for the game's sim: it references the engine's sim, maths and physics and the base library, nothing else.</summary>
public class GameArchitectureBars
{
    [Fact]
    public void TheGameSimStandsAlone()
    {
        // the game's assembly also holds its module, play systems and view (game/scripts/Play), which use the runtime, the
        // physics (itself only maths and sim) and System.Numerics; and Overland played together (game/scripts/Net), which
        // uses the net layer and the host page
        string[] allowed = ["System.Runtime", "System.Private.CoreLib", "System.Collections", "System.Linq", "Koto.Sim", "Koto.Math", "Koto.Physics", "Koto.Core", "Koto.Runtime", "System.Text.Json", "System.Numerics.Vectors", "System.Memory",
            "Koto.Net", "Koto.NetPlay", "Koto.NetTest"];
        string[] bad = [.. typeof(Mission).Assembly.GetReferencedAssemblies().Select(static r => r.Name!).Where(n => !allowed.Contains(n))];
        Assert.True(bad.Length == 0, "BeforeTheSky.Game references " + string.Join(", ", bad));

        // the sim itself (game/scripts/Sim) stays on the sim layer: no runtime, ECS or JSON
        string sim = Path.Combine(Root(), "game", "scripts", "Sim");
        string[] leaks = [.. Directory.GetFiles(sim, "*.cs").Where(static f => File.ReadAllLines(f).Any(static l => l.StartsWith("using Koto.Core", StringComparison.Ordinal) || l.StartsWith("using Koto.Physics", StringComparison.Ordinal) || l.StartsWith("using Koto.Runtime", StringComparison.Ordinal) || l.StartsWith("using System.Text.Json", StringComparison.Ordinal))).Select(Path.GetFileName)!];
        Assert.True(leaks.Length == 0, "the sim uses the runtime in " + string.Join(", ", leaks));

        // only the multiplayer kit (game/scripts/Net) touches the network; the sim and the single-player game never do
        string scripts = Path.Combine(Root(), "game", "scripts");
        string[] net = [.. Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories)
            .Where(static f => !f.Contains(Path.DirectorySeparatorChar + "Net" + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .Where(static f => File.ReadAllLines(f).Any(static l => l.StartsWith("using Koto.Net", StringComparison.Ordinal)))
            .Select(Path.GetFileName)!];
        Assert.True(net.Length == 0, "outside game/scripts/Net, the network is used in " + string.Join(", ", net));

        // the labs' sims (game/scripts/Labs) may use the physics, but never the runtime, ECS or JSON: play and view wrap them
        string labs = Path.Combine(Root(), "game", "scripts", "Labs");
        string[] labLeaks = [.. Directory.GetFiles(labs, "*.cs").Where(static f => File.ReadAllLines(f).Any(static l => l.StartsWith("using Koto.Core", StringComparison.Ordinal) || l.StartsWith("using Koto.Runtime", StringComparison.Ordinal) || l.StartsWith("using System.Text.Json", StringComparison.Ordinal))).Select(Path.GetFileName)!];
        Assert.True(labLeaks.Length == 0, "a lab uses the runtime in " + string.Join(", ", labLeaks));
    }

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Koto.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Koto.slnx not found");
    }
}
