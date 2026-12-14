using System.Numerics;
using Koto.Render.Assets;

namespace Koto.Render.Frame;

/// <summary>What a camera sees from: right handed, Y up, looking down its -Z.</summary>
/// <param name="Position">Metres.</param>
/// <param name="Target">The point it looks at.</param>
/// <param name="FovY">Vertical field of view, radians.</param>
/// <param name="Near">Near plane, metres.</param>
/// <param name="Far">Far plane, metres.</param>
public sealed record RenderCamera(Vector3 Position, Vector3 Target, float FovY = 1.0f, float Near = 0.1f, float Far = 500f)
{
    /// <summary>World to view.</summary>
    public Matrix4x4 View => Matrix4x4.CreateLookAt(Position, Target, Up);

    /// <summary>Straight up, unless the camera looks straight up or down.</summary>
    public Vector3 Up => System.Math.Abs(Vector3.Normalize(Target - Position).Y) > 0.999f ? Vector3.UnitZ : Vector3.UnitY;

    /// <summary>View to clip space (depth 0 at near, 1 at far, as wgpu wants).</summary>
    /// <param name="aspect">Width over height.</param>
    public Matrix4x4 Projection(float aspect) => Matrix4x4.CreatePerspectiveFieldOfView(FovY, aspect, Near, Far);
}

/// <summary>How a local light spreads.</summary>
public enum LightKind
{
    /// <summary>Every way from a point.</summary>
    Point,

    /// <summary>A cone from a point.</summary>
    Spot,
}

/// <summary>A local light. It reaches no further than its range, so the cluster lists can be exact.</summary>
/// <param name="Kind">Point or spot.</param>
/// <param name="Position">World position.</param>
/// <param name="Direction">Where a spot points (unit).</param>
/// <param name="Color">Linear RGB.</param>
/// <param name="Intensity">Multiplies the colour.</param>
/// <param name="Range">Metres; the light is zero beyond.</param>
/// <param name="InnerAngle">Spot: full strength inside this half-angle, radians.</param>
/// <param name="OuterAngle">Spot: zero outside this half-angle, radians.</param>
public sealed record RenderLight(LightKind Kind, Vector3 Position, Vector3 Direction, Vector3 Color, float Intensity, float Range, float InnerAngle = 0.4f, float OuterAngle = 0.6f);

/// <summary>One mesh drawn with one material.</summary>
/// <param name="Mesh">The mesh.</param>
/// <param name="Materials">A material per submesh (the last one repeats when there are fewer).</param>
/// <param name="World">Object to world.</param>
/// <param name="CastsShadow">Whether it goes into the shadow maps.</param>
public sealed record DrawItem(MeshData Mesh, IReadOnlyList<MaterialData> Materials, Matrix4x4 World, bool CastsShadow = true);

/// <summary>The sky, sun, ambient, fog and exposure of a scene: one mood.</summary>
public sealed record EnvironmentSettings
{
    /// <summary>Points toward the sun (or moon), unit.</summary>
    public Vector3 SunDirection { get; init; } = Vector3.Normalize(new Vector3(0.4f, 0.8f, 0.3f));

    /// <summary>Sun colour times its strength, linear.</summary>
    public Vector3 SunColor { get; init; } = new(7.0f, 6.7f, 6.2f);

    /// <summary>Sky colour straight up.</summary>
    public Vector3 Zenith { get; init; } = new(0.16f, 0.32f, 0.75f);

    /// <summary>Sky colour at the horizon.</summary>
    public Vector3 Horizon { get; init; } = new(0.62f, 0.72f, 0.88f);

    /// <summary>Colour below the horizon (light bounced off the land).</summary>
    public Vector3 Ground { get; init; } = new(0.22f, 0.2f, 0.18f);

    /// <summary>How much the sky brightens toward the sun (forward scattering).</summary>
    public float SunGlow { get; init; } = 0.12f;

    /// <summary>Fog colour, linear.</summary>
    public Vector3 FogColor { get; init; } = new(0.55f, 0.63f, 0.75f);

    /// <summary>Fog per metre at height 0.</summary>
    public float FogDensity { get; init; } = 0.002f;

    /// <summary>How fast fog thins with height, per metre.</summary>
    public float FogHeightFalloff { get; init; } = 0.08f;

    /// <summary>Scales the sky's ambient light on surfaces.</summary>
    public float Ambient { get; init; } = 1.0f;

    /// <summary>Multiplies the scene before tonemapping.</summary>
    public float Exposure { get; init; } = 0.6f;

    /// <summary>How much bloom is mixed in (0 turns the bloom passes off).</summary>
    public float Bloom { get; init; } = 0.04f;

    /// <summary>The noon mood.</summary>
    public static EnvironmentSettings Noon { get; } = new();

    /// <summary>A low warm sun.</summary>
    public static EnvironmentSettings Dusk { get; } = new()
    {
        SunDirection = Vector3.Normalize(new Vector3(0.85f, 0.14f, -0.3f)),
        SunColor = new Vector3(3.2f, 1.75f, 0.9f),
        Zenith = new Vector3(0.09f, 0.13f, 0.32f),
        Horizon = new Vector3(0.95f, 0.55f, 0.33f),
        Ground = new Vector3(0.2f, 0.14f, 0.1f),
        SunGlow = 0.35f,
        FogColor = new Vector3(0.85f, 0.5f, 0.32f),
        FogDensity = 0.004f,
    };

    /// <summary>A dim, heavy sky with thick fog.</summary>
    public static EnvironmentSettings Storm { get; } = new()
    {
        SunDirection = Vector3.Normalize(new Vector3(-0.3f, 0.45f, 0.5f)),
        SunColor = new Vector3(0.9f, 0.92f, 0.85f),
        Zenith = new Vector3(0.1f, 0.12f, 0.14f),
        Horizon = new Vector3(0.28f, 0.32f, 0.32f),
        Ground = new Vector3(0.08f, 0.09f, 0.08f),
        SunGlow = 0.05f,
        FogColor = new Vector3(0.26f, 0.29f, 0.29f),
        FogDensity = 0.018f,
        FogHeightFalloff = 0.05f,
        Exposure = 1.6f,
        Bloom = 0.06f,
    };

    /// <summary>Moonlight.</summary>
    public static EnvironmentSettings Night { get; } = new()
    {
        SunDirection = Vector3.Normalize(new Vector3(-0.35f, 0.6f, -0.2f)),
        SunColor = new Vector3(0.16f, 0.2f, 0.32f),
        Zenith = new Vector3(0.004f, 0.007f, 0.02f),
        Horizon = new Vector3(0.015f, 0.022f, 0.045f),
        Ground = new Vector3(0.005f, 0.005f, 0.006f),
        SunGlow = 0.02f,
        FogColor = new Vector3(0.014f, 0.02f, 0.04f),
        FogDensity = 0.006f,
        Exposure = 2.0f,
        Bloom = 0.08f,
    };

    /// <summary>Between two moods (a day passing): every setting eased from one to the other.</summary>
    /// <param name="a">At 0.</param>
    /// <param name="b">At 1.</param>
    /// <param name="t">0 to 1.</param>
    public static EnvironmentSettings Lerp(EnvironmentSettings a, EnvironmentSettings b, float t)
    {
        t = System.Math.Clamp(t, 0, 1);
        static float F(float x, float y, float k) => x + ((y - x) * k);
        Vector3 sun = Vector3.Lerp(a.SunDirection, b.SunDirection, t);
        return new EnvironmentSettings
        {
            SunDirection = sun.LengthSquared() > 1e-6f ? Vector3.Normalize(sun) : b.SunDirection,
            SunColor = Vector3.Lerp(a.SunColor, b.SunColor, t),
            Zenith = Vector3.Lerp(a.Zenith, b.Zenith, t),
            Horizon = Vector3.Lerp(a.Horizon, b.Horizon, t),
            Ground = Vector3.Lerp(a.Ground, b.Ground, t),
            SunGlow = F(a.SunGlow, b.SunGlow, t),
            FogColor = Vector3.Lerp(a.FogColor, b.FogColor, t),
            FogDensity = F(a.FogDensity, b.FogDensity, t),
            FogHeightFalloff = F(a.FogHeightFalloff, b.FogHeightFalloff, t),
            Ambient = F(a.Ambient, b.Ambient, t),
            Exposure = F(a.Exposure, b.Exposure, t),
            Bloom = F(a.Bloom, b.Bloom, t),
        };
    }

    /// <summary>The sky over a day: noon at 0, dusk at 0.55, night from 1.</summary>
    /// <param name="day">0 to 1.</param>
    public static EnvironmentSettings Day(float day) => day < 0.55f ? Lerp(Noon, Dusk, day / 0.55f) : Lerp(Dusk, Night, (day - 0.55f) / 0.45f);

    /// <summary>A mood by name: noon, dusk, storm or night.</summary>
    /// <param name="name">The name.</param>
    public static EnvironmentSettings? Preset(string name) => name.ToLowerInvariant() switch
    {
        "noon" => Noon,
        "dusk" => Dusk,
        "storm" => Storm,
        "night" => Night,
        _ => null,
    };
}

/// <summary>Everything one frame draws: a camera, meshes, local lights and the environment.</summary>
public sealed class RenderScene
{
    /// <summary>The camera.</summary>
    public RenderCamera Camera { get; set; } = new(new Vector3(8, 6, 8), Vector3.Zero);

    /// <summary>What is drawn.</summary>
    public List<DrawItem> Draws { get; } = [];

    /// <summary>Point and spot lights (up to <see cref="Lighting.ClusterGrid.MaxLights"/>).</summary>
    public List<RenderLight> Lights { get; } = [];

    /// <summary>Sky, sun, fog and exposure.</summary>
    public EnvironmentSettings Environment { get; set; } = EnvironmentSettings.Noon;

    /// <summary>The world-space box around every draw, for fitting the shadow cascades.</summary>
    public (Vector3 Min, Vector3 Max) Bounds()
    {
        if (Draws.Count == 0)
        {
            return (-Vector3.One, Vector3.One);
        }

        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (DrawItem d in Draws)
        {
            (Vector3 bmin, Vector3 bmax) = d.Mesh.Bounds;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? bmin.X : bmax.X, (i & 2) == 0 ? bmin.Y : bmax.Y, (i & 4) == 0 ? bmin.Z : bmax.Z);
                Vector3 w = Vector3.Transform(c, d.World);
                min = Vector3.Min(min, w);
                max = Vector3.Max(max, w);
            }
        }

        return (min, max);
    }
}
