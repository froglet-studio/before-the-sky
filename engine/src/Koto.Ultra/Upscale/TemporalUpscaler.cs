using System.Numerics;

namespace Koto.Ultra.Upscale;

/// <summary>How the upscaler blends.</summary>
public sealed record UpscalerSettings
{
    /// <summary>Most frames history may stand for (higher is smoother when still, slower to react).</summary>
    public float MaxHistory { get; init; } = 24;

    /// <summary>Clamp history to the range of the current frame's nearby samples, which kills most ghosts.</summary>
    public bool NeighbourhoodClamp { get; init; } = true;

    /// <summary>
    /// Width of the reconstruction filter, in output pixels (Gaussian sigma). Narrow on purpose: history averages the
    /// current frames, so it converges to the scene blurred by this filter.
    /// </summary>
    public float FilterSigma { get; init; } = 0.4f;
}

/// <summary>
/// Koto's temporal upscaler, the CPU reference for one channel. Each frame it gets a low-resolution image rendered with
/// a sub-pixel jitter and a motion vector per output pixel. For each output pixel it reconstructs the current frame
/// from nearby jittered samples (weighted by how close each lands), fetches last frame's output where the motion
/// vector says this point was, clamps that history to the current neighbourhood's range, and blends by confidence.
/// The GPU pass does the same per pixel; the bars hold it to these numbers.
/// </summary>
public sealed class TemporalUpscaler
{
    private float[] _history;
    private float[] _historyWeight;
    private bool _hasHistory;

    /// <summary>Make one for a render and display size.</summary>
    /// <param name="renderWidth">Render width.</param>
    /// <param name="renderHeight">Render height.</param>
    /// <param name="displayWidth">Output width.</param>
    /// <param name="displayHeight">Output height.</param>
    /// <param name="settings">How it blends.</param>
    public TemporalUpscaler(int renderWidth, int renderHeight, int displayWidth, int displayHeight, UpscalerSettings? settings = null)
    {
        RenderWidth = renderWidth;
        RenderHeight = renderHeight;
        DisplayWidth = displayWidth;
        DisplayHeight = displayHeight;
        Settings = settings ?? new UpscalerSettings();
        _history = new float[displayWidth * displayHeight];
        _historyWeight = new float[displayWidth * displayHeight];
    }

    /// <summary>Render width.</summary>
    public int RenderWidth { get; }

    /// <summary>Render height.</summary>
    public int RenderHeight { get; }

    /// <summary>Output width.</summary>
    public int DisplayWidth { get; }

    /// <summary>Output height.</summary>
    public int DisplayHeight { get; }

    /// <summary>How it blends.</summary>
    public UpscalerSettings Settings { get; }

    /// <summary>Forget history (a camera cut).</summary>
    public void Reset() => _hasHistory = false;

    /// <summary>Blend in one frame.</summary>
    /// <param name="render">The jittered low-resolution image, row by row.</param>
    /// <param name="jitter">The jitter it was rendered with, render pixels (+y down).</param>
    /// <param name="motion">Per output pixel, how far (output pixels) the surface there moved since last frame; null for none.</param>
    /// <returns>The output image, row by row.</returns>
    public float[] Accumulate(float[] render, Vector2 jitter, Vector2[]? motion)
    {
        int dw = DisplayWidth, dh = DisplayHeight;
        float sx = (float)RenderWidth / dw, sy = (float)RenderHeight / dh;
        float inv2s2 = 1f / (2f * Settings.FilterSigma * Settings.FilterSigma);
        var output = new float[dw * dh];
        var weight = new float[dw * dh];
        for (int y = 0; y < dh; y++)
        {
            for (int x = 0; x < dw; x++)
            {
                // this output pixel's centre in render-pixel units; sample (i, j) sits at (i + 0.5 + jitter)
                float rx = (x + 0.5f) * sx, ry = (y + 0.5f) * sy;
                int ci = (int)MathF.Floor(rx - jitter.X), cj = (int)MathF.Floor(ry - jitter.Y);
                float sum = 0, wsum = 0, lo = float.PositiveInfinity, hi = float.NegativeInfinity, best = 0;
                for (int j = cj - 1; j <= cj + 1; j++)
                {
                    for (int i = ci - 1; i <= ci + 1; i++)
                    {
                        if (i < 0 || j < 0 || i >= RenderWidth || j >= RenderHeight)
                        {
                            continue;
                        }

                        float c = render[i + (j * RenderWidth)];
                        float ddx = (i + 0.5f + jitter.X - rx) / sx, ddy = (j + 0.5f + jitter.Y - ry) / sy;
                        float w = MathF.Exp(-((ddx * ddx) + (ddy * ddy)) * inv2s2);
                        sum += c * w;
                        wsum += w;
                        best = MathF.Max(best, w);
                        lo = MathF.Min(lo, c);
                        hi = MathF.Max(hi, c);
                    }
                }

                float current = wsum > 0 ? sum / wsum : 0;
                int o = x + (y * dw);
                float hw = 0, h = 0;
                if (_hasHistory)
                {
                    Vector2 mv = motion?[o] ?? Vector2.Zero;
                    if (History(x + 0.5f - mv.X, y + 0.5f - mv.Y, out h, out hw) && Settings.NeighbourhoodClamp)
                    {
                        h = System.Math.Clamp(h, lo, hi);
                    }
                }

                // confidence: how close the nearest sample came to this pixel's centre
                float cw = best;
                float total = MathF.Min(hw + cw, Settings.MaxHistory);
                float alpha = total > 0 ? MathF.Max(cw / total, 1f / Settings.MaxHistory) : 1;
                output[o] = hw > 0 ? h + ((current - h) * alpha) : current;
                weight[o] = total;
            }
        }

        _history = output;
        _historyWeight = weight;
        _hasHistory = true;
        return output;
    }

    // last frame's output (Catmull-Rom, which keeps edges sharp where bilinear would blur them a little every frame)
    // and its weight (bilinear) at a point in output pixels, centres at +0.5; false when it falls off screen
    private bool History(float px, float py, out float color, out float w)
    {
        float fx = px - 0.5f, fy = py - 0.5f;
        int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
        float tx = fx - x0, ty = fy - y0;
        if (x0 < 0 || y0 < 0 || x0 + 1 >= DisplayWidth || y0 + 1 >= DisplayHeight)
        {
            color = w = 0;
            return false;
        }

        float At(float[] a, int x, int y) => a[System.Math.Clamp(x, 0, DisplayWidth - 1) + (System.Math.Clamp(y, 0, DisplayHeight - 1) * DisplayWidth)];
        w = ((1 - ty) * (((1 - tx) * At(_historyWeight, x0, y0)) + (tx * At(_historyWeight, x0 + 1, y0))))
            + (ty * (((1 - tx) * At(_historyWeight, x0, y0 + 1)) + (tx * At(_historyWeight, x0 + 1, y0 + 1))));
        Span<float> wx = stackalloc float[4], wy = stackalloc float[4];
        CatmullRom(tx, wx);
        CatmullRom(ty, wy);
        float c = 0;
        for (int j = 0; j < 4; j++)
        {
            for (int i = 0; i < 4; i++)
            {
                c += wx[i] * wy[j] * At(_history, x0 - 1 + i, y0 - 1 + j);
            }
        }

        color = c;
        return true;
    }

    private static void CatmullRom(float t, Span<float> w)
    {
        float t2 = t * t, t3 = t2 * t;
        w[0] = (-0.5f * t3) + t2 - (0.5f * t);
        w[1] = (1.5f * t3) - (2.5f * t2) + 1;
        w[2] = (-1.5f * t3) + (2f * t2) + (0.5f * t);
        w[3] = (0.5f * t3) - (0.5f * t2);
    }
}
