using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using static Koto.Gpu.Native;

namespace Koto.Gpu;

/// <summary>A UI vertex: position in pixels, texture coordinates, and RGBA8 colour (Dear ImGui's layout, 20 bytes).</summary>
/// <param name="Position">Pixels.</param>
/// <param name="Uv">Texture coordinates.</param>
/// <param name="Color">RGBA, one byte each, red lowest.</param>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct UiVertex(Vector2 Position, Vector2 Uv, uint Color);

/// <summary>One draw: a run of indices with one texture and one clip rectangle.</summary>
/// <param name="Texture">A texture from <see cref="UiRenderer.CreateTexture"/>.</param>
/// <param name="Clip">Clip rectangle in pixels: min x, min y, max x, max y.</param>
/// <param name="IndexOffset">First index in the list.</param>
/// <param name="IndexCount">How many indices.</param>
/// <param name="VertexOffset">Added to every index.</param>
public readonly record struct UiDrawCmd(ulong Texture, Vector4 Clip, uint IndexOffset, uint IndexCount, uint VertexOffset);

/// <summary>
/// Draws 2D UI triangle lists (Dear ImGui's draw data) with wgpu: alpha blending, one texture and one scissor
/// rectangle per draw. It knows nothing about ImGui; the editor hands it vertices, 16-bit indices and draws.
/// Draws into a window's swap chain or into a texture read back as pixels (screenshots and bars).
/// </summary>
public sealed unsafe class UiRenderer : IDisposable
{
    /// <summary>The shader: an orthographic projection, vertex colour times the texture.</summary>
    public const string Wgsl = """
        struct U { proj: mat4x4f, linear: f32 }
        @group(0) @binding(0) var<uniform> u: U;
        @group(1) @binding(0) var samp: sampler;
        @group(1) @binding(1) var tex: texture_2d<f32>;
        struct VIn { @location(0) pos: vec2f, @location(1) uv: vec2f, @location(2) col: vec4f }
        struct VOut { @builtin(position) pos: vec4f, @location(0) col: vec4f, @location(1) uv: vec2f }
        @vertex
        fn vs(i: VIn) -> VOut {
            var o: VOut;
            o.pos = u.proj * vec4f(i.pos, 0.0, 1.0);
            var c = i.col;
            if (u.linear > 0.5) { c = vec4f(pow(c.rgb, vec3f(2.2)), c.a); }
            o.col = c;
            o.uv = i.uv;
            return o;
        }
        @fragment
        fn fs(i: VOut) -> @location(0) vec4f {
            var t = textureSample(tex, samp, i.uv);
            // textures hold display-encoded colour (fonts, a game's frame); an sRGB target re-encodes on write
            if (u.linear > 0.5) { t = vec4f(pow(t.rgb, vec3f(2.2)), t.a); }
            return i.col * t;
        }
        """;

    private readonly GpuDevice gpu;
    private readonly nint uniformLayout, textureLayout, pipelineLayout, sampler, uniforms, uniformGroup;
    private readonly Dictionary<uint, nint> pipelines = [];
    private readonly Dictionary<ulong, (nint Texture, nint View, nint Group, int Width, int Height)> textures = [];
    private readonly List<UiVertex> vertices = [];
    private readonly List<ushort> indices = [];
    private readonly List<UiDrawCmd> cmds = [];
    private nint vbuf, ibuf;
    private ulong vcap, icap, nextTexture = 1;

    /// <summary>Make a renderer on a device.</summary>
    /// <param name="gpu">The device.</param>
    public UiRenderer(GpuDevice gpu)
    {
        this.gpu = gpu;
        var ue = new BindGroupLayoutEntry
        {
            Binding = 0,
            Visibility = ShaderStageVertex | ShaderStageFragment,
            Buffer = new BufferBindingLayout { Type = BufferBindingTypeUniform, MinBindingSize = 80 },
        };
        var ud = new BindGroupLayoutDescriptor { Label = StringView.Null, EntryCount = 1, Entries = &ue };
        uniformLayout = DeviceCreateBindGroupLayout(gpu.Device, &ud);
        BindGroupLayoutEntry* te = stackalloc BindGroupLayoutEntry[2];
        te[0] = new BindGroupLayoutEntry { Binding = 0, Visibility = ShaderStageFragment, Sampler = new SamplerBindingLayout { Type = SamplerBindingTypeFiltering } };
        te[1] = new BindGroupLayoutEntry
        {
            Binding = 1,
            Visibility = ShaderStageFragment,
            Texture = new TextureBindingLayout { SampleType = TextureSampleTypeFloat, ViewDimension = TextureViewDimension2D },
        };
        var td = new BindGroupLayoutDescriptor { Label = StringView.Null, EntryCount = 2, Entries = te };
        textureLayout = DeviceCreateBindGroupLayout(gpu.Device, &td);
        nint* layouts = stackalloc nint[] { uniformLayout, textureLayout };
        var pld = new PipelineLayoutDescriptor { Label = StringView.Null, BindGroupLayoutCount = 2, BindGroupLayouts = layouts };
        pipelineLayout = DeviceCreatePipelineLayout(gpu.Device, &pld);
        var sd = new SamplerDescriptor
        {
            Label = StringView.Null,
            AddressModeU = AddressModeClampToEdge,
            AddressModeV = AddressModeClampToEdge,
            AddressModeW = AddressModeClampToEdge,
            MagFilter = FilterModeLinear,
            MinFilter = FilterModeLinear,
            MipmapFilter = MipmapFilterModeLinear,
            LodMaxClamp = 32,
            MaxAnisotropy = 1,
        };
        sampler = DeviceCreateSampler(gpu.Device, &sd);
        var bd = new BufferDescriptor { Label = StringView.Null, Usage = BufferUsageUniform | BufferUsageCopyDst, Size = 80 };
        uniforms = DeviceCreateBuffer(gpu.Device, &bd);
        var be = new BindGroupEntry { Binding = 0, Buffer = uniforms, Size = 80 };
        var bgd = new BindGroupDescriptor { Label = StringView.Null, Layout = uniformLayout, EntryCount = 1, Entries = &be };
        uniformGroup = DeviceCreateBindGroup(gpu.Device, &bgd);
    }

    /// <summary>The device.</summary>
    public GpuDevice Gpu => gpu;

    /// <summary>Make an RGBA8 texture from pixels; returns its id for <see cref="UiDrawCmd.Texture"/>.</summary>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    /// <param name="rgba">width × height × 4 bytes, or empty to leave it blank.</param>
    public ulong CreateTexture(int width, int height, ReadOnlySpan<byte> rgba) => MakeTexture(width, height, rgba, false);

    /// <summary>
    /// Make an RGBA8 texture something else draws into (a game's frame shown in a panel); returns its id. Draw into
    /// <see cref="ViewOf"/>, then use the id like any texture.
    /// </summary>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    public ulong CreateTarget(int width, int height) => MakeTexture(width, height, [], true);

    /// <summary>A texture's view (to render into a target).</summary>
    /// <param name="id">The texture.</param>
    public nint ViewOf(ulong id) => textures[id].View;

    /// <summary>A texture's size.</summary>
    /// <param name="id">The texture.</param>
    public (int Width, int Height) SizeOf(ulong id) => (textures[id].Width, textures[id].Height);

    private ulong MakeTexture(int width, int height, ReadOnlySpan<byte> rgba, bool target)
    {
        var td = new TextureDescriptor
        {
            Label = StringView.Null,
            Usage = TextureUsageTextureBinding | TextureUsageCopyDst | (target ? TextureUsageRenderAttachment | TextureUsageCopySrc : 0),
            Dimension = TextureDimension2D,
            Size = new Extent3D { Width = (uint)width, Height = (uint)height, DepthOrArrayLayers = 1 },
            Format = TextureFormatRgba8Unorm,
            MipLevelCount = 1,
            SampleCount = 1,
        };
        nint tex = DeviceCreateTexture(gpu.Device, &td);
        nint view = TextureCreateView(tex, null);
        BindGroupEntry* e = stackalloc BindGroupEntry[2];
        e[0] = new BindGroupEntry { Binding = 0, Sampler = sampler };
        e[1] = new BindGroupEntry { Binding = 1, TextureView = view };
        var bgd = new BindGroupDescriptor { Label = StringView.Null, Layout = textureLayout, EntryCount = 2, Entries = e };
        nint group = DeviceCreateBindGroup(gpu.Device, &bgd);
        ulong id = nextTexture++;
        textures[id] = (tex, view, group, width, height);
        if (!rgba.IsEmpty)
        {
            UpdateTexture(id, 0, 0, width, height, rgba, width * 4);
        }

        return id;
    }

    /// <summary>Write a rectangle of a texture.</summary>
    /// <param name="id">The texture.</param>
    /// <param name="x">Left, pixels.</param>
    /// <param name="y">Top, pixels.</param>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    /// <param name="rgba">The pixels, starting at the rectangle's top left.</param>
    /// <param name="pitch">Bytes from one row to the next in <paramref name="rgba"/>.</param>
    public void UpdateTexture(ulong id, int x, int y, int width, int height, ReadOnlySpan<byte> rgba, int pitch)
    {
        var t = textures[id];
        var dst = new TexelCopyTextureInfo { Texture = t.Texture, Origin = new Origin3D { X = (uint)x, Y = (uint)y }, Aspect = TextureAspectAll };
        var layout = new TexelCopyBufferLayout { BytesPerRow = (uint)pitch, RowsPerImage = (uint)height };
        var size = new Extent3D { Width = (uint)width, Height = (uint)height, DepthOrArrayLayers = 1 };
        int bytes = (pitch * (height - 1)) + (width * 4);
        fixed (byte* p = rgba)
        {
            QueueWriteTexture(gpu.Queue, &dst, p, (nuint)bytes, &layout, &size);
        }
    }

    /// <summary>Free a texture.</summary>
    /// <param name="id">The texture.</param>
    public void DestroyTexture(ulong id)
    {
        if (textures.Remove(id, out var t))
        {
            BindGroupRelease(t.Group);
            TextureViewRelease(t.View);
            TextureRelease(t.Texture);
        }
    }

    /// <summary>Start a frame: forget the last frame's lists.</summary>
    public void Begin()
    {
        vertices.Clear();
        indices.Clear();
        cmds.Clear();
    }

    /// <summary>Add one draw list (vertices, indices, and draws that index into them).</summary>
    /// <param name="vtx">Its vertices.</param>
    /// <param name="idx">Its indices.</param>
    /// <param name="draws">Its draws, offsets relative to this list.</param>
    public void Add(ReadOnlySpan<UiVertex> vtx, ReadOnlySpan<ushort> idx, ReadOnlySpan<UiDrawCmd> draws)
    {
        uint vbase = (uint)vertices.Count, ibase = (uint)indices.Count;
        foreach (UiVertex v in vtx)
        {
            vertices.Add(v);
        }

        foreach (ushort i in idx)
        {
            indices.Add(i);
        }

        foreach (UiDrawCmd d in draws)
        {
            cmds.Add(d with { IndexOffset = d.IndexOffset + ibase, VertexOffset = d.VertexOffset + vbase });
        }
    }

    /// <summary>Record the frame's draws into a render pass on a view.</summary>
    /// <param name="encoder">The command encoder.</param>
    /// <param name="view">The target view.</param>
    /// <param name="format">The target's format.</param>
    /// <param name="width">Target pixels.</param>
    /// <param name="height">Target pixels.</param>
    /// <param name="displayPos">The UI's top left, in its own pixels.</param>
    /// <param name="scale">Target pixels per UI pixel.</param>
    /// <param name="clear">The clear colour, or null to draw over what the target holds.</param>
    public void Record(nint encoder, nint view, uint format, int width, int height, Vector2 displayPos, Vector2 scale, Vector4? clear)
    {
        Vector4 cc = clear ?? Vector4.Zero;
        Upload();
        float l = displayPos.X, t = displayPos.Y, r = displayPos.X + (width / scale.X), b = displayPos.Y + (height / scale.Y);
        Span<float> u = stackalloc float[20];
        u[0] = 2f / (r - l);
        u[5] = 2f / (t - b);
        u[10] = 0.5f;
        u[12] = (r + l) / (l - r);
        u[13] = (t + b) / (b - t);
        u[14] = 0.5f;
        u[15] = 1f;
        u[16] = format is TextureFormatBgra8UnormSrgb or TextureFormatRgba8UnormSrgb ? 1f : 0f;
        fixed (float* up = u)
        {
            QueueWriteBuffer(gpu.Queue, uniforms, 0, up, 80);
        }

        var att = new RenderPassColorAttachment
        {
            View = view,
            DepthSlice = DepthSliceUndefined,
            LoadOp = clear is null ? LoadOpLoad : LoadOpClear,
            StoreOp = StoreOpStore,
            ClearValue = new Color { R = cc.X, G = cc.Y, B = cc.Z, A = cc.W },
        };
        var rp = new RenderPassDescriptor { Label = StringView.Null, ColorAttachmentCount = 1, ColorAttachments = &att };
        nint pass = CommandEncoderBeginRenderPass(encoder, &rp);
        if (cmds.Count > 0)
        {
            RenderPassEncoderSetPipeline(pass, Pipeline(format));
            RenderPassEncoderSetBindGroup(pass, 0, uniformGroup, 0, null);
            RenderPassEncoderSetVertexBuffer(pass, 0, vbuf, 0, (ulong)(vertices.Count * sizeof(UiVertex)));
            RenderPassEncoderSetIndexBuffer(pass, ibuf, IndexFormatUint16, 0, Align4((ulong)indices.Count * 2));
            foreach (UiDrawCmd c in cmds)
            {
                if (c.IndexCount == 0 || !textures.TryGetValue(c.Texture, out var tex))
                {
                    continue;
                }

                float x0 = System.Math.Clamp((c.Clip.X - l) * scale.X, 0, width), y0 = System.Math.Clamp((c.Clip.Y - t) * scale.Y, 0, height);
                float x1 = System.Math.Clamp((c.Clip.Z - l) * scale.X, 0, width), y1 = System.Math.Clamp((c.Clip.W - t) * scale.Y, 0, height);
                if (x1 <= x0 || y1 <= y0)
                {
                    continue;
                }

                RenderPassEncoderSetScissorRect(pass, (uint)x0, (uint)y0, (uint)(x1 - x0), (uint)(y1 - y0));
                RenderPassEncoderSetBindGroup(pass, 1, tex.Group, 0, null);
                RenderPassEncoderDrawIndexed(pass, c.IndexCount, 1, c.IndexOffset, (int)c.VertexOffset, 0);
            }
        }

        RenderPassEncoderEnd(pass);
        RenderPassEncoderRelease(pass);
    }

    /// <summary>Draw the frame into a texture and read it back.</summary>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    /// <param name="displayPos">The UI's top left.</param>
    /// <param name="scale">Target pixels per UI pixel.</param>
    /// <param name="clear">The clear colour.</param>
    /// <returns>RGBA bytes, rows from the top, no padding.</returns>
    public byte[] RenderOffscreen(int width, int height, Vector2 displayPos, Vector2 scale, Vector4 clear)
    {
        var td = new TextureDescriptor
        {
            Label = StringView.Null,
            Usage = TextureUsageRenderAttachment | TextureUsageCopySrc,
            Dimension = TextureDimension2D,
            Size = new Extent3D { Width = (uint)width, Height = (uint)height, DepthOrArrayLayers = 1 },
            Format = TextureFormatRgba8Unorm,
            MipLevelCount = 1,
            SampleCount = 1,
        };
        nint tex = DeviceCreateTexture(gpu.Device, &td);
        nint view = TextureCreateView(tex, null);
        int row = ((width * 4) + 255) / 256 * 256;
        var bd = new BufferDescriptor { Label = StringView.Null, Usage = BufferUsageMapRead | BufferUsageCopyDst, Size = (ulong)(row * height) };
        nint buffer = DeviceCreateBuffer(gpu.Device, &bd);
        nint enc = DeviceCreateCommandEncoder(gpu.Device, null);
        Record(enc, view, TextureFormatRgba8Unorm, width, height, displayPos, scale, clear);
        var src = new TexelCopyTextureInfo { Texture = tex, Aspect = TextureAspectAll };
        var dst = new TexelCopyBufferInfo { Layout = new TexelCopyBufferLayout { BytesPerRow = (uint)row, RowsPerImage = (uint)height }, Buffer = buffer };
        var extent = new Extent3D { Width = (uint)width, Height = (uint)height, DepthOrArrayLayers = 1 };
        CommandEncoderCopyTextureToBuffer(enc, &src, &dst, &extent);
        gpu.Submit(enc);
        byte[] padded = gpu.ReadBuffer(buffer, row * height);
        BufferRelease(buffer);
        TextureViewRelease(view);
        TextureRelease(tex);
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            Array.Copy(padded, y * row, pixels, y * width * 4, width * 4);
        }

        return pixels;
    }

    /// <summary>Read a target's pixels back (bars, screenshots).</summary>
    /// <param name="id">A texture made by <see cref="CreateTarget"/>.</param>
    /// <returns>RGBA bytes, rows from the top, no padding.</returns>
    public byte[] ReadTexture(ulong id)
    {
        var t = textures[id];
        int row = ((t.Width * 4) + 255) / 256 * 256;
        var bd = new BufferDescriptor { Label = StringView.Null, Usage = BufferUsageMapRead | BufferUsageCopyDst, Size = (ulong)(row * t.Height) };
        nint buffer = DeviceCreateBuffer(gpu.Device, &bd);
        nint enc = DeviceCreateCommandEncoder(gpu.Device, null);
        var src = new TexelCopyTextureInfo { Texture = t.Texture, Aspect = TextureAspectAll };
        var dst = new TexelCopyBufferInfo { Layout = new TexelCopyBufferLayout { BytesPerRow = (uint)row, RowsPerImage = (uint)t.Height }, Buffer = buffer };
        var extent = new Extent3D { Width = (uint)t.Width, Height = (uint)t.Height, DepthOrArrayLayers = 1 };
        CommandEncoderCopyTextureToBuffer(enc, &src, &dst, &extent);
        gpu.Submit(enc);
        byte[] padded = gpu.ReadBuffer(buffer, row * t.Height);
        BufferRelease(buffer);
        var pixels = new byte[t.Width * t.Height * 4];
        for (int y = 0; y < t.Height; y++)
        {
            Array.Copy(padded, y * row, pixels, y * t.Width * 4, t.Width * 4);
        }

        return pixels;
    }

    private void Upload()
    {
        ulong vneed = (ulong)(vertices.Count * sizeof(UiVertex)), ineed = Align4((ulong)indices.Count * 2);
        if (vneed > vcap)
        {
            if (vbuf != 0)
            {
                BufferRelease(vbuf);
            }

            vcap = System.Math.Max(vneed * 3 / 2, 64 * 1024);
            var bd = new BufferDescriptor { Label = StringView.Null, Usage = BufferUsageVertex | BufferUsageCopyDst, Size = vcap };
            vbuf = DeviceCreateBuffer(gpu.Device, &bd);
        }

        if (ineed > icap)
        {
            if (ibuf != 0)
            {
                BufferRelease(ibuf);
            }

            icap = Align4(System.Math.Max(ineed * 3 / 2, 32 * 1024));
            var bd = new BufferDescriptor { Label = StringView.Null, Usage = BufferUsageIndex | BufferUsageCopyDst, Size = icap };
            ibuf = DeviceCreateBuffer(gpu.Device, &bd);
        }

        if (vertices.Count > 0)
        {
            fixed (UiVertex* v = CollectionsMarshal.AsSpan(vertices))
            {
                QueueWriteBuffer(gpu.Queue, vbuf, 0, v, (nuint)vneed);
            }
        }

        if (indices.Count > 0)
        {
            if (indices.Count % 2 == 1)
            {
                indices.Add(0);
            }

            fixed (ushort* i = CollectionsMarshal.AsSpan(indices))
            {
                QueueWriteBuffer(gpu.Queue, ibuf, 0, i, (nuint)ineed);
            }
        }
    }

    private static ulong Align4(ulong n) => (n + 3) & ~3UL;

    private nint Pipeline(uint format)
    {
        if (pipelines.TryGetValue(format, out nint p))
        {
            return p;
        }

        nint module;
        byte[] code = Encoding.UTF8.GetBytes(Wgsl);
        fixed (byte* c = code)
        {
            var src = new ShaderSourceWgsl { Chain = new ChainedStruct { SType = STypeShaderSourceWgsl }, Code = new StringView { Data = c, Length = (nuint)code.Length } };
            var md = new ShaderModuleDescriptor { NextInChain = &src.Chain, Label = StringView.Null };
            module = DeviceCreateShaderModule(gpu.Device, &md);
        }

        VertexAttribute* attrs = stackalloc VertexAttribute[3];
        attrs[0] = new VertexAttribute { Format = VertexFormatFloat32x2, Offset = 0, ShaderLocation = 0 };
        attrs[1] = new VertexAttribute { Format = VertexFormatFloat32x2, Offset = 8, ShaderLocation = 1 };
        attrs[2] = new VertexAttribute { Format = VertexFormatUnorm8x4, Offset = 16, ShaderLocation = 2 };
        var vbl = new VertexBufferLayout { StepMode = VertexStepModeVertex, ArrayStride = (ulong)sizeof(UiVertex), AttributeCount = 3, Attributes = attrs };
        var blend = new BlendState
        {
            Color = new BlendComponent { Operation = BlendOperationAdd, SrcFactor = BlendFactorSrcAlpha, DstFactor = BlendFactorOneMinusSrcAlpha },
            Alpha = new BlendComponent { Operation = BlendOperationAdd, SrcFactor = BlendFactorOne, DstFactor = BlendFactorOneMinusSrcAlpha },
        };
        var target = new ColorTargetState { Format = format, Blend = &blend, WriteMask = ColorWriteMaskAll };
        byte* vs = stackalloc byte[] { (byte)'v', (byte)'s' };
        byte* fs = stackalloc byte[] { (byte)'f', (byte)'s' };
        var frag = new FragmentState { Module = module, EntryPoint = new StringView { Data = fs, Length = 2 }, TargetCount = 1, Targets = &target };
        var pd = new RenderPipelineDescriptor
        {
            Label = StringView.Null,
            Layout = pipelineLayout,
            Vertex = new VertexState { Module = module, EntryPoint = new StringView { Data = vs, Length = 2 }, BufferCount = 1, Buffers = &vbl },
            Primitive = new PrimitiveState { Topology = TopologyTriangleList, FrontFace = FrontFaceCcw, CullMode = CullModeNone },
            Multisample = new MultisampleState { Count = 1, Mask = uint.MaxValue },
            Fragment = &frag,
        };
        p = DeviceCreateRenderPipeline(gpu.Device, &pd);
        ShaderModuleRelease(module);
        pipelines[format] = p;
        return p;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach (ulong id in textures.Keys.ToList())
        {
            DestroyTexture(id);
        }

        foreach (nint p in pipelines.Values)
        {
            RenderPipelineRelease(p);
        }

        if (vbuf != 0)
        {
            BufferRelease(vbuf);
        }

        if (ibuf != 0)
        {
            BufferRelease(ibuf);
        }

        BindGroupRelease(uniformGroup);
        BufferRelease(uniforms);
        SamplerRelease(sampler);
        PipelineLayoutRelease(pipelineLayout);
        BindGroupLayoutRelease(textureLayout);
        BindGroupLayoutRelease(uniformLayout);
    }
}
