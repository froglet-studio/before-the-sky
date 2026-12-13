using System.Text.Json.Nodes;
using Koto.Editor.Model;
using Koto.Editor.Scripts;
using Koto.Editor.Tools;

namespace Koto.Editor.Tests;

/// <summary>
/// Bars for scripts: Roslyn compiles the real game, reloads swap code between ticks and keep every value, old code
/// unloads (one live load context after 20 reloads), a leak is visible, a broken compile keeps the running code, and
/// statics start fresh on every Play.
/// </summary>
public class ScriptBars
{
    private static JsonObject J(ToolOutput o) => o.Json!.AsObject();

    [Fact]
    public void TheGamesScriptsCompileWithRoslynAndNameTheirModule()
    {
        string folder = Path.Combine(TestProject.Root, "game", "scripts");
        ScriptBuild b = ScriptCompiler.Compile(folder, ScriptCompiler.AssemblyName(Path.Combine(folder, "Game.csproj")));
        Assert.True(b.Ok, string.Join("\n", b.Errors));
        Assert.Equal("global::BeforeTheSky.Play.GameModule", b.ModuleType);
        Assert.True(b.Files > 10);
    }

    [Fact]
    public void ReloadingTwentyTimesLeavesOneLoadContextAndEveryValue()
    {
        using var s = new Scripted();
        using EditorSession ed = s.Open();
        ed.Run("play.start", """{"paused":true}""");
        ed.Run("play.step", """{"ticks":30}""");
        for (int i = 0; i < 20; i++)
        {
            string before = (string)J(ed.Run("play.state"))["hash"]!;
            s.WriteModule(Scripted.Module.Replace("// a static", $"// a static (edit {i})", StringComparison.Ordinal));
            JsonObject r = J(ed.Run("scripts.reload"));
            Assert.True((bool)r["ok"]! && (bool)r["swapped"]!, r.ToJsonString());
            Assert.Equal(before, (string)J(ed.Run("play.state"))["hash"]!);
            ed.Run("play.step", """{"ticks":3}""");
        }

        Assert.Equal(21, ed.Scripts.Generation);
        Assert.Equal(1, ed.Scripts.LiveContexts());
        ed.Run("play.stop");
        Assert.Equal(0, ed.Scripts.LiveContexts());
        Assert.Equal(0, (int)J(ed.Run("scripts.status"))["liveContexts"]!);
    }

    [Fact]
    public void AnEditedScriptChangesBehaviourWithoutLosingState()
    {
        using var s = new Scripted();
        using EditorSession ed = s.Open();
        ed.Run("play.start", """{"paused":true}""");
        ed.Run("play.step", """{"ticks":10}""");
        s.WriteModule(Scripted.Module.Replace("/*FACTOR*/1/*END*/", "100", StringComparison.Ordinal));
        Assert.True((bool)J(ed.Run("scripts.reload"))["swapped"]!);
        ed.Run("play.step", """{"ticks":2}""");
        JsonObject clock = J(ed.Run("play.get", $$"""{"id":"{{Scripted.Clock}}"}"""));
        Assert.Equal(210, (long)clock["components"]!["Counter"]!["value"]!);
        ed.Run("play.stop");
    }

    [Fact]
    public void ABrokenCompileKeepsTheRunningCodeAndSaysWhere()
    {
        using var s = new Scripted();
        using EditorSession ed = s.Open();
        ed.Run("play.start", """{"paused":true}""");
        ed.Run("play.step", """{"ticks":5}""");
        s.WriteModule(Scripted.Module.Replace("Count++;", "Count++ oops;", StringComparison.Ordinal));
        JsonObject r = J(ed.Run("scripts.reload"));
        Assert.False((bool)r["ok"]!);
        Assert.False((bool)r["swapped"]!);
        Assert.Contains("Module.cs(", (string)r["errors"]![0]!, StringComparison.Ordinal);
        Assert.True((bool)J(ed.Run("play.step", """{"ticks":5}"""))["ok"]!);
        Assert.Equal(1, ed.Play.Generation);

        s.WriteModule(Scripted.Module);
        Assert.True((bool)J(ed.Run("scripts.reload"))["swapped"]!);
        Assert.Equal(2, ed.Play.Generation);
        ed.Run("play.stop");
    }

    [Fact]
    public void StaticsStartFreshOnEveryPlay()
    {
        using var s = new Scripted();
        using EditorSession ed = s.Open();
        long Seen()
        {
            ed.Run("play.start", """{"paused":true}""");
            ed.Run("play.step", """{"ticks":25}""");
            long seen = (long)J(ed.Run("play.get", $$"""{"id":"{{Scripted.Clock}}"}"""))["components"]!["Ticks"]!["seen"]!;
            ed.Run("play.stop");
            return seen;
        }

        Assert.Equal(25, Seen());
        Assert.Equal(25, Seen()); // not 50: each Play loads the scripts into a fresh context
    }

    [Fact]
    public void AScriptThatLeaksItsLoadContextShowsUpInTheCount()
    {
        using var s = new Scripted();

        // a static event in the base library holding a delegate into script code: the classic unload leak
        s.WriteModule(Scripted.Module.Replace("public void Register(GameRegistry game)\n    {", "public void Register(GameRegistry game)\n    {\n        AppDomain.CurrentDomain.ProcessExit += (_, _) => game.ToString();", StringComparison.Ordinal));
        using EditorSession ed = s.Open();
        ed.Run("play.start", """{"paused":true}""");
        for (int i = 0; i < 4; i++)
        {
            s.WriteModule(File.ReadAllText(Path.Combine(s.P.Dir, "scripts", "Module.cs")) + $"\n// edit {i}\n");
            ed.Run("scripts.reload");
        }

        ed.Run("play.stop");
        Assert.True(ed.Scripts.LiveContexts() >= 4, "the leak was not seen");
    }

    [Fact]
    public void SavingAScriptRecompilesItOnItsOwn()
    {
        using var s = new Scripted();
        using EditorSession ed = s.Open();
        ed.Run("play.start", """{"paused":true}""");
        ed.Run("play.step");
        Assert.False(ed.Scripts.Stale);
        s.WriteModule(Scripted.Module + "\n// saved\n");
        Assert.True(ed.Scripts.Stale);
        ed.AfterScriptsSaved();
        Assert.False(ed.Scripts.Stale);
        Assert.Equal(2, ed.Play.Generation);
        ed.Run("play.stop");
    }
}
