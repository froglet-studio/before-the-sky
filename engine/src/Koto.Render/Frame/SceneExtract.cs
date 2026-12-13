using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Ecs;
using Koto.Render.Assets;

namespace Koto.Render.Frame;

/// <summary>
/// Loads and keeps the meshes and materials scenes name. A reference is a built-in name (<c>koto:cube</c>), or an
/// asset reference <c>{ "guid": ..., "path": ... }</c> that <c>locate</c> turns into a file path (GUID first).
/// </summary>
/// <param name="locate">GUID or project path to a full file path, or null when there is no such asset.</param>
public sealed class RenderAssets(Func<string, string?> locate)
{
    private readonly Dictionary<string, MeshData> meshes = [];
    private readonly Dictionary<string, MaterialData> materials = [];

    /// <summary>Problems met while loading (missing files, bad formats); the draw falls back and goes on.</summary>
    public List<string> Problems { get; } = [];

    /// <summary>A mesh by reference, or null when it can't be found or read.</summary>
    /// <param name="reference">A built-in name or an asset reference.</param>
    public MeshData? Mesh(JsonNode? reference)
    {
        if (reference is JsonValue v && v.TryGetValue(out string? s) && Primitives.Named(s) is MeshData p)
        {
            return p;
        }

        string? full = Locate(reference);
        if (full is null)
        {
            Problems.Add($"mesh {reference?.ToJsonString()} not found");
            return null;
        }

        if (meshes.TryGetValue(full, out MeshData? m))
        {
            return m;
        }

        try
        {
            string dir = Path.GetDirectoryName(full)!;
            m = Gltf.Load(File.ReadAllBytes(full), Path.GetFileName(full), uri => File.ReadAllBytes(Path.Combine(dir, uri)));
            meshes[full] = m;
            return m;
        }
        catch (Exception e) when (e is FormatException or IOException or ArgumentException)
        {
            Problems.Add(e.Message);
            return null;
        }
    }

    /// <summary>A material by reference; null when the reference is absent, the default when it can't be read.</summary>
    /// <param name="reference">An asset reference to a .kmat.</param>
    public MaterialData? Material(JsonNode? reference)
    {
        if (reference is null)
        {
            return null;
        }

        string? full = Locate(reference);
        if (full is null)
        {
            Problems.Add($"material {reference.ToJsonString()} not found");
            return MaterialData.Default;
        }

        if (!materials.TryGetValue(full, out MaterialData? m))
        {
            try
            {
                m = MaterialData.FromKmat(JsonNode.Parse(File.ReadAllText(full)) as JsonObject ?? [], Path.GetFileName(full));
            }
            catch (Exception e) when (e is FormatException or IOException or System.Text.Json.JsonException or InvalidOperationException)
            {
                Problems.Add(e.Message);
                m = MaterialData.Default;
            }

            materials[full] = m;
        }

        return m;
    }

    private string? Locate(JsonNode? reference) => reference switch
    {
        JsonValue v when v.TryGetValue(out string? s) => locate(s),
        JsonObject o => (o["guid"] is JsonValue g ? locate(g.GetValue<string>()) : null) ?? (o["path"] is JsonValue p ? locate(p.GetValue<string>()) : null),
        _ => null,
    };
}

/// <summary>
/// Turns a scene's entities into a <see cref="RenderScene"/>. It reads four components (see FORMATS.md):
/// <c>MeshRenderer</c> (mesh, materials, castShadows), <c>Light</c> (point, spot or directional), <c>Camera</c>
/// (fov, near, far) and <c>Environment</c> (a mood preset and overrides). Inactive entities are skipped.
/// </summary>
public static class SceneExtract
{
    /// <summary>Build the frame's scene from a world.</summary>
    /// <param name="world">The loaded scene.</param>
    /// <param name="assets">Meshes and materials.</param>
    /// <param name="camera">Use this camera; when null, the first entity with a <c>Camera</c>, else a default.</param>
    /// <param name="transforms">Transforms that replace the world's (the editor's drag preview, play mode).</param>
    public static RenderScene FromWorld(World world, RenderAssets assets, RenderCamera? camera = null, Func<Entity, Transform?>? transforms = null)
    {
        var scene = new RenderScene();
        var worldOf = new Dictionary<Entity, Matrix4x4>();
        Matrix4x4 WorldOf(Entity e, int depth)
        {
            if (worldOf.TryGetValue(e, out Matrix4x4 m))
            {
                return m;
            }

            Transform t = transforms?.Invoke(e) ?? (world.Has<Transform>(e) ? world.Get<Transform>(e) : Transform.Identity);
            m = Local(t);
            if (depth < 64 && world.Has<Parent>(e) && world.IsAlive(world.Get<Parent>(e).Value))
            {
                m *= WorldOf(world.Get<Parent>(e).Value, depth + 1);
            }

            worldOf[e] = m;
            return m;
        }

        bool cameraFound = camera is not null;
        (Vector3 Dir, Vector3 Color)? sun = null;
        foreach (Entity e in world.Entities())
        {
            if ((world.Has<EntityInfo>(e) && !world.Get<EntityInfo>(e).Active) || !world.Has<DataComponents>(e))
            {
                continue;
            }

            SortedDictionary<string, JsonObject> c = world.Get<DataComponents>(e).Values;
            Matrix4x4 w = WorldOf(e, 0);
            if (c.TryGetValue("MeshRenderer", out JsonObject? mr) && assets.Mesh(mr["mesh"]) is MeshData mesh)
            {
                var mats = new List<MaterialData>();
                if (mr["materials"] is JsonArray list)
                {
                    mats.AddRange(list.Select(r => assets.Material(r) ?? MaterialData.Default));
                }
                else if (assets.Material(mr["material"]) is MaterialData one)
                {
                    mats.Add(one);
                }

                if (mats.Count == 0)
                {
                    mats.AddRange(mesh.Materials.Count > 0 ? mesh.Materials : [MaterialData.Default]);
                }

                scene.Draws.Add(new DrawItem(mesh, mats, w, Bool(mr["castShadows"], true)));
            }

            if (c.TryGetValue("Light", out JsonObject? li))
            {
                Vector3 color = Vec3(li["color"], Vector3.One);
                float intensity = Num(li["intensity"], 1);
                Vector3 fwd = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, w));
                switch (Str(li["type"], "point"))
                {
                    case "directional":
                        sun ??= (-fwd, color * intensity);
                        break;
                    case "spot":
                        scene.Lights.Add(new RenderLight(LightKind.Spot, w.Translation, fwd, color, intensity, Num(li["range"], 10),
                            Deg(Num(li["innerAngle"], 20)), Deg(Num(li["outerAngle"], 30))));
                        break;
                    default:
                        scene.Lights.Add(new RenderLight(LightKind.Point, w.Translation, fwd, color, intensity, Num(li["range"], 10)));
                        break;
                }
            }

            if (!cameraFound && c.TryGetValue("Camera", out JsonObject? cam))
            {
                Vector3 fwd = Vector3.Normalize(Vector3.TransformNormal(-Vector3.UnitZ, w));
                camera = new RenderCamera(w.Translation, w.Translation + fwd, Deg(Num(cam["fov"], 60)), Num(cam["near"], 0.1f), Num(cam["far"], 500));
                cameraFound = true;
            }

            if (c.TryGetValue("Environment", out JsonObject? env))
            {
                scene.Environment = Environment(env, scene.Environment);
            }
        }

        if (sun is (Vector3 dir, Vector3 col))
        {
            scene.Environment = scene.Environment with { SunDirection = dir, SunColor = col };
        }

        if (camera is not null)
        {
            scene.Camera = camera;
        }

        return scene;
    }

    /// <summary>Read an <c>Environment</c> component: a preset, then any field it sets.</summary>
    /// <param name="env">The component.</param>
    /// <param name="current">What a field left out keeps.</param>
    public static EnvironmentSettings Environment(JsonObject env, EnvironmentSettings current)
    {
        EnvironmentSettings s = Str(env["preset"], "") is { Length: > 0 } p
            ? EnvironmentSettings.Preset(p) ?? throw new FormatException($"Environment: no preset {p} (noon, dusk, storm, night)")
            : current;
        return s with
        {
            SunDirection = env["sunDirection"] is JsonArray ? Vector3.Normalize(Vec3(env["sunDirection"], s.SunDirection)) : s.SunDirection,
            SunColor = Vec3(env["sunColor"], s.SunColor),
            Zenith = Vec3(env["zenith"], s.Zenith),
            Horizon = Vec3(env["horizon"], s.Horizon),
            Ground = Vec3(env["ground"], s.Ground),
            SunGlow = Num(env["sunGlow"], s.SunGlow),
            FogColor = Vec3(env["fogColor"], s.FogColor),
            FogDensity = Num(env["fogDensity"], s.FogDensity),
            FogHeightFalloff = Num(env["fogHeightFalloff"], s.FogHeightFalloff),
            Ambient = Num(env["ambient"], s.Ambient),
            Exposure = Num(env["exposure"], s.Exposure),
            Bloom = Num(env["bloom"], s.Bloom),
        };
    }

    /// <summary>A transform as a matrix (scale, rotate, move).</summary>
    /// <param name="t">The transform.</param>
    public static Matrix4x4 Local(Transform t) =>
        Matrix4x4.CreateScale((float)t.Scale.X, (float)t.Scale.Y, (float)t.Scale.Z)
        * Matrix4x4.CreateFromQuaternion(new Quaternion((float)t.Rotation.X, (float)t.Rotation.Y, (float)t.Rotation.Z, (float)t.Rotation.W))
        * Matrix4x4.CreateTranslation((float)t.Position.X, (float)t.Position.Y, (float)t.Position.Z);

    private static float Deg(float d) => d * MathF.PI / 180f;

    private static float Num(JsonNode? n, float d) => n is JsonValue v && v.TryGetValue(out double x) ? (float)x : d;

    private static bool Bool(JsonNode? n, bool d) => n is JsonValue v && v.TryGetValue(out bool x) ? x : d;

    private static string Str(JsonNode? n, string d) => n is JsonValue v && v.TryGetValue(out string? x) ? x.ToLower(CultureInfo.InvariantCulture) : d;

    private static Vector3 Vec3(JsonNode? n, Vector3 d) => n is JsonArray { Count: >= 3 } a
        ? new Vector3((float)a[0]!.GetValue<double>(), (float)a[1]!.GetValue<double>(), (float)a[2]!.GetValue<double>())
        : d;
}
