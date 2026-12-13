using System.Diagnostics;
using System.Numerics;
using Koto.Gpu;
using Koto.Render.Assets;
using Koto.Render.Frame;
using Koto.Render.Gpu;
using Koto.Render.Graph;
using Koto.Render.Lighting;
using static Koto.Gpu.Native;

namespace Koto.Render;

/// <summary>Quality switches for a frame. Turning a feature off drops its passes from the render graph.</summary>
public sealed record RenderOptions
{
    /// <summary>Sun shadows on.</summary>
    public bool Shadows { get; init; } = true;

    /// <summary>Texels per side of each shadow cascade.</summary>
    public int ShadowResolution { get; init; } = 2048;

    /// <summary>How far sun shadows reach, metres.</summary>
    public float ShadowDistance { get; init; } = 120f;

    /// <summary>Bloom on (also off when the environment's bloom is 0).</summary>
    public bool Bloom { get; init; } = true;

    /// <summary>Half-size steps in the bloom chain.</summary>
    public int BloomLevels { get; init; } = 5;

    /// <summary>Copy the cluster light lists back after the frame (bars and the profiler).</summary>
    public bool CaptureClusters { get; init; }
}

/// <summary>What a frame did and cost: Claude and the profiler read this.</summary>
/// <param name="Width">Pixels.</param>
/// <param name="Height">Pixels.</param>
/// <param name="Passes">Passes run, in order.</param>
/// <param name="Culled">Passes the graph dropped.</param>
/// <param name="Draws">Draw calls in the opaque pass.</param>
/// <param name="Triangles">Triangles in the opaque pass.</param>
/// <param name="Lights">Local lights binned.</param>
/// <param name="TransientBytes">Graph images and buffers with no sharing.</param>
/// <param name="PhysicalBytes">What they took with sharing.</param>
/// <param name="EncodeMs">CPU time to plan and record the frame.</param>
/// <param name="GpuMs">Time from submit until the GPU was idle (an upper bound on the GPU's work).</param>
/// <param name="Errors">Errors the device reported during the frame.</param>
public sealed record FrameStats(int Width, int Height, IReadOnlyList<string> Passes, IReadOnlyList<string> Culled, int Draws, int Triangles, int Lights,
    long TransientBytes, long PhysicalBytes, double EncodeMs, double GpuMs, IReadOnlyList<string> Errors);

/// <summary>
/// The M3 renderer: clustered forward+ on wgpu, planned by a <see cref="RenderGraph"/> each frame. Passes: sun
/// shadow cascades, depth pre-pass, light culling (compute), opaque PBR with the sky, the bloom chain, and AgX
/// tonemapping. Draws a <see cref="RenderScene"/> into an image and reads it back, or into a target it is given.
/// </summary>
public sealed unsafe class SceneRenderer : IDisposable
{
    private const int FrameFloats = (16 * 4) + (13 * 4) + (16 * 4) + (9 * 4);
    private const int ObjFloats = 44;
    private const int LightFloats = 16;
    private const uint ColorHdr = TextureFormatRgba16Float;

    private readonly GpuDevice gpu;
    private readonly nint depthPipe, shadowPipe, litPipe, skyPipe, clusterPipe, bloomDownPipe, bloomUpPipe;
    private readonly Dictionary<uint, nint> tonemapPipes = [];
    private readonly nint tonemapModule;
    private readonly nint linearSampler, shadowSampler;
    private readonly GpuBuf frameBuf, lightBuf, bloomParams;
    private readonly GpuBuf[] cascadeBufs = new GpuBuf[ShadowCascades.Count];
    private readonly GpuImage dummyShadow, dummyBloom;
    private readonly Dictionary<MeshData, (GpuBuf Vb, GpuBuf Ib)> meshes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<int, GpuImage> imagePool = [];
    private readonly Dictionary<int, GpuBuf> bufferPool = [];
    private GpuBuf objBuf;
    private GpuBuf? captureBuf;

    /// <summary>Make the renderer's pipelines on a device.</summary>
    /// <param name="gpu">The device.</param>
    /// <param name="options">Quality switches.</param>
    public SceneRenderer(GpuDevice gpu, RenderOptions? options = null)
    {
        this.gpu = gpu;
        Options = options ?? new RenderOptions();
        nint Mod(string name) => GpuKit.Module(gpu, GpuKit.Shader(name), name);
        nint depth = Mod("depth"), shadow = Mod("shadow"), lit = Mod("lit"), sky = Mod("sky"), cluster = Mod("cluster"), bloom = Mod("bloom");
        tonemapModule = Mod("tonemap");
        depthPipe = GpuKit.RenderPipeline(gpu, new GpuKit.PipelineSpec("depth", depth, "vs", null)
        {
            MeshVertices = true,
            DepthFormat = TextureFormatDepth32Float,
            DepthWrite = true,
            DepthCompare = CompareFunctionLess,
        });
        shadowPipe = GpuKit.RenderPipeline(gpu, new GpuKit.PipelineSpec("shadow", shadow, "vs", null)
        {
            MeshVertices = true,
            DepthFormat = TextureFormatDepth32Float,
            DepthWrite = true,
            DepthCompare = CompareFunctionLess,
            DepthBias = 2,
            SlopeBias = 2f,
        });
        litPipe = GpuKit.RenderPipeline(gpu, new GpuKit.PipelineSpec("lit", lit, "vs", "fs")
        {
            MeshVertices = true,
            ColorFormat = ColorHdr,
            DepthFormat = TextureFormatDepth32Float,
            DepthCompare = CompareFunctionLessEqual,
        });
        skyPipe = GpuKit.RenderPipeline(gpu, new GpuKit.PipelineSpec("sky", sky, "vs", "fs")
        {
            ColorFormat = ColorHdr,
            DepthFormat = TextureFormatDepth32Float,
            DepthCompare = CompareFunctionLessEqual,
        });
        bloomDownPipe = GpuKit.RenderPipeline(gpu, new GpuKit.PipelineSpec("bloom-down", bloom, "vs", "down") { ColorFormat = ColorHdr });
        bloomUpPipe = GpuKit.RenderPipeline(gpu, new GpuKit.PipelineSpec("bloom-up", bloom, "vs", "up") { ColorFormat = ColorHdr });
        clusterPipe = GpuKit.ComputePipeline(gpu, cluster, "main", "light-cull");
        foreach (nint m in (ReadOnlySpan<nint>)[depth, shadow, lit, sky, cluster, bloom])
        {
            ShaderModuleRelease(m);
        }

        linearSampler = GpuKit.Sampler(gpu, comparison: false);
        shadowSampler = GpuKit.Sampler(gpu, comparison: true);
        frameBuf = GpuKit.Buffer(gpu, FrameFloats * 4, BufferUsageUniform | BufferUsageCopyDst);
        lightBuf = GpuKit.Buffer(gpu, ClusterGrid.MaxLights * LightFloats * 4, BufferUsageStorage | BufferUsageCopyDst);
        objBuf = GpuKit.Buffer(gpu, 64 * ObjFloats * 4, BufferUsageStorage | BufferUsageCopyDst);
        bloomParams = GpuKit.Buffer(gpu, 256 * 32, BufferUsageUniform | BufferUsageCopyDst);
        for (int i = 0; i < cascadeBufs.Length; i++)
        {
            cascadeBufs[i] = GpuKit.Buffer(gpu, 64, BufferUsageUniform | BufferUsageCopyDst);
        }

        dummyShadow = GpuKit.Image(gpu, ResourceDesc.Texture(1, 1, PixelFormat.Depth32), TextureUsageTextureBinding | TextureUsageRenderAttachment, array: true);
        dummyBloom = GpuKit.Image(gpu, ResourceDesc.Texture(1, 1, PixelFormat.Rgba16Float), TextureUsageTextureBinding | TextureUsageRenderAttachment);
        nint enc = DeviceCreateCommandEncoder(gpu.Device, null);
        foreach (GpuImage img in (ReadOnlySpan<GpuImage>)[dummyShadow, dummyBloom])
        {
            bool isDepth = img == dummyShadow;
            nint pass = GpuKit.BeginPass(enc, isDepth ? 0 : img.View, isDepth ? null : (0, 0, 0, 1), isDepth ? img.View : 0, clearDepth: true);
            RenderPassEncoderEnd(pass);
            RenderPassEncoderRelease(pass);
        }

        gpu.Submit(enc);
    }

    /// <summary>Quality switches; change between frames.</summary>
    public RenderOptions Options { get; set; }

    /// <summary>The last frame's plan.</summary>
    public CompiledGraph? LastGraph { get; private set; }

    /// <summary>The last frame's cluster lists, when <see cref="RenderOptions.CaptureClusters"/> is on.</summary>
    public int[]? LastClusters { get; private set; }

    /// <summary>Draw a scene into an image and read it back.</summary>
    /// <param name="scene">What to draw.</param>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    /// <param name="stats">What the frame did and cost.</param>
    /// <returns>RGBA bytes, display encoded, rows from the top.</returns>
    public byte[] RenderToPixels(RenderScene scene, int width, int height, out FrameStats stats)
    {
        using GpuImage target = GpuKit.Image(gpu, ResourceDesc.Texture(width, height, PixelFormat.Rgba8), TextureUsageRenderAttachment | TextureUsageCopySrc);
        stats = Render(scene, target.View, TextureFormatRgba8Unorm, width, height);
        return GpuKit.ReadImage(gpu, target.Texture, width, height);
    }

    /// <summary>Draw a scene into a view the caller owns (a window's swap-chain image, a panel's texture).</summary>
    /// <param name="scene">What to draw.</param>
    /// <param name="targetView">The target's view.</param>
    /// <param name="targetFormat">The target's format (wgpu's number).</param>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    /// <returns>What the frame did and cost.</returns>
    public FrameStats RenderTo(RenderScene scene, nint targetView, uint targetFormat, int width, int height) => Render(scene, targetView, targetFormat, width, height);

    /// <summary>Free a mesh's GPU buffers (a mesh that will not be drawn again).</summary>
    /// <param name="mesh">The mesh.</param>
    public void Forget(MeshData mesh)
    {
        if (meshes.Remove(mesh, out var b))
        {
            b.Vb.Dispose();
            b.Ib.Dispose();
        }
    }

    /// <summary>Draw a scene into a view the caller owns (a window's image).</summary>
    internal FrameStats Render(RenderScene scene, nint targetView, uint targetFormat, int width, int height)
    {
        int errorsBefore = GpuDevice.Errors.Count;
        var sw = Stopwatch.StartNew();
        float aspect = width / (float)height;
        EnvironmentSettings env = scene.Environment;
        bool shadows = Options.Shadows && env.SunDirection.Y > 0.01f && scene.Draws.Any(d => d.CastsShadow);
        bool bloomOn = Options.Bloom && env.Bloom > 0 && Options.BloomLevels > 0;
        int levels = System.Math.Clamp(Options.BloomLevels, 1, 8);
        int lightCount = System.Math.Min(scene.Lights.Count, ClusterGrid.MaxLights);

        // per-frame data
        float[] splits = ShadowCascades.Splits(scene.Camera.Near, System.Math.Min(Options.ShadowDistance, scene.Camera.Far));
        Matrix4x4[] cascades = ShadowCascades.Fit(scene.Camera, aspect, env.SunDirection, splits, Options.ShadowResolution, scene.Bounds());
        GpuKit.Write<float>(gpu, frameBuf, FrameData(scene, width, height, splits, cascades, shadows, bloomOn, lightCount, Options.ShadowResolution));
        GpuKit.Write<float>(gpu, lightBuf, LightData(scene.Lights, lightCount));
        for (int i = 0; i < cascades.Length; i++)
        {
            GpuKit.Write<float>(gpu, cascadeBufs[i], Floats(cascades[i]));
        }

        var draws = new List<(MeshData Mesh, SubMesh Sub, int Obj, bool Shadow)>();
        var objs = new List<float>();
        foreach (DrawItem d in scene.Draws)
        {
            Matrix4x4 normalM = Matrix4x4.Invert(d.World, out Matrix4x4 inv) ? Matrix4x4.Transpose(inv) : d.World;
            foreach (SubMesh sub in d.Mesh.SubMeshes)
            {
                MaterialData m = d.Materials.Count == 0 ? MaterialData.Default : d.Materials[System.Math.Min(sub.Material, d.Materials.Count - 1)];
                draws.Add((d.Mesh, sub, objs.Count / ObjFloats, d.CastsShadow));
                objs.AddRange(Floats(d.World));
                objs.AddRange(Floats(normalM));
                objs.AddRange([m.BaseColor.X, m.BaseColor.Y, m.BaseColor.Z, m.BaseColor.W, m.Roughness, m.Metallic, m.EmissiveStrength, 0, m.Emissive.X, m.Emissive.Y, m.Emissive.Z, 0]);
            }
        }

        if (objBuf.Size < objs.Count * 4)
        {
            objBuf.Dispose();
            objBuf = GpuKit.Buffer(gpu, System.Math.Max(objs.Count * 4 * 2, 64 * ObjFloats * 4), BufferUsageStorage | BufferUsageCopyDst);
        }

        GpuKit.Write<float>(gpu, objBuf, objs.ToArray());
        foreach ((MeshData mesh, _, _, _) in draws)
        {
            Upload(mesh);
        }

        // the plan
        var g = new RenderGraph();
        ResourceHandle output = g.Import("frame", ResourceDesc.Texture(width, height, PixelFormat.Rgba8), output: true);
        ResourceHandle shadowMap = default, depth = default, clusters = default, hdr = default;
        var groups = new List<nint>();
        nint enc = DeviceCreateCommandEncoder(gpu.Device, null);

        g.AddPass("shadows", b => shadowMap = b.Create("shadow-cascades", ResourceDesc.Texture(Options.ShadowResolution, Options.ShadowResolution, PixelFormat.Depth32, ShadowCascades.Count)), ctx =>
        {
            GpuImage sm = ctx.Get<GpuImage>(shadowMap);
            for (int c = 0; c < ShadowCascades.Count; c++)
            {
                nint bg = Group(groups, shadowPipe, new Bind(0, cascadeBufs[c].Buffer, 64), new Bind(1, objBuf.Buffer));
                nint pass = GpuKit.BeginPass(enc, 0, null, sm.LayerViews[c], clearDepth: true);
                RenderPassEncoderSetPipeline(pass, shadowPipe);
                RenderPassEncoderSetBindGroup(pass, 0, bg, 0, null);
                DrawAll(pass, draws, shadowOnly: true);
                RenderPassEncoderEnd(pass);
                RenderPassEncoderRelease(pass);
            }
        });

        g.AddPass("depth-prepass", b => depth = b.Create("depth", ResourceDesc.Texture(width, height, PixelFormat.Depth32)), ctx =>
        {
            nint bg = Group(groups, depthPipe, new Bind(0, frameBuf.Buffer), new Bind(1, objBuf.Buffer));
            nint pass = GpuKit.BeginPass(enc, 0, null, ctx.Get<GpuImage>(depth).View, clearDepth: true);
            RenderPassEncoderSetPipeline(pass, depthPipe);
            RenderPassEncoderSetBindGroup(pass, 0, bg, 0, null);
            DrawAll(pass, draws, shadowOnly: false);
            RenderPassEncoderEnd(pass);
            RenderPassEncoderRelease(pass);
        });

        g.AddPass("light-cull", b => clusters = b.Create("cluster-lists", ResourceDesc.Buffer(ClusterGrid.Count * ClusterGrid.Stride * 4)), ctx =>
        {
            GpuBuf cl = ctx.Get<GpuBuf>(clusters);
            nint bg = Group(groups, clusterPipe, new Bind(0, frameBuf.Buffer), new Bind(1, lightBuf.Buffer), new Bind(2, cl.Buffer), compute: true);
            nint pass = CommandEncoderBeginComputePass(enc, null);
            ComputePassEncoderSetPipeline(pass, clusterPipe);
            ComputePassEncoderSetBindGroup(pass, 0, bg, 0, null);
            ComputePassEncoderDispatchWorkgroups(pass, (ClusterGrid.Count + 63) / 64, 1, 1);
            ComputePassEncoderEnd(pass);
            ComputePassEncoderRelease(pass);
        });

        g.AddPass("opaque", b =>
        {
            if (shadows)
            {
                b.Read(shadowMap);
            }

            b.Read(clusters);
            b.Read(depth);
            hdr = b.Create("hdr", ResourceDesc.Texture(width, height, PixelFormat.Rgba16Float));
        }, ctx =>
        {
            nint sm = shadows ? ctx.Get<GpuImage>(shadowMap).View : dummyShadow.View;
            nint litBg = Group(groups, litPipe, new Bind(0, frameBuf.Buffer), new Bind(1, objBuf.Buffer), new Bind(2, lightBuf.Buffer),
                new Bind(3, ctx.Get<GpuBuf>(clusters).Buffer), new Bind(4, View: sm), new Bind(5, Sampler: shadowSampler));
            nint skyBg = Group(groups, skyPipe, new Bind(0, frameBuf.Buffer));
            Vector3 fc = env.FogColor;
            nint pass = GpuKit.BeginPass(enc, ctx.Get<GpuImage>(hdr).View, (fc.X, fc.Y, fc.Z, 1), ctx.Get<GpuImage>(depth).View, clearDepth: false, depthReadOnly: true);
            RenderPassEncoderSetPipeline(pass, litPipe);
            RenderPassEncoderSetBindGroup(pass, 0, litBg, 0, null);
            DrawAll(pass, draws, shadowOnly: false);
            RenderPassEncoderSetPipeline(pass, skyPipe);
            RenderPassEncoderSetBindGroup(pass, 0, skyBg, 0, null);
            RenderPassEncoderDraw(pass, 3, 1, 0, 0);
            RenderPassEncoderEnd(pass);
            RenderPassEncoderRelease(pass);
        });

        // bloom: down the chain, then back up; the tonemap reads the top of the climb
        var down = new ResourceHandle[levels];
        ResourceHandle bloomOut = default;
        int paramSlot = 0;
        for (int i = 0; i < levels; i++)
        {
            int li = i, slot = paramSlot++;
            ResourceHandle src = i == 0 ? hdr : down[i - 1];
            g.AddPass($"bloom-down-{i}", b =>
            {
                b.Read(src);
                down[li] = b.Create($"bloom-{li}", ResourceDesc.Texture(width >> (li + 1), height >> (li + 1), PixelFormat.Rgba16Float));
            }, ctx => BloomPass(ctx, enc, groups, bloomDownPipe, src, default, down[li], slot, first: li == 0));
        }

        bloomOut = down[levels - 1];
        for (int i = levels - 2; i >= 0; i--)
        {
            int li = i, slot = paramSlot++;
            ResourceHandle low = bloomOut;
            ResourceHandle up = default;
            g.AddPass($"bloom-up-{i}", b =>
            {
                b.Read(low);
                b.Read(down[li]);
                up = b.Create($"bloom-up-{li}", ResourceDesc.Texture(width >> (li + 1), height >> (li + 1), PixelFormat.Rgba16Float));
            }, ctx => BloomPass(ctx, enc, groups, bloomUpPipe, low, down[li], up, slot, first: false));
            bloomOut = up;
        }

        ResourceHandle bloomFinal = bloomOut;
        g.AddPass("tonemap", b =>
        {
            b.Read(hdr);
            if (bloomOn)
            {
                b.Read(bloomFinal);
            }

            b.Write(output);
        }, ctx =>
        {
            nint pipe = Tonemap(targetFormat);
            nint bg = Group(groups, pipe, new Bind(0, frameBuf.Buffer), new Bind(1, Sampler: linearSampler), new Bind(2, View: ctx.Get<GpuImage>(hdr).View),
                new Bind(3, View: bloomOn ? ctx.Get<GpuImage>(bloomFinal).View : dummyBloom.View));
            nint pass = GpuKit.BeginPass(enc, targetView, (0, 0, 0, 1), 0, clearDepth: false);
            RenderPassEncoderSetPipeline(pass, pipe);
            RenderPassEncoderSetBindGroup(pass, 0, bg, 0, null);
            RenderPassEncoderDraw(pass, 3, 1, 0, 0);
            RenderPassEncoderEnd(pass);
            RenderPassEncoderRelease(pass);
        });

        long clusterBytes = ClusterGrid.Count * ClusterGrid.Stride * 4;
        if (Options.CaptureClusters)
        {
            captureBuf ??= GpuKit.Buffer(gpu, clusterBytes, BufferUsageCopySrc | BufferUsageCopyDst);
            g.AddPass("cluster-capture", b =>
            {
                b.Read(clusters);
                b.SideEffect();
            }, ctx => CommandEncoderCopyBufferToBuffer(enc, ctx.Get<GpuBuf>(clusters).Buffer, 0, captureBuf.Buffer, 0, (ulong)clusterBytes));
        }

        CompiledGraph plan = g.Compile();
        LastGraph = plan;
        plan.Execute((index, desc) => index == output.Index ? (object)new GpuImage { Texture = 0, View = targetView, Desc = desc, Owned = false } : Physical(plan.Resources[index].Slot, desc));
        double encodeMs = sw.Elapsed.TotalMilliseconds;
        sw.Restart();
        gpu.Submit(enc);
        GpuKit.Finish(gpu);
        double gpuMs = sw.Elapsed.TotalMilliseconds;
        foreach (nint bg in groups)
        {
            BindGroupRelease(bg);
        }

        LastClusters = null;
        if (Options.CaptureClusters && captureBuf is not null)
        {
            byte[] raw = GpuKit.ReadBuffer(gpu, captureBuf, clusterBytes);
            LastClusters = new int[raw.Length / 4];
            Buffer.BlockCopy(raw, 0, LastClusters, 0, raw.Length);
        }

        IReadOnlyList<string> all = GpuDevice.Errors;
        return new FrameStats(width, height, plan.Passes, plan.Culled, draws.Count, draws.Sum(d => d.Sub.IndexCount / 3), lightCount,
            plan.TransientBytes, plan.PhysicalBytes, encodeMs, gpuMs, [.. all.Skip(errorsBefore)]);
    }

    private void BloomPass(PassContext ctx, nint enc, List<nint> groups, nint pipe, ResourceHandle src, ResourceHandle cur, ResourceHandle dst, int slot, bool first)
    {
        GpuImage s = ctx.Get<GpuImage>(src), d = ctx.Get<GpuImage>(dst);
        GpuKit.Write<float>(gpu, bloomParams, [1f / s.Desc.Width, 1f / s.Desc.Height, first ? 1 : 0, 0], slot * 256);
        Bind p = new(0, bloomParams.Buffer, 16, Offset: (ulong)slot * 256);
        nint bg = pipe == bloomUpPipe
            ? Group(groups, pipe, p, new Bind(1, Sampler: linearSampler), new Bind(2, View: s.View), new Bind(3, View: ctx.Get<GpuImage>(cur).View))
            : Group(groups, pipe, p, new Bind(1, Sampler: linearSampler), new Bind(2, View: s.View));
        nint pass = GpuKit.BeginPass(enc, d.View, (0, 0, 0, 1), 0, clearDepth: false);
        RenderPassEncoderSetPipeline(pass, pipe);
        RenderPassEncoderSetBindGroup(pass, 0, bg, 0, null);
        RenderPassEncoderDraw(pass, 3, 1, 0, 0);
        RenderPassEncoderEnd(pass);
        RenderPassEncoderRelease(pass);
    }

    private nint Group(List<nint> groups, nint pipeline, params ReadOnlySpan<Bind> binds) => Group(groups, pipeline, false, binds);

    private nint Group(List<nint> groups, nint pipeline, bool compute, params ReadOnlySpan<Bind> binds)
    {
        nint bg = GpuKit.BindGroup(gpu, pipeline, compute, binds);
        groups.Add(bg);
        return bg;
    }

    private nint Group(List<nint> groups, nint pipeline, Bind a, Bind b, Bind c, bool compute) => Group(groups, pipeline, compute, [a, b, c]);

    private void DrawAll(nint pass, List<(MeshData Mesh, SubMesh Sub, int Obj, bool Shadow)> draws, bool shadowOnly)
    {
        MeshData? bound = null;
        foreach ((MeshData mesh, SubMesh sub, int obj, bool shadow) in draws)
        {
            if (shadowOnly && !shadow)
            {
                continue;
            }

            if (!ReferenceEquals(bound, mesh))
            {
                (GpuBuf vb, GpuBuf ib) = meshes[mesh];
                RenderPassEncoderSetVertexBuffer(pass, 0, vb.Buffer, 0, WholeSize);
                RenderPassEncoderSetIndexBuffer(pass, ib.Buffer, IndexFormatUint32, 0, WholeSize);
                bound = mesh;
            }

            RenderPassEncoderDrawIndexed(pass, (uint)sub.IndexCount, 1, (uint)sub.FirstIndex, 0, (uint)obj);
        }
    }

    private void Upload(MeshData mesh)
    {
        if (meshes.ContainsKey(mesh))
        {
            return;
        }

        GpuBuf vb = GpuKit.Buffer(gpu, mesh.Vertices.Length * 4, BufferUsageVertex | BufferUsageCopyDst);
        GpuBuf ib = GpuKit.Buffer(gpu, mesh.Indices.Length * 4, BufferUsageIndex | BufferUsageCopyDst);
        GpuKit.Write<float>(gpu, vb, mesh.Vertices);
        GpuKit.Write<uint>(gpu, ib, mesh.Indices);
        meshes[mesh] = (vb, ib);
    }

    private object Physical(int slot, ResourceDesc desc)
    {
        if (desc.Kind == ResourceKind.Buffer)
        {
            if (!bufferPool.TryGetValue(slot, out GpuBuf? b) || b.Size < desc.Size)
            {
                b?.Dispose();
                b = GpuKit.Buffer(gpu, desc.Size, BufferUsageStorage | BufferUsageCopySrc | BufferUsageCopyDst);
                bufferPool[slot] = b;
            }

            return b;
        }

        if (!imagePool.TryGetValue(slot, out GpuImage? img) || img.Desc != desc)
        {
            img?.Dispose();
            img = GpuKit.Image(gpu, desc, TextureUsageRenderAttachment | TextureUsageTextureBinding);
            imagePool[slot] = img;
        }

        return img;
    }

    private nint Tonemap(uint format)
    {
        if (!tonemapPipes.TryGetValue(format, out nint p))
        {
            p = GpuKit.RenderPipeline(gpu, new GpuKit.PipelineSpec("tonemap", tonemapModule, "vs", "fs") { ColorFormat = format });
            tonemapPipes[format] = p;
        }

        return p;
    }

    /// <summary>The frame block, in <c>common.wgsl</c>'s order.</summary>
    internal static float[] FrameData(RenderScene scene, int width, int height, float[] splits, Matrix4x4[] cascades, bool shadows, bool bloom, int lightCount, int shadowResolution)
    {
        RenderCamera cam = scene.Camera;
        EnvironmentSettings env = scene.Environment;
        Matrix4x4 view = cam.View, proj = cam.Projection(width / (float)height), vp = view * proj;
        Matrix4x4.Invert(vp, out Matrix4x4 inv);
        var f = new List<float>(FrameFloats);
        foreach (Matrix4x4 m in (ReadOnlySpan<Matrix4x4>)[view, proj, vp, inv])
        {
            f.AddRange(Floats(m));
        }

        f.AddRange([cam.Position.X, cam.Position.Y, cam.Position.Z, 0]);
        f.AddRange([width, height, 1f / width, 1f / height]);
        f.AddRange([cam.Near, cam.Far, MathF.Log(cam.Far / cam.Near), lightCount]);
        f.AddRange([proj.M11, proj.M22, 0, 0]);
        f.AddRange([env.SunDirection.X, env.SunDirection.Y, env.SunDirection.Z, shadows ? 1 : 0]);
        f.AddRange([env.SunColor.X, env.SunColor.Y, env.SunColor.Z, 0]);
        f.AddRange([env.Zenith.X, env.Zenith.Y, env.Zenith.Z, env.SunGlow]);
        f.AddRange([env.Horizon.X, env.Horizon.Y, env.Horizon.Z, 0]);
        f.AddRange([env.Ground.X, env.Ground.Y, env.Ground.Z, 0]);
        f.AddRange([env.FogColor.X, env.FogColor.Y, env.FogColor.Z, env.FogDensity]);
        f.AddRange([env.FogHeightFalloff, env.Ambient, env.Exposure, bloom ? env.Bloom : 0]);
        f.AddRange([splits[0], splits[1], splits[2], splits[3]]);
        f.AddRange([shadowResolution, 1.5f, 0, 0]);
        foreach (Matrix4x4 m in cascades)
        {
            f.AddRange(Floats(m));
        }

        foreach (Vector3 c in SkyModel.ProjectIrradiance(d => SkyModel.Radiance(env, d), 32))
        {
            f.AddRange([c.X, c.Y, c.Z, 0]);
        }

        return [.. f];
    }

    private static float[] LightData(IReadOnlyList<RenderLight> lights, int count)
    {
        var f = new float[System.Math.Max(1, count) * LightFloats];
        for (int i = 0; i < count; i++)
        {
            RenderLight l = lights[i];
            Vector3 c = l.Color * l.Intensity;
            Vector3 d = l.Direction.LengthSquared() > 0 ? Vector3.Normalize(l.Direction) : -Vector3.UnitY;
            ReadOnlySpan<float> v =
            [
                l.Position.X, l.Position.Y, l.Position.Z, l.Range,
                c.X, c.Y, c.Z, l.Kind == LightKind.Spot ? 1 : 0,
                d.X, d.Y, d.Z, MathF.Cos(l.OuterAngle),
                MathF.Cos(System.Math.Min(l.InnerAngle, l.OuterAngle - 0.001f)), 0, 0, 0,
            ];
            v.CopyTo(f.AsSpan(i * LightFloats));
        }

        return f;
    }

    private static float[] Floats(Matrix4x4 m) =>
        [m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44];

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach ((GpuBuf vb, GpuBuf ib) in meshes.Values)
        {
            vb.Dispose();
            ib.Dispose();
        }

        foreach (GpuImage i in imagePool.Values)
        {
            i.Dispose();
        }

        foreach (GpuBuf b in bufferPool.Values)
        {
            b.Dispose();
        }

        foreach (GpuBuf b in (ReadOnlySpan<GpuBuf>)[frameBuf, lightBuf, objBuf, bloomParams, .. cascadeBufs])
        {
            b.Dispose();
        }

        captureBuf?.Dispose();
        dummyShadow.Dispose();
        dummyBloom.Dispose();
        foreach (nint p in (ReadOnlySpan<nint>)[depthPipe, shadowPipe, litPipe, skyPipe, bloomDownPipe, bloomUpPipe, .. tonemapPipes.Values])
        {
            RenderPipelineRelease(p);
        }

        ComputePipelineRelease(clusterPipe);
        ShaderModuleRelease(tonemapModule);
        SamplerRelease(linearSampler);
        SamplerRelease(shadowSampler);
    }
}
