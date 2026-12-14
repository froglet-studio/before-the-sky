using static Koto.Gpu.Native;

namespace Koto.Gpu;

/// <summary>A window's swap chain: the GPU device opened for it, and the triangle drawn into it each frame.</summary>
public sealed unsafe class Surface : IDisposable
{
    private readonly nint surface;
    private readonly nint pipeline;
    private readonly uint format;
    private int width, height;

    private Surface(GpuDevice gpu, nint surface, uint format, int width, int height)
    {
        Gpu = gpu;
        this.surface = surface;
        this.format = format;
        pipeline = gpu.CreatePipeline(Triangle.Wgsl, format);
        Resize(width, height);
    }

    /// <summary>The device drawing into the window.</summary>
    public GpuDevice Gpu { get; }

    /// <summary>The swap chain's texture format.</summary>
    public uint Format => format;

    /// <summary>The swap chain's size, pixels.</summary>
    public (int Width, int Height) Size => (width, height);

    /// <summary>Draw one frame with a UI renderer's current draws and present it.</summary>
    /// <param name="ui">The renderer, with this frame's lists added.</param>
    /// <param name="displayPos">The UI's top left.</param>
    /// <param name="scale">Window pixels per UI pixel.</param>
    /// <param name="clear">The clear colour.</param>
    /// <returns>False when the swap chain had to be remade (the frame is skipped).</returns>
    public bool Present(UiRenderer ui, System.Numerics.Vector2 displayPos, System.Numerics.Vector2 scale, System.Numerics.Vector4 clear)
    {
        SurfaceTexture st = default;
        SurfaceGetCurrentTexture(surface, &st);
        if (st.Status is not (SurfaceTextureSuccessOptimal or SurfaceTextureSuccessSuboptimal))
        {
            if (st.Texture != 0)
            {
                TextureRelease(st.Texture);
            }

            Resize(width, height);
            return false;
        }

        nint view = TextureCreateView(st.Texture, null);
        nint enc = DeviceCreateCommandEncoder(Gpu.Device, null);
        ui.Record(enc, view, format, width, height, displayPos, scale, clear);
        Gpu.Submit(enc);
        SurfacePresent(surface);
        TextureViewRelease(view);
        TextureRelease(st.Texture);
        return true;
    }

    /// <summary>Open the GPU for a Win32 window.</summary>
    /// <param name="hinstance">The module handle.</param>
    /// <param name="hwnd">The window handle.</param>
    /// <param name="width">Client width, pixels.</param>
    /// <param name="height">Client height, pixels.</param>
    /// <param name="displayEncoded">Prefer a plain (not sRGB) format, for a renderer that writes display-encoded
    /// colour itself (the game's tonemap does).</param>
    public static Surface ForWin32(nint hinstance, nint hwnd, int width, int height, bool displayEncoded = false)
    {
        if (!GpuDevice.LibraryPresent)
        {
            throw new GpuUnavailableException($"wgpu-native {WgpuVersion} not found: run engine/tools/fetch-wgpu.ps1");
        }

        nint instance = CreateInstance(null);
        var src = new SurfaceSourceWindowsHwnd { Chain = new ChainedStruct { SType = STypeSurfaceSourceWindowsHwnd }, Hinstance = hinstance, Hwnd = hwnd };
        var sd = new SurfaceDescriptor { NextInChain = &src.Chain, Label = StringView.Null };
        nint surface = InstanceCreateSurface(instance, &sd);
        GpuDevice gpu = GpuDevice.Open(surface, false, instance);
        SurfaceCapabilities caps = default;
        uint format = TextureFormatBgra8Unorm;
        if (SurfaceGetCapabilities(surface, gpu.Adapter, &caps) == 1 && caps.FormatCount > 0)
        {
            format = caps.Formats[0];
            for (nuint i = 0; displayEncoded && i < caps.FormatCount; i++)
            {
                if (caps.Formats[i] is TextureFormatBgra8Unorm or TextureFormatRgba8Unorm)
                {
                    format = caps.Formats[i];
                    break;
                }
            }

            SurfaceCapabilitiesFreeMembers(caps);
        }

        return new Surface(gpu, surface, format, width, height);
    }

    /// <summary>Match the window's new client size.</summary>
    /// <param name="w">Width, pixels.</param>
    /// <param name="h">Height, pixels.</param>
    public void Resize(int w, int h)
    {
        width = System.Math.Max(1, w);
        height = System.Math.Max(1, h);
        var cfg = new SurfaceConfiguration
        {
            Device = Gpu.Device,
            Format = format,
            Usage = TextureUsageRenderAttachment,
            Width = (uint)width,
            Height = (uint)height,
            AlphaMode = CompositeAlphaAuto,
            PresentMode = PresentModeFifo,
        };
        SurfaceConfigure(surface, &cfg);
    }

    /// <summary>Draw one frame with a caller's renderer and present it.</summary>
    /// <param name="draw">Draws into the swap chain's image: its view, format, width and height.</param>
    /// <returns>False when the swap chain had to be remade (the frame is skipped).</returns>
    public bool Present(Action<nint, uint, int, int> draw)
    {
        SurfaceTexture st = default;
        SurfaceGetCurrentTexture(surface, &st);
        if (st.Status is not (SurfaceTextureSuccessOptimal or SurfaceTextureSuccessSuboptimal))
        {
            if (st.Texture != 0)
            {
                TextureRelease(st.Texture);
            }

            Resize(width, height);
            return false;
        }

        nint view = TextureCreateView(st.Texture, null);
        draw(view, format, width, height);
        SurfacePresent(surface);
        TextureViewRelease(view);
        TextureRelease(st.Texture);
        return true;
    }

    /// <summary>Draw one frame and present it.</summary>
    /// <returns>False when the swap chain had to be remade (the frame is skipped).</returns>
    public bool DrawFrame()
    {
        SurfaceTexture st = default;
        SurfaceGetCurrentTexture(surface, &st);
        if (st.Status is not (SurfaceTextureSuccessOptimal or SurfaceTextureSuccessSuboptimal))
        {
            if (st.Texture != 0)
            {
                TextureRelease(st.Texture);
            }

            Resize(width, height);
            return false;
        }

        nint view = TextureCreateView(st.Texture, null);
        nint enc = DeviceCreateCommandEncoder(Gpu.Device, null);
        Gpu.DrawTriangle(enc, view, pipeline, Triangle.Clear);
        Gpu.Submit(enc);
        SurfacePresent(surface);
        TextureViewRelease(view);
        TextureRelease(st.Texture);
        return true;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        RenderPipelineRelease(pipeline);
        SurfaceRelease(surface);
        Gpu.Dispose();
    }
}
