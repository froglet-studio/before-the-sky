using System.Numerics;
using Koto.Render.Frame;
using Koto.Render.Lighting;

namespace Koto.Render.Tests;

/// <summary>The lighting maths' CPU twins: cluster binning, shadow cascades, the BRDF and the sky's SH ambient.</summary>
public class LightingBars
{
    private static readonly RenderCamera Cam = new(new Vector3(3, 4, 12), new Vector3(0, 1, 0), 1.0f, 0.1f, 300f);

    private static List<RenderLight> RandomLights(int n, int seed)
    {
        var rng = new Random(seed);
        var lights = new List<RenderLight>();
        for (int i = 0; i < n; i++)
        {
            var p = new Vector3((float)((rng.NextDouble() * 80) - 40), (float)(rng.NextDouble() * 6), (float)((rng.NextDouble() * 80) - 40));
            lights.Add(new RenderLight(LightKind.Point, p, -Vector3.UnitY, Vector3.One, 1, 0.5f + (float)(rng.NextDouble() * 6)));
        }

        return lights;
    }

    [Fact]
    public void EveryLightThatReachesAPixelIsInItsCluster()
    {
        // the property clustered shading rests on: skipping lights outside the cluster changes nothing
        const float w = 1920, h = 1080;
        List<RenderLight> lights = RandomLights(400, 1);
        ClusterGrid grid = ClusterGrid.Build(Cam, w / h, lights);
        Assert.Equal(0, grid.Overflow);
        Matrix4x4 view = Cam.View, proj = Cam.Projection(w / h), vp = view * proj;
        Matrix4x4.Invert(vp, out Matrix4x4 inv);
        var rng = new Random(2);
        int checkedLit = 0;
        for (int s = 0; s < 20000; s++)
        {
            float px = (float)rng.NextDouble() * w, py = (float)rng.NextDouble() * h;
            float depth = Cam.Near * MathF.Pow(Cam.Far / Cam.Near, (float)rng.NextDouble() * 0.7f);
            var ndc = new Vector2((px / w * 2) - 1, 1 - (py / h * 2));
            var viewP = new Vector3(ndc.X * depth / proj.M11, ndc.Y * depth / proj.M22, -depth);
            Matrix4x4.Invert(view, out Matrix4x4 viewInv);
            Vector3 world = Vector3.Transform(viewP, viewInv);
            ReadOnlySpan<int> list = grid.Lights(ClusterGrid.ClusterAt(px, py, w, h, depth, Cam.Near, Cam.Far));
            for (int i = 0; i < lights.Count; i++)
            {
                if (Vector3.Distance(world, lights[i].Position) < lights[i].Range * 0.999f)
                {
                    checkedLit++;
                    Assert.True(list.Contains(i), $"light {i} reaches pixel ({px}, {py}) at depth {depth} but is not in its cluster");
                }
            }
        }

        Assert.True(checkedLit > 500, $"only {checkedLit} lit samples");
    }

    [Fact]
    public void ClustersCutWorkAndRespectTheirLimits()
    {
        List<RenderLight> lights = RandomLights(512, 3);
        ClusterGrid grid = ClusterGrid.Build(Cam, 16f / 9, lights);
        double avg = Enumerable.Range(0, ClusterGrid.Count).Average(c => grid.Lights(c).Length);
        Assert.True(avg < 512 / 20.0, $"a cluster lists {avg:F1} lights on average, which is not much better than all 512");

        // a light behind the camera touches no cluster; one with a huge range touches every cluster
        var behind = new RenderLight(LightKind.Point, Cam.Position + (Vector3.Normalize(Cam.Position - Cam.Target) * 20), Vector3.UnitY, Vector3.One, 1, 5);
        var huge = new RenderLight(LightKind.Point, Vector3.Zero, Vector3.UnitY, Vector3.One, 1, 10000);
        ClusterGrid g2 = ClusterGrid.Build(Cam, 16f / 9, [behind, huge]);
        for (int c = 0; c < ClusterGrid.Count; c++)
        {
            Assert.Equal([1], g2.Lights(c).ToArray());
        }

        // more than a cluster holds: the rest are dropped and counted
        ClusterGrid full = ClusterGrid.Build(Cam, 16f / 9, [.. Enumerable.Range(0, 200).Select(_ => huge)]);
        Assert.Equal(ClusterGrid.MaxPerCluster, full.Lights(0).Length);
        Assert.Equal((200 - ClusterGrid.MaxPerCluster) * ClusterGrid.Count, full.Overflow);
    }

    [Fact]
    public void LightsFadeToZeroAtTheirRange()
    {
        Assert.Equal(0, ClusterGrid.Attenuation(5, 5));
        Assert.Equal(0, ClusterGrid.Attenuation(6, 5));
        Assert.True(ClusterGrid.Attenuation(1, 5) > ClusterGrid.Attenuation(2, 5));
        Assert.InRange(ClusterGrid.Attenuation(0.5f, 100), 3.99f, 4.0f); // inverse square well inside the range
    }

    [Fact]
    public void CascadeSplitsCoverTheShadowDistance()
    {
        float[] s = ShadowCascades.Splits(0.1f, 120f);
        Assert.Equal(ShadowCascades.Count, s.Length);
        Assert.Equal(120f, s[^1]);
        for (int i = 1; i < s.Length; i++)
        {
            Assert.True(s[i] > s[i - 1] * 1.5f, $"split {i} ({s[i]}) is not well past {s[i - 1]}");
        }

        Assert.True(s[0] < 15f, $"the first cascade reaches {s[0]} m; it should stay near the camera");
    }

    [Fact]
    public void EachCascadeHoldsItsSlice()
    {
        Vector3 sun = Vector3.Normalize(new Vector3(0.4f, 0.8f, 0.3f));
        float[] s = ShadowCascades.Splits(Cam.Near, 120f);
        Matrix4x4[] m = ShadowCascades.Fit(Cam, 16f / 9, sun, s, 2048, (new Vector3(-50, 0, -50), new Vector3(50, 10, 50)));
        for (int i = 0; i < m.Length; i++)
        {
            foreach (Vector3 c in ShadowCascades.SliceCorners(Cam, 16f / 9, i == 0 ? Cam.Near : s[i - 1], s[i]))
            {
                Vector4 p = Vector4.Transform(new Vector4(c, 1), m[i]);
                Assert.InRange(p.X, -1f, 1f);
                Assert.InRange(p.Y, -1f, 1f);
                Assert.InRange(p.Z, 0f, 1f);
            }
        }

        // a caster up high, outside the view, still lands inside the depth range
        Vector4 top = Vector4.Transform(new Vector4(0, 10, 0, 1), m[0]);
        Assert.InRange(top.Z, 0f, 1f);
    }

    [Fact]
    public void CascadesMoveInWholeTexelsSoEdgesDontCrawl()
    {
        Vector3 sun = Vector3.Normalize(new Vector3(0.4f, 0.8f, 0.3f));
        float[] s = ShadowCascades.Splits(Cam.Near, 120f);
        var bounds = (new Vector3(-50, 0, -50), new Vector3(50, 10, 50));
        Matrix4x4[] a = ShadowCascades.Fit(Cam, 16f / 9, sun, s, 2048, bounds);
        var shift = new Vector3(0.137f, 0.021f, -0.093f);
        Matrix4x4[] b = ShadowCascades.Fit(Cam with { Position = Cam.Position + shift, Target = Cam.Target + shift }, 16f / 9, sun, s, 2048, bounds);
        var fixedPoint = new Vector4(1, 0, 2, 1);
        for (int i = 0; i < a.Length; i++)
        {
            Vector4 pa = Vector4.Transform(fixedPoint, a[i]), pb = Vector4.Transform(fixedPoint, b[i]);
            float dx = (pa.X - pb.X) * 1024, dy = (pa.Y - pb.Y) * 1024;
            Assert.True(MathF.Abs(dx - MathF.Round(dx)) < 0.02f && MathF.Abs(dy - MathF.Round(dy)) < 0.02f, $"cascade {i} moved by ({dx}, {dy}) texels");
            Assert.Equal(a[i].M11, b[i].M11, 5); // same size: the radius doesn't wobble
        }
    }

    [Fact]
    public void TheBrdfIsReciprocalAndKeepsEnergy()
    {
        var rng = new Random(4);
        Vector3 n = Vector3.UnitY;
        Vector3 Dir()
        {
            while (true)
            {
                var d = new Vector3((float)((rng.NextDouble() * 2) - 1), (float)rng.NextDouble(), (float)((rng.NextDouble() * 2) - 1));
                if (d.LengthSquared() is > 0.01f and < 1f)
                {
                    return Vector3.Normalize(d);
                }
            }
        }

        for (int i = 0; i < 500; i++)
        {
            Vector3 v = Dir(), l = Dir();
            var c = new Vector3(0.8f, 0.4f, 0.2f);
            float r = (float)rng.NextDouble(), m = (float)rng.NextDouble();
            Vector3 a = Brdf.Evaluate(n, v, l, c, r, m), b = Brdf.Evaluate(n, l, v, c, r, m);
            Assert.True(Vector3.Distance(a, b) <= 1e-4f * (1 + a.Length()), $"f(v,l) {a} != f(l,v) {b}");
        }

        // white furnace: a white surface reflects at most what arrives (rough enough for the quadrature to see)
        foreach ((float rough, float metal) in (ReadOnlySpan<(float, float)>)[(0.4f, 0f), (0.7f, 0f), (1f, 0f), (0.4f, 1f), (1f, 1f)])
        {
            foreach (float vAngle in (ReadOnlySpan<float>)[0.1f, 0.8f, 1.3f])
            {
                var v = new Vector3(MathF.Sin(vAngle), MathF.Cos(vAngle), 0);
                float total = 0;
                const int steps = 256;
                for (int i = 0; i < steps; i++)
                {
                    float theta = (i + 0.5f) / steps * MathF.PI / 2;
                    for (int j = 0; j < steps * 2; j++)
                    {
                        float phi = (j + 0.5f) / (steps * 2) * 2 * MathF.PI;
                        var l = new Vector3(MathF.Sin(theta) * MathF.Cos(phi), MathF.Cos(theta), MathF.Sin(theta) * MathF.Sin(phi));
                        total += Brdf.Evaluate(n, v, l, Vector3.One, rough, metal).X * MathF.Cos(theta) * MathF.Sin(theta) * (MathF.PI / 2 / steps) * (2 * MathF.PI / (steps * 2));
                    }
                }

                // single-scatter GGX loses light on rough metal (up to ~70% at roughness 1; multi-scatter
                // compensation comes later), so the floor is lower there
                float floor = metal > 0 ? (rough >= 1 ? 0.25f : 0.6f) : 0.6f;
                Assert.True(total > floor && total <= 1.01f, $"rough {rough} metal {metal} view {vAngle}: reflects {total}");
            }
        }

        // a metal has no diffuse: black metal reflects (almost) nothing
        Assert.True(Brdf.Evaluate(n, Vector3.Normalize(new Vector3(0.3f, 1, 0)), Vector3.Normalize(new Vector3(-0.8f, 1, 0.2f)), Vector3.Zero, 0.8f, 1f).Length() < 1e-3f);
    }

    [Fact]
    public void SkyAmbientMatchesTheSky()
    {
        // a sky of constant radiance L gives irradiance pi L on every surface
        Vector3[] flat = SkyModel.ProjectIrradiance(_ => new Vector3(1, 0.5f, 0.25f));
        foreach (Vector3 n in (ReadOnlySpan<Vector3>)[Vector3.UnitY, -Vector3.UnitY, Vector3.UnitX, Vector3.Normalize(new Vector3(1, 1, 1))])
        {
            Vector3 e = SkyModel.Irradiance(flat, n);
            Assert.True(Vector3.Distance(e, MathF.PI * new Vector3(1, 0.5f, 0.25f)) < 0.01f, $"{n}: {e}");
        }

        // light only from above: up-facing surfaces get pi L, down-facing next to none
        Vector3[] top = SkyModel.ProjectIrradiance(d => d.Y > 0 ? Vector3.One : Vector3.Zero);
        Assert.InRange(SkyModel.Irradiance(top, Vector3.UnitY).X, MathF.PI * 0.95f, MathF.PI * 1.05f);
        Assert.InRange(SkyModel.Irradiance(top, -Vector3.UnitY).X, 0f, 0.15f);
        Assert.InRange(SkyModel.Irradiance(top, Vector3.UnitX).X, MathF.PI * 0.45f, MathF.PI * 0.55f);

        // the real sky: brighter toward the sun's side and from above than from the ground
        EnvironmentSettings env = EnvironmentSettings.Noon;
        Vector3[] sky = SkyModel.ProjectIrradiance(d => SkyModel.Radiance(env, d));
        Assert.True(SkyModel.Irradiance(sky, Vector3.UnitY).Length() > SkyModel.Irradiance(sky, -Vector3.UnitY).Length());
        Assert.True(SkyModel.Irradiance(sky, env.SunDirection).Length() > SkyModel.Irradiance(sky, -env.SunDirection).Length());
    }
}
