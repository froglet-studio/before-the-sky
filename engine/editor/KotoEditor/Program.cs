using System.Diagnostics;
using System.Numerics;
using Hexa.NET.ImGui;
using Koto.Editor;
using Koto.Editor.Claude;
using Koto.Editor.Mcp;
using Koto.Editor.Model;
using Koto.Editor.Ui;
using Koto.Gpu;
using Koto.Platform;

namespace Koto.EditorExe;

/// <summary>
/// KotoEditor.exe.
/// <code>
/// KotoEditor [--project path] [--mcp http|stdio|off] [--port 47800] [--token T]
/// KotoEditor --headless [...]                  no window: MCP and tools only (CI, long Claude runs)
/// KotoEditor --screenshot out.png [--size 1600x900] [--scene path]   draw one frame and exit
/// KotoEditor --build [target] [--rid win-x64] [--out dir] [--no-aot] [--smoke-ticks 240]   build the game and exit
/// </code>
/// </summary>
public static class Program
{
    private const string Usage = """
        KotoEditor [--project <file-or-folder>] [--mcp http|stdio|off] [--port <n>] [--token <t>]
                   [--headless] [--screenshot <out.png>] [--size <w>x<h>] [--scene <path>]
                   [--build [<target>]] [--rid <rid>] [--out <dir>] [--no-aot] [--smoke-ticks <n>]
          --project     the .kotoproj, or its folder (default: found from here upwards, or game/)
          --mcp         http (default, 127.0.0.1:47800/mcp), stdio, or off
          --token       the MCP bearer token (default: KOTO_MCP_TOKEN, or a new random one)
          --headless    no window: tools and MCP only
          --screenshot  draw the editor once into a PNG and exit (uses the software GPU if there is no other)
          --scene       open this scene first
          --build       build the game (cook, NativeAOT publish, smoke run) and exit: 0 when it succeeded
          --rid         the build's runtime id: win-x64 (default on Windows) or linux-x64
          --out         the build's folder, project relative (default Builds/<target>-<rid>)
          --no-aot      a self-contained single file instead of NativeAOT
          --smoke-ticks ticks the built exe runs headless after the build, with no .NET on its PATH (0 skips)
        """;

    /// <summary>Run the editor.</summary>
    /// <param name="args">The command line.</param>
    /// <returns>The exit code.</returns>
    public static int Main(string[] args)
    {
        Dictionary<string, string?> o;
        try
        {
            o = Parse(args);
        }
        catch (ArgumentException e)
        {
            Console.Error.WriteLine(e.Message);
            Console.Error.WriteLine(Usage);
            return 2;
        }

        if (o.ContainsKey("help"))
        {
            Console.WriteLine(Usage);
            return 0;
        }

        string mcp = o.GetValueOrDefault("mcp") ?? "http";
        var log = new EditorLog { Echo = Console.Error };
        using EditorSession ed = EditorSession.Open(FindProject(o.GetValueOrDefault("project")), log);
        if (o.GetValueOrDefault("scene") is string scene)
        {
            ed.OpenScene(scene);
        }

        if (o.GetValueOrDefault("screenshot") is string shot)
        {
            return Screenshot(ed, shot, Size(o.GetValueOrDefault("size") ?? "1600x900"));
        }

        if (o.ContainsKey("build"))
        {
            return Build(ed, o);
        }

        if (o.ContainsKey("headless") || !OperatingSystem.IsWindows())
        {
            return Headless(ed, mcp, o);
        }

        return Windowed(ed, mcp, o);
    }

    private static int Screenshot(EditorSession ed, string path, (int W, int H) size)
    {
        using GpuDevice gpu = OpenGpu();
        using var renderer = new UiRenderer(gpu);
        using var app = new EditorApp(ed, renderer, new ClaudePanel(ed, new ApprovalBroker()));
        File.WriteAllBytes(path, app.Screenshot(size.W, size.H));
        Console.Error.WriteLine($"wrote {path} ({size.W}x{size.H}, {gpu.AdapterName}, {gpu.Backend})");
        return 0;
    }

    private static int Build(EditorSession ed, Dictionary<string, string?> o)
    {
        string? rid = o.GetValueOrDefault("rid") ?? (OperatingSystem.IsLinux() ? "linux-x64" : null);
        int smoke = int.TryParse(o.GetValueOrDefault("smoke-ticks"), out int n) ? n : 240;
        Koto.Editor.Build.BuildJob job;
        try
        {
            job = ed.Builds.Start(new Koto.Editor.Build.BuildOptions(o.GetValueOrDefault("build"), rid, !o.ContainsKey("no-aot"), o.GetValueOrDefault("out"), smoke));
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException or KeyNotFoundException or FormatException)
        {
            Console.Error.WriteLine($"build failed: {e.Message}");
            return 1;
        }

        int shown = 0;
        while (!job.Task.Wait(200))
        {
            shown = Echo(job, shown);
        }

        _ = Echo(job, shown);
        Console.Error.WriteLine(job.Status == "succeeded" ? $"built {job.Exe} in {job.Clock.Elapsed.TotalSeconds:0} s" : $"build failed at {job.Step}: {job.Error}");
        if (job.Smoke is { } r)
        {
            Console.Error.WriteLine($"smoke run: {(string?)r["outcome"]}, {(long?)r["ticks"]} ticks, NativeAOT {(bool?)r["runtime"]?["nativeAot"]}, .NET installs seen: {r["runtime"]?["dotnetInstalls"]?.ToJsonString()}");
        }

        return job.Status == "succeeded" ? 0 : 1;

        static int Echo(Koto.Editor.Build.BuildJob job, int from)
        {
            IReadOnlyList<string> lines = job.Log;
            for (int i = from; i < lines.Count; i++)
            {
                Console.Error.WriteLine(lines[i]);
            }

            return lines.Count;
        }
    }

    private static GpuDevice OpenGpu()
    {
        try
        {
            return GpuDevice.OpenHeadless();
        }
        catch (GpuUnavailableException) when (GpuDevice.LibraryPresent)
        {
            return GpuDevice.OpenHeadless(fallbackAdapter: true);
        }
    }

    private static int Headless(EditorSession ed, string mcp, Dictionary<string, string?> o)
    {
        ed.Dispatcher.TakeOwnership();
        ed.Watch();
        GpuDevice? gpu = null;
        UiRenderer? renderer = null;
        try
        {
            gpu = OpenGpu();
            renderer = new UiRenderer(gpu);
        }
        catch (GpuUnavailableException e)
        {
            ed.Log.Warn("editor", $"no GPU, so no screenshots: {e.Message}");
        }

        using var work = new EditorWorkspace(ed);
        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stop.Cancel();
        };
        McpHost? host = null;
        Task? stdio = null;
        if (mcp == "http")
        {
            // every session serves MCP: the first on the given port, sessions opened later on free ones (session.list)
            work.Attach = s =>
            {
                var h = new McpHost(s.Editor);
                h.StartHttpAsync(s.Number == 1 ? Port(o) : 0, s.Number == 1 ? Token(o) : null).GetAwaiter().GetResult();
                s.Mcp = h;
                if (s.Number == 1)
                {
                    Console.Error.WriteLine($"Koto editor (headless): MCP on {h.Endpoint}; token in KOTO_MCP_TOKEN{(o.ContainsKey("token") || Environment.GetEnvironmentVariable("KOTO_MCP_TOKEN") is not null ? "" : $" = {h.Token}")}. Ctrl+C stops.");
                }
            };
        }
        else if (mcp == "stdio")
        {
            host = new McpHost(ed);
            stdio = host.RunStdioAsync(stop.Token).ContinueWith(_ => stop.Cancel(), TaskScheduler.Default);
        }

        // made after the MCP servers, so each session's panels know their endpoint
        using var app = new EditorApp(work, renderer);

        var clock = Stopwatch.StartNew();
        double last = 0;
        while (!stop.IsCancellationRequested)
        {
            double now = clock.Elapsed.TotalSeconds;
            int ran = work.Pump(now - last);
            last = now;
            if (ran == 0)
            {
                Thread.Sleep(2);
            }
        }

        host?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        renderer?.Dispose();
        gpu?.Dispose();
        return 0;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static int Windowed(EditorSession ed, string mcp, Dictionary<string, string?> o)
    {
        // started from the Start menu or Explorer: no console window behind the editor; its log goes to a file instead
        // Not disposed here: the session still logs while it shuts down after this method returns, and the process
        // closes the file when it ends (every line is flushed as it is written).
        StreamWriter? logFile = ConsoleWindow.DetachIfOwn() ? OpenLogFile(ed) : null;
        if (logFile is not null)
        {
            ed.Log.Echo = logFile;
            AppDomain.CurrentDomain.UnhandledException += (_, e) => logFile.WriteLine($"[error] editor: crashed: {e.ExceptionObject}");
        }

        using var win = new Win32Window($"Koto Editor - {ed.Project.Name}", 1600, 900) { CloseOnRequest = false };
        using Surface surface = Surface.ForWin32(win.Hinstance, win.Hwnd, win.Width, win.Height);
        using var renderer = new UiRenderer(surface.Gpu);
        using var work = new EditorWorkspace(ed);

        // every session has its own Claude and its own MCP server: the first on the given port, the rest on free ones
        work.Attach = s =>
        {
            var approvals = new ApprovalBroker();
            if (mcp == "http")
            {
                var h = new McpHost(s.Editor, approvals);
                int port = s.Number == 1 ? Port(o) : 0;
                try
                {
                    h.StartHttpAsync(port, s.Number == 1 ? Token(o) : null).GetAwaiter().GetResult();
                    s.Mcp = h;
                }
                catch (IOException e)
                {
                    s.Editor.Log.Error("mcp", $"the MCP server could not start on port {port} ({e.Message}); is another editor open?");
                }
            }

            s.Claude = new ClaudePanel(s.Editor, approvals) { Mcp = s.Mcp };
        };
        using var app = new EditorApp(work, renderer);
        ed.Dispatcher.TakeOwnership();
        ed.Watch();
        Action<int, int> resized = (w, h) => surface.Resize(w, h);
        Action<InputEvent> input = e => Feed(app.Host, e);
        win.Resized += resized;
        win.Input += input;

        // play mode reads the first XInput pad each frame, in the focused session
        work.PollPad = Koto.Player.Devices.PollPad;
        var clock = Stopwatch.StartNew();
        double last = 0;
        while (win.Pump())
        {
            if (win.CloseRequested)
            {
                win.CloseRequested = false;
                // unsaved work asks Save / Don't save / Cancel, like File > Exit; nothing unsaved quits at once
                app.RequestQuit();
            }

            if (app.QuitRequested)
            {
                break;
            }

            double now = clock.Elapsed.TotalSeconds;
            float dt = (float)(now - last);
            last = now;
            win.SetTitle($"Koto Editor - {ed.Project.Name} - session {work.Focused.Title}");
            if (win.Width > 0 && win.Height > 0)
            {
                app.Frame(win.Width, win.Height, dt);
                surface.Present(renderer, Vector2.Zero, Vector2.One, app.Host.Clear);
            }
            else
            {
                Thread.Sleep(16);
            }
        }

        // The window outlives the editor's UI and the GPU surface (they dispose first, in reverse order), and destroying
        // it still sends focus and size messages: unhook them, or they reach a freed ImGui context (a native assert that
        // ends the process with 0xC0000409) or a released surface.
        win.Input -= input;
        win.Resized -= resized;

        // closing must close: if shutting down (a hosted match, Claude, the MCP server, the GPU) ever hangs, the
        // process still ends a few seconds after the window went away. Held in a field: it must outlive this method's
        // using declarations, which dispose after the return.
        shutdownWatchdog = new Timer(static _ => Environment.Exit(0), null, TimeSpan.FromSeconds(ShutdownSeconds), Timeout.InfiniteTimeSpan);
        return 0;
    }

    /// <summary>How long the editor may take to shut down after its window closes before it is ended anyway.</summary>
    private const int ShutdownSeconds = 5;

    private static Timer? shutdownWatchdog;

    private static StreamWriter? OpenLogFile(EditorSession ed)
    {
        try
        {
            string path = ed.Project.Full("Library/editor.log");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            return new StreamWriter(path, append: false) { AutoFlush = true };
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static void Feed(ImGuiHost h, InputEvent e)
    {
        switch (e.Kind)
        {
            case InputKind.MouseMove:
                h.MouseMove(e.X, e.Y);
                break;
            case InputKind.MouseButton:
                h.MouseButton(e.Code, e.Down);
                break;
            case InputKind.MouseWheel:
                h.MouseWheel(e.X, e.Y);
                break;
            case InputKind.Char:
                h.Char((char)e.Code);
                break;
            case InputKind.Focus:
                h.Focus(e.Down);
                break;
            case InputKind.Key:
                switch (e.Code)
                {
                    case 0x10:
                        h.Key(ImGuiKey.ModShift, e.Down);
                        h.Key(ImGuiKey.LeftShift, e.Down);
                        break;
                    case 0x11:
                        h.Key(ImGuiKey.ModCtrl, e.Down);
                        h.Key(ImGuiKey.LeftCtrl, e.Down);
                        break;
                    case 0x12:
                        h.Key(ImGuiKey.ModAlt, e.Down);
                        h.Key(ImGuiKey.LeftAlt, e.Down);
                        break;
                    default:
                        if (Keys.Map(e.Code) is ImGuiKey k)
                        {
                            h.Key(k, e.Down);
                        }

                        break;
                }

                break;
        }
    }

    private static string FindProject(string? given)
    {
        if (given is not null)
        {
            return given;
        }

        for (DirectoryInfo? d = new(Environment.CurrentDirectory); d is not null; d = d.Parent)
        {
            if (d.GetFiles("*.kotoproj").Length == 1)
            {
                return d.FullName;
            }

            if (File.Exists(Path.Combine(d.FullName, "Koto.slnx")) && Directory.Exists(Path.Combine(d.FullName, "game")))
            {
                return Path.Combine(d.FullName, "game");
            }
        }

        throw new FileNotFoundException("no .kotoproj found here or above; pass --project");
    }

    private static int Port(Dictionary<string, string?> o) => int.TryParse(o.GetValueOrDefault("port"), out int p) ? p : McpHost.DefaultPort;

    private static string? Token(Dictionary<string, string?> o) => o.GetValueOrDefault("token") ?? Environment.GetEnvironmentVariable("KOTO_MCP_TOKEN");

    private static (int W, int H) Size(string s)
    {
        string[] p = s.Split('x');
        return p.Length == 2 && int.TryParse(p[0], out int w) && int.TryParse(p[1], out int h) ? (w, h) : throw new ArgumentException($"--size {s}: use WIDTHxHEIGHT");
    }

    private static Dictionary<string, string?> Parse(string[] args)
    {
        string[] flags = ["headless", "help", "no-aot"];
        string[] values = ["project", "mcp", "port", "token", "screenshot", "size", "scene", "rid", "out", "smoke-ticks"];
        var o = new Dictionary<string, string?>();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i].TrimStart('-');
            if (a is "h" or "?")
            {
                a = "help";
            }

            if (a == "build")
            {
                // the target is optional: --build, or --build Game
                o[a] = i + 1 < args.Length && !args[i + 1].StartsWith('-') ? args[++i] : null;
            }
            else if (flags.Contains(a))
            {
                o[a] = null;
            }
            else if (values.Contains(a) && i + 1 < args.Length)
            {
                o[a] = args[++i];
            }
            else
            {
                throw new ArgumentException($"unknown or incomplete argument: {args[i]}");
            }
        }

        if (o.GetValueOrDefault("mcp") is string m && m is not ("http" or "stdio" or "off"))
        {
            throw new ArgumentException($"--mcp {m}: use http, stdio or off");
        }

        return o;
    }
}

/// <summary>Windows virtual-key codes to ImGui keys.</summary>
internal static class Keys
{
    public static ImGuiKey? Map(int vk) => vk switch
    {
        >= 0x41 and <= 0x5A => ImGuiKey.A + (vk - 0x41),
        >= 0x30 and <= 0x39 => ImGuiKey.Key0 + (vk - 0x30),
        >= 0x70 and <= 0x7B => ImGuiKey.F1 + (vk - 0x70),
        0x08 => ImGuiKey.Backspace,
        0x09 => ImGuiKey.Tab,
        0x0D => ImGuiKey.Enter,
        0x1B => ImGuiKey.Escape,
        0x20 => ImGuiKey.Space,
        0x21 => ImGuiKey.PageUp,
        0x22 => ImGuiKey.PageDown,
        0x23 => ImGuiKey.End,
        0x24 => ImGuiKey.Home,
        0x25 => ImGuiKey.LeftArrow,
        0x26 => ImGuiKey.UpArrow,
        0x27 => ImGuiKey.RightArrow,
        0x28 => ImGuiKey.DownArrow,
        0x2D => ImGuiKey.Insert,
        0x2E => ImGuiKey.Delete,
        _ => null,
    };
}
