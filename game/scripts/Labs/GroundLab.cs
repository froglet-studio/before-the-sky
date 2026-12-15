using BeforeTheSky.Sim;
using Koto.Math;
using Koto.Physics;
using Koto.Sim;
using static System.Math;
using PhysLand = Koto.Physics.Land;

namespace BeforeTheSky.Labs;

/// <summary>
/// The living land lab's gravity: one field everything reads, falling geometrically from 10 g on the warm side (low
/// x) to 0.1 g on the pale side (high x) across 96 m (strikingly aphysical in its span, exact in what it does).
/// </summary>
public sealed class GroundField : IField
{
    /// <summary>Earth's g, m/s².</summary>
    public const double G0 = 9.81;

    /// <summary>g at the pole side and at the rim side, in Earth g.</summary>
    public const double Pole = 10, Rim = 0.1;

    /// <summary>Where the field starts and stops changing, metres along x.</summary>
    public const double From = 16, To = 112;

    /// <summary>g at x, m/s².</summary>
    /// <param name="x">x, metres.</param>
    public static double GAt(double x)
    {
        double t = System.Math.Clamp((x - From) / (To - From), 0, 1);
        double a = Log10(Pole), b = Log10(Rim);
        return G0 * Pow(10, a + ((b - a) * t));
    }

    /// <inheritdoc/>
    public Vec3d Gravity(Vec3d p) => new(0, -GAt(p.X), 0);

    /// <inheritdoc/>
    public Vec3d Wind(Vec3d p) => Vec3d.Zero;
}

/// <summary>One of the kit's casts, small enough to send instead of the land: when, which, where, facing, at what level.</summary>
/// <param name="Step">The step it was cast on.</param>
/// <param name="Kind">ramp, fill, pour, trench or bore.</param>
/// <param name="X">x, metres.</param>
/// <param name="Z">z, metres.</param>
/// <param name="Yaw">Facing, radians (0 faces +z).</param>
/// <param name="Y">The ground under the caster, metres.</param>
/// <param name="H">A height other than the kit's, or null.</param>
public readonly record struct GroundCast(long Step, string Kind, double X, double Z, double Yaw, double Y, double? H = null);

/// <summary>A foe: a ball that chases the craft and hops, under the same field.</summary>
public sealed class GroundFoe
{
    /// <summary>Where.</summary>
    public Vec3d P;

    /// <summary>Velocity.</summary>
    public Vec3d V;

    /// <summary>Seconds to the next hop.</summary>
    public double HopT;

    /// <summary>The top of its last hop, and where it began.</summary>
    public double Apex, Y0;

    /// <summary>g when it last hopped.</summary>
    public double G;
}

/// <summary>The input for one step of the land lab.</summary>
public sealed class GroundInput
{
    /// <summary>−1 to 1.</summary>
    public double Throttle;

    /// <summary>−1 to 1.</summary>
    public double Steer;

    /// <summary>−1 to 1 (in the air).</summary>
    public double Pitch;

    /// <summary>The handbrake.</summary>
    public bool Handbrake;

    /// <summary>A hop this step.</summary>
    public bool Hop;
}

/// <summary>
/// The living land lab (Lab 2, ported from labs/living-land): land you can add to and take from as layered columns
/// (<see cref="PhysLand"/>, the representation the lab recommended), shallow water on it (<see cref="Water"/>), a gravity
/// field from 10 g to 0.1 g that the craft, foes and water all read, and the kit's five casts: Mass raises a ramp, fills
/// level or pours water; Space digs a trench or bores a tunnel. Material is conserved: what Space cuts goes into the
/// hold, Mass lays from the hold, and a ramp the hold cannot pay for borrows its earth from two troughs beside it.
/// Deterministic: a fixed step, seeded.
/// </summary>
public sealed class GroundLab
{
    /// <summary>The step, seconds.</summary>
    public const double Dt = 1.0 / 120;

    /// <summary>Columns a side (1 m each).</summary>
    public const int N = 128;

    /// <summary>The arena's wall of force, metres in from the last column.</summary>
    public const double Edge = 4;

    /// <summary>The materials: 1 rock, 2 soil, 3 sand.</summary>
    public const byte Rock = 1, Soil = 2, Sand = 3;

    /// <summary>A hop's launch speed, m/s, the same at every g (so it rises v²/2g).</summary>
    public const double HopSpeed = 7.2;

    /// <summary>The foes' size, push, top speed, hop and seconds between hops.</summary>
    public const double FoeR = 0.9, FoePush = 7, FoeSpeed = 9, FoeHop = 6, FoeHopEvery = 2.5;

    /// <summary>A conserving ramp borrows from troughs this wide, and this much more than it needs.</summary>
    public const double BorrowWidth = 4, BorrowSpare = 1.15;

    /// <summary>A cast's numbers: length, half-width, height, seconds to lay in, metres ahead (and more per m/s), cooldown.</summary>
    /// <param name="Len">Length, metres.</param>
    /// <param name="W">Half-width, metres.</param>
    /// <param name="H">Height or depth, metres.</param>
    /// <param name="Dur">Seconds to lay in.</param>
    /// <param name="Ahead">Metres ahead it begins.</param>
    /// <param name="Lead">More metres ahead per m/s of speed.</param>
    /// <param name="Cd">Seconds before it can be cast again.</param>
    /// <param name="Vol">m³ of liquid (pour).</param>
    /// <param name="R">Radius, metres (pour).</param>
    public sealed record Kit(double Len, double W, double H, double Dur, double Ahead, double Lead, double Cd, double Vol = 0, double R = 0);

    /// <summary>The kit, PROVISIONAL (VISION 9.3), as the browser lab's rules.js has it.</summary>
    public static readonly IReadOnlyDictionary<string, Kit> Casts = new Dictionary<string, Kit>
    {
        ["ramp"] = new(9, 2.8, 3.2, 0.6, 4, 0.35, 0.4),
        ["fill"] = new(11, 2.2, 0, 0.6, 2, 0, 0.4),
        ["pour"] = new(0, 0, 0, 1, 7, 0, 0.6, Vol: 60, R: 3),
        ["trench"] = new(10, 1.6, 2, 0.5, 2, 0, 0.4),
        ["bore"] = new(40, 3.6, 4.6, 1.5, 1, 0, 0.6),
    };

    private sealed class Under
    {
        public required string Kind;
        public double X, Z, Yaw, Y, Len, W, H, D, Bw;
        public double T, Dur;
        public double[]? Base;
        public int I0, J0, I1, J1;
    }

    private readonly List<Under> under = [];
    private readonly Dictionary<string, double> cd = [];
    private uint rngFoes;
    private double startTotal;
    private double probe;
    private double waterDt;

    /// <summary>The water steps once every this many steps.</summary>
    public const int WaterEvery = 4;

    /// <summary>Whether any water has been laid (until then the water is not stepped).</summary>
    public bool Wet { get; private set; }

    /// <summary>Lay water at a point (the pour does this; the bars use it for a lake).</summary>
    /// <param name="x">x, metres.</param>
    /// <param name="z">z, metres.</param>
    /// <param name="volume">m³.</param>
    /// <returns>The volume laid.</returns>
    public double AddWater(double x, double z, double volume)
    {
        Wet = true;
        return Water.AddVolume(x, z, volume);
    }

    /// <summary>The land.</summary>
    public required PhysLand Land { get; init; }

    /// <summary>The water on it.</summary>
    public required Water Water { get; init; }

    /// <summary>The gravity field.</summary>
    public GroundField Field { get; } = new();

    /// <summary>The craft (the prototype's own, unchanged).</summary>
    public required Craft Craft { get; init; }

    /// <summary>The foes.</summary>
    public List<GroundFoe> Foes { get; } = [];

    /// <summary>Every cast so far: what a network would send instead of the land.</summary>
    public List<GroundCast> Log { get; } = [];

    /// <summary>Steps taken.</summary>
    public long Steps { get; private set; }

    /// <summary>m³ of earth Space has cut and Mass has not yet laid.</summary>
    public double Hold { get; private set; }

    /// <summary>When true (the default), Mass lays only what the hold has, borrowing beside a ramp; when false it conjures.</summary>
    public bool Conserve { get; set; } = true;

    /// <summary>m³ Mass has conjured (only when <see cref="Conserve"/> is off).</summary>
    public double Conjured { get; private set; }

    /// <summary>m³ of water Mass has poured.</summary>
    public double Poured { get; private set; }

    /// <summary>Columns changed since the view last looked, or null: [x0, z0, x1, z1].</summary>
    public int[]? Dirty { get; set; }

    /// <summary>The lab as it begins: the country, the craft at (64, 62) facing +z, and foes round it.</summary>
    /// <param name="seed">The seed.</param>
    /// <param name="foes">How many foes (24 in the lab).</param>
    /// <param name="start">Where the craft starts, or null for (64, 62).</param>
    /// <param name="yaw">Its facing.</param>
    /// <param name="spec">Its body, or null for the prototype's buggy.</param>
    public static GroundLab Make(int seed, int foes = 24, (double X, double Z)? start = null, double yaw = 0, CraftSpec? spec = null)
    {
        PhysLand land = Country(seed);
        var water = new Water(N, N, 1, 0, 0) { Density = 1000 };
        water.RefreshGround(land, 0, 0, N - 1, N - 1);
        (double sx, double sz) = start ?? (64, 62);
        var L = new GroundLab
        {
            Land = land,
            Water = water,
            Craft = Craft.Make(spec ?? CraftSpec.Of("buggy"), new Vec3d(sx, 0, sz), yaw),
            rngFoes = Mulberry32.Seed((seed * 977) + 1),
        };
        L.Craft.P = L.Craft.P with { Y = L.Ground(sx, 99, sz) + 1.2 };
        for (int q = 0; q < foes; q++)
        {
            double a = q / 24.0 * PI * 2;
            double x = 64 + (Cos(a) * (18 + (q % 3 * 6))), z = 60 + (Sin(a) * (14 + (q % 3 * 4)));
            L.Foes.Add(new GroundFoe { P = new Vec3d(x, L.Ground(x, 99, z) + FoeR, z), HopT = Mulberry32.Next(ref L.rngFoes) * FoeHopEvery });
        }

        L.startTotal = L.LandVolume();
        land.ClearDirty();
        L.Dirty = [0, 0, N - 1, N - 1];
        return L;
    }

    /// <summary>The country: rock, soil over it, a sand basin, a ridge across the arena to tunnel through, a rim.</summary>
    /// <param name="seed">The seed.</param>
    public static PhysLand Country(int seed)
    {
        var land = new PhysLand(N, N, 1, 0, 0, 0);
        uint r = Mulberry32.Seed((seed * 31) + 7);
        const int P = 64;
        double[] val = new double[P * P];
        for (int i = 0; i < val.Length; i++)
        {
            val[i] = Mulberry32.Next(ref r);
        }

        double At(int i, int j) => val[((j & (P - 1)) * P) + (i & (P - 1))];
        double Noise(double x, double y)
        {
            int i = (int)Floor(x), j = (int)Floor(y);
            double fx = Smooth(x - i), fy = Smooth(y - j);
            double a = At(i, j), b = At(i + 1, j), c = At(i, j + 1), d = At(i + 1, j + 1);
            return a + ((b - a) * fx) + ((c - a) * fy) + ((a - b - c + d) * fx * fy);
        }

        for (int j = 0; j < N; j++)
        {
            for (int i = 0; i < N; i++)
            {
                double top = 12 + ((Noise(i / 24.0, j / 24.0) - 0.5) * 3) + ((Noise((i / 9.0) + 5, j / 9.0) - 0.5) * 1.2);
                double rd = Abs(j - 96);
                if (rd < 16)
                {
                    top += 12 * Smooth(System.Math.Clamp((16 - rd) / 9, 0, 1));
                }

                double bd = Abs(j - 30), sand = 0;
                if (bd < 12)
                {
                    double k = Smooth((12 - bd) / 12);
                    top -= 4.5 * k;
                    sand = 1.2 * k;
                }

                double e = Min(Min(i, j), Min(N - 1 - i, N - 1 - j));
                if (e < 6)
                {
                    top += Pow((6 - e) / 6, 2) * 14;
                }

                double rock = Max(2, top - 3 - ((Noise((i / 14.0) + 9, j / 14.0) - 0.5) * 2) - sand);
                land.LayColumn(i, j, 0, rock, Rock);
                if (top - sand > rock)
                {
                    land.LayColumn(i, j, rock, top - sand, Soil);
                }

                if (sand > 0)
                {
                    land.LayColumn(i, j, Max(top - sand, rock), top, Sand);
                }
            }
        }

        return land;
    }

    private static double Smooth(double t) => t * t * (3 - (2 * t));

    /// <summary>The solid volume of the land, m³.</summary>
    public double LandVolume()
    {
        double v = 0;
        for (int j = 0; j < N; j++)
        {
            for (int i = 0; i < N; i++)
            {
                v += Land.ColumnVolume(i, j);
            }
        }

        return v;
    }

    /// <summary>Land and hold against the start, m³ (0 when material is conserved; what was conjured otherwise).</summary>
    public double LedgerError() => LandVolume() + Hold - Conjured - startTotal;

    // ── queries: floors and roofs, so a craft can drive into a tunnel ──

    private double FloorAt(int i, int j, double y)
    {
        i = System.Math.Clamp(i, 0, N - 1);
        j = System.Math.Clamp(j, 0, N - 1);
        double best = -1e9;
        int n = Land.SpanCount(i, j);
        for (int q = 0; q < n; q++)
        {
            (double lo, double hi, _) = Land.Span(i, j, q);
            if (lo > y)
            {
                break;
            }

            best = hi;
            if (hi > y)
            {
                break;
            }
        }

        return best;
    }

    /// <summary>The height of the floor a body at height y stands on, blended over four columns, metres.</summary>
    /// <param name="x">x, metres.</param>
    /// <param name="y">The body's height, metres.</param>
    /// <param name="z">z, metres.</param>
    public double Ground(double x, double y, double z)
    {
        double fx = System.Math.Clamp(x - 0.5, 0, N - 1.0001), fz = System.Math.Clamp(z - 0.5, 0, N - 1.0001);
        int i = (int)fx, j = (int)fz;
        double tx = fx - i, tz = fz - j;
        double a = FloorAt(i, j, y), b = FloorAt(i + 1, j, y), c = FloorAt(i, j + 1, y), d = FloorAt(i + 1, j + 1, y);
        return a + ((b - a) * tx) + ((c - a) * tz) + ((a - b - c + d) * tx * tz);
    }

    /// <summary>The underside of whatever is above y in the column nearest (x, z), or infinity under open sky.</summary>
    /// <param name="x">x, metres.</param>
    /// <param name="y">Height, metres.</param>
    /// <param name="z">z, metres.</param>
    public double Ceil(double x, double y, double z)
    {
        (int i, int j) = Land.ColumnAt(x, z);
        int n = Land.SpanCount(i, j);
        for (int q = 0; q < n; q++)
        {
            (double lo, double hi, _) = Land.Span(i, j, q);
            if (lo > y)
            {
                return lo;
            }

            if (hi > y)
            {
                return double.PositiveInfinity;
            }
        }

        return double.PositiveInfinity;
    }

    /// <summary>The floor's unit normal under a body at height y.</summary>
    /// <param name="x">x, metres.</param>
    /// <param name="y">Height, metres.</param>
    /// <param name="z">z, metres.</param>
    public Vec3d Normal(double x, double y, double z)
    {
        const double e = 0.5;
        double dx = Ground(x + e, y, z) - Ground(x - e, y, z);
        double dz = Ground(x, y, z + e) - Ground(x, y, z - e);
        return new Vec3d(-dx, 2 * e, -dz).Normalized;
    }

    /// <summary>The land as the craft reads it: the floor under the craft, wherever the craft is.</summary>
    private sealed class Surf(GroundLab L) : IGround
    {
        public double Water { get; set; } = double.NegativeInfinity;

        public double H(double x, double z) => L.Ground(x, L.probe, z);

        public Vec3d Normal(double x, double z) => L.Normal(x, L.probe, z);
    }

    private Surf? surf;

    // ── casting ──

    /// <summary>Cast from the craft: the shape starts ahead of it (further at speed), level with the ground under it.</summary>
    /// <param name="kind">ramp, fill, pour, trench or bore.</param>
    /// <returns>Whether it went off (not cooling down).</returns>
    public bool Cast(string kind)
    {
        if (cd.GetValueOrDefault(kind) > 0 || !Casts.TryGetValue(kind, out Kit? k))
        {
            return false;
        }

        Craft c = Craft;
        double yaw = c.YawOf();
        double sp = Max(0, Vec3d.Dot(c.V, new Vec3d(Sin(yaw), 0, Cos(yaw))));
        double ahead = k.Ahead + (k.Lead * sp);
        double y = Ground(c.P.X, c.P.Y + 1, c.P.Z);
        cd[kind] = k.Cd;
        CastAt(kind, c.P.X + (Sin(yaw) * ahead), c.P.Z + (Cos(yaw) * ahead), yaw, y);
        return true;
    }

    /// <summary>Cast from anywhere (the bars and a replay use this).</summary>
    /// <param name="kind">ramp, fill, pour, trench or bore.</param>
    /// <param name="x">x, metres.</param>
    /// <param name="z">z, metres.</param>
    /// <param name="yaw">Facing.</param>
    /// <param name="y">The level it is laid from.</param>
    /// <param name="h">A height other than the kit's (a low bore, for stacking tunnels).</param>
    public void CastAt(string kind, double x, double z, double yaw, double y, double? h = null)
    {
        Kit k = Casts[kind];
        if (h is double hh)
        {
            k = k with { H = hh };
        }

        Log.Add(new GroundCast(Steps, kind, x, z, yaw, y, h));
        var op = new Under { Kind = kind, X = x, Z = z, Yaw = yaw, Y = y, Len = k.Len, W = k.W, H = k.H, Dur = k.Dur };
        if (kind == "pour")
        {
            under.Add(op);
            return;
        }

        Bounds(op);
        if (kind == "ramp" && Conserve)
        {
            // a conserving ramp borrows from troughs beside it what the hold cannot pay for
            double need = (RampVolume(op) * BorrowSpare) - Hold;
            if (need > 0)
            {
                var b = new Under { Kind = "borrow", X = x, Z = z, Yaw = yaw, Y = y, Len = k.Len, W = k.W, H = k.H, Bw = BorrowWidth, D = need / (2 * BorrowWidth * (k.Len + 3)), Dur = k.Dur * 0.8 };
                Bounds(b);
                under.Add(b);
            }
        }

        under.Add(op);
    }

    private static double Reach(Under o) => o.Kind switch
    {
        "ramp" => o.Len + o.W + 6,
        "borrow" => o.Len + o.W + o.Bw + 6,
        _ => o.Len + o.W + 2,
    };

    private void Bounds(Under o)
    {
        double r = Reach(o);
        o.I0 = Max(1, (int)Floor(o.X - r));
        o.I1 = Min(N - 2, (int)Ceiling(o.X + r));
        o.J0 = Max(1, (int)Floor(o.Z - r));
        o.J1 = Min(N - 2, (int)Ceiling(o.Z + r));
        if (o.Kind is "trench" or "borrow")
        {
            // the land's top under the shape as the cast began, so a cut that follows the land is the same each step
            int w = o.I1 - o.I0 + 1;
            o.Base = new double[w * (o.J1 - o.J0 + 1)];
            for (int j = o.J0; j <= o.J1; j++)
            {
                for (int i = o.I0; i <= o.I1; i++)
                {
                    o.Base[((j - o.J0) * w) + (i - o.I0)] = Land.ColumnTop(i, j);
                }
            }
        }
    }

    private static (double Along, double Side) Local(Under o, double x, double z)
    {
        double dx = x - o.X, dz = z - o.Z, s = Sin(o.Yaw), c = Cos(o.Yaw);
        return ((dx * s) + (dz * c), (dx * c) - (dz * s));
    }

    /// <summary>The interval a shape covers in a column at fraction f of its size, or null.</summary>
    private static (double Lo, double Hi)? Col(Under o, double x, double z, double f, double top)
    {
        (double al, double sd) = Local(o, x, z);
        switch (o.Kind)
        {
            case "ramp":
                {
                    if (al < 0 || al > o.Len + 3 || Abs(sd) > o.W + 1.5)
                    {
                        return null;
                    }

                    double edge = Smooth(System.Math.Clamp((o.W + 1.5 - Abs(sd)) / 1.5, 0, 1));
                    double up = al <= o.Len ? al / o.Len : 1 - ((al - o.Len) / 3);
                    double t = o.Y + (o.H * f * up * edge);
                    return t > o.Y + 0.005 ? (double.NegativeInfinity, t) : null;
                }

            case "fill":
                return al < 0 || al > o.Len || Abs(sd) > o.W ? null : (double.NegativeInfinity, o.Y - ((1 - f) * 2.5));

            case "trench":
                {
                    if (al < 0 || al > o.Len || Abs(sd) > o.W)
                    {
                        return null;
                    }

                    double end = System.Math.Clamp(Min(al, o.Len - al) / 1.5, 0, 1);
                    double d = o.H * f * (1 - ((sd / o.W) * (sd / o.W))) * (0.35 + (0.65 * end));
                    return d > 0.005 ? (top - d, top + 0.001) : null;
                }

            case "bore":
                {
                    if (al < 0 || al > o.Len * f || Abs(sd) > o.W)
                    {
                        return null;
                    }

                    double lo = o.Y - 0.05;
                    return (lo, lo + (o.H * Sqrt(1 - ((sd / o.W) * (sd / o.W)))));
                }

            case "borrow":
                {
                    double a = Abs(sd) - (o.W + 1.5);
                    if (al < 0 || al > o.Len + 3 || a < 0 || a > o.Bw)
                    {
                        return null;
                    }

                    double d = o.D * f * Sin(a / o.Bw * PI) * 1.5708;
                    return d > 0.005 ? (top - d, top + 0.001) : null;
                }

            default:
                return null;
        }
    }

    private static bool Adds(string kind) => kind is "ramp" or "fill";

    /// <summary>m³ a ramp lays on flat ground.</summary>
    private static double RampVolume(Under o)
    {
        double r = Reach(o), v = 0;
        for (int j = (int)Floor(o.Z - r); j <= (int)Ceiling(o.Z + r); j++)
        {
            for (int i = (int)Floor(o.X - r); i <= (int)Ceiling(o.X + r); i++)
            {
                if (Col(o, i + 0.5, j + 0.5, 1, 0) is { } iv)
                {
                    v += iv.Hi - o.Y;
                }
            }
        }

        return v;
    }

    /// <summary>Lay a shape in at fraction f. Cuts go into the hold; lays come out of it (or are conjured).</summary>
    private void Edit(Under o, double f)
    {
        int w = o.I1 - o.I0 + 1;
        bool touched = false;
        for (int j = o.J0; j <= o.J1; j++)
        {
            for (int i = o.I0; i <= o.I1; i++)
            {
                double top = o.Base is null ? 0 : o.Base[((j - o.J0) * w) + (i - o.I0)];
                if (Col(o, i + 0.5, j + 0.5, f, top) is not { } iv)
                {
                    continue;
                }

                double lo = double.IsNegativeInfinity(iv.Lo) ? Land.Bedrock : Max(Land.Bedrock, iv.Lo), hi = iv.Hi;
                if (!(hi > lo))
                {
                    continue;
                }

                if (Adds(o.Kind))
                {
                    double added = Land.LayColumn(i, j, lo, hi, Soil);
                    if (added <= 1e-12)
                    {
                        continue;
                    }

                    if (Conserve && added > Hold)
                    {
                        // the hold cannot pay for all of it: take back what it cannot pay, from the top
                        double over = added - Hold;
                        double ct = Land.ColumnTop(i, j);
                        added -= Land.CutColumn(i, j, ct - over, ct + 0.001);
                    }

                    if (Conserve)
                    {
                        Hold -= added;
                    }
                    else
                    {
                        Conjured += added;
                    }
                }
                else
                {
                    double removed = Land.CutColumn(i, j, lo, hi);
                    if (removed <= 1e-12)
                    {
                        continue;
                    }

                    Hold += removed;
                }

                touched = true;
            }
        }

        if (touched)
        {
            MarkDirty(o.I0, o.J0, o.I1, o.J1);
            Water.RefreshGround(Land, o.I0, o.J0, o.I1, o.J1);
        }
    }

    private void MarkDirty(int x0, int z0, int x1, int z1)
    {
        int[]? d = Dirty;
        Dirty = d is null ? [x0, z0, x1, z1] : [Min(d[0], x0), Min(d[1], z0), Max(d[2], x1), Max(d[3], z1)];
    }

    private void AdvanceCasts(double dt)
    {
        if (under.Count == 0)
        {
            return;
        }

        // Space cuts before Mass lays in a step, so a ramp can be paid for by its own troughs
        foreach (Under o in under.OrderBy(static o => o.Kind == "pour" ? 2 : Adds(o.Kind) ? 1 : 0))
        {
            double t0 = o.T;
            o.T = Min(o.Dur, o.T + dt);
            if (o.Kind == "pour")
            {
                double vol = Casts["pour"].Vol * (o.T - t0) / o.Dur, r = Casts["pour"].R;
                List<(int, int)> cells = [];
                for (int j = (int)Floor(o.Z - r); j <= (int)Ceiling(o.Z + r); j++)
                {
                    for (int i = (int)Floor(o.X - r); i <= (int)Ceiling(o.X + r); i++)
                    {
                        if (i >= 0 && j >= 0 && i < N && j < N && Pow(i + 0.5 - o.X, 2) + Pow(j + 0.5 - o.Z, 2) <= r * r)
                        {
                            cells.Add((i, j));
                        }
                    }
                }

                foreach ((int i, int j) in cells)
                {
                    Poured += AddWater(i + 0.5, j + 0.5, vol / cells.Count);
                }
            }
            else
            {
                Edit(o, o.T / o.Dur);
            }
        }

        under.RemoveAll(static o => o.T >= o.Dur);
    }

    // ── the craft, in the field ──

    private void StepCraft(GroundInput input, double dt)
    {
        Craft c = Craft;
        surf ??= new Surf(this);
        probe = c.P.Y + 1;
        int wi = Water.CellAt(c.P.X, c.P.Z);
        double depth = Water.Depths[wi];
        surf.Water = depth > 0.01 ? Water.Ground[wi] + depth : double.NegativeInfinity;
        c.Gravity = GroundField.GAt(c.P.X);

        // a hop: the same launch speed at every g, so it rises v²/2g
        if (input.Hop && c.Air < 0.05)
        {
            c.V = c.V with { Y = c.V.Y + HopSpeed };
        }

        c.Step(surf, new CraftInput { Throttle = input.Throttle, Steer = input.Steer, Pitch = input.Pitch, Handbrake = input.Handbrake }, dt);
        (Vec3d p, Vec3d v) = KeepIn(c.P, c.V, 0.3);
        c.P = p;
        c.V = v;

        // never under the land: if the craft ends up deep inside solid ground, lift it out on top
        double floor = Ground(c.P.X, c.P.Y + 1, c.P.Z);
        if (c.P.Y < floor - 1.5 || c.P.Y < -5)
        {
            c.P = c.P with { Y = Ground(c.P.X, 999, c.P.Z) + 1.5 };
            c.V = Vec3d.Zero;
            c.W = Vec3d.Zero;
        }

        // the roof of a tunnel (the prototype's craft knows only floors)
        double roof = Ceil(c.P.X, c.P.Y, c.P.Z);
        if (c.P.Y + 0.85 > roof)
        {
            c.P = c.P with { Y = roof - 0.85 };
            if (c.V.Y > 0)
            {
                c.V = c.V with { Y = 0 };
            }
        }
    }

    /// <summary>Hold a point inside the arena's wall of force (strikingly aphysical: at 0.1 g a hop clears any rim of earth).</summary>
    private static (Vec3d P, Vec3d V) KeepIn(Vec3d p, Vec3d v, double bounce)
    {
        const double hi = N - 1 - Edge;
        double px = p.X, pz = p.Z, vx = v.X, vz = v.Z;
        if (px < Edge)
        {
            px = Edge;
            vx = vx < 0 ? -vx * bounce : vx;
        }
        else if (px > hi)
        {
            px = hi;
            vx = vx > 0 ? -vx * bounce : vx;
        }

        if (pz < Edge)
        {
            pz = Edge;
            vz = vz < 0 ? -vz * bounce : vz;
        }
        else if (pz > hi)
        {
            pz = hi;
            vz = vz > 0 ? -vz * bounce : vz;
        }

        return (new Vec3d(px, p.Y, pz), new Vec3d(vx, v.Y, vz));
    }

    private void StepFoes(double dt)
    {
        Craft c = Craft;
        foreach (GroundFoe f in Foes)
        {
            double gg = GroundField.GAt(f.P.X);
            double gy = Ground(f.P.X, f.P.Y + 0.5, f.P.Z);
            bool onGround = f.P.Y - FoeR <= gy + 0.02;
            double dx = c.P.X - f.P.X, dz = c.P.Z - f.P.Z, dl = Sqrt((dx * dx) + (dz * dz));
            dl = dl == 0 ? 1 : dl;
            double vx = f.V.X, vy = f.V.Y, vz = f.V.Z;
            if (onGround)
            {
                vx += dx / dl * FoePush * dt;
                vz += dz / dl * FoePush * dt;
                double sp = Sqrt((vx * vx) + (vz * vz));
                if (sp > FoeSpeed)
                {
                    vx *= FoeSpeed / sp;
                    vz *= FoeSpeed / sp;
                }

                f.HopT -= dt;
                if (f.HopT <= 0)
                {
                    vy = FoeHop;
                    f.HopT = FoeHopEvery * (0.6 + (0.8 * Mulberry32.Next(ref rngFoes)));
                    f.Y0 = f.P.Y;
                    f.Apex = f.P.Y;
                    f.G = gg;
                }
            }

            vy -= gg * dt;
            double v0 = vy;
            double px = f.P.X + (vx * dt), pz = f.P.Z + (vz * dt);
            double py = f.P.Y + ((v0 + (gg * dt * 0.5)) * dt); // exact for constant g: the mean of the old and new speeds
            f.Apex = Max(f.Apex, py);

            // blocked by a wall: step back
            double ng = Ground(px, py + 0.5, pz);
            if (ng - (py - FoeR) > 1.2)
            {
                px -= vx * dt;
                pz -= vz * dt;
                vx *= -0.3;
                vz *= -0.3;
            }
            else if (py - FoeR < ng)
            {
                py = ng + FoeR;
                vy = Max(vy, 0);
                vx *= 1 - (2 * dt);
                vz *= 1 - (2 * dt);
            }

            (Vec3d p, Vec3d v) = KeepIn(new Vec3d(px, py, pz), new Vec3d(vx, vy, vz), 0.3);
            double roof = Ceil(p.X, p.Y, p.Z);
            if (p.Y + FoeR > roof)
            {
                p = p with { Y = roof - FoeR };
                v = v with { Y = Min(v.Y, 0) };
            }

            f.P = p;
            f.V = v;
        }
    }

    /// <summary>Advance the lab one step: casts under way, the craft, the foes, the water.</summary>
    /// <param name="input">The input.</param>
    /// <param name="dt">Seconds.</param>
    public void Step(GroundInput input, double dt = Dt)
    {
        foreach (string k in cd.Keys.ToList())
        {
            cd[k] = Max(0, cd[k] - dt);
        }

        AdvanceCasts(dt);
        StepCraft(input, dt);
        StepFoes(dt);

        // the water steps at 30 Hz, as Koto's water is built to (a step over the whole arena is about 1 ms), and not
        // at all until there is some
        waterDt += dt;
        if (Wet && Steps % WaterEvery == WaterEvery - 1)
        {
            Water.Step(waterDt, Field);
            waterDt = 0;
        }
        else if (!Wet)
        {
            waterDt = 0;
        }

        Steps++;
    }

    /// <summary>Move the craft along x, toward heavier g (negative) or lighter (positive), and set it on the ground there.</summary>
    /// <param name="dx">Metres.</param>
    public void Shift(double dx)
    {
        Craft c = Craft;
        double x = System.Math.Clamp(c.P.X + dx, Edge + 2, N - 3 - Edge);
        c.P = new Vec3d(x, Ground(x, 999, c.P.Z) + 1.3, c.P.Z);
        c.V = Vec3d.Zero;
        c.W = Vec3d.Zero;
        c.Q = Quatd.Yaw(c.YawOf());
    }

    /// <summary>Put the craft back on its wheels where it is.</summary>
    public void Right()
    {
        surf ??= new Surf(this);
        probe = Craft.P.Y + 1;
        Craft.Right(surf);
    }

    /// <summary>The land a cast log makes on its own: what a client given only the log would build.</summary>
    /// <param name="seed">The seed.</param>
    /// <param name="log">The casts.</param>
    /// <param name="steps">Steps to run.</param>
    public static PhysLand Replay(int seed, IReadOnlyList<GroundCast> log, long steps)
    {
        GroundLab W = Make(seed, foes: 0);
        int q = 0;
        for (long s = 0; s < steps; s++)
        {
            while (q < log.Count && log[q].Step == s)
            {
                GroundCast r = log[q++];
                if (r.Kind != "pour")
                {
                    W.CastAt(r.Kind, r.X, r.Z, r.Yaw, r.Y, r.H);
                }
            }

            W.AdvanceCasts(Dt);
            W.Steps++;
        }

        return W.Land;
    }

    /// <summary>A hash of everything that should be the same on two machines given the same casts and inputs.</summary>
    public string Hash()
    {
        static string R(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
        var b = new System.Text.StringBuilder();
        b.Append(Land.Hash()).Append('|').Append(Water.Hash()).Append('|').Append(Craft.P).Append(Craft.V).Append(Craft.Q).Append('|');
        foreach (GroundFoe f in Foes)
        {
            b.Append(R(f.P.X)).Append(',').Append(R(f.P.Y)).Append(',').Append(R(f.P.Z)).Append(';');
        }

        return b.ToString();
    }
}
