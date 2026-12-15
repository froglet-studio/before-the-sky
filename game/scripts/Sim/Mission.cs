using Koto.Math;
using Koto.Sim;
using static Koto.Math.KMath;

namespace BeforeTheSky.Sim;

#pragma warning disable CS1591 // The state's fields mirror the prototype's mission object one for one; see src/sim/world.js.

/// <summary>
/// A mission: the beat, the dice, the foes, the posts and the craft among them. Port of the prototype's
/// <c>src/sim/world.js</c>, operation for operation and draw for draw, so the same seed and inputs give the same
/// mission bit for bit (the trace parity bars check it).
/// </summary>
/// <remarks>
/// JS loop semantics are kept where they matter: a <c>for…of</c> over a list also visits what is added during the
/// loop (index loops on the live count), <c>forEach</c> does not (index loops on the count at the start), and a list
/// the loop body replaces (<c>m.zones = m.zones.filter(…)</c>) keeps being walked as it was.
/// </remarks>
public sealed partial class Mission
{
    public int Seed;
    public int Tier;
    public Pilot Pilot;
    public double T;
    public long Tick;
    public uint[] Rngs = new uint[9];
    public List<Relic> Relics = [];
    public List<Pod> Pods = [];
    public RelicHeld? Borrowed;
    public List<Pad> Pads = [];
    public List<Ring> Rings = [];
    public double Draft;
    public List<Spire> Spires = [];
    public Land Land = null!;
    public BeatState Beat = new();
    public double Clock;
    public double Hull;
    public double MaxHull;
    public Build Build = new();
    public int HopsPerBeat;
    public string Kind = "posts";
    public string Vehicle = "buggy";
    public int? Leg;
    public bool Boss;
    public int Pool = 15;
    public List<char> Held = [];
    public List<Foe> Foes = [];
    public List<Post> Posts = [];
    public List<Zone> Zones = [];
    public int Uid;
    public List<SimEvent> Events = [];
    public bool Over;
    public bool Won;
    public EndReason Why;
    public Stats Stats = new();
    public Ranks Ranks = new();
    public GunState Gun = new();
    public List<Shell> Shells = [];
    public List<Rift> Rifts = [];
    public double Charged;
    public double Score;
    public double Shards;
    public double Od;
    public double Tempest;
    public double TempestT;
    public double Drift;
    public Combo Combo = new();
    public double Slam;
    public List<Minted> Mint = [];
    public int Hops = 1;
    public Trick? Trick;
    public double FlipT;
    public string? Weather;
    public Ally? Ally;
    public double SteerIn;
    public double Overload;
    public List<PastSnap> Past = [];
    public int Stomp;
    public Craft Craft = null!;
    public Convoy? Convoy;
    public int? RallyNext;
    public int Wave;
    public List<double[]>? Wake;
    public double WakeT;
    public double Heat;
    public bool Close;

    private const double COMBO_T = 3.5;
    private const double TOSS_H = 5;
    private const double JUGGLE = 1.25;
    private const double OVERHEAT = 2;
    private const double FOCUS_MAX = 6;
    private const double RELIC_T = 10;
    private const double RELIC_BACK = 45;
    private const double POD_R = 8;
    private const double POD_DMG = 7;
    private const double RING_R = 3.8;
    private const double GATE_R = 9;
    private const double DRAFT_T = 0.9;
    private const double RIG_TURN = 1.5;
    private const double CONVOY_NEAR = 60;
    private const double CONVOY_SPEED = 9;
    private const double G = 9.81;

    private static readonly (int Wave, FoeType Type)[] WaveKinds =
    [
        (1, FoeType.Melee), (1, FoeType.Lead), (3, FoeType.Ranged), (4, FoeType.Charger), (5, FoeType.Heavy),
        (6, FoeType.Armoured), (7, FoeType.Burrow), (8, FoeType.Rig), (11, FoeType.HeavyRig),
    ];

    // ── helpers ──

    public double Rand(Stream s) => Mulberry32.Next(ref Rngs[(int)s]);

    private bool Dry(double x, double z) => Land.H(x, z) > Land.Water + 1.2;

    private static bool IsBoss(Foe f) => f.Def.Boss;

    private void Emit(EventKind k, double x = 0, double y = 0, double z = 0, double n = 0, int id = 0)
    {
        Events.Add(new SimEvent(k, id, x, y, z, n));
        if (Riders is not null)
        {
            EventSeats.Add(on?.Seat ?? -1);
        }
    }

    /// <summary>JS <c>x || d</c> for a number: d when x is 0, -0 or NaN.</summary>
    private static double Or(double x, double d) => x != 0 && !double.IsNaN(x) ? x : d;

    private Foe? FindFoe(int id)
    {
        foreach (Foe f in Foes)
        {
            if (f.Id == id)
            {
                return f;
            }
        }

        return null;
    }

    /// <summary>A stable sort, as V8's (TimSort) is: equal keys keep their order.</summary>
    internal static void StableSort<TItem>(List<TItem> list, Func<TItem, TItem, double> cmp)
    {
        for (int i = 1; i < list.Count; i++)
        {
            TItem x = list[i];
            int j = i - 1;
            while (j >= 0 && cmp(list[j], x) > 0)
            {
                list[j + 1] = list[j];
                j--;
            }

            list[j + 1] = x;
        }
    }

    // ── setup ──

    /// <summary>A new mission.</summary>
    /// <param name="o">How to make it.</param>
    public static Mission Make(MissionOptions o)
    {
        int seed = o.Seed != 0 ? o.Seed : 1;
        int tier = o.Tier is >= 1 and <= 3 ? o.Tier : 1;
        Pilot pilot = o.Pilot;
        Build build = o.Build?.Copy() ?? new Build();
        double maxHull = Defs.Hull(pilot) + build.Hull;
        Land land = Land.Make(seed);
        string kind = o.Kind is not null && Array.IndexOf(Defs.Kinds, o.Kind) >= 0 ? o.Kind : "posts";
        double heat0 = o.Heat;
        var m = new Mission
        {
            Seed = seed,
            Tier = tier,
            Pilot = pilot,
            Land = land,
            Clock = Defs.Tiers[tier].Clock - (o.Kind == "salvage" ? 1 : 0) + (o.Kind == "boss" ? 6 : 0) +
                (o.Kind == "convoy" ? 6 : 0) + o.ClockBonus - Floor(heat0 / 2),
            Hull = o.Hull is double h && h != 0 ? Min(maxHull, h) : maxHull,
            MaxHull = maxHull,
            Build = build,
            HopsPerBeat = build.Hops,
            Kind = kind,
            Vehicle = o.Vehicle is not null && Array.IndexOf(CraftSpec.Keys, o.Vehicle) >= 0 ? o.Vehicle : Defs.Vehicle(pilot),
            Leg = o.Leg,
            Boss = o.Boss,
            Ranks = build.Ranks,
        };
        m.Rngs[(int)Stream.Place] = Mulberry32.Seed((seed * 31L) + 7);
        m.Rngs[(int)Stream.Dice] = Mulberry32.Seed((seed * 17L) + 3);
        m.Rngs[(int)Stream.Foes] = Mulberry32.Seed((seed * 13L) + 11);
        m.Rngs[(int)Stream.Stunt] = Mulberry32.Seed((seed * 41L) + 13);
        m.Rngs[(int)Stream.Weather] = Mulberry32.Seed((seed * 53L) + 17);
        m.Rngs[(int)Stream.Spire] = Mulberry32.Seed((seed * 59L) + 19);
        m.Rngs[(int)Stream.Relic] = Mulberry32.Seed((seed * 61L) + 23);
        m.Rngs[(int)Stream.Rig] = Mulberry32.Seed((seed * 67L) + 29);
        m.Rngs[(int)Stream.Pod] = Mulberry32.Seed((seed * 71L) + 31);
        m.Weather = o.Weather is "storm" or "quake"
            ? o.Weather
            : !o.WeatherGiven && tier == 3 && o.Leg is null
                ? (seed % 3) switch { 1 => "storm", 2 => "quake", _ => null }
                : null;

        TierDef T = Defs.Tiers[tier];
        switch (m.Kind)
        {
            case "posts": m.PlacePosts(T.Posts, "post", 110); break;
            case "salvage": m.PlacePosts(T.Posts + 3, "cache", 75); break;
            case "convoy": m.PlacePosts(T.Posts, "way", 100); break;
            case "survive": m.PlacePosts(4, "cache", 90); break;
            case "rally": m.PlacePosts(7 + tier, "gate", 70); break;
            default: m.PlacePosts(m.Kind == "boss" ? 3 : T.Nests + 1, "mark", 100); break;
        }

        double[] start = m.StartPoint();
        if (m.Kind is "convoy" or "rally")
        {
            double atX = start[0];
            double atZ = start[1];
            List<Post> left = [.. m.Posts];
            m.Posts = [];
            while (left.Count > 0)
            {
                double ax = atX;
                double az = atZ;
                StableSort(left, (a, b) => Hypot(a.X - ax, a.Z - az) - Hypot(b.X - ax, b.Z - az));
                Post p = left[0];
                left.RemoveAt(0);
                p.Id = m.Posts.Count;
                m.Posts.Add(p);
                atX = p.X;
                atZ = p.Z;
            }
        }

        double yaw = Atan2(m.Posts[0].X - start[0], m.Posts[0].Z - start[1]);
        m.Craft = Craft.Make(CraftSpec.Of(m.Vehicle), new Vec3d(start[0], land.H(start[0], start[1]) + 1.6, start[1]), yaw);
        if (m.Kind == "convoy")
        {
            double fx = Sin(yaw);
            double fz = Cos(yaw);
            double hp = tier switch { 1 => 24, 2 => 28, _ => 44 };
            m.Convoy = new Convoy { X = start[0] + (fx * 12), Z = start[1] + (fz * 12), Y = 0, Yaw = yaw, V = 0, Hp = hp, MaxHp = hp };
            m.Convoy.Y = Max(land.H(m.Convoy.X, m.Convoy.Z), land.Water + 0.3);
        }

        if (m.Kind == "hunt")
        {
            int count = m.Posts.Count;
            for (int i = 0; i < count; i++)
            {
                Post p = m.Posts[i];
                Foe n = m.AddFoe(FoeType.Nest, p.X, p.Z);
                n.Spawn = p.Id % T.Every;
                p.Kind = "nest";
                p.Foe = n.Id;
            }

            TierDef o2 = T.Copy();
            o2.Guards = 1;
            o2.Nests = 0;
            m.PlaceFoes(o2);
        }
        else if (m.Kind == "boss")
        {
            foreach (Post p in m.Posts)
            {
                p.Kind = "post";
            }

            double cx = 0;
            foreach (Post p in m.Posts)
            {
                cx += p.X;
            }

            cx /= m.Posts.Count;
            double cz = 0;
            foreach (Post p in m.Posts)
            {
                cz += p.Z;
            }

            cz /= m.Posts.Count;
            FoeType bt = o.BossType ?? Defs.Bosses[o.Seed % 4];
            Foe boss = m.AddFoe(Defs.Foes[(int)bt].Boss ? bt : FoeType.BossStomp, cx, cz);
            if (boss.Type == FoeType.BossSerpent)
            {
                m.Wake = [];
            }

            boss.Home = [cx, cz];
            m.Posts.Add(new Post { Id = m.Posts.Count, Kind = "boss", Foe = boss.Id, X = cx, Z = cz, Lit = false });
            TierDef o2 = T.Copy();
            o2.Guards = 1;
            o2.Nests = 2;
            m.PlaceFoes(o2);
        }
        else if (m.Kind == "survive")
        {
            m.Wave = 0;
            m.Clock = 9999;
        }
        else if (m.Kind == "rally")
        {
            m.Clock = 9999;
            m.RallyNext = 0;
            double fx = Sin(yaw);
            double fz = Cos(yaw);
            double pace = tier switch { 1 => 0.48, 2 => 0.64, 3 => 0.78, _ => 0.64 };
            double[] sides = [-7, 7, -14];
            for (int k = 0; k < 3; k++)
            {
                double side = sides[k];
                double x = start[0] + (fz * side) - (fx * (k == 2 ? 8 : 2));
                double z = start[1] - (fx * side) - (fz * (k == 2 ? 8 : 2));
                Foe f = m.AddFoe(FoeType.Rig, x, z);
                f.Race = 0;
                f.Pace = pace + (k * 0.03);
                f.Hp = f.MaxHp = 40;
                f.Yaw = yaw;
                f.Side = side > 0 ? 1 : -1;
                f.Home = [x, z];
            }

            TierDef o2 = T.Copy();
            o2.Guards = 1;
            o2.Nests = 1;
            o2.Rigs = 0;
            m.PlaceFoes(o2);
        }
        else
        {
            m.PlaceFoes(T);
        }

        double heat = Max(0, Min(5, o.Heat));
        m.Heat = heat;
        if (heat != 0)
        {
            foreach (Foe f in m.Foes)
            {
                f.Hp = f.MaxHp = Round(f.MaxHp * (1 + (0.1 * heat)));
            }
        }

        List<Foe> guards = m.Foes.FindAll(static f => !IsBoss(f) && f.Type != FoeType.Nest);
        double elites = Min(guards.Count, (tier switch { 1 => 0, 2 => 1, 3 => 2, _ => 0 }) + (m.Kind == "boss" ? Floor(heat / 2) : heat));
        while (elites-- > 0)
        {
            int i = (int)(Floor(m.Rand(Stream.Foes) * guards.Count) % guards.Count);
            Foe f = guards[i];
            guards.RemoveAt(i);
            m.MakeElite(f);
        }

        m.PlaceStunts();
        m.PlaceSpires();
        m.PlaceRelics();
        m.PlacePods();
        if (o.Ally is Pilot ally && ally != pilot)
        {
            Craft c = m.Craft;
            m.Ally = new Ally { Pilot = ally, El = Defs.El(ally), X = c.P.X, Y = c.P.Y + 3, Z = c.P.Z, Cd = 1 };
        }

        if (o.OdStart != 0)
        {
            m.Od = Min(1, o.OdStart);
        }

        m.BeatBegin();
        return m;
    }

    private void PlacePosts(int count, string kind, double spacing)
    {
        int tries = 0;
        while (Posts.Count < count && tries++ < 4000)
        {
            double x = 70 + (Rand(Stream.Place) * 372);
            double z = 70 + (Rand(Stream.Place) * 372);
            if (!Dry(x, z))
            {
                continue;
            }

            bool near = false;
            foreach (Post p in Posts)
            {
                if (Hypot(p.X - x, p.Z - z) < spacing - (tries * 0.01))
                {
                    near = true;
                    break;
                }
            }

            if (near)
            {
                continue;
            }

            Vec3d n = Land.Normal(x, z);
            if (n.Y < 0.9)
            {
                continue;
            }

            Posts.Add(new Post { Id = Posts.Count, Kind = kind, X = x, Z = z, Lit = false });
        }
    }

    private bool NearAny<TItem>(List<TItem> list, Func<TItem, double> dist, double r)
    {
        foreach (TItem p in list)
        {
            if (dist(p) < r)
            {
                return true;
            }
        }

        return false;
    }

    private void PlaceStunts()
    {
        Craft c = Craft;
        int lanes = 0;
        int pads = 0;
        int tries = 0;
        while ((lanes < 6 || pads < 6) && tries++ < 800)
        {
            double x = 40 + (Rand(Stream.Stunt) * 432);
            double z = 40 + (Rand(Stream.Stunt) * 432);
            double yaw = Rand(Stream.Stunt) * PI * 2;
            bool lane = lanes < 6;
            double fx = Sin(yaw);
            double fz = Cos(yaw);
            bool ok = true;
            for (int k = 0; k <= (lane ? 30 : 6) && ok; k += 3)
            {
                double px = x + (fx * k);
                double pz = z + (fz * k);
                if (!Dry(px, pz) || Land.Normal(px, pz).Y < 0.9 || px < 20 || pz < 20 || px > 492 || pz > 492)
                {
                    ok = false;
                }
            }

            if (!ok)
            {
                continue;
            }

            if (NearAny(Posts, p => Hypot(p.X - x, p.Z - z), 30))
            {
                continue;
            }

            if (Hypot(c.P.X - x, c.P.Z - z) < 14)
            {
                continue;
            }

            if (NearAny(Pads, p => Hypot(p.X - x, p.Z - z), 40))
            {
                continue;
            }

            Pads.Add(new Pad { Id = Pads.Count, X = x, Z = z, Yaw = yaw, Cd = 0 });
            if (lane)
            {
                Land.Cast(new LandCast { Kind = ShapeKind.Ramp, X = x + (fx * 16), Z = z + (fz * 16), Yaw = yaw, R = 4.2, H = 3.4, Len = 12, Dur = 0.001 });
                lanes++;
                double rx = x + (fx * 33);
                double rz = z + (fz * 33);
                double ry = Max(Land.H(rx, rz) + 4, Land.H(x, z) + 5);
                Rings.Add(new Ring { Id = Rings.Count, X = rx, Y = ry, Z = rz, Yaw = yaw, Cd = 0 });
            }
            else
            {
                pads++;
            }
        }

        Land.Step(0.01);
    }

    private void PlaceSpires()
    {
        Craft c = Craft;
        int groves = 0;
        int tries = 0;
        while (groves < 7 && tries++ < 400)
        {
            double x = 50 + (Rand(Stream.Spire) * 412);
            double z = 50 + (Rand(Stream.Spire) * 412);
            if (!Dry(x, z) || Land.Normal(x, z).Y < 0.88)
            {
                continue;
            }

            if (NearAny(Posts, p => Hypot(p.X - x, p.Z - z), 25) || NearAny(Pads, p => Hypot(p.X - x, p.Z - z), 25))
            {
                continue;
            }

            if (Hypot(c.P.X - x, c.P.Z - z) < 30)
            {
                continue;
            }

            if (NearAny(Spires, p => Hypot(p.X - x, p.Z - z), 60))
            {
                continue;
            }

            double n = 4 + Floor(Rand(Stream.Spire) * 3);
            double yaw = Rand(Stream.Spire) * PI * 2;
            for (int k = 0; k < n; k++)
            {
                double along = (k - ((n - 1) / 2)) * 5.5;
                double side = (Rand(Stream.Spire) - 0.5) * 4;
                double px = x + (Sin(yaw) * along) + (Cos(yaw) * side);
                double pz = z + (Cos(yaw) * along) - (Sin(yaw) * side);
                if (!Dry(px, pz))
                {
                    continue;
                }

                Spires.Add(new Spire { Id = Spires.Count, X = px, Z = pz, Up = true });
            }

            groves++;
        }
    }

    private void PlacePods()
    {
        Craft c = Craft;
        int tries = 0;
        double want = 12 - (2 * Heat);
        while (Pods.Count < want && tries++ < 600)
        {
            double ppx;
            double ppz;
            if (Posts.Count > 0)
            {
                Post p = Posts[(int)(Floor(Rand(Stream.Pod) * Posts.Count) % Posts.Count)];
                ppx = p.X;
                ppz = p.Z;
            }
            else
            {
                _ = Rand(Stream.Pod);
                ppx = 256;
                ppz = 256;
            }

            double a = Rand(Stream.Pod) * PI * 2;
            double r = 14 + (Rand(Stream.Pod) * 22);
            double x = ppx + (Cos(a) * r);
            double z = ppz + (Sin(a) * r);
            if (x < 40 || x > 472 || z < 40 || z > 472 || !Dry(x, z))
            {
                continue;
            }

            if (Hypot(c.P.X - x, c.P.Z - z) < 30)
            {
                continue;
            }

            if (NearAny(Pods, q => Hypot(q.X - x, q.Z - z), 7))
            {
                continue;
            }

            Pods.Add(new Pod { Id = Pods.Count, X = x, Z = z, Up = true });
            if (Rand(Stream.Pod) < 0.4)
            {
                double b = Rand(Stream.Pod) * PI * 2;
                double x2 = x + (Cos(b) * 7.5);
                double z2 = z + (Sin(b) * 7.5);
                if (Dry(x2, z2))
                {
                    Pods.Add(new Pod { Id = Pods.Count, X = x2, Z = z2, Up = true });
                }
            }
        }
    }

    private void Burst(Pod p)
    {
        if (!p.Up)
        {
            return;
        }

        p.Up = false;
        Stats.Pods++;
        Emit(EventKind.Pod, p.X, 0, p.Z, POD_R, p.Id);
        int n = 0;
        for (int i = 0; i < Foes.Count; i++)
        {
            Foe f = Foes[i];
            if (!f.Alive || f.Under != 0)
            {
                continue;
            }

            if (Hypot(f.X - p.X, f.Z - p.Z) > POD_R + f.Def.R)
            {
                continue;
            }

            n++;
            HurtFoe(f, POD_DMG * (IsBoss(f) ? 0.5 : 1), "pod");
            if (f.Alive && !IsBoss(f))
            {
                double dx = f.X - p.X;
                double dz = f.Z - p.Z;
                double d = Or(Hypot(dx, dz), 1);
                f.Vx += dx / d * 14;
                f.Vz += dz / d * 14;
                Toss(f, 0.9);
            }
        }

        if (n != 0)
        {
            Feat(80 + (40 * n), 1, "pod");
        }

        for (int i = 0; i < Pods.Count; i++)
        {
            Pod q = Pods[i];
            if (q.Up && Hypot(q.X - p.X, q.Z - p.Z) < POD_R + 1.5)
            {
                Burst(q);
            }
        }
    }

    private void StepPods()
    {
        Craft c = Craft;
        double sp = Hypot(c.V.X, c.V.Z);
        if (sp < 5)
        {
            return;
        }

        for (int i = 0; i < Pods.Count; i++)
        {
            Pod p = Pods[i];
            if (!p.Up)
            {
                continue;
            }

            if (Abs(c.P.X - p.X) > 3 || Abs(c.P.Z - p.Z) > 3)
            {
                continue;
            }

            if (Hypot(c.P.X - p.X, c.P.Z - p.Z) > 2.6)
            {
                continue;
            }

            if (c.P.Y - Land.H(p.X, p.Z) > 4)
            {
                continue;
            }

            Burst(p);
        }
    }

    private void PlaceRelics()
    {
        Craft c = Craft;
        int tries = 0;
        while (Relics.Count < 5 && tries++ < 300)
        {
            double x = 60 + (Rand(Stream.Relic) * 392);
            double z = 60 + (Rand(Stream.Relic) * 392);
            if (!Dry(x, z) || Land.Normal(x, z).Y < 0.9)
            {
                continue;
            }

            if (Hypot(c.P.X - x, c.P.Z - z) < 45)
            {
                continue;
            }

            if (NearAny(Relics, p => Hypot(p.X - x, p.Z - z), 90) || NearAny(Posts, p => Hypot(p.X - x, p.Z - z), 20))
            {
                continue;
            }

            Relics.Add(new Relic { Id = Relics.Count, X = x, Z = z, Kind = Defs.RelicRing[Relics.Count % 3], Back = 0 });
        }
    }

    private void StepRelics(double dt)
    {
        if (Borrowed is not null)
        {
            Borrowed.T -= dt;
            if (Borrowed.T <= 0)
            {
                Borrowed = null;
                Emit(EventKind.RelicEnd);
            }
        }

        Craft c = Craft;
        for (int ri = 0; ri < Relics.Count; ri++)
        {
            Relic p = Relics[ri];
            if (p.Back > T)
            {
                continue;
            }

            if (Abs(c.P.X - p.X) > 4 || Abs(c.P.Z - p.Z) > 4)
            {
                continue;
            }

            if (Hypot(c.P.X - p.X, c.P.Z - p.Z) > 3.4)
            {
                continue;
            }

            if (c.P.Y - Land.H(p.X, p.Z) > 5)
            {
                continue;
            }

            p.Back = T + RELIC_BACK;
            Borrowed = new RelicHeld { Kind = p.Kind, T = RELIC_T };
            Gun.Heat = 0;
            Gun.Over = 0;
            Gun.Cd = 0;
            Stats.Relics++;
            Emit(EventKind.Relic, p.X, 0, p.Z, 0, p.Id);
            int n = 1 + Tier;
            double a0 = Rand(Stream.Relic) * PI * 2;
            for (int k = 0; k < n; k++)
            {
                double a = a0 + ((double)k / n * PI * 2);
                double x = p.X + (Cos(a) * 16);
                double z = p.Z + (Sin(a) * 16);
                if (!Dry(x, z))
                {
                    continue;
                }

                FoeType[] keepers = [FoeType.Melee, FoeType.Lead, FoeType.Charger];
                Foe f = AddFoe(keepers[k % 3], x, z);
                f.Bare = true;
            }

            Emit(EventKind.Ambush, p.X, 0, p.Z);
            p.Kind = Defs.RelicRing[(Array.IndexOf(Defs.RelicRing, p.Kind) + 1) % 3];
        }
    }

    private void StepSpires()
    {
        Craft c = Craft;
        double sp = Hypot(c.V.X, c.V.Z);
        if (sp < 7)
        {
            return;
        }

        foreach (Spire p in Spires)
        {
            if (!p.Up)
            {
                continue;
            }

            if (Abs(c.P.X - p.X) > 3 || Abs(c.P.Z - p.Z) > 3)
            {
                continue;
            }

            if (Hypot(c.P.X - p.X, c.P.Z - p.Z) > 2.6)
            {
                continue;
            }

            if (c.P.Y - Land.H(p.X, p.Z) > 4.5)
            {
                continue;
            }

            p.Up = false;
            if (!(c.Air > 0.1 || c.Boost > 0))
            {
                c.V = new Vec3d(c.V.X * 0.93, c.V.Y, c.V.Z * 0.93);
            }

            Stats.Smashed++;
            Feat(60, 1, "smash");
            AddShard(Stats.Smashed % 4 == 0 ? 1 : 0, p.X, p.Z);
            Emit(EventKind.Smash, p.X, Land.H(p.X, p.Z), p.Z, sp, p.Id);
        }
    }

    private double[] StartPoint()
    {
        double cx = 0;
        foreach (Post p in Posts)
        {
            cx += p.X;
        }

        cx /= Posts.Count;
        double cz = 0;
        foreach (Post p in Posts)
        {
            cz += p.Z;
        }

        cz /= Posts.Count;
        double[] best = [256, 256];
        double bestD = -1;
        for (int k = 0; k < 400; k++)
        {
            double x = 60 + (Rand(Stream.Place) * 392);
            double z = 60 + (Rand(Stream.Place) * 392);
            if (!Dry(x, z) || Land.Normal(x, z).Y < 0.93)
            {
                continue;
            }

            double d = Hypot(x - cx, z - cz);
            if (NearAny(Posts, p => Hypot(p.X - x, p.Z - z), 70))
            {
                continue;
            }

            if (d > bestD)
            {
                bestD = d;
                best = [x, z];
            }
        }

        return best;
    }

    /// <summary>Add a foe at (x, z).</summary>
    public Foe AddFoe(FoeType type, double x, double z)
    {
        FoeDef d = Defs.Foes[(int)type];
        var f = new Foe { Id = ++Uid, Type = type, X = x, Z = z, Y = Land.H(x, z), Hp = d.Hp, MaxHp = d.Hp, Alive = true };
        Foes.Add(f);
        return f;
    }

    private void PlaceFoes(TierDef T)
    {
        int count = Posts.Count;
        for (int i = 0; i < count; i++)
        {
            Post p = Posts[i];
            if (p.Kind == "boss")
            {
                continue;
            }

            for (int k = 0; k < T.Guards; k++)
            {
                double a = Rand(Stream.Foes) * PI * 2;
                AddFoe(T.Kinds[(i + k) % T.Kinds.Length], p.X + (Cos(a) * 22), p.Z + (Sin(a) * 22));
            }
        }

        int tries = 0;
        int nests = 0;
        while (nests < T.Nests && tries++ < 500)
        {
            double x = 60 + (Rand(Stream.Foes) * 392);
            double z = 60 + (Rand(Stream.Foes) * 392);
            if (!Dry(x, z))
            {
                continue;
            }

            if (Hypot(x - Craft.P.X, z - Craft.P.Z) < 120)
            {
                continue;
            }

            if (NearAny(Posts, p => Hypot(p.X - x, p.Z - z), 40))
            {
                continue;
            }

            AddFoe(FoeType.Nest, x, z).Spawn = nests % T.Every;
            nests++;
        }

        int rigs = T.Rigs;
        tries = 0;
        while (rigs > 0 && tries++ < 300)
        {
            double x = 60 + (Rand(Stream.Rig) * 392);
            double z = 60 + (Rand(Stream.Rig) * 392);
            if (!Dry(x, z))
            {
                continue;
            }

            if (Hypot(x - Craft.P.X, z - Craft.P.Z) < 160)
            {
                continue;
            }

            Foe f = AddFoe(rigs == 1 && Tier >= 3 ? FoeType.HeavyRig : FoeType.Rig, x, z);
            f.Home = [x, z];
            f.Yaw = Rand(Stream.Rig) * PI * 2;
            rigs--;
        }
    }

    // ── score and the combo ──

    private void MakeElite(Foe f)
    {
        f.Elite = Defs.Affixes[(int)(Floor(Rand(Stream.Foes) * Defs.Affixes.Length) % Defs.Affixes.Length)];
        f.Hp = f.MaxHp = Round(f.MaxHp * 2.5);
        Emit(EventKind.Elite, 0, 0, 0, 0, f.Id);
    }

    private void AddShard(double n, double x, double z)
    {
        if (n == 0)
        {
            return;
        }

        Shards += n;
        Emit(EventKind.Shard, x, 0, z, n);
    }

    private void Feat(double pts, double links, string what)
    {
        _ = what;
        Combo k = Combo;
        double before = k.N;
        k.N += Or(links, 1);
        k.T = COMBO_T;
        k.Best = Max(k.Best, k.N);
        double mult = 1 + (Floor(k.N / 5) * 0.5);
        double got = Round(pts * mult);
        Score += got;
        Od = Min(1, Od + (pts / 4000 * Build.OdRate));
        Emit(EventKind.Feat, 0, 0, 0, got);
        if (Floor(k.N / 8) > Floor(before / 8))
        {
            MintDie('O');
            Emit(EventKind.Combo, 0, 0, 0, k.N);
        }
    }

    // ── the dice ──

    private void Roll()
    {
        int take = System.Math.Min(4, Pool);
        var got = new List<char>();
        for (int i = 0; i < take; i++)
        {
            int k = 3 - i;
            char[] faces = k < Build.DiceEl
                ? Defs.ElDie(Defs.El(Pilot))
                : k < Build.DiceEl + Build.DiceOmni ? Defs.OmniDie : Defs.Plain;
            got.Add(faces[(int)Floor(Rand(Stream.Dice) * faces.Length)]);
        }

        Pool -= take;
        Held.AddRange(got);
        Emit(EventKind.Roll, 0, 0, 0, got.Count);
    }

    /// <summary>Spend one die: an AP ('A'), or an element die of el (Omni pays when there is none of el).</summary>
    public bool Spend(char el)
    {
        int k = Mint.FindIndex(x => x.D == el);
        if (k < 0 && el != 'A')
        {
            k = Mint.FindIndex(static x => x.D == 'O');
        }

        if (k >= 0)
        {
            Mint.RemoveAt(k);
            return true;
        }

        int i = Held.IndexOf(el);
        if (i < 0 && el != 'A')
        {
            i = Held.IndexOf('O');
        }

        if (i < 0)
        {
            return false;
        }

        Held.RemoveAt(i);
        Pool++;
        return true;
    }

    private bool Has(char el) => Held.Contains(el) || Mint.Exists(x => x.D == el);

    /// <summary>Whether a die of el can be spent.</summary>
    public bool Can(char el) => Has(el) || (el != 'A' && Has('O'));

    private void MintDie(char d)
    {
        Mint.Add(new Minted { D = d, Until = Beat.N + 1 });
        Emit(EventKind.Mint);
    }
}
