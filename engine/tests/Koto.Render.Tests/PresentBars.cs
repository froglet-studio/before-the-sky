using System.Numerics;
using Koto.Gpu;
using Koto.Present;
using Koto.Runtime.Input;
using Koto.Runtime.View;

namespace Koto.Render.Tests;

/// <summary>Koto.Present: a game's view (meshes, lights, a HUD) drawn by the renderer, as in play mode and Game.exe.</summary>
public class PresentBars
{
    [Fact]
    public void AViewFrameDrawsTheWorldThenTheHudOverIt()
    {
        using GpuDevice gpu = TestKit.Gpu();
        using var r = new ViewRenderer(gpu, static _ => null);
        ViewFrame f = r.Begin(320, 180, 1 / 60.0, InputState.None);
        f.CameraPosition = new Vector3(0, 3, -8);
        f.CameraTarget = Vector3.Zero;
        f.DayTime = 0;
        ViewMesh box = f.Mesh("box", static () => new MeshBuilder("box").Box(0, new Vector3(2), Matrix4x4.Identity).Build());
        f.Draw(box, Matrix4x4.Identity, ViewMaterial.Hex("d04020"));
        f.Asset(Guid.NewGuid(), box, Matrix4x4.CreateTranslation(3, 0, 0), ViewMaterial.Hex("2040d0")); // missing: the fallback draws
        f.Hud.Rect(0, 0, 40, 20, new Vector4(0, 1, 0, 1));
        f.Hud.Text(60, 4, "HUD", 16, Vector4.One);
        byte[] px = r.RenderToPixels(f);
        Assert.Equal(320 * 180 * 4, px.Length);

        Assert.True(At(px, 10, 10) is { G: > 200, R: < 40, B: < 40 }, "the HUD rect is on top");
        var centre = At(px, 160, 100);
        Assert.True(centre.R > centre.B + 30, $"the red box is in the middle ({centre})");
        Assert.Single(r.MissingAssets);
        Assert.True(r.MeasureText("HUD", 16) > 10);
    }

    private static (int R, int G, int B) At(byte[] px, int x, int y)
    {
        int i = ((y * 320) + x) * 4;
        return (px[i], px[i + 1], px[i + 2]);
    }
}
