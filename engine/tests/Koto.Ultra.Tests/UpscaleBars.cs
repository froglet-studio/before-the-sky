using System.Numerics;
using Koto.Ultra.Upscale;

namespace Koto.Ultra.Tests;

/// <summary>Temporal upscaling: the jitter covers each output pixel, and blending jittered frames rebuilds detail without ghosts.</summary>
public class UpscaleBars
{
    private const int DW = 96, DH = 64, RW = 48, RH = 32;

    // a slanted edge and a small disc, in output-pixel units, panned right by `shift` pixels
    private static float Scene(float x, float y, float shift)
    {
        x -= shift;
        float edge = ((x - 40) * 0.94f) + (y * 0.34f) > 0 ? 1f : 0.1f;
        float disc = ((x - 20) * (x - 20)) + ((y - 40) * (y - 40)) < 36 ? 0.6f : 0f;
        return MathF.Min(1.2f, edge + disc);
    }

    private static float[] Truth(float shift)
    {
        var img = new float[DW * DH];
        for (int y = 0; y < DH; y++)
        {
            for (int x = 0; x < DW; x++)
            {
                float s = 0;
                for (int k = 0; k < 64; k++)
                {
                    s += Scene(x + (((k % 8) + 0.5f) / 8f), y + (((k / 8) + 0.5f) / 8f), shift);
                }

                img[x + (y * DW)] = s / 64;
            }
        }

        return img;
    }

    private static float[] Render(Vector2 jitter, float shift)
    {
        var img = new float[RW * RH];
        for (int j = 0; j < RH; j++)
        {
            for (int i = 0; i < RW; i++)
            {
                img[i + (j * RW)] = Scene((i + 0.5f + jitter.X) * DW / RW, (j + 0.5f + jitter.Y) * DH / RH, shift);
            }
        }

        return img;
    }

    private static double Error(float[] img, float[] truth)
    {
        double e = 0;
        int n = 0;
        for (int y = 3; y < DH - 3; y++)
        {
            for (int x = 3; x < DW - 3; x++)
            {
                e += System.Math.Abs(img[x + (y * DW)] - truth[x + (y * DW)]);
                n++;
            }
        }

        return e / n;
    }

    private static double Run(float speed, bool correctMotion, bool clamp, int frames, out double firstFrame)
    {
        var up = new TemporalUpscaler(RW, RH, DW, DH, new UpscalerSettings { NeighbourhoodClamp = clamp });
        int phases = Jitter.PhaseCount(RW, DW);
        var mv = Enumerable.Repeat(new Vector2(correctMotion ? speed : 0, 0), DW * DH).ToArray();
        float[] img = [];
        firstFrame = 0;
        for (int f = 0; f < frames; f++)
        {
            Vector2 j = Jitter.Offset(f, phases);
            img = up.Accumulate(Render(j, f * speed), j, mv);
            if (f == 0)
            {
                firstFrame = Error(img, Truth(0));
            }
        }

        return Error(img, Truth((frames - 1) * speed));
    }

    [Fact]
    public void TheJitterVisitsEveryPartOfEachOutputPixel()
    {
        int phases = Jitter.PhaseCount(RW, DW);
        Assert.Equal(32, phases);
        var cells = new HashSet<(int, int)>();
        Vector2 mean = Vector2.Zero;
        for (int f = 0; f < phases; f++)
        {
            Vector2 j = Jitter.Offset(f, phases);
            Assert.InRange(j.X, -0.5f, 0.5f);
            Assert.InRange(j.Y, -0.5f, 0.5f);
            mean += j / phases;

            // a render pixel covers 2 × 2 output pixels; split each into 2 × 2 again: 16 cells to visit
            cells.Add(((int)((j.X + 0.5f) * 4), (int)((j.Y + 0.5f) * 4)));
        }

        Assert.Equal(16, cells.Count);
        Assert.True(mean.Length() < 0.05f, $"the jitter drifts by {mean}");
        Assert.Equal(Jitter.Offset(3, phases), Jitter.Offset(3 + phases, phases));
    }

    [Fact]
    public void AJitteredProjectionMovesEveryPointByTheJitter()
    {
        const int w = 1280, h = 720;
        var jitter = new Vector2(0.3f, -0.21f);
        foreach (Matrix4x4 proj in new[] { Matrix4x4.CreatePerspectiveFieldOfView(1.0f, (float)w / h, 0.1f, 500f), Matrix4x4.CreateOrthographic(20, 12, 0.1f, 100f) })
        {
            Matrix4x4 jit = Jitter.Apply(proj, jitter, w, h);
            foreach (Vector3 p in new[] { new Vector3(1, 2, -5), new Vector3(-3, 0.5f, -40), new Vector3(0, -1, -0.5f) })
            {
                Vector2 a = Pixel(Vector4.Transform(new Vector4(p, 1), proj)), b = Pixel(Vector4.Transform(new Vector4(p, 1), jit));
                Assert.True(Vector2.Distance(b - a, jitter) < 1e-3f, $"moved by {b - a}, wanted {jitter}");
            }
        }

        static Vector2 Pixel(Vector4 c) => new(((c.X / c.W) + 1) * 0.5f * w, (1 - (c.Y / c.W)) * 0.5f * h);
    }

    [Fact]
    public void BlendingJitteredFramesRebuildsTheDetail()
    {
        // the M8 lesson's widget: an edge at quarter resolution, sharpening as jittered frames add up
        double still = Run(0, true, true, 32, out double one);
        var bilinear = new TemporalUpscaler(RW, RH, DW, DH).Accumulate(Render(Vector2.Zero, 0), Vector2.Zero, null);
        double plain = Error(bilinear, Truth(0));
        Assert.True(still < 0.5 * one, $"32 frames {still:F4} against 1 frame {one:F4}");
        Assert.True(still < 0.5 * plain, $"32 frames {still:F4} against a plain upscale {plain:F4}");
    }

    [Fact]
    public void WrongMotionVectorsGhostAndTheClampCatchesMost()
    {
        // the M8 check "where does the ghosting come from?": a panning scene with right, missing and clamped vectors
        double right = Run(0.37f, true, true, 40, out double first);
        double missing = Run(0.37f, false, false, 40, out _);
        double clamped = Run(0.37f, false, true, 40, out _);
        // moving costs some sharpness (history is resampled every frame) but must never fall below a single frame
        Assert.True(right < first, $"moving with right vectors {right:F4} against one frame {first:F4}");
        Assert.True(missing > 5 * right, $"missing vectors {missing:F4} should ghost against {right:F4}");
        Assert.True(clamped < 0.5 * missing, $"the clamp {clamped:F4} should catch most of the ghost {missing:F4}");
    }
}
