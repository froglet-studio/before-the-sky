using System.Numerics;
using BeforeTheSky.Sim;
using Koto.Runtime.View;

namespace BeforeTheSky.Play;

/// <summary>
/// The game's placeholder models, built from simple solids in code, as the prototype's were. The craft follows the
/// updated vehicle concept (Dec 2026): a dark chassis under painted panels, a roll cage, a rear wing, glowing accent
/// strips, and four big treaded wheels on arms, drawn to each vehicle's sim measures. No canon art here: the pilot's
/// real model comes from the private canon folder by GUID (<see cref="PilotModel"/>), with a plain stand-in when it is
/// not there.
/// </summary>
public static class Models
{
    /// <summary>The pilot's model, an asset in the private canon folder (Froglet Atlas). Public code names it by GUID only.</summary>
    public static readonly Guid PilotModel = new("5b0f6e2a-9c4d-4e71-b8a3-2d7c1f90e6a4");

    /// <summary>Craft material slots.</summary>
    public const int Dark = 0, Paint = 1, Steel = 2, Rubber = 3, Accent = 4, Glass = 5, Tail = 6, Head = 7;

    /// <summary>Each element's colour (Upheaval, Arc, Fold, Still, Omni).</summary>
    public static string ElementHex(char el) => el switch
    {
        'M' => "#e0533d",
        'C' => "#f2c14e",
        'S' => "#5ec8d8",
        'T' => "#b07cf0",
        'O' => "#eef3f8",
        _ => "#c8c8c8",
    };

    /// <summary>A pilot's element.</summary>
    /// <param name="p">The pilot.</param>
    public static char ElementOf(Pilot p) => p switch
    {
        Pilot.Mass => 'M',
        Pilot.Space => 'S',
        Pilot.Time => 'T',
        _ => 'C',
    };

    /// <summary>The craft's materials, painted for a pilot.</summary>
    /// <param name="p">The pilot.</param>
    public static ViewMaterial[] CraftMaterials(Pilot p)
    {
        string paint = p switch
        {
            Pilot.Mass => "#8e2f22",
            Pilot.Space => "#1f6f86",
            Pilot.Time => "#5b3a8c",
            _ => "#b8862a",
        };
        return
        [
            ViewMaterial.Hex("#1c1a1c", 0.45f, 0.6f),
            ViewMaterial.Hex(paint, 0.28f, 0.45f),
            ViewMaterial.Hex("#9a9aa2", 0.3f, 0.9f),
            ViewMaterial.Hex("#121112", 0.92f),
            ViewMaterial.Glow(ElementHex(ElementOf(p)), 3f),
            ViewMaterial.Hex("#101820", 0.05f, 0.2f),
            ViewMaterial.Glow("#ff3a2a", 5f),
            ViewMaterial.Glow("#fff2d8", 6f),
        ];
    }

    /// <summary>
    /// The craft's body, in the sim's craft frame (+z forward, the centre of mass at the origin), sized to its spec.
    /// The concept was drawn on the ground facing -z with wheels of 0.52 m at x ±1.19, z ±1.33; it is mirrored to face
    /// +z and scaled to the spec's wheel track and wheelbase.
    /// </summary>
    /// <param name="spec">The craft's measures.</param>
    public static ViewMesh CraftBody(CraftSpec spec)
    {
        float track = (float)System.Math.Abs(spec.Wheels[0][0]), wheelbase = (float)System.Math.Abs(spec.Wheels[0][2]);
        float sx = track / 1.19f, sz = wheelbase / 1.33f, sy = (float)spec.Radius / 0.52f;
        float wy = (float)(spec.Wheels[0][1] - (spec.Rest * 0.7));
        Vector3 P(float x, float y, float z) => new(x * sx, ((y - 0.52f) * sy) + wy, -z * sz);
        Matrix4x4 At(float x, float y, float z, float rx = 0, float ry = 0, float rz = 0) =>
            Matrix4x4.CreateFromYawPitchRoll(-ry, -rx, rz) * Matrix4x4.CreateTranslation(P(x, y, z));
        Vector3 S(float x, float y, float z) => new(x * sx, y * sy, z * sz);
        var b = new MeshBuilder($"craft-{spec.Kind}");
        b.Box(Dark, S(1.7f, 0.45f, 3.6f), At(0, 0.85f, 0));
        b.Box(Paint, S(1.9f, 0.42f, 1.7f), At(0, 1.15f, -0.95f));
        b.Box(Paint, S(1.95f, 0.5f, 1.5f), At(0, 1.2f, 1.15f));

        // an open cockpit tub (the pilot sits in it) and a raked windscreen ahead of it
        b.Box(Paint, S(1.3f, 0.3f, 1.25f), At(0, 1.42f, 0.05f));
        b.Box(Glass, S(1.2f, 0.36f, 0.04f), At(0, 1.66f, -0.55f, 0.45f));
        foreach ((float x, float y, float z) in (ReadOnlySpan<(float, float, float)>)[(-0.97f, 1.18f, -0.95f), (0.97f, 1.18f, -0.95f), (-1.0f, 1.25f, 1.15f), (1.0f, 1.25f, 1.15f)])
        {
            b.Box(Accent, S(0.03f, 0.08f, 1.2f), At(x, y, z));
        }

        // the cage
        void Tube(Vector3 a, Vector3 c, float r = 0.045f) => b.Tube(Steel, P(a.X, a.Y, a.Z), P(c.X, c.Y, c.Z), r * sx, 8, Matrix4x4.Identity);
        Tube(new(-0.6f, 1.5f, 0.7f), new(-0.5f, 2.25f, 0.4f));
        Tube(new(0.6f, 1.5f, 0.7f), new(0.5f, 2.25f, 0.4f));
        Tube(new(-0.6f, 1.5f, -0.6f), new(-0.5f, 2.2f, -0.3f));
        Tube(new(0.6f, 1.5f, -0.6f), new(0.5f, 2.2f, -0.3f));
        Tube(new(-0.5f, 2.25f, 0.4f), new(0.5f, 2.25f, 0.4f));
        Tube(new(-0.5f, 2.2f, -0.3f), new(0.5f, 2.2f, -0.3f));
        Tube(new(-0.5f, 2.25f, 0.4f), new(-0.5f, 2.2f, -0.3f));
        Tube(new(0.5f, 2.25f, 0.4f), new(0.5f, 2.2f, -0.3f));

        // the wing
        Tube(new(-0.6f, 1.45f, 1.7f), new(-0.7f, 2.05f, 1.95f), 0.04f);
        Tube(new(0.6f, 1.45f, 1.7f), new(0.7f, 2.05f, 1.95f), 0.04f);
        b.Box(Paint, S(2.3f, 0.07f, 0.55f), At(0, 2.08f, 2.0f, -0.12f));
        b.Box(Dark, S(0.05f, 0.35f, 0.6f), At(-1.15f, 2.0f, 2.0f));
        b.Box(Dark, S(0.05f, 0.35f, 0.6f), At(1.15f, 2.0f, 2.0f));
        b.Box(Accent, S(2.3f, 0.035f, 0.05f), At(0, 2.12f, 2.27f));

        // lights and exhausts
        b.Box(Tail, S(0.38f, 0.12f, 0.06f), At(-0.7f, 1.18f, 1.92f));
        b.Box(Tail, S(0.38f, 0.12f, 0.06f), At(0.7f, 1.18f, 1.92f));
        b.Box(Head, S(0.26f, 0.14f, 0.05f), At(-0.75f, 1.1f, -1.86f));
        b.Box(Head, S(0.26f, 0.14f, 0.05f), At(0.75f, 1.1f, -1.86f));
        b.Box(Dark, S(1.2f, 0.25f, 0.12f), At(0, 0.85f, 1.95f));
        foreach (float x in (ReadOnlySpan<float>)[-0.35f, 0.35f])
        {
            b.Cylinder(Steel, 0.11f * sx, 0.09f * sx, 0.5f * sz, 12, Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(P(x, 0.95f, 1.95f)));
        }

        // wheel arms and shocks, at each mount
        foreach (double[] w in spec.Wheels)
        {
            float x = (float)w[0] / sx, z = -(float)w[2] / sz;
            float side = MathF.Sign(x);
            Tube(new(side * 0.45f, 0.8f, z), new(x * 0.78f, 0.55f, z), 0.05f);
            Tube(new(side * 0.45f, 0.6f, z + 0.2f), new(x * 0.78f, 0.5f, z), 0.04f);
            Tube(new(x * 0.6f, 0.7f, z), new(x * 0.5f, 1.35f, z), 0.035f);
            for (int k = 0; k < 5; k++)
            {
                b.Torus(Steel, 0.09f * sx, 0.018f * sx, 10, 6, Matrix4x4.CreateTranslation(P(x * 0.55f, 0.85f + (k * 0.08f), z)));
            }
        }

        return b.Build();
    }

    /// <summary>A wheel: a treaded tyre, a steel rim and a dark hub, turning about x, centred on the origin.</summary>
    /// <param name="radius">Tyre radius.</param>
    public static ViewMesh Wheel(double radius)
    {
        float r = (float)radius, k = r / 0.52f;
        var b = new MeshBuilder("wheel");
        Matrix4x4 axle = Matrix4x4.CreateRotationZ(MathF.PI / 2);
        b.Cylinder(Rubber, r * 0.98f, r * 0.98f, 0.46f * k, 28, axle);
        for (int i = 0; i < 22; i++)
        {
            float a = i / 22f * MathF.Tau;
            b.Box(Rubber, new Vector3(0.47f, 0.07f, 0.13f) * k, Matrix4x4.CreateRotationX(a) * Matrix4x4.CreateTranslation(0, MathF.Cos(a) * r, MathF.Sin(a) * r));
        }

        b.Cylinder(Steel, 0.3f * k, 0.3f * k, 0.48f * k, 20, axle);
        b.Cylinder(Dark, 0.12f * k, 0.12f * k, 0.5f * k, 12, axle);
        for (int i = 0; i < 5; i++)
        {
            float a = i / 5f * MathF.Tau;
            b.Box(Dark, new Vector3(0.5f, 0.05f, 0.22f) * k, Matrix4x4.CreateRotationX(a) * Matrix4x4.CreateTranslation(0, MathF.Cos(a) * 0.17f * k, MathF.Sin(a) * 0.17f * k));
        }

        return b.Build();
    }

    /// <summary>The boost flame: two glowing cones behind the exhausts, pointing back (-z).</summary>
    /// <param name="spec">The craft's measures.</param>
    public static ViewMesh Flame(CraftSpec spec)
    {
        float sx = (float)System.Math.Abs(spec.Wheels[0][0]) / 1.19f, sz = (float)System.Math.Abs(spec.Wheels[0][2]) / 1.33f, sy = (float)spec.Radius / 0.52f;
        float wy = (float)(spec.Wheels[0][1] - (spec.Rest * 0.7));
        var b = new MeshBuilder("flame");
        foreach (float x in (ReadOnlySpan<float>)[-0.35f, 0.35f])
        {
            var at = new Vector3(x * sx, ((0.95f - 0.52f) * sy) + wy, -2.6f * sz);
            b.Cylinder(0, 0.0f, 0.13f * sx, 1.2f, 12, Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(at));
        }

        return b.Build();
    }

    /// <summary>Where the pilot stands in the craft's frame, and how big (a standing model, its waist in the tub).</summary>
    /// <param name="spec">The craft's measures.</param>
    public static Matrix4x4 PilotSeat(CraftSpec spec)
    {
        float sy = (float)spec.Radius / 0.52f, sz = (float)System.Math.Abs(spec.Wheels[0][2]) / 1.33f;
        float wy = (float)(spec.Wheels[0][1] - (spec.Rest * 0.7));
        float floor = ((1.25f - 0.52f) * sy) + wy;
        return Matrix4x4.CreateScale(0.62f) * Matrix4x4.CreateTranslation(0, floor - 0.35f, -0.1f * sz);
    }

    /// <summary>
    /// The pilot's stand-in: a plain figure (boots, legs, coat, arms, head) about 2 m tall, feet at the origin, facing
    /// +z. It is drawn when the canon model is not there, and is deliberately nobody in particular.
    /// </summary>
    public static ViewMesh PilotStandIn()
    {
        var b = new MeshBuilder("pilot-stand-in");
        foreach (float s in (ReadOnlySpan<float>)[-1, 1])
        {
            b.Box(0, new Vector3(0.2f, 0.25f, 0.32f), Matrix4x4.CreateTranslation(s * 0.14f, 0.12f, 0.04f));
            b.Cylinder(1, 0.09f, 0.11f, 0.75f, 10, Matrix4x4.CreateTranslation(s * 0.14f, 0.62f, 0));
            b.Cylinder(2, 0.07f, 0.09f, 0.62f, 10, Matrix4x4.CreateRotationZ(s * 0.25f) * Matrix4x4.CreateTranslation(s * 0.36f, 1.28f, 0.02f));
        }

        b.Cylinder(2, 0.26f, 0.22f, 0.62f, 14, Matrix4x4.CreateTranslation(0, 1.3f, 0));
        b.Cylinder(1, 0.24f, 0.26f, 0.22f, 14, Matrix4x4.CreateTranslation(0, 0.98f, 0));
        b.Sphere(3, 0.17f, 14, Matrix4x4.CreateScale(1, 1.1f, 1) * Matrix4x4.CreateTranslation(0, 1.8f, 0));
        b.Box(4, new Vector3(0.22f, 0.05f, 0.03f), Matrix4x4.CreateTranslation(0, 1.82f, 0.16f));
        return b.Build();
    }

    /// <summary>The stand-in's materials: boots, trousers, coat, head, visor.</summary>
    public static ViewMaterial[] PilotStandInMaterials() =>
    [
        ViewMaterial.Hex("#2a2420", 0.7f),
        ViewMaterial.Hex("#3a3d44", 0.8f),
        ViewMaterial.Hex("#6b6f78", 0.7f),
        ViewMaterial.Hex("#8a8f98", 0.5f),
        ViewMaterial.Glow("#9fe8ff", 2f),
    ];

    /// <summary>A foe's glow colour, by type (the prototype's palette).</summary>
    /// <param name="t">The type.</param>
    public static string FoeGlow(FoeType t) => t switch
    {
        FoeType.Melee => "#ff7a24",
        FoeType.Ranged => "#ff3ddc",
        FoeType.Heavy => "#ff2a3a",
        FoeType.Nest => "#c8ff3a",
        FoeType.Charger => "#7dff6a",
        FoeType.Armoured => "#ff9a3a",
        FoeType.BossStomp => "#ffd23a",
        FoeType.BossFlyer => "#7af0ff",
        FoeType.BossSerpent => "#b6ff5a",
        FoeType.Lead => "#ff4a6a",
        FoeType.Burrow => "#c9a27a",
        FoeType.Rig => "#ff3a2a",
        FoeType.HeavyRig => "#ffb020",
        FoeType.BossRig => "#ff5a1a",
        _ => "#ff7a24",
    };

    /// <summary>A foe's materials: shell, eyes, veins.</summary>
    /// <param name="t">The type.</param>
    /// <param name="hurt">0 to 1: a flash when hit.</param>
    public static ViewMaterial[] FoeMaterials(FoeType t, float hurt = 0)
    {
        string glow = FoeGlow(t);
        Vector3 c = ViewMaterial.Srgb(glow);
        return
        [
            new ViewMaterial(new Vector4(Vector3.Lerp(ViewMaterial.Srgb("#17121e"), Vector3.One, hurt * 0.6f), 1), 0.38f, 0.35f),
            ViewMaterial.Glow(glow, 3f),
            new ViewMaterial(new Vector4(ViewMaterial.Srgb("#2a1020"), 1), 0.5f, 0, c, 1.1f + (hurt * 3)),
        ];
    }

    /// <summary>A foe, a metre in radius (scaled by its sim radius when drawn), facing +z, feet at the origin.</summary>
    /// <param name="t">The type.</param>
    public static ViewMesh Foe(FoeType t)
    {
        var b = new MeshBuilder($"foe-{t}");
        const int shell = 0, glow = 1, vein = 2;
        switch (t)
        {
            case FoeType.Rig or FoeType.HeavyRig or FoeType.BossRig:
                // a rig: a low armoured chassis on big wheels, a gun on the roof, red lamps; the heavy ones push a plough
                b.Box(shell, new Vector3(1.5f, 0.6f, 2.2f), Matrix4x4.CreateTranslation(0, 0.75f, 0));
                b.Box(vein, new Vector3(1.1f, 0.4f, 1.0f), Matrix4x4.CreateTranslation(0, 1.25f, -0.2f));
                b.Cylinder(shell, 0.08f, 0.08f, 1.0f, 8, Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 1.5f, 0.5f));
                foreach ((float x, float z) in (ReadOnlySpan<(float, float)>)[(-0.85f, 0.75f), (0.85f, 0.75f), (-0.85f, -0.75f), (0.85f, -0.75f)])
                {
                    b.Cylinder(shell, 0.45f, 0.45f, 0.35f, 16, Matrix4x4.CreateRotationZ(MathF.PI / 2) * Matrix4x4.CreateTranslation(x, 0.45f, z));
                }

                b.Box(glow, new Vector3(0.2f, 0.1f, 0.05f), Matrix4x4.CreateTranslation(-0.5f, 0.9f, 1.12f));
                b.Box(glow, new Vector3(0.2f, 0.1f, 0.05f), Matrix4x4.CreateTranslation(0.5f, 0.9f, 1.12f));
                if (t != FoeType.Rig)
                {
                    b.Box(vein, new Vector3(2.2f, 0.9f, 0.15f), Matrix4x4.CreateRotationX(-0.4f) * Matrix4x4.CreateTranslation(0, 0.6f, 1.35f));
                }

                break;
            case FoeType.Nest:
                b.Sphere(shell, 1f, 16, Matrix4x4.CreateScale(1, 0.6f, 1));
                for (int i = 0; i < 6; i++)
                {
                    float a = i / 6f * MathF.Tau;
                    b.Sphere(vein, 0.28f, 10, Matrix4x4.CreateTranslation(MathF.Sin(a) * 0.7f, 0.35f, MathF.Cos(a) * 0.7f));
                }

                b.Cylinder(glow, 0.05f, 0.2f, 1.2f, 8, Matrix4x4.CreateTranslation(0, 0.9f, 0));
                break;
            case FoeType.BossFlyer:
                // a crown that hangs in the air: a turning ring of blades around a bright core
                b.Torus(shell, 1.0f, 0.12f, 32, 8, Matrix4x4.CreateTranslation(0, 1.2f, 0));
                for (int i = 0; i < 8; i++)
                {
                    float a = i / 8f * MathF.Tau;
                    b.Cylinder(vein, 0.12f, 0, 0.7f, 6, Matrix4x4.CreateTranslation(MathF.Sin(a), 1.55f, MathF.Cos(a)));
                }

                b.Sphere(glow, 0.38f, 16, Matrix4x4.CreateTranslation(0, 1.2f, 0));
                break;
            case FoeType.BossSerpent:
                // a coil: a heaped body of rings and a head reared up
                for (int i = 0; i < 9; i++)
                {
                    float a = i * 0.7f, r = 0.75f - (i * 0.04f);
                    b.Sphere(shell, 0.42f - (i * 0.02f), 12, Matrix4x4.CreateTranslation(MathF.Sin(a) * r, 0.35f + (i * 0.12f), MathF.Cos(a) * r));
                    b.Torus(vein, 0.3f, 0.04f, 12, 4, Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(MathF.Sin(a) * r, 0.35f + (i * 0.12f), MathF.Cos(a) * r));
                }

                b.Sphere(shell, 0.45f, 14, Matrix4x4.CreateScale(0.9f, 0.7f, 1.3f) * Matrix4x4.CreateTranslation(0, 1.6f, 0.4f));
                b.Sphere(glow, 0.08f, 8, Matrix4x4.CreateTranslation(-0.2f, 1.7f, 0.9f));
                b.Sphere(glow, 0.08f, 8, Matrix4x4.CreateTranslation(0.2f, 1.7f, 0.9f));
                break;
            default:
                // a crawler: a low armoured body on six legs, spines on its back, eyes and jaws in front
                float bulk = t is FoeType.Heavy or FoeType.Armoured or FoeType.BossStomp ? 1.15f : 1f;
                b.Sphere(shell, 1f, 18, Matrix4x4.CreateScale(1.0f * bulk, 0.55f * bulk, 1.35f) * Matrix4x4.CreateTranslation(0, 0.8f, 0));
                b.Cylinder(vein, 0.45f, 0, 0.9f, 5, Matrix4x4.CreateRotationX(-0.6f) * Matrix4x4.CreateTranslation(0, 1.3f, -0.2f));
                b.Cylinder(vein, 0.3f, 0, 0.6f, 5, Matrix4x4.CreateRotationX(-0.8f) * Matrix4x4.CreateTranslation(0, 1.1f, -0.8f));
                foreach (float s in (ReadOnlySpan<float>)[-1, 1])
                {
                    b.Cylinder(shell, 0.16f, 0, 0.9f, 5, Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateRotationY(s * 0.35f) * Matrix4x4.CreateTranslation(s * 0.35f, 0.7f, 1.5f));
                    for (int k = 0; k < 3; k++)
                    {
                        float z = 0.6f - (k * 0.6f);
                        b.Tube(shell, new Vector3(s * 0.7f, 0.8f, z), new Vector3(s * 1.25f, 1.05f, z + 0.1f), 0.06f, 5, Matrix4x4.Identity);
                        b.Tube(shell, new Vector3(s * 1.25f, 1.05f, z + 0.1f), new Vector3(s * 1.55f, 0.0f, z + 0.2f), 0.045f, 5, Matrix4x4.Identity);
                    }
                }

                for (int i = 0; i < 4; i++)
                {
                    float x = (i - 1.5f) * 0.22f;
                    b.Sphere(glow, 0.09f, 8, Matrix4x4.CreateTranslation(x, 1.05f, 1.15f));
                }

                if (t is FoeType.Ranged)
                {
                    // the stinger's tail, arched over its back
                    b.Tube(vein, new Vector3(0, 1.0f, -1.2f), new Vector3(0, 1.9f, -1.0f), 0.1f, 6, Matrix4x4.Identity);
                    b.Tube(vein, new Vector3(0, 1.9f, -1.0f), new Vector3(0, 2.3f, -0.2f), 0.08f, 6, Matrix4x4.Identity);
                    b.Sphere(glow, 0.16f, 8, Matrix4x4.CreateTranslation(0, 2.3f, -0.1f));
                }
                else if (t is FoeType.Heavy or FoeType.Armoured or FoeType.BossStomp)
                {
                    foreach (float s in (ReadOnlySpan<float>)[-1, 1])
                    {
                        b.Cylinder(shell, 0.2f, 0, 1.0f, 6, Matrix4x4.CreateRotationZ(-s * 0.9f) * Matrix4x4.CreateTranslation(s * 0.75f, 1.35f, 0.9f));
                    }

                    b.Box(vein, new Vector3(1.6f, 0.12f, 1.4f), Matrix4x4.CreateRotationX(0.15f) * Matrix4x4.CreateTranslation(0, 1.33f, 0));
                }

                break;
        }

        return b.Build();
    }

    /// <summary>A signal post: a stone foot, a pillar and a crystal that hangs above it.</summary>
    public static ViewMesh PostBody()
    {
        var b = new MeshBuilder("post");
        b.Cylinder(0, 1.4f, 1.1f, 1.0f, 8, Matrix4x4.CreateTranslation(0, 0.5f, 0));
        b.Cylinder(0, 0.45f, 0.3f, 8.0f, 6, Matrix4x4.CreateTranslation(0, 5f, 0));
        b.Torus(1, 0.7f, 0.08f, 20, 6, Matrix4x4.CreateTranslation(0, 8.6f, 0));
        return b.Build();
    }

    /// <summary>The post's crystal (turned in the view).</summary>
    public static ViewMesh Crystal()
    {
        var b = new MeshBuilder("crystal");
        b.Cylinder(0, 0.7f, 0, 1.4f, 6, Matrix4x4.CreateTranslation(0, 0.7f, 0));
        b.Cylinder(0, 0, 0.7f, 1.0f, 6, Matrix4x4.CreateTranslation(0, -0.5f, 0));
        return b.Build();
    }

    /// <summary>A salvage cache: a banded crate.</summary>
    public static ViewMesh Cache()
    {
        var b = new MeshBuilder("cache");
        b.Box(0, new Vector3(1.4f, 1.0f, 1.0f), Matrix4x4.CreateTranslation(0, 0.5f, 0));
        b.Box(1, new Vector3(1.45f, 0.12f, 1.05f), Matrix4x4.CreateTranslation(0, 0.7f, 0));
        return b.Build();
    }

    /// <summary>
    /// A workshop: a low stone platform, four pillars under a lintel ring, and its element's sigil turning above an
    /// anvil block. Slots: stone, glow, base.
    /// </summary>
    public static ViewMesh Workshop()
    {
        var b = new MeshBuilder("workshop");
        b.Cylinder(2, 5.2f, 5.6f, 0.6f, 10, Matrix4x4.CreateTranslation(0, 0.3f, 0));
        for (int i = 0; i < 4; i++)
        {
            float a = (i / 4f * MathF.Tau) + (MathF.PI / 4);
            b.Box(0, new Vector3(0.7f, 4.2f, 0.7f), Matrix4x4.CreateTranslation(MathF.Sin(a) * 3.6f, 2.7f, MathF.Cos(a) * 3.6f));
        }

        b.Torus(0, 3.6f, 0.3f, 24, 6, Matrix4x4.CreateTranslation(0, 4.9f, 0));
        b.Box(0, new Vector3(1.4f, 0.9f, 0.9f), Matrix4x4.CreateTranslation(0, 1.05f, 0));
        b.Torus(1, 0.9f, 0.1f, 24, 6, Matrix4x4.CreateRotationX(MathF.PI / 2) * Matrix4x4.CreateTranslation(0, 3.0f, 0));
        b.Sphere(1, 0.35f, 12, Matrix4x4.CreateTranslation(0, 3.0f, 0));
        return b.Build();
    }

    /// <summary>A unit ring on the ground (scaled by its radius when drawn), solid or dashed.</summary>
    /// <param name="dashed">Dashed (a mark still being aimed).</param>
    public static ViewMesh GroundRing(bool dashed) => new MeshBuilder(dashed ? "ring-dashed" : "ring").Ring(0, 0.94f, 1f, 96, Matrix4x4.Identity, dashed ? 16 : 0).Build();

    /// <summary>A unit disc on the ground (a mark's fill).</summary>
    public static ViewMesh Disc() => new MeshBuilder("disc").Ring(0, 0f, 1f, 64, Matrix4x4.Identity).Build();

    /// <summary>A glowing ball (shells, pods, sparks).</summary>
    public static ViewMesh Ball() => new MeshBuilder("ball").Sphere(0, 1f, 12, Matrix4x4.Identity).Build();

    /// <summary>A crystal spire (the land's).</summary>
    public static ViewMesh Spire()
    {
        var b = new MeshBuilder("spire");
        b.Cylinder(0, 1.2f, 0, 7f, 6, Matrix4x4.CreateTranslation(0, 3.5f, 0));
        b.Cylinder(0, 0.6f, 0, 4f, 6, Matrix4x4.CreateRotationZ(0.3f) * Matrix4x4.CreateTranslation(1.0f, 2f, 0.3f));
        b.Cylinder(0, 0.5f, 0, 3f, 6, Matrix4x4.CreateRotationZ(-0.35f) * Matrix4x4.CreateTranslation(-0.9f, 1.5f, -0.4f));
        return b.Build();
    }

    /// <summary>A sky ring the craft flies through: upright, facing +z.</summary>
    public static ViewMesh SkyRing() => new MeshBuilder("sky-ring").Torus(0, 4f, 0.25f, 40, 8, Matrix4x4.CreateRotationX(MathF.PI / 2)).Build();

    /// <summary>The land as a mesh: every vertex of the height field, with three surfaces (shore, grass, rock) by height and slope.</summary>
    /// <param name="land">The land.</param>
    public static ViewMesh Land(Land land)
    {
        const int n = Sim.Land.N;
        float cell = (float)Sim.Land.Cell;
        float[] h = land.Hts;
        float water = (float)land.Water;
        var v = new float[n * n * 8];
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
            {
                int k = (j * n) + i;
                float hl = h[(j * n) + System.Math.Max(i - 1, 0)], hr = h[(j * n) + System.Math.Min(i + 1, n - 1)];
                float hd = h[(System.Math.Max(j - 1, 0) * n) + i], hu = h[(System.Math.Min(j + 1, n - 1) * n) + i];
                var nrm = Vector3.Normalize(new Vector3(hl - hr, 2 * cell, hd - hu));
                int o = k * 8;
                v[o] = i * cell;
                v[o + 1] = h[k];
                v[o + 2] = j * cell;
                v[o + 3] = nrm.X;
                v[o + 4] = nrm.Y;
                v[o + 5] = nrm.Z;
                v[o + 6] = i / 8f;
                v[o + 7] = j / 8f;
            }
        }

        var slots = new List<uint>[3];
        for (int s = 0; s < 3; s++)
        {
            slots[s] = [];
        }

        for (int j = 0; j < n - 1; j++)
        {
            for (int i = 0; i < n - 1; i++)
            {
                uint a = (uint)((j * n) + i), b = a + 1, c = a + n, d = c + 1;
                float hm = (h[a] + h[b] + h[c] + h[d]) / 4;
                float steep = MathF.Max(MathF.Abs(h[a] - h[d]), MathF.Abs(h[b] - h[c])) / cell;
                int slot = hm < water + 1.2f ? 0 : steep > 0.55f || hm > 34 ? 2 : 1;
                slots[slot].AddRange([a, c, b, b, c, d]);
            }
        }

        var builder = new MeshBuilder("land");
        for (int s = 0; s < 3; s++)
        {
            builder.Raw(s, v, [.. slots[s]]);
        }

        return builder.Build();
    }

    /// <summary>The land's surfaces: shore, grass, rock.</summary>
    public static ViewMaterial[] LandMaterials() =>
    [
        ViewMaterial.Hex("#a08a62", 0.9f),
        ViewMaterial.Hex("#5f6b3c", 0.85f),
        ViewMaterial.Hex("#6e5f52", 0.8f),
    ];
}
