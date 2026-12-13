using System.Numerics;
using Koto.Gpu;
using Koto.Render.Frame;

namespace Koto.Render.Tests;

/// <summary>The whole frame on a GPU (or the software adapter): the lit test scene draws through every pass, and each
/// pass changes the picture the way it should. Each check compares two frames that differ in one thing, so the bars
/// hold on any adapter without golden images.</summary>
public class FrameBars
{
    private const int W = 640, H = 360;

    private static (int X, int Y) Pixel(RenderScene s, Vector3 world)
    {
        Matrix4x4 vp = s.Camera.View * s.Camera.Projection(W / (float)H);
        Vector4 c = Vector4.Transform(new Vector4(world, 1), vp);
        return ((int)(((c.X / c.W) + 1) / 2 * W), (int)((1 - (c.Y / c.W)) / 2 * H));
    }

    private static Vector3 At(byte[] px, (int X, int Y) p, int r = 2)
    {
        Vector3 sum = Vector3.Zero;
        int n = 0;
        for (int y = p.Y - r; y <= p.Y + r; y++)
        {
            for (int x = p.X - r; x <= p.X + r; x++)
            {
                int i = ((y * W) + x) * 4;
                sum += new Vector3(px[i], px[i + 1], px[i + 2]);
                n++;
            }
        }

        return sum / n;
    }

    private static double Mean(byte[] px) => px.Where((_, i) => i % 4 != 3).Average(b => (double)b);

    private static byte[] Draw(SceneRenderer r, RenderScene s, out FrameStats stats)
    {
        byte[] px = r.RenderToPixels(s, W, H, out stats);
        Assert.Empty(stats.Errors);
        return px;
    }

    [Fact]
    public void TheYardDrawsThroughEveryPass()
    {
        using GpuDevice gpu = TestKit.Gpu();
        using var r = new SceneRenderer(gpu);
        RenderScene scene = TestKit.Yard(out _);
        byte[] px = Draw(r, scene, out FrameStats stats);
        TestKit.Keep("yard", px, W, H);
        TestContext.Current.SendDiagnosticMessage($"{gpu.AdapterName}: {string.Join(", ", stats.Passes)}; encode {stats.EncodeMs:F1} ms, gpu {stats.GpuMs:F1} ms; " +
            $"transients {stats.TransientBytes / 1024} KiB in {stats.PhysicalBytes / 1024} KiB");
        Assert.Equal(["shadows", "depth-prepass", "light-cull", "opaque", "bloom-down-0", "bloom-down-1", "bloom-down-2", "bloom-down-3", "bloom-down-4",
            "bloom-up-3", "bloom-up-2", "bloom-up-1", "bloom-up-0", "tonemap"], stats.Passes);
        Assert.Empty(stats.Culled);
        Assert.Equal(50, stats.Lights);
        Assert.True(stats.PhysicalBytes <= stats.TransientBytes);

        // the sky is up top and blue at noon; the ground below is lit
        Vector3 sky = At(px, (W / 2, 8));
        Assert.True(sky.Z > sky.X, $"noon sky {sky} isn't blue");
        Assert.True(At(px, Pixel(scene, new Vector3(6, 0, 6))).X > 40, "the lit ground is dark");
    }

    [Fact]
    public void SameSceneSameFrame()
    {
        using GpuDevice gpu = TestKit.Gpu();
        using var r = new SceneRenderer(gpu);
        RenderScene scene = TestKit.Yard(out _);
        Assert.Equal(Draw(r, scene, out _), Draw(r, scene, out _));
    }

    [Fact]
    public void SunShadowsDarkenTheGroundAndNothingElse()
    {
        using GpuDevice gpu = TestKit.Gpu();
        using var r = new SceneRenderer(gpu);
        RenderScene scene = TestKit.Yard(out _);
        // a sun from the camera's left, low enough for long shadows that land where the camera sees them
        scene.Environment = EnvironmentSettings.Noon with { SunDirection = Vector3.Normalize(new Vector3(-1, 0.8f, -0.25f)) };
        byte[] lit = Draw(r, scene, out _);
        TestKit.Keep("shadows", lit, W, H);
        r.Options = r.Options with { Shadows = false };
        byte[] flat = Draw(r, scene, out FrameStats noShadows);
        Assert.Contains("shadows", noShadows.Culled);

        int darker = 0, brighter = 0;
        for (int i = 0; i < lit.Length; i += 4)
        {
            int d = (lit[i] + lit[i + 1] + lit[i + 2]) - (flat[i] + flat[i + 1] + flat[i + 2]);
            darker += d < -30 ? 1 : 0;
            brighter += d > 12 ? 1 : 0;
        }

        Assert.True(darker > 1000, $"only {darker} pixels are in shadow");
        Assert.True(brighter < darker / 50, $"{brighter} pixels got brighter with shadows on");

        // open ground, away from every caster, is as bright with shadows on as off (no acne, no stray shadow)
        foreach (Vector3 open in (ReadOnlySpan<Vector3>)[new(0, 0, 6), new(8, 0, 2), new(-8, 0, -8), new(-20, 0, -25)])
        {
            Assert.True(Vector3.Distance(At(lit, Pixel(scene, open)), At(flat, Pixel(scene, open))) < 4, $"open ground at {open} is shadowed");
        }

        // the ground just behind the metal ball (away from the sun) is in its shadow
        Vector3 sun = scene.Environment.SunDirection;
        var ball = new Vector3(2.5f, 1.2f, 1f);
        Vector3 shadowSpot = ball - (sun * (ball.Y / sun.Y));
        Assert.True(At(lit, Pixel(scene, shadowSpot)).Length() < At(flat, Pixel(scene, shadowSpot)).Length() * 0.8f, "the ball casts no shadow where the sun puts it");
    }

    [Fact]
    public void LocalLightsColourTheGroundNearThem()
    {
        using GpuDevice gpu = TestKit.Gpu();
        using var r = new SceneRenderer(gpu, new RenderOptions { Bloom = false });
        RenderScene scene = TestKit.Yard(out _);
        scene.Environment = EnvironmentSettings.Night;
        byte[] withLights = Draw(r, scene, out _);
        var dark = TestKit.Yard(out _);
        dark.Environment = EnvironmentSettings.Night;
        dark.Lights.Clear();
        byte[] without = Draw(r, dark, out _);

        // ring light 1 is red, at (11, 0.5, 0); light 2 is blue
        (int, int) red = Pixel(scene, new Vector3(11, 0, 0)), blue = Pixel(scene, new Vector3(11 * MathF.Cos(2 * MathF.PI / 48), 0, 11 * MathF.Sin(2 * MathF.PI / 48)));
        Vector3 dr = At(withLights, red) - At(without, red), db = At(withLights, blue) - At(without, blue);
        // the ring's lights overlap, so compare: the red light's spot gains more red than blue, the blue's the reverse
        Assert.True(dr.X > 20 && db.Z > 20, $"the lights added {dr} and {db}");
        Assert.True(dr.X - dr.Z > (db.X - db.Z) + 15, $"red spot gained {dr}, blue spot gained {db}");

        // far from every light, nothing changes
        (int, int) far = Pixel(scene, new Vector3(-30, 0, 20));
        Assert.True(Vector3.Distance(At(withLights, far), At(without, far)) < 2, "a light reached past its range");
    }

    [Fact]
    public void BloomGlowsAroundBrightThingsAndCullsWhenOff()
    {
        using GpuDevice gpu = TestKit.Gpu();
        using var r = new SceneRenderer(gpu);
        RenderScene scene = TestKit.Yard(out _);
        scene.Environment = EnvironmentSettings.Night;
        byte[] glow = Draw(r, scene, out _);
        r.Options = r.Options with { Bloom = false };
        byte[] plain = Draw(r, scene, out FrameStats off);
        Assert.Equal(9, off.Culled.Count(p => p.StartsWith("bloom", StringComparison.Ordinal)));
        Assert.DoesNotContain(off.Passes, p => p.StartsWith("bloom", StringComparison.Ordinal));

        // just beside the glow pod (at 5, 0.4, -3), the halo makes things brighter
        (int X, int Y) pod = Pixel(scene, new Vector3(5, 0.4f, -3));
        (int, int) beside = (pod.X, pod.Y - 14);
        Assert.True(At(glow, beside).Length() > At(plain, beside).Length() + 3, $"no halo: {At(glow, beside)} vs {At(plain, beside)}");
    }

    [Theory]
    [InlineData("noon")]
    [InlineData("dusk")]
    [InlineData("storm")]
    [InlineData("night")]
    public void EveryMoodDraws(string mood)
    {
        using GpuDevice gpu = TestKit.Gpu();
        using var r = new SceneRenderer(gpu);
        RenderScene scene = TestKit.Yard(out _);
        scene.Environment = EnvironmentSettings.Preset(mood)!;
        byte[] px = Draw(r, scene, out _);
        TestKit.Keep(mood, px, W, H);
        double mean = Mean(px);
        TestContext.Current.SendDiagnosticMessage($"{mood}: mean {mean:F1}");
        Assert.InRange(mean, mood == "night" ? 8 : 40, mood == "night" ? 100 : 230);
    }
}
