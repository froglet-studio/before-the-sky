using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Koto.Editor.Model;
using Koto.Editor.Scripts;

namespace Koto.Editor.Build;

/// <summary>What to build.</summary>
/// <param name="Target">A build target's name from the .kotoproj (default: the first client target).</param>
/// <param name="Rid">The .NET runtime id (<c>win-x64</c>, <c>linux-x64</c>); default from the target's platform.</param>
/// <param name="Aot">NativeAOT (the default and what ships); false makes a self-contained single file instead.</param>
/// <param name="Out">The output folder (default: Builds/&lt;target&gt;-&lt;rid&gt; in the project).</param>
/// <param name="SmokeTicks">After building, run the exe headless for this many ticks with no .NET on its PATH and read its report; 0 skips.</param>
public sealed record BuildOptions(string? Target = null, string? Rid = null, bool Aot = true, string? Out = null, int SmokeTicks = 240);

/// <summary>One build: its steps, log and outcome. Runs on a background thread; read it any time.</summary>
public sealed class BuildJob
{
    private readonly List<string> log = [];
    private readonly Lock gate = new();

    internal BuildJob(int id, string target, string rid, bool aot, string output)
    {
        Id = id;
        Target = target;
        Rid = rid;
        Aot = aot;
        Output = output;
    }

    /// <summary>The build's number in this editor run.</summary>
    public int Id { get; }

    /// <summary>The target's name; also the exe's name.</summary>
    public string Target { get; }

    /// <summary>The runtime id.</summary>
    public string Rid { get; }

    /// <summary>Whether it is NativeAOT.</summary>
    public bool Aot { get; }

    /// <summary>The output folder.</summary>
    public string Output { get; }

    /// <summary><c>running</c>, <c>succeeded</c> or <c>failed</c>.</summary>
    public string Status { get; internal set; } = "running";

    /// <summary>The step running or last run.</summary>
    public string Step { get; internal set; } = "";

    /// <summary>Why it failed, or null.</summary>
    public string? Error { get; internal set; }

    /// <summary>The cook's result.</summary>
    public CookResult? Cook { get; internal set; }

    /// <summary>The exe, once built.</summary>
    public string? Exe { get; internal set; }

    /// <summary>The smoke run's session report, or null.</summary>
    public JsonObject? Smoke { get; internal set; }

    /// <summary>When it started and how long it took.</summary>
    public Stopwatch Clock { get; } = Stopwatch.StartNew();

    /// <summary>The background work; finished when <see cref="Status"/> is no longer running.</summary>
    public Task Task { get; internal set; } = Task.CompletedTask;

    /// <summary>The log lines so far.</summary>
    public IReadOnlyList<string> Log
    {
        get
        {
            lock (gate)
            {
                return [.. log];
            }
        }
    }

    internal void Write(string line)
    {
        lock (gate)
        {
            log.Add(line);
        }
    }

    /// <summary>As JSON, for tools.</summary>
    /// <param name="lines">How many of the last log lines to include.</param>
    public JsonObject Json(int lines = 20)
    {
        IReadOnlyList<string> all = Log;
        return new JsonObject
        {
            ["id"] = Id,
            ["target"] = Target,
            ["rid"] = Rid,
            ["aot"] = Aot,
            ["status"] = Status,
            ["step"] = Step,
            ["error"] = Error,
            ["output"] = Output,
            ["exe"] = Exe,
            ["seconds"] = System.Math.Round(Clock.Elapsed.TotalSeconds, 1),
            ["cook"] = Cook?.Json(),
            ["smoke"] = Smoke?.DeepClone(),
            ["log"] = new JsonArray([.. all.Skip(System.Math.Max(0, all.Count - lines)).Select(static l => (JsonNode)l)]),
        };
    }
}

/// <summary>
/// Cooks and builds. A build compiles the scripts (to fail fast and find the game's module), cooks the project into
/// <c>data.kpak</c>, writes a small generated project whose Program calls <c>Koto.Player.PlayerHost.Run</c> with the
/// module, publishes it with NativeAOT into one exe, copies the exe and the pack to the output folder, and smoke-runs
/// it headless with no .NET on its PATH.
/// </summary>
/// <param name="ed">The editor.</param>
public sealed class BuildRunner(EditorSession ed)
{
    private int next;

    /// <summary>The engine's folder (holding src/Koto.Player), or null to find it above the project or from KOTO_ENGINE.</summary>
    public string? Engine { get; set; }

    /// <summary>The build running or last run, or null.</summary>
    public BuildJob? Last { get; private set; }

    /// <summary>Cook the project into a pack.</summary>
    /// <param name="pack">Where (default: Library/cook/data.kpak).</param>
    public CookResult Cook(string? pack = null) =>
        new Cooker(ed.Project, ed.Assets).Cook(pack ?? ed.Project.Full("Library/cook/data.kpak"));

    /// <summary>Start a build. The fast checks (target, scripts, cook) run now and throw on failure; publishing runs in the background.</summary>
    /// <param name="o">What to build.</param>
    /// <returns>The job.</returns>
    public BuildJob Start(BuildOptions o)
    {
        if (Last is { Status: "running" })
        {
            throw new InvalidOperationException($"build {Last.Id} is still running");
        }

        (string target, string platform) = Target(o.Target);
        string rid = o.Rid ?? platform switch
        {
            "windows-x64" => "win-x64",
            "linux-x64" => "linux-x64",
            _ => throw new ArgumentException($"target {target}: no runtime id for platform '{platform}'; pass rid"),
        };
        if (o.Aot && !HostCanBuild(rid))
        {
            throw new InvalidOperationException($"NativeAOT cannot build {rid} on {RuntimeInformation.RuntimeIdentifier}: build Windows on Windows and Linux on Linux (or pass aot: false)");
        }

        string engine = EngineRoot();
        string scripts = ed.Scripts.Project ?? throw new InvalidOperationException("the project names no scripts project (\"scripts\" in the .kotoproj)");
        ScriptBuild compiled = ed.Scripts.Compile();
        if (!compiled.Ok)
        {
            throw new InvalidOperationException($"the scripts do not compile: {compiled.Errors.First()}");
        }

        string module = compiled.ModuleType ?? throw new InvalidOperationException("the scripts have no [assembly: KotoGameModule(typeof(...))]");
        string output = Path.GetFullPath(o.Out is null ? ed.Project.Full($"Builds/{target}-{rid}") : ed.Project.Full(o.Out));
        string work = ed.Project.Full($"Library/build/{target}-{rid}");
        var job = new BuildJob(++next, target, rid, o.Aot, output);
        Last = job;
        try
        {
            job.Step = "cook";
            job.Cook = new Cooker(ed.Project, ed.Assets).Cook(Path.Combine(work, "data.kpak"));
            job.Write($"cooked {job.Cook.Entries} assets ({job.Cook.Cooked} cooked, {job.Cook.Reused} from cache) into {job.Cook.Bytes} bytes");
            job.Step = "generate";
            Directory.CreateDirectory(work);
            File.WriteAllText(Path.Combine(work, $"KotoBuild.{target}.csproj"), Csproj(target, rid, o.Aot, engine, scripts));
            File.WriteAllText(Path.Combine(work, "Program.cs"), $"// Generated by Koto's build; do not edit.\nreturn Koto.Player.PlayerHost.Run(args, new {module}());\n");
        }
        catch (Exception e)
        {
            job.Status = "failed";
            job.Error = e.Message;
            throw;
        }

        ed.Log.Info("build", $"build {job.Id}: {target} for {rid}{(o.Aot ? " (NativeAOT)" : "")}: publishing in the background");
        job.Task = Task.Run(() => Publish(job, work, o.SmokeTicks));
        return job;
    }

    private void Publish(BuildJob job, string work, int smokeTicks)
    {
        try
        {
            job.Step = "publish";
            string publish = Path.Combine(work, "publish");
            if (Directory.Exists(publish))
            {
                Directory.Delete(publish, true);
            }

            int code = Run(job, Dotnet(), ["publish", Path.Combine(work, $"KotoBuild.{job.Target}.csproj"), "-c", "Release", "-r", job.Rid, "-o", publish, "--artifacts-path", Path.Combine(work, "artifacts"), "-nologo"], work, null);
            if (code != 0)
            {
                throw new InvalidOperationException($"dotnet publish failed with exit code {code}; see the build log");
            }

            job.Step = "copy";
            Directory.CreateDirectory(job.Output);
            string symbols = Path.Combine(work, "symbols");
            Directory.CreateDirectory(symbols);
            var files = new JsonArray();
            foreach (string f in Directory.EnumerateFiles(publish).Order(StringComparer.Ordinal))
            {
                string name = Path.GetFileName(f);
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext is ".pdb" or ".dbg" or ".xml")
                {
                    File.Copy(f, Path.Combine(symbols, name), true);
                    continue;
                }

                File.Copy(f, Path.Combine(job.Output, name), true);
                files.Add(new JsonObject { ["name"] = name, ["bytes"] = new FileInfo(f).Length });
            }

            File.Copy(Path.Combine(work, "data.kpak"), Path.Combine(job.Output, "data.kpak"), true);
            files.Add(new JsonObject { ["name"] = "data.kpak", ["bytes"] = job.Cook!.Bytes });
            job.Exe = Path.Combine(job.Output, job.Target + (job.Rid.StartsWith("win", StringComparison.Ordinal) ? ".exe" : ""));
            if (!File.Exists(job.Exe))
            {
                throw new FileNotFoundException($"publish made no {Path.GetFileName(job.Exe)}");
            }

            File.WriteAllText(Path.Combine(job.Output, "build.json"), new JsonObject
            {
                ["target"] = job.Target,
                ["rid"] = job.Rid,
                ["aot"] = job.Aot,
                ["build"] = job.Cook.BuildId,
                ["files"] = files,
                ["symbols"] = symbols,
            }.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n");
            job.Write($"built {job.Exe}");

            if (smokeTicks > 0 && HostCanRun(job.Rid))
            {
                job.Step = "smoke";
                job.Smoke = SmokeRun(job, smokeTicks);
                if ((string?)job.Smoke["outcome"] != "ok")
                {
                    throw new InvalidOperationException($"the smoke run did not end ok: {(string?)job.Smoke["error"]?["message"] ?? (string?)job.Smoke["outcome"]}");
                }
            }

            job.Status = "succeeded";
            ed.Dispatcher.Post(() => ed.Log.Info("build", $"build {job.Id} succeeded in {job.Clock.Elapsed.TotalSeconds:0} s: {job.Exe}"));
        }
        catch (Exception e)
        {
            job.Error = e.Message;
            job.Status = "failed";
            job.Write("failed: " + e.Message);
            ed.Dispatcher.Post(() => ed.Log.Error("build", $"build {job.Id} failed at {job.Step}: {e.Message}"));
        }
        finally
        {
            job.Clock.Stop();
            File.WriteAllLines(Path.Combine(work, "build.log"), job.Log);
        }
    }

    /// <summary>
    /// Run the built exe headless the way a clean PC would: no DOTNET_* variables and no folder with a dotnet on the
    /// PATH. Returns its session report.
    /// </summary>
    private static JsonObject SmokeRun(BuildJob job, int ticks)
    {
        string report = Path.Combine(job.Output, "reports", "smoke.kreport");
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        File.Delete(report);
        var env = new Dictionary<string, string?>();
        foreach (System.Collections.DictionaryEntry kv in Environment.GetEnvironmentVariables())
        {
            string k = (string)kv.Key;
            if (k.StartsWith("DOTNET_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase) || k.StartsWith("NUGET_", StringComparison.OrdinalIgnoreCase))
            {
                env[k] = null;
            }
        }

        string exe = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
        env["PATH"] = string.Join(Path.PathSeparator, (Environment.GetEnvironmentVariable("PATH") ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Where(d => !File.Exists(Path.Combine(d, exe))));
        int code = Run(job, job.Exe!, ["--headless", "--ticks", ticks.ToString(System.Globalization.CultureInfo.InvariantCulture), "--report", report], job.Output, env);
        job.Write($"smoke run: exit code {code}");
        return File.Exists(report)
            ? JsonNode.Parse(File.ReadAllText(report))!.AsObject()
            : new JsonObject { ["outcome"] = "no report", ["exitCode"] = code };
    }

    private static int Run(BuildJob job, string file, IEnumerable<string> args, string dir, Dictionary<string, string?>? env)
    {
        var psi = new ProcessStartInfo(file) { WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (string a in args)
        {
            psi.ArgumentList.Add(a);
        }

        foreach ((string k, string? v) in env ?? [])
        {
            if (v is null)
            {
                psi.Environment.Remove(k);
            }
            else
            {
                psi.Environment[k] = v;
            }
        }

        job.Write("> " + Path.GetFileName(file) + " " + string.Join(' ', psi.ArgumentList));
        using Process p = Process.Start(psi) ?? throw new InvalidOperationException($"could not start {file}");
        p.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                job.Write(e.Data);
            }
        };
        p.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                job.Write(e.Data);
            }
        };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        p.WaitForExit();
        return p.ExitCode;
    }

    private (string Name, string Platform) Target(string? name)
    {
        if (ed.Project.Doc["buildTargets"] is JsonArray targets)
        {
            foreach (JsonNode? t in targets)
            {
                string? n = (string?)t?["name"];
                if (n is not null && (name is null ? (string?)t?["kind"] is "client" or null : n == name))
                {
                    return (n, (string?)t?["platform"] ?? "windows-x64");
                }
            }
        }

        if (name is null)
        {
            return ("Game", "windows-x64");
        }

        throw new KeyNotFoundException($"no build target '{name}' in {ed.Project.FileRelative}");
    }

    private string EngineRoot()
    {
        if (Engine is not null)
        {
            return Path.GetFullPath(Engine);
        }

        if (Environment.GetEnvironmentVariable("KOTO_ENGINE") is { Length: > 0 } env && File.Exists(Path.Combine(env, "src", "Koto.Player", "Koto.Player.csproj")))
        {
            return Path.GetFullPath(env);
        }

        for (DirectoryInfo? d = new(ed.Project.Root); d is not null; d = d.Parent)
        {
            string e = Path.Combine(d.FullName, "engine");
            if (File.Exists(Path.Combine(e, "src", "Koto.Player", "Koto.Player.csproj")))
            {
                return e;
            }
        }

        throw new DirectoryNotFoundException("the engine's source (engine/src/Koto.Player) was not found above the project; set KOTO_ENGINE");
    }

    private static string Csproj(string target, string rid, bool aot, string engine, string scripts)
    {
        string publish = aot
            ? "<PublishAot>true</PublishAot>"
            : "<SelfContained>true</SelfContained>\n    <PublishSingleFile>true</PublishSingleFile>";
        return $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <!-- Generated by Koto's build for {target} ({rid}); do not edit. Rebuilt on every build. Its own name, so it never
                   shares an artifacts folder with the game's scripts project. -->
              <PropertyGroup>
                <ImportDirectoryBuildProps>false</ImportDirectoryBuildProps>
                <ImportDirectoryPackagesProps>false</ImportDirectoryPackagesProps>
                <OutputType>Exe</OutputType>
                <TargetFramework>net10.0</TargetFramework>
                <LangVersion>14</LangVersion>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <AssemblyName>{target}</AssemblyName>
                <RootNamespace>KotoBuild</RootNamespace>
                <RuntimeIdentifier>{rid}</RuntimeIdentifier>
                {publish}
                <InvariantGlobalization>true</InvariantGlobalization>
                <Deterministic>true</Deterministic>
                <!-- AOT trims what it cannot see used: its warnings fail the build here, not the game on a player's PC -->
                <TreatWarningsAsErrors>true</TreatWarningsAsErrors>
                <StackTraceSupport>true</StackTraceSupport>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="{Path.Combine(engine, "src", "Koto.Player", "Koto.Player.csproj")}" />
                <ProjectReference Include="{scripts}" />
              </ItemGroup>
            </Project>

            """;
    }

    private static string Dotnet() =>
        Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } p && File.Exists(p) ? p : "dotnet";

    private static bool HostCanBuild(string rid) =>
        rid.StartsWith("win", StringComparison.Ordinal) ? OperatingSystem.IsWindows()
        : rid.StartsWith("linux", StringComparison.Ordinal) ? OperatingSystem.IsLinux()
        : rid.StartsWith("osx", StringComparison.Ordinal) && OperatingSystem.IsMacOS();

    private static bool HostCanRun(string rid) => HostCanBuild(rid) && rid.EndsWith(RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant(), StringComparison.Ordinal);
}
