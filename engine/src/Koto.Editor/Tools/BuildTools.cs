using System.Text.Json.Nodes;
using Koto.Editor.Build;
using Koto.Editor.Model;

namespace Koto.Editor.Tools;

public static partial class EditorTools
{
    private static void BuildTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Add("build.cook", "Cook the project into a data pack (data.kpak): content-addressed, so identical assets are stored once and only changed assets re-cook.",
            S.Obj([], ("out", S.Str("Where the pack goes, project relative (default Library/cook/data.kpak)"))), ToolKind.Action, a =>
                new ToolOutput(ed.Builds.Cook(a.OptStr("out") is string o ? ed.Project.Full(o) : null).Json()));
        t.Add("build.run", "Build the game: compile scripts, cook data.kpak, publish one NativeAOT exe, copy both to Builds/, then smoke-run it headless with no .NET on its PATH. Runs in the background; follow it with build.status.",
            S.Obj([], ("target", S.Str("A build target from the .kotoproj (default: the first client target)")), ("rid", S.Str("Runtime id: win-x64 or linux-x64 (default: from the target's platform)")),
                ("aot", S.Bool("NativeAOT (default true); false makes a self-contained single file")), ("out", S.Str("Output folder, project relative (default Builds/<target>-<rid>)")),
                ("smokeTicks", S.Int("Ticks for the smoke run after building (default 240; 0 skips)")), ("wait", S.Bool("Wait for the build to finish before answering (default false)"))), ToolKind.Action, a =>
            {
                BuildJob job = ed.Builds.Start(new BuildOptions(a.OptStr("target"), a.OptStr("rid"), a.Bool("aot", true), a.OptStr("out"), System.Math.Max(0, a.Int("smokeTicks", 240))));
                if (a.Bool("wait", false))
                {
                    job.Task.GetAwaiter().GetResult();
                }

                return new ToolOutput(job.Json());
            });
        t.Add("build.status", "The running or last build: its step, log tail, exe, the smoke run's session report, or why it failed.",
            S.Obj([], ("lines", S.Int("Log lines to include (default 20)"))), ToolKind.Query, a =>
                new ToolOutput(ed.Builds.Last?.Json(System.Math.Max(0, a.Int("lines", 20))) ?? new JsonObject { ["status"] = "none" }));
        t.Add("report.last", "The newest session or crash report (.kreport) from the last build's reports folder, or from a folder you name.",
            S.Obj([], ("folder", S.Str("A folder of reports, project relative (default: the last build's)"))), ToolKind.Query, a =>
            {
                string folder = a.OptStr("folder") is string f ? ed.Project.Full(f)
                    : ed.Builds.Last is BuildJob j ? Path.Combine(j.Output, "reports")
                    : throw new ToolException("report.last: no build yet; give a folder");
                FileInfo? newest = Directory.Exists(folder)
                    ? new DirectoryInfo(folder).EnumerateFiles("*.kreport").OrderByDescending(static f => f.LastWriteTimeUtc).FirstOrDefault()
                    : null;
                return newest is null
                    ? throw new ToolException($"report.last: no .kreport in {folder}")
                    : new ToolOutput(new JsonObject { ["file"] = newest.FullName, ["report"] = JsonNode.Parse(File.ReadAllText(newest.FullName)) });
            });
    }
}
