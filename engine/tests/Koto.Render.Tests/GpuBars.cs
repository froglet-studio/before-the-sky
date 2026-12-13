using System.Numerics;
using System.Runtime.InteropServices;
using Koto.Gpu;
using Koto.Render.Frame;
using Koto.Render.Gpu;
using Koto.Render.Lighting;
using static Koto.Gpu.Native;

namespace Koto.Render.Tests;

/// <summary>The GPU passes against their CPU twins: the compute pass bins the same lights into the same clusters,
/// and the shader's BRDF gives the same numbers as the C#.</summary>
public class GpuBars
{
    [Fact]
    public void GpuClustersMatchTheCpu()
    {
        using GpuDevice gpu = TestKit.Gpu();
        using var r = new SceneRenderer(gpu, new RenderOptions { CaptureClusters = true, Bloom = false });
        RenderScene scene = TestKit.Yard(out _);
        var rng = new Random(9);
        for (int i = 0; i < 300; i++)
        {
            scene.Lights.Add(new RenderLight(LightKind.Point, new Vector3((float)((rng.NextDouble() * 60) - 30), (float)(rng.NextDouble() * 4), (float)((rng.NextDouble() * 60) - 30)),
                -Vector3.UnitY, Vector3.One, 0.5f, 0.5f + (float)(rng.NextDouble() * 5)));
        }

        const int w = 640, h = 360;
        r.RenderToPixels(scene, w, h, out FrameStats stats);
        Assert.Empty(stats.Errors);
        Assert.Contains("cluster-capture", stats.Passes);
        int[] gpuLists = r.LastClusters!;
        ClusterGrid cpu = ClusterGrid.Build(scene.Camera, w / (float)h, scene.Lights);
        Matrix4x4 view = scene.Camera.View, proj = scene.Camera.Projection(w / (float)h);

        // the GPU's float maths may round differently right at a box's edge: allow a mismatch only there
        int differ = 0, edge = 0, entries = 0;
        for (int z = 0; z < ClusterGrid.Z; z++)
        {
            for (int y = 0; y < ClusterGrid.Y; y++)
            {
                for (int x = 0; x < ClusterGrid.X; x++)
                {
                    int c = ClusterGrid.Index(x, y, z);
                    var g = new HashSet<int>(gpuLists.AsSpan((c * ClusterGrid.Stride) + 1, gpuLists[c * ClusterGrid.Stride]).ToArray());
                    var k = new HashSet<int>(cpu.Lights(c).ToArray());
                    entries += k.Count;
                    foreach (int li in g.Union(k).Where(li => g.Contains(li) != k.Contains(li)))
                    {
                        differ++;
                        (Vector3 mn, Vector3 mx) = ClusterGrid.Bounds(x, y, z, proj.M11, proj.M22, scene.Camera.Near, scene.Camera.Far);
                        float d2 = ClusterGrid.DistanceSquared(Vector3.Transform(scene.Lights[li].Position, view), mn, mx), r2 = scene.Lights[li].Range * scene.Lights[li].Range;
                        edge += MathF.Abs(d2 - r2) < 1e-3f * r2 ? 1 : 0;
                    }
                }
            }
        }

        TestContext.Current.SendDiagnosticMessage($"{entries} cluster entries, {differ} differ, all at box edges: {edge == differ}");
        Assert.True(entries > 1000);
        Assert.Equal(differ, edge);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Probe
    {
        public Vector4 N, V, L, Base;
    }

    [Fact]
    public unsafe void GpuBrdfMatchesTheCpu()
    {
        using GpuDevice gpu = TestKit.Gpu();
        var rng = new Random(5);
        var probes = new Probe[1024];
        Vector3 Unit() => Vector3.Normalize(new Vector3((float)((rng.NextDouble() * 2) - 1), (float)((rng.NextDouble() * 2) - 1), (float)((rng.NextDouble() * 2) - 1)) + new Vector3(0, 0.01f, 0));
        for (int i = 0; i < probes.Length; i++)
        {
            Vector3 n = Unit(), v = Unit(), l = Unit();
            probes[i] = new Probe
            {
                N = new Vector4(n, (float)rng.NextDouble()),
                V = new Vector4(v, 0),
                L = new Vector4(l, 0),
                Base = new Vector4((float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble(), (float)rng.NextDouble()),
            };
        }

        nint module = GpuKit.Module(gpu, GpuKit.Shader("brdf_probe"), "brdf_probe");
        nint pipe = GpuKit.ComputePipeline(gpu, module, "main", "brdf_probe");
        using GpuBuf input = GpuKit.Buffer(gpu, probes.Length * 64, BufferUsageStorage | BufferUsageCopyDst);
        using GpuBuf output = GpuKit.Buffer(gpu, probes.Length * 16, BufferUsageStorage | BufferUsageCopySrc);
        GpuKit.Write<Probe>(gpu, input, probes);
        nint bg = GpuKit.BindGroup(gpu, pipe, true, [new Bind(0, input.Buffer), new Bind(1, output.Buffer)]);
        nint enc = DeviceCreateCommandEncoder(gpu.Device, null);
        nint pass = CommandEncoderBeginComputePass(enc, null);
        ComputePassEncoderSetPipeline(pass, pipe);
        ComputePassEncoderSetBindGroup(pass, 0, bg, 0, null);
        ComputePassEncoderDispatchWorkgroups(pass, (uint)(probes.Length / 64), 1, 1);
        ComputePassEncoderEnd(pass);
        ComputePassEncoderRelease(pass);
        gpu.Submit(enc);
        float[] got = MemoryMarshal.Cast<byte, float>(GpuKit.ReadBuffer(gpu, output, probes.Length * 16)).ToArray();
        BindGroupRelease(bg);
        ComputePipelineRelease(pipe);
        ShaderModuleRelease(module);

        int nonZero = 0;
        for (int i = 0; i < probes.Length; i++)
        {
            Probe p = probes[i];
            Vector3 want = Brdf.Evaluate(new(p.N.X, p.N.Y, p.N.Z), new(p.V.X, p.V.Y, p.V.Z), new(p.L.X, p.L.Y, p.L.Z), new(p.Base.X, p.Base.Y, p.Base.Z), p.Base.W, p.N.W);
            var have = new Vector3(got[i * 4], got[(i * 4) + 1], got[(i * 4) + 2]);
            nonZero += want.Length() > 0 ? 1 : 0;
            Assert.True(Vector3.Distance(want, have) <= 1e-3f * (1 + want.Length()), $"probe {i}: cpu {want}, gpu {have}");
        }

        Assert.True(nonZero > 100);
    }
}
