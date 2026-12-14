using System.Text.Json.Nodes;
using Koto.Editor.Model;
using Koto.Editor.Tools;

namespace Koto.Editor.Tests;

/// <summary>
/// Bars for play mode: play runs on a copy, Stop puts everything back (E7), kept values come back as undoable commands,
/// edits wait for Stop, and game code that throws pauses play instead of taking the editor down.
/// </summary>
public class PlayBars
{
    private static JsonObject J(ToolOutput o) => o.Json!.AsObject();

    private static string SceneHash(EditorSession ed)
    {
        JsonObject h = J(ed.Run("scene.hash"));
        return $"{h["world"]}:{h["text"]}";
    }

    [Fact]
    public void E7_TheScenesHashAfterStopEqualsItsHashBeforePlay()
    {
        // the real game: its scripts, its play scene
        using EditorSession ed = EditorSession.Open(Path.Combine(TestProject.Root, "game"));
        ed.OpenScene("test-scenes/play.kscene");
        string before = SceneHash(ed);
        J(ed.Run("play.start", """{"paused":true}"""));
        JsonObject s = J(ed.Run("play.step", """{"ticks":600}"""));
        Assert.True((bool)s["ok"]!);
        string spinner = ed.Scene.Roots.First(id => ed.Scene.NameOf(id) == "Spinner").ToString();
        ed.Run("play.set", $$"""{"id":"{{spinner}}","component":"Spin","field":"rate","value":9}""");
        ed.Run("play.set", $$"""{"id":"{{spinner}}","component":"Transform","field":"position.1","value":50}""");
        ed.Run("play.step", """{"ticks":60}""");
        JsonObject stop = J(ed.Run("play.stop"));
        Assert.True((bool)stop["sceneUnchanged"]!);
        Assert.Equal(660, (long)stop["ticks"]!);
        Assert.Equal(before, SceneHash(ed));
        Assert.False(ed.Scene.Dirty);
    }

    [Fact]
    public void PlayInputDrivesTheOverlandCraftLikeAPlayer()
    {
        using EditorSession ed = EditorSession.Open(Path.Combine(TestProject.Root, "game"));
        ed.OpenScene("scenes/overland.kscene");
        string game = ed.Scene.Roots.First(id => ed.Scene.NameOf(id) == "Game").ToString();
        J(ed.Run("play.start", """{"paused":true}"""));
        ed.Run("play.step", """{"ticks":2}""");
        JsonArray from = Craft(ed, game);
        JsonObject held = J(ed.Run("play.input", """{"keys":["w"],"pad":{"ls_x":0.2}}"""));
        Assert.Equal(1, (float)held["actions"]!["drive"]!);
        Assert.Equal(0.2f, (float)held["actions"]!["steer"]!, 3);
        ed.Run("play.step", """{"ticks":600}""");
        JsonArray to = Craft(ed, game);
        double dx = (double)to[0]! - (double)from[0]!, dz = (double)to[2]! - (double)from[2]!;
        Assert.True(System.Math.Sqrt((dx * dx) + (dz * dz)) > 20, "five seconds of W moves the craft");
        ed.Run("play.input", """{"keys":[]}""");
        ed.Run("play.stop");
    }

    private JsonArray Craft(EditorSession ed, string id) =>
        J(ed.Run("play.get", $$"""{"id":"{{id}}"}"""))["components"]!["Overland"]!["run"]!["craft"]!.AsArray();

    [Fact]
    public void PlayRunsTheGameOnACopyAndTheSceneStaysPut()
    {
        using var s = new Scripted();
        using EditorSession ed = s.Open();
        string sceneTop = ed.Scene.Components(Guid.Parse(Scripted.Top))["Transform"]!.ToJsonString();
        ed.Run("play.start", """{"paused":true}""");
        ed.Run("play.step", """{"ticks":120}""");
        JsonObject live = J(ed.Run("play.get", $$"""{"id":"{{Scripted.Top}}"}"""));
        Assert.NotEqual(sceneTop, live["components"]!["Transform"]!.ToJsonString());
        Assert.Equal(sceneTop, ed.Scene.Components(Guid.Parse(Scripted.Top))["Transform"]!.ToJsonString());
        JsonObject clock = J(ed.Run("play.get", $$"""{"id":"{{Scripted.Clock}}"}"""));
        Assert.Equal(120, (long)clock["components"]!["Counter"]!["value"]!);

        // the scene view draws the running copy's transforms while playing
        Assert.Equal(ed.Play.Transforms[Guid.Parse(Scripted.Top)], ed.ViewTransforms[Guid.Parse(Scripted.Top)]);
        ed.Run("play.stop");
        Assert.Empty(ed.ViewTransforms);
    }

    [Fact]
    public void TheSameSceneAlwaysPlaysToTheSameState()
    {
        using var s = new Scripted();
        using EditorSession ed = s.Open();
        string Run()
        {
            ed.Run("play.start", """{"paused":true}""");
            ed.Run("play.step", """{"ticks":300}""");
            string h = (string)J(ed.Run("play.state"))["hash"]!;
            ed.Run("play.stop");
            return h;
        }

        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void KeptValuesComeBackAsOneUndoableCommandEach()
    {
        using var s = new Scripted();
        using EditorSession ed = s.Open();
        ed.Run("play.start", """{"paused":true}""");
        ed.Run("play.step", """{"ticks":90}""");
        ed.Run("play.keep", $$"""{"id":"{{Scripted.Top}}","component":"Transform"}""", "claude");
        ed.Run("play.keep", $$"""{"id":"{{Scripted.Clock}}","component":"Counter"}""");
        JsonObject liveTop = J(ed.Run("play.get", $$"""{"id":"{{Scripted.Top}}"}"""))["components"]!["Transform"]!.AsObject();
        JsonObject stop = J(ed.Run("play.stop"));
        Assert.True((bool)stop["sceneUnchanged"]!); // E7 is checked before the kept values are written
        Assert.Equal(2, stop["kept"]!.AsArray().Count);
        Assert.Equal(liveTop.ToJsonString(), ed.Scene.Components(Guid.Parse(Scripted.Top))["Transform"]!.ToJsonString());
        Assert.Equal(90, (long)ed.Scene.Components(Guid.Parse(Scripted.Clock))["Counter"]!["value"]!);
        Assert.True(ed.Scene.Dirty);
        Assert.Contains(ed.Bus.Journal, j => j.Author == "claude");

        ed.Run("undo.undo");
        ed.Run("undo.undo");
        Assert.Equal(0, (long)ed.Scene.Components(Guid.Parse(Scripted.Clock))["Counter"]!["value"]!);
        Assert.False(ed.Scene.Dirty);
    }

    [Fact]
    public void SceneEditsAndUndoWaitUntilPlayStops()
    {
        using var s = new Scripted();
        using EditorSession ed = s.Open();
        ed.Run("entity.set", $$"""{"id":"{{Scripted.Top}}","name":"Spinner top"}""");
        ed.Run("play.start", """{"paused":true}""");
        ToolException e = Assert.Throws<ToolException>(() => ed.Run("entity.set", $$"""{"id":"{{Scripted.Top}}","name":"x"}"""));
        Assert.Contains("play.stop", e.Message, StringComparison.Ordinal);
        Assert.Throws<ToolException>(() => ed.Run("undo.undo"));
        Assert.Throws<ToolException>(() => ed.Run("play.start"));
        ed.Run("play.stop");
        ed.Run("undo.undo");
        Assert.Equal("Top", ed.Scene.NameOf(Guid.Parse(Scripted.Top)));
        Assert.Throws<ToolException>(() => ed.Run("play.step"));
    }

    [Fact]
    public void GameCodeThatThrowsPausesPlayAndNamesTheTick()
    {
        using var s = new Scripted();
        s.WriteModule(Scripted.Module.Replace("/*THROW*/", "if (tick.Number == 10) throw new InvalidOperationException(\"boom\");", StringComparison.Ordinal));
        using EditorSession ed = s.Open();
        ed.Run("play.start", """{"paused":true}""");
        JsonObject r = J(ed.Run("play.step", """{"ticks":50}"""));
        Assert.False((bool)r["ok"]!);
        Assert.True((bool)r["paused"]!);
        Assert.Contains("boom", (string)r["error"]!, StringComparison.Ordinal);
        Assert.Contains(ed.Log.Read(50, LogLevel.Error), l => l.Text.Contains("boom", StringComparison.Ordinal));
        Assert.True((bool)J(ed.Run("play.stop"))["sceneUnchanged"]!);
    }

    [Fact]
    public void ThePlayToolsAreListedForClaude()
    {
        using var s = new Scripted();
        using EditorSession ed = s.Open();
        string[] names = [.. ed.Tools.All.Select(static t => t.Name)];
        foreach (string n in (string[])["play.start", "play.stop", "play.pause", "play.step", "play.state", "play.get", "play.set", "play.keep", "scripts.reload", "scripts.status", "build.cook", "build.run", "build.status", "report.last"])
        {
            Assert.Contains(n, names);
        }
    }
}
