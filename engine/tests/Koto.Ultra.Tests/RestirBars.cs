using System.Numerics;
using Koto.Ultra.Bvh;
using Koto.Ultra.Restir;

namespace Koto.Ultra.Tests;

/// <summary>ReSTIR DI's CPU reference: reservoirs pick fairly, reuse cuts noise, and the gate stops light bleeding across edges.</summary>
public class RestirBars
{
    private const int W = 32, H = 32;

    // left half: a floor facing up; right half: a ceiling 4 m above facing down. A slab of debris hangs between them.
    private static RestirDi Scene(out float[] truth)
    {
        var pixels = new PixelSurface[W * H];
        var cam = new Vector3(0, 2, 20);
        for (int y = 0; y < H; y++)
        {
            for (int x = 0; x < W; x++)
            {
                bool floor = x < W / 2;
                var p = new Vector3(((x + 0.5f) / W * 16) - 8, floor ? 0 : 4, ((y + 0.5f) / H * 16) - 8);
                pixels[x + (y * W)] = new PixelSurface(p, floor ? Vector3.UnitY : -Vector3.UnitY, Vector3.Distance(p, cam));
            }
        }

        var rng = new Random(11);
        var lights = new PointLight[200];
        for (int i = 0; i < lights.Length; i++)
        {
            var p = new Vector3(Meshes.Rand(rng) * 10, 2 + (Meshes.Rand(rng) * 4), Meshes.Rand(rng) * 10);
            if (MathF.Abs(p.Y - 2) < 0.4f)
            {
                p.Y += 0.8f * MathF.Sign(p.Y - 2 + 0.01f);
            }

            lights[i] = new PointLight(p, 0.2f + (4f * (float)rng.NextDouble() * (float)rng.NextDouble()));
        }

        var debris = new List<Vector3>();
        for (int t = 0; t < 120; t++)
        {
            var c = new Vector3(Meshes.Rand(rng) * 9, 2 + (Meshes.Rand(rng) * 0.3f), Meshes.Rand(rng) * 9);
            var a = new Vector3(Meshes.Rand(rng), 0, Meshes.Rand(rng)) * 1.5f;
            var b = new Vector3(Meshes.Rand(rng), 0.2f * Meshes.Rand(rng), Meshes.Rand(rng)) * 1.5f;
            debris.AddRange([c, c + a, c + b]);
        }

        var blas = new Blas([.. debris], Enumerable.Range(0, debris.Count).Select(i => (uint)i).ToArray());
        var restir = new RestirDi(W, H, pixels, lights, (from, to) => blas.Occluded(new Ray(from, to - from, 0.9999f)));
        truth = restir.GroundTruth();
        return restir;
    }

    private static double Error(float[] img, float[] truth)
    {
        double se = 0, mean = 0;
        for (int i = 0; i < img.Length; i++)
        {
            se += (img[i] - truth[i]) * (img[i] - truth[i]);
            mean += truth[i];
        }

        return System.Math.Sqrt(se / img.Length) / (mean / img.Length);
    }

    [Fact]
    public void AReservoirKeepsEachCandidateInProportionToItsWeight()
    {
        float[] weights = [1, 2, 3, 4, 0];
        var counts = new int[weights.Length];
        var merged = new int[weights.Length];
        const int trials = 200000;
        for (int t = 0; t < trials; t++)
        {
            var rng = new PcgRandom((uint)t);
            Reservoir r = Reservoir.Empty;
            for (int i = 0; i < weights.Length; i++)
            {
                r.Update(i, weights[i], rng.NextFloat());
            }

            counts[r.Sample]++;

            // the same candidates split over two reservoirs, then merged, pick with the same odds
            Reservoir a = Reservoir.Empty, b = Reservoir.Empty;
            a.Update(0, 1, rng.NextFloat());
            a.Update(3, 4, rng.NextFloat());
            b.Update(1, 2, rng.NextFloat());
            b.Update(2, 3, rng.NextFloat());
            b.Update(4, 0, rng.NextFloat());

            // a target of 1 everywhere: W = WeightSum / M, and the merge weight W × M gives the sum back
            a.Finalize(1);
            b.Finalize(1);
            Reservoir m = Reservoir.Empty;
            m.Merge(a, 1, rng.NextFloat());
            m.Merge(b, 1, rng.NextFloat());
            merged[m.Sample]++;
            Assert.Equal(5, m.M);
        }

        for (int i = 0; i < weights.Length; i++)
        {
            double want = weights[i] / 10.0;
            Assert.InRange(counts[i] / (double)trials, want - 0.005, want + 0.005);
        }

        // merging picks each reservoir by its own sum, then its sample within it: the same odds as one stream
        Assert.InRange(merged[0] / (double)trials, 0.095, 0.105);
        Assert.InRange(merged[3] / (double)trials, 0.395, 0.405);
        Assert.Equal(0, merged[4]);
    }

    [Fact]
    public void EachStageOfReuseCutsTheNoise()
    {
        // the M8 lesson's widget: 200 lights, one sample a pixel; spatial then temporal reuse take the error down
        RestirDi restir = Scene(out float[] truth);
        double uniform = Error(restir.Uniform(0), truth);
        double ris = Error(restir.Render(0, RestirSettings.RisOnly), truth);
        restir.Reset();
        double spatial = Error(restir.Render(0, new RestirSettings { Temporal = false }), truth);
        restir.Reset();
        float[] img = [];
        long raysBefore = restir.ShadowRays;
        for (uint f = 0; f < 8; f++)
        {
            img = restir.Render(f, new RestirSettings());
        }

        double full = Error(img, truth);
        Assert.True(ris < 0.5 * uniform, $"RIS {ris:F3} against uniform {uniform:F3}");
        Assert.True(spatial < 0.75 * ris, $"spatial {spatial:F3} against RIS {ris:F3}");
        Assert.True(full < 0.9 * spatial, $"temporal + spatial {full:F3} against spatial {spatial:F3}");
        Assert.True(full < 0.25 * uniform, $"full ReSTIR {full:F3} against uniform {uniform:F3}");

        // at most two shadow rays a pixel a frame (one for the pick, one to shade), whatever the light count
        Assert.True(restir.ShadowRays - raysBefore <= 2L * W * H * 8);
    }

    [Fact]
    public void TheGateStopsReuseFromDarkeningAcrossAnEdge()
    {
        // the M8 lesson's failure mode: borrowing across an edge (here floor next to ceiling) counts candidates that
        // could never light this pixel, so edges go dark. The gate, or ReSTIR's 1/Z, takes most of that away.
        RestirDi restir = Scene(out float[] truth);
        double Bias(RestirSettings s)
        {
            var sum = new double[W * H];
            const int frames = 64;
            for (uint f = 0; f < frames; f++)
            {
                float[] img = restir.Render(f + 100, s);
                for (int i = 0; i < img.Length; i++)
                {
                    sum[i] += img[i];
                }
            }

            double est = 0, tru = 0;
            for (int y = 0; y < H; y++)
            {
                for (int x = (W / 2) - 4; x < (W / 2) + 4; x++)
                {
                    est += sum[x + (y * W)] / frames;
                    tru += truth[x + (y * W)];
                }
            }

            return (est - tru) / tru;
        }

        double ungated = Bias(new RestirSettings { Temporal = false, Gate = false });
        double gated = Bias(new RestirSettings { Temporal = false });
        double unbiased = Bias(new RestirSettings { Temporal = false, Gate = false, Unbiased = true });
        Assert.True(ungated < -0.12, $"without the gate the edge should go visibly dark: {ungated:P1}");

        // what is left is the visibility bias every fast ReSTIR has (the target leaves out shadows); the denoiser sees it as noise
        Assert.True(System.Math.Abs(gated) < System.Math.Abs(ungated) / 3, $"with the gate the edge is off by {gated:P1}, without {ungated:P1}");
        Assert.True(System.Math.Abs(unbiased) < System.Math.Abs(ungated) / 2, $"with 1/Z the edge is off by {unbiased:P1}, without {ungated:P1}");
    }

    [Fact]
    public void TheGateRejectsCreasesAndDepthJumpsButNotAFlatFloor()
    {
        Assert.True(ReuseGate.Similar(Vector3.UnitY, 10, Vector3.UnitY, 10.5f));
        Assert.False(ReuseGate.Similar(Vector3.UnitY, 10, Vector3.UnitY, 12f));
        Assert.False(ReuseGate.Similar(Vector3.UnitY, 10, Vector3.Normalize(new Vector3(1, 1, 0)), 10));
        Assert.False(ReuseGate.Similar(Vector3.UnitY, 10, -Vector3.UnitY, 10));
    }
}
