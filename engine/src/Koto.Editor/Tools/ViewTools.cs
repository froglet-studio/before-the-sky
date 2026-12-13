using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Koto.Commands;
using Koto.Editor.Model;

namespace Koto.Editor.Tools;

public static partial class EditorTools
{
    private static void UndoTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Add("undo.undo", "Undo the last change, whoever made it (yours or the person's).", S.None, ToolKind.Action, _ =>
        {
            ICommand? c = ed.Bus.NextUndo;
            if (!ed.Bus.Undo())
            {
                throw new ToolException("nothing to undo");
            }

            ed.FixSelection();
            return new ToolOutput(new JsonObject { ["undone"] = c!.Description });
        });
        t.Add("undo.redo", "Redo the last undone change.", S.None, ToolKind.Action, _ =>
        {
            ICommand? c = ed.Bus.NextRedo;
            if (!ed.Bus.Redo())
            {
                throw new ToolException("nothing to redo");
            }

            ed.FixSelection();
            return new ToolOutput(new JsonObject { ["redone"] = c!.Description });
        });
        t.Add("undo.journal", "The journal: every change done, undone and redone, with who made it, newest last.",
            S.Obj([], ("last", S.Int("How many lines (default 50)"))), ToolKind.Query, a =>
            {
                int last = System.Math.Max(1, a.Int("last", 50));
                IReadOnlyList<JournalEntry> j = ed.Bus.Journal;
                return new ToolOutput(new JsonObject
                {
                    ["canUndo"] = ed.Bus.CanUndo,
                    ["canRedo"] = ed.Bus.CanRedo,
                    ["entries"] = new JsonArray([.. j.Skip(System.Math.Max(0, j.Count - last)).Select(static e => (JsonNode)new JsonObject
                    {
                        ["seq"] = e.Sequence,
                        ["kind"] = e.Kind.ToString().ToLowerInvariant(),
                        ["tool"] = e.Name,
                        ["what"] = e.Description,
                        ["author"] = e.Author,
                    })]),
                });
            });
    }

    private static void LogTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Add("log.read", "The editor's log, newest last.",
            S.Obj([], ("last", S.Int("How many lines (default 100)")), ("level", S.Str("Lowest level: debug, info, warning or error"))), ToolKind.Query, a =>
            {
                LogLevel min = a.OptStr("level") is string l
                    ? Enum.TryParse(l, true, out LogLevel lv) ? lv : throw new ToolException($"log.read: level must be debug, info, warning or error, not {l}")
                    : LogLevel.Debug;
                return new ToolOutput(new JsonArray([.. ed.Log.Read(System.Math.Max(1, a.Int("last", 100)), min).Select(static x => (JsonNode)new JsonObject
                {
                    ["seq"] = x.Sequence,
                    ["time"] = x.Time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture),
                    ["level"] = x.Level.ToString().ToLowerInvariant(),
                    ["source"] = x.Source,
                    ["text"] = x.Text,
                })]));
            });
        t.Add("log.clear", "Clear the editor's log.", S.None, ToolKind.Action, _ =>
        {
            ed.Log.Clear();
            return new ToolOutput(null);
        });
    }

    private static void ViewTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Add("view.screenshot", "A PNG of the editor as it looks now (needs a GPU; headless runs use the software adapter).",
            S.Obj([], ("width", S.Int("Pixels (default 1280)")), ("height", S.Int("Pixels (default 720)"))), ToolKind.Query, a =>
            {
                byte[] png = Shot(ed, a);
                return new ToolOutput(new JsonObject { ["bytes"] = png.Length }, png);
            });
        t.Add("view.golden_diff", "Compare a screenshot of the editor now with a golden PNG in the project; update writes the golden instead.",
            S.Obj(["golden"], ("golden", S.Str("The golden PNG, project relative")), ("width", S.Int("Pixels (default 1280)")), ("height", S.Int("Pixels (default 720)")),
                ("tolerance", S.Int("Per-channel difference still counted as equal (default 8)")), ("update", S.Bool("Write the golden from this frame"))),
            ToolKind.Action, a =>
            {
                string golden = a.Str("golden");
                string full = ed.Project.Inside(golden);
                byte[] png = Shot(ed, a);
                if (a.Bool("update", false))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                    File.WriteAllBytes(full, png);
                    return new ToolOutput(new JsonObject { ["written"] = golden }, png);
                }

                if (!File.Exists(full))
                {
                    throw new ToolException($"no golden at {golden}; call with update: true to write one");
                }

                (byte[] now, int w, int h) = Png.Decode(png);
                (byte[] want, int gw, int gh) = Png.Decode(File.ReadAllBytes(full));
                if (w != gw || h != gh)
                {
                    throw new ToolException($"the golden is {gw}x{gh}, the frame is {w}x{h}");
                }

                int tol = a.Int("tolerance", 8), differ = 0;
                for (int i = 0; i < now.Length; i += 4)
                {
                    if (System.Math.Abs(now[i] - want[i]) > tol || System.Math.Abs(now[i + 1] - want[i + 1]) > tol || System.Math.Abs(now[i + 2] - want[i + 2]) > tol)
                    {
                        differ++;
                    }
                }

                double share = differ / (double)(w * h);
                return new ToolOutput(new JsonObject { ["pixelsDiffering"] = differ, ["share"] = System.Math.Round(share, 6), ["match"] = differ == 0 }, png);
            });
        t.Add("view.camera.set", "Move the scene view's camera: where it is and what it looks at.",
            S.Obj([], ("position", S.Vec3("Camera position, metres")), ("target", S.Vec3("Point it looks at")), ("frame", S.Id("Look at this entity instead of a target"))),
            ToolKind.Action, a =>
            {
                Vector3 target = a.Vec3("target") ?? ed.Camera.Target;
                if (a.OptId("frame") is Guid f)
                {
                    target = Ui.SceneMath.WorldPosition(ed.Scene, Entity(ed, a, "frame"), ed.Preview);
                }

                Vector3 position = a.Vec3("position") ?? (target + (ed.Camera.Position - ed.Camera.Target));
                ed.Camera.LookAt(position, target);
                return new ToolOutput(new JsonObject
                {
                    ["position"] = new JsonArray(ed.Camera.Position.X, ed.Camera.Position.Y, ed.Camera.Position.Z),
                    ["target"] = new JsonArray(target.X, target.Y, target.Z),
                });
            });
        t.Add("view.select", "Select an entity (or an asset) in the editor, so the person sees it in the inspector; no id clears the selection.",
            S.Obj([], ("id", S.Id("The entity")), ("asset", S.Str("An asset, by path or GUID"))), ToolKind.Action, a =>
            {
                ed.Selected = a.OptId("id") is Guid ? Entity(ed, a) : null;
                ed.SelectedAsset = a.OptStr("asset") is string s ? ed.Assets.Resolve(s).Path : null;
                return new ToolOutput(null);
            });
    }

    private static byte[] Shot(EditorSession ed, Args a)
    {
        int w = System.Math.Clamp(a.Int("width", 1280), 64, 4096), h = System.Math.Clamp(a.Int("height", 720), 64, 4096);
        Func<int, int, byte[]> shot = ed.Screenshot ?? throw new ToolException("no GPU is open in this editor, so it cannot take screenshots");
        return shot(w, h);
    }
}
