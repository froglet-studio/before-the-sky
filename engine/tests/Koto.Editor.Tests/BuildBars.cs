using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Koto.Editor.Build;
using Koto.Editor.Model;
using Koto.Editor.Tools;

namespace Koto.Editor.Tests;

/// <summary>
/// The M5 bar's half that CI can run: build the game with NativeAOT from the editor, then run the exe headless with
/// no .NET on its PATH. It must say it ran ahead of time, ship no .NET runtime files, and reach the same state hash as
/// play mode in the editor (one runtime, three hosts). The other half is a run on a clean Windows PC with no .NET.
/// </summary>
/// <remarks>
/// It needs the platform's native toolchain (MSVC on Windows, clang on Linux). Without one it skips, unless
/// KOTO_REQUIRE_AOT=1, as CI sets.
/// </remarks>
public class BuildBars
{
    private static JsonObject J(ToolOutput o) => o.Json!.AsObject();

    private static bool Toolchain() =>
        OperatingSystem.IsWindows() || (OperatingSystem.IsLinux() && (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':').Any(static d => File.Exists(Path.Combine(d, "clang"))));

    [Fact]
    public void ANativeAotBuildRunsWithoutDotnetAndMatchesPlayMode()
    {
        bool required = Environment.GetEnvironmentVariable("KOTO_REQUIRE_AOT") == "1";
        Assert.SkipUnless(required || Toolchain(), "no NativeAOT toolchain here (MSVC or clang); CI sets KOTO_REQUIRE_AOT=1");
        Assert.SkipWhen(RuntimeInformation.OSArchitecture != Architecture.X64, "the bar builds x64");

        using var s = new Scripted();
        using EditorSession ed = s.Open();
        ed.Builds.Engine = Path.Combine(TestProject.Root, "engine");
        JsonObject job = J(ed.Run("build.run", """{"wait":true,"smokeTicks":240}"""));
        Assert.True((string?)job["status"] == "succeeded", job.ToJsonString());
        JsonObject smoke = job["smoke"]!.AsObject();
        Assert.Equal("ok", (string?)smoke["outcome"]);
        Assert.True((bool)smoke["runtime"]!["nativeAot"]!);
        Assert.Equal(240, (long)smoke["ticks"]!);

        // one exe and its data: no .NET runtime beside it (no coreclr, hostfxr or System.*.dll)
        string output = (string)job["output"]!;
        string[] files = [.. Directory.GetFiles(output).Select(Path.GetFileName)!];
        Assert.DoesNotContain(files, static f => f!.StartsWith("System.", StringComparison.Ordinal) || f.Contains("coreclr", StringComparison.OrdinalIgnoreCase) || f.Contains("hostfxr", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".pdb", StringComparison.Ordinal));
        Assert.Contains("data.kpak", files);

        // the same scene, the same module, the same 240 ticks: the editor's play mode on the JIT reaches the same state
        ed.Run("play.start", """{"paused":true}""");
        ed.Run("play.step", """{"ticks":240}""");
        Assert.Equal((string?)smoke["hash"], (string?)J(ed.Run("play.state"))["hash"]);
        ed.Run("play.stop");

        // and report.last finds the run's report
        Assert.Equal("ok", (string?)J(ed.Run("report.last"))["report"]!["outcome"]);
    }

    [Fact]
    public void ABuildRefusesWhatItCannotMake()
    {
        using var s = new Scripted();
        using EditorSession ed = s.Open();
        ed.Builds.Engine = Path.Combine(TestProject.Root, "engine");
        string other = OperatingSystem.IsWindows() ? "linux-x64" : "win-x64";
        ToolException e = Assert.Throws<ToolException>(() => ed.Run("build.run", $$"""{"rid":"{{other}}"}"""));
        Assert.Contains("NativeAOT cannot build", e.Message, StringComparison.Ordinal);
        Assert.Throws<ToolException>(() => ed.Run("build.run", """{"target":"Nope"}"""));

        s.WriteModule(Scripted.Module.Replace("Count++;", "Count++ oops;", StringComparison.Ordinal));
        Assert.Contains("do not compile", Assert.Throws<ToolException>(() => ed.Run("build.run")).Message, StringComparison.Ordinal);
    }
}
