using System.Numerics;
using Koto.Editor.Model;
using Koto.Gpu;
using Koto.Render;

namespace Koto.Editor.Ui;

/// <summary>
/// The editor's UI put together: ImGui, the panels, and (when a GPU is open) the wgpu renderer. The window host calls
/// <see cref="Frame"/> once per frame; headless hosts and bars call it too, with input fed in by hand. Every session in
/// the <see cref="Workspace"/> runs each frame; the focused one is drawn. Screenshots lay out and draw a frame
/// offscreen at the size asked for.
/// </summary>
public sealed class EditorApp : IDisposable
{
    private readonly UiRenderer? renderer;
    private readonly bool ownsWorkspace;
    private readonly DockLayout layout = new();
    private readonly Dictionary<WorkSession, (EditorUi Ui, Play.GameScreen? Game)> views = [];
    private SceneRenderer? scene;

    /// <summary>Put the editor's UI together for one editor (it becomes the workspace's first session).</summary>
    /// <param name="editor">The editor.</param>
    /// <param name="renderer">The renderer, or null when there is no GPU.</param>
    /// <param name="claude">The Claude panel, or null.</param>
    public EditorApp(EditorSession editor, UiRenderer? renderer, ClaudePanel? claude)
        : this(editor.Workspace ?? new EditorWorkspace(editor), renderer, owns: editor.Workspace is null, editor, claude)
    {
    }

    /// <summary>Put the editor's UI together for a workspace of sessions.</summary>
    /// <param name="workspace">The sessions.</param>
    /// <param name="renderer">The renderer, or null when there is no GPU.</param>
    public EditorApp(EditorWorkspace workspace, UiRenderer? renderer)
        : this(workspace, renderer, owns: false)
    {
    }

    private EditorApp(EditorWorkspace workspace, UiRenderer? renderer, bool owns, EditorSession? editor = null, ClaudePanel? claude = null)
    {
        if (editor is not null && claude is not null)
        {
            workspace.Of(editor)!.Claude ??= claude;
        }

        Workspace = workspace;
        ownsWorkspace = owns;
        this.renderer = renderer;
        Host = new ImGuiHost(renderer);
        workspace.Changed += Sync;
        Sync();
    }

    /// <summary>ImGui.</summary>
    public ImGuiHost Host { get; }

    /// <summary>The sessions.</summary>
    public EditorWorkspace Workspace { get; }

    /// <summary>The focused session's panels.</summary>
    public EditorUi Ui => View(Workspace.Focused).Ui;

    /// <summary>A session's panels (made the first time they are needed).</summary>
    /// <param name="s">The session.</param>
    public EditorUi UiOf(WorkSession s) => View(s).Ui;

    /// <summary>Run every session's queued tool calls, play and match, then lay out (and hand to the renderer) one frame of the focused session.</summary>
    /// <param name="width">UI pixels.</param>
    /// <param name="height">UI pixels.</param>
    /// <param name="dt">Seconds since the last frame.</param>
    public void Frame(float width, float height, float dt)
    {
        Workspace.Pump(dt);
        EditorUi ui = Ui;
        Host.Frame(width, height, dt, () => ui.Draw(dt));
    }

    /// <summary>
    /// Set once the person has said to quit and no session has unsaved changes left unanswered: each one with changes
    /// is shown in turn and asks Save / Don't save / Cancel.
    /// </summary>
    public bool QuitRequested
    {
        get
        {
            EditorUi ui = Ui;
            if (!ui.QuitRequested)
            {
                return false;
            }

            if (Workspace.Sessions.FirstOrDefault(s => s != Workspace.Focused && s.Editor.Scene.Dirty) is WorkSession dirty)
            {
                ui.QuitRequested = false;
                Workspace.Focus(dirty);
                View(dirty).Ui.RequestQuit();
                return false;
            }

            return true;
        }
    }

    /// <summary>Quit (the window's close box): asks about unsaved changes first, session by session.</summary>
    public void RequestQuit() => Ui.RequestQuit();

    /// <summary>Draw the editor offscreen at a size and return a PNG.</summary>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    public byte[] Screenshot(int width, int height) => Screenshot(Ui, width, height);

    /// <inheritdoc/>
    public void Dispose()
    {
        Workspace.Changed -= Sync;
        foreach ((_, Play.GameScreen? game) in views.Values)
        {
            game?.Dispose();
        }

        views.Clear();
        scene?.Dispose();
        Host.Dispose();
        if (ownsWorkspace)
        {
            Workspace.Dispose();
        }
    }

    private byte[] Screenshot(EditorUi ui, int width, int height)
    {
        UiRenderer r = Host.Renderer ?? throw new InvalidOperationException("no GPU");

        // a few frames: docking, tab widths and auto-sized items settle over the first frames at a new size
        for (int i = 0; i < 4; i++)
        {
            Host.Frame(width, height, 0, () => ui.Draw(0));
        }

        return Png.Encode(r.RenderOffscreen(width, height, Vector2.Zero, Vector2.One, Host.Clear), width, height);
    }

    private (EditorUi Ui, Play.GameScreen? Game) View(WorkSession s)
    {
        if (views.TryGetValue(s, out var v))
        {
            return v;
        }

        EditorSession ed = s.Editor;
        var ui = new EditorUi(ed, s.Claude, layout) { Mcp = s.Mcp };
        Play.GameScreen? game = null;
        if (renderer is not null)
        {
            game = new Play.GameScreen(ed, renderer);
            ed.GameScreenshot = game.Screenshot;
            ui.GameFrame = game.Draw;
            ed.Screenshot = (w, h) => Screenshot(ui, w, h);
            ed.RenderFrame = (sc, options, w, h) =>
            {
                scene ??= new SceneRenderer(renderer.Gpu);
                scene.Options = options;
                byte[] px = scene.RenderToPixels(sc, w, h, out FrameStats stats);
                return (px, stats);
            };
        }

        views[s] = (ui, game);
        return (ui, game);
    }

    /// <summary>
    /// Sessions opened or closed: a new one gets its panels now (so its screenshot tools work before it is first drawn),
    /// a closed one's panels and game texture are freed.
    /// </summary>
    private void Sync()
    {
        foreach (WorkSession gone in views.Keys.Where(k => !Workspace.Sessions.Contains(k)).ToList())
        {
            views[gone].Game?.Dispose();
            views.Remove(gone);
        }

        foreach (WorkSession s in Workspace.Sessions)
        {
            View(s);
        }
    }
}
