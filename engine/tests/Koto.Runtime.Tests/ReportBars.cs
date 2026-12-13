using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Player;

namespace Koto.Runtime.Tests;

/// <summary>Bars for Game.exe's host and its reports: a full headless run from a pack, the crash path, and the report schema.</summary>
public sealed class ReportBars : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "koto-runtime-" + Guid.NewGuid().ToString("N")[..10]);

    public ReportBars() => Directory.CreateDirectory(dir);

    public void Dispose() => Directory.Delete(dir, true);

    private string WritePack()
    {
        var w = new PackWriter();
        w.Add("bars.kscene", Guid.Parse("0b7a1d7e-55f2-4a4e-9a51-3c1d1c3a0001"), "scene", Encoding.UTF8.GetBytes(TestScenes.Json));
        string p = Path.Combine(dir, "data.kpak");
        using FileStream f = File.Create(p);
        w.Write(f, new JsonObject { ["project"] = "Runtime bars", ["version"] = "1.2.3", ["startupScene"] = "bars.kscene", ["build"] = "test" });
        return p;
    }

    private static EvaluationResults Validate(JsonNode report)
    {
        var options = new BuildOptions { SchemaRegistry = new SchemaRegistry() };
        string schemas = Path.Combine(TestScenes.Root, "engine", "schemas");
        JsonSchema.FromFile(Path.Combine(schemas, "common.schema.json"), options);
        JsonSchema s = JsonSchema.FromFile(Path.Combine(schemas, "kreport.schema.json"), options);
        using var doc = JsonDocument.Parse(report.ToJsonString());
        return s.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
    }

    [Fact]
    public void TheHostRunsTheStartupSceneFromAPackAndReportsTheSameHashAsTheRuntime()
    {
        string pack = WritePack();
        string report = Path.Combine(dir, "run.kreport");
        int code = PlayerHost.Run(["--pack", pack, "--headless", "--ticks", "120", "--report", report], new TestModule());
        Assert.Equal(0, code);
        JsonObject r = JsonNode.Parse(File.ReadAllText(report))!.AsObject();
        Assert.Equal("ok", (string?)r["outcome"]);
        Assert.Equal(120, (long)r["ticks"]!);
        Assert.Equal("1.2.3", (string?)r["version"]);
        Assert.False((bool)r["runtime"]!["nativeAot"]!); // the bars run on the JIT; the build's smoke run checks true

        GameRuntime direct = TestScenes.Start();
        direct.Run(120);
        Assert.Equal(direct.Hash(), (string?)r["hash"]);
        Assert.True(Validate(r).IsValid);
    }

    [Fact]
    public void AMissingPackIsAnErrorWithAReportNotACrash()
    {
        string report = Path.Combine(dir, "missing.kreport");
        Assert.Equal(1, PlayerHost.Run(["--pack", Path.Combine(dir, "nope.kpak"), "--headless", "--report", report], new TestModule()));
        JsonObject r = JsonNode.Parse(File.ReadAllText(report))!.AsObject();
        Assert.Equal("error", (string?)r["outcome"]);
        Assert.Contains("nope.kpak", (string?)r["error"]!["message"], StringComparison.Ordinal);
        Assert.True(Validate(r).IsValid);
        Assert.Equal(2, PlayerHost.Run(["--frobnicate"], new TestModule()));
    }

    [Fact]
    public void ACrashWritesACrashReportWithTheStack()
    {
        string pack = WritePack();
        string report = Path.Combine(dir, "crash", "run.kreport");
        Assert.Throws<CrashTestException>(() => PlayerHost.Run(["--pack", pack, "--headless", "--crash-at", "30", "--report", report], new TestModule()));

        // in a real process the unhandled-exception hook does this; here the bar calls it as the hook would
        string? written = CrashReporter.Write(new CrashTestException("bar"), "crash");
        Assert.NotNull(written);
        JsonObject r = JsonNode.Parse(File.ReadAllText(written))!.AsObject();
        Assert.Equal("crash", (string?)r["outcome"]);
        Assert.Equal(30, (long)r["ticks"]!);
        Assert.Contains("CrashTestException", (string?)r["error"]!["stack"], StringComparison.Ordinal);
        Assert.Equal(OperatingSystem.IsWindows(), r["minidump"] is not null);
        Assert.True(Validate(r).IsValid);
    }

    [Fact]
    public void ReportsKeepOnlyTheLastLogLines()
    {
        var rep = new SessionReport { LogLimit = 3 };
        for (int i = 0; i < 10; i++)
        {
            rep.Log($"line {i}");
        }

        Assert.Equal(["line 7", "line 8", "line 9"], rep.ToJson("ok", 0)["log"]!.AsArray().Select(static n => (string)n!));
    }

    [Fact]
    public void ThePlayersPackLoadsPrefabsByGuidFirst()
    {
        var w = new PackWriter();
        string crate = File.ReadAllText(Path.Combine(TestScenes.Root, "game", "test-scenes", "crate.kprefab"));
        Guid id = Guid.Parse((string)JsonNode.Parse(crate)!["id"]!);
        w.Add("moved/somewhere.kprefab", id, "prefab", Encoding.UTF8.GetBytes(crate));
        using var s = new MemoryStream();
        w.Write(s, []);
        using var r = new PackReader(new MemoryStream(s.ToArray()));
        Assert.Equal(id, r.Prefab(new AssetRef(id, "test-scenes/crate.kprefab")).Id);
        var world = new World();
        Assert.NotNull(world);
    }
}
