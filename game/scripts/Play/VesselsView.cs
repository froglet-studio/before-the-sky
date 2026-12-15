using System.Numerics;
using BeforeTheSky.Labs;
using BeforeTheSky.Sim;
using Koto.Core.Ecs;
using Koto.Math;
using Koto.Runtime.View;

namespace BeforeTheSky.Play;

/// <summary>
/// What the player sees of the vessel kits lab: the land and water, the vessel in its own colours, the fields its casts
/// left glowing on the ground, the practice rigs, the crystal spires, a flash for each cast, hit and reaction, and a
/// HUD with the four slots in Cosmic Shore's order, the crystals in each tank and the reactions found. It keeps only
/// presentation state; the lab never sees it.
/// </summary>
public sealed class VesselsView : IGameView
{
    private static readonly Vector4 Ink = new(0.93f, 0.95f, 0.98f, 1);
    private static readonly Vector4 Dim = new(0.93f, 0.95f, 0.98f, 0.62f);
    private static readonly Vector4 Panel = new(0.04f, 0.05f, 0.08f, 0.72f);
    private readonly ChaseCam cam = new();
    private readonly List<(Vector3 At, Vector3 To, float R, string Hex, float Life, float Age, int Kind)> fx = [];
    private readonly List<(string Text, string Hex, float Age)> toasts = [];
    private KitLab? shown;
    private float[]? landShape;
    private double landCheck;
    private int etherSeen = -1;
    private double etherCheck;
    private long feedSeen;

    /// <inheritdoc/>
    public void Draw(World world, ViewFrame frame)
    {
        Vessels? found = null;
        world.Query((Entity _, ref Vessels g) => found ??= g);
        if (found is not { Live: VesselsSession s })
        {
            frame.Hud.Text(frame.Width / 2f, frame.Height / 2f, "The vessel lab starts on its first tick", 22, Dim, HudAlign.Center);
            return;
        }

        KitLab L = s.Lab;
        float dt = (float)System.Math.Min(frame.Dt, 0.1);
        if (!ReferenceEquals(L, shown))
        {
            shown = L;
            landShape = null;
            etherSeen = -1;
            fx.Clear();
            cam.Cut();
            feedSeen = s.FeedCount;
            toasts.Add(($"{L.Vessel.Name}: {L.Vessel.Text}", L.Vessel.Glow, 0));
        }

        Events(s, frame);
        frame.Mood = "day";
        frame.DayTime = 0.15f;
        cam.Aim(L.Craft, L.Land.H, frame, dt);
        DrawLand(L, frame);
        DrawEther(L, frame);
        DrawCraft(L, frame);
        DrawRigs(L, frame);
        DrawSpires(L, frame);
        DrawFx(L, frame, dt);
        DrawHud(s, frame, dt);
    }

    private void Events(VesselsSession s, ViewFrame frame)
    {
        long fresh = s.FeedCount - feedSeen;
        feedSeen = s.FeedCount;
        int from = (int)System.Math.Max(0, s.Feed.Count - System.Math.Min(fresh, s.Feed.Count));
        Craft c = s.Lab.Craft;
        var at = new Vector3((float)c.P.X, (float)c.P.Y, (float)c.P.Z);
        for (int i = from; i < s.Feed.Count; i++)
        {
            KitEvent e = s.Feed[i];
            var p = new Vector3((float)e.X, (float)e.Y, (float)e.Z);
            string hex = KitRules.ElementHex(e.El);
            switch (e.Kind)
            {
                case "cast":
                    cam.Kick += 4;
                    fx.Add((p, OverlandView.V(e.To), (float)System.Math.Max(e.N, 4), hex, 0.7f, 0, 0));
                    if (e.Text is "bolt" or "harpoon" && e.To != default)
                    {
                        fx.Add((at + new Vector3(0, 1, 0), OverlandView.V(e.To), 0.12f, hex, 0.35f, 0, 1));
                    }

                    break;
                case "fold":
                    fx.Add((p + new Vector3(0, 1, 0), OverlandView.V(e.To) + new Vector3(0, 1, 0), 0.25f, hex, 0.6f, 0, 1));
                    cam.Cut();
                    break;
                case "hit":
                    fx.Add((p + new Vector3(0, 1.2f, 0), default, 1.2f, "#ffe7a8", 0.3f, 0, 2));
                    break;
                case "down":
                    cam.Shake = System.Math.Min(1.2f, cam.Shake + 0.25f);
                    fx.Add((p, default, 6, "#ffb347", 0.6f, 0, 0));
                    break;
                case "react":
                    cam.Shake = System.Math.Min(1.2f, cam.Shake + 0.4f);
                    fx.Add((p, default, (float)System.Math.Max(e.N, 8), hex, 1.0f, 0, 0));
                    toasts.Add(($"{e.Name}: {e.Text}", hex, 0));
                    break;
                case "spring":
                    cam.Kick += 8;
                    fx.Add((p, default, 5, "#ffffff", 0.5f, 0, 0));
                    break;
                case "take":
                    fx.Add((p + new Vector3(0, 3, 0), default, 3, hex, 0.6f, 0, 2));
                    break;
                case "swap":
                    toasts.Add(($"{e.Name}: {e.Text}", s.Lab.Vessel.Glow, 0));
                    break;
                case "no":
                    toasts.Add((e.Text ?? "No crystal", "#ff8a7a", 0));
                    break;
                default:
                    break;
            }
        }

        _ = frame;
    }

    private void DrawLand(KitLab L, ViewFrame f)
    {
        landCheck -= f.Dt;
        if (landShape is null || (landCheck <= 0 && !landShape.AsSpan().SequenceEqual(L.Land.Hts)))
        {
            f.Replace("kits-land", Models.Land(L.Land));
            landShape = (float[])L.Land.Hts.Clone();
        }

        if (landCheck <= 0)
        {
            landCheck = 0.1;
        }

        f.Draw(f.Mesh("kits-land", () => Models.Land(L.Land)), Matrix4x4.Identity, Models.LandMaterials());
        ViewMesh water = f.Mesh("water", static () => new MeshBuilder("water").Quad(0, Matrix4x4.Identity, new(-400, 0, -400), new(-400, 0, 912), new(912, 0, 912), new(912, 0, -400), Vector3.UnitY).Build());
        f.DrawUnshadowed(water, Matrix4x4.CreateTranslation(0, (float)L.Land.Water, 0), new ViewMaterial(new Vector4(ViewMaterial.Srgb("#1d4a5c"), 1), 0.08f, 0.1f));
    }

    /// <summary>The fields on the ground: one glowing tile per cell for its strongest element, in three strengths.</summary>
    private void DrawEther(KitLab L, ViewFrame f)
    {
        etherCheck -= f.Dt;
        KitEther E = L.Ether;
        if (E.Version != etherSeen && etherCheck <= 0)
        {
            etherSeen = E.Version;
            etherCheck = 0.1;
            var b = new MeshBuilder("kits-ether");
            Land land = L.Land;
            float h = (float)Land.Cell / 2;
            foreach (int k in E.List)
            {
                int best = -1;
                double bv = 0.05;
                for (int e = 0; e < 4; e++)
                {
                    double v = E.F(KitRules.Order[e])[k];
                    if (v > bv)
                    {
                        bv = v;
                        best = e;
                    }
                }

                if (best < 0)
                {
                    continue;
                }

                int level = bv > 0.9 ? 2 : bv > 0.4 ? 1 : 0;
                float x = (float)(k % Land.N * Land.Cell), z = (float)(k / Land.N * Land.Cell);
                Vector3 Corner(float dx, float dz) => new(x + dx, (float)land.H(x + dx, z + dz) + 0.12f, z + dz);
                b.Quad((best * 3) + level, Matrix4x4.Identity, Corner(-h, -h), Corner(-h, h), Corner(h, h), Corner(h, -h), Vector3.UnitY);
            }

            f.Replace("kits-ether", b.Build());
        }

        if (f.Meshes.TryGetValue("kits-ether", out ViewMesh? mesh) && mesh.Indices.Length > 0)
        {
            var mats = new ViewMaterial[12];
            for (int e = 0; e < 4; e++)
            {
                for (int l = 0; l < 3; l++)
                {
                    mats[(e * 3) + l] = ViewMaterial.Glow(KitRules.ElementHex(KitRules.Order[e]), 0.5f + (l * 1.1f));
                }
            }

            f.DrawUnshadowed(mesh, Matrix4x4.Identity, mats);
        }
    }

    private static Quaternion Q(Quatd q) => new((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);

    private static void DrawCraft(KitLab L, ViewFrame f)
    {
        Craft c = L.Craft;
        CraftSpec spec = c.Spec;
        VesselDef v = L.Vessel;
        ViewMaterial[] mats =
        [
            ViewMaterial.Hex("#1c1a1c", 0.45f, 0.6f),
            ViewMaterial.Hex(v.Hull, 0.3f, 0.45f),
            ViewMaterial.Hex("#9a9aa2", 0.3f, 0.9f),
            ViewMaterial.Hex("#121112", 0.92f),
            ViewMaterial.Glow(v.Glow, L.ClampLeft > 0 || L.SurgeLeft > 0 ? 9f : 3f),
            ViewMaterial.Hex("#101820", 0.05f, 0.2f),
            ViewMaterial.Glow(v.Trim, 5f),
            ViewMaterial.Glow("#fff2d8", 6f),
        ];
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
        if (L.TetherRig >= 0)
        {
            KitRig r = L.Rigs[L.TetherRig];
            ViewMesh line = new MeshBuilder("tether").Tube(0, OverlandView.V(c.P), new Vector3((float)r.X, (float)r.Y + 1, (float)r.Z), 0.08f, 6, Matrix4x4.Identity).Build();
            f.DrawUnshadowed(line, Matrix4x4.Identity, ViewMaterial.Glow(KitRules.ElementHex('C'), 6f));
        }
    }

    private static void DrawRigs(KitLab L, ViewFrame f)
    {
        ViewMesh rig = f.Mesh("kits-rig", static () => new MeshBuilder("kits-rig")
            .Box(0, new Vector3(2.2f, 1.1f, 3.2f), Matrix4x4.CreateTranslation(0, 0.8f, 0))
            .Box(1, new Vector3(1.2f, 0.5f, 1.2f), Matrix4x4.CreateTranslation(0, 1.6f, -0.2f))
            .Build());
        foreach (KitRig r in L.Rigs)
        {
            if (!r.Alive)
            {
                continue;
            }

            float hurt = 1 - (float)(r.Hp / KitRules.RigHp);
            Matrix4x4 at = Matrix4x4.CreateRotationY((float)(r.Ang + (r.W > 0 ? 0 : System.Math.PI))) * Matrix4x4.CreateTranslation((float)r.X, (float)r.Y, (float)r.Z);
            f.Draw(rig, at, ViewMaterial.Hex("#6b6f78", 0.7f, 0.3f), ViewMaterial.Glow(r.Stuck > 0 ? KitRules.ElementHex('S') : "#ff6a3a", 1.5f + (hurt * 5)));
        }
    }

    private static void DrawSpires(KitLab L, ViewFrame f)
    {
        ViewMesh spire = f.Mesh("spire", Models.Spire);
        foreach (KitSpire s in L.Spires)
        {
            Matrix4x4 at = Matrix4x4.CreateScale(0.6f) * Matrix4x4.CreateTranslation((float)s.X, (float)s.Y, (float)s.Z);
            f.Draw(spire, at, s.Ready ? ViewMaterial.Glow(KitRules.ElementHex(s.El), 3f) : ViewMaterial.Hex("#3a3d44", 0.6f));
        }
    }

    private void DrawFx(KitLab L, ViewFrame f, float dt)
    {
        ViewMesh ring = f.Mesh("ring", () => Models.GroundRing(false));
        ViewMesh ball = f.Mesh("ball", Models.Ball);
        for (int i = fx.Count - 1; i >= 0; i--)
        {
            (Vector3 at, Vector3 to, float r, string hex, float life, float age, int kind) = fx[i];
            age += dt;
            if (age >= life)
            {
                fx.RemoveAt(i);
                continue;
            }

            fx[i] = (at, to, r, hex, life, age, kind);
            float u = age / life;
            switch (kind)
            {
                case 0:
                    float g = (float)L.Land.H(at.X, at.Z) + 0.3f;
                    f.DrawUnshadowed(ring, Matrix4x4.CreateScale(r * (0.3f + (0.7f * u))) * Matrix4x4.CreateTranslation(at.X, g, at.Z), ViewMaterial.Glow(hex, 6 * (1 - u)));
                    break;
                case 1:
                    ViewMesh line = new MeshBuilder("fx-line").Tube(0, at, to, r * (1 - u), 6, Matrix4x4.Identity).Build();
                    f.DrawUnshadowed(line, Matrix4x4.Identity, ViewMaterial.Glow(hex, 8 * (1 - u)));
                    break;
                default:
                    f.DrawUnshadowed(ball, Matrix4x4.CreateScale(r * 0.4f * (1 + u)) * Matrix4x4.CreateTranslation(at), ViewMaterial.Glow(hex, 6 * (1 - u)));
                    break;
            }
        }
    }

    private void DrawHud(VesselsSession s, ViewFrame f, float dt)
    {
        KitLab L = s.Lab;
        Koto.Runtime.View.Hud hud = f.Hud;
        float w = f.Width, h = f.Height;

        // the vessel
        hud.Rect(16, 16, 430, 62, Panel);
        hud.Text(28, 26, $"{L.Vessel.Name.ToUpperInvariant()}   (A: next vessel)", 20, new Vector4(ViewMaterial.Srgb(L.Vessel.Glow), 1));
        double speed = System.Math.Sqrt((L.Craft.V.X * L.Craft.V.X) + (L.Craft.V.Z * L.Craft.V.Z));
        hud.Text(28, 52, $"{speed:F0} m/s   rigs down {L.Rigs.Count(static r => !r.Alive)}   dmg {L.Ledger.Dmg:F0}{(L.Free ? "   FREE CRYSTALS" : "")}", 14, Dim);

        // the four slots, in Cosmic Shore's order, with the button, the ability and the tank
        string[] buttons = ["X", "Y", "B", "LB"];
        float slotW = 210, x0 = (w - (slotW * 4) - 30) / 2, y0 = h - 104;
        for (int e = 0; e < 4; e++)
        {
            char el = KitRules.Order[e];
            AbilityDef a = L.Vessel.Kit[el];
            var col = new Vector4(ViewMaterial.Srgb(KitRules.ElementHex(el)), 1);
            float x = x0 + (e * (slotW + 10));
            hud.Rect(x, y0, slotW, 84, Panel);
            hud.Rect(x, y0, slotW, 4, col);
            hud.Text(x + 12, y0 + 14, $"{buttons[e]}  {a.Name}", 18, Ink);
            hud.Text(x + 12, y0 + 40, KitRules.ElementName(el), 13, col);
            for (int k = 0; k < KitRules.Tank; k++)
            {
                bool full = L.Free || k < L.Tanks[e];
                hud.Rect(x + 12 + (k * 22), y0 + 62, 16, 10, full ? col : new Vector4(1, 1, 1, 0.15f));
            }
        }

        // the reactions found
        float rx = w - 290, ry = 16;
        hud.Rect(rx, ry, 274, 30 + (KitRules.Reactions.Count * 22), Panel);
        hud.Text(rx + 12, ry + 10, $"REACTIONS FOUND  {s.Found.Count}/{KitRules.Reactions.Count}", 14, Ink);
        int i = 0;
        foreach ((string key, ReactionDef rd) in KitRules.Reactions)
        {
            bool got = s.Found.Contains(key);
            string pair = $"{KitRules.ElementName(key[0])[0]} on {KitRules.ElementName(key[2])[0]}";
            hud.Text(rx + 12, ry + 34 + (i * 22), got ? $"{pair}  {rd.Name}" : $"{pair}  ?", 13, got ? new Vector4(ViewMaterial.Srgb(KitRules.ElementHex(key[0])), 1) : Dim);
            i++;
        }

        // toasts: newest at the top, each for four seconds
        for (int t = toasts.Count - 1; t >= 0; t--)
        {
            (string text, string hex, float age) = toasts[t];
            age += dt;
            if (age > 4)
            {
                toasts.RemoveAt(t);
                continue;
            }

            toasts[t] = (text, hex, age);
        }

        float ty = 96;
        for (int t = toasts.Count - 1; t >= 0 && t >= toasts.Count - 3; t--)
        {
            (string text, string hex, float age) = toasts[t];
            float a = System.Math.Clamp(4 - age, 0, 1);
            hud.Text(w / 2, ty, text, 16, new Vector4(ViewMaterial.Srgb(hex), a), HudAlign.Center);
            ty += 24;
        }

        hud.Text(w / 2, h - 14, "RT/LT drive  LS steer  RB handbrake  View: right yourself  d-pad down: free crystals  Start: new country", 12, Dim, HudAlign.Center);
    }
}
