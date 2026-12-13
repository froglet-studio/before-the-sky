using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Koto.Platform;

/// <summary>
/// A plain Win32 window: made, shown, pumped and closed by hand, with no UI framework in between. Its handles go to
/// the GPU layer for a swap chain.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe partial class Win32Window : IDisposable
{
    private const uint WsOverlappedWindow = 0x00CF0000;
    private const uint WsVisible = 0x10000000;
    private const int CwUseDefault = unchecked((int)0x80000000);
    private const uint WmDestroy = 0x0002;
    private const uint WmSize = 0x0005;
    private const uint WmQuit = 0x0012;
    private const uint PmRemove = 0x0001;

    private static Win32Window? current;
    private readonly string className;

    /// <summary>Make and show a window.</summary>
    /// <param name="title">The title bar text.</param>
    /// <param name="width">Client width, pixels.</param>
    /// <param name="height">Client height, pixels.</param>
    public Win32Window(string title, int width, int height)
    {
        current = this;
        Hinstance = GetModuleHandleW(null);
        className = "KotoWindow" + Environment.ProcessId;
        fixed (char* cls = className)
        {
            var wc = new WndClassExW
            {
                CbSize = (uint)sizeof(WndClassExW),
                LpfnWndProc = (nint)(delegate* unmanaged<nint, uint, nint, nint, nint>)&WndProc,
                HInstance = Hinstance,
                HCursor = LoadCursorW(0, 32512),
                LpszClassName = cls,
            };
            if (RegisterClassExW(&wc) == 0)
            {
                throw new InvalidOperationException($"RegisterClassExW failed: {Marshal.GetLastPInvokeError()}");
            }
        }

        var r = new Rect { Right = width, Bottom = height };
        AdjustWindowRect(&r, WsOverlappedWindow, 0);
        Hwnd = CreateWindowExW(0, className, title, WsOverlappedWindow | WsVisible, CwUseDefault, CwUseDefault,
            r.Right - r.Left, r.Bottom - r.Top, 0, 0, Hinstance, 0);
        if (Hwnd == 0)
        {
            throw new InvalidOperationException($"CreateWindowExW failed: {Marshal.GetLastPInvokeError()}");
        }

        Width = width;
        Height = height;
    }

    /// <summary>The module handle.</summary>
    public nint Hinstance { get; }

    /// <summary>The window handle.</summary>
    public nint Hwnd { get; }

    /// <summary>Client width, pixels.</summary>
    public int Width { get; private set; }

    /// <summary>Client height, pixels.</summary>
    public int Height { get; private set; }

    /// <summary>Whether the window has been closed.</summary>
    public bool Closed { get; private set; }

    /// <summary>Raised when the client area changes size.</summary>
    public event Action<int, int>? Resized;

    /// <summary>Handle every waiting message without blocking.</summary>
    /// <returns>False once the window is closed.</returns>
    public bool Pump()
    {
        Msg m;
        while (PeekMessageW(&m, 0, 0, 0, PmRemove) != 0)
        {
            if (m.Message == WmQuit)
            {
                Closed = true;
            }

            TranslateMessage(&m);
            DispatchMessageW(&m);
        }

        return !Closed;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (!Closed)
        {
            DestroyWindow(Hwnd);
        }

        UnregisterClassW(className, Hinstance);
        current = null;
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nint wparam, nint lparam)
    {
        Win32Window? w = current;
        switch (msg)
        {
            case WmSize when w is not null:
                w.Width = (int)(lparam & 0xFFFF);
                w.Height = (int)((lparam >> 16) & 0xFFFF);
                w.Resized?.Invoke(w.Width, w.Height);
                return 0;
            case WmDestroy:
                if (w is not null)
                {
                    w.Closed = true;
                }

                PostQuitMessage(0);
                return 0;
            default:
                return DefWindowProcW(hwnd, msg, wparam, lparam);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WndClassExW
    {
        public uint CbSize;
        public uint Style;
        public nint LpfnWndProc;
        public int CbClsExtra;
        public int CbWndExtra;
        public nint HInstance;
        public nint HIcon;
        public nint HCursor;
        public nint HbrBackground;
        public char* LpszMenuName;
        public char* LpszClassName;
        public nint HIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Msg
    {
        public nint Hwnd;
        public uint Message;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
        public uint Private;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint GetModuleHandleW(string? name);

    [LibraryImport("user32.dll", SetLastError = true)]
    private static partial ushort RegisterClassExW(WndClassExW* wc);

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterClassW(string name, nint hinstance);

    [LibraryImport("user32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowExW(uint exStyle, string cls, string title, uint style, int x, int y, int w, int h, nint parent, nint menu, nint hinstance, nint param);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyWindow(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AdjustWindowRect(Rect* r, uint style, int menu);

    [LibraryImport("user32.dll")]
    private static partial nint LoadCursorW(nint hinstance, nint name);

    [LibraryImport("user32.dll")]
    private static partial int PeekMessageW(Msg* m, nint hwnd, uint min, uint max, uint remove);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TranslateMessage(Msg* m);

    [LibraryImport("user32.dll")]
    private static partial nint DispatchMessageW(Msg* m);

    [LibraryImport("user32.dll")]
    private static partial nint DefWindowProcW(nint hwnd, uint msg, nint wparam, nint lparam);

    [LibraryImport("user32.dll")]
    private static partial void PostQuitMessage(int code);
}
