using System.Numerics;
using Koto.Gpu;
using Koto.Render;
using Koto.Render.Assets;
using Koto.Render.Frame;
using Koto.Render.Gpu;
using Koto.Render.Graph;
using Koto.Runtime.Input;
using Koto.Runtime.View;

namespace Koto.Present;

/// <summary>
/// Draws a game view's frames: the view's meshes go to the renderer (uploaded once, freed when the view drops them),
/// assets named by GUID are loaded through the host (and drawn as their fallback when the host has no such asset,
/// such as canon content without the private <c>canon/</c> folder), and the HUD is painted over the result.
/// </summary>
public sealed unsafe class ViewRenderer : IDisposable
{
    private readonly GpuDevice gpu;
    private readonly SceneRenderer scene;
    private readonly HudPainter hud;
    private readonly Func<Guid, byte[]?> loadAsset;
    private readonly Dictionary<ViewMesh, MeshData> uploaded = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Guid, MeshData?> assets = [];
    private readonly Dictionary<string, ViewMesh> kept = new(StringComparer.Ordinal);

    /// <summary>A view renderer on a device.</summary>
    /// <param name="gpu">The device.</param>
    /// <param name="loadAsset">Reads an asset's bytes by GUID, or null when the host has no such asset.</param>
    /// <param name="options">The renderer's quality switches.</param>
    public ViewRenderer(GpuDevice gpu, Func<Guid, byte[]?>? loadAsset = null, RenderOptions? options = null)
    {
        this.gpu = gpu;
        scene = new SceneRenderer(gpu, options ?? new RenderOptions { ShadowResolution = 2048, ShadowDistance = 160f });
        hud = new HudPainter(gpu);
        this.loadAsset = loadAsset ?? (_ => null);
    }

    /// <summary>The last frame's stats.</summary>
    public FrameStats? LastStats { get; private set; }

    /// <summary>Assets a frame asked for that the host does not have (so their fallbacks were drawn).</summary>
    public IEnumerable<Guid> MissingAssets => assets.Where(static a => a.Value is null).Select(static a => a.Key);

    /// <summary>Start a frame for a view to fill.</summary>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    /// <param name="dt">Real seconds since the last frame.</param>
    /// <param name="input">The latest input.</param>
    public ViewFrame Begin(int width, int height, double dt, InputState input) => new(width, height, dt, input, kept);

    /// <summary>Draw a filled frame into a target the caller owns.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="targetView">The target's view.</param>
    /// <param name="format">The target's format (wgpu's number; Rgba8Unorm or Bgra8Unorm).</param>
    /// <returns>The frame's stats.</returns>
    public FrameStats Render(ViewFrame frame, nint targetView, uint format)
    {
        RenderScene rs = ToScene(frame);
        FrameStats stats = scene.RenderTo(rs, targetView, format, frame.Width, frame.Height);
        hud.Draw(frame.Hud, targetView, format, frame.Width, frame.Height);
        Collect(frame);
        LastStats = stats;
        return stats;
    }

    /// <summary>Draw a filled frame offscreen and read it back (screenshots, bars).</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>RGBA bytes, rows from the top.</returns>
    public byte[] RenderToPixels(ViewFrame frame)
    {
        using GpuImage target = GpuKit.Image(gpu, ResourceDesc.Texture(frame.Width, frame.Height, PixelFormat.Rgba8), Native.TextureUsageRenderAttachment | Native.TextureUsageCopySrc);
        Render(frame, target.View, Native.TextureFormatRgba8Unorm);
        return GpuKit.ReadImage(gpu, target.Texture, frame.Width, frame.Height);
    }

    /// <summary>The format number of an RGBA8 target (an editor panel's texture).</summary>
    public static uint Rgba8 => Native.TextureFormatRgba8Unorm;

    /// <summary>How wide a HUD line is at a size, in pixels, with the real font.</summary>
    /// <param name="text">The text.</param>
    /// <param name="size">Cell height.</param>
    public float MeasureText(string text, float size) => hud.Measure(text, size);

    /// <inheritdoc/>
    public void Dispose()
    {
        scene.Dispose();
        hud.Dispose();
    }

    private RenderScene ToScene(ViewFrame f)
    {
        EnvironmentSettings env = f.DayTime is float day && f.Mood != "storm"
            ? EnvironmentSettings.Day(day)
            : EnvironmentSettings.Preset(f.Mood) ?? EnvironmentSettings.Noon;
        if (f.ExposureBoost != 0)
        {
            env = env with { Exposure = env.Exposure * MathF.Pow(2, f.ExposureBoost) };
        }

        var rs = new RenderScene
        {
            Camera = new RenderCamera(f.CameraPosition, f.CameraTarget, f.FovY, 0.3f, f.Far),
            Environment = env,
        };
        foreach (ViewDraw d in f.Draws)
        {
            rs.Draws.Add(new DrawItem(Upload(d.Mesh), Materials(d.Materials), d.World, d.CastsShadow));
        }

        foreach ((Guid id, ViewMesh fallback, Matrix4x4 world, IReadOnlyList<ViewMaterial> mats) in f.AssetDraws)
        {
            if (Asset(id) is MeshData m)
            {
                rs.Draws.Add(new DrawItem(m, [], world));
            }
            else
            {
                rs.Draws.Add(new DrawItem(Upload(fallback), Materials(mats), world));
            }
        }

        foreach (ViewLight l in f.Lights)
        {
            bool spot = l.Direction.LengthSquared() > 0;
            rs.Lights.Add(new RenderLight(spot ? LightKind.Spot : LightKind.Point, l.Position, spot ? Vector3.Normalize(l.Direction) : Vector3.Zero, l.Color, l.Intensity, l.Range,
                l.Cone * 0.7f, l.Cone));
        }

        return rs;
    }

    private MeshData? Asset(Guid id)
    {
        if (!assets.TryGetValue(id, out MeshData? m))
        {
            byte[]? bytes = loadAsset(id);
            try
            {
                m = bytes is null ? null : Gltf.Load(bytes, id.ToString("D"));
            }
            catch (FormatException)
            {
                m = null;
            }

            assets[id] = m;
        }

        return m;
    }

    private MeshData Upload(ViewMesh v)
    {
        if (!uploaded.TryGetValue(v, out MeshData? m))
        {
            m = new MeshData(v.Name, v.Vertices, v.Indices, [.. v.SubMeshes.Select(static s => new SubMesh(s.FirstIndex, s.IndexCount, s.Material))]);
            uploaded[v] = m;
        }

        return m;
    }

    private static MaterialData[] Materials(IReadOnlyList<ViewMaterial> mats) =>
        [.. mats.Select(static m => new MaterialData(m.Color, m.Roughness, m.Metallic, m.Emissive, m.EmissiveStrength))];

    // free the GPU copies of meshes the view no longer keeps and did not draw this frame
    private void Collect(ViewFrame f)
    {
        var live = new HashSet<ViewMesh>(f.Meshes.Values, ReferenceEqualityComparer.Instance);
        foreach (ViewDraw d in f.Draws)
        {
            live.Add(d.Mesh);
        }

        foreach ((_, ViewMesh fb, _, _) in f.AssetDraws)
        {
            live.Add(fb);
        }

        foreach (ViewMesh dead in uploaded.Keys.Where(k => !live.Contains(k)).ToList())
        {
            scene.Forget(uploaded[dead]);
            uploaded.Remove(dead);
        }
    }
}
