using System.Diagnostics;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Gpu;
using Koto.Platform;
using Koto.Present;
using Koto.Runtime;
using Koto.Runtime.Input;
using Koto.Runtime.View;
using Koto.Sim;

namespace Koto.Player;

/// <summary>
/// Game.exe: opens the cooked data beside it, loads the startup scene, runs the game's module at 120 Hz and writes a
/// session report when it exits or crashes.
/// <code>
/// Game [--pack data.kpak] [--scene path] [--headless] [--ticks N] [--report out.kreport] [--crash-at N]
///      [--screenshot out.png] [--size WxH] [--hold w,space]
/// </code>
/// With a window it draws the game's view (camera, world, HUD) with the renderer, reads the keyboard and the first
/// XInput pad through the project's input map, and pauses on Esc.
/// </summary>
public static class PlayerHost
{
    private const string Usage = """
        Game [--pack <file>] [--scene <path>] [--headless] [--ticks <n>] [--report <file>] [--crash-at <tick>]
          --pack      the cooked data (default: data.kpak beside the exe)
          --scene     the scene to run (default: the project's startup scene)
          --headless  no window: run the sim only (servers, CI, the clean-PC check)
          --ticks     stop after this many ticks (default: run until closed)
          --report    where the session report goes (default: reports/ beside the exe)
          --crash-at  throw on this tick, to test crash reports
          --screenshot  run headless to --ticks (default 240), draw the game's view once into this PNG, exit
          --size      the screenshot's size (default 1280x720)
          --hold      keys held for the whole run (comma separated: w,space), for scripted runs
        Playing: keyboard and pad as the project's input map says; Esc pauses; F11 shows frame times.
        """;

    /// <summary>Run the game.</summary>
    /// <param name="args">The command line.</param>
    /// <param name="module">The game's module.</param>
    /// <returns>The exit code: 0 ok, 1 error or crash, 2 bad arguments.</returns>
    public static int Run(string[] args, IGameModule module)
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

        string exeDir = AppContext.BaseDirectory;
        string reports = Path.Combine(exeDir, "reports");
        string reportPath = o.GetValueOrDefault("report") ?? Path.Combine(reports, $"session-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Environment.ProcessId}.kreport");
        var report = new SessionReport { App = "Game", Project = module.Name };
        CrashReporter.Install(report, o.ContainsKey("report") ? Path.GetDirectoryName(Path.GetFullPath(reportPath))! : reports);
        void Log(string line)
        {
            report.Log(line);
            Console.Error.WriteLine(line);
        }

        GameRuntime? game = null;
        try
        {
            using PackReader pack = PackReader.Open(o.GetValueOrDefault("pack") ?? Path.Combine(exeDir, "data.kpak"));
            report.Project = (string?)pack.Manifest["project"] ?? module.Name;
            report.Version = (string?)pack.Manifest["version"] ?? "";
            report.Build = (string?)pack.Manifest["build"] ?? "";
            string scene = o.GetValueOrDefault("scene") ?? pack.StartupScene ?? throw new InvalidOperationException("the pack names no startup scene; pass --scene");
            report.Scene = scene;
            SceneDoc doc = pack.Scene(scene);
            var world = new World();
            SceneLoader.Load(doc, pack.Prefab, world);
            game = new GameRuntime(world, doc.Seed, module);
            InputMap map = MapOf(pack);
            var raw = new RawInput();
            foreach (string k in (o.GetValueOrDefault("hold") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                raw.Key(k.ToLowerInvariant(), true);
            }

            var input = new Input(new InputSampler(map), raw);
            Log($"{report.Project} {report.Version}: {scene}, {world.Count} entities, systems [{string.Join(", ", game.Systems)}], {(RuntimeFacts.IsNativeAot ? "NativeAOT" : "JIT")}");
            long limit = long.TryParse(o.GetValueOrDefault("ticks"), out long t) ? t : long.MaxValue;
            long crashAt = long.TryParse(o.GetValueOrDefault("crash-at"), out long c) ? c : -1;
            if (o.GetValueOrDefault("screenshot") is string shot)
            {
                RunHeadless(game, report, limit == long.MaxValue ? 240 : limit, crashAt, input);
                Screenshot(game, pack, shot, o.GetValueOrDefault("size") ?? "1280x720", input);
                Log($"wrote {shot}");
            }
            else if (o.ContainsKey("headless") || !OperatingSystem.IsWindows())
            {
                RunHeadless(game, report, limit, crashAt, input);
            }
            else
            {
                RunWindowed(game, pack, report, limit, crashAt, input, Log);
            }

            report.Ticks = game.Tick;
            report.Hash = game.Hash();
            Log($"stopped at tick {game.Tick}, state {report.Hash}");
            report.Write(reportPath, "ok", 0);
            return 0;
        }
        catch (Exception e) when (e is IOException or FormatException or InvalidDataException or InvalidOperationException or KeyNotFoundException)
        {
            report.Ticks = game?.Tick ?? 0;
            Log($"error: {e.Message}");
            report.Write(reportPath, "error", 1, e);
            return 1;
        }
    }

    private static void RunHeadless(GameRuntime game, SessionReport report, long limit, long crashAt, Input input)
    {
        while (game.Tick < limit)
        {
            input.Sampler.Frame(input.Raw);
            game.Input = input.Last = input.Sampler.Tick();
            Step(game, report, crashAt);
        }
    }

    private static void Screenshot(GameRuntime game, PackReader pack, string path, string size, Input input)
    {
        string[] wh = size.Split('x');
        int w = int.Parse(wh[0], System.Globalization.CultureInfo.InvariantCulture), h = int.Parse(wh[1], System.Globalization.CultureInfo.InvariantCulture);
        IGameView view = game.View ?? throw new InvalidOperationException("the game's module sets no view, so there is nothing to draw");
        GpuDevice gpu;
        try
        {
            gpu = GpuDevice.OpenHeadless();
        }
        catch (GpuUnavailableException) when (GpuDevice.LibraryPresent)
        {
            gpu = GpuDevice.OpenHeadless(fallbackAdapter: true);
        }

        using (gpu)
        using (var vr = new ViewRenderer(gpu, Loader(pack)))
        {
            ViewFrame frame = vr.Begin(w, h, 1.0 / 60, input.Last);
            view.Draw(game.World, frame);
            File.WriteAllBytes(path, PngFile.Encode(vr.RenderToPixels(frame), w, h));
        }
    }

    private static Func<Guid, byte[]?> Loader(PackReader pack) => id => pack.Find(id) is PackEntry e ? pack.Read(e) : null;

    private static InputMap MapOf(PackReader pack)
    {
        PackEntry? proj = pack.Entries.FirstOrDefault(static e => e.Kind == "project");
        return proj is null ? new InputMap() : InputMap.FromProject(System.Text.Encoding.UTF8.GetString(pack.Read(proj)));
    }

    /// <summary>The input a run reads: the sampler, the devices, the last tick's state.</summary>
    private sealed class Input(InputSampler sampler, RawInput raw)
    {
        public InputSampler Sampler { get; } = sampler;

        public RawInput Raw { get; } = raw;

        public InputState Last { get; set; } = InputState.None;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void RunWindowed(GameRuntime game, PackReader pack, SessionReport report, long limit, long crashAt, Input input, Action<string> log)
    {
        // double-clicked: no console window behind the game (its log is in the session report either way)
        ConsoleWindow.DetachIfOwn();
        using var win = new Win32Window($"{report.Project}", 1600, 900);
        Surface? surface = null;
        ViewRenderer? vr = null;
        try
        {
            surface = Surface.ForWin32(win.Hinstance, win.Hwnd, win.Width, win.Height, displayEncoded: true);
            vr = new ViewRenderer(surface.Gpu, Loader(pack));
        }
        catch (GpuUnavailableException e)
        {
            log($"no GPU ({e.Message}): the game runs, but draws nothing");
        }

        win.Resized += (w, h) => surface?.Resize(w, h);
        bool paused = false, stats = false;
        win.Input += e =>
        {
            if (e.Kind == InputKind.Focus && !e.Down)
            {
                input.Raw.Clear();
            }
            else if (e.Kind == InputKind.Key && Devices.KeyName(e.Code) is string name)
            {
                if (e.Down && name == "escape" && !input.Raw.Keys.Contains(name))
                {
                    paused = !paused;
                }
                else if (e.Down && name == "f11" && !input.Raw.Keys.Contains(name))
                {
                    stats = !stats;
                }

                input.Raw.Key(name, e.Down);
            }
        };

        var clock = new SimClock();
        var real = Stopwatch.StartNew();
        double last = 0;
        IGameView? view = game.View;
        while (win.Pump() && game.Tick < limit)
        {
            double now = real.Elapsed.TotalSeconds;
            double dt = now - last;
            last = now;
            Devices.PollPad(input.Raw);
            input.Sampler.Frame(input.Raw);
            int n = paused ? 0 : clock.Advance(dt);
            for (int i = 0; i < n && game.Tick < limit; i++)
            {
                input.Sampler.Frame(input.Raw);
                game.Input = input.Last = input.Sampler.Tick();
                Step(game, report, crashAt);
            }

            if (surface is null || vr is null || view is null || win.Width < 8 || win.Height < 8)
            {
                win.SetTitle($"{report.Project} - tick {game.Tick}");
                Thread.Sleep(view is null ? 1 : 16);
                continue;
            }

            (int w, int h) = (win.Width, win.Height);
            ViewFrame frame = vr.Begin(w, h, dt, input.Last);
            frame.Alpha = paused ? 0 : clock.Alpha;
            view.Draw(game.World, frame);
            if (paused)
            {
                frame.Hud.Rect(0, 0, w, h, new System.Numerics.Vector4(0, 0, 0, 0.45f));
                frame.Hud.Text(w / 2f, h * 0.4f, "PAUSED", 64, new System.Numerics.Vector4(1, 1, 1, 1), HudAlign.Center);
                frame.Hud.Text(w / 2f, (h * 0.4f) + 76, "Esc to play on, Alt+F4 to quit", 22, new System.Numerics.Vector4(1, 1, 1, 0.8f), HudAlign.Center);
            }

            if (stats && vr.LastStats is Koto.Render.FrameStats fs)
            {
                frame.Hud.Text(12, h - 30, $"{1 / System.Math.Max(dt, 1e-4):0} fps  draws {fs.Draws}  tris {fs.Triangles}  lights {fs.Lights}  cpu {fs.EncodeMs:0.0} ms  gpu {fs.GpuMs:0.0} ms", 16, new System.Numerics.Vector4(1, 1, 0.6f, 1));
            }

            surface.Present((target, format, tw, th) =>
            {
                if (tw == w && th == h)
                {
                    vr.Render(frame, target, format);
                }
            });
        }

        vr?.Dispose();
        surface?.Dispose();
    }

    private static void Step(GameRuntime game, SessionReport report, long crashAt)
    {
        if (game.Tick == crashAt)
        {
            report.Ticks = game.Tick;
            throw new CrashTestException($"--crash-at {crashAt}: a deliberate crash, to test the crash report");
        }

        game.Step();
        report.Ticks = game.Tick;
    }

    private static Dictionary<string, string?> Parse(string[] args)
    {
        string[] flags = ["headless", "help"];
        string[] values = ["pack", "scene", "ticks", "report", "crash-at", "screenshot", "size", "hold"];
        var o = new Dictionary<string, string?>();
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i].TrimStart('-');
            if (a is "h" or "?")
            {
                a = "help";
            }

            if (flags.Contains(a))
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

        return o;
    }
}

/// <summary>The deliberate crash <c>--crash-at</c> throws, so the crash path can be tested in a real build.</summary>
/// <param name="message">What happened.</param>
public sealed class CrashTestException(string message) : Exception(message);
