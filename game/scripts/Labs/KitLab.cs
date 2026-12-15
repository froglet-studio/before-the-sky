using BeforeTheSky.Sim;
using Koto.Math;
using Koto.Sim;
using static System.Math;

namespace BeforeTheSky.Labs;

/// <summary>A practice rig: a dummy that circles the start for Charge to hit.</summary>
public sealed class KitRig
{
    /// <summary>Its index.</summary>
    public int Id;

    /// <summary>The centre of its round.</summary>
    public double Ax, Az;

    /// <summary>The radius of its round, metres.</summary>
    public double Rad;

    /// <summary>Its angular speed, radians a second.</summary>
    public double W;

    /// <summary>Where on its round it is, radians.</summary>
    public double Ang;

    /// <summary>Its speed as a share of its own (fields slow it).</summary>
    public double Rate = 1;

    /// <summary>Charge damage gathered toward the next whole point.</summary>
    public double Shock;

    /// <summary>Seconds it is stuck in a pit.</summary>
    public double Stuck;

    /// <summary>Health.</summary>
    public double Hp;

    /// <summary>Whether it is up.</summary>
    public bool Alive = true;

    /// <summary>Seconds until it comes back.</summary>
    public double Down;

    /// <summary>How far a shove has carried it off its round.</summary>
    public double Ox, Oz;

    /// <summary>The shove's speed.</summary>
    public double Vx, Vz;

    /// <summary>Where it is.</summary>
    public double X, Y, Z;
}

/// <summary>A crystal spire: drive to it to take a crystal of its element; it grows another a while later.</summary>
public sealed class KitSpire
{
    /// <summary>Its element.</summary>
    public char El;

    /// <summary>Where it stands.</summary>
    public double X, Y, Z;

    /// <summary>Whether it holds a crystal.</summary>
    public bool Ready = true;

    /// <summary>Seconds until it grows one.</summary>
    public double T;
}

/// <summary>What happened in the lab, for the view: a cast, a refusal, a hit, a reaction, a crystal taken...</summary>
public sealed class KitEvent
{
    /// <summary>cast, no, hit, down, react, spring, take, swap or fold.</summary>
    public required string Kind { get; init; }

    /// <summary>The element, when one is involved.</summary>
    public char El { get; init; }

    /// <summary>A name: the ability's, the reaction's or the vessel's.</summary>
    public string? Name { get; init; }

    /// <summary>A line of text.</summary>
    public string? Text { get; init; }

    /// <summary>Where.</summary>
    public double X { get; init; }

    /// <summary>Where.</summary>
    public double Y { get; init; }

    /// <summary>Where.</summary>
    public double Z { get; init; }

    /// <summary>A second point: a fold's end, a bolt's leap.</summary>
    public Vec3d To { get; init; }

    /// <summary>A number: damage, rigs hit, a radius.</summary>
    public double N { get; init; }
}

/// <summary>The lab's running totals: what was spent, cast, refused, built, cut, taken, done and set off.</summary>
public sealed class KitLedger
{
    /// <summary>Crystals spent, by element.</summary>
    public int[] Spent = new int[4];

    /// <summary>Casts, by element.</summary>
    public int[] Casts = new int[4];

    /// <summary>Casts refused for want of a crystal.</summary>
    public int Refused;

    /// <summary>m³ laid down.</summary>
    public double Added;

    /// <summary>m³ cut away.</summary>
    public double Removed;

    /// <summary>Crystals taken from spires.</summary>
    public int Taken;

    /// <summary>Damage done to rigs.</summary>
    public double Dmg;

    /// <summary>Reactions set off, by key.</summary>
    public SortedDictionary<string, int> Reactions = new(StringComparer.Ordinal);

    /// <summary>Times the spring threw the vessel.</summary>
    public int Springs;
}

/// <summary>The input for one step of the lab.</summary>
public sealed class KitInput
{
    /// <summary>−1 to 1.</summary>
    public double Throttle;

    /// <summary>−1 to 1.</summary>
    public double Steer;

    /// <summary>−1 to 1 (in the air).</summary>
    public double Pitch;

    /// <summary>The handbrake.</summary>
    public bool Handbrake;

    /// <summary>A press: C, M, S or T (a slot), swap, right, free or null.</summary>
    public string? Act;
}

/// <summary>
/// The vessel kits lab (Lab 3, ported from labs/vessel-kits/src/lab.js): four vessels on the prototype's land and exact
/// craft physics, each with four aphysical abilities paid in crystals, which reshape the land, hurt rigs or bend the
/// vessel's own clock, and pour their element into the land, where fields act and react. Plain data, a fixed step,
/// seeded, deterministic.
/// </summary>
public sealed class KitLab
{
    /// <summary>The step, seconds.</summary>
    public const double Dt = 1.0 / 120;

    private sealed class Op
    {
        public required int[] Idx;
        public required float[] Dh;
        public double T;
        public double Dur;
        public required int[] Box;
    }

    private readonly List<Op> ops = [];
    private readonly List<(double T, Vec3d P, Vec3d V, Quatd Q, Vec3d W)> hist = [];
    private uint rngRigs, rngSpires;
    private CraftSpec bodySpec = new();
    private CraftSpec? clampSpec;
    private double walls = -1, wallsNext, trail, upside;
    private (int Id, double T, double Shock)? tether;

    /// <summary>The seed.</summary>
    public int Seed { get; private init; }

    /// <summary>Seconds since it began.</summary>
    public double Time { get; private set; }

    /// <summary>The land.</summary>
    public required Land Land { get; init; }

    /// <summary>Where the lab began, and facing which way.</summary>
    public (double X, double Z, double Yaw) Home { get; private init; }

    /// <summary>The vessel the pilot is in.</summary>
    public VesselDef Vessel { get; private set; } = KitRules.Vessels[0];

    /// <summary>Its body.</summary>
    public Craft Craft { get; private set; } = new();

    /// <summary>The pilot's crystals, by element in C, M, S, T order (carried across vessels).</summary>
    public int[] Tanks { get; } = [KitRules.TankStart, KitRules.TankStart, KitRules.TankStart, KitRules.TankStart];

    /// <summary>Free crystals: casts cost nothing.</summary>
    public bool Free { get; set; }

    /// <summary>Seconds of Clamp left.</summary>
    public double ClampLeft { get; private set; }

    /// <summary>Seconds of Surge left.</summary>
    public double SurgeLeft { get; private set; }

    /// <summary>The practice rigs.</summary>
    public List<KitRig> Rigs { get; } = [];

    /// <summary>The crystal spires.</summary>
    public List<KitSpire> Spires { get; } = [];

    /// <summary>The fields in the land.</summary>
    public required KitEther Ether { get; init; }

    /// <summary>The running totals.</summary>
    public KitLedger Ledger { get; } = new();

    /// <summary>What happened since the reader last cleared it.</summary>
    public List<KitEvent> Events { get; } = [];

    /// <summary>The input the last step ran with.</summary>
    public KitInput Input { get; private set; } = new();

    /// <summary>When each slot was last cast, in C, M, S, T order.</summary>
    private readonly double[] last = [-9, -9, -9, -9];

    /// <summary>Whether the Harpoon holds a rig, and which.</summary>
    public int TetherRig => tether?.Id ?? -1;

    /// <summary>A lab on a seeded country, or on the land given.</summary>
    /// <param name="seed">The seed.</param>
    /// <param name="vessel">The vessel to start in.</param>
    /// <param name="land">The land, or null for the seed's country.</param>
    /// <param name="at">Where to start, or null for the flattest dry ground near the middle.</param>
    /// <param name="rigs">Whether the practice rigs circle the start.</param>
    /// <param name="spires">Whether spires grow.</param>
    public static KitLab Make(int seed, string? vessel = null, Land? land = null, (double X, double Z, double Yaw)? at = null, bool rigs = true, bool spires = true)
    {
        land ??= Land.Make(seed);
        (double X, double Z, double Yaw) home = at ?? FindStart(land, seed);
        var L = new KitLab
        {
            Seed = seed,
            Land = land,
            Home = home,
            Ether = new KitEther(Land.N * Land.N, Land.N),
            rngRigs = Mulberry32.Seed((seed * 7) + 1),
            rngSpires = Mulberry32.Seed((seed * 11) + 3),
        };
        L.Mount(vessel, new Vec3d(home.X, land.H(home.X, home.Z) + 1.3, home.Z), home.Yaw);
        if (rigs)
        {
            L.MakeRigs();
        }

        if (spires)
        {
            L.MakeSpires();
        }

        return L;
    }

    private static (double X, double Z, double Yaw) FindStart(Land land, int seed)
    {
        // the flattest dry ground near the middle, searched in a seeded spiral
        uint r = Mulberry32.Seed((seed * 31) + 7);
        (double X, double Z, double Yaw, double Flat)? best = null;
        for (int k = 0; k < 400; k++)
        {
            double rad = 10 + (k / 400.0 * 150);
            double a = Mulberry32.Next(ref r) * PI * 2;
            double x = 256 + (Cos(a) * rad), z = 256 + (Sin(a) * rad);
            if (land.H(x, z) < land.Water + 2.5)
            {
                continue;
            }

            double flat = 1;
            foreach ((double dx, double dz) in (ReadOnlySpan<(double, double)>)[(0, 0), (8, 0), (-8, 0), (0, 8), (0, -8)])
            {
                flat = Min(flat, land.Normal(x + dx, z + dz).Y);
            }

            if (best is null || flat > best.Value.Flat)
            {
                best = (x, z, Mulberry32.Next(ref r) * PI * 2, flat);
            }

            if (flat > 0.995)
            {
                break;
            }
        }

        return best is { } b ? (b.X, b.Z, b.Yaw) : (256, 256, 0);
    }

    /// <summary>Put the pilot in a vessel at p facing yaw, keeping the motion if a craft is already moving.</summary>
    /// <param name="id">The vessel.</param>
    /// <param name="p">Where.</param>
    /// <param name="yaw">Facing, radians.</param>
    public void Mount(string? id, Vec3d p, double yaw)
    {
        Craft? old = Craft.Wheels.Length > 0 ? Craft : null;
        Vessel = KitRules.Vessel(id);
        bodySpec = CraftSpec.Of(Vessel.Body);
        AbilityDef kt = Vessel.Kit['T'];
        clampSpec = null;
        if (kt.Id == "clamp")
        {
            // the Clamp's body: the same craft with its grip and pull multiplied (aphysical, so it is a plain swap)
            clampSpec = CraftSpec.Of(Vessel.Body);
            clampSpec.Mu *= kt.Grip;
            clampSpec.MuSlide *= kt.Grip;
            clampSpec.Force *= kt.Pull;
            clampSpec.Power *= kt.Pull;
        }

        Craft c = Craft.Make(bodySpec, p, yaw);
        if (old is not null)
        {
            c.Q = old.Q;
            c.V = old.V;
            c.W = old.W;
            c.P = c.P with { Y = Max(c.P.Y, Land.H(c.P.X, c.P.Z) + 1.5) };
        }

        Craft = c;
        ClampLeft = 0;
        SurgeLeft = 0;
        walls = -1;
        tether = null;
        hist.Clear();
    }

    private void MakeRigs()
    {
        for (int i = 0; i < KitRules.RigCount; i++)
        {
            double rad = KitRules.RingNear + (Mulberry32.Next(ref rngRigs) * (KitRules.RingFar - KitRules.RingNear));
            double sp = KitRules.RigSlow + (Mulberry32.Next(ref rngRigs) * (KitRules.RigFast - KitRules.RigSlow));
            double dir = Mulberry32.Next(ref rngRigs) < 0.5 ? -1 : 1;
            Rigs.Add(new KitRig { Id = i, Ax = Home.X, Az = Home.Z, Rad = rad, W = sp / rad * dir, Ang = Mulberry32.Next(ref rngRigs) * PI * 2, Hp = KitRules.RigHp });
        }

        StepRigs(0);
    }

    /// <summary>A still practice rig at x, z (for the bars).</summary>
    /// <param name="x">x, metres.</param>
    /// <param name="z">z, metres.</param>
    public KitRig Rig(double x, double z)
    {
        var r = new KitRig { Id = Rigs.Count, Ax = x, Az = z, Hp = KitRules.RigHp, X = x, Y = Land.H(x, z), Z = z };
        Rigs.Add(r);
        return r;
    }

    private void MakeSpires()
    {
        foreach (char el in KitRules.Order)
        {
            for (int i = 0; i < KitRules.Spires; i++)
            {
                for (int tries = 0; tries < 60; tries++)
                {
                    double a = Mulberry32.Next(ref rngSpires) * PI * 2;
                    double rad = KitRules.SpreadNear + (Mulberry32.Next(ref rngSpires) * (KitRules.SpreadFar - KitRules.SpreadNear));
                    double x = Math.Clamp(Home.X + (Cos(a) * rad), 50, 462), z = Math.Clamp(Home.Z + (Sin(a) * rad), 50, 462);
                    if (Land.H(x, z) < Land.Water + 1 || Spires.Exists(s => Hypot(s.X - x, s.Z - z) < 18))
                    {
                        continue;
                    }

                    Spires.Add(new KitSpire { El = el, X = x, Y = Land.H(x, z), Z = z });
                    break;
                }
            }
        }
    }

    private static double Hypot(double a, double b) => Sqrt((a * a) + (b * b));

    private static int Slot(char el) => Array.IndexOf(KitRules.Order, el);

    // ── the land: reshaping toward a target surface, laid in over a while ──

    private void CellsAhead(double x, double z, double yaw, double a0, double a1, double w, Action<int, int, double, double> f)
    {
        double s = Sin(yaw), c = Cos(yaw);
        double minX = double.MaxValue, maxX = double.MinValue, minZ = double.MaxValue, maxZ = double.MinValue;
        foreach ((double a, double sd) in (ReadOnlySpan<(double, double)>)[(a0, -w), (a0, w), (a1, -w), (a1, w)])
        {
            double px = x + (s * a) + (c * sd), pz = z + (c * a) - (s * sd);
            minX = Min(minX, px);
            maxX = Max(maxX, px);
            minZ = Min(minZ, pz);
            maxZ = Max(maxZ, pz);
        }

        int i0 = Max(1, (int)Floor(minX / Land.Cell)), i1 = Min(Land.N - 2, (int)Ceiling(maxX / Land.Cell));
        int j0 = Max(1, (int)Floor(minZ / Land.Cell)), j1 = Min(Land.N - 2, (int)Ceiling(maxZ / Land.Cell));
        for (int j = j0; j <= j1; j++)
        {
            for (int i = i0; i <= i1; i++)
            {
                double dx = (i * Land.Cell) - x, dz = (j * Land.Cell) - z;
                double along = (dx * s) + (dz * c), side = (dx * c) - (dz * s);
                if (along < a0 || along > a1 || Abs(side) > w)
                {
                    continue;
                }

                f(i, j, along, side);
            }
        }
    }

    private (double Added, double Removed, List<int> Cells) Reshape(List<(int K, double Target)> list, double dur, bool now = false)
    {
        var idx = new List<int>();
        var dh = new List<float>();
        double added = 0, removed = 0;
        int i0 = int.MaxValue, j0 = int.MaxValue, i1 = -1, j1 = -1;
        double area = Land.Cell * Land.Cell;
        foreach ((int k, double target) in list)
        {
            double t = Math.Clamp(target, Land.Base[k] - KitRules.Dig, Land.Base[k] + KitRules.Raise);
            double d = t - Land.Hts[k];
            if (Abs(d) < 1e-4)
            {
                continue;
            }

            idx.Add(k);
            dh.Add((float)d);
            if (d > 0)
            {
                added += d * area;
            }
            else
            {
                removed -= d * area;
            }

            int i = k % Land.N, j = k / Land.N;
            i0 = Min(i0, i);
            i1 = Max(i1, i);
            j0 = Min(j0, j);
            j1 = Max(j1, j);
        }

        if (idx.Count > 0 && now)
        {
            // at once: for a vessel that must not spend a step inside the hill it lands in
            for (int q = 0; q < idx.Count; q++)
            {
                Land.Hts[idx[q]] += dh[q];
            }

            MarkDirty([i0, j0, i1, j1]);
        }
        else if (idx.Count > 0)
        {
            ops.Add(new Op { Idx = [.. idx], Dh = [.. dh], Dur = Max(dur, 1e-3), Box = [i0, j0, i1, j1] });
        }

        Ledger.Added += added;
        Ledger.Removed += removed;
        return (added, removed, idx);
    }

    private void MarkDirty(int[] b)
    {
        int[]? d = Land.Dirty;
        Land.Dirty = d is null ? [b[0], b[1], b[2], b[3]] : [Min(d[0], b[0]), Min(d[1], b[1]), Max(d[2], b[2]), Max(d[3], b[3])];
    }

    private void StepOps(double dt)
    {
        if (ops.Count == 0)
        {
            return;
        }

        foreach (Op o in ops)
        {
            double t0 = o.T;
            o.T = Min(o.Dur, o.T + dt);
            double a = (o.T - t0) / o.Dur;
            if (a <= 0)
            {
                continue;
            }

            for (int q = 0; q < o.Idx.Length; q++)
            {
                Land.Hts[o.Idx[q]] += (float)(o.Dh[q] * a);
            }

            MarkDirty(o.Box);
        }

        ops.RemoveAll(static o => o.T >= o.Dur);
    }

    private static double Smooth(double t) => t * t * (3 - (2 * t));

    private double Off(double dx, double dz, double yaw) => Abs(Mission.WrapAngle(Atan2(dx, dz) - yaw));

    private KitRig? Nearest(double range, double cone)
    {
        Craft c = Craft;
        double yaw = c.YawOf();
        KitRig? best = null;
        double bd = range;
        foreach (KitRig r in Rigs)
        {
            if (!r.Alive)
            {
                continue;
            }

            double dx = r.X - c.P.X, dz = r.Z - c.P.Z, d = Hypot(dx, dz);
            if (d < bd && Off(dx, dz, yaw) <= cone * PI / 180)
            {
                bd = d;
                best = r;
            }
        }

        return best;
    }

    private List<(int, double)> Bowl(double x, double z, double r, double level, double depth)
    {
        var o = new List<(int, double)>();
        foreach (int k in Ether.Disc(Land.Cell, x, z, r))
        {
            double dx = ((k % Land.N) * Land.Cell) - x, dz = ((k / Land.N) * Land.Cell) - z;
            double floor = level - (depth * (1 - (((dx * dx) + (dz * dz)) / (r * r))));
            if (floor < Land.Hts[k])
            {
                o.Add((k, floor));
            }
        }

        return o;
    }

    /// <summary>Run one ability. Returns the cells it leaves energized, and what the event says.</summary>
    private (List<int> Cells, double N, Vec3d To) Run(AbilityDef a)
    {
        Craft c = Craft;
        double yaw = c.YawOf();
        double h0 = Land.H(c.P.X, c.P.Z);
        var list = new List<(int, double)>();
        switch (a.Id)
        {
            case "causeway":
                {
                    // Mass: a raised road, filled up to a surface set by the ground under the vessel
                    double end = a.Start + a.Len;
                    CellsAhead(c.P.X, c.P.Z, yaw, a.Start, end + (a.Rise / a.Shoulder) + 1, a.Half + (a.Rise / a.Shoulder) + 1, (i, j, al, sd) =>
                    {
                        double top = h0 + (a.Rise * Smooth(Math.Clamp((al - a.Start) / a.Ramp, 0, 1)));
                        top -= Max(0, al - end) * a.Shoulder;
                        top -= Max(0, Abs(sd) - a.Half) * a.Shoulder;
                        int k = (j * Land.N) + i;
                        if (top > Land.Hts[k])
                        {
                            list.Add((k, top));
                        }
                    });
                    return (Reshape(list, a.Dur).Cells, 0, default);
                }

            case "kicker":
                {
                    // Mass: the prototype's ramp, laid on the land as it is
                    var op = new LandCast { Kind = ShapeKind.Ramp, X = c.P.X + (Sin(yaw) * a.Ahead), Z = c.P.Z + (Cos(yaw) * a.Ahead), Yaw = yaw, R = a.R, H = a.H, Len = a.Len };
                    CellsAhead(op.X, op.Z, yaw, 0, a.Len + 3, a.R + 2, (i, j, _, _) =>
                    {
                        double dh = Land.Shape(op, i * Land.Cell, j * Land.Cell);
                        int k = (j * Land.N) + i;
                        if (dh > 0)
                        {
                            list.Add((k, Land.Hts[k] + dh));
                        }
                    });
                    return (Reshape(list, a.Dur).Cells, 0, default);
                }

            case "bore":
                {
                    // Space: everything ahead cut down to just below the ground under the vessel
                    double end = a.Start + a.Len;
                    CellsAhead(c.P.X, c.P.Z, yaw, 0.5, end + 12, a.Half + 12, (i, j, al, sd) =>
                    {
                        double floor = h0 - a.Depth;
                        floor += Max(0, Abs(sd) - a.Half) * a.Shoulder;
                        floor += Max(0, a.Start - al) * a.Shoulder;
                        floor += Max(0, al - end) * a.Shoulder;
                        int k = (j * Land.N) + i;
                        if (floor < Land.Hts[k])
                        {
                            list.Add((k, floor));
                        }
                    });
                    return (Reshape(list, a.Dur).Cells, 0, default);
                }

            case "scoop":
                {
                    // Space: a round bite ahead, a bowl whose rim is the vessel's own level
                    double cx = c.P.X + (Sin(yaw) * a.Ahead), cz = c.P.Z + (Cos(yaw) * a.Ahead);
                    CellsAhead(cx, cz, yaw, -a.R, a.R, a.R, (i, j, al, sd) =>
                    {
                        double d2 = ((al * al) + (sd * sd)) / (a.R * a.R);
                        if (d2 > 1)
                        {
                            return;
                        }

                        double floor = h0 - (a.Depth * (1 - d2));
                        int k = (j * Land.N) + i;
                        if (floor < Land.Hts[k])
                        {
                            list.Add((k, floor));
                        }
                    });
                    return (Reshape(list, a.Dur).Cells, a.R, new Vec3d(cx, h0, cz));
                }

            case "clamp":
                ClampLeft = a.Dur;
                return ([], 0, default);

            case "surge":
                SurgeLeft = a.Dur;
                return ([], 0, default);

            case "lance":
                {
                    int hits = 0;
                    foreach (KitRig r in Rigs)
                    {
                        if (!r.Alive)
                        {
                            continue;
                        }

                        double dx = r.X - c.P.X, dz = r.Z - c.P.Z, d = Hypot(dx, dz);
                        if (d > a.Range || Off(dx, dz, yaw) > a.Cone * PI / 180)
                        {
                            continue;
                        }

                        Hurt(r, a.Dmg);
                        r.Vx += dx / (d == 0 ? 1 : d) * a.Shove;
                        r.Vz += dz / (d == 0 ? 1 : d) * a.Shove;
                        hits++;
                    }

                    // the ground in the cone is left charged
                    var cells = new List<int>();
                    double half = a.Cone * PI / 180;
                    CellsAhead(c.P.X, c.P.Z, yaw, 2, a.Range, a.Range, (i, j, al, sd) =>
                    {
                        if (Hypot(al, sd) <= a.Range && Abs(Atan2(sd, al)) <= half)
                        {
                            cells.Add((j * Land.N) + i);
                        }
                    });
                    return (cells, hits, default);
                }

            case "bolt":
                {
                    KitRig? best = Nearest(a.Range, a.Cone);
                    var cells = new List<int>();
                    Vec3d to = default;
                    if (best is not null)
                    {
                        Hurt(best, a.Dmg);
                        cells.AddRange(Ether.Disc(Land.Cell, best.X, best.Z, 4));
                        to = new Vec3d(best.X, best.Y + 1, best.Z);
                        KitRig? next = null;
                        double nd = a.Chain;
                        foreach (KitRig r in Rigs)
                        {
                            if (!r.Alive || r == best)
                            {
                                continue;
                            }

                            double d = Hypot(r.X - best.X, r.Z - best.Z);
                            if (d < nd)
                            {
                                nd = d;
                                next = r;
                            }
                        }

                        if (next is not null)
                        {
                            Hurt(next, a.ChainDmg);
                            cells.AddRange(Ether.Disc(Land.Cell, next.X, next.Z, 4));
                        }
                    }

                    return (cells, best is null ? 0 : 1, to);
                }

            case "walls":
                walls = a.Dur;
                wallsNext = 0;
                return ([], 0, default);

            case "pillar":
                {
                    foreach (int k in Ether.Disc(Land.Cell, c.P.X, c.P.Z, a.R + 2))
                    {
                        double d = Hypot(((k % Land.N) * Land.Cell) - c.P.X, ((k / Land.N) * Land.Cell) - c.P.Z);
                        double top = h0 + a.Rise - (Max(0, d - a.R) * 2);
                        if (top > Land.Hts[k])
                        {
                            list.Add((k, top));
                        }
                    }

                    return (Reshape(list, a.Dur).Cells, 0, default);
                }

            case "sinkhole":
                {
                    KitRig? best = Nearest(a.Range, a.Cone);
                    double x = best?.X ?? (c.P.X + (Sin(yaw) * a.Ahead)), z = best?.Z ?? (c.P.Z + (Cos(yaw) * a.Ahead));
                    List<int> cells = Reshape(Bowl(x, z, a.R, Land.H(x, z), a.Depth), a.Dur).Cells;
                    if (best is not null)
                    {
                        best.Stuck = 4;
                    }

                    return (cells, a.R, new Vec3d(x, Land.H(x, z), z));
                }

            case "blink":
                {
                    // fold ahead through anything; the space left behind is taken out of the land
                    Vec3d from = c.P;
                    double tx = Math.Clamp(c.P.X + (Sin(yaw) * a.Dist), 42, 470), tz = Math.Clamp(c.P.Z + (Cos(yaw) * a.Dist), 42, 470);
                    bool exitUp = Land.H(tx, tz) > h0 + 1;
                    List<(int, double)> bowl = Bowl(from.X, from.Z, a.R, h0, a.Depth);
                    if (exitUp)
                    {
                        // it comes out inside a hill: a pocket at its own level where it lands
                        bowl.AddRange(Bowl(tx, tz, a.R, h0 + a.Depth, a.Depth));
                    }

                    List<int> cells = Reshape(bowl, a.Dur, now: true).Cells;
                    double g1 = Land.H(tx, tz);
                    c.P = new Vec3d(tx, Max(c.P.Y - h0 + g1, g1 + 1.2), tz);
                    Unanchor();
                    Events.Add(new KitEvent { Kind = "fold", El = 'S', X = from.X, Y = from.Y, Z = from.Z, To = c.P });
                    cells.AddRange(Ether.Disc(Land.Cell, from.X, from.Z, 5));
                    return (cells, 0, c.P);
                }

            case "rewind":
                {
                    double want = Time - a.Back;
                    Vec3d from = c.P;
                    if (hist.Count > 0)
                    {
                        (double T, Vec3d P, Vec3d V, Quatd Q, Vec3d W) h = hist[0];
                        foreach ((double T, Vec3d P, Vec3d V, Quatd Q, Vec3d W) e in hist)
                        {
                            if (e.T <= want)
                            {
                                h = e;
                            }
                        }

                        c.P = h.P;
                        c.V = h.V;
                        c.Q = h.Q;
                        c.W = h.W;
                        Unanchor();
                    }

                    hist.Clear();
                    Events.Add(new KitEvent { Kind = "fold", El = 'T', X = from.X, Y = from.Y, Z = from.Z, To = c.P });
                    return (Ether.Disc(Land.Cell, from.X, from.Z, 5), 0, c.P);
                }

            case "pivot":
                {
                    double st = Input.Steer;
                    double ang = Abs(st) < 0.3 ? PI : -Sign(st) * a.Angle * PI / 180;
                    Quatd qy = Quatd.Yaw(ang);
                    c.Q = Mul(qy, c.Q);
                    c.V = qy.Rotate(c.V);
                    c.W = qy.Rotate(c.W);
                    c.SteerAngle = 0;
                    Unanchor();
                    return (Ether.Disc(Land.Cell, c.P.X, c.P.Z, 4), ang, default);
                }

            case "overload":
                {
                    int hits = 0;
                    foreach (KitRig r in Rigs)
                    {
                        if (!r.Alive)
                        {
                            continue;
                        }

                        double dx = r.X - c.P.X, dz = r.Z - c.P.Z, d = Hypot(dx, dz);
                        if (d > a.R)
                        {
                            continue;
                        }

                        Hurt(r, a.Dmg);
                        r.Vx += dx / (d == 0 ? 1 : d) * a.Shove;
                        r.Vz += dz / (d == 0 ? 1 : d) * a.Shove;
                        hits++;
                    }

                    return (Ether.Disc(Land.Cell, c.P.X, c.P.Z, a.R * 0.75), hits, default);
                }

            case "harpoon":
                {
                    KitRig? best = Nearest(a.Range, a.Cone);
                    if (best is null)
                    {
                        return ([], 0, default);
                    }

                    Hurt(best, a.Dmg);
                    tether = (best.Id, a.Dur, 0);
                    return (Ether.Disc(Land.Cell, best.X, best.Z, 3), 1, new Vec3d(best.X, best.Y + 1, best.Z));
                }

            default:
                return ([], 0, default);
        }
    }

    private static Quatd Mul(Quatd p, Quatd q) => new(
        (p.W * q.X) + (p.X * q.W) + (p.Y * q.Z) - (p.Z * q.Y),
        (p.W * q.Y) - (p.X * q.Z) + (p.Y * q.W) + (p.Z * q.X),
        (p.W * q.Z) + (p.X * q.Y) - (p.Y * q.X) + (p.Z * q.W),
        (p.W * q.W) - (p.X * q.X) - (p.Y * q.Y) - (p.Z * q.Z));

    private void Unanchor()
    {
        foreach (Wheel w in Craft.Wheels)
        {
            w.Anchor = null;
        }
    }

    /// <summary>The Strider's Walls: a stretch of berm either side of the track.</summary>
    private void LayWalls(AbilityDef a)
    {
        Craft c = Craft;
        double yaw = c.YawOf();
        double h0 = Land.H(c.P.X, c.P.Z);
        var list = new List<(int, double)>();
        foreach (int side in (ReadOnlySpan<int>)[-1, 1])
        {
            double x = c.P.X + (Cos(yaw) * a.Off * side), z = c.P.Z - (Sin(yaw) * a.Off * side);
            CellsAhead(x, z, yaw, -a.Len / 2, a.Len / 2, a.Half + a.Rise, (i, j, _, sd) =>
            {
                double top = h0 + a.Rise - (Max(0, Abs(sd) - a.Half) * 1.1);
                int k = (j * Land.N) + i;
                if (top > Land.Hts[k])
                {
                    list.Add((k, top));
                }
            });
        }

        Pour('M', Reshape(list, 0.2).Cells, 1);
    }

    /// <summary>Hurt a rig.</summary>
    /// <param name="r">The rig.</param>
    /// <param name="n">Damage.</param>
    public void Hurt(KitRig r, double n)
    {
        if (!r.Alive)
        {
            return;
        }

        double d = Min(r.Hp, n);
        r.Hp -= d;
        Ledger.Dmg += d;
        Events.Add(new KitEvent { Kind = "hit", X = r.X, Y = r.Y, Z = r.Z, N = d });
        if (r.Hp <= 0)
        {
            r.Alive = false;
            r.Down = KitRules.RigRespawn;
            Events.Add(new KitEvent { Kind = "down", X = r.X, Y = r.Y, Z = r.Z });
        }
    }

    /// <summary>Cast slot <paramref name="el"/> of the vessel now. No crystal, no cast. Returns whether it went off.</summary>
    /// <param name="el">C, M, S or T.</param>
    public bool Cast(char el)
    {
        if (!Vessel.Kit.TryGetValue(el, out AbilityDef? a))
        {
            return false;
        }

        int e = Slot(el);
        if (Time - last[e] < KitRules.Gap)
        {
            return false;
        }

        if (!Free && Tanks[e] < KitRules.Cost)
        {
            Ledger.Refused++;
            Events.Add(new KitEvent { Kind = "no", El = el, Name = a.Name, Text = $"{a.Name} needs a {KitRules.ElementName(el)} crystal." });
            return false;
        }

        if (!Free)
        {
            Tanks[e] -= KitRules.Cost;
            Ledger.Spent[e] += KitRules.Cost;
        }

        Ledger.Casts[e]++;
        last[e] = Time;
        Vec3d at = Craft.P;
        (List<int> cells, double n, Vec3d to) = Run(a);
        Events.Add(new KitEvent { Kind = "cast", El = el, Name = a.Name, Text = a.Id, X = at.X, Y = at.Y, Z = at.Z, N = n, To = to });

        // the matter the cast touched is left energized in its element; what was there already may react
        if (cells.Count > 0)
        {
            Pour(el, cells, 1);
        }

        return true;
    }

    private int CellOf(double x, double z) =>
        ((int)Round(Math.Clamp(z / Land.Cell, 0, Land.N - 1)) * Land.N) + (int)Round(Math.Clamp(x / Land.Cell, 0, Land.N - 1));

    /// <summary>A field's strength under a point.</summary>
    /// <param name="el">C, M, S or T.</param>
    /// <param name="x">x, metres.</param>
    /// <param name="z">z, metres.</param>
    public double At(char el, double x, double z) => Ether.F(el)[CellOf(x, z)];

    /// <summary>Pour <paramref name="amount"/> of an element into cells. Reactions with what is there go off once per pour.</summary>
    /// <param name="el">C, M, S or T.</param>
    /// <param name="cells">The cells.</param>
    /// <param name="amount">How much.</param>
    public List<string> Pour(char el, List<int> cells, double amount)
    {
        KitEther E = Ether;
        int N = Land.N;
        var found = new SortedDictionary<string, (int N, double X, double Z, List<int> Cells)>(StringComparer.Ordinal);
        float[] into = E.F(el);
        foreach (int k in cells)
        {
            foreach (char o in KitRules.Order)
            {
                if (o == el || E.F(o)[k] < KitRules.React)
                {
                    continue;
                }

                string key = $"{el}>{o}";
                if (!KitRules.Reactions.ContainsKey(key))
                {
                    continue;
                }

                if (!found.TryGetValue(key, out (int N, double X, double Z, List<int> Cells) s))
                {
                    s = (0, 0, 0, []);
                }

                s.Cells.Add(k);
                found[key] = (s.N + 1, s.X + ((k % N) * Land.Cell), s.Z + ((k / N) * Land.Cell), s.Cells);
            }

            into[k] = (float)Min(KitRules.Cap, into[k] + amount);
            E.Touch(k);
        }

        var fired = new List<string>();
        foreach ((string key, (int n, double sx, double sz, List<int> scells)) in found)
        {
            ReactionDef rx = KitRules.Reactions[key];
            double x = sx / n, z = sz / n;
            char held = key[2];
            if (rx.ConvertTo != ' ')
            {
                // conserved, one unit for one: what the cell has no room for stays as it was
                float[] from = E.F(held), to = E.F(rx.ConvertTo);
                foreach (int k in scells)
                {
                    double moved = Min(from[k], KitRules.Cap - to[k]);
                    to[k] = (float)(to[k] + moved);
                    from[k] = (float)(from[k] - moved);
                }
            }

            if (rx.Spend != ' ')
            {
                float[] sp = E.F(rx.Spend);
                foreach (int k in scells)
                {
                    sp[k] = 0;
                }
            }

            if (rx.BurstR > 0)
            {
                foreach (KitRig r in Rigs)
                {
                    if (!r.Alive)
                    {
                        continue;
                    }

                    double dx = r.X - x, dz = r.Z - z, d = Hypot(dx, dz);
                    if (d > rx.BurstR)
                    {
                        continue;
                    }

                    Hurt(r, rx.BurstDmg);
                    r.Vx += dx / (d == 0 ? 1 : d) * rx.BurstShove;
                    r.Vz += dz / (d == 0 ? 1 : d) * rx.BurstShove;
                }
            }

            if (rx.LensDmg > 0)
            {
                // every rig standing on thinned space within reach of the pour takes the charge
                foreach (KitRig r in Rigs)
                {
                    if (!r.Alive || Hypot(r.X - x, r.Z - z) > 60)
                    {
                        continue;
                    }

                    bool near = E.S[CellOf(r.X, r.Z)] >= KitRules.React;
                    if (!near)
                    {
                        foreach (int k2 in E.Disc(Land.Cell, r.X, r.Z, rx.LensPad))
                        {
                            if (E.S[k2] >= KitRules.React)
                            {
                                near = true;
                                break;
                            }
                        }
                    }

                    if (near)
                    {
                        Hurt(r, rx.LensDmg);
                    }
                }
            }

            Ledger.Reactions[key] = Ledger.Reactions.GetValueOrDefault(key) + 1;
            fired.Add(key);
            if (!(E.Seen.TryGetValue(key, out double seen) && Time - seen < 1))
            {
                E.Seen[key] = Time;
                Events.Add(new KitEvent { Kind = "react", El = el, Name = rx.Name, Text = rx.Text, X = x, Y = Land.H(x, z), Z = z, N = rx.BurstR });
            }
        }

        E.Version++;
        return fired;
    }

    private void StepEther(double dt)
    {
        KitEther E = Ether;
        E.Fade(dt);

        // on rigs: Mass and Time drag at them, Charge shocks them
        foreach (KitRig r in Rigs)
        {
            if (!r.Alive)
            {
                continue;
            }

            int k = CellOf(r.X, r.Z);
            r.Rate = (1 - (KitRules.MassSlow * Min(1, E.M[k]))) * (1 - (KitRules.TimeSlow * Min(1, E.T[k])));
            double ch = Min(1, E.C[k]);
            if (ch > 0)
            {
                r.Shock += KitRules.ChargeDps * ch * dt;
                if (r.Shock >= 1)
                {
                    Hurt(r, Floor(r.Shock));
                    r.Shock -= Floor(r.Shock);
                }
            }
        }

        // on the vessel: thinned space lifts it; Mass and Space together spring it up
        Craft c = Craft;
        int kc = CellOf(c.P.X, c.P.Z);
        double s = Min(1, E.S[kc]);
        bool nearGround = c.P.Y - Land.H(c.P.X, c.P.Z) < 4;
        if (s > 0 && nearGround)
        {
            c.V = c.V with { Y = c.V.Y + (Craft.G * KitRules.SpaceLift * s * dt) };
        }

        E.Spring = Max(0, E.Spring - dt);
        if (E.Spring == 0 && E.M[kc] >= KitRules.SpringNeed && E.S[kc] >= KitRules.SpringNeed && Array.Exists(c.Wheels, static w => w.Contact))
        {
            c.V = c.V with { Y = Max(c.V.Y, 0) + KitRules.SpringKick };
            E.Spring = KitRules.SpringGap;
            Ledger.Springs++;
            Events.Add(new KitEvent { Kind = "spring", X = c.P.X, Y = c.P.Y, Z = c.P.Z });
        }
    }

    private void StepRigs(double dt)
    {
        foreach (KitRig r in Rigs)
        {
            if (!r.Alive)
            {
                r.Down -= dt;
                if (r.Down <= 0)
                {
                    r.Alive = true;
                    r.Hp = KitRules.RigHp;
                    r.Ox = r.Oz = r.Vx = r.Vz = 0;
                }
            }

            // a shove carries a rig off its round and fades; it drifts back
            r.Ox += r.Vx * dt;
            r.Oz += r.Vz * dt;
            double f = Exp(-2.5 * dt);
            r.Vx *= f;
            r.Vz *= f;
            r.Ox *= Exp(-0.3 * dt);
            r.Oz *= Exp(-0.3 * dt);
            r.Stuck = Max(0, r.Stuck - dt);
            if (r.Stuck == 0)
            {
                r.Ang += r.W * r.Rate * dt;
            }

            r.X = Math.Clamp(r.Ax + (Cos(r.Ang) * r.Rad) + r.Ox, 45, 467);
            r.Z = Math.Clamp(r.Az + (Sin(r.Ang) * r.Rad) + r.Oz, 45, 467);
            r.Y = Max(Land.H(r.X, r.Z), Land.Water);
        }
    }

    private void StepSpires(double dt)
    {
        Craft c = Craft;
        foreach (KitSpire s in Spires)
        {
            if (!s.Ready)
            {
                s.T -= dt;
                if (s.T <= 0)
                {
                    s.Ready = true;
                }

                continue;
            }

            s.Y = Land.H(s.X, s.Z);
            int e = Slot(s.El);
            if (Tanks[e] >= KitRules.Tank || Hypot(c.P.X - s.X, c.P.Z - s.Z) > KitRules.Reach || Abs(c.P.Y - s.Y) > 6)
            {
                continue;
            }

            s.Ready = false;
            s.T = KitRules.Regrow;
            Tanks[e]++;
            Ledger.Taken++;
            Events.Add(new KitEvent { Kind = "take", El = s.El, X = s.X, Y = s.Y, Z = s.Z });
        }
    }

    /// <summary>Advance the lab one step.</summary>
    /// <param name="input">The input (its press, if any, goes off first).</param>
    /// <param name="dt">Seconds.</param>
    public void Step(KitInput input, double dt = Dt)
    {
        Input = input;
        string? act = input.Act;
        if (act is { Length: 1 } && Slot(act[0]) >= 0)
        {
            Cast(act[0]);
        }
        else if (act == "swap")
        {
            int i = Array.IndexOf(KitRules.Vessels, Vessel);
            Mount(KitRules.Vessels[(i + 1) % KitRules.Vessels.Length].Id, Craft.P, Craft.YawOf());
            Events.Add(new KitEvent { Kind = "swap", Name = Vessel.Name, Text = Vessel.Text });
        }
        else if (act == "right")
        {
            Craft.Right(Land);
        }
        else if (act == "free")
        {
            Free = !Free;
        }

        Craft c = Craft;
        IReadOnlyDictionary<char, AbilityDef> kit = Vessel.Kit;

        // Time: the Clamp swaps in a gripping body; the Surge steps the vessel on its own faster clock
        c.Spec = ClampLeft > 0 && clampSpec is not null ? clampSpec : bodySpec;
        int n = SurgeLeft > 0 && kit['T'].Rate > 0 ? (int)kit['T'].Rate : 1;
        var ci = new CraftInput { Throttle = input.Throttle, Steer = input.Steer, Pitch = input.Pitch, Handbrake = input.Handbrake };
        int touching = 0;
        for (int k = 0; k < n; k++)
        {
            touching = c.Step(Land, ci, dt);
        }

        if (ClampLeft > 0 && touching > 0)
        {
            c.V = c.V.AddScaled(c.Q.Rotate(Vec3d.Up), -kit['T'].Pin * Craft.G * dt);
        }

        // a Time manoeuvre leaves a trail of slowed time behind the vessel
        trail -= dt;
        if ((ClampLeft > 0 || SurgeLeft > 0) && trail <= 0)
        {
            Pour('T', Ether.Disc(Land.Cell, c.P.X, c.P.Z, 3), 0.6);
            trail = KitRules.FadeTick;
        }

        ClampLeft = Max(0, ClampLeft - dt);
        SurgeLeft = Max(0, SurgeLeft - dt);
        if (walls >= 0)
        {
            walls -= dt;
            wallsNext -= dt;
            if (wallsNext <= 0)
            {
                LayWalls(kit['M']);
                wallsNext = kit['M'].Every;
            }

            if (walls <= 0)
            {
                walls = -1;
            }
        }

        if (tether is { } th)
        {
            KitRig? r = th.Id < Rigs.Count ? Rigs[th.Id] : null;
            AbilityDef a = kit['C'];
            double tl = th.T - dt;
            if (r is null || !r.Alive || tl <= 0 || a.Id != "harpoon")
            {
                tether = null;
            }
            else
            {
                double dx = c.P.X - r.X, dz = c.P.Z - r.Z, d = Hypot(dx, dz);
                if (d > 5)
                {
                    r.Vx = dx / d * a.Pull * 3;
                    r.Vz = dz / d * a.Pull * 3;
                }

                double shock = th.Shock + (a.Dps * dt);
                if (shock >= 1)
                {
                    Hurt(r, 1);
                    shock -= 1;
                }

                tether = (th.Id, tl, shock);
            }
        }

        // the last few seconds, for Rewind
        if (hist.Count == 0 || Time - hist[^1].T >= 0.1)
        {
            hist.Add((Time, c.P, c.V, c.Q, c.W));
            if (hist.Count > 60)
            {
                hist.RemoveAt(0);
            }
        }

        // a vessel on its roof or side, all but still, for 1.5 s is put back on its wheels
        upside = c.Flipped && c.V.Length < 3 ? upside + dt : 0;
        if (upside > 1.5)
        {
            c.Right(Land);
            upside = 0;
        }

        StepOps(dt);
        StepEther(dt);
        StepRigs(dt);
        StepSpires(dt);
        Time += dt;
    }

    /// <summary>m³ the land stands above (added) and below (removed) how it began, cell by cell.</summary>
    public (double Added, double Removed) Volume()
    {
        double area = Land.Cell * Land.Cell, added = 0, removed = 0;
        for (int k = 0; k < Land.Hts.Length; k++)
        {
            double d = Land.Hts[k] - Land.Base[k];
            if (d > 0)
            {
                added += d * area;
            }
            else
            {
                removed -= d * area;
            }
        }

        return (added, removed);
    }

    /// <summary>A hash of the state, for the determinism bar.</summary>
    public string Hash()
    {
        var b = new System.Text.StringBuilder();
        Craft c = Craft;
        b.Append(Vessel.Id).Append('|').Append(c.P).Append(c.V).Append(c.Q).Append('|');
        b.Append(string.Join(',', Tanks)).Append('|').Append(string.Join(',', Ledger.Casts)).Append('|').Append(Ledger.Added.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('|');
        foreach (KitRig r in Rigs)
        {
            b.Append(r.X.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append(',').Append(r.Hp).Append(';');
        }

        b.Append('|').Append(Land.Sum().ToString("R", System.Globalization.CultureInfo.InvariantCulture)).Append('|');
        b.Append(string.Join(',', Ether.Total().Select(static v => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture))));
        return b.ToString();
    }
}
