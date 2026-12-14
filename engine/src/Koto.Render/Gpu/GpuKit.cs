using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Koto.Gpu;
using Koto.Render.Graph;
using static Koto.Gpu.Native;

namespace Koto.Render.Gpu;

/// <summary>A GPU image the renderer owns: the texture, a view of all of it, and a view per array layer.</summary>
internal sealed class GpuImage : IDisposable
{
    public required nint Texture { get; init; }

    public required nint View { get; init; }

    public nint[] LayerViews { get; init; } = [];

    public required ResourceDesc Desc { get; init; }

    public bool Owned { get; init; } = true;

    public void Dispose()
    {
        if (!Owned)
        {
            return;
        }

        foreach (nint v in LayerViews)
        {
            TextureViewRelease(v);
        }

        TextureViewRelease(View);
        TextureRelease(Texture);
    }
}

/// <summary>A GPU buffer the renderer owns.</summary>
internal sealed class GpuBuf(nint buffer, long size) : IDisposable
{
    public nint Buffer { get; } = buffer;

    public long Size { get; } = size;

    public void Dispose()
    {
        BufferDestroy(Buffer);
        BufferRelease(Buffer);
    }
}

/// <summary>One binding of a bind group: a buffer, a texture view or a sampler.</summary>
internal readonly record struct Bind(uint Binding, nint Buffer = 0, ulong Size = 0, nint View = 0, nint Sampler = 0, ulong Offset = 0);

/// <summary>The renderer's thin layer over the raw bindings: shaders, pipelines, buffers, images, bind groups.</summary>
internal static unsafe partial class GpuKit
{
    private static readonly Dictionary<string, string> Sources = [];

    /// <summary>A shader from Shaders/, with its <c>//#include name</c> lines replaced by those files.</summary>
    public static string Shader(string name)
    {
        lock (Sources)
        {
            if (Sources.TryGetValue(name, out string? s))
            {
                return s;
            }

            s = Include().Replace(Raw(name), m => Raw(m.Groups[1].Value));
            Sources[name] = s;
            return s;
        }
    }

    private static string Raw(string name)
    {
        using Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Koto.Render.Shaders.{name}.wgsl")
            ?? throw new InvalidOperationException($"no shader {name}.wgsl");
        using var r = new StreamReader(st);
        return r.ReadToEnd();
    }

    [GeneratedRegex(@"^//#include (\w+)\s*$", RegexOptions.Multiline)]
    private static partial Regex Include();

    public static uint Format(PixelFormat f) => f switch
    {
        PixelFormat.Rgba8 => TextureFormatRgba8Unorm,
        PixelFormat.Rgba16Float => TextureFormatRgba16Float,
        PixelFormat.R32Float => TextureFormatR32Float,
        PixelFormat.Depth32 => TextureFormatDepth32Float,
        _ => throw new ArgumentException($"no texture format for {f}"),
    };

    public static nint Module(GpuDevice gpu, string wgsl, string label)
    {
        byte[] code = Encoding.UTF8.GetBytes(wgsl);
        byte[] lab = Encoding.UTF8.GetBytes(label);
        fixed (byte* c = code, l = lab)
        {
            var src = new ShaderSourceWgsl
            {
                Chain = new ChainedStruct { SType = STypeShaderSourceWgsl },
                Code = new StringView { Data = c, Length = (nuint)code.Length },
            };
            var md = new ShaderModuleDescriptor { NextInChain = &src.Chain, Label = new StringView { Data = l, Length = (nuint)lab.Length } };
            return DeviceCreateShaderModule(gpu.Device, &md);
        }
    }

    public static GpuBuf Buffer(GpuDevice gpu, long size, ulong usage)
    {
        size = System.Math.Max(16, (size + 15) & ~15L);
        var bd = new BufferDescriptor { Label = StringView.Null, Usage = usage, Size = (ulong)size };
        return new GpuBuf(DeviceCreateBuffer(gpu.Device, &bd), size);
    }

    public static void Write<T>(GpuDevice gpu, GpuBuf buf, ReadOnlySpan<T> data, long offset = 0)
        where T : unmanaged
    {
        if (data.Length == 0)
        {
            return;
        }

        fixed (T* p = data)
        {
            QueueWriteBuffer(gpu.Queue, buf.Buffer, (ulong)offset, p, (nuint)(data.Length * sizeof(T)));
        }
    }

    public static GpuImage Image(GpuDevice gpu, ResourceDesc d, ulong usage, bool array = false)
    {
        uint fmt = Format(d.Format);
        var td = new TextureDescriptor
        {
            Label = StringView.Null,
            Usage = usage,
            Dimension = TextureDimension2D,
            Size = new Extent3D { Width = (uint)d.Width, Height = (uint)d.Height, DepthOrArrayLayers = (uint)d.Layers },
            Format = fmt,
            MipLevelCount = 1,
            SampleCount = 1,
        };
        nint tex = DeviceCreateTexture(gpu.Device, &td);
        bool depth = d.Format == PixelFormat.Depth32;
        var vd = new TextureViewDescriptor
        {
            Label = StringView.Null,
            Format = fmt,
            Dimension = d.Layers > 1 || array ? TextureViewDimension2DArray : TextureViewDimension2D,
            MipLevelCount = 1,
            ArrayLayerCount = (uint)d.Layers,
            Aspect = depth ? TextureAspectDepthOnly : TextureAspectAll,
        };
        nint view = TextureCreateViewWith(tex, &vd);
        var layers = new nint[d.Layers > 1 ? d.Layers : 0];
        for (int i = 0; i < layers.Length; i++)
        {
            var lv = vd with { Dimension = TextureViewDimension2D, BaseArrayLayer = (uint)i, ArrayLayerCount = 1 };
            layers[i] = TextureCreateViewWith(tex, &lv);
        }

        return new GpuImage { Texture = tex, View = view, LayerViews = layers, Desc = d };
    }

    public static nint Sampler(GpuDevice gpu, bool comparison, bool linear = true)
    {
        var sd = new SamplerDescriptor
        {
            Label = StringView.Null,
            AddressModeU = AddressModeClampToEdge,
            AddressModeV = AddressModeClampToEdge,
            AddressModeW = AddressModeClampToEdge,
            MagFilter = linear ? FilterModeLinear : FilterModeNearest,
            MinFilter = linear ? FilterModeLinear : FilterModeNearest,
            MipmapFilter = MipmapFilterModeNearest,
            LodMinClamp = 0,
            LodMaxClamp = 32,
            Compare = comparison ? CompareFunctionLessEqual : 0,
            MaxAnisotropy = 1,
        };
        return DeviceCreateSampler(gpu.Device, &sd);
    }

    /// <summary>The settings of a render pipeline; the layout is derived from the shader.</summary>
    public sealed record PipelineSpec(string Label, nint Module, string VertexEntry, string? FragmentEntry)
    {
        public bool MeshVertices { get; init; }

        public uint ColorFormat { get; init; }

        public uint DepthFormat { get; init; }

        public bool DepthWrite { get; init; }

        public uint DepthCompare { get; init; } = CompareFunctionAlways;

        public int DepthBias { get; init; }

        public float SlopeBias { get; init; }

        public uint Cull { get; init; } = CullModeNone;
    }

    public static nint RenderPipeline(GpuDevice gpu, PipelineSpec s)
    {
        byte[] vsName = Encoding.UTF8.GetBytes(s.VertexEntry), fsName = Encoding.UTF8.GetBytes(s.FragmentEntry ?? "");
        byte[] lab = Encoding.UTF8.GetBytes(s.Label);
        VertexAttribute* attrs = stackalloc VertexAttribute[3];
        attrs[0] = new VertexAttribute { Format = VertexFormatFloat32x3, Offset = 0, ShaderLocation = 0 };
        attrs[1] = new VertexAttribute { Format = VertexFormatFloat32x3, Offset = 12, ShaderLocation = 1 };
        attrs[2] = new VertexAttribute { Format = VertexFormatFloat32x2, Offset = 24, ShaderLocation = 2 };
        var layout = new VertexBufferLayout { StepMode = VertexStepModeVertex, ArrayStride = 32, AttributeCount = 3, Attributes = attrs };
        fixed (byte* vs = vsName, fs = fsName, l = lab)
        {
            var target = new ColorTargetState { Format = s.ColorFormat, WriteMask = ColorWriteMaskAll };
            var frag = new FragmentState
            {
                Module = s.Module,
                EntryPoint = new StringView { Data = fs, Length = (nuint)fsName.Length },
                TargetCount = 1,
                Targets = &target,
            };
            var keep = new StencilFaceState { Compare = CompareFunctionAlways, FailOp = StencilOperationKeep, DepthFailOp = StencilOperationKeep, PassOp = StencilOperationKeep };
            var ds = new DepthStencilState
            {
                Format = s.DepthFormat,
                DepthWriteEnabled = s.DepthWrite ? OptionalBoolTrue : OptionalBoolFalse,
                DepthCompare = s.DepthCompare,
                StencilFront = keep,
                StencilBack = keep,
                DepthBias = s.DepthBias,
                DepthBiasSlopeScale = s.SlopeBias,
            };
            var pd = new RenderPipelineDescriptor
            {
                Label = new StringView { Data = l, Length = (nuint)lab.Length },
                Layout = 0,
                Vertex = new VertexState
                {
                    Module = s.Module,
                    EntryPoint = new StringView { Data = vs, Length = (nuint)vsName.Length },
                    BufferCount = s.MeshVertices ? 1u : 0u,
                    Buffers = s.MeshVertices ? &layout : null,
                },
                Primitive = new PrimitiveState { Topology = TopologyTriangleList, FrontFace = FrontFaceCcw, CullMode = s.Cull },
                DepthStencil = s.DepthFormat != 0 ? &ds : null,
                Multisample = new MultisampleState { Count = 1, Mask = uint.MaxValue },
                Fragment = s.FragmentEntry is null ? null : &frag,
            };
            return DeviceCreateRenderPipeline(gpu.Device, &pd);
        }
    }

    public static nint ComputePipeline(GpuDevice gpu, nint module, string entry, string label)
    {
        byte[] e = Encoding.UTF8.GetBytes(entry), lab = Encoding.UTF8.GetBytes(label);
        fixed (byte* ep = e, l = lab)
        {
            var cd = new ComputePipelineDescriptor
            {
                Label = new StringView { Data = l, Length = (nuint)lab.Length },
                Compute = new ComputeState { Module = module, EntryPoint = new StringView { Data = ep, Length = (nuint)e.Length } },
            };
            return DeviceCreateComputePipeline(gpu.Device, &cd);
        }
    }

    /// <summary>A bind group for group 0 of a pipeline (render or compute), from its derived layout.</summary>
    public static nint BindGroup(GpuDevice gpu, nint pipeline, bool compute, params ReadOnlySpan<Bind> binds)
    {
        nint layout = compute ? ComputePipelineGetBindGroupLayout(pipeline, 0) : RenderPipelineGetBindGroupLayout(pipeline, 0);
        BindGroupEntry* e = stackalloc BindGroupEntry[binds.Length];
        for (int i = 0; i < binds.Length; i++)
        {
            Bind b = binds[i];
            e[i] = new BindGroupEntry
            {
                Binding = b.Binding,
                Buffer = b.Buffer,
                Offset = b.Offset,
                Size = b.Buffer != 0 ? (b.Size == 0 ? WholeSize : b.Size) : 0,
                Sampler = b.Sampler,
                TextureView = b.View,
            };
        }

        var d = new BindGroupDescriptor { Label = StringView.Null, Layout = layout, EntryCount = (nuint)binds.Length, Entries = e };
        nint g = DeviceCreateBindGroup(gpu.Device, &d);
        BindGroupLayoutRelease(layout);
        return g;
    }

    /// <summary>Begin a render pass on one colour target and an optional depth target.</summary>
    public static nint BeginPass(nint encoder, nint color, (double R, double G, double B, double A)? clear, nint depth, bool clearDepth, bool depthReadOnly = false)
    {
        var att = new RenderPassColorAttachment
        {
            View = color,
            DepthSlice = DepthSliceUndefined,
            LoadOp = clear is null ? LoadOpLoad : LoadOpClear,
            StoreOp = StoreOpStore,
            ClearValue = clear is var (r, g, b, a) ? new Color { R = r, G = g, B = b, A = a } : default,
        };
        var da = new RenderPassDepthStencilAttachment
        {
            View = depth,
            DepthLoadOp = depthReadOnly ? 0 : clearDepth ? LoadOpClear : LoadOpLoad,
            DepthStoreOp = depthReadOnly ? 0 : StoreOpStore,
            DepthClearValue = 1f,
            DepthReadOnly = depthReadOnly ? 1u : 0u,
        };
        var rp = new RenderPassDescriptor
        {
            Label = StringView.Null,
            ColorAttachmentCount = color != 0 ? 1u : 0u,
            ColorAttachments = color != 0 ? &att : null,
            DepthStencilAttachment = depth != 0 ? &da : null,
        };
        return CommandEncoderBeginRenderPass(encoder, &rp);
    }

    /// <summary>Read an RGBA8 image back (any width: rows are copied 256-byte aligned, then packed).</summary>
    public static byte[] ReadImage(GpuDevice gpu, nint texture, int width, int height)
    {
        int row = ((width * 4) + 255) & ~255;
        GpuBuf buf = Buffer(gpu, (long)row * height, BufferUsageMapRead | BufferUsageCopyDst);
        nint enc = DeviceCreateCommandEncoder(gpu.Device, null);
        var src = new TexelCopyTextureInfo { Texture = texture, Aspect = TextureAspectAll };
        var dst = new TexelCopyBufferInfo { Layout = new TexelCopyBufferLayout { BytesPerRow = (uint)row, RowsPerImage = (uint)height }, Buffer = buf.Buffer };
        var extent = new Extent3D { Width = (uint)width, Height = (uint)height, DepthOrArrayLayers = 1 };
        CommandEncoderCopyTextureToBuffer(enc, &src, &dst, &extent);
        gpu.Submit(enc);
        byte[] padded = gpu.ReadBuffer(buf.Buffer, row * height);
        buf.Dispose();
        var px = new byte[width * height * 4];
        for (int y = 0; y < height; y++)
        {
            Array.Copy(padded, y * row, px, y * width * 4, width * 4);
        }

        return px;
    }

    /// <summary>Copy a buffer to a mappable one and read it.</summary>
    public static byte[] ReadBuffer(GpuDevice gpu, GpuBuf source, long size)
    {
        GpuBuf buf = Buffer(gpu, size, BufferUsageMapRead | BufferUsageCopyDst);
        nint enc = DeviceCreateCommandEncoder(gpu.Device, null);
        CommandEncoderCopyBufferToBuffer(enc, source.Buffer, 0, buf.Buffer, 0, (ulong)size);
        gpu.Submit(enc);
        byte[] bytes = gpu.ReadBuffer(buf.Buffer, (int)size);
        buf.Dispose();
        return bytes;
    }

    /// <summary>Wait until the GPU has finished everything submitted.</summary>
    public static void Finish(GpuDevice gpu) => DevicePoll(gpu.Device, 1, null);
}
