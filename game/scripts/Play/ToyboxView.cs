using System.Numerics;
using BeforeTheSky.Toys;
using Koto.Core.Ecs;
using Koto.Math;
using Koto.Physics;
using Koto.Runtime.View;

namespace BeforeTheSky.Play;

/// <summary>
/// What the player sees of a <see cref="Toybox"/>: the playground, every part in its stuff's look with its role
/// written on it (blades that turn, eyes that light, clamps that glow), joins, wires that pulse with what they carry,
/// lines, wind, sparks where things happen, the shelves, and what each button does right now. It keeps only looks:
/// sparks and blade angles. The sim never sees it.
/// </summary>
public sealed class ToyboxView : IGameView
{
    private static readonly Vector4 Ink = new(0.97f, 0.96f, 0.92f, 1);
    private static readonly Vector4 Dim = new(0.97f, 0.96f, 0.92f, 0.62f);
    private static readonly Vector4 Panel = new(0.07f, 0.06f, 0.1f, 0.74f);
    private static readonly Vector4 Hot = new(1f, 0.78f, 0.32f, 1);

    private readonly List<Spark> sparks = [];
    private readonly Dictionary<string, Vector3> colours = new(StringComparer.Ordinal);
    private long told;
    private double clock;
    private uint dice = 7;
    private float ahead;

    private struct Spark
    {
        public Vector3 At, Go;
        public float Age, Life, Size;
        public string Hex;
        public int Kind;
    }

    /// <inheritdoc/>
    public void Draw(World world, ViewFrame frame)
    {
        Toybox? found = null;
        world.Query((Entity _, ref Toybox t) => found ??= t);
        if (found is not { Live: Hand h })
        {
            frame.Hud.Text(frame.Width / 2f, frame.Height / 2f, "Opening the toybox", 22, Dim, HudAlign.Center);
            return;
        }

        float dt = (float)System.Math.Min(frame.Dt, 0.1);
        clock += dt;
        ahead = (float)(frame.Alpha * h.Pace / 120);
        frame.CameraPosition = V(h.Eye);
        frame.CameraTarget = V(h.Eye + h.Way);
        frame.FovY = 1.0f;
        frame.Far = 600;
        frame.Mood = "noon";
        frame.DayTime = 0f;
        frame.ExposureBoost = 0.05f;
        Matrix4x4 vp = Matrix4x4.CreateLookAt(frame.CameraPosition, frame.CameraTarget, Vector3.UnitY) *
            Matrix4x4.CreatePerspectiveFieldOfView(frame.FovY, frame.Width / (float)System.Math.Max(1, frame.Height), 0.3f, frame.Far);

        Ground(h, frame);
        List<Piece>? looked = h.Aim is { } a && h.Held.Count == 0 ? h.World.Whole(a.Piece) : null;
        foreach (Piece p in h.World.Pieces)
        {
            float lit = h.Held.Contains(p) ? 0.35f : p == h.Aim?.Piece ? 0.45f : looked?.Contains(p) ?? false ? 0.12f : 0;
            Part(frame, p.Spec, Place(p.Body), (float)p.Body.SizeScale, lit, p);
        }

        Links(h, frame);
        Wires(h, frame, looked);
        foreach (Piece p in h.World.Pieces)
        {
            Lamp(h, p, frame);
            Stream(p, frame);
            Aura(h, p, frame);
        }

        Sparks(h, frame, dt * (float)System.Math.Max(h.Pace, 0.05));
        Marks(h, frame, vp);
        Ghost(h, frame);
        if (h.Browsing)
        {
            Shelves(h, frame);
        }
        else
        {
            Distances(h, frame, vp);
            Hud(h, frame, vp);
        }
    }

    // ----- the ground

    private static void Ground(Hand h, ViewFrame f)
    {
        Land land = h.World.W.Land!;
        ViewMesh ground = f.Mesh("toy-ground", () => Terrain(land));
        f.Draw(ground, Matrix4x4.Identity, ViewMaterial.Hex("#7fa653", 0.95f), ViewMaterial.Hex("#749c4a", 0.95f), ViewMaterial.Hex("#a07d53", 0.95f), ViewMaterial.Hex("#e0cf9f", 0.95f), ViewMaterial.Hex("#f1eedd", 0.9f));
        ViewMesh pond = f.Mesh("toy-pond", static () => new MeshBuilder("toy-pond").Cylinder(0, 1, 1, 0.02f, 48, Matrix4x4.Identity).Build());
        f.DrawUnshadowed(pond, Matrix4x4.CreateScale((float)Playground.PondHalfX, 1, (float)Playground.PondHalfZ) * Matrix4x4.CreateTranslation((float)Playground.PondX, (float)Playground.PondLevel, (float)Playground.PondZ), new ViewMaterial(new Vector4(ViewMaterial.Srgb("#3f9fb8"), 1), 0.08f, 0.1f));
        ViewMesh sea = f.Mesh("toy-sea", static () => new MeshBuilder("toy-sea").Box(0, new Vector3(1600, 0.2f, 1600), Matrix4x4.Identity).Build());
        f.DrawUnshadowed(sea, Matrix4x4.CreateTranslation(0, -4, 60), new ViewMaterial(new Vector4(ViewMaterial.Srgb("#4aa7bd"), 1), 0.2f, 0.1f));
    }

    private static ViewMesh Terrain(Land land)
    {
        var slots = new Dictionary<int, (List<float> V, List<uint> I)>();
        int nx = Playground.Wide - 1, nz = Playground.Long - 1;
        for (int iz = 0; iz < nz; iz++)
        {
            for (int ix = 0; ix < nx; ix++)
            {
                double x = Playground.MinX + ix + 0.5, z = Playground.MinZ + iz + 0.5;
                double mid = land.Surface(x + 0.5, z + 0.5);
                double steep = land.Normal(x + 0.5, z + 0.5).Y;
                bool line = x is > -20 and < 19 && z > 9 && ((int)System.Math.Floor(z + 0.5)) % 10 == 0;
                int slot = steep < 0.8 ? 2 : mid < -0.12 ? 3 : line ? 4 : (((int)System.Math.Floor((x + 80) / 5)) + ((int)System.Math.Floor((z + 80) / 5))) % 2 == 0 ? 0 : 1;
                if (!slots.TryGetValue(slot, out (List<float> V, List<uint> I) s))
                {
                    slots[slot] = s = ([], []);
                }

                uint k = (uint)(s.V.Count / 8);
                for (int c = 0; c < 4; c++)
                {
                    double cx = x + (c & 1), cz = z + (c >> 1);
                    Vec3d n = land.Normal(cx, cz);
                    s.V.AddRange([(float)cx, (float)land.Surface(cx, cz), (float)cz, (float)n.X, (float)n.Y, (float)n.Z, c & 1, c >> 1]);
                }

                s.I.AddRange([k, k + 2, k + 1, k + 1, k + 2, k + 3]);
            }
        }

        var b = new MeshBuilder("toy-ground");
        for (int slot = 0; slot < 5; slot++)
        {
            if (slots.TryGetValue(slot, out (List<float> V, List<uint> I) s))
            {
                b.Raw(slot, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(s.V), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(s.I));
            }
            else
            {
                b.Box(slot, Vector3.Zero, Matrix4x4.CreateTranslation(0, -13, 0));
            }
        }

        return b.Build();
    }

    private static void Distances(Hand h, ViewFrame f, Matrix4x4 vp)
    {
        if (h.Eye.Z > 170 || System.Math.Cos(h.Yaw) < 0.2)
        {
            return;
        }

        for (int z = 10; z <= 180; z += z < 60 ? 10 : 20)
        {
            if (z - h.Eye.Z > 6 && z - h.Eye.Z < 130 && At(new Vector3(-20.5f, 0.6f, z), vp, f, out float x, out float y, out float w))
            {
                f.Hud.Text(x, y, $"{z}", System.Math.Clamp(420 / w, 11, 24), Dim, HudAlign.Center);
            }
        }
    }

    // ----- parts

    private Matrix4x4 Place(Body b) =>
        Matrix4x4.CreateScale((float)b.SizeScale) * Matrix4x4.CreateFromQuaternion(Q(b.Rotation)) * Matrix4x4.CreateTranslation(V(b.Position) + (V(b.Velocity) * ahead));

    private static string Paint(PartSpec p) => p.Paint ?? p.Stuff switch
    {
        Stuff.Wood => "#c08a4e",
        Stuff.Stone => "#9a948a",
        Stuff.Steel => "#8d98a6",
        Stuff.Glass => "#bfe6ea",
        Stuff.Felt => "#d96c75",
        Stuff.Rubber => "#3b3f4a",
        Stuff.Copper => "#c8753f",
        Stuff.Lead => "#6b6f7d",
        Stuff.Cloth => "#f0e9d8",
        _ => "#d3ecfb",
    };

    private Vector3 Colour(string hex)
    {
        if (!colours.TryGetValue(hex, out Vector3 c))
        {
            colours[hex] = c = ViewMaterial.Srgb(hex);
        }

        return c;
    }

    private static (float Rough, float Metal) Shine(Stuff s) => s switch
    {
        Stuff.Steel => (0.35f, 0.75f),
        Stuff.Copper => (0.3f, 0.85f),
        Stuff.Lead => (0.5f, 0.6f),
        Stuff.Glass => (0.06f, 0.1f),
        Stuff.Ice => (0.1f, 0f),
        Stuff.Rubber => (0.7f, 0f),
        Stuff.Felt => (1f, 0f),
        Stuff.Cloth => (0.95f, 0f),
        _ => (0.8f, 0f),
    };

    /// <summary>Draw one part, live or on the shelf.</summary>
    private void Part(ViewFrame f, PartSpec s, Matrix4x4 at, float size, float lit, Piece? live)
    {
        Vector3 c = Colour(Paint(s));
        (float rough, float metal) = Shine(s.Stuff);

        // what it holds glows out of it, more the further it is wound
        Vector3 glow = c * lit;
        float strong = 1;
        double strain = live?.Strain ?? s.Strain;
        for (int k = 0; k < 4; k++)
        {
            if (s.Holds[k] > 0)
            {
                float wound = (float)System.Math.Abs(strain);
                Vector3 tint = Colour(YardView.Hex((Channel)k));
                c = Vector3.Lerp(c, tint, 0.35f);
                glow += tint * (0.06f + (1.3f * wound));
            }
        }

        if (live is not null && s.Role is Role.Pad or Role.Eye or Role.Relay or Role.Bell or Role.Drum && live!.Signal > 0.5)
        {
            glow += Colour("#ffd76a") * 1.6f;
        }

        var main = new ViewMaterial(new Vector4(c, 1), rough, metal, glow, strong);
        Vec3d h = s.Shape.HalfExtents;
        switch (s.Shape.Kind)
        {
            case ShapeKind.Sphere:
                Ball(f, s, at, main, live);
                break;
            case ShapeKind.Cylinder when s.Role == Role.Fan:
                Fan(f, h, at, main, live, s);
                break;
            case ShapeKind.Cylinder:
                Wheel(f, h, at, main, s);
                break;
            case ShapeKind.Box when s.Stuff == Stuff.Glass && s.Role != Role.Mirror && System.Math.Min(h.X, System.Math.Min(h.Y, h.Z)) < 0.04 && s.Shape.Radius > 0.45:
                Pane(f, h, at, main);
                break;
            default:
                float hx = (float)h.X, hy = (float)h.Y, hz = (float)h.Z;
                f.Draw(Slab(f, hx, hy, hz), at, main);
                Badge(f, s, at, hx, hy, hz, live);
                break;
        }
    }

    /// <summary>A sheet of glass: its frame and a few glints, so what is behind it shows.</summary>
    private static void Pane(ViewFrame f, Vec3d h, Matrix4x4 at, ViewMaterial main)
    {
        float x = (float)h.X, y = (float)h.Y, z = (float)h.Z;
        ViewMesh pane = f.Mesh($"toy-pane {x:F3} {y:F3} {z:F3}", () =>
        {
            // the two long ways of the sheet, and the thin one
            int thin = x <= y && x <= z ? 0 : y <= z ? 1 : 2;
            var half = new Vector3(x, y, z);
            Vector3 n = Unit(thin), u = Unit((thin + 1) % 3), v = Unit((thin + 2) % 3);
            float hu = Vector3.Dot(half, u), hv = Vector3.Dot(half, v), hn = Vector3.Dot(half, n), rim = 0.03f;
            var m = new MeshBuilder("toy-pane");
            foreach (float s in (ReadOnlySpan<float>)[-1, 1])
            {
                m.Box(0, (u * 2 * hu) + (v * 2 * rim) + (n * 2 * hn), Matrix4x4.CreateTranslation(v * s * (hv - rim)));
                m.Box(0, (v * 2 * hv) + (u * 2 * rim) + (n * 2 * hn), Matrix4x4.CreateTranslation(u * s * (hu - rim)));
            }

            float len = System.Math.Min(hu, hv) * 0.7f;
            Matrix4x4 slant = Matrix4x4.CreateFromAxisAngle(n, 0.7f);
            for (int i = 0; i < 3; i++)
            {
                m.Box(1, (u * 0.018f) + (v * len * (1 - (0.25f * i))) + (n * hn), slant * Matrix4x4.CreateTranslation((u * ((hu * 0.45f) - (0.13f * i))) + (v * hv * 0.45f)));
            }

            return m.Build();
        });
        f.Draw(pane, at, main, ViewMaterial.Glow("#eafcff", 0.8f));
    }

    private static ViewMesh Slab(ViewFrame f, float x, float y, float z) =>
        f.Mesh($"toy-box {x:F3} {y:F3} {z:F3}", () => Chamfered(x, y, z));

    /// <summary>A box with its edges taken off, so it catches the light like something made.</summary>
    private static ViewMesh Chamfered(float x, float y, float z)
    {
        float c = System.Math.Min(0.035f, 0.22f * System.Math.Min(x, System.Math.Min(y, z)));
        var h = new Vector3(x, y, z);
        var i = h - new Vector3(c);
        var m = new MeshBuilder("toy-box");
        Matrix4x4 id = Matrix4x4.Identity;
        for (int axis = 0; axis < 3; axis++)
        {
            Vector3 n = Unit(axis), u = Unit((axis + 1) % 3), v = Unit((axis + 2) % 3);
            Vector3 iu = u * Vector3.Dot(i, u), iv = v * Vector3.Dot(i, v), inn = n * Vector3.Dot(i, n), hn = n * Vector3.Dot(h, n), hu = u * Vector3.Dot(h, u);
            foreach (float s in (ReadOnlySpan<float>)[-1, 1])
            {
                m.Quad(0, id, (hn * s) - iu - iv, (hn * s) + iu - iv, (hn * s) + iu + iv, (hn * s) - iu + iv, n * s);

                // the four edges along v, between this face and the ones on either side of it
                foreach (float t in (ReadOnlySpan<float>)[-1, 1])
                {
                    m.Quad(0, id, (hn * s) + (iu * t) - iv, (inn * s) + (hu * t) - iv, (inn * s) + (hu * t) + iv, (hn * s) + (iu * t) + iv, Vector3.Normalize((n * s) + (u * t)));
                }
            }
        }

        for (int k = 0; k < 8; k++)
        {
            var s = new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1);
            var px = new Vector3(h.X * s.X, i.Y * s.Y, i.Z * s.Z);
            var py = new Vector3(i.X * s.X, h.Y * s.Y, i.Z * s.Z);
            var pz = new Vector3(i.X * s.X, i.Y * s.Y, h.Z * s.Z);
            m.Quad(0, id, px, py, pz, pz, Vector3.Normalize(s));
        }

        return m.Build();
    }

    private static Vector3 Unit(int axis) => axis == 0 ? Vector3.UnitX : axis == 1 ? Vector3.UnitY : Vector3.UnitZ;

    // along x, as the physics has it
    private static readonly Matrix4x4 OnSide = Matrix4x4.CreateRotationZ(-MathF.PI / 2);

    private void Wheel(ViewFrame f, Vec3d h, Matrix4x4 at, ViewMaterial main, PartSpec s)
    {
        float half = (float)h.X, r = (float)h.Y;
        if (s.Role == Role.Bell)
        {
            ViewMesh bell = f.Mesh($"toy-bell {half:F3} {r:F3}", () => new MeshBuilder("toy-bell")
                .Cylinder(0, r, r * 0.62f, half * 1.5f, 24, OnSide * Matrix4x4.CreateTranslation(-half * 0.1f, 0, 0))
                .Cylinder(0, r * 1.12f, r, half * 0.3f, 24, OnSide * Matrix4x4.CreateTranslation(-half * 0.9f, 0, 0))
                .Cylinder(0, r * 0.62f, r * 0.2f, half * 0.35f, 24, OnSide * Matrix4x4.CreateTranslation(half * 0.8f, 0, 0))
                .Build());
            f.Draw(bell, at, main with { Metallic = 0.8f, Roughness = 0.25f });
            return;
        }

        bool disc = r > half * 1.1f && s.Stuff is Stuff.Rubber or Stuff.Wood or Stuff.Steel && r > 0.12f;
        if (!disc)
        {
            ViewMesh rod = f.Mesh($"toy-rod {half:F3} {r:F3}", () => new MeshBuilder("toy-rod")
                .Cylinder(0, r, r, half * 2, 20, OnSide)
                .Cylinder(1, r * 1.02f, r * 1.02f, half * 0.16f, 20, OnSide * Matrix4x4.CreateTranslation(half * 0.6f, 0, 0))
                .Cylinder(1, r * 1.02f, r * 1.02f, half * 0.16f, 20, OnSide * Matrix4x4.CreateTranslation(-half * 0.6f, 0, 0))
                .Build());
            f.Draw(rod, at, main, main with { Color = new Vector4(new Vector3(main.Color.X, main.Color.Y, main.Color.Z) * 0.6f, 1) });
            return;
        }

        ViewMesh wheel = f.Mesh($"toy-wheel {half:F3} {r:F3}", () =>
        {
            var m = new MeshBuilder("toy-wheel");
            m.Cylinder(0, r * 0.985f, r * 0.985f, half * 1.9f, 32, OnSide);
            for (int i = 0; i < 16; i++)
            {
                m.Box(0, new Vector3(half * 2, r * 0.07f, r * 0.14f), Matrix4x4.CreateTranslation(0, r * 0.965f, 0) * Matrix4x4.CreateRotationX(i * MathF.PI / 8));
            }

            foreach (float side in (ReadOnlySpan<float>)[-1, 1])
            {
                m.Cylinder(1, r * 0.68f, r * 0.68f, half * 0.12f, 28, OnSide * Matrix4x4.CreateTranslation(side * half * 0.95f, 0, 0));
                for (int i = 0; i < 5; i++)
                {
                    m.Box(2, new Vector3(half * 0.1f, r * 0.5f, r * 0.14f), Matrix4x4.CreateTranslation(side * half * 1.02f, r * 0.34f, 0) * Matrix4x4.CreateRotationX(i * MathF.PI * 0.4f));
                }

                m.Cylinder(2, r * 0.18f, r * 0.14f, half * 0.24f, 16, OnSide * Matrix4x4.CreateTranslation(side * half * 1.0f, 0, 0));
            }

            return m.Build();
        });
        var hub = new ViewMaterial(new Vector4(Colour("#efe6d2"), 1), 0.6f, 0, main.Emissive, 1);
        f.Draw(wheel, at, main, hub, new ViewMaterial(new Vector4(Colour("#d9534a"), 1), 0.5f));
    }

    private void Fan(ViewFrame f, Vec3d h, Matrix4x4 at, ViewMaterial main, Piece? live, PartSpec s)
    {
        float half = (float)h.X, r = (float)h.Y;
        ViewMesh hoop = f.Mesh($"toy-hoop {half:F3} {r:F3}", () => new MeshBuilder("toy-hoop")
            .Torus(0, r * 0.97f, r * 0.05f, 32, 8, OnSide)
            .Box(1, new Vector3(half * 0.4f, r * 1.9f, r * 0.06f), Matrix4x4.CreateTranslation(-half, 0, 0))
            .Box(1, new Vector3(half * 0.4f, r * 0.06f, r * 1.9f), Matrix4x4.CreateTranslation(-half, 0, 0))
            .Build());
        var steel = new ViewMaterial(new Vector4(Colour("#59606e"), 1), 0.4f, 0.6f, main.Emissive, 1);
        f.Draw(hoop, at, main, steel);
        ViewMesh blades = f.Mesh($"toy-blades {half:F3} {r:F3}", () =>
        {
            var m = new MeshBuilder("toy-blades");
            for (int i = 0; i < 4; i++)
            {
                m.Box(0, new Vector3(0.012f, r * 0.78f, r * 0.34f), Matrix4x4.CreateRotationY(0.55f) * Matrix4x4.CreateTranslation(0, r * 0.5f, 0) * Matrix4x4.CreateRotationX(i * MathF.PI / 2));
            }

            m.Cylinder(1, r * 0.16f, r * 0.1f, half * 1.2f, 14, OnSide);
            return m.Build();
        });
        double power = live?.Power ?? s.Power;
        float spin = live is null ? (float)(clock * power) : (float)(live.Age / 120.0 * System.Math.Clamp(power, -30, 30) * 1.7);
        f.Draw(blades, Matrix4x4.CreateRotationX(spin) * at, new ViewMaterial(new Vector4(Colour("#f4f2e6"), 1), 0.6f), steel);
    }

    private void Ball(ViewFrame f, PartSpec s, Matrix4x4 at, ViewMaterial main, Piece? live)
    {
        float r = (float)s.Shape.Radius;
        Matrix4x4 big = Matrix4x4.CreateScale(r) * at;
        if (s.Role == Role.Critter)
        {
            Critter(f, big, main, live);
            return;
        }

        if (s.Role == Role.Burr)
        {
            ViewMesh burr = f.Mesh("toy-burr", static () =>
            {
                var m = new MeshBuilder("toy-burr").Sphere(0, 0.8f, 14, Matrix4x4.Identity);
                for (int i = 0; i < 26; i++)
                {
                    float y = 1 - ((i + 0.5f) * 2 / 26), a = i * 2.4f, q = MathF.Sqrt(1 - (y * y));
                    var d = new Vector3(q * MathF.Cos(a), y, q * MathF.Sin(a));
                    m.Cylinder(1, 0.09f, 0, 0.55f, 5, Matrix4x4.CreateFromQuaternion(MeshBuilder.FromTo(Vector3.UnitY, d)) * Matrix4x4.CreateTranslation(d));
                }

                return m.Build();
            });
            f.Draw(burr, big, main, ViewMaterial.Hex("#6b5a2a"));
            return;
        }

        // two colours round it, so a ball that rolls is seen to roll
        ViewMesh ball = f.Mesh("toy-ball", static () => new MeshBuilder("toy-ball").Sphere(0, 1, 24, Matrix4x4.Identity)
            .Cylinder(1, 1.012f, 1.012f, 0.26f, 32, Matrix4x4.Identity, false).Build());
        f.Draw(ball, big, main, main with { Color = new Vector4(Vector3.Lerp(new Vector3(main.Color.X, main.Color.Y, main.Color.Z), Vector3.One, 0.55f), 1) });
    }

    private void Critter(ViewFrame f, Matrix4x4 at, ViewMaterial main, Piece? live)
    {
        ViewMesh critter = f.Mesh("toy-critter", static () =>
        {
            var m = new MeshBuilder("toy-critter").Sphere(0, 1, 22, Matrix4x4.Identity);
            m.Sphere(1, 0.52f, 14, Matrix4x4.CreateScale(1, 0.85f, 0.7f) * Matrix4x4.CreateTranslation(0, -0.18f, 0.72f));
            foreach (float s in (ReadOnlySpan<float>)[-1, 1])
            {
                m.Sphere(2, 0.27f, 12, Matrix4x4.CreateTranslation(s * 0.4f, 0.34f, 0.8f));
                m.Sphere(3, 0.15f, 10, Matrix4x4.CreateTranslation(s * 0.39f, 0.36f, 0.97f));
                m.Cylinder(0, 0.2f, 0.04f, 0.6f, 8, Matrix4x4.CreateRotationZ(-s * 0.4f) * Matrix4x4.CreateTranslation(s * 0.5f, 1.05f, -0.05f));
                m.Sphere(1, 0.26f, 10, Matrix4x4.CreateScale(1, 0.5f, 1.5f) * Matrix4x4.CreateTranslation(s * 0.45f, -0.92f, 0.25f));
            }

            return m.Build();
        });

        // it squashes when it lands and stretches when it flies
        float fly = live is null ? 0 : (float)System.Math.Clamp(QMath.Len(live.Body.Velocity) / 25, 0, 0.35);
        f.Draw(critter, Matrix4x4.CreateScale(1 - (fly * 0.4f), 1 + (fly * 0.7f), 1 - (fly * 0.4f)) * at, main, ViewMaterial.Hex("#fdeef0"), ViewMaterial.Hex("#ffffff", 0.2f), ViewMaterial.Hex("#231c2b", 0.1f));
    }

    /// <summary>What a box does, drawn on it.</summary>
    private void Badge(ViewFrame f, PartSpec s, Matrix4x4 at, float x, float y, float z, Piece? live)
    {
        switch (s.Role)
        {
            case Role.Seat:
                ViewMesh seat = f.Mesh("toy-seat", static () => new MeshBuilder("toy-seat")
                    .Box(0, new Vector3(0.5f, 0.08f, 0.46f), Matrix4x4.CreateTranslation(0, 0.18f, 0))
                    .Box(0, new Vector3(0.5f, 0.5f, 0.08f), Matrix4x4.CreateRotationX(-0.2f) * Matrix4x4.CreateTranslation(0, 0.44f, -0.24f))
                    .Cylinder(1, 0.025f, 0.02f, 0.34f, 8, Matrix4x4.CreateRotationX(0.35f) * Matrix4x4.CreateTranslation(0, 0.34f, 0.3f))
                    .Sphere(2, 0.05f, 10, Matrix4x4.CreateTranslation(0, 0.51f, 0.36f)).Build());
                f.Draw(seat, at, ViewMaterial.Hex("#d9534a", 0.8f), ViewMaterial.Hex("#4a4e5a", 0.4f, 0.6f), ViewMaterial.Glow("#ffd24a", 1.2f));
                break;
            case Role.Eye:
                ViewMesh eye = f.Mesh("toy-eye", static () => new MeshBuilder("toy-eye").Sphere(0, 0.85f, 18, Matrix4x4.Identity).Sphere(1, 0.42f, 14, Matrix4x4.CreateTranslation(0, 0, 0.55f)).Build());
                bool sees = live?.Signal > 0.5;
                f.Draw(eye, Matrix4x4.CreateScale(System.Math.Min(x, y)) * Matrix4x4.CreateTranslation(0, 0, z * 0.7f) * at, ViewMaterial.Hex("#ffffff", 0.2f), sees ? ViewMaterial.Glow("#ff5a3c", 4) : ViewMaterial.Hex("#1f2430", 0.1f));
                break;
            case Role.Lamp:
                ViewMesh lens = f.Mesh("toy-lens", static () => new MeshBuilder("toy-lens").Cylinder(0, 1f, 1.25f, 0.5f, 24, Matrix4x4.CreateRotationX(MathF.PI / 2)).Cylinder(1, 1.05f, 1.05f, 0.52f, 24, Matrix4x4.CreateRotationX(MathF.PI / 2)).Build());
                int holds = System.Math.Max(0, Array.FindIndex(s.Holds, static v => v > 0));
                float power = (float)(live?.Power ?? 1);
                f.Draw(lens, Matrix4x4.CreateScale(System.Math.Min(x, y) * 0.75f) * Matrix4x4.CreateTranslation(0, 0, z + 0.02f) * at, ViewMaterial.Hex("#4a4e5a", 0.4f, 0.6f), ViewMaterial.Glow(YardView.Hex((Channel)holds), 0.5f + (4 * System.Math.Clamp(power, 0, 1))));
                break;
            case Role.Drum:
                ViewMesh hand = f.Mesh("toy-hand", static () => new MeshBuilder("toy-hand").Cylinder(0, 0.9f, 0.9f, 0.12f, 24, Matrix4x4.CreateRotationX(MathF.PI / 2)).Box(1, new Vector3(0.16f, 0.8f, 0.2f), Matrix4x4.CreateTranslation(0, 0.4f, 0.04f)).Build());
                float turn = (float)((live is null ? clock : live.Age / 120.0) / s.Period * 2 * System.Math.PI);
                f.Draw(hand, Matrix4x4.CreateScale(System.Math.Min(x, y)) * Matrix4x4.CreateRotationZ(-turn) * Matrix4x4.CreateTranslation(0, 0, z + 0.01f) * at, ViewMaterial.Hex("#fdf6e3"), ViewMaterial.Hex("#2b2b35"));
                break;
            case Role.Popper:
                ViewMesh fuse = f.Mesh("toy-fuse", static () => new MeshBuilder("toy-fuse").Box(0, new Vector3(2.06f, 0.5f, 2.06f), Matrix4x4.Identity).Cylinder(1, 0.12f, 0.12f, 0.7f, 8, Matrix4x4.CreateTranslation(0, 1.3f, 0)).Sphere(2, 0.24f, 10, Matrix4x4.CreateTranslation(0, 1.75f, 0)).Build());
                f.Draw(fuse, Matrix4x4.CreateScale(x) * at, ViewMaterial.Hex("#fdf2d0"), ViewMaterial.Hex("#3a3a42"), ViewMaterial.Glow("#ffb03a", 1.5f + MathF.Sin((float)clock * 9)));
                break;
            case Role.Chute:
                ViewMesh mouth = f.Mesh("toy-mouth", static () => new MeshBuilder("toy-mouth").Torus(0, 0.8f, 0.16f, 24, 8, Matrix4x4.Identity).Build());
                f.Draw(mouth, Matrix4x4.CreateScale(System.Math.Min(x, z)) * Matrix4x4.CreateTranslation(0, -y, 0) * at, ViewMaterial.Hex("#ffd24a"));
                break;
            case Role.Keel:
                ViewMesh gyro = f.Mesh("toy-gyro", static () => new MeshBuilder("toy-gyro").Torus(0, 1.3f, 0.1f, 28, 8, Matrix4x4.Identity).Build());
                f.Draw(gyro, Matrix4x4.CreateScale(x) * Matrix4x4.CreateRotationX(0.4f) * Matrix4x4.CreateRotationY((float)clock * 3) * at, ViewMaterial.Glow("#7fd8c8", 0.8f));
                break;
            case Role.Mirror:
                ViewMesh rim = f.Mesh("toy-rim", static () => new MeshBuilder("toy-rim").Box(0, new Vector3(2.08f, 2.08f, 0.6f), Matrix4x4.Identity).Build());
                f.Draw(rim, Matrix4x4.CreateScale(x, y, z) * at, ViewMaterial.Hex("#c9a24a", 0.3f, 0.8f));
                break;
        }
    }

    // ----- joins and wires

    private void Links(Hand h, ViewFrame f)
    {
        ViewMesh pin = f.Mesh("toy-pin", static () => new MeshBuilder("toy-pin").Cylinder(0, 1, 1, 1, 14, OnSide).Build());
        ViewMesh rope = f.Mesh("toy-rope", static () => new MeshBuilder("toy-rope").Cylinder(0, 0.018f, 0.018f, 1, 7, Matrix4x4.Identity).Build());
        ViewMesh coil = f.Mesh("toy-coil", static () =>
        {
            var m = new MeshBuilder("toy-coil");
            var last = new Vector3(1, -0.5f, 0);
            for (int i = 1; i <= 80; i++)
            {
                float a = i / 80f * 8 * 2 * MathF.PI;
                var p = new Vector3(MathF.Cos(a), (i / 80f) - 0.5f, MathF.Sin(a));
                m.Tube(0, last, p, 0.16f, 5, Matrix4x4.Identity);
                last = p;
            }

            return m.Build();
        });
        foreach (Link l in h.World.Links)
        {
            Joint j = l.Joint;
            Vector3 a = V(j.WorldAnchorA) + (V(j.A.Velocity) * ahead), b = V(j.WorldAnchorB) + (j.B is null ? default : V(j.B.Velocity) * ahead);
            float len = Vector3.Distance(a, b);
            switch (l.Spec.Tie)
            {
                case Tie.Rope or Tie.Winch when len > 0.02f:
                    // a slack rope hangs
                    float slack = System.Math.Max(0, (float)j.RestLength - len), sag = MathF.Sqrt(slack * (len + slack)) * 0.55f;
                    int n = sag > 0.05f ? 7 : 1;
                    Vector3 from = a;
                    for (int i = 1; i <= n; i++)
                    {
                        float t = i / (float)n;
                        Vector3 to = Vector3.Lerp(a, b, t) - new Vector3(0, sag * 4 * t * (1 - t), 0);
                        Bar(f, rope, from, to, 1, ViewMaterial.Hex("#e9dcb8", 0.9f));
                        from = to;
                    }

                    break;
                case Tie.Spring when len > 0.02f:
                    Bar(f, coil, a, b, 0.075f, ViewMaterial.Hex("#e8593f", 0.35f, 0.4f));
                    break;
                case Tie.Hinge or Tie.Motor or Tie.Servo:
                    Quaternion q = Q(QMath.Mul(j.A.Rotation, j.FrameA));
                    float r = 0.045f * (float)j.A.SizeScale;
                    string hex = l.Spec.Tie == Tie.Motor ? "#f29a2e" : l.Spec.Tie == Tie.Servo ? "#3f8fe0" : "#4a4e5a";
                    f.Draw(pin, Matrix4x4.CreateScale(0.1f * (float)j.A.SizeScale, r, r) * Matrix4x4.CreateFromQuaternion(q) * Matrix4x4.CreateTranslation(a), ViewMaterial.Hex(hex, 0.4f, 0.5f));
                    break;
            }
        }
    }

    private static void Bar(ViewFrame f, ViewMesh unit, Vector3 a, Vector3 b, float wide, ViewMaterial m)
    {
        float len = Vector3.Distance(a, b);
        if (len < 1e-3f)
        {
            return;
        }

        f.Draw(unit, Matrix4x4.CreateScale(wide, len, wide) * Matrix4x4.CreateFromQuaternion(MeshBuilder.FromTo(Vector3.UnitY, (b - a) / len)) * Matrix4x4.CreateTranslation((a + b) / 2), m);
    }

    /// <summary>The wires of whatever is looked at, each lit by what it carries now.</summary>
    private void Wires(Hand h, ViewFrame f, List<Piece>? looked)
    {
        ViewMesh strand = f.Mesh("toy-strand", static () => new MeshBuilder("toy-strand").Cylinder(0, 0.012f, 0.012f, 1, 6, Matrix4x4.Identity).Build());
        ViewMesh bead = f.Mesh("toy-bead", static () => new MeshBuilder("toy-bead").Sphere(0, 1, 8, Matrix4x4.Identity).Build());
        if (h.Wiring is Piece from)
        {
            Vector3 end = h.Aim is { } a ? V(a.At) : V(h.Eye + (h.Way * 5));
            Strand(f, strand, bead, V(from.Body.Position), end, 1);
        }

        if (looked is null)
        {
            return;
        }

        foreach (Wire w in h.World.Wires)
        {
            if (looked.Contains(w.From))
            {
                Vector3 to = w.ToPiece is Piece p ? V(p.Body.Position) : V(w.ToLink!.Joint.WorldAnchorA);
                Strand(f, strand, bead, V(w.From.Body.Position), to, (float)h.World.Reads(w));
            }
        }
    }

    private void Strand(ViewFrame f, ViewMesh strand, ViewMesh bead, Vector3 a, Vector3 b, float signal)
    {
        float s = System.Math.Clamp(MathF.Abs(signal), 0, 1);
        string hex = signal < -0.02f ? "#7fb4ff" : "#ffcf5a";
        Vector3 up = new(0, 0.12f * Vector3.Distance(a, b), 0);
        Vector3 last = a;
        for (int i = 1; i <= 8; i++)
        {
            float t = i / 8f;
            Vector3 p = Vector3.Lerp(a, b, t) + (up * 4 * t * (1 - t));
            float len = Vector3.Distance(last, p);
            if (len > 1e-3f)
            {
                f.DrawUnshadowed(strand, Matrix4x4.CreateScale(1, len, 1) * Matrix4x4.CreateFromQuaternion(MeshBuilder.FromTo(Vector3.UnitY, (p - last) / len)) * Matrix4x4.CreateTranslation((p + last) / 2), ViewMaterial.Glow(hex, 0.25f + (3 * s)));
            }

            last = p;
        }

        float go = (float)((clock * 0.9) % 1);
        f.DrawUnshadowed(bead, Matrix4x4.CreateScale(0.035f + (0.03f * s)) * Matrix4x4.CreateTranslation(Vector3.Lerp(a, b, go) + (up * 4 * go * (1 - go))), ViewMaterial.Glow(hex, 1 + (4 * s)));
    }

    // ----- lines, wind, pull

    private static void Lamp(Hand h, Piece p, ViewFrame f)
    {
        if (p.Line is not FieldLine line || line.Power <= 0 || p.Strain == 0 || line.Path.Count < 2)
        {
            return;
        }

        EnergyLayer e = h.World.W.Energy;
        ViewMesh ring = f.Mesh("toy-ring", static () => new MeshBuilder("toy-ring").Torus(0, 1, 0.03f, 24, 5, Matrix4x4.Identity).Build());
        ViewMesh beam = f.Mesh("toy-beam", static () => new MeshBuilder("toy-beam").Cylinder(0, 0.05f, 0.05f, 1, 8, Matrix4x4.Identity).Build());
        int holds = System.Math.Max(0, Array.FindIndex(p.Spec.Holds, static v => v > 0));
        string hex = YardView.Hex((Channel)holds);
        float glow = 1.2f + (2.4f * (float)(System.Math.Abs(p.Strain) * line.Power));

        // stretched, its rings run away from it; squeezed, they run back in
        float phase = (float)(h.World.W.Tick / 120.0 * 1.4 % 1) * 1.6f * (p.Strain > 0 ? 1 : -1);
        float far = 0, left = 40;
        for (int i = 0; i + 1 < line.Path.Count && left > 0; i++)
        {
            Vector3 a = V(line.Path[i]), b = V(line.Path[i + 1]);
            float len = System.Math.Min(Vector3.Distance(a, b), left);
            if (len < 1e-3f)
            {
                continue;
            }

            Vector3 d = Vector3.Normalize(b - a);

            // it ends where it goes into the ground
            for (float s = 0.5f; s < len; s += 0.5f)
            {
                Vector3 q = a + (d * s);
                if (q.Y < h.World.W.Land!.Surface(q.X, q.Z))
                {
                    len = s;
                    left = 0;
                }
            }

            Quaternion turn = MeshBuilder.FromTo(Vector3.UnitY, d);
            f.DrawUnshadowed(beam, Matrix4x4.CreateScale(1, len, 1) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(a + (d * len / 2)), ViewMaterial.Glow(hex, glow * 0.8f));
            for (float r = 0.4f + (((phase % 1.6f) + 1.6f) % 1.6f); r < len; r += 1.6f)
            {
                float wide = line.Confined ? (float)e.ConfinedHalfWidth : MathF.Tan((float)e.OpenHalfAngle) * (far + r);
                f.DrawUnshadowed(ring, Matrix4x4.CreateScale(wide, 1, wide) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(a + (d * r)), ViewMaterial.Glow(hex, glow));
            }

            far += len;
            left -= len;
        }
    }

    private static void Stream(Piece p, ViewFrame f)
    {
        if (p.Gust is not Gust g || System.Math.Abs(g.Speed) < 1)
        {
            return;
        }

        ViewMesh streak = f.Mesh("toy-streak", static () => new MeshBuilder("toy-streak").Box(0, new Vector3(1, 0.012f, 0.012f), Matrix4x4.Identity).Build());
        Body b = p.Body;
        Quaternion turn = Q(b.Rotation);
        float speed = (float)g.Speed, reach = System.Math.Min((float)g.Reach, MathF.Abs(speed) * 0.35f), wide = (float)(g.Radius * b.SizeScale);
        for (int i = 0; i < 12; i++)
        {
            float t = (float)((((p.Age / 120.0 * speed / reach) + (i * 0.381)) % 1 + 1) % 1), a = i * 2.399f, r = wide * (0.25f + (0.7f * ((i * 0.618f) % 1))) * (1 + (t * reach * (float)g.Spread));
            var local = new Vector3(0.15f + (t * reach), r * MathF.Cos(a), r * MathF.Sin(a));
            float thin = MathF.Sin(t * MathF.PI);
            f.DrawUnshadowed(streak, Matrix4x4.CreateScale(0.25f + (0.02f * MathF.Abs(speed)), thin, thin) * Matrix4x4.CreateTranslation(local) * Matrix4x4.CreateFromQuaternion(turn) * Matrix4x4.CreateTranslation(V(b.Position)), new ViewMaterial(new Vector4(1, 1, 1, 0.8f), 1, 0, Vector3.One, 0.5f));
        }
    }

    /// <summary>What is wound very heavy pulls, and shows it: rings that fall into it.</summary>
    private static void Aura(Hand h, Piece p, ViewFrame f)
    {
        double shown = p.Spec.Holds[(int)Channel.Mass] > 0 && p.Strain > 0 ? h.World.W.Energy.Shown(p.Body, Channel.Mass) : 1;
        if (shown < 20 || p.Body.Mass < 2000)
        {
            return;
        }

        ViewMesh ring = f.Mesh("toy-ring", static () => new MeshBuilder("toy-ring").Torus(0, 1, 0.03f, 24, 5, Matrix4x4.Identity).Build());
        for (int i = 0; i < 3; i++)
        {
            float t = 1 - (float)(((h.World.W.Tick / 120.0 * 0.6) + (i / 3.0)) % 1);
            float r = (float)p.Body.BoundRadius + (2.2f * t);
            f.DrawUnshadowed(ring, Matrix4x4.CreateScale(r, 0.6f, r) * Matrix4x4.CreateRotationX(0.5f + i) * Matrix4x4.CreateTranslation(V(p.Body.Position)), ViewMaterial.Glow("#f2b441", 1.6f * (1 - t)));
        }
    }

    // ----- sparks

    private float Dice() => (float)Koto.Sim.Mulberry32.Next(ref dice);

    private void Sparks(Hand h, ViewFrame f, float dt)
    {
        int fresh = (int)System.Math.Min(h.Told - told, h.Story.Count);
        told = h.Told;
        for (int i = h.Story.Count - fresh; i < h.Story.Count; i++)
        {
            Burst(h.Story[i]);
        }

        ViewMesh dot = f.Mesh("toy-bead", static () => new MeshBuilder("toy-bead").Sphere(0, 1, 8, Matrix4x4.Identity).Build());
        ViewMesh ring = f.Mesh("toy-ring", static () => new MeshBuilder("toy-ring").Torus(0, 1, 0.03f, 24, 5, Matrix4x4.Identity).Build());
        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            Spark s = sparks[i];
            s.Age += dt;
            if (s.Age >= s.Life)
            {
                sparks[i] = sparks[^1];
                sparks.RemoveAt(sparks.Count - 1);
                continue;
            }

            float t = s.Age / s.Life;
            if (s.Kind == 0)
            {
                s.Go += new Vector3(0, -7 * dt, 0);
                s.Go *= 1 - (1.5f * dt);
                s.At += s.Go * dt;
                f.DrawUnshadowed(dot, Matrix4x4.CreateScale(s.Size * (1 - t)) * Matrix4x4.CreateTranslation(s.At), ViewMaterial.Glow(s.Hex, 3 * (1 - t)));
            }
            else
            {
                float r = s.Size * MathF.Sqrt(t);
                Matrix4x4 lie = s.Kind == 1 ? Matrix4x4.Identity : Matrix4x4.CreateFromQuaternion(MeshBuilder.FromTo(Vector3.UnitY, Vector3.Normalize(f.CameraPosition - s.At)));
                f.DrawUnshadowed(ring, Matrix4x4.CreateScale(r, 1 - t, r) * lie * Matrix4x4.CreateTranslation(s.At), ViewMaterial.Glow(s.Hex, 4 * (1 - t)));
            }

            sparks[i] = s;
        }
    }

    private void Burst(Happening e)
    {
        Vector3 at = V(e.At);
        float size = (float)System.Math.Clamp(e.Size, 0.2, 4);
        (int bits, float fast, string hex, string second, float hoop) = e.Kind switch
        {
            "pop" => (26, 9f, "#ffb347", "#ff6b4a", 3.2f),
            "ring" => (6, 3f, "#ffe27a", "#fff6cf", 2.4f),
            "shatter" => (12, 5f, "#d8f6fa", "#ffffff", 0f),
            "stick" => (10, 2.5f, "#8df0a4", "#d8ffe0", 0.9f),
            "snap" => (8, 4f, "#ff8a5a", "#ffd9a0", 0.6f),
            "poke" => (0, 0f, "#ffffff", "#ffffff", 0.5f),
            _ => (0, 0f, "#ffffff", "#ffffff", 0f),
        };
        for (int i = 0; i < bits && sparks.Count < 500; i++)
        {
            var d = new Vector3(Dice() - 0.5f, Dice() - 0.2f, Dice() - 0.5f);
            sparks.Add(new Spark { At = at, Go = Vector3.Normalize(d) * (fast * (0.4f + Dice()) * MathF.Sqrt(size)), Life = 0.4f + (0.5f * Dice()), Size = 0.07f * MathF.Sqrt(size), Hex = i % 2 == 0 ? hex : second });
        }

        for (int i = 0; hoop > 0 && i < (e.Kind == "ring" ? 3 : 1); i++)
        {
            sparks.Add(new Spark { At = at, Age = -0.12f * i, Life = 0.7f, Size = hoop * size, Hex = hex, Kind = 2 });
        }
    }

    // ----- what the player is about to do

    private static void Ghost(Hand h, ViewFrame f)
    {
        if (h.Near is not { } n)
        {
            return;
        }

        ViewMesh dot = f.Mesh("toy-bead", static () => new MeshBuilder("toy-bead").Sphere(0, 1, 8, Matrix4x4.Identity).Build());
        ViewMesh strand = f.Mesh("toy-strand", static () => new MeshBuilder("toy-strand").Cylinder(0, 0.012f, 0.012f, 1, 6, Matrix4x4.Identity).Build());
        Vector3 a = V(n.From), b = V(n.To);
        ViewMaterial m = ViewMaterial.Glow("#8df0a4", 4);
        f.DrawUnshadowed(dot, Matrix4x4.CreateScale(0.06f) * Matrix4x4.CreateTranslation(a), m);
        f.DrawUnshadowed(dot, Matrix4x4.CreateScale(0.06f) * Matrix4x4.CreateTranslation(b), m);
        float len = Vector3.Distance(a, b);
        if (len > 0.01f)
        {
            f.DrawUnshadowed(strand, Matrix4x4.CreateScale(1.5f, len, 1.5f) * Matrix4x4.CreateFromQuaternion(MeshBuilder.FromTo(Vector3.UnitY, (b - a) / len)) * Matrix4x4.CreateTranslation((a + b) / 2), m);
        }
    }

    private void Marks(Hand h, ViewFrame f, Matrix4x4 vp)
    {
        if (h.Dare is null || h.Trying is not Try t)
        {
            return;
        }

        ViewMesh ring = f.Mesh("toy-gate", static () => new MeshBuilder("toy-gate").Torus(0, 1, 0.02f, 40, 6, Matrix4x4.Identity).Build());
        bool next = true;
        for (int i = 0; i < t.Marks.Count; i++)
        {
            Mark m = t.Marks[i];
            if (m.Done)
            {
                continue;
            }

            float bob = 0.4f + (0.15f * MathF.Sin((float)clock * 3));
            for (int k = 0; k < (next ? 3 : 1); k++)
            {
                f.DrawUnshadowed(ring, Matrix4x4.CreateScale((float)m.Radius, 2, (float)m.Radius) * Matrix4x4.CreateTranslation(V(m.At) + new Vector3(0, bob + (k * 1.1f), 0)), ViewMaterial.Glow(next ? "#ffcf5a" : "#9aa7b5", next ? 2.5f : 0.6f));
            }

            if (next && At(V(m.At) + new Vector3(0, 4.6f, 0), vp, f, out float x, out float y, out _))
            {
                f.Hud.Text(x, y, t.Marks.Count > 1 ? $"{i + 1}" : "HERE", 22, Hot, HudAlign.Center);
            }

            next = false;
        }

        foreach (Piece p in t.Things)
        {
            if (t.Things.Count <= 10 && p.Body.Alive && At(V(p.Body.Position) + new Vector3(0, (float)p.Body.BoundRadius + 0.5f, 0), vp, f, out float x, out float y, out _))
            {
                f.Hud.Text(x, y - 8, "v", 16, Hot, HudAlign.Center);
            }
        }
    }

    // ----- the screen

    private void Shelves(Hand h, ViewFrame f)
    {
        Hud u = f.Hud;
        float k = f.Height / 900f;
        u.Rect(40 * k, 40 * k, 900 * k, 780 * k, Panel);
        float x = 66 * k;
        for (int i = 0; i < h.Shelves.Count; i++)
        {
            string name = h.Shelves[i].Name.ToUpperInvariant();
            bool here = i == h.ShelfAt;
            float w = Wide(name, 20 * k);
            if (here)
            {
                u.Rect(x - (8 * k), 58 * k, w + (16 * k), 32 * k, Hot);
            }

            u.Text(x, 64 * k, name, 20 * k, here ? new Vector4(0.1f, 0.08f, 0.1f, 1) : Dim);
            x += w + (26 * k);
        }

        Shelf s = h.Shelves[h.ShelfAt];
        if (s.Items.Count == 0)
        {
            u.Text(66 * k, 130 * k, "Nothing yet. Look at anything you have built and press RB to keep a copy here.", 17 * k, Dim);
        }

        // two and a half columns fit; the page follows the one looked at
        int page = h.ItemAt / Hand.Rows / 3 * 3 * Hand.Rows;
        for (int i = page; i < System.Math.Min(s.Items.Count, page + (3 * Hand.Rows)); i++)
        {
            int at = i - page;
            float ix = (66 + (at / Hand.Rows * 286)) * k, iy = (116 + (at % Hand.Rows * 40)) * k;
            bool here = i == h.ItemAt;
            if (here)
            {
                u.Rect(ix - (10 * k), iy - (7 * k), 278 * k, 34 * k, new Vector4(1, 1, 1, 0.16f));
                u.Rect(ix - (10 * k), iy - (7 * k), 4 * k, 34 * k, Hot);
            }

            string name = s.Items[i].Name;
            u.Text(ix, iy, name, 19 * k, here ? Ink : Dim);
            if (h.Best.TryGetValue(name, out double best))
            {
                u.Text(ix + (256 * k), iy + (3 * k), $"{best:F1}", 14 * k, Hot, HudAlign.Right);
            }
        }

        if (h.Looking is Item it)
        {
            float y = 660 * k;
            u.Rect(66 * k, y - (14 * k), 848 * k, 2, new Vector4(1, 1, 1, 0.2f));
            u.Text(66 * k, y, it.Name, 26 * k, Hot);
            y = Wrapped(u, it.Blurb, 66 * k, y + (38 * k), 840 * k, 17 * k, Ink);
            Wrapped(u, it.Try, 66 * k, y + (6 * k), 840 * k, 17 * k, Dim);
        }

        if (h.Preview is Blueprint print)
        {
            Preview(h, f, print);
        }

        Keys(f, [("take it", "A", "SPACE"), ("shelves", "LB RB", "Q C"), ("look along", "D-PAD", "W A S D"), ("close", "Y", "TAB")]);
    }

    /// <summary>The thing looked at, small, turning in front of the player.</summary>
    private void Preview(Hand h, ViewFrame f, Blueprint print)
    {
        Vec3d lo = new(1e9, 1e9, 1e9), hi = new(-1e9, -1e9, -1e9);
        foreach (PartSpec p in print.Parts)
        {
            double r = System.Math.Min(p.Shape.Radius, 3);
            lo = new Vec3d(System.Math.Min(lo.X, p.At.X - r), System.Math.Min(lo.Y, p.At.Y - r), System.Math.Min(lo.Z, p.At.Z - r));
            hi = new Vec3d(System.Math.Max(hi.X, p.At.X + r), System.Math.Max(hi.Y, p.At.Y + r), System.Math.Max(hi.Z, p.At.Z + r));
        }

        float big = (float)QMath.Len(hi - lo) / 2, scale = 0.78f / System.Math.Max(big, 0.1f);
        Vector3 way = V(h.Way), left = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, way)), up = Vector3.Cross(way, left);
        float aspect = f.Width / (float)f.Height;
        Vector3 at = V(h.Eye) + (way * 2.1f) - (left * 0.62f * aspect) + (up * 0.02f);
        Matrix4x4 all = Matrix4x4.CreateTranslation(-V((lo + hi) * 0.5)) * Matrix4x4.CreateScale(scale) * Matrix4x4.CreateRotationY((float)clock * 0.7f) * Matrix4x4.CreateRotationX(0.0f) * Matrix4x4.CreateTranslation(at);
        foreach (PartSpec p in print.Parts)
        {
            Part(f, p, Matrix4x4.CreateScale((float)p.Shown) * Matrix4x4.CreateFromQuaternion(Q(p.Turn)) * Matrix4x4.CreateTranslation(V(p.At)) * all, 1, 0.12f, null);
        }
    }

    private static float Wrapped(Hud u, string text, float x, float y, float wide, float size, Vector4 colour)
    {
        string line = "";
        foreach (string word in text.Split(' '))
        {
            string next = line.Length == 0 ? word : line + " " + word;
            if (Wide(next, size) > wide)
            {
                u.Text(x, y, line, size, colour);
                y += size * 1.45f;
                next = word;
            }

            line = next;
        }

        if (line.Length > 0)
        {
            u.Text(x, y, line, size, colour);
            y += size * 1.45f;
        }

        return y;
    }

    private void Hud(Hand h, ViewFrame f, Matrix4x4 vp)
    {
        Hud u = f.Hud;
        float k = f.Height / 900f, cx = f.Width / 2f, cy = f.Height / 2f;
        bool sat = h.World.Seat is not null;
        if (!sat && h.Held.Count == 0)
        {
            Vector4 c = h.Aim is null ? Dim : Hot;
            u.Rect(cx - (9 * k), cy - k, 18 * k, 2 * k, c);
            u.Rect(cx - k, cy - (9 * k), 2 * k, 18 * k, c);
        }

        if (h.Aim is { } a && !sat && h.Held.Count == 0)
        {
            Named(h, f, a.Piece, cx + (26 * k), cy + (14 * k), k);
        }

        if (h.Dare is Dare d && h.Trying is Try t)
        {
            float w = System.Math.Max(Wide(d.Ask, 17 * k), Wide(d.Name, 26 * k)) + (48 * k);
            u.Rect(cx - (w / 2), 22 * k, w, 96 * k, Panel);
            u.Text(cx, 32 * k, d.Name, 26 * k, Hot, HudAlign.Center);
            u.Text(cx, 64 * k, d.Ask, 17 * k, Ink, HudAlign.Center);
            u.Text(cx, 90 * k, d.Standing(t), 19 * k, Hot, HudAlign.Center);
        }

        if (sat)
        {
            Body b = h.World.Seat!.Body;
            double high = b.Position.Y - h.World.W.Land!.Surface(b.Position.X, b.Position.Z);
            u.Rect(28 * k, 26 * k, 260 * k, 62 * k, Panel);
            u.Text(44 * k, 36 * k, h.World.Seat.From, 17 * k, Dim);
            u.Text(44 * k, 58 * k, $"{QMath.Len(b.Velocity) * 3.6:F0} km/h   {System.Math.Max(0, high):F0} m up", 20 * k, Ink);
        }

        if (h.Pace < 1)
        {
            u.Text(f.Width - (30 * k), 30 * k, h.Pace > 0 ? "SLOW" : "STOPPED", 24 * k, Hot, HudAlign.Right);
        }

        if (h.Note.Length > 0)
        {
            float w = Wide(h.Note, 18 * k) + (36 * k);
            u.Rect(cx - (w / 2), f.Height - (118 * k), w, 34 * k, Panel);
            u.Text(cx, f.Height - (110 * k), h.Note, 18 * k, Ink, HudAlign.Center);
        }

        Keys(f, Hints(h, sat));
    }

    private static (string Does, string Pad, string Key)[] Hints(Hand h, bool sat)
    {
        if (sat)
        {
            return [("go / back", "RT LT", "R F"), ("steer, lift", "LEFT STICK", "W A S D"), ("action", "A", "SPACE"), ("second", "X", "E"), ("upright", "Y", "TAB"), ("near / far", "D-PAD", "2 X"), ("time", "L3", "T"), ("get out", "B", "B")];
        }

        if (h.Held.Count > 0)
        {
            return [("put down", "A", "SPACE"), ($"stick on: {h.Sticks.ToString().ToLowerInvariant()}", "X", "E"), ("other join", "LB", "Q"), ("throw", "B", "B"), ("another one", "RB", "C"), ("turn", "D-PAD < >", "1 3"), ("tip", "R3", "V"), ("near / far", "D-PAD", "2 X"), ("put away", "Y", "TAB")];
        }

        if (h.Wiring is not null)
        {
            return [("wire to this", "A", "SPACE"), ("never mind", "B", "B")];
        }

        return h.Aim is null
            ? [("shelves", "Y", "TAB"), ("move", "LEFT STICK", "W A S D"), ("look", "RIGHT STICK", "ARROWS"), ("up / down", "RT LT", "R F"), ("time", "L3", "T"), ("take back", "BACK", "BKSP")]
            : [("pick up", "A", "SPACE"), ("poke", "X", "E"), ("sit", "R3", "V"), ("pull off", "B", "B"), ("copy", "RB", "C"), ("wire", "LB", "Q"), ("fill", "D-PAD UP", "2"), ("wind", "D-PAD < >", "1 3"), ("shelves", "Y", "TAB"), ("time", "L3", "T")];
    }

    private static void Named(Hand h, ViewFrame f, Piece p, float x, float y, float k)
    {
        PartSpec s = p.Spec;
        string what = s.Role == Role.None ? s.Stuff.ToString().ToLowerInvariant() : s.Role.ToString().ToLowerInvariant();
        var lines = new List<(string, Vector4)> { (p.From, Ink), ($"{what}, {(p.Body.InvMass == 0 ? "fixed" : $"{p.Body.Mass:F0} kg")}", Dim) };
        for (int c = 0; c < 4; c++)
        {
            if (s.Holds[c] > 0)
            {
                string shows = (Channel)c == Channel.Charge ? $"{p.Body.Charge * 1e6:+0;-0;0} uC" : $"x{h.World.W.Energy.Shown(p.Body, (Channel)c):F2}";
                string name = (Channel)c switch { Channel.Mass => "weight", Channel.Space => "size", Channel.Time => "clock", _ => "charge" };
                lines.Add(($"{name} {shows}, wound {p.Strain * 100:+0;-0;0}%", new Vector4(ViewMaterial.Srgb(YardView.Hex((Channel)c)) * 1.1f, 1)));
            }
        }

        float w = lines.Max(l => Wide(l.Item1, 16 * k)) + (20 * k);
        f.Hud.Rect(x, y, w, ((lines.Count * 21) + 10) * k, Panel);
        for (int i = 0; i < lines.Count; i++)
        {
            f.Hud.Text(x + (10 * k), y + ((6 + (i * 21)) * k), lines[i].Item1, 16 * k, lines[i].Item2);
        }
    }

    private static void Keys(ViewFrame f, (string Does, string Pad, string Key)[] hints)
    {
        float k = f.Height / 900f;
        f.Hud.Rect(0, f.Height - (64 * k), f.Width, 64 * k, Panel);
        float x = 28 * k;
        foreach ((string what, string pad, string key) in hints)
        {
            float w = System.Math.Max(Wide(what, 15 * k), System.Math.Max(Wide(pad, 14 * k), Wide(key, 13 * k)));
            f.Hud.Text(x, f.Height - (57 * k), what, 15 * k, Ink);
            f.Hud.Text(x, f.Height - (38 * k), pad, 14 * k, Hot);
            f.Hud.Text(x, f.Height - (20 * k), key, 13 * k, Dim);
            x += w + (26 * k);
        }
    }

    private static float Wide(string text, float size) => text.Length * size * 0.44f;

    private static bool At(Vector3 p, Matrix4x4 vp, ViewFrame f, out float x, out float y, out float w)
    {
        var c = Vector4.Transform(new Vector4(p, 1), vp);
        w = c.W;
        x = ((c.X / c.W * 0.5f) + 0.5f) * f.Width;
        y = (0.5f - (c.Y / c.W * 0.5f)) * f.Height;
        return c.W > 0.3f && x > -50 && x < f.Width + 50;
    }

    private static Vector3 V(Vec3d v) => new((float)v.X, (float)v.Y, (float)v.Z);

    private static Quaternion Q(Quatd q) => new((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);
}
