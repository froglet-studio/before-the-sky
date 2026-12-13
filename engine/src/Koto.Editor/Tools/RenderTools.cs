using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Editor.Model;
using Koto.Render;
using Koto.Render.Frame;

namespace Koto.Editor.Tools;

public static partial class EditorTools
{
    private static void RenderTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Add("view.render", "Draw the open scene with the renderer (lit, shadowed, tonemapped) and return the frame as a PNG with what each pass did and cost. Needs a GPU (headless runs use the software adapter).",
            S.Obj([],
                ("width", S.Int("Pixels (default 1280)")),
                ("height", S.Int("Pixels (default 720)")),
                ("camera", S.Str("view: the scene view's camera (default); scene: the scene's first Camera entity")),
                ("mood", S.Str("Override the scene's Environment with a preset: noon, dusk, storm or night")),
                ("shadows", S.Bool("Sun shadows (default true)")),
                ("bloom", S.Bool("Bloom (default true)"))),
            ToolKind.Query, a =>
            {
                Func<RenderScene, RenderOptions, int, int, (byte[] Rgba, FrameStats Stats)> render = ed.RenderFrame
                    ?? throw new ToolException("no GPU is open in this editor, so it cannot render");
                int w = System.Math.Clamp(a.Int("width", 1280), 16, 4096), h = System.Math.Clamp(a.Int("height", 720), 16, 4096);
                RenderScene scene = Extract(ed, a.OptStr("camera") ?? "view", out List<string> problems);
                if (a.OptStr("mood") is string mood)
                {
                    scene.Environment = EnvironmentSettings.Preset(mood) ?? throw new ToolException($"view.render: no mood {mood} (noon, dusk, storm, night)");
                }

                var options = new RenderOptions { Shadows = a.Bool("shadows", true), Bloom = a.Bool("bloom", true) };
                (byte[] rgba, FrameStats s) = render(scene, options, w, h);
                foreach (string p in problems)
                {
                    ed.Log.Warn("render", p);
                }

                return new ToolOutput(new JsonObject
                {
                    ["width"] = w,
                    ["height"] = h,
                    ["draws"] = s.Draws,
                    ["triangles"] = s.Triangles,
                    ["lights"] = s.Lights,
                    ["passes"] = new JsonArray([.. s.Passes.Select(static p => (JsonNode)p)]),
                    ["culled"] = new JsonArray([.. s.Culled.Select(static p => (JsonNode)p)]),
                    ["transientKiB"] = s.TransientBytes / 1024,
                    ["physicalKiB"] = s.PhysicalBytes / 1024,
                    ["encodeMs"] = System.Math.Round(s.EncodeMs, 2),
                    ["gpuMs"] = System.Math.Round(s.GpuMs, 2),
                    ["problems"] = new JsonArray([.. problems.Concat(s.Errors).Select(static p => (JsonNode)p)]),
                }, Png.Encode(rgba, w, h));
            });
    }

    /// <summary>The open scene as the renderer sees it, with the editor's drag preview applied.</summary>
    internal static RenderScene Extract(EditorSession ed, string camera, out List<string> problems)
    {
        var assets = new RenderAssets(s =>
        {
            AssetEntry? e = Guid.TryParse(s, out Guid g) ? ed.Assets.Find(g) : ed.Assets.Find(s.Replace('\\', '/'));
            return e is null ? null : ed.Project.Full(e.Path);
        });
        Koto.Core.Ecs.World world = ed.Scene.World;
        RenderCamera? cam = camera switch
        {
            "view" => new RenderCamera(ed.Camera.Position, ed.Camera.Target, ed.Camera.Fov, 0.1f, 1000f),
            "scene" => null,
            _ => throw new ToolException($"view.render: camera must be view or scene, not {camera}"),
        };
        RenderScene scene = SceneExtract.FromWorld(world, assets, cam, e =>
            world.Has<EntityInfo>(e) && ed.Preview.TryGetValue(world.Get<EntityInfo>(e).Id, out Transform t) ? t : null);
        problems = assets.Problems;
        if (scene.Draws.Count == 0)
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"nothing to draw: no entity has a MeshRenderer ({world.Count} entities)"));
        }

        return scene;
    }
}
