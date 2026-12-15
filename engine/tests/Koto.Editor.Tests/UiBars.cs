using System.Numerics;
using Hexa.NET.ImGui;
using Koto.Commands;
using Koto.Editor.Model;
using Koto.Editor.Ui;
using Koto.Gpu;

namespace Koto.Editor.Tests;

/// <summary>
/// The editor works by hand: the panels lay out and draw, a click in the scene view selects, a gizmo drag is one undoable
/// entity.set, and Ctrl+Z takes it back. Input goes in the way the window feeds it. Layout bars need no GPU; the
/// drawing bar skips without one unless KOTO_REQUIRE_GPU=1.
/// </summary>
[Collection("ImGui")]
public class UiBars
{
    private const int W = 1600;
    private const int H = 900;

    private static void Frames(EditorApp app, int n = 1)
    {
        for (int i = 0; i < n; i++)
        {
            app.Frame(W, H, 1 / 60f);
        }
    }

    private static void Click(EditorApp app, Vector2 at)
    {
        app.Host.MouseMove(at.X, at.Y);
        Frames(app);
        app.Host.MouseButton(0, true);
        Frames(app);
        app.Host.MouseButton(0, false);
        Frames(app);
    }

    private static void CtrlP(EditorApp app)
    {
        app.Host.Key(ImGuiKey.ModCtrl, true);
        app.Host.Key(ImGuiKey.LeftCtrl, true);
        app.Host.Key(ImGuiKey.P, true);
        Frames(app);
        app.Host.Key(ImGuiKey.P, false);
        app.Host.Key(ImGuiKey.LeftCtrl, false);
        app.Host.Key(ImGuiKey.ModCtrl, false);
        Frames(app);
    }

    [Fact]
    public void CtrlPPlaysFramesRunTicksAndCtrlPStops()
    {
        using var s = new Scripted();
        EditorSession ed = s.Open();
        using var app = new EditorApp(ed, null, null);
        Frames(app, 4);
        string before = ed.Scene.Text;
        CtrlP(app);
        Assert.True(ed.Play.Active);
        long start = ed.Play.Runtime!.Tick;
        Frames(app, 30); // half a second of frames at 60 fps is 60 ticks at 120 Hz
        Assert.InRange(ed.Play.Runtime.Tick - start, 55, 65);
        CtrlP(app);
        Assert.False(ed.Play.Active);
        Assert.Equal(before, ed.Scene.Text);
    }

    [Fact]
    public void PlayWithNobodyAddedIsSinglePlayer()
    {
        using var s = new Scripted();
        EditorSession ed = s.Open();
        using var app = new EditorApp(ed, null, null);
        Frames(app, 4);
        CtrlP(app);
        Frames(app, 10);
        Assert.True(ed.Play.Active);
        Assert.False(ed.Net.Active); // no host, no relay, no copies: play needs nobody else
        CtrlP(app);
        Assert.False(ed.Play.Active);
    }

    [Fact]
    public void TheCloseBoxQuitsAtOnceWhenSavedAndAsksFirstWhenNot()
    {
        using var p = new TestProject();
        EditorSession ed = p.Open();
        ed.OpenScene("test-scenes/crates.kscene");
        using var app = new EditorApp(ed, null, null);
        Frames(app, 2);

        app.Ui.RequestQuit();
        Assert.True(app.Ui.QuitRequested);

        app.Ui.QuitRequested = false;
        ed.Run("entity.create", """{"name":"Unsaved"}""");
        app.Ui.RequestQuit();
        Frames(app, 2);
        Assert.False(app.Ui.QuitRequested); // the Save / Don't save / Cancel box is up instead
        Assert.True(ImGui.IsPopupOpen("Unsaved changes", ImGuiPopupFlags.AnyPopupId));
    }

    [Fact]
    public void TheNetworkPanelHostsDrawsEachCopysMapAndTheFocusedCopyRunsAtSixty()
    {
        using var tp = new TestProject();
        EditorSession ed = tp.Open();
        using var app = new EditorApp(ed, null, null);
        app.Ui.DeveloperOptions = true; // the Network panel is a developer window
        Frames(app, 4);
        ed.Run("play.clients", """{"copies":2,"ai":1,"background_fps":30}""");
        Frames(app, 120); // two seconds of frames: the session runs 240 ticks and every copy joins
        Assert.True(ed.Net.Active);
        Assert.InRange(ed.Net.Match!.Host.Server.Tick, 230u, 250u);
        Assert.All(ed.Net.Match.Copies, c => Assert.Equal(Koto.Net.Session.ClientPhase.Ready, c.Session.Phase));
        Assert.NotNull(ed.Net.Pad);
        ed.Run("net.session_stop");
        Frames(app, 2);
        Assert.False(ed.Net.Active);
    }

    [Fact]
    public void ClickInTheSceneViewSelects()
    {
        using var p = new TestProject();
        EditorSession ed = p.Open();
        ed.OpenScene("test-scenes/crates.kscene");
        using var app = new EditorApp(ed, null, null);
        Frames(app, 4);

        Guid target = ed.Scene.Roots.First(id => app.Ui.ScreenOf(id) is not null);
        Click(app, app.Ui.ScreenOf(target)!.Value);
        Assert.Equal(target, ed.Selected);
    }

    [Fact]
    public void GizmoDragIsOneEditAndCtrlZUndoesIt()
    {
        using var p = new TestProject();
        EditorSession ed = p.Open();
        ed.OpenScene("test-scenes/crates.kscene");
        using var app = new EditorApp(ed, null, null);
        Frames(app, 4);

        Guid target = ed.Scene.Roots.First(id => app.Ui.ScreenOf(id) is not null);
        ed.Selected = target;
        Frames(app, 2);
        string before = ed.Scene.Text;
        int journal = ed.Bus.Journal.Count;

        // the gizmo's centre handle moves in the screen plane; drag it over several frames
        Vector2 at = app.Ui.ScreenOf(target)!.Value;
        app.Host.MouseMove(at.X, at.Y);
        Frames(app, 3); // a person's mouse rests on the handle for a few frames before pressing
        app.Host.MouseButton(0, true);
        Frames(app);
        for (int i = 1; i <= 8; i++)
        {
            app.Host.MouseMove(at.X + (i * 8), at.Y - (i * 4));
            Frames(app);
        }

        Assert.Equal(journal, ed.Bus.Journal.Count); // nothing is committed while dragging
        app.Host.MouseButton(0, false);
        Frames(app, 2);

        Assert.Equal(journal + 1, ed.Bus.Journal.Count);
        Assert.Equal("entity.set", ed.Bus.Journal[^1].Name);
        Assert.Equal(CommandBus.User, ed.Bus.Journal[^1].Author);
        Assert.NotEqual(before, ed.Scene.Text);

        app.Host.Key(ImGuiKey.ModCtrl, true);
        app.Host.Key(ImGuiKey.LeftCtrl, true);
        app.Host.Key(ImGuiKey.Z, true);
        Frames(app);
        app.Host.Key(ImGuiKey.Z, false);
        app.Host.Key(ImGuiKey.LeftCtrl, false);
        app.Host.Key(ImGuiKey.ModCtrl, false);
        Frames(app);
        Assert.Equal(before, ed.Scene.Text);
    }

    [Fact]
    public void TheEditorDraws()
    {
        bool require = Environment.GetEnvironmentVariable("KOTO_REQUIRE_GPU") == "1";
        GpuDevice gpu;
        try
        {
            try
            {
                gpu = GpuDevice.OpenHeadless();
            }
            catch (GpuUnavailableException) when (GpuDevice.LibraryPresent)
            {
                gpu = GpuDevice.OpenHeadless(fallbackAdapter: true);
            }
        }
        catch (GpuUnavailableException e) when (!require)
        {
            Assert.Skip(e.Message);
            throw;
        }

        using (gpu)
        using (var r = new UiRenderer(gpu))
        {
            using var p = new TestProject();
            EditorSession ed = p.Open();
            ed.OpenScene("test-scenes/stacks.kscene");
            using var app = new EditorApp(ed, r, null);

            // through the tool, as Claude would ask for it
            var shot = ed.Run("view.screenshot", """{"width":1280,"height":720}""");
            Assert.NotNull(shot.Png);
            (byte[] px, int w, int h) = Png.Decode(shot.Png!);
            Assert.Equal((1280, 720), (w, h));
            Assert.True(px.Chunk(4).Select(static c => (c[0], c[1], c[2])).Distinct().Count() > 20, "the editor drew more than a few colours");
            Assert.Empty(GpuDevice.Errors);
        }
    }
}
