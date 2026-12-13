using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Koto.Platform;

/// <summary>What kind of input a window received.</summary>
public enum InputKind
{
    /// <summary>The mouse moved: X, Y in client pixels.</summary>
    MouseMove,

    /// <summary>A mouse button: Code 0 left, 1 right, 2 middle; Down.</summary>
    MouseButton,

    /// <summary>The wheel: X sideways, Y up, in notches.</summary>
    MouseWheel,

    /// <summary>A key: Code is the Windows virtual-key code; Down.</summary>
    Key,

    /// <summary>A typed character: Code is the UTF-16 unit.</summary>
    Char,

    /// <summary>The window gained (Down) or lost focus.</summary>
    Focus,
}

/// <summary>One input event from a window.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="X">Mouse X, or wheel sideways.</param>
/// <param name="Y">Mouse Y, or wheel up.</param>
/// <param name="Code">Button, virtual key or character.</param>
/// <param name="Down">Pressed or released.</param>
public readonly record struct InputEvent(InputKind Kind, float X = 0, float Y = 0, int Code = 0, bool Down = false);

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
    private const uint WmClose = 0x0010;
    private const uint WmSetFocus = 0x0007;
    private const uint WmKillFocus = 0x0008;
    private const uint WmKeyDown = 0x0100;
    private const uint WmKeyUp = 0x0101;
    private const uint WmChar = 0x0102;
    private const uint WmSysKeyDown = 0x0104;
    private const uint WmSysKeyUp = 0x0105;
    private const uint WmMouseMove = 0x0200;
    private const uint WmLButtonDown = 0x0201;
    private const uint WmLButtonUp = 0x0202;
    private const uint WmRButtonDown = 0x0204;
    private const uint WmRButtonUp = 0x0205;
    private const uint WmMButtonDown = 0x0207;
    private const uint WmMButtonUp = 0x0208;
    private const uint WmMouseWheel = 0x020A;
    private const uint WmMouseHWheel = 0x020E;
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

    /// <summary>Raised for each mouse, keyboard and focus event, in order.</summary>
    public event Action<InputEvent>? Input;

    /// <summary>
    /// Set when the person clicks the close box. The window stays open until <see cref="Dispose"/>, so the program can
    /// ask about unsaved work first; when <see cref="CloseOnRequest"/> is true it closes at once.
    /// </summary>
    public bool CloseRequested { get; set; }

    /// <summary>Close at once when the close box is clicked (the default), or only set <see cref="CloseRequested"/>.</summary>
    public bool CloseOnRequest { get; set; } = true;

    /// <summary>Set the title bar text.</summary>
    /// <param name="title">The text.</param>
    public void SetTitle(string title) => SetWindowTextW(Hwnd, title);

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
            case WmClose when w is not null && !w.CloseOnRequest:
                w.CloseRequested = true;
                return 0;
            case WmMouseMove when w is not null:
                w.Input?.Invoke(new InputEvent(InputKind.MouseMove, (short)(lparam & 0xFFFF), (short)((lparam >> 16) & 0xFFFF)));
                return 0;
            case WmLButtonDown or WmRButtonDown or WmMButtonDown when w is not null:
                SetCapture(hwnd);
                w.Input?.Invoke(new InputEvent(InputKind.MouseButton, Code: msg == WmLButtonDown ? 0 : msg == WmRButtonDown ? 1 : 2, Down: true));
                return 0;
            case WmLButtonUp or WmRButtonUp or WmMButtonUp when w is not null:
                ReleaseCapture();
                w.Input?.Invoke(new InputEvent(InputKind.MouseButton, Code: msg == WmLButtonUp ? 0 : msg == WmRButtonUp ? 1 : 2, Down: false));
                return 0;
            case WmMouseWheel or WmMouseHWheel when w is not null:
                float notches = (short)((wparam >> 16) & 0xFFFF) / 120f;
                w.Input?.Invoke(msg == WmMouseWheel ? new InputEvent(InputKind.MouseWheel, Y: notches) : new InputEvent(InputKind.MouseWheel, X: notches));
                return 0;
            case WmKeyDown or WmSysKeyDown or WmKeyUp or WmSysKeyUp when w is not null:
                w.Input?.Invoke(new InputEvent(InputKind.Key, Code: (int)(wparam & 0xFFFF), Down: msg is WmKeyDown or WmSysKeyDown));
                return msg is WmSysKeyDown or WmSysKeyUp ? DefWindowProcW(hwnd, msg, wparam, lparam) : 0;
            case WmChar when w is not null:
                w.Input?.Invoke(new InputEvent(InputKind.Char, Code: (int)(wparam & 0xFFFF)));
                return 0;
            case WmSetFocus or WmKillFocus when w is not null:
                w.Input?.Invoke(new InputEvent(InputKind.Focus, Down: msg == WmSetFocus));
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

    [LibraryImport("user32.dll")]
    private static partial nint SetCapture(nint hwnd);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ReleaseCapture();

    [LibraryImport("user32.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowTextW(nint hwnd, string text);

    /// <summary>Whether a virtual key is held now (for modifier state).</summary>
    /// <param name="vk">The virtual-key code.</param>
    public static bool KeyHeld(int vk) => (GetKeyState(vk) & 0x8000) != 0;

    [LibraryImport("user32.dll")]
    private static partial short GetKeyState(int vk);
}
