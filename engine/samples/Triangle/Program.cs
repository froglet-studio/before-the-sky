// KotoTriangle: open a window and draw the triangle until it closes.
//   KotoTriangle                 a window (Windows)
//   KotoTriangle --ppm out.ppm   no window: draw the frame off screen and write it as a PPM image (any host)
using Koto.Gpu;
using Koto.Platform;

if (args.Length == 2 && args[0] == "--ppm")
{
    using GpuDevice gpu = GpuDevice.OpenHeadless();
    const int w = 256, h = 256;
    byte[] px = Triangle.RenderOffscreen(gpu, w, h);
    using var f = File.Create(args[1]);
    f.Write(System.Text.Encoding.ASCII.GetBytes($"P6 {w} {h} 255\n"));
    for (int i = 0; i < px.Length; i += 4)
    {
        f.Write(px.AsSpan(i, 3));
    }

    Console.WriteLine($"wrote {args[1]} ({gpu.AdapterName}, {gpu.Backend})");
    return 0;
}

if (!OperatingSystem.IsWindows())
{
    Console.Error.WriteLine("The window is Windows only for now; use --ppm <file> to draw off screen.");
    return 1;
}

using var window = new Win32Window("Koto triangle", 960, 540);
using Surface surface = Surface.ForWin32(window.Hinstance, window.Hwnd, window.Width, window.Height);
window.Resized += surface.Resize;
Console.WriteLine($"{surface.Gpu.AdapterName} ({surface.Gpu.Backend})");
while (window.Pump())
{
    surface.DrawFrame();
}

return 0;
