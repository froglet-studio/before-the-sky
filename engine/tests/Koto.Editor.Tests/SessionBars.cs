using System.Text.Json.Nodes;
using Koto.Editor.Model;
using Koto.Editor.Tools;
using Koto.Editor.Ui;

namespace Koto.Editor.Tests;

/// <summary>
/// Several sessions at once: each has its own scene, history and play, they all run every frame, a scene is open in one
/// session at a time, and the editor shows Claude and the output until developer options are turned on.
/// </summary>
[Collection("ImGui")]
public class SessionBars
{
    private const string Second = "scenes/second.kscene";

    private static JsonObject J(ToolOutput o) => o.Json!.AsObject();

    /// <summary>A copy of the play scene under another path and id, so two sessions can play the same game.</summary>
    private static void WriteSecond(Scripted s) =>
        File.WriteAllText(Path.Combine(s.P.Dir, Second), Scripted.SceneText.Replace("516273849500", "516273849599"));

    private static long Clock(EditorSession ed) =>
        (long)J(ed.Run("play.get", $$"""{"id":"{{Scripted.Clock}}"}"""))["components"]!["Counter"]!["value"]!;

    private static long Seen(EditorSession ed) =>
        (long)J(ed.Run("play.get", $$"""{"id":"{{Scripted.Clock}}"}"""))["components"]!["Ticks"]!["seen"]!;

    [Fact]
    public void TwoSessionsPlayAtOnceEachOnItsOwnScene()
    {
        using var s = new Scripted();
        WriteSecond(s);
        using EditorSession ed = s.Open();
        using var work = new EditorWorkspace(ed);
        JsonObject opened = J(ed.Run("session.open", $$"""{"scene":"{{Second}}"}"""));
        Assert.Equal(2, (int)opened["focused"]!);
        Assert.Equal(2, work.Sessions.Count);
        EditorSession two = work.Sessions[1].Editor;
        Assert.Equal(Second, two.Scene.Path);
        Assert.Equal(Scripted.Scene, ed.Scene.Path);

        ed.Run("play.start");
        two.Run("play.start");
        for (int i = 0; i < 60; i++)
        {
            work.Pump(1 / 60.0);
        }

        // both ran a second of ticks (120 a second) in the same frames, the unfocused one too
        Assert.InRange(Clock(ed), 110, 130);
        Assert.InRange(Clock(two), 110, 130);

        // each session loads the game on its own: a static in one is not seen by the other
        Assert.Equal(Clock(ed), Seen(ed));
        Assert.Equal(Clock(two), Seen(two));

        JsonArray list = J(two.Run("session.list"))["sessions"]!.AsArray();
        Assert.All(list, o => Assert.True((bool)o!["playing"]!));
        ed.Run("play.stop");
        two.Run("play.stop");
    }

    [Fact]
    public void EachSessionHasItsOwnHistory()
    {
        using var s = new Scripted();
        WriteSecond(s);
        using EditorSession ed = s.Open();
        using var work = new EditorWorkspace(ed);
        ed.Run("entity.create", """{"name":"In one"}""");
        EditorSession two = work.Open(Second).Editor;
        two.Run("entity.create", """{"name":"In two"}""");
        two.Run("entity.create", """{"name":"Also in two"}""");

        Assert.Contains(ed.Scene.Roots, id => ed.Scene.NameOf(id) == "In one");
        Assert.DoesNotContain(ed.Scene.Roots, id => ed.Scene.NameOf(id) == "In two");
        Assert.DoesNotContain(two.Scene.Roots, id => two.Scene.NameOf(id) == "In one");

        // undo in one session takes back its own change, never the other's
        ed.Run("undo.undo");
        Assert.DoesNotContain(ed.Scene.Roots, id => ed.Scene.NameOf(id) == "In one");
        Assert.Contains(two.Scene.Roots, id => two.Scene.NameOf(id) == "Also in two");
        Assert.Null(ed.Bus.NextUndo);
        two.Run("undo.undo");
        Assert.Contains(two.Scene.Roots, id => two.Scene.NameOf(id) == "In two");
        Assert.DoesNotContain(two.Scene.Roots, id => two.Scene.NameOf(id) == "Also in two");
    }

    [Fact]
    public void ASceneIsOpenInOneSessionAtATime()
    {
        using var s = new Scripted();
        WriteSecond(s);
        using EditorSession ed = s.Open();
        using var work = new EditorWorkspace(ed);
        ToolException same = Assert.Throws<ToolException>(() => ed.Run("session.open", $$"""{"scene":"{{Scripted.Scene}}"}"""));
        Assert.Contains("session 1", same.Message);

        EditorSession two = work.Open(Second).Editor;
        Assert.Throws<ToolException>(() => ed.Run("scene.open", $$"""{"path":"{{Second}}","discard":true}"""));
        Assert.Throws<ToolException>(() => two.Run("scene.save", $$"""{"path":"{{Scripted.Scene}}"}"""));
        Assert.Equal(Scripted.Scene, ed.Scene.Path);
        Assert.Equal(Second, two.Scene.Path);

        // a new empty session, and a scene no session has open, are fine
        EditorSession three = work.Open(null).Editor;
        three.Run("scene.open", """{"path":"test-scenes/crates.kscene"}""");
        Assert.Equal(3, work.Sessions.Count);
    }

    [Fact]
    public void SessionsAreListedFocusedAndClosed()
    {
        using var s = new Scripted();
        WriteSecond(s);
        using EditorSession ed = s.Open();
        using var work = new EditorWorkspace(ed);
        EditorSession two = work.Open(Second).Editor;
        Assert.Equal(2, work.Focused.Number);

        ed.Run("session.focus", """{"session":1}""");
        Assert.Same(ed, work.Focused.Editor);
        Assert.Throws<ToolException>(() => ed.Run("session.focus", """{"session":9}"""));

        // a session cannot close itself, unsaved changes need discard, and the last session stays
        Assert.Throws<ToolException>(() => two.Run("session.close", """{"session":2}"""));
        two.Run("entity.create", """{"name":"Unsaved"}""");
        two.Run("play.start");
        Assert.Throws<ToolException>(() => ed.Run("session.close", """{"session":2}"""));
        JsonObject left = J(ed.Run("session.close", """{"session":2,"discard":true}"""));
        Assert.Single(left["sessions"]!.AsArray());
        Assert.False(two.Play.Active); // closing stopped its play
        Assert.Throws<InvalidOperationException>(() => work.Close(work.Focused));

        // numbers are kept: the next session is 3, not 2
        Assert.Equal(3, work.Open(Second).Number);
    }

    [Fact]
    public void TheGamesScenesPlayInFiveSessionsAtOnceWhileOneHostsAMatch()
    {
        // the real game: the overland mission, the contraptions yard, the vessel kits and living land labs, and the toybox
        using EditorSession ed = EditorSession.Open(Path.Combine(TestProject.Root, "game"));
        ed.OpenScene("scenes/overland.kscene");
        using var work = new EditorWorkspace(ed);
        string[] scenes = ["scenes/yard.kscene", "scenes/vessels.kscene", "scenes/land.kscene", "scenes/toybox.kscene"];
        foreach (string scene in scenes)
        {
            ed.Run("session.open", $$"""{"scene":"{{scene}}"}""");
        }

        Assert.Equal(5, work.Sessions.Count);
        ed.Run("play.clients", """{"copies":1,"ai":2}""");
        foreach (WorkSession s in work.Sessions.Skip(1))
        {
            s.Editor.Run("play.start");
        }

        for (int i = 0; i < 120; i++)
        {
            work.Pump(1 / 60.0);
        }

        // a second of frames: every scene played its own game for 240 ticks, and the match ran beside them
        foreach (WorkSession s in work.Sessions.Skip(1))
        {
            Assert.True(s.Editor.Play.Error is null, $"{s.Editor.Scene.Path}: {s.Editor.Play.Error}");
            Assert.InRange(s.Editor.Play.Runtime!.Tick, 230, 250);
        }

        Assert.Equal("Overland", ed.Net.Game);
        Assert.InRange(ed.Net.Match!.Host.Server.Tick, 230u, 250u);
        JsonArray list = J(ed.Run("session.list"))["sessions"]!.AsArray();
        Assert.Equal(["scenes/overland.kscene", .. scenes], list.Select(o => (string)o!["scene"]!));
        Assert.Equal("Overland", (string?)list[0]!["together"]);
    }

    [Fact]
    public void TheEditorShowsClaudeAndTheOutputUntilDeveloperOptionsAreOn()
    {
        using var s = new Scripted();
        WriteSecond(s);
        using EditorSession ed = s.Open();
        using var app = new EditorApp(ed, null, null);
        app.Frame(1600, 900, 1 / 60f);
        EditorUi ui = app.Ui;
        Assert.False(ui.DeveloperOptions);
        Assert.True(ui.Shown(EditorUi.GameWindow));
        Assert.True(ui.Shown(EditorUi.ConsoleWindow));
        Assert.True(ui.Shown(EditorUi.SceneWindow));
        Assert.True(ui.Shown(EditorUi.SessionsWindow));
        foreach (string dev in EditorUi.DeveloperWindows)
        {
            Assert.False(ui.Shown(dev), dev);
        }

        // developer options are one switch for every session, the ones opened later too
        ui.DeveloperOptions = true;
        app.Frame(1600, 900, 1 / 60f);
        Assert.All(EditorUi.DeveloperWindows, w => Assert.True(ui.Shown(w), w));
        ed.Run("session.open", $$"""{"scene":"{{Second}}"}""");
        app.Frame(1600, 900, 1 / 60f);
        Assert.NotSame(ui, app.Ui);
        Assert.True(app.Ui.Shown(EditorUi.HierarchyWindow));
        app.Ui.DeveloperOptions = false;
        Assert.False(ui.Shown(EditorUi.InspectorWindow));

        // both sessions play while only the focused one is drawn
        ed.Run("play.start");
        app.Workspace.Focused.Editor.Run("play.start");
        for (int i = 0; i < 30; i++)
        {
            app.Frame(1600, 900, 1 / 60f);
        }

        Assert.All(app.Workspace.Sessions, w => Assert.InRange(Clock(w.Editor), 50, 70));
        ed.Run("play.stop");
    }
}
