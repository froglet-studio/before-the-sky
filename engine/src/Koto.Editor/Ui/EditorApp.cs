using System.Numerics;
using Koto.Editor.Model;
using Koto.Gpu;
using Koto.Render;

namespace Koto.Editor.Ui;

/// <summary>
/// The editor's UI put together: ImGui, the panels, and (when a GPU is open) the wgpu renderer. The window host calls
/// <see cref="Frame"/> once per frame; headless hosts and bars call it too, with input fed in by hand. Screenshots
/// lay out and draw a frame offscreen at the size asked for.
/// </summary>
public sealed class EditorApp : IDisposable
{
    private readonly EditorSession ed;
    private SceneRenderer? scene;
    private readonly Play.GameScreen? game;

    /// <summary>Put the editor's UI together.</summary>
    /// <param name="editor">The editor.</param>
    /// <param name="renderer">The renderer, or null when there is no GPU.</param>
    /// <param name="claude">The Claude panel, or null.</param>
    public EditorApp(EditorSession editor, UiRenderer? renderer, ClaudePanel? claude)
    {
        ed = editor;
        Host = new ImGuiHost(renderer);
        Ui = new EditorUi(editor, claude);
        if (renderer is not null)
        {
            game = new Play.GameScreen(editor, renderer);
            ed.GameScreenshot = game.Screenshot;
            Ui.GameFrame = game.Draw;
            ed.Screenshot = Screenshot;
            ed.RenderFrame = (s, options, w, h) =>
            {
                scene ??= new SceneRenderer(renderer.Gpu);
                scene.Options = options;
                byte[] px = scene.RenderToPixels(s, w, h, out FrameStats stats);
                return (px, stats);
            };
        }
    }

    /// <summary>ImGui.</summary>
    public ImGuiHost Host { get; }

    /// <summary>The panels.</summary>
    public EditorUi Ui { get; }

    /// <summary>Run queued tool calls, then lay out (and hand to the renderer) one frame.</summary>
    /// <param name="width">UI pixels.</param>
    /// <param name="height">UI pixels.</param>
    /// <param name="dt">Seconds since the last frame.</param>
    public void Frame(float width, float height, float dt)
    {
        ed.Dispatcher.Pump();
        ed.Play.Advance(dt);
        ed.Net.Advance(dt);
        Host.Frame(width, height, dt, () => Ui.Draw(dt));
    }

    /// <summary>Draw the editor offscreen at a size and return a PNG.</summary>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    public byte[] Screenshot(int width, int height)
    {
        UiRenderer r = Host.Renderer ?? throw new InvalidOperationException("no GPU");

        // a few frames: docking, tab widths and auto-sized items settle over the first frames at a new size
        for (int i = 0; i < 4; i++)
        {
            Host.Frame(width, height, 0, () => Ui.Draw(0));
        }
        return Png.Encode(r.RenderOffscreen(width, height, Vector2.Zero, Vector2.One, Host.Clear), width, height);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        game?.Dispose();
        scene?.Dispose();
        Host.Dispose();
    }
}
