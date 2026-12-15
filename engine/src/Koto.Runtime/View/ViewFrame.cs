using System.Numerics;
using Koto.Core.Ecs;

namespace Koto.Runtime.View;

/// <summary>
/// A game's view: run once per drawn frame, after the frame's ticks, by any host with a screen (the editor's Game
/// panel, Game.exe). It reads the world and says what to draw; it never changes the world, so a host without a screen
/// (a server, a bar) simply never runs it and the game plays the same. Unlike a system it may keep state of its own,
/// such as a camera easing toward the craft, because nothing it keeps reaches the sim.
/// </summary>
public interface IGameView
{
    /// <summary>Say what this frame shows.</summary>
    /// <param name="world">The world, after this frame's ticks. Read only.</param>
    /// <param name="frame">Where the frame's camera, draws, lights and HUD go.</param>
    void Draw(World world, ViewFrame frame);
}

/// <summary>A surface's look: a PBR base colour, roughness, metalness and glow.</summary>
/// <param name="Color">Base colour, linear, with alpha.</param>
/// <param name="Roughness">0 mirror to 1 chalk.</param>
/// <param name="Metallic">0 or 1, mostly.</param>
/// <param name="Emissive">Glow colour, linear.</param>
/// <param name="EmissiveStrength">Glow strength.</param>
public readonly record struct ViewMaterial(Vector4 Color, float Roughness = 0.6f, float Metallic = 0f, Vector3 Emissive = default, float EmissiveStrength = 0f)
{
    /// <summary>A plain surface from an sRGB hex colour (<c>#rrggbb</c> or <c>rrggbb</c>).</summary>
    /// <param name="hex">The colour.</param>
    /// <param name="roughness">Roughness.</param>
    /// <param name="metallic">Metalness.</param>
    public static ViewMaterial Hex(string hex, float roughness = 0.6f, float metallic = 0f) => new(new Vector4(Srgb(hex), 1), roughness, metallic);

    /// <summary>A glowing surface from an sRGB hex colour.</summary>
    /// <param name="hex">The colour.</param>
    /// <param name="strength">How bright.</param>
    public static ViewMaterial Glow(string hex, float strength = 4f)
    {
        Vector3 c = Srgb(hex);
        return new ViewMaterial(new Vector4(c * 0.2f, 1), 0.5f, 0f, c, strength);
    }

    /// <summary>An sRGB hex colour in linear terms.</summary>
    /// <param name="hex">The colour.</param>
    public static Vector3 Srgb(string hex)
    {
        string h = hex.TrimStart('#');
        float C(int i)
        {
            float v = Convert.ToInt32(h.Substring(i, 2), 16) / 255f;
            return v <= 0.04045f ? v / 12.92f : MathF.Pow((v + 0.055f) / 1.055f, 2.4f);
        }

        return new Vector3(C(0), C(2), C(4));
    }
}

/// <summary>One thing to draw.</summary>
/// <param name="Mesh">The mesh, as registered with <see cref="ViewFrame.Mesh"/> or <see cref="ViewFrame.Asset"/>.</param>
/// <param name="World">Where it is.</param>
/// <param name="Materials">Its materials by sub-mesh, or empty for the mesh's own.</param>
/// <param name="CastsShadow">Whether it casts a shadow.</param>
public sealed record ViewDraw(ViewMesh Mesh, Matrix4x4 World, IReadOnlyList<ViewMaterial> Materials, bool CastsShadow = true);

/// <summary>A local light.</summary>
/// <param name="Position">Where.</param>
/// <param name="Color">Linear colour.</param>
/// <param name="Intensity">Strength.</param>
/// <param name="Range">Reach, metres.</param>
/// <param name="Direction">A spot's aim, or zero for a point light.</param>
/// <param name="Cone">A spot's half angle, radians.</param>
public readonly record struct ViewLight(Vector3 Position, Vector3 Color, float Intensity, float Range, Vector3 Direction = default, float Cone = 0.5f);

/// <summary>
/// One frame of a game's view: the camera, the draws, local lights, the mood and the HUD. A view fills it; the host
/// turns it into pixels with the renderer. Meshes are registered by key and kept between frames, so a model built
/// once is uploaded once.
/// </summary>
public sealed class ViewFrame
{
    private readonly Dictionary<string, ViewMesh> meshes;

    /// <summary>A frame.</summary>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    /// <param name="dt">Real seconds since the last frame.</param>
    /// <param name="input">The latest input (for the camera's look stick).</param>
    /// <param name="meshes">The meshes kept from earlier frames, by key.</param>
    public ViewFrame(int width, int height, double dt, Input.InputState input, Dictionary<string, ViewMesh>? meshes = null)
    {
        Width = width;
        Height = height;
        Dt = dt;
        Input = input;
        this.meshes = meshes ?? new Dictionary<string, ViewMesh>(StringComparer.Ordinal);
        Hud = new Hud(width, height);
    }

    /// <summary>Pixels.</summary>
    public int Width { get; }

    /// <summary>Pixels.</summary>
    public int Height { get; }

    /// <summary>Real seconds since the last frame.</summary>
    public double Dt { get; }

    /// <summary>The latest input.</summary>
    public Input.InputState Input { get; }

    /// <summary>
    /// How far real time is past the newest 120 Hz sim tick, as a fraction of a tick (0 to 1). A view draws moving
    /// things that far ahead, so the fixed step looks smooth at any frame rate.
    /// </summary>
    public double Alpha { get; set; }

    /// <summary>Where the camera is.</summary>
    public Vector3 CameraPosition { get; set; } = new(8, 6, 8);

    /// <summary>What the camera looks at.</summary>
    public Vector3 CameraTarget { get; set; }

    /// <summary>Vertical field of view, radians.</summary>
    public float FovY { get; set; } = 1.0f;

    /// <summary>The far plane, metres.</summary>
    public float Far { get; set; } = 1500f;

    /// <summary>The mood: noon, dusk, storm or night (the renderer's presets).</summary>
    public string Mood { get; set; } = "noon";

    /// <summary>
    /// The time of day, when the game runs one: 0 noon, 0.55 dusk, 1 night (the sky, sun, fog and light follow). When
    /// set it wins over <see cref="Mood"/>, except a storm, which keeps its own sky.
    /// </summary>
    public float? DayTime { get; set; }

    /// <summary>Extra exposure, in stops, on top of the mood's.</summary>
    public float ExposureBoost { get; set; }

    /// <summary>The draws.</summary>
    public List<ViewDraw> Draws { get; } = [];

    /// <summary>Local lights.</summary>
    public List<ViewLight> Lights { get; } = [];

    /// <summary>The HUD, in pixels over the frame.</summary>
    public Hud Hud { get; }

    /// <summary>Asset references a view asked for, by GUID: the host loads them and draws the fallback until then.</summary>
    public List<(Guid Asset, ViewMesh Fallback, Matrix4x4 World, IReadOnlyList<ViewMaterial> Materials)> AssetDraws { get; } = [];

    /// <summary>The meshes kept between frames, by key.</summary>
    public IReadOnlyDictionary<string, ViewMesh> Meshes => meshes;

    /// <summary>A mesh by key, built the first time it is asked for and kept.</summary>
    /// <param name="key">Its key.</param>
    /// <param name="build">Builds it.</param>
    public ViewMesh Mesh(string key, Func<ViewMesh> build)
    {
        if (!meshes.TryGetValue(key, out ViewMesh? m))
        {
            m = build();
            meshes[key] = m;
        }

        return m;
    }

    /// <summary>Replace a kept mesh (a land that changed shape).</summary>
    /// <param name="key">Its key.</param>
    /// <param name="mesh">The new mesh.</param>
    public void Replace(string key, ViewMesh mesh) => meshes[key] = mesh;

    /// <summary>Draw a mesh.</summary>
    /// <param name="mesh">The mesh.</param>
    /// <param name="world">Where.</param>
    /// <param name="materials">Its materials by sub-mesh.</param>
    public void Draw(ViewMesh mesh, Matrix4x4 world, params IReadOnlyList<ViewMaterial> materials) => Draws.Add(new ViewDraw(mesh, world, materials));

    /// <summary>Draw a mesh that casts no shadow.</summary>
    /// <param name="mesh">The mesh.</param>
    /// <param name="world">Where.</param>
    /// <param name="materials">Its materials by sub-mesh.</param>
    public void DrawUnshadowed(ViewMesh mesh, Matrix4x4 world, params IReadOnlyList<ViewMaterial> materials) => Draws.Add(new ViewDraw(mesh, world, materials, false));

    /// <summary>
    /// Draw a content asset (a glTF model) by GUID, or the fallback while it loads or when it is missing, such as canon
    /// content when the private <c>canon/</c> folder is not there. Public code names canon by GUID only.
    /// </summary>
    /// <param name="asset">The asset's GUID.</param>
    /// <param name="fallback">What to draw without it.</param>
    /// <param name="world">Where.</param>
    /// <param name="fallbackMaterials">The fallback's materials (the asset uses its own).</param>
    public void Asset(Guid asset, ViewMesh fallback, Matrix4x4 world, params IReadOnlyList<ViewMaterial> fallbackMaterials) => AssetDraws.Add((asset, fallback, world, fallbackMaterials));
}

/// <summary>How a HUD text lines up on its point.</summary>
public enum HudAlign
{
    /// <summary>The point is the text's left.</summary>
    Left,

    /// <summary>The point is the text's middle.</summary>
    Center,

    /// <summary>The point is the text's right.</summary>
    Right,
}

/// <summary>One HUD item: a filled rectangle, or a line of text.</summary>
/// <param name="X">Left (or the text's anchor), pixels.</param>
/// <param name="Y">Top, pixels.</param>
/// <param name="W">Width, pixels (rectangles).</param>
/// <param name="H">Height, pixels (rectangles), or the text's cell height.</param>
/// <param name="Color">sRGB colour with alpha.</param>
/// <param name="Text">The text, or null for a rectangle.</param>
/// <param name="Align">The text's alignment.</param>
public readonly record struct HudItem(float X, float Y, float W, float H, Vector4 Color, string? Text = null, HudAlign Align = HudAlign.Left);

/// <summary>
/// The HUD: rectangles and text over the frame, in pixels from the top left, drawn in order with alpha. Text uses the
/// engine's built-in pixel font (ASCII), sized by its cell height.
/// </summary>
/// <param name="width">The frame's width, pixels.</param>
/// <param name="height">The frame's height, pixels.</param>
public sealed class Hud(int width, int height)
{
    /// <summary>A font cell is this many times as tall as it is wide.</summary>
    public const float Aspect = 1f;

    /// <summary>The items, in drawing order.</summary>
    public List<HudItem> Items { get; } = [];

    /// <summary>The frame's width, pixels.</summary>
    public int Width { get; } = width;

    /// <summary>The frame's height, pixels.</summary>
    public int Height { get; } = height;

    /// <summary>A filled rectangle.</summary>
    /// <param name="x">Left.</param>
    /// <param name="y">Top.</param>
    /// <param name="w">Width.</param>
    /// <param name="h">Height.</param>
    /// <param name="color">sRGB with alpha.</param>
    public void Rect(float x, float y, float w, float h, Vector4 color) => Items.Add(new HudItem(x, y, w, h, color));

    /// <summary>A line of text.</summary>
    /// <param name="x">Its anchor.</param>
    /// <param name="y">Top.</param>
    /// <param name="text">The text (ASCII; other characters show as boxes).</param>
    /// <param name="size">Cell height, pixels.</param>
    /// <param name="color">sRGB with alpha.</param>
    /// <param name="align">How it lines up on x.</param>
    public void Text(float x, float y, string text, float size, Vector4 color, HudAlign align = HudAlign.Left) =>
        Items.Add(new HudItem(x, y, TextWidth(text, size), size, color, text, align));

    /// <summary>How wide a line of text is.</summary>
    /// <param name="text">The text.</param>
    /// <param name="size">Cell height, pixels.</param>
    public static float TextWidth(string text, float size) => text.Length * size / Aspect;

    /// <summary>A bar: a dim track with a filled part.</summary>
    /// <param name="x">Left.</param>
    /// <param name="y">Top.</param>
    /// <param name="w">Width.</param>
    /// <param name="h">Height.</param>
    /// <param name="fill">0 to 1.</param>
    /// <param name="color">The filled part's colour.</param>
    public void Bar(float x, float y, float w, float h, float fill, Vector4 color)
    {
        Rect(x, y, w, h, new Vector4(0, 0, 0, 0.45f));
        Rect(x + 1, y + 1, MathF.Max(0, (w - 2) * System.Math.Clamp(fill, 0, 1)), h - 2, color);
    }
}
