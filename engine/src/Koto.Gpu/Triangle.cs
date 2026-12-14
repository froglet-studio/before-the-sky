using static Koto.Gpu.Native;

namespace Koto.Gpu;

/// <summary>
/// M1's first light: one triangle, drawn by a WGSL shader through wgpu. <see cref="RenderOffscreen"/> draws it into a
/// texture and reads the pixels back, which is the bar; <see cref="Surface"/> draws it into a window.
/// </summary>
public static unsafe class Triangle
{
    /// <summary>The shader: three vertices from the vertex index, one flat colour.</summary>
    public const string Wgsl = """
        @vertex
        fn vs(@builtin(vertex_index) i: u32) -> @builtin(position) vec4f {
            var p = array<vec2f, 3>(vec2f(0.0, 0.6), vec2f(-0.6, -0.6), vec2f(0.6, -0.6));
            return vec4f(p[i], 0.0, 1.0);
        }

        @fragment
        fn fs() -> @location(0) vec4f {
            return vec4f(1.0, 0.5, 0.0, 1.0);
        }
        """;

    /// <summary>The colour behind the triangle.</summary>
    public static readonly (double R, double G, double B) Clear = (0.0, 0.0, 0.25);

    /// <summary>Draw the triangle into an RGBA8 texture and read it back.</summary>
    /// <param name="gpu">The device.</param>
    /// <param name="width">Pixels; a multiple of 64 keeps rows aligned for the copy.</param>
    /// <param name="height">Pixels.</param>
    /// <returns>RGBA bytes, row by row from the top.</returns>
    public static byte[] RenderOffscreen(GpuDevice gpu, int width = 64, int height = 64)
    {
        if (width % 64 != 0)
        {
            throw new ArgumentException("width must be a multiple of 64 (rows are copied 256 bytes aligned)", nameof(width));
        }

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
        nint pipeline = gpu.CreatePipeline(Wgsl, TextureFormatRgba8Unorm);
        int size = width * height * 4;
        var bd = new BufferDescriptor { Label = StringView.Null, Usage = BufferUsageMapRead | BufferUsageCopyDst, Size = (ulong)size };
        nint buffer = DeviceCreateBuffer(gpu.Device, &bd);

        nint enc = DeviceCreateCommandEncoder(gpu.Device, null);
        gpu.DrawTriangle(enc, view, pipeline, Clear);
        var src = new TexelCopyTextureInfo { Texture = tex, Aspect = TextureAspectAll };
        var dst = new TexelCopyBufferInfo
        {
            Layout = new TexelCopyBufferLayout { BytesPerRow = (uint)(width * 4), RowsPerImage = (uint)height },
            Buffer = buffer,
        };
        var extent = new Extent3D { Width = (uint)width, Height = (uint)height, DepthOrArrayLayers = 1 };
        CommandEncoderCopyTextureToBuffer(enc, &src, &dst, &extent);
        gpu.Submit(enc);

        byte[] pixels = gpu.ReadBuffer(buffer, size);
        BufferRelease(buffer);
        RenderPipelineRelease(pipeline);
        TextureViewRelease(view);
        TextureRelease(tex);
        return pixels;
    }
}
