namespace Koto.Gpu.Tests;

/// <summary>
/// M1's first light: wgpu draws the triangle into a texture, and the pixels read back are the triangle's colour in
/// the middle and the clear colour in the corners. A machine without wgpu-native or any adapter skips the bar,
/// unless KOTO_REQUIRE_GPU=1 (set in CI) makes that a failure.
/// </summary>
public class TriangleBars
{
    private static GpuDevice Open()
    {
        bool require = Environment.GetEnvironmentVariable("KOTO_REQUIRE_GPU") == "1";
        try
        {
            try
            {
                return GpuDevice.OpenHeadless();
            }
            catch (GpuUnavailableException) when (GpuDevice.LibraryPresent)
            {
                return GpuDevice.OpenHeadless(fallbackAdapter: true);
            }
        }
        catch (GpuUnavailableException e) when (!require)
        {
            Assert.Skip(e.Message);
            throw;
        }
    }

    private static (byte R, byte G, byte B, byte A) At(byte[] px, int w, int x, int y)
    {
        int i = ((y * w) + x) * 4;
        return (px[i], px[i + 1], px[i + 2], px[i + 3]);
    }

    private static void Near((byte R, byte G, byte B, byte A) got, (int R, int G, int B) want, string where) =>
        Assert.True(
            System.Math.Abs(got.R - want.R) <= 1 && System.Math.Abs(got.G - want.G) <= 1 && System.Math.Abs(got.B - want.B) <= 1 && got.A == 255,
            $"{where}: got {got}, want {want}");

    [Fact]
    public void TheTriangleIsDrawn()
    {
        using GpuDevice gpu = Open();
        TestContext.Current.SendDiagnosticMessage($"adapter: {gpu.AdapterName} ({gpu.Backend})");
        byte[] px = Triangle.RenderOffscreen(gpu, 64, 64);
        Assert.Equal(64 * 64 * 4, px.Length);
        Assert.Empty(GpuDevice.Errors);

        (int, int, int) orange = (255, 128, 0);
        (int, int, int) clear = (0, 0, 64);
        Near(At(px, 64, 32, 32), orange, "centre");
        Near(At(px, 64, 32, 16), orange, "near the top vertex");
        Near(At(px, 64, 2, 2), clear, "top left");
        Near(At(px, 64, 61, 2), clear, "top right");
        Near(At(px, 64, 2, 61), clear, "bottom left");
        Near(At(px, 64, 61, 61), clear, "bottom right");

        // the triangle covers about (1.2 × 1.2 / 2) / 4 = 18% of the target
        int lit = 0;
        for (int i = 0; i < px.Length; i += 4)
        {
            lit += px[i] > 200 ? 1 : 0;
        }

        double share = lit / (64.0 * 64.0);
        Assert.InRange(share, 0.16, 0.20);
    }

    [Fact]
    public void SameFrameTwice()
    {
        using GpuDevice gpu = Open();
        Assert.Equal(Triangle.RenderOffscreen(gpu), Triangle.RenderOffscreen(gpu));
    }
}
