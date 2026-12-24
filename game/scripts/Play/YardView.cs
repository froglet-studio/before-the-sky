using System.Numerics;
using Koto.Core.Ecs;
using Koto.Math;
using Koto.Physics;
using Koto.Runtime.View;

namespace BeforeTheSky.Play;

/// <summary>
/// What the player sees of a <see cref="Yard"/>: every body as a box or a ball in its material's colour, each lamp's
/// line as rings of light along it, a label over anything a line has changed (its weight, size, clock or charge),
/// and a HUD for the lamp in hand. It keeps only the camera's easing; the physics never sees it.
/// </summary>
public sealed class YardView : IGameView
{
    private static readonly Vector4 Ink = new(0.93f, 0.95f, 0.98f, 1);
    private static readonly Vector4 Dim = new(0.93f, 0.95f, 0.98f, 0.62f);
    private static readonly Vector4 Panel = new(0.04f, 0.05f, 0.08f, 0.72f);
    private float orbit, tilt = 0.36f, focusX;

    /// <summary>The colour of a channel's light.</summary>
    /// <param name="c">The channel.</param>
    public static string Hex(Channel c) => c switch
    {
        Channel.Mass => "#f2b441",
        Channel.Space => "#5fd68a",
        Channel.Time => "#b58cff",
        _ => "#4fb8ff",
    };

    /// <inheritdoc/>
    public void Draw(World world, ViewFrame frame)
    {
        Yard? found = null;
        world.Query((Entity _, ref Yard y) => found ??= y);
        if (found is not { Live: YardSession s })
        {
            frame.Hud.Text(frame.Width / 2f, frame.Height / 2f, "The yard starts on its first tick", 22, Dim, HudAlign.Center);
            return;
        }

        float dt = (float)System.Math.Min(frame.Dt, 0.1);
        Camera(s, frame, dt);
        frame.Mood = "day";
        frame.DayTime = 0.12f;
        Ground(frame);
        Bodies(s, frame);
        Rod(s, frame);
        Ropes(s, frame);
        foreach (YardLamp lamp in s.Lamps)
        {
            Line(s, lamp, frame);
        }

        Matrix4x4 vp = Matrix4x4.CreateLookAt(frame.CameraPosition, frame.CameraTarget, Vector3.UnitY) *
            Matrix4x4.CreatePerspectiveFieldOfView(frame.FovY, frame.Width / (float)System.Math.Max(1, frame.Height), 0.3f, frame.Far);
        Labels(s, frame, vp);
        Hud(s, frame);
    }

    private void Camera(YardSession s, ViewFrame frame, float dt)
    {
        orbit = System.Math.Clamp(orbit + (frame.Input.Axis("look_x") * 1.4f * dt), -1.2f, 1.2f);
        tilt = System.Math.Clamp(tilt - (frame.Input.Axis("look_y") * 0.9f * dt), 0.12f, 1.2f);
        float want = (float)s.Held.Head.Position.X * 0.3f;
        focusX += (want - focusX) * System.Math.Min(1, dt * 3);
        var target = new Vector3(focusX, 1.0f, 1.2f);
        const float Dist = 15f;
        float flat = Dist * MathF.Cos(tilt);
        frame.CameraTarget = target;
        frame.CameraPosition = target + new Vector3(flat * MathF.Sin(orbit), Dist * MathF.Sin(tilt), flat * MathF.Cos(orbit));
        frame.FovY = 0.9f;
        frame.Far = 400;
    }

    private static void Ground(ViewFrame f)
    {
        ViewMesh slab = f.Mesh("yard-ground", () => new MeshBuilder("yard-ground").Box(0, new Vector3(64, 0.2f, 64), Matrix4x4.Identity).Build());
        f.Draw(slab, Matrix4x4.CreateTranslation(0, -0.1f, 0), ViewMaterial.Hex("#5d6a55", 0.95f));
        ViewMesh pad = f.Mesh("yard-pad", () => new MeshBuilder("yard-pad").Box(0, new Vector3(18, 0.02f, 15), Matrix4x4.Identity).Build());
        f.Draw(pad, Matrix4x4.CreateTranslation(0, 0.005f, 0.5f), ViewMaterial.Hex("#8a8578", 0.9f));
    }

    private static void Bodies(YardSession s, ViewFrame f)
    {
        ViewMesh box = f.Mesh("yard-box", () => new MeshBuilder("yard-box").Box(0, new Vector3(2, 2, 2), Matrix4x4.Identity).Build());
        ViewMesh ball = f.Mesh("yard-ball", () => new MeshBuilder("yard-ball").Sphere(0, 1, 20, Matrix4x4.Identity).Build());
        foreach (Body b in s.W.Bodies)
        {
            if (!b.Alive || !s.Stuff.TryGetValue(b.Id, out YardStuff stuff))
            {
                continue;
            }

            Vec3d h = b.HalfExtents;
            bool round = b.Shape.Kind == ShapeKind.Sphere;
            Matrix4x4 at = (round ? Matrix4x4.CreateScale((float)b.BoundRadius) : Matrix4x4.CreateScale((float)h.X, (float)h.Y, (float)h.Z)) *
                Matrix4x4.CreateFromQuaternion(Q(b.Rotation)) * Matrix4x4.CreateTranslation(V(b.Position));
            f.Draw(round ? ball : box, at, Look(s, b, stuff));
        }
    }

    /// <summary>A body's surface: its material's colour, glowing when it is charged or is the lamp in hand.</summary>
    private static ViewMaterial Look(YardSession s, Body b, YardStuff stuff)
    {
        if (stuff == YardStuff.Lamp)
        {
            YardLamp lamp = s.Lamps.Find(l => l.Head == b)!;
            float lit = (float)System.Math.Abs(lamp.Strain) * (lamp.Line.Power > 0 ? 5 : 1.5f);
            return ViewMaterial.Glow(Hex(lamp.Holds), 0.6f + lit + (lamp == s.Held ? 1.2f : 0));
        }

        if (System.Math.Abs(b.Charge) > 2e-6)
        {
            return ViewMaterial.Glow(b.Charge > 0 ? "#4fb8ff" : "#ff6a5a", 1 + (float)System.Math.Min(4, System.Math.Abs(b.Charge) / 3e-5));
        }

        return stuff switch
        {
            YardStuff.Wood => ViewMaterial.Hex("#a9783f", 0.8f),
            YardStuff.Steel => ViewMaterial.Hex("#8d97a3", 0.35f, 0.9f),
            YardStuff.Glass => ViewMaterial.Hex("#bfe6ea", 0.08f, 0.1f),
            YardStuff.Felt => ViewMaterial.Hex("#b5544c", 1f),
            YardStuff.Copper => ViewMaterial.Hex("#c7743a", 0.35f, 1f),
            YardStuff.Post => ViewMaterial.Hex("#3c3f47", 0.7f, 0.2f),
            _ => ViewMaterial.Hex("#77726b", 0.9f),
        };
    }

    /// <summary>The rod the floating crate rides.</summary>
    private static void Rod(YardSession s, ViewFrame f)
    {
        if (s.Plate is not Body plate)
        {
            return;
        }

        ViewMesh rod = f.Mesh("yard-rod", () => new MeshBuilder("yard-rod").Cylinder(0, 0.02f, 0.02f, 3, 8, Matrix4x4.Identity).Build());
        f.Draw(rod, Matrix4x4.CreateTranslation((float)plate.Position.X, 1.5f, (float)plate.Position.Z), ViewMaterial.Hex("#3c3f47", 0.5f, 0.6f));
    }

    /// <summary>Every rope, as a thin line from its body to where it hangs.</summary>
    private static void Ropes(YardSession s, ViewFrame f)
    {
        ViewMesh unit = f.Mesh("yard-rope", () => new MeshBuilder("yard-rope").Cylinder(0, 0.012f, 0.012f, 1, 6, Matrix4x4.Identity).Build());
        foreach (Joint j in s.W.Joints)
        {
            if (j.Kind != JointKind.Rope)
            {
                continue;
            }

            Vector3 a = V(j.WorldAnchorA), b = V(j.WorldAnchorB);
            float len = Vector3.Distance(a, b);
            if (len < 1e-3f)
            {
                continue;
            }

            Matrix4x4 at = Matrix4x4.CreateScale(1, len, 1) * Matrix4x4.CreateFromQuaternion(MeshBuilder.FromTo(Vector3.UnitY, (b - a) / len)) * Matrix4x4.CreateTranslation((a + b) / 2);
            f.Draw(unit, at, ViewMaterial.Hex("#d8d2c4", 0.9f));
        }
    }

    /// <summary>
    /// A lamp's line: rings of light along it, wide and fading for an open line, small and steady for a confined one.
    /// A shut line shows as a faint row of dots, so the player can see where it would fall.
    /// </summary>
    private static void Line(YardSession s, YardLamp lamp, ViewFrame f)
    {
        bool held = lamp == s.Held;
        bool open = lamp.Line.Power > 0 && lamp.Strain != 0;
        if (!open && !held)
        {
            return;
        }

        EnergyLayer e = s.W.Energy;
        ViewMesh ring = f.Mesh("yard-ring", () => new MeshBuilder("yard-ring").Torus(0, 1, 0.035f, 28, 6, Matrix4x4.Identity).Build());
        ViewMesh dot = f.Mesh("yard-dot", () => new MeshBuilder("yard-dot").Sphere(0, 1, 8, Matrix4x4.Identity).Build());
        Vector3 from = V(lamp.Head.Position), dir = V(lamp.Aim);
        Matrix4x4 face = Matrix4x4.CreateFromQuaternion(MeshBuilder.FromTo(Vector3.UnitY, dir));
        float reach = lamp.Line.Confined ? 26 : 9.5f;
        float slope = MathF.Tan((float)e.OpenHalfAngle);
        string hex = Hex(lamp.Holds);
        for (float r = 1; r <= reach; r += lamp.Line.Confined ? 1.5f : 1.2f)
        {
            Vector3 at = from + (dir * r);
            if (at.Y < 0.05f)
            {
                break;
            }

            if (!open)
            {
                f.DrawUnshadowed(dot, Matrix4x4.CreateScale(0.04f) * Matrix4x4.CreateTranslation(at), ViewMaterial.Glow(hex, 1.2f));
                continue;
            }

            float share = lamp.Line.Confined
                ? MathF.Exp(-r / (float)e.ConfinedLength)
                : (float)(e.OpenReach * e.OpenReach / ((e.OpenReach * e.OpenReach) + (r * r)));
            float radius = lamp.Line.Confined ? (float)e.ConfinedHalfWidth : slope * r;
            float glow = (0.5f + (5 * share)) * (float)System.Math.Abs(lamp.Strain) * (held ? 1 : 0.45f);
            f.DrawUnshadowed(ring, Matrix4x4.CreateScale(radius, 1, radius) * face * Matrix4x4.CreateTranslation(at), ViewMaterial.Glow(hex, glow));
        }
    }

    /// <summary>A label over each thing a line has changed: what it weighs now, how big it is, how fast its clock runs.</summary>
    private static void Labels(YardSession s, ViewFrame f, Matrix4x4 vp)
    {
        EnergyLayer e = s.W.Energy;
        foreach (Body b in s.W.Bodies)
        {
            if (!b.Alive || b.InvMass == 0 || !s.Stuff.ContainsKey(b.Id) || s.Quiet.Contains(b.Id))
            {
                continue;
            }

            double mass = e.Shown(b, Channel.Mass), size = e.Shown(b, Channel.Space), clock = e.Shown(b, Channel.Time);
            var lines = new List<(string Text, Vector4 Color)>();
            if (System.Math.Abs(mass - 1) > 0.02)
            {
                lines.Add(($"{b.Mass:F0} kg", Tint(Channel.Mass)));
            }

            if (System.Math.Abs(size - 1) > 0.02)
            {
                lines.Add(($"size x{size:F2}", Tint(Channel.Space)));
            }

            if (System.Math.Abs(clock - 1) > 0.02)
            {
                lines.Add(($"clock x{clock:F2}", Tint(Channel.Time)));
            }

            if (System.Math.Abs(b.Charge) > 2e-6)
            {
                lines.Add(($"{b.Charge * 1e6:+0;-0} uC", Tint(Channel.Charge)));
            }

            if (lines.Count == 0)
            {
                continue;
            }

            var top = Vector4.Transform(new Vector4(V(b.Position) + new Vector3(0, (float)b.BoundRadius + 0.25f, 0), 1), vp);
            if (top.W <= 0.1f)
            {
                continue;
            }

            float x = ((top.X / top.W * 0.5f) + 0.5f) * f.Width, y = (0.5f - (top.Y / top.W * 0.5f)) * f.Height;
            for (int i = 0; i < lines.Count; i++)
            {
                float row = y - ((lines.Count - i) * 19);
                float w = Wide(lines[i].Text, 15) + 14;
                f.Hud.Rect(x - (w / 2), row - 2, w, 18, Panel);
                f.Hud.Text(x, row, lines[i].Text, 15, lines[i].Color, HudAlign.Center);
            }
        }
    }

    private static void Hud(YardSession s, ViewFrame f)
    {
        Hud h = f.Hud;
        YardLamp lamp = s.Held;
        Vector4 tint = Tint(lamp.Holds);
        h.Rect(24, 22, 430, 132, Panel);
        h.Text(40, 34, "CONTRAPTIONS YARD", 15, Dim);
        h.Text(40, 58, lamp.Name.ToUpperInvariant(), 26, tint);
        string does = lamp.Strain == 0 ? "at rest: it shows nothing" : Does(lamp);
        h.Text(40, 92, does, 16, Ink);
        string shape = lamp.Line.Confined ? "channel" : "cone";
        h.Text(40, 116, $"line {(lamp.Line.Power > 0 ? "open" : "shut")}, {shape}", 16, lamp.Line.Power > 0 ? Ink : Dim);

        // the clamp: squeezed to the left, stretched to the right
        const float X = 250, W = 180;
        h.Rect(X, 120, W, 8, new Vector4(1, 1, 1, 0.16f));
        h.Rect(X + (W / 2) - 1, 114, 2, 20, Dim);
        float t = (float)lamp.Strain;
        h.Rect(t < 0 ? X + (W / 2) + (t * W / 2) : X + (W / 2), 120, System.Math.Abs(t) * W / 2, 8, tint);
        h.Text(X, 100, "squeeze", 12, Dim);
        h.Text(X + W, 100, "stretch", 12, Dim, HudAlign.Right);

        if (s.Note.Length > 0)
        {
            float w = Wide(s.Note, 17) + 32;
            h.Rect((f.Width - w) / 2, f.Height - 108, w, 30, Panel);
            h.Text(f.Width / 2f, f.Height - 102, s.Note, 17, Ink, HudAlign.Center);
        }

        // what the hand can do, on a pad and on keys
        (string Does, string Pad, string Key)[] hints =
        [
            ("lamp", "D-PAD < >", "V X"), ("aim", "STICK", "A D"), ("stretch / squeeze", "RT LT", "W S"), ("rest", "B", "3"), ("line", "A", "SPACE"),
            ("cone / channel", "RB", "SHIFT"), ("shove", "X", "E"), ("crate on steel", "Y", "1"), ("crate on glass", "D-PAD UP", "F"), ("rebuild", "START", "ENTER"),
        ];
        h.Rect(0, f.Height - 56, f.Width, 56, Panel);
        float kx = 24;
        foreach ((string what, string pad, string key) in hints)
        {
            float w = System.Math.Max(Wide(what, 13), System.Math.Max(Wide(pad, 12), Wide(key, 12)));
            h.Text(kx, f.Height - 50, what, 13, Ink);
            h.Text(kx, f.Height - 33, pad, 12, Dim);
            h.Text(kx, f.Height - 18, key, 12, Dim);
            kx += w + 22;
        }
    }

    /// <summary>About how wide a line of HUD text draws, pixels (the view cannot ask the font).</summary>
    private static float Wide(string text, float size) => text.Length * size * 0.44f;

    /// <summary>What a strained lamp does to what its line falls on, in plain words.</summary>
    private static string Does(YardLamp lamp)
    {
        bool up = lamp.Strain > 0;
        return lamp.Holds switch
        {
            Channel.Mass => up ? "stretched: makes things heavy" : "squeezed: makes things light",
            Channel.Space => up ? "stretched: makes things grow" : "squeezed: makes things shrink",
            Channel.Time => up ? "stretched: makes clocks run fast" : "squeezed: makes clocks run slow",
            _ => up ? "stretched: lends positive charge" : "squeezed: lends negative charge",
        };
    }

    private static Vector4 Tint(Channel c) => new(ViewMaterial.Srgb(Hex(c)) * 1.15f, 1);

    private static Vector3 V(Vec3d v) => new((float)v.X, (float)v.Y, (float)v.Z);

    private static Quaternion Q(Quatd q) => new((float)q.X, (float)q.Y, (float)q.Z, (float)q.W);
}

/// <summary>
/// The game's view: the toybox, the yard, the vessel lab or the land lab, when the scene has one, the overland mission otherwise. A module has one view, so this
/// is the one it registers.
/// </summary>
public sealed class PlayView : IGameView
{
    private readonly OverlandView overland = new();
    private readonly YardView yard = new();
    private readonly ToyboxView toybox = new();
    private readonly VesselsView vessels = new();
    private readonly GroundView ground = new();

    /// <inheritdoc/>
    public void Draw(World world, ViewFrame frame)
    {
        bool hasYard = false, hasToybox = false, hasVessels = false, hasGround = false;
        world.Query((Entity _, ref Yard _) => hasYard = true);
        world.Query((Entity _, ref Vessels _) => hasVessels = true);
        world.Query((Entity _, ref Ground _) => hasGround = true);
        world.Query((Entity _, ref Toybox _) => hasToybox = true);
        if (hasToybox)
        {
            toybox.Draw(world, frame);
        }
        else if (hasYard)
        {
            yard.Draw(world, frame);
        }
        else if (hasVessels)
        {
            vessels.Draw(world, frame);
        }
        else if (hasGround)
        {
            ground.Draw(world, frame);
        }
        else
        {
            overland.Draw(world, frame);
        }
    }
}
