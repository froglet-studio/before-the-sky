using Koto.Editor.Model;
using Koto.Gpu;
using Koto.NetPlay;
using Koto.Present;
using Koto.Runtime;
using Koto.Runtime.View;

namespace Koto.Editor.Play;

/// <summary>
/// The running game as the player sees it, inside the editor: each frame the module's view fills a frame and the same
/// <see cref="ViewRenderer"/> Game.exe uses draws it into a texture the Game panel shows. While a multiplayer session
/// runs, it shows what the focused copy's player sees instead (when the hosted game draws one). Assets the view names by
/// GUID load from the project's content roots (the private <c>canon/</c> root included when it is there).
/// </summary>
/// <param name="editor">The editor.</param>
/// <param name="ui">The UI renderer whose textures the panel draws.</param>
public sealed class GameScreen(EditorSession editor, UiRenderer ui) : IDisposable
{
    private ViewRenderer? view;
    private object? seen;
    private ulong target;
    private int tw, th;
    private string? failed;

    /// <summary>Why the view could not draw, or null.</summary>
    public string? Error => failed;

    private ViewRenderer Renderer => view ??= new ViewRenderer(ui.Gpu, Load);

    /// <summary>Draw this frame into the panel's texture.</summary>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    /// <param name="dt">Seconds since the last frame.</param>
    /// <returns>The texture to show, or null when there is nothing to draw.</returns>
    public ulong? Draw(int width, int height, double dt)
    {
        if (width < 8 || height < 8 || Fill(width, height, dt) is not ViewFrame frame)
        {
            return null;
        }

        if (target == 0 || tw != width || th != height)
        {
            if (target != 0)
            {
                ui.DestroyTexture(target);
            }

            target = ui.CreateTarget(width, height);
            (tw, th) = (width, height);
        }

        Renderer.Render(frame, ui.ViewOf(target), ViewRenderer.Rgba8);
        return target;
    }

    /// <summary>Draw a frame offscreen and return it as a PNG (play.screen).</summary>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    public byte[] Screenshot(int width, int height)
    {
        ViewFrame frame = Fill(width, height, 1.0 / 60) ?? throw new Tools.ToolException(failed ?? "the game has no view to draw (its module set none)");
        return Png.Encode(Renderer.RenderToPixels(frame), width, height);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (target != 0)
        {
            ui.DestroyTexture(target);
        }

        view?.Dispose();
    }

    private ViewFrame? Fill(int width, int height, double dt)
    {
        if (editor.Net.Match is NetMatch m && m.Focus < m.Copies.Count && editor.Net.ViewOf(m.Copies[m.Focus]) is INetView net)
        {
            Fresh(m);
            ViewFrame f = Renderer.Begin(width, height, dt, editor.Net.LastInput);
            try
            {
                net.Draw(f, editor.Net.Alpha, m);
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                if (failed is null)
                {
                    editor.Log.Error("net", $"the game's multiplayer view threw; the Game panel shows the last good frame.\n{e}");
                }

                failed = $"{e.GetType().Name}: {e.Message}";
                return null;
            }

            return f;
        }

        if (editor.Play.Runtime is not GameRuntime rt || rt.View is not IGameView gameView)
        {
            return null;
        }

        Fresh(rt);

        ViewFrame frame = Renderer.Begin(width, height, dt, editor.Play.LastInput);
        frame.Alpha = editor.Play.Alpha;
        try
        {
            gameView.Draw(rt.World, frame);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (failed is null)
            {
                editor.Log.Error("play", $"the game's view threw; the Game panel shows the last good frame.\n{e}");
            }

            failed = $"{e.GetType().Name}: {e.Message}";
            return null;
        }

        return frame;
    }

    /// <summary>A new play or match: forget the last one's meshes.</summary>
    private void Fresh(object now)
    {
        if (!ReferenceEquals(now, seen))
        {
            seen = now;
            failed = null;
            view?.Dispose();
            view = null;
        }
    }

    private byte[]? Load(Guid id)
    {
        AssetEntry? a = editor.Assets.Find(id);
        string? path = a is null ? null : editor.Project.Full(a.Path);
        return path is not null && File.Exists(path) ? File.ReadAllBytes(path) : null;
    }
}
