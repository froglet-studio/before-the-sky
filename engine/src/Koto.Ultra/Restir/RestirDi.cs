using System.Numerics;

namespace Koto.Ultra.Restir;

/// <summary>One pixel's visible surface, as the G-buffer gives it.</summary>
/// <param name="Position">World position.</param>
/// <param name="Normal">Unit normal.</param>
/// <param name="Depth">View depth.</param>
public readonly record struct PixelSurface(Vector3 Position, Vector3 Normal, float Depth);

/// <summary>A point light: an ember, a glow pod.</summary>
/// <param name="Position">World position.</param>
/// <param name="Intensity">Radiant intensity (one channel in the reference).</param>
public readonly record struct PointLight(Vector3 Position, float Intensity);

/// <summary>Which ReSTIR passes run.</summary>
public sealed record RestirSettings
{
    /// <summary>Lights each pixel draws at random to start (resampled importance sampling).</summary>
    public int InitialCandidates { get; init; } = 8;

    /// <summary>Reuse the last frame's reservoir at the same pixel.</summary>
    public bool Temporal { get; init; } = true;

    /// <summary>History may stand for at most this many times the new candidates.</summary>
    public float TemporalCap { get; init; } = 20;

    /// <summary>Neighbours each pixel borrows from (0 turns spatial reuse off).</summary>
    public int SpatialNeighbors { get; init; } = 4;

    /// <summary>How far, in pixels, neighbours are picked.</summary>
    public float SpatialRadius { get; init; } = 6;

    /// <summary>Check <see cref="ReuseGate"/> before borrowing.</summary>
    public bool Gate { get; init; } = true;

    /// <summary>
    /// Divide only by the candidates whose pixels could have produced the kept sample (ReSTIR's 1/Z), which removes the
    /// darkening that reuse across differently facing surfaces causes. Costs one target-pdf test per neighbour. The
    /// target leaves out shadows, so a small visibility bias remains either way.
    /// </summary>
    public bool Unbiased { get; init; }

    /// <summary>Only resampled importance sampling, no reuse.</summary>
    public static RestirSettings RisOnly { get; } = new() { Temporal = false, SpatialNeighbors = 0 };
}

/// <summary>
/// ReSTIR DI's CPU reference: direct light from many point lights, two shadow rays a pixel whatever the light count. Each pixel draws a few
/// lights at random and keeps one by its unshadowed contribution (RIS), drops it if a shadow ray finds it blocked,
/// then borrows the last frame's pick and its neighbours' picks, each judged by how much it would light this pixel.
/// The GPU passes run the same steps over the G-buffer; this twin gives the bars their reference numbers.
/// </summary>
public sealed class RestirDi
{
    private readonly PixelSurface[] _pixels;
    private readonly PointLight[] _lights;
    private readonly Func<Vector3, Vector3, bool> _blocked;
    private Reservoir[] _history;

    /// <summary>Set up a frame's inputs.</summary>
    /// <param name="width">Pixels across.</param>
    /// <param name="height">Pixels down.</param>
    /// <param name="pixels">Each pixel's surface, row by row.</param>
    /// <param name="lights">The lights.</param>
    /// <param name="blocked">The shadow ray: whether anything lies between a surface point and a light.</param>
    public RestirDi(int width, int height, PixelSurface[] pixels, PointLight[] lights, Func<Vector3, Vector3, bool> blocked)
    {
        if (pixels.Length != width * height)
        {
            throw new ArgumentException($"{pixels.Length} surfaces for {width} × {height} pixels");
        }

        Width = width;
        Height = height;
        _pixels = pixels;
        _lights = lights;
        _blocked = blocked;
        _history = new Reservoir[pixels.Length];
        Array.Fill(_history, Reservoir.Empty);
    }

    /// <summary>Pixels across.</summary>
    public int Width { get; }

    /// <summary>Pixels down.</summary>
    public int Height { get; }

    /// <summary>Shadow rays traced so far.</summary>
    public long ShadowRays { get; private set; }

    /// <summary>The target pdf: a light's unshadowed contribution at a surface (Lambert, inverse square).</summary>
    /// <param name="s">The surface.</param>
    /// <param name="l">The light.</param>
    public static float Target(in PixelSurface s, in PointLight l)
    {
        Vector3 d = l.Position - s.Position;
        float r2 = d.LengthSquared();
        float cos = Vector3.Dot(s.Normal, d) / MathF.Sqrt(r2);
        return cos > 0 ? l.Intensity * cos / r2 : 0;
    }

    /// <summary>The true image: every light, every shadow ray. What ReSTIR's one ray a pixel converges to.</summary>
    public float[] GroundTruth()
    {
        var img = new float[_pixels.Length];
        for (int p = 0; p < img.Length; p++)
        {
            double sum = 0;
            foreach (PointLight l in _lights)
            {
                float t = Target(_pixels[p], l);
                if (t > 0 && !_blocked(_pixels[p].Position, l.Position))
                {
                    sum += t;
                }
            }

            img[p] = (float)sum;
        }

        return img;
    }

    /// <summary>One sample a pixel, picking a light uniformly: the baseline ReSTIR is measured against.</summary>
    /// <param name="frame">Frame number (seeds the noise).</param>
    public float[] Uniform(uint frame)
    {
        var img = new float[_pixels.Length];
        for (int p = 0; p < img.Length; p++)
        {
            PcgRandom rng = PcgRandom.For(p, frame, 7);
            int l = rng.Next(_lights.Length);
            img[p] = Shade(p, l, _lights.Length);
        }

        return img;
    }

    /// <summary>Forget the history (a camera cut).</summary>
    public void Reset() => Array.Fill(_history, Reservoir.Empty);

    /// <summary>Render one frame: initial candidates, visibility, temporal reuse, spatial reuse, shading.</summary>
    /// <param name="frame">Frame number (seeds the noise).</param>
    /// <param name="settings">Which passes run.</param>
    /// <returns>Each pixel's direct light.</returns>
    public float[] Render(uint frame, RestirSettings settings)
    {
        int n = _pixels.Length;
        var current = new Reservoir[n];
        float sourcePdf = 1f / _lights.Length;

        // 1. initial candidates (RIS), then one shadow ray for the pick: a blocked pick is dropped (visibility reuse)
        for (int p = 0; p < n; p++)
        {
            PcgRandom rng = PcgRandom.For(p, frame, 1);
            Reservoir r = Reservoir.Empty;
            for (int k = 0; k < settings.InitialCandidates; k++)
            {
                int l = rng.Next(_lights.Length);
                r.Update(l, Target(_pixels[p], _lights[l]) / sourcePdf, rng.NextFloat());
            }

            r.Finalize(r.Sample >= 0 ? Target(_pixels[p], _lights[r.Sample]) : 0);
            if (r.Sample >= 0 && Blocked(p, r.Sample))
            {
                r.W = 0;
            }

            current[p] = r;
        }

        // 2. temporal: the camera holds still in the reference, so last frame's pixel shows the same surface
        if (settings.Temporal)
        {
            for (int p = 0; p < n; p++)
            {
                Reservoir h = _history[p];
                if (h.Sample < 0)
                {
                    continue;
                }

                PcgRandom rng = PcgRandom.For(p, frame, 2);
                Reservoir r = Reservoir.Empty;
                r.Merge(current[p], current[p].Sample >= 0 ? Target(_pixels[p], _lights[current[p].Sample]) : 0, rng.NextFloat());
                r.Merge(h, Target(_pixels[p], _lights[h.Sample]), rng.NextFloat(), settings.TemporalCap * MathF.Max(1, current[p].M));
                r.Finalize(r.Sample >= 0 ? Target(_pixels[p], _lights[r.Sample]) : 0);
                current[p] = r;
            }
        }

        // 3. spatial: borrow from a few neighbours, judging each pick by this pixel's target
        Reservoir[] output = current;
        if (settings.SpatialNeighbors > 0)
        {
            output = new Reservoir[n];
            Span<int> used = stackalloc int[settings.SpatialNeighbors + 1];
            for (int p = 0; p < n; p++)
            {
                PcgRandom rng = PcgRandom.For(p, frame, 3);
                int px = p % Width, py = p / Width;
                Reservoir r = Reservoir.Empty;
                r.Merge(current[p], current[p].Sample >= 0 ? Target(_pixels[p], _lights[current[p].Sample]) : 0, rng.NextFloat());
                int count = 0;
                used[count++] = p;
                for (int k = 0; k < settings.SpatialNeighbors; k++)
                {
                    float a = rng.NextFloat() * MathF.Tau, d = MathF.Sqrt(rng.NextFloat()) * settings.SpatialRadius;
                    int qx = System.Math.Clamp(px + (int)MathF.Round(MathF.Cos(a) * d), 0, Width - 1);
                    int qy = System.Math.Clamp(py + (int)MathF.Round(MathF.Sin(a) * d), 0, Height - 1);
                    int q = qx + (qy * Width);
                    if (q == p || (settings.Gate && !ReuseGate.Similar(_pixels[p].Normal, _pixels[p].Depth, _pixels[q].Normal, _pixels[q].Depth)))
                    {
                        continue;
                    }

                    Reservoir o = current[q];
                    r.Merge(o, o.Sample >= 0 ? Target(_pixels[p], _lights[o.Sample]) : 0, rng.NextFloat());
                    used[count++] = q;
                }

                float target = r.Sample >= 0 ? Target(_pixels[p], _lights[r.Sample]) : 0;
                if (settings.Unbiased && r.Sample >= 0)
                {
                    // 1/Z: count only the reservoirs whose pixel could have picked this light at all
                    float z = 0;
                    for (int k = 0; k < count; k++)
                    {
                        int q = used[k];
                        if (Target(_pixels[q], _lights[r.Sample]) > 0)
                        {
                            z += current[q].M;
                        }
                    }

                    r.Finalize(target, z);
                }
                else
                {
                    r.Finalize(target);
                }

                output[p] = r;
            }
        }

        // 4. shade: one shadow ray for the final pick; what survives becomes next frame's history
        var img = new float[n];
        for (int p = 0; p < n; p++)
        {
            Reservoir r = output[p];
            if (r.Sample >= 0 && r.W > 0)
            {
                if (Blocked(p, r.Sample))
                {
                    r.W = 0;
                }
                else
                {
                    img[p] = Target(_pixels[p], _lights[r.Sample]) * r.W;
                }
            }

            output[p] = r;
        }

        _history = output;
        return img;
    }

    private bool Blocked(int pixel, int light)
    {
        ShadowRays++;
        return _blocked(_pixels[pixel].Position, _lights[light].Position);
    }

    private float Shade(int pixel, int light, float invPdf)
    {
        float t = Target(_pixels[pixel], _lights[light]);
        return t > 0 && !Blocked(pixel, light) ? t * invPdf : 0;
    }
}
