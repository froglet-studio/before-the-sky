using System.Numerics;
using BeforeTheSky.Labs;
using BeforeTheSky.Sim;
using Koto.Core.Ecs;
using Koto.Math;
using Koto.Physics;
using Koto.Runtime.View;

namespace BeforeTheSky.Play;

/// <summary>
/// What the player sees of the living land lab: the land's top as a smooth surface coloured by its top material, the
/// runs of solid around any tunnel as blocks (so a bored tunnel reads from inside), the water, the craft, the foes,
/// lines across the arena where g passes 10, 3, 1, 0.3 and 0.1, and a HUD with g where you are, the hold and the
/// ledger. It keeps only presentation state; the lab never sees it.
/// </summary>
public sealed class GroundView : IGameView
{
    private static readonly Vector4 Ink = new(0.93f, 0.95f, 0.98f, 1);
    private static readonly Vector4 Dim = new(0.93f, 0.95f, 0.98f, 0.62f);
    private static readonly Vector4 Panel = new(0.04f, 0.05f, 0.08f, 0.72f);
    private static readonly double[] Bands = [10, 3, 1, 0.3, 0.1];
    private readonly ChaseCam cam = new();
    private GroundLab? shown;
    private double waterCheck;

    /// <summary>The land's materials: bedrock, rock, soil, sand, and grass for soil on top.</summary>
    public static ViewMaterial[] Materials() =>
    [
        ViewMaterial.Hex("#3d3833", 0.9f),
        ViewMaterial.Hex("#8b8478", 0.85f),
        ViewMaterial.Hex("#7b5b3c", 0.9f),
        ViewMaterial.Hex("#dcbc7d", 0.9f),
        ViewMaterial.Hex("#5f6b3c", 0.85f),
    ];

    /// <inheritdoc/>
    public void Draw(World world, ViewFrame frame)
    {
        Ground? found = null;
        world.Query((Entity _, ref Ground g) => found ??= g);
        if (found is not { Live: GroundSession s })
        {
            frame.Hud.Text(frame.Width / 2f, frame.Height / 2f, "The land lab starts on its first tick", 22, Dim, HudAlign.Center);
            return;
        }

        GroundLab L = s.Lab;
        float dt = (float)System.Math.Min(frame.Dt, 0.1);
        if (!ReferenceEquals(L, shown))
        {
            shown = L;
            cam.Cut();
            frame.Replace("ground-land", Mesh(L));
            L.Dirty = null;
        }

        frame.Mood = "day";
        frame.DayTime = 0.2f;
        Craft c = L.Craft;
        double probe = c.P.Y + 1;
        cam.Aim(c, (x, z) => L.Ground(x, probe, z), frame, dt);
        // in or near a tunnel: keep the camera under the roof over where it is, and above the floor there
        Vector3 cp = frame.CameraPosition;
        double roof = System.Math.Min(L.Ceil(c.P.X, c.P.Y + 0.5, c.P.Z), L.Ceil(cp.X, c.P.Y + 0.5, cp.Z));
        if (!double.IsPositiveInfinity(roof))
        {
            float floor = (float)L.Ground(cp.X, c.P.Y + 1, cp.Z) + 0.5f;
            frame.CameraPosition = cp with { Y = MathF.Max(floor, MathF.Min(cp.Y, (float)roof - 0.4f)) };
        }

        if (L.Dirty is not null)
        {
            frame.Replace("ground-land", Mesh(L));
            L.Dirty = null;
        }

        frame.Draw(frame.Mesh("ground-land", () => Mesh(L)), Matrix4x4.Identity, Materials());
        DrawWater(L, frame);
        DrawCraft(L, frame);
        DrawFoes(L, frame);
        DrawBands(L, frame);
        DrawHud(s, frame);
    }

    /// <summary>The land as a mesh: the top surface over the column centres, and every run of solid in a column with a void as a block.</summary>
    /// <param name="L">The lab.</param>
    public static ViewMesh Mesh(GroundLab L)
    {
        Koto.Physics.Land land = L.Land;
        const int n = GroundLab.N;
        var v = new float[n * n * 8];
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
            {
                float hl = (float)land.ColumnTop(i - 1, j), hr = (float)land.ColumnTop(i + 1, j);
                float hd = (float)land.ColumnTop(i, j - 1), hu = (float)land.ColumnTop(i, j + 1);
                var nrm = Vector3.Normalize(new Vector3(hl - hr, 2, hd - hu));
                int o = ((j * n) + i) * 8;
                v[o] = i + 0.5f;
                v[o + 1] = (float)land.ColumnTop(i, j);
                v[o + 2] = j + 0.5f;
                v[o + 3] = nrm.X;
                v[o + 4] = nrm.Y;
                v[o + 5] = nrm.Z;
                v[o + 6] = i / 8f;
                v[o + 7] = j / 8f;
            }
        }

        var slots = new List<uint>[5];
        for (int s = 0; s < 5; s++)
        {
            slots[s] = [];
        }

        for (int j = 0; j < n - 1; j++)
        {
            for (int i = 0; i < n - 1; i++)
            {
                uint a = (uint)((j * n) + i), b = a + 1, c = a + n, d = c + 1;
                byte m = land.TopMaterial(i, j);
                float steep = MathF.Max(MathF.Abs(v[(a * 8) + 1] - v[(d * 8) + 1]), MathF.Abs(v[(b * 8) + 1] - v[(c * 8) + 1]));
                int slot = m == GroundLab.Soil ? (steep > 0.8f ? GroundLab.Soil : 4) : System.Math.Min((int)m, 3);
                slots[slot].AddRange([a, c, b, b, c, d]);
            }
        }

        var builder = new MeshBuilder("ground-land");
        for (int s = 0; s < 5; s++)
        {
            builder.Raw(s, v, [.. slots[s]]);
        }

        // around tunnels: the solid of every column with a void, and of its neighbours (the tunnel's walls), as blocks
        // kept just under the smooth surface, so a tunnel reads from inside and nothing pokes through from outside
        var near = new bool[n * n];
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
            {
                if (land.VoidCount(i, j) == 0)
                {
                    continue;
                }

                for (int dj = -1; dj <= 1; dj++)
                {
                    for (int di = -1; di <= 1; di++)
                    {
                        int x = i + di, z = j + dj;
                        if (x >= 0 && z >= 0 && x < n && z < n)
                        {
                            near[(z * n) + x] = true;
                        }
                    }
                }
            }
        }

        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
            {
                if (!near[(j * n) + i])
                {
                    continue;
                }

                double clip = double.MaxValue;
                for (int dj = -1; dj <= 1; dj++)
                {
                    for (int di = -1; di <= 1; di++)
                    {
                        clip = System.Math.Min(clip, land.ColumnTop(i + di, j + dj));
                    }
                }

                int count = land.SpanCount(i, j);
                for (int k = 1; k < count; k++)
                {
                    (double lo, double hi, byte m) = land.Span(i, j, k);
                    hi = System.Math.Min(hi, clip - 0.05);
                    if (hi - lo < 0.01)
                    {
                        continue;
                    }

                    float h = (float)(hi - lo);
                    builder.Box(System.Math.Min((int)m, 3), new Vector3(1, h, 1), Matrix4x4.CreateTranslation(i + 0.5f, (float)lo + (h / 2), j + 0.5f));
                }
            }
        }

        return builder.Build();
    }

    private void DrawWater(GroundLab L, ViewFrame f)
    {
        waterCheck -= f.Dt;
        if (waterCheck <= 0)
        {
            waterCheck = 0.1;
            Water w = L.Water;
            var b = new MeshBuilder("ground-water");
            ReadOnlySpan<double> depth = w.Depths, ground = w.Ground;
            for (int j = 0; j < w.Nz; j++)
            {
                for (int i = 0; i < w.Nx; i++)
                {
                    int k = (j * w.Nx) + i;
                    if (depth[k] < 0.02)
                    {
                        continue;
                    }

                    float y = (float)(ground[k] + depth[k]);
                    b.Quad(0, Matrix4x4.Identity, new(i, y, j), new(i, y, j + 1), new(i + 1, y, j + 1), new(i + 1, y, j), Vector3.UnitY);
                }
            }

            f.Replace("ground-water", b.Build());
        }

        if (f.Meshes.TryGetValue("ground-water", out ViewMesh? mesh) && mesh.Indices.Length > 0)
        {
            f.DrawUnshadowed(mesh, Matrix4x4.Identity, new ViewMaterial(new Vector4(ViewMaterial.Srgb("#2a6c86"), 1), 0.08f, 0.1f));
        }
    }

    private static Quaternion Q(Quatd q) => new((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);

    private static void DrawCraft(GroundLab L, ViewFrame f)
    {
        Craft c = L.Craft;
        CraftSpec spec = c.Spec;
        ViewMaterial[] mats = Models.CraftMaterials(Pilot.Mass);
        Matrix4x4 body = Matrix4x4.CreateFromQuaternion(Q(c.Q)) * Matrix4x4.CreateTranslation(OverlandView.V(c.P));
        f.Draw(f.Mesh($"craft-{spec.Kind}", () => Models.CraftBody(spec)), body, mats);
        ViewMesh wheel = f.Mesh($"wheel-{spec.Radius}", () => Models.Wheel(spec.Radius));
        for (int i = 0; i < spec.Wheels.Length && i < c.Wheels.Length; i++)
        {
            double[] wd = spec.Wheels[i];
            Wheel w = c.Wheels[i];
            Matrix4x4 local = Matrix4x4.CreateRotationX((float)w.Spin) *
                Matrix4x4.CreateRotationY(wd[3] > 0 ? (float)c.SteerAngle : 0) *
                Matrix4x4.CreateTranslation((float)wd[0], (float)(wd[1] - (spec.Rest - w.Comp)), (float)wd[2]);
            f.Draw(wheel, local * body, mats);
        }

        f.Asset(Models.PilotModel, f.Mesh("pilot-stand-in", Models.PilotStandIn), Models.PilotSeat(spec) * body, Models.PilotStandInMaterials());
        Vec3d hp = c.P + c.Q.Rotate(new Vec3d(0, 0.6, 2.2));
        Vec3d hd = c.Q.Rotate(new Vec3d(0, -0.07, 1));
        f.Lights.Add(new ViewLight(OverlandView.V(hp), new Vector3(1, 0.94f, 0.82f), 30f, 60f, OverlandView.V(hd), 0.5f));
    }

    private static void DrawFoes(GroundLab L, ViewFrame f)
    {
        ViewMesh ball = f.Mesh("ball", Models.Ball);
        foreach (GroundFoe e in L.Foes)
        {
            f.Draw(ball, Matrix4x4.CreateScale((float)GroundLab.FoeR) * Matrix4x4.CreateTranslation(OverlandView.V(e.P)), ViewMaterial.Hex("#4a2a2a", 0.5f), ViewMaterial.Glow("#ff6a3a", 1.5f));
        }
    }

    /// <summary>Where g is a whole band, a glowing line across the arena.</summary>
    private static void DrawBands(GroundLab L, ViewFrame f)
    {
        foreach (double gEarth in Bands)
        {
            double x = BandX(gEarth);
            var b = new MeshBuilder("band");
            for (int j = 2; j < GroundLab.N - 2; j += 2)
            {
                float y0 = (float)L.Land.Surface(x, j) + 0.15f, y1 = (float)L.Land.Surface(x, j + 2) + 0.15f;
                b.Quad(0, Matrix4x4.Identity, new((float)x - 0.15f, y0, j), new((float)x - 0.15f, y1, j + 2), new((float)x + 0.15f, y1, j + 2), new((float)x + 0.15f, y0, j), Vector3.UnitY);
            }

            f.DrawUnshadowed(f.Mesh($"band-{gEarth}", () => b.Build()), Matrix4x4.Identity, ViewMaterial.Glow(gEarth >= 1 ? "#ffb347" : "#9fd8ff", 2.5f));
        }
    }

    private static double BandX(double gEarth)
    {
        double a = System.Math.Log10(GroundField.Pole), b = System.Math.Log10(GroundField.Rim);
        double t = (System.Math.Log10(gEarth) - a) / (b - a);
        return GroundField.From + (t * (GroundField.To - GroundField.From));
    }

    private static void DrawHud(GroundSession s, ViewFrame f)
    {
        GroundLab L = s.Lab;
        Hud hud = f.Hud;
        float w = f.Width, h = f.Height;
        Craft c = L.Craft;
        double g = GroundField.GAt(c.P.X) / GroundField.G0;
        double speed = System.Math.Sqrt((c.V.X * c.V.X) + (c.V.Z * c.V.Z));
        bool tunnel = !double.IsPositiveInfinity(L.Ceil(c.P.X, c.P.Y, c.P.Z));
        hud.Rect(16, 16, 380, 112, Panel);
        hud.Text(28, 26, $"LIVING LAND   g here {g:0.00} g{(tunnel ? "   IN A TUNNEL" : "")}", 18, Ink);
        hud.Text(28, 52, $"{speed:F0} m/s   hold {L.Hold:F1} m3   water {L.Water.Volume():F0} m3", 14, Dim);
        double err = L.LedgerError();
        hud.Text(28, 74, L.Conserve ? $"ledger {(System.Math.Abs(err) < 1e-6 ? "exact" : $"off by {err:F6} m3")}" : $"conjured {L.Conjured:F1} m3", 14, Dim);
        hud.Text(28, 96, $"{L.Log.Count} casts = {L.Log.Count * 21} bytes on the wire", 14, Dim);

        // the kit
        (string Button, string Name, string Hex)[] kit =
        [
            ("Y", "Ramp", "#e0533d"), ("LB", "Fill", "#e0533d"), ("RB", "Pour", "#e0533d"), ("B", "Trench", "#5ec8d8"), ("X", "Bore", "#5ec8d8"),
        ];
        float slotW = 150, x0 = (w - (slotW * 5) - 40) / 2, y0 = h - 74;
        double now = L.Steps * GroundLab.Dt;
        for (int k = 0; k < kit.Length; k++)
        {
            (string button, string name, string hex) = kit[k];
            float x = x0 + (k * (slotW + 10));
            bool lit = s.LastCast.Kind == name.ToLowerInvariant() && now - s.LastCast.At < 0.6;
            var col = new Vector4(ViewMaterial.Srgb(hex), 1);
            hud.Rect(x, y0, slotW, 48, lit ? col with { W = 0.5f } : Panel);
            hud.Rect(x, y0, slotW, 4, col);
            hud.Text(x + 12, y0 + 16, $"{button}  {name}", 17, Ink);
        }

        hud.Text(w / 2, h - 14, "RT/LT drive  LS steer  A hop  d-pad left/right: heavier/lighter g  View: right yourself  Start: reset", 12, Dim, HudAlign.Center);
    }
}
