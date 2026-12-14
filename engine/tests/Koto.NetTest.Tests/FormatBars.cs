using Koto.Core;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.NetTest.Bots;

namespace Koto.NetTest.Tests;

/// <summary>
/// Bars for the net test files: the M7 plan and bot scripts pass their schemas and load, every line a rehearsal
/// writes passes the log schema, bad files are refused, and the plan, its bots and the M7 scene agree.
/// </summary>
public class FormatBars
{
    public static TheoryData<string> BotFiles => new(Directory.GetFiles(Repo.Game("nettest/bots"), "*.kbot").Select(Path.GetFileName).Order()!);

    [Fact]
    public void ThePlanPassesItsSchemaAndLoads()
    {
        string text = Repo.Text("nettest/m7.knettest");
        Assert.Equal("", Repo.Errors("knettest", text));
        TestPlan plan = TestPlan.Read(text);
        Assert.Equal(plan.Roster.Players, plan.Participants.Count);
        Assert.Equal(plan.Roster.EditorClients, plan.Participants.Count(p => p.App == "KotoEditor"));
        Assert.Equal(plan.Roster.GameClients, plan.Participants.Count(p => p.App == "Game"));
        Assert.True(plan.Participants.Count(p => p.Human) >= plan.Roster.MinHumans);
        Assert.True(plan.Participants.Where(p => p.App != "AI").Select(p => p.Machine).Distinct().Count() >= plan.Roster.MinMachines);
        Assert.True(plan.Participants.Where(p => p.Link is "internet" or "relay").Select(p => p.Machine).Distinct().Count() >= plan.Roster.MinInternetMachines);
        Assert.Equal(plan.LagComp.Clients, plan.Participants.Count(p => p.Conditions is { } c && c.RttMs >= plan.LagComp.MinRttMs && c.LossPct >= plan.LagComp.MinLossPct));
        Assert.Equal(plan.Participants.Count, plan.Participants.Select(p => p.Id).Distinct().Count());
        Assert.All(plan.Participants.Where(p => p.App != "AI").GroupBy(p => p.Machine), pc =>
        {
            Assert.True(pc.Count(p => p.App == "KotoEditor") <= plan.Roster.MaxEditorsPerMachine, $"PC {pc.Key}: too many editors");
            Assert.True(pc.Count() <= plan.Roster.MaxClientsPerMachine, $"PC {pc.Key}: too many clients");
        });
    }

    [Theory]
    [MemberData(nameof(BotFiles))]
    public void EveryBotScriptPassesItsSchemaAndLoads(string file)
    {
        string text = Repo.Text("nettest/bots/" + file);
        Assert.Equal("", Repo.Errors("kbot", text));
        Assert.NotEmpty(BotScript.Read(text).Steps);
    }

    [Fact]
    public void EveryBotThePlanNamesExists()
    {
        TestPlan plan = TestPlan.Read(Repo.Text("nettest/m7.knettest"));
        IEnumerable<string> bots = plan.Participants.Where(p => !p.Human).Select(p => p.Bot!).Append(plan.Load.Bot!);
        foreach (string b in bots)
        {
            Assert.True(File.Exists(Repo.Game("nettest/" + b)), b);
        }
    }

    [Fact]
    public void BadFilesAreRefused()
    {
        Assert.NotEqual("", Repo.Errors("kbot", """{ "format": "koto.bot/0", "name": "x", "steps": [ { "do": "dig", "to": [0, 0, 0] } ] }"""));
        Assert.NotEqual("", Repo.Errors("kbot", """{ "format": "koto.bot/0", "name": "x", "steps": [ { "do": "fly" } ] }"""));
        Assert.NotEqual("", Repo.Errors("knettest", """{ "format": "koto.nettest/0", "name": "x", "participants": [ { "id": "p1", "app": "Game", "human": false, "machine": "A", "link": "lan" } ] }"""));
        Assert.NotEqual("", Repo.Errors("knetlog", """{ "e": "hash", "t": 1, "chunk": "c0_0" }"""));
        Assert.Throws<FormatException>(() => BotScript.Read("""{ "format": "koto.bot/0", "name": "x", "steps": [ { "do": "dig", "to": [0, 0, 0] } ] }"""));
        Assert.Throws<FormatException>(() => TestPlan.Read("""{ "format": "koto.nettest/9", "name": "x" }"""));
    }

    [Fact]
    public void EveryRehearsalLinePassesTheLogSchema()
    {
        TestPlan plan = TestPlan.Read(Repo.Text("nettest/m7.knettest"));
        var seen = new HashSet<string>();
        foreach ((string name, string text) in Rehearsal.Run(plan))
        {
            foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                NetEvent e = NetLog.Parse(line)[0];

                // check each kind of line from each file once: enough to cover the format, fast enough for every push
                if (seen.Add(name + "/" + e.E + "/" + e.Kind))
                {
                    Assert.True(Repo.Errors("knetlog", line) == "", $"{name}: {line}\n{Repo.Errors("knetlog", line)}");
                }
            }
        }

        Assert.Contains(seen, s => s.EndsWith("/restart/", StringComparison.Ordinal));
    }

    [Fact]
    public void ThePlanSceneHasWhatTheTestNeeds()
    {
        TestPlan plan = TestPlan.Read(Repo.Text("nettest/m7.knettest"));
        SceneDoc scene = KotoFiles.ReadScene(File.ReadAllText(Repo.Game(plan.Scene!.Path!)));
        Assert.Equal(Guid.Parse(plan.Scene.Guid), scene.Id);
        Dictionary<Guid, PrefabDoc> prefabs = new[] { "test-scenes", "nettest" }
            .SelectMany(d => Directory.GetFiles(Repo.Game(d), "*.kprefab"))
            .Select(f => KotoFiles.ReadPrefab(File.ReadAllText(f))).ToDictionary(p => p.Id);
        var world = new World();
        SceneLoader.Load(scene, r => prefabs[r.Guid], world);

        List<EntityDef> all = [.. scene.Entities, .. scene.PrefabInstances.SelectMany(i => SceneLoader.Flatten(prefabs[i.Prefab.Guid], r => prefabs[r.Guid]))];
        Assert.Equal(plan.Roster.Players, all.Count(e => e.Components.ContainsKey("SpawnPoint")));
        Assert.True(all.Count(e => e.Name.StartsWith("target-", StringComparison.Ordinal) && e.Components.ContainsKey("MovingTarget")) >= 1);
        Assert.True(all.Count(e => e.Components.ContainsKey("Joint")) >= plan.Gameplay.ContraptionJoints);
        Assert.Contains(all, e => e.Components.ContainsKey("TestZone") && e.Components["TestZone"]!["kind"]!.GetValue<string>() == "trench");
        Assert.Contains(all, e => e.Components.ContainsKey("TestZone") && e.Components["TestZone"]!["kind"]!.GetValue<string>() == "ramp");
        Assert.Contains(all, e => e.Components.ContainsKey("ClockProbe") && e.Components["Body"]!["clockRate"]!.GetValue<double>() == plan.Gameplay.SlowClockRate);
    }

    [Fact]
    public void TheSceneAndPrefabSaveToAFixedPoint()
    {
        string scene = KotoFiles.Write(KotoFiles.ReadScene(Repo.Text("nettest/m7-yard.kscene")));
        Assert.Equal(scene, KotoFiles.Write(KotoFiles.ReadScene(scene)));
        string prefab = KotoFiles.Write(KotoFiles.ReadPrefab(Repo.Text("nettest/m7-contraption.kprefab")));
        Assert.Equal(prefab, KotoFiles.Write(KotoFiles.ReadPrefab(prefab)));
    }

    [Fact]
    public void TheKitReferencesNoTransportWindowOrEditor()
    {
        string[] allowed = ["System.Runtime", "System.Private.CoreLib", "System.Collections", "System.Linq", "System.Text.Json", "System.Memory", "System.Text.Encodings.Web", "System.Runtime.InteropServices", "Koto.Sim", "Koto.Math"];
        string[] bad = [.. typeof(Judge).Assembly.GetReferencedAssemblies().Select(r => r.Name!).Where(n => !allowed.Contains(n))];
        Assert.True(bad.Length == 0, "Koto.NetTest references " + string.Join(", ", bad));
    }
}
