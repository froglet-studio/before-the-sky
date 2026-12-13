using System.Diagnostics;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Platform;
using Koto.Runtime;
using Koto.Sim;

namespace Koto.Player;

/// <summary>
/// Game.exe: opens the cooked data beside it, loads the startup scene, runs the game's module at 120 Hz and writes a
/// session report when it exits or crashes.
/// <code>
/// Game [--pack data.kpak] [--scene path] [--headless] [--ticks N] [--report out.kreport] [--crash-at N]
/// </code>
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
            Log($"{report.Project} {report.Version}: {scene}, {world.Count} entities, systems [{string.Join(", ", game.Systems)}], {(RuntimeFacts.IsNativeAot ? "NativeAOT" : "JIT")}");
            long limit = long.TryParse(o.GetValueOrDefault("ticks"), out long t) ? t : long.MaxValue;
            long crashAt = long.TryParse(o.GetValueOrDefault("crash-at"), out long c) ? c : -1;
            if (o.ContainsKey("headless") || !OperatingSystem.IsWindows())
            {
                RunHeadless(game, report, limit, crashAt);
            }
            else
            {
                RunWindowed(game, report, limit, crashAt);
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

    private static void RunHeadless(GameRuntime game, SessionReport report, long limit, long crashAt)
    {
        while (game.Tick < limit)
        {
            Step(game, report, crashAt);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void RunWindowed(GameRuntime game, SessionReport report, long limit, long crashAt)
    {
        using var win = new Win32Window($"{report.Project}", 1280, 720);
        var clock = new SimClock();
        var real = Stopwatch.StartNew();
        double last = 0;
        while (win.Pump() && game.Tick < limit)
        {
            double now = real.Elapsed.TotalSeconds;
            int n = clock.Advance(now - last);
            last = now;
            for (int i = 0; i < n && game.Tick < limit; i++)
            {
                Step(game, report, crashAt);
            }

            // the renderer arrives in M3; until then the window shows the sim's progress in its title
            if (game.Tick % 30 == 0)
            {
                win.SetTitle($"{report.Project} - tick {game.Tick}");
            }

            Thread.Sleep(1);
        }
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
        string[] values = ["pack", "scene", "ticks", "report", "crash-at"];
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
