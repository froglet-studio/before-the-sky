using System.Text.Json.Nodes;
using Koto.Core.Ecs;
using Koto.Editor.Model;
using Koto.Editor.Scripts;
using Koto.Runtime;

namespace Koto.Editor.Tools;

public static partial class EditorTools
{
    private static void PlayTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Add("play.start", "Play the open scene: compile the scripts if they changed, load them fresh, and run the game on a copy of the world. The scene itself is never changed by play.",
            S.Obj([], ("paused", S.Bool("Start paused, to step tick by tick with play.step"))), ToolKind.Action, a =>
            {
                ed.Play.Start(a.Bool("paused", false));
                return new ToolOutput(ed.Play.State());
            });
        t.Add("play.stop", "Stop playing: throw the running copy away, unload the scripts, write back kept values as undoable commands. Reports the scene's hash before Play and after Stop, which must match.",
            S.None, ToolKind.Action, _ => new ToolOutput(ed.Play.Stop()));
        t.Add("play.pause", "Pause or resume the running game (play.step still runs ticks while paused).",
            S.Obj([], ("paused", S.Bool("true pauses (default), false resumes"))), ToolKind.Action, a =>
            {
                Need(ed);
                ed.Play.Paused = a.Bool("paused", true);
                return new ToolOutput(ed.Play.State());
            });
        t.Add("play.step", "Run ticks now, at 120 per sim second, paused or not. Stops early, and pauses, if game code throws.",
            S.Obj([], ("ticks", S.Int("How many (default 1, at most 120000)"))), ToolKind.Action, a =>
            {
                Need(ed);
                int n = System.Math.Clamp(a.Int("ticks", 1), 1, 120_000);
                bool ok = ed.Play.Step(n);
                JsonObject s = ed.Play.State();
                s["ok"] = ok;
                return new ToolOutput(s);
            });
        t.Add("play.state", "Whether the game is playing, its tick, state hash, systems, scripts generation and any error that paused it.",
            S.None, ToolKind.Query, _ => new ToolOutput(ed.Play.State()));
        t.Add("play.get", "One entity's components as they are in the running copy now.",
            S.Obj(["id"], ("id", S.Id("The entity"))), ToolKind.Query, a =>
            {
                Need(ed);
                Guid id = a.Id("id");
                Entity e = ed.Play.EntityOf(id);
                var comps = new JsonObject();
                foreach ((string k, JsonObject v) in ed.Play.Runtime!.ComponentsOf(e))
                {
                    comps[k] = v;
                }

                return new ToolOutput(new JsonObject { ["id"] = G(id), ["name"] = ed.Scene.NameOf(id), ["tick"] = ed.Play.Runtime.Tick, ["components"] = comps });
            });
        t.Add("play.set", "Change a component in the running copy only (a poke; lost on Stop unless kept with play.keep): a field by dot path, or the whole component.",
            S.Obj(["id", "component", "value"], ("id", S.Id("The entity")), ("component", S.Str("Component name, like Transform or Spin")),
                ("field", S.Str("Dot path inside the component, like position.1 or rate; absent sets the whole component")), ("value", S.Any("The new value"))), ToolKind.Action, a =>
            {
                Need(ed);
                Guid id = a.Id("id");
                ed.Play.Set(id, a.Str("component"), a.OptStr("field"), a.Node("value"));
                return new ToolOutput(ed.Play.Runtime!.Component(ed.Play.EntityOf(id), a.Str("component")));
            });
        t.Add("play.input", "Hold keys and pad controls for the running game, or the focused copy of a multiplayer session, as a player would (they stay held until changed): keys by name (w, space, left_shift, 1), pad controls by name and value (rt 1, ls_x -0.6). A press counts once, on the next tick after it goes down; release everything with an empty call.",
            S.Obj([], ("keys", S.Any("Keys to hold, like [\"w\", \"d\"]; everything else is let go")), ("pad", S.AnyObj("Pad controls to set, like {\"rt\": 1, \"ls_x\": -0.5}; everything else is let go"))), ToolKind.Action, a =>
            {
                if (!ed.Net.Active)
                {
                    Need(ed);
                }

                ed.Play.Raw.Clear();
                if (a.Node("keys") is JsonArray keys)
                {
                    foreach (JsonNode? k in keys)
                    {
                        ed.Play.Raw.Key(((string?)k ?? "").ToLowerInvariant(), true);
                    }
                }

                if (a.Node("pad") is JsonObject pad)
                {
                    foreach ((string k, JsonNode? v) in pad)
                    {
                        ed.Play.Raw.SetPad(k, v is null ? 0 : (float)v.GetValue<double>());
                    }
                }

                var values = new JsonObject();
                foreach ((string action, float v) in ed.Play.Map.Evaluate(ed.Play.Raw))
                {
                    if (v != 0)
                    {
                        values[action] = v;
                    }
                }

                return new ToolOutput(new JsonObject { ["held"] = new JsonArray([.. ed.Play.Raw.Keys.Order(StringComparer.Ordinal).Select(static k => (JsonNode)k)]), ["actions"] = values });
            });
        t.Add("play.screen", "What the player sees now: the game's view (camera, world and HUD) drawn by the renderer, as a PNG. Needs a GPU and a module with a view.",
            S.Obj([], ("width", S.Int("Pixels (default 1280)")), ("height", S.Int("Pixels (default 720)"))), ToolKind.Query, a =>
            {
                Need(ed);
                Func<int, int, byte[]> shot = ed.GameScreenshot ?? throw new ToolException("no GPU is open in this editor, so it cannot draw the game");
                byte[] png = shot(System.Math.Clamp(a.Int("width", 1280), 64, 4096), System.Math.Clamp(a.Int("height", 720), 64, 4096));
                return new ToolOutput(new JsonObject { ["bytes"] = png.Length, ["tick"] = ed.Play.Runtime!.Tick }, png);
            });
        t.Add("play.keep", "Keep a component's value from the running copy: when play stops it is written to the scene as an ordinary, undoable entity.set.",
            S.Obj(["id", "component"], ("id", S.Id("The entity")), ("component", S.Str("Component name, like Transform"))), ToolKind.Action, (a, author) =>
            {
                Need(ed);
                ed.Play.Keep(a.Id("id"), a.Str("component"), author);
                return new ToolOutput(ed.Play.State()["keeps"]?.DeepClone());
            });
        t.Add("scripts.reload", "Compile the game's scripts now with Roslyn; if playing, swap the new code in between ticks (component data stays). A failed compile keeps the running code and returns the errors.",
            S.None, ToolKind.Action, _ => new ToolOutput(ed.ReloadScripts()));
        t.Add("scripts.status", "The scripts: the last compile's errors and warnings, how long it took, the generation, and how many script load contexts are alive (more than one in use means a leak).",
            S.Obj([], ("collect", S.Bool("Run the garbage collector before counting live contexts (default true)"))), ToolKind.Query, a =>
            {
                ScriptBuild? b = ed.Scripts.Last;
                return new ToolOutput(new JsonObject
                {
                    ["project"] = ed.Scripts.Project is string p ? ed.Project.Relative(p) : null,
                    ["generation"] = ed.Scripts.Generation,
                    ["stale"] = ed.Scripts.Stale,
                    ["module"] = ed.Scripts.ModuleType,
                    ["liveContexts"] = ed.Scripts.LiveContexts(a.Bool("collect", true)),
                    ["inUse"] = ed.Play.Active ? 1 : 0,
                    ["last"] = b is null ? null : ScriptJson(b),
                });
            });
    }

    /// <summary>A compile's result as tools report it.</summary>
    /// <param name="b">The compile.</param>
    internal static JsonObject ScriptJson(ScriptBuild b) => new()
    {
        ["ok"] = b.Ok,
        ["files"] = b.Files,
        ["ms"] = (long)b.Took.TotalMilliseconds,
        ["module"] = b.ModuleType,
        ["errors"] = new JsonArray([.. b.Errors.Take(50).Select(static d => (JsonNode)d.ToString())]),
        ["warnings"] = new JsonArray([.. b.Diagnostics.Where(static d => d.Severity == "warning").Take(50).Select(static d => (JsonNode)d.ToString())]),
    };

    private static void Need(EditorSession ed)
    {
        if (!ed.Play.Active)
        {
            throw new ToolException("not playing; start with play.start");
        }
    }
}
