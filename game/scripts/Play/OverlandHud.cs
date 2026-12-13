using System.Numerics;
using BeforeTheSky.Sim;
using Koto.Runtime.View;

namespace BeforeTheSky.Play;

/// <summary>
/// The HUD, after the prototype's <c>hud.js</c>, in rectangles and text: the beat dial (beats to nightfall and the
/// drum's countdown), goals lit, hull, boost and Overdrive, the dice in hand and the casts they pay for, score and
/// shards, a boss bar, markers over goals, a minimap, banners and the controls. Words are mechanical (no canon names).
/// </summary>
public sealed class OverlandHud
{
    private static readonly Vector4 White = new(1, 1, 1, 0.95f), Dim = new(1, 1, 1, 0.55f), Panel = new(0.03f, 0.04f, 0.07f, 0.55f);
    private static readonly Vector4 Cyan = Hex("#7ff3ff"), Red = Hex("#ff5a4a"), Gold = Hex("#f2c14e");

    private static readonly (char El, string Name, string Key, string Pad)[] Casts =
    [
        ('A', "Boost", "Shift", "RB"), ('M', "Upheaval", "1", "Y"), ('C', "Arc", "2", "X"), ('S', "Fold", "3", "B"), ('T', "Still", "4", "LB"),
    ];

    private string banner = "", sub = "";
    private Vector4 bannerColor = White;
    private double bannerT, flashT, hurtT, lastT;
    private int crafted;
    private string flash = "";

    /// <summary>A new mission began: show what it asks.</summary>
    /// <param name="m">The mission.</param>
    /// <param name="run">Its number in this session.</param>
    public void NewMission(Mission m, int run)
    {
        lastT = m.T;
        crafted = 0;
        Banner(run == 1 ? "GO" : $"MISSION {run}", Aim(m.Kind), White);
    }

    /// <summary>React to an event from the sim.</summary>
    /// <param name="m">The mission.</param>
    /// <param name="e">The event.</param>
    public void Event(Mission m, SimEvent e)
    {
        switch (e.Kind)
        {
            case EventKind.Post:
                Flash(m.Kind == "salvage" ? "SALVAGE TAKEN" : "POST LIT");
                break;
            case EventKind.Win:
                Banner("THE WAY IS OPEN", "press Space or A for the next mission", Cyan);
                break;
            case EventKind.Lose:
                Banner("DOWN", $"{Why(m.Why)}. Space or A to try the next one", Red);
                break;
            case EventKind.Hurt:
                hurtT = 0.5;
                break;
            case EventKind.Shard when e.N >= 3:
                Flash("ORE CRACKED +3 SHARDS");
                break;
            case EventKind.Od:
                Flash("OVERDRIVE");
                break;
            case EventKind.Combo when e.N >= 3:
                Flash($"COMBO x{e.N}");
                break;
            case EventKind.Die when e.Id != 0 && m.Foes.Find(f => f.Id == e.Id) is Foe f && f.Def.Boss:
                Flash("BOSS DOWN");
                break;
            default:
                break;
        }
    }

    /// <summary>Draw the HUD.</summary>
    /// <param name="s">The session.</param>
    /// <param name="f">The frame.</param>
    /// <param name="viewProj">The camera's view-projection, for markers over the world.</param>
    /// <param name="dt">Seconds.</param>
    public void Draw(OverlandSession s, ViewFrame f, Matrix4x4 viewProj, float dt)
    {
        Mission m = s.M;
        Hud h = f.Hud;
        float W = f.Width, H = f.Height, u = MathF.Max(0.6f, H / 720f);
        // timers run on the mission's clock, so they hold while play is paused and catch up after a step by hand
        double step = System.Math.Max(0, m.T - lastT);
        lastT = m.T;
        bannerT -= step;
        int made = s.Shape.Crafted.Values.Sum();
        if (made > crafted)
        {
            Flash($"CRAFTED: {s.Shape.Made?.ToUpperInvariant()}");
        }

        crafted = made;
        flashT -= step;
        hurtT -= step;
        if (hurtT > 0)
        {
            h.Rect(0, 0, W, H, new Vector4(0.8f, 0.05f, 0.02f, (float)hurtT * 0.35f));
        }

        Markers(m, h, viewProj, W, H, u);

        // the beat dial: beats left to nightfall, and the drum's countdown as a bar
        float cx = W / 2, top = 14 * u;
        h.Rect(cx - (92 * u), top, 184 * u, 86 * u, Panel);
        string clock = m.Clock > 999 ? "--" : ((int)m.Clock).ToString(System.Globalization.CultureInfo.InvariantCulture);
        h.Text(cx, top + (4 * u), clock, 44 * u, m.Clock <= 3 ? Red : White, HudAlign.Center);
        h.Text(cx, top + (50 * u), "beats to nightfall", 13 * u, Dim, HudAlign.Center);
        float beat = (float)(m.Beat.T / Defs.Beat);
        h.Bar(cx - (80 * u), top + (68 * u), 160 * u, 10 * u, beat, m.Zones.Any(z => z.Planted) ? Red : Cyan);
        if (m.Zones.Any(z => z.Planted) && m.Beat.T > Defs.Beat - 1.5)
        {
            h.Text(cx, top + (92 * u), "THE DRUM FALLS: get out of the red, or jump", 18 * u, Red, HudAlign.Center);
        }

        if (s.Focus < 1)
        {
            h.Bar(cx - (80 * u), top + (80 * u), 160 * u, 4 * u, (float)s.Focus, Hex("#b07cf0"));
        }

        // goals, score, shards (top left)
        float x0 = 16 * u, y = 16 * u;
        int lit = m.Posts.Count(p => p.Lit);
        h.Rect(x0, y, 250 * u, 92 * u, Panel);
        h.Text(x0 + (10 * u), y + (8 * u), $"{Label(m.Kind)} {lit}/{m.Posts.Count}", 22 * u, Cyan);
        h.Text(x0 + (10 * u), y + (36 * u), $"score {m.Score:0}", 18 * u, White);
        h.Text(x0 + (10 * u), y + (60 * u), $"shards {m.Shards:0}   tier {m.Tier}", 16 * u, Dim);

        // hull, boost, overdrive (bottom left)
        float by = H - (120 * u);
        h.Rect(x0, by, 300 * u, 104 * u, Panel);
        h.Text(x0 + (10 * u), by + (8 * u), "HULL", 14 * u, Dim);
        h.Bar(x0 + (70 * u), by + (10 * u), 216 * u, 14 * u, (float)(m.Hull / System.Math.Max(1, m.MaxHull)), m.Hull < m.MaxHull * 0.3 ? Red : Hex("#8be08b"));
        h.Text(x0 + (10 * u), by + (34 * u), "BOOST", 14 * u, Dim);
        h.Bar(x0 + (70 * u), by + (36 * u), 216 * u, 10 * u, (float)System.Math.Clamp(m.Craft.Boost / 2.5, 0, 1), Gold);
        h.Text(x0 + (10 * u), by + (54 * u), "OVERDRIVE", 14 * u, Dim);
        h.Bar(x0 + (120 * u), by + (56 * u), 166 * u, 10 * u, (float)m.Od, m.Od >= 1 ? Hex("#ffffff") : Hex("#b07cf0"));
        double speed = System.Math.Sqrt((m.Craft.V.X * m.Craft.V.X) + (m.Craft.V.Z * m.Craft.V.Z)) * 3.6;
        h.Text(x0 + (10 * u), by + (76 * u), $"{speed:0} km/h{(m.Craft.Air > 0.3 ? "   AIR" : "")}{(m.Craft.Flipped ? "   FLIPPED: press R" : "")}", 18 * u, White);

        // the element powers and the inventory (above hull)
        float py = by - (80 * u);
        h.Rect(x0, py, 300 * u, 72 * u, Panel);
        h.Text(x0 + (10 * u), py + (8 * u), "POWER", 14 * u, Dim);
        for (int i = 0; i < s.Shape.Cap; i++)
        {
            h.Rect(x0 + (76 * u) + (i * 20 * u), py + (9 * u), 14 * u, 14 * u, i < s.Shape.Charges ? Hex("#ffb35a") : new Vector4(1, 1, 1, 0.15f));
        }

        h.Text(x0 + (10 * u), py + (30 * u), "G mass", 14 * u, Hex(Models.ElementHex('M')));
        h.Text(x0 + (90 * u), py + (30 * u), "V space", 14 * u, Hex(Models.ElementHex('S')));
        h.Text(x0 + (180 * u), py + (30 * u), s.Shape.Haste > 0 ? "X time!" : "X time", 14 * u, Hex(Models.ElementHex('T')));
        string bag = $"ore {s.Shape.Ore}";
        foreach ((string name, int count) in s.Shape.Crafted)
        {
            bag += $"   {name}{(count > 1 ? $" x{count}" : "")}";
        }

        h.Text(x0 + (10 * u), py + (50 * u), bag, 13 * u, White);
        Workshops(s, h, cx, H * 0.6f, u);

        // dice in hand and the casts (bottom middle)
        Dice(m, h, cx, H - (122 * u), u);

        // boss bar
        if (m.Foes.Find(fe => fe.Alive && fe.Def.Boss) is Foe boss)
        {
            h.Text(cx, top + (118 * u), "BOSS" + (boss.Rage ? "  (furious)" : ""), 16 * u, Hex(Models.FoeGlow(boss.Type)), HudAlign.Center);
            h.Bar(cx - (240 * u), top + (138 * u), 480 * u, 12 * u, (float)(boss.Hp / boss.MaxHp), Hex(Models.FoeGlow(boss.Type)));
        }

        Minimap(s, h, W - (196 * u), 16 * u, 180 * u);

        // banners and flashes
        if (bannerT > 0)
        {
            float a = (float)System.Math.Min(1, bannerT);
            h.Text(cx, H * 0.32f, banner, 64 * u, bannerColor with { W = a }, HudAlign.Center);
            h.Text(cx, (H * 0.32f) + (72 * u), sub, 22 * u, White with { W = a * 0.9f }, HudAlign.Center);
        }
        else if (flashT > 0)
        {
            h.Text(cx, H * 0.36f, flash, 40 * u, Gold with { W = (float)System.Math.Min(1, flashT * 2) }, HudAlign.Center);
        }

        if (m.Over && bannerT <= 0)
        {
            h.Text(cx, H * 0.36f, m.Won ? "THE WAY IS OPEN" : "DOWN", 56 * u, m.Won ? Cyan : Red, HudAlign.Center);
            h.Text(cx, (H * 0.36f) + (64 * u), $"next mission in {System.Math.Max(0, OverlandSystem.NextAfter - s.EndT):0} s, or press Space or A", 20 * u, White, HudAlign.Center);
        }

        // controls, once a mission is under way they fade to a single line
        string keys = "W/S drive  A/D steer  Space hop  Shift boost  1-4 casts  G/V/X mass, space, time  Ctrl drift  Q focus  F overdrive  R right";
        string pad = "RT/LT drive  LS steer  A hop  RB boost  Y X B LB casts  D-pad down/left/right mass, space, time  R3 overdrive  RS look";
        float ky = H - (22 * u);
        h.Text(W - (16 * u), ky - (18 * u), keys, 13 * u, Dim, HudAlign.Right);
        h.Text(W - (16 * u), ky, pad, 13 * u, Dim, HudAlign.Right);
        if (s.Bot is not null)
        {
            h.Text(cx, H - (150 * u), "AUTOPILOT", 16 * u, Gold, HudAlign.Center);
        }
    }

    private void Workshops(OverlandSession s, Hud h, float cx, float y, float u)
    {
        Mission m = s.M;
        foreach (Workshop w in s.Shape.Workshops)
        {
            double d = System.Math.Sqrt(System.Math.Pow(w.X - m.Craft.P.X, 2) + System.Math.Pow(w.Z - m.Craft.P.Z, 2));
            if (d > Workshop.Radius + 6)
            {
                continue;
            }

            Recipe r = w.Recipe;
            bool can = s.Shape.Affords(m, r);
            string cost = r.Shards > 0 ? $"{r.Ore} ore + {r.Shards} shards" : $"{r.Ore} ore";
            h.Rect(cx - (220 * u), y, 440 * u, 70 * u, Panel);
            h.Text(cx, y + (8 * u), $"WORKSHOP: {r.Name.ToUpperInvariant()} ({cost})", 18 * u, Hex(Models.ElementHex(r.Element)), HudAlign.Center);
            h.Text(cx, y + (32 * u), can ? (w.Held > 0 ? "crafting..." : "stop in the ring to craft: " + r.Does) : $"you need {cost}: crack ore boulders", 15 * u, can ? White : Dim, HudAlign.Center);
            if (w.Held > 0)
            {
                h.Bar(cx - (120 * u), y + (54 * u), 240 * u, 8 * u, (float)(w.Held / r.Seconds), Hex(Models.ElementHex(r.Element)));
            }
        }
    }

    private void Dice(Mission m, Hud h, float cx, float y, float u)
    {
        float size = 30 * u, gap = 6 * u;
        int n = m.Held.Count + m.Mint.Count;
        float x = cx - ((n * (size + gap)) / 2);
        foreach (char d in m.Held.Concat(m.Mint.Select(static mm => mm.D)))
        {
            Vector4 c = d == 'A' ? Hex("#c8c8c8") : Hex(Models.ElementHex(d));
            h.Rect(x, y, size, size, c with { W = 0.9f });
            h.Text(x + (size / 2), y + (4 * u), d == 'A' ? "AP" : d.ToString(), 20 * u, new Vector4(0.05f, 0.05f, 0.08f, 1), HudAlign.Center);
            x += size + gap;
        }

        float cw = 104 * u;
        float cxs = cx - (Casts.Length * cw / 2);
        float cy = y + size + (10 * u);
        foreach ((char el, string name, string key, string padKey) in Casts)
        {
            bool can = m.Can(el);
            Vector4 c = el == 'A' ? Hex("#d8d8d8") : Hex(Models.ElementHex(el));
            h.Rect(cxs + (2 * u), cy, cw - (4 * u), 52 * u, Panel);
            h.Rect(cxs + (2 * u), cy, cw - (4 * u), 4 * u, can ? c : c with { W = 0.25f });
            h.Text(cxs + (cw / 2), cy + (10 * u), name, 16 * u, can ? White : Dim, HudAlign.Center);
            h.Text(cxs + (cw / 2), cy + (30 * u), $"{key} / {padKey}", 13 * u, Dim, HudAlign.Center);
            cxs += cw;
        }
    }

    private static void Markers(Mission m, Hud h, Matrix4x4 vp, float w, float hgt, float u)
    {
        foreach (Post p in m.Posts)
        {
            if (p.Lit || p.Kind is "nest" or "boss")
            {
                continue;
            }

            var at = new Vector3((float)p.X, (float)m.Land.H(p.X, p.Z) + 13, (float)p.Z);
            Vector4 c = Vector4.Transform(new Vector4(at, 1), vp);
            if (c.W <= 0.1f)
            {
                continue;
            }

            float sx = ((c.X / c.W) * 0.5f + 0.5f) * w, sy = (1 - ((c.Y / c.W) * 0.5f + 0.5f)) * hgt;
            if (sx < 0 || sx > w || sy < 0 || sy > hgt)
            {
                continue;
            }

            double d = System.Math.Sqrt(System.Math.Pow(p.X - m.Craft.P.X, 2) + System.Math.Pow(p.Z - m.Craft.P.Z, 2));
            h.Rect(sx - (5 * u), sy - (5 * u), 10 * u, 10 * u, Cyan);
            h.Text(sx, sy + (8 * u), $"{d:0} m", 14 * u, Cyan, HudAlign.Center);
        }
    }

    private static void Minimap(OverlandSession s, Hud h, float x, float y, float size)
    {
        Mission m = s.M;
        h.Rect(x, y, size, size, Panel);
        float k = size / (float)Sim.Land.Size;
        void Dot(double wx, double wz, float r, Vector4 c) => h.Rect(x + ((float)wx * k) - r, y + ((float)wz * k) - r, r * 2, r * 2, c);
        foreach (Post p in m.Posts)
        {
            Dot(p.X, p.Z, 4, p.Lit ? Dim : Cyan);
        }

        foreach (Foe f in m.Foes)
        {
            if (f.Alive)
            {
                Dot(f.X, f.Z, f.Def.Boss ? 5 : 2, Hex(Models.FoeGlow(f.Type)));
            }
        }

        foreach (Boulder b in s.Shape.Boulders)
        {
            if (!b.Cracked)
            {
                Dot(b.X, b.Z, 2, Hex("#c0703a"));
            }
        }

        foreach (Workshop w in s.Shape.Workshops)
        {
            Dot(w.X, w.Z, 5, Hex(Models.ElementHex(w.Recipe.Element)));
        }

        Dot(m.Craft.P.X, m.Craft.P.Z, 4, Gold);
    }

    private void Banner(string text, string subtitle, Vector4 color)
    {
        banner = text;
        sub = subtitle;
        bannerColor = color;
        bannerT = 3.5;
    }

    private void Flash(string text)
    {
        flash = text;
        flashT = 1.6;
    }

    private static string Aim(string kind) => kind switch
    {
        "posts" => "Drive into each cyan ring and be inside it when the drum falls",
        "salvage" => "Drive through every glowing cache",
        "hunt" => "Find the nests and break them",
        "convoy" => "Stay near the convoy: it rolls only while you are close",
        "survive" => "Hold out",
        "rally" => "Race through the gates",
        "boss" => "Light the anchors at the drum, then bring the boss down",
        _ => "",
    };

    private static string Label(string kind) => kind switch
    {
        "hunt" => "NESTS",
        "salvage" => "SALVAGE",
        "convoy" => "WAYSTONES",
        "survive" => "MENDS",
        "rally" => "GATES",
        "boss" => "ANCHORS",
        _ => "POSTS",
    };

    private static string Why(EndReason r) => r switch
    {
        EndReason.Night => "night fell",
        EndReason.Wrecked => "the hull gave out",
        EndReason.Sank => "the craft was lost",
        EndReason.ConvoyLost => "the convoy was lost",
        EndReason.RivalWon => "a rival won the race",
        _ => "the run ended",
    };

    private static Vector4 Hex(string hex)
    {
        string s = hex.TrimStart('#');
        return new Vector4(Convert.ToInt32(s[..2], 16) / 255f, Convert.ToInt32(s[2..4], 16) / 255f, Convert.ToInt32(s[4..6], 16) / 255f, 1);
    }
}
