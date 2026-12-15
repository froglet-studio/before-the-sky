using System.Numerics;
using BeforeTheSky.Sim;
using Koto.Core.Ecs;
using Koto.Math;
using Koto.Runtime.View;

namespace BeforeTheSky.Play;

/// <summary>
/// What the player sees of an <see cref="Overland"/> mission: the land, water, the craft (with the pilot in it), foes,
/// posts, marks, shells and spires, a chase camera ported from the prototype's <c>cameraChase</c>, and the HUD. It
/// keeps only presentation state (the camera's easing, the land's last shape, banners); the sim never sees it.
/// </summary>
public sealed class OverlandView : IGameView
{
    private readonly OverlandHud hud = new();
    private Vector3 camPos, camLook;
    private bool camSet;
    private float fov = 62, fovKick, lookYaw, lookPitch, shake;
    private double t, landCheck;
    private float[]? landShape;
    private Mission? shown;
    private long feedSeen, lastTick;
    private readonly Dictionary<int, int> boulderVersions = [];
    private Vec3d lead;

    /// <inheritdoc/>
    public void Draw(World world, ViewFrame frame)
    {
        Overland? found = null;
        world.Query((Entity _, ref Overland g) => found ??= g);
        if (found is not { Live: OverlandSession s })
        {
            frame.Hud.Text(frame.Width / 2f, frame.Height / 2f, "No mission: add an Overland component to an entity", 22, new Vector4(1, 1, 1, 0.8f), HudAlign.Center);
            return;
        }

        DrawSession(s, frame);
    }

    /// <summary>
    /// Draw a session: the land and everything on it from its craft's chase camera, then the HUD. The craft and the
    /// camera are drawn <see cref="ViewFrame.Alpha"/> of a tick ahead along the craft's velocity, so the 120 Hz sim
    /// looks smooth at any frame rate.
    /// </summary>
    /// <param name="s">The session.</param>
    /// <param name="frame">The frame.</param>
    /// <param name="overlay">Draws more into the frame before the HUD (other players' craft, their names), given the
    /// camera's view-projection.</param>
    public void DrawSession(OverlandSession s, ViewFrame frame, Action<ViewFrame, Matrix4x4>? overlay = null)
    {
        Mission m = s.M;
        lead = m.Over ? Vec3d.Zero : m.Craft.V * (System.Math.Clamp(frame.Alpha, 0, 1) / Koto.Sim.SimLayer.TickHz * s.Pace);
        float dt = (float)System.Math.Min(frame.Dt, 0.1);
        t += dt;
        if (!ReferenceEquals(m, shown))
        {
            shown = m;
            camSet = false;
            landShape = null;
            boulderVersions.Clear();
            hud.NewMission(m, s.Runs);
        }

        if (m.Tick - lastTick > 30)
        {
            // many ticks since the last frame (a step by hand, a hitch): put the camera where it would have eased to
            camSet = false;
        }

        lastTick = m.Tick;
        Events(s, frame);
        // the day runs from noon to night across the beats the mission gives: nightfall is when time runs out
        frame.Mood = m.Weather == "storm" ? "storm" : "day";
        frame.DayTime = (float)System.Math.Clamp(1 - (m.Clock / s.DayLength), 0, 1);
        Camera(m, frame, dt);
        DrawLand(m, frame);
        DrawCraft(m.Craft, m.Pilot, frame, lead, true);
        DrawFoes(m, frame);
        DrawPosts(m, frame);
        DrawZones(m, frame);
        DrawBits(m, frame);
        DrawOre(s.Shape, frame);
        DrawWorkshops(m, s.Shape, frame);
        Matrix4x4 vp = Matrix4x4.CreateLookAt(frame.CameraPosition, frame.CameraTarget, Vector3.UnitY) *
            Matrix4x4.CreatePerspectiveFieldOfView(frame.FovY, frame.Width / (float)System.Math.Max(1, frame.Height), 0.3f, frame.Far);
        overlay?.Invoke(frame, vp);
        hud.Draw(s, frame, vp, dt);
    }

    private void Events(OverlandSession s, ViewFrame frame)
    {
        long fresh = s.FeedCount - feedSeen;
        feedSeen = s.FeedCount;
        int from = (int)System.Math.Max(0, s.Feed.Count - System.Math.Min(fresh, s.Feed.Count));
        for (int i = from; i < s.Feed.Count; i++)
        {
            SimEvent e = s.Feed[i];
            switch (e.Kind)
            {
                case EventKind.Hurt or EventKind.Downbeat when e.N > 0:
                    shake = System.Math.Min(1.2f, shake + 0.5f);
                    break;
                case EventKind.Boost or EventKind.Turbo or EventKind.Dash:
                    fovKick += 8;
                    break;
                case EventKind.Slam or EventKind.Stomp:
                    shake = System.Math.Min(1.2f, shake + 0.35f);
                    fovKick += 4;
                    break;
                default:
                    break;
            }

            hud.Event(s.M, e);
        }

        _ = frame;
    }

    private void Camera(Mission m, ViewFrame f, float dt)
    {
        Craft c = m.Craft;
        Vector3 p = V(c.P + lead);
        float lx = f.Input.Axis("look_x"), ly = f.Input.Axis("look_y");
        lx = MathF.Abs(lx) > 0.2f ? lx : 0;
        ly = MathF.Abs(ly) > 0.2f ? ly : 0;
        lookYaw += ((lx * MathF.PI * 0.95f) - lookYaw) * (1 - MathF.Exp(-dt * 8));
        lookPitch += (-ly - lookPitch) * (1 - MathF.Exp(-dt * 8));
        float speed = (float)System.Math.Sqrt((c.V.X * c.V.X) + (c.V.Z * c.V.Z));
        Vec3d fwd = c.Q.Rotate(Vec3d.Forward);
        float hx = (float)fwd.X, hz = (float)fwd.Z;

        // aim along the motion when moving fast, along the nose when slow
        if (speed > 6)
        {
            float k = System.Math.Clamp((speed - 6) / 12, 0, 0.6f);
            hx = (hx * (1 - k)) + ((float)c.V.X / speed * k);
            hz = (hz * (1 - k)) + ((float)c.V.Z / speed * k);
        }

        float hl = MathF.Max(1e-4f, MathF.Sqrt((hx * hx) + (hz * hz)));
        hx /= hl;
        hz /= hl;
        if (MathF.Abs(lookYaw) > 0.001f)
        {
            float cy = MathF.Cos(lookYaw), sy = MathF.Sin(lookYaw);
            (hx, hz) = ((hx * cy) + (hz * sy), (-hx * sy) + (hz * cy));
        }

        float half = (float)c.Spec.Half.Z;
        float dist = 7.5f + half + (speed * 0.09f);
        float height = 2.8f + (half * 0.4f) + ((float)c.Spec.Rest * 0.8f) + (speed * 0.03f) + (lookPitch * 4);
        var want = new Vector3(p.X - (hx * dist), p.Y + height, p.Z - (hz * dist));
        float floor = (float)m.Land.H(want.X, want.Z) + 1.6f;
        want.Y = MathF.Max(want.Y, floor);
        if (c.Flipped || c.Air > 0.5)
        {
            want.Y = MathF.Max(want.Y, p.Y + 3);
        }

        var look = new Vector3(p.X + (hx * 5), p.Y + 1.1f, p.Z + (hz * 5));
        if (!camSet)
        {
            camPos = want;
            camLook = look;
            camSet = true;
        }

        camPos = Vector3.Lerp(camPos, want, 1 - MathF.Exp(-dt * 5));
        camLook = Vector3.Lerp(camLook, look, 1 - MathF.Exp(-dt * 10));
        float wantFov = 60 + (System.Math.Clamp(speed / 40, 0, 1) * 12) + (c.Boost > 0 ? 8 : 0);
        fov += (wantFov - fov) * (1 - MathF.Exp(-dt * 3));
        fovKick *= MathF.Exp(-dt * 4);
        fov = MathF.Min(95, fov + (fovKick * dt * 8));
        shake = MathF.Max(0, shake - (dt * 2.2f));
        float s2 = shake * shake * 0.45f;
        var jitter = new Vector3(MathF.Sin((float)t * 71) * s2, MathF.Sin((float)t * 53 + 1) * s2, MathF.Sin((float)t * 61 + 2) * s2);
        f.CameraPosition = camPos + jitter;
        f.CameraTarget = camLook;

        // the prototype's fov is vertical degrees on three.js; the renderer takes radians
        f.FovY = fov * MathF.PI / 180;
    }

    private void DrawLand(Mission m, ViewFrame f)
    {
        // rebuild the land's mesh when it changes shape (quakes, casts), looking at most four times a second
        landCheck -= f.Dt;
        if (landShape is null || (landCheck <= 0 && !landShape.AsSpan().SequenceEqual(m.Land.Hts)))
        {
            f.Replace("land", Models.Land(m.Land));
            landShape = (float[])m.Land.Hts.Clone();
        }

        if (landCheck <= 0)
        {
            landCheck = 0.25;
        }

        ViewMesh land = f.Mesh("land", () => Models.Land(m.Land));
        f.Draw(land, Matrix4x4.Identity, Models.LandMaterials());
        ViewMesh water = f.Mesh("water", static () => new MeshBuilder("water").Quad(0, Matrix4x4.Identity, new(-400, 0, -400), new(-400, 0, 912), new(912, 0, 912), new(912, 0, -400), Vector3.UnitY).Build());
        f.DrawUnshadowed(water, Matrix4x4.CreateTranslation(0, (float)m.Land.Water, 0), new ViewMaterial(new Vector4(ViewMaterial.Srgb("#1d4a5c"), 1), 0.08f, 0.1f));
    }

    /// <summary>Draw a craft with its pilot in it, <paramref name="ahead"/> along from where the sim has it.</summary>
    /// <param name="c">The craft.</param>
    /// <param name="pilot">Its pilot (the colours).</param>
    /// <param name="f">The frame.</param>
    /// <param name="ahead">How far to draw it from its position (the frame's share of a tick, along its velocity).</param>
    /// <param name="headlights">Light the way ahead (the player's own craft).</param>
    public static void DrawCraft(Craft c, Pilot pilot, ViewFrame f, Vec3d ahead, bool headlights)
    {
        CraftSpec spec = c.Spec;
        ViewMaterial[] mats = Models.CraftMaterials(pilot);
        Matrix4x4 body = Matrix4x4.CreateFromQuaternion(Q(c.Q)) * Matrix4x4.CreateTranslation(V(c.P + ahead));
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

        if (c.Boost > 0)
        {
            f.DrawUnshadowed(f.Mesh($"flame-{spec.Kind}", () => Models.Flame(spec)), body, ViewMaterial.Glow(Models.ElementHex(Models.ElementOf(pilot)), 8f));
        }

        // the pilot, in the tub: the canon model when the private canon folder is there, a plain stand-in when not
        f.Asset(Models.PilotModel, f.Mesh("pilot-stand-in", Models.PilotStandIn), Models.PilotSeat(spec) * body, Models.PilotStandInMaterials());

        if (!headlights)
        {
            return;
        }

        Vec3d hp = c.P + ahead + c.Q.Rotate(new Vec3d(0, 0.6, 2.2));
        Vec3d hd = c.Q.Rotate(new Vec3d(0, -0.07, 1));
        f.Lights.Add(new ViewLight(V(hp), new Vector3(1, 0.94f, 0.82f), 30f, 60f, V(hd), 0.5f));
    }

    private void DrawFoes(Mission m, ViewFrame f)
    {
        foreach (Foe e in m.Foes)
        {
            if (!e.Alive)
            {
                continue;
            }

            FoeDef def = e.Def;
            float r = (float)def.R;
            float hover = def.Fly > 0 ? 0.35f * MathF.Sin(((float)t * 2.3f) + e.Id) : 0;
            float hurt = (float)System.Math.Clamp(e.Hit, 0, 1);
            Matrix4x4 at = Matrix4x4.CreateScale(r) * Matrix4x4.CreateRotationY((float)e.Yaw) * Matrix4x4.CreateTranslation((float)e.X, (float)e.Y + hover, (float)e.Z);
            if (e.Type == FoeType.BossFlyer)
            {
                at = Matrix4x4.CreateRotationY((float)t * 0.8f) * at;
            }

            f.Draw(f.Mesh($"foe-{e.Type}", () => Models.Foe(e.Type)), at, Models.FoeMaterials(e.Type, hurt));
            if (def.Boss || e.Type is FoeType.Heavy or FoeType.HeavyRig)
            {
                f.Lights.Add(new ViewLight(new Vector3((float)e.X, (float)e.Y + (r * 1.5f), (float)e.Z), ViewMaterial.Srgb(Models.FoeGlow(e.Type)), 6f, r * 5));
            }
        }
    }

    private void DrawPosts(Mission m, ViewFrame f)
    {
        ViewMesh post = f.Mesh("post", Models.PostBody), crystal = f.Mesh("crystal", Models.Crystal), cache = f.Mesh("cache", Models.Cache);
        ViewMesh ring = f.Mesh("ring", () => Models.GroundRing(false));
        foreach (Post p in m.Posts)
        {
            float y = (float)m.Land.H(p.X, p.Z);
            var at = Matrix4x4.CreateTranslation((float)p.X, y, (float)p.Z);
            if (p.Kind == "cache")
            {
                if (!p.Lit)
                {
                    f.Draw(cache, Matrix4x4.CreateRotationY((float)t * 0.8f) * at, ViewMaterial.Hex("#5a4a36", 0.7f), ViewMaterial.Glow("#5ec8d8", 3));
                }

                continue;
            }

            if (p.Kind is "nest" or "boss")
            {
                continue;
            }

            ViewMaterial stone = ViewMaterial.Hex("#4a4650", 0.85f);
            ViewMaterial glow = p.Lit ? ViewMaterial.Glow("#7ff3ff", 7) : ViewMaterial.Glow("#5ec8d8", 1.2f);
            f.Draw(post, at, stone, glow);
            f.Draw(crystal, Matrix4x4.CreateRotationY((float)t * (p.Lit ? 2.5f : 0.8f)) * Matrix4x4.CreateTranslation(0, 10 + (0.4f * MathF.Sin(((float)t * 1.7f) + p.Id)), 0) * at, glow);
            if (!p.Lit)
            {
                f.DrawUnshadowed(ring, Matrix4x4.CreateScale((float)Defs.PostR, 1, (float)Defs.PostR) * Matrix4x4.CreateTranslation((float)p.X, y + 0.25f, (float)p.Z), ViewMaterial.Glow("#5ec8d8", 2.5f));
            }

            f.Lights.Add(new ViewLight(new Vector3((float)p.X, y + 10, (float)p.Z), ViewMaterial.Srgb(p.Lit ? "#7ff3ff" : "#5ec8d8"), p.Lit ? 40 : 8, 24));
        }
    }

    private void DrawZones(Mission m, ViewFrame f)
    {
        ViewMesh solid = f.Mesh("ring", () => Models.GroundRing(false)), dashed = f.Mesh("ring-dashed", () => Models.GroundRing(true));
        ViewMesh disc = f.Mesh("disc", Models.Disc);
        foreach (Zone z in m.Zones)
        {
            float y = (float)m.Land.H(z.X, z.Z) + 0.3f;
            float r = (float)z.R;
            var at = Matrix4x4.CreateScale(r, 1, r) * Matrix4x4.CreateTranslation((float)z.X, y, (float)z.Z);
            ViewMaterial mark = z.Planted ? ViewMaterial.Glow("#ff3a2a", 4) : ViewMaterial.Glow("#ff9a3a", 2);
            f.DrawUnshadowed(z.Planted ? solid : dashed, at, mark);
            if (z.Planted && m.Beat.T > Defs.Beat - 1.2)
            {
                // the last second before the drum: the mark fills in
                float k = (float)((m.Beat.T - (Defs.Beat - 1.2)) / 1.2);
                f.DrawUnshadowed(disc, Matrix4x4.CreateScale(k, 1, k) * at * Matrix4x4.CreateTranslation(0, -0.05f, 0), new ViewMaterial(new Vector4(0.2f, 0.02f, 0.01f, 1), 0.9f, 0, ViewMaterial.Srgb("#ff3a2a"), 0.8f));
            }
        }
    }

    private void DrawBits(Mission m, ViewFrame f)
    {
        ViewMesh ball = f.Mesh("ball", Models.Ball);
        foreach (Shell s in m.Shells)
        {
            f.DrawUnshadowed(ball, Matrix4x4.CreateScale(0.5f) * Matrix4x4.CreateTranslation(ShellAt(m, s)), ViewMaterial.Glow(Models.ElementHex('T'), 8));
        }

        ViewMesh spire = f.Mesh("spire", Models.Spire);
        foreach (Spire s in m.Spires)
        {
            if (!s.Up)
            {
                continue;
            }

            float y = (float)m.Land.H(s.X, s.Z);
            f.Draw(spire, Matrix4x4.CreateTranslation((float)s.X, y - 0.3f, (float)s.Z), new ViewMaterial(new Vector4(ViewMaterial.Srgb("#6fd6ff") * 0.3f, 1), 0.15f, 0.1f, ViewMaterial.Srgb("#6fd6ff"), 1.5f));
        }

        foreach (Pod p in m.Pods)
        {
            if (!p.Up)
            {
                continue;
            }

            float y = (float)m.Land.H(p.X, p.Z);
            f.Draw(ball, Matrix4x4.CreateScale(0.9f, 1.2f, 0.9f) * Matrix4x4.CreateTranslation((float)p.X, y + 0.9f, (float)p.Z), ViewMaterial.Glow("#ff7a24", 3));
        }

        ViewMesh skyRing = f.Mesh("sky-ring", Models.SkyRing);
        foreach (Ring r in m.Rings)
        {
            f.DrawUnshadowed(skyRing, Matrix4x4.CreateRotationY((float)r.Yaw) * Matrix4x4.CreateTranslation((float)r.X, (float)r.Y, (float)r.Z), ViewMaterial.Glow("#f2c14e", 4));
        }
    }

    private void DrawOre(ShapePowers p, ViewFrame f)
    {
        ViewMaterial ore = new(new Vector4(ViewMaterial.Srgb("#8a5a3c"), 1), 0.32f, 0.75f, ViewMaterial.Srgb("#ff8a3a"), 0.25f);
        foreach (Boulder b in p.Boulders)
        {
            if (b.Cracked)
            {
                continue;
            }

            string key = $"boulder-{b.Id}";
            if (!boulderVersions.TryGetValue(b.Id, out int v) || v != b.Version)
            {
                f.Replace(key, b.Mesh());
                boulderVersions[b.Id] = b.Version;
            }

            f.Draw(f.Mesh(key, b.Mesh), Matrix4x4.CreateTranslation((float)b.X, (float)b.Y, (float)b.Z), ore);
        }
    }

    private void DrawWorkshops(Mission m, ShapePowers p, ViewFrame f)
    {
        ViewMesh hut = f.Mesh("workshop", Models.Workshop), ring = f.Mesh("ring", () => Models.GroundRing(false));
        foreach (Workshop w in p.Workshops)
        {
            float y = (float)m.Land.H(w.X, w.Z);
            string hex = Models.ElementHex(w.Recipe.Element);
            bool can = p.Affords(m, w.Recipe);
            f.Draw(hut, Matrix4x4.CreateTranslation((float)w.X, y, (float)w.Z), ViewMaterial.Hex("#3d3a40", 0.7f, 0.3f), ViewMaterial.Glow(hex, can ? 4 : 0.8f), ViewMaterial.Hex("#8a7a5a", 0.9f));
            f.DrawUnshadowed(ring, Matrix4x4.CreateScale((float)Workshop.Radius, 1, (float)Workshop.Radius) * Matrix4x4.CreateTranslation((float)w.X, y + 0.2f, (float)w.Z), ViewMaterial.Glow(hex, can ? 2.5f : 0.6f));
            f.Lights.Add(new ViewLight(new Vector3((float)w.X, y + 5, (float)w.Z), ViewMaterial.Srgb(hex), can ? 14 : 4, 18));
        }
    }

    private static Vector3 ShellAt(Mission m, Shell s)
    {
        double u = System.Math.Min(1, s.T / s.At);
        double ty = m.Land.H(s.X, s.Z) + 0.5;
        return new Vector3((float)(s.Fx + ((s.X - s.Fx) * u)), (float)(s.Fy + ((ty - s.Fy) * u) + (System.Math.Sin(u * System.Math.PI) * 14)), (float)(s.Fz + ((s.Z - s.Fz) * u)));
    }

    internal static Vector3 V(Vec3d v) => new((float)v.X, (float)v.Y, (float)v.Z);

    private static Quaternion Q(Quatd q) => new((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);
}
