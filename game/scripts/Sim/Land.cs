using Koto.Math;
using static Koto.Math.KMath;

namespace BeforeTheSky.Sim;

/// <summary>The shapes a reshaping lays into the land.</summary>
public enum ShapeKind
{
    /// <summary>A ramp ahead: rises along its length, then drops away (a jump).</summary>
    Ramp,

    /// <summary>A round rise, or a pit when h &lt; 0.</summary>
    Bump,

    /// <summary>A bowl with a lip.</summary>
    Crater,

    /// <summary>A trench along the yaw.</summary>
    Trench,
}

/// <summary>
/// The ground as a craft reads it: a height and a normal under a point, and a water level. The prototype's
/// <see cref="Land"/> is one; a lab's land with tunnels answers with the floor under the craft.
/// </summary>
public interface IGround
{
    /// <summary>The water level, metres.</summary>
    double Water { get; }

    /// <summary>Height at (x, z), metres.</summary>
    /// <param name="x">x, metres.</param>
    /// <param name="z">z, metres.</param>
    double H(double x, double z);

    /// <summary>The ground's unit normal at (x, z).</summary>
    /// <param name="x">x, metres.</param>
    /// <param name="z">z, metres.</param>
    Vec3d Normal(double x, double z);
}

/// <summary>A reshaping under way, laid in over <see cref="Dur"/> seconds so a ramp rises under a wheel.</summary>
public sealed class LandCast
{
    /// <summary>The shape.</summary>
    public ShapeKind Kind;

    /// <summary>Where, metres.</summary>
    public double X, Z;

    /// <summary>Facing, radians (0 faces +z).</summary>
    public double Yaw;

    /// <summary>Radius or half-width, metres.</summary>
    public double R = 6;

    /// <summary>Height, metres.</summary>
    public double H = 3;

    /// <summary>Length, metres.</summary>
    public double Len = 10;

    /// <summary>Seconds to lay it in.</summary>
    public double Dur = 0.6;

    /// <summary>Seconds laid in so far.</summary>
    public double T;
}

/// <summary>
/// The land: a 512 m square heightfield of 2 m cells that the craft drives on and casts reshape. Port of the
/// prototype's <c>src/sim/terrain.js</c>; heights are stored as 32-bit floats, as the prototype stores them.
/// </summary>
public sealed class Land : IGround
{
    /// <summary>Metres a side.</summary>
    public const double Size = 512;

    /// <summary>Vertices a side.</summary>
    public const int N = 257;

    /// <summary>Metres between vertices.</summary>
    public const double Cell = Size / (N - 1);

    private const double Dig = 2.2;
    private const double Raise = 8;

    /// <summary>The seed the country was made from (0 for a test land).</summary>
    public int Seed;

    /// <summary>Heights, row by row (z), N by N.</summary>
    public float[] Hts = [];

    /// <summary>The heights as the land began; scars stay within <c>Dig</c> below and <c>Raise</c> above them.</summary>
    public float[] Base = [];

    /// <summary>The water level, metres.</summary>
    public double Water { get; set; }

    /// <summary>Reshapings under way.</summary>
    public List<LandCast> Casts = [];

    /// <summary>[i0, j0, i1, j1] in cells that changed since the view last looked, or null.</summary>
    public int[]? Dirty;

    /// <summary>A country from a seed: hills, mesas, and a rim you cannot drive out of.</summary>
    /// <param name="seed">The country's number.</param>
    public static Land Make(int seed)
    {
        Func<double, double, double> n = Noise2((seed * 7) + 3);
        Func<double, double, double> m = Noise2((seed * 13) + 5);
        float[] hts = new float[N * N];
        for (int j = 0; j < N; j++)
        {
            for (int i = 0; i < N; i++)
            {
                double x = i * Cell;
                double z = j * Cell;
                double f = 0;
                double amp = 1;
                double fr = 1.0 / 110;
                for (int o = 0; o < 5; o++)
                {
                    f += amp * (n((x * fr) + (o * 17.3), (z * fr) - (o * 9.1)) - 0.5);
                    amp *= 0.48;
                    fr *= 2.05;
                }

                double h = 14 + (f * 24);
                double mesa = m(x / 90, z / 90);
                if (mesa > 0.6)
                {
                    double k = Clamp((mesa - 0.6) / 0.2, 0, 1);
                    h += k * k * (3 - (2 * k)) * 9;
                }

                double ex = Min(x, Size - x);
                double ez = Min(z, Size - z);
                double e = Min(ex, ez);
                if (e < 40)
                {
                    double u = (40 - e) / 40;
                    h += u * u * 45;
                }

                hts[(j * N) + i] = (float)h;
            }
        }

        return new Land
        {
            Seed = seed,
            Hts = hts,
            Base = (float[])hts.Clone(),
            Water = 6,
            Dirty = [0, 0, N - 1, N - 1],
        };
    }

    /// <summary>A test land: flat at height h, or tilted by deg degrees rising toward +z. No rim, no water.</summary>
    /// <param name="h">Height at z = 256, metres.</param>
    /// <param name="deg">Tilt, degrees.</param>
    public static Land Flat(double h, double deg = 0)
    {
        float[] hts = new float[N * N];
        double k = Tan(deg * PI / 180);
        for (int j = 0; j < N; j++)
        {
            for (int i = 0; i < N; i++)
            {
                hts[(j * N) + i] = (float)(h + (k * ((j * Cell) - 256)));
            }
        }

        return new Land { Seed = 0, Hts = hts, Base = (float[])hts.Clone(), Water = -999 };
    }

    private static Func<double, double, double> Noise2(int seed)
    {
        const int P = 256;
        uint r = Koto.Sim.Mulberry32.Seed(seed);
        float[] val = new float[P * P];
        for (int i = 0; i < val.Length; i++)
        {
            val[i] = (float)Koto.Sim.Mulberry32.Next(ref r);
        }

        return (x, y) =>
        {
            double fi = Floor(x);
            double fj = Floor(y);
            int i = (int)fi;
            int j = (int)fj;
            double fx = S(x - fi);
            double fy = S(y - fj);
            double a = At(val, i, j);
            double b = At(val, i + 1, j);
            double c = At(val, i, j + 1);
            double d = At(val, i + 1, j + 1);
            return a + ((b - a) * fx) + ((c - a) * fy) + ((a - b - c + d) * fx * fy);
        };

        static double S(double t) => t * t * (3 - (2 * t));
        static double At(float[] val, int i, int j) => val[((j & (P - 1)) * P) + (i & (P - 1))];
    }

    /// <summary>Height at (x, z), metres, bilinear between the four nearest vertices.</summary>
    /// <param name="x">x, metres.</param>
    /// <param name="z">z, metres.</param>
    public double H(double x, double z)
    {
        double fx = Clamp(x / Cell, 0, N - 1.0001);
        double fz = Clamp(z / Cell, 0, N - 1.0001);
        int i = (int)fx;
        int j = (int)fz;
        double tx = fx - i;
        double tz = fz - j;
        int k = (j * N) + i;
        double a = Hts[k];
        double b = Hts[k + 1];
        double c = Hts[k + N];
        double d = Hts[k + N + 1];
        return a + ((b - a) * tx) + ((c - a) * tz) + ((a - b - c + d) * tx * tz);
    }

    /// <summary>The ground's unit normal at (x, z).</summary>
    /// <param name="x">x, metres.</param>
    /// <param name="z">z, metres.</param>
    public Vec3d Normal(double x, double z)
    {
        const double e = Cell * 0.5;
        double dx = H(x + e, z) - H(x - e, z);
        double dz = H(x, z + e) - H(x, z - e);
        return new Vec3d(-dx, 2 * e, -dz).Normalized;
    }

    /// <summary>Begin reshaping the land. Returns the cast.</summary>
    /// <param name="c">The cast.</param>
    public LandCast Cast(LandCast c)
    {
        c.T = 0;
        OnCast?.Invoke(c);
        Casts.Add(c);
        return c;
    }

    /// <summary>Told of every cast as it begins, before it takes effect (a host sends it to the other players; it
    /// may round the cast's numbers so every copy reshapes the land alike). Null in single play.</summary>
    public Action<LandCast>? OnCast { get; set; }

    /// <summary>The change a shape asks at (x, z), metres.</summary>
    /// <param name="op">The cast.</param>
    /// <param name="x">x, metres.</param>
    /// <param name="z">z, metres.</param>
    public static double Shape(LandCast op, double x, double z)
    {
        switch (op.Kind)
        {
            case ShapeKind.Ramp:
                {
                    double c = Cos(op.Yaw);
                    double s = Sin(op.Yaw);
                    double dx = x - op.X;
                    double dz = z - op.Z;
                    double along = (dx * s) + (dz * c);
                    double side = (dx * c) - (dz * s);
                    double w = op.R;
                    if (along < 0 || along > op.Len + 3 || Abs(side) > w + 2)
                    {
                        return 0;
                    }

                    double edge = Clamp((w + 2 - Abs(side)) / 2, 0, 1);
                    double up = along <= op.Len ? along / op.Len : 1 - ((along - op.Len) / 3);
                    return op.H * up * edge * edge * (3 - (2 * edge));
                }

            case ShapeKind.Bump:
                {
                    double ddx = x - op.X;
                    double ddz = z - op.Z;
                    double d2 = ((ddx * ddx) + (ddz * ddz)) / (op.R * op.R);
                    return d2 > 4 ? 0 : op.H * Exp(-d2 * 1.6);
                }

            case ShapeKind.Crater:
                {
                    double d = Hypot(x - op.X, z - op.Z) / op.R;
                    if (d > 1.6)
                    {
                        return 0;
                    }

                    if (d < 1)
                    {
                        return -op.H * (1 - (d * d));
                    }

                    return op.H * 0.35 * Sin((d - 1) / 0.6 * PI);
                }

            default:
                {
                    double c = Cos(op.Yaw);
                    double s = Sin(op.Yaw);
                    double dx = x - op.X;
                    double dz = z - op.Z;
                    double along = (dx * s) + (dz * c);
                    double side = (dx * c) - (dz * s);
                    if (Abs(along) > op.Len / 2 || Abs(side) > op.R)
                    {
                        return 0;
                    }

                    double q = side / op.R;
                    double k = 1 - (q * q);
                    double end = Clamp(((op.Len / 2) - Abs(along)) / 3, 0, 1);
                    return -op.H * k * end;
                }
        }
    }

    /// <summary>How far from its centre a cast can change the land, metres.</summary>
    /// <param name="op">The cast.</param>
    public static double Reach(LandCast op) => op.Kind switch
    {
        ShapeKind.Ramp => op.Len + op.R + 6,
        ShapeKind.Bump => op.R * 2,
        ShapeKind.Crater => op.R * 1.6,
        _ => (op.Len / 2) + op.R,
    };

    private void MarkDirty(int x0, int z0, int x1, int z1)
    {
        int[]? d = Dirty;
        Dirty = d is null
            ? [x0, z0, x1, z1]
            : [System.Math.Min(d[0], x0), System.Math.Min(d[1], z0), System.Math.Max(d[2], x1), System.Math.Max(d[3], z1)];
    }

    /// <summary>Advance the reshapings under way.</summary>
    /// <param name="dt">The step, seconds.</param>
    public void Step(double dt)
    {
        if (Casts.Count == 0)
        {
            return;
        }

        foreach (LandCast o in Casts)
        {
            double t0 = o.T;
            o.T = Min(o.Dur, o.T + dt);
            double a = (o.T - t0) / o.Dur;
            if (a <= 0)
            {
                continue;
            }

            double reach = Reach(o);
            double cx = o.Kind == ShapeKind.Ramp ? o.X + (Sin(o.Yaw) * (o.Len / 2)) : o.X;
            double cz = o.Kind == ShapeKind.Ramp ? o.Z + (Cos(o.Yaw) * (o.Len / 2)) : o.Z;
            int i0 = (int)Max(1, Floor((cx - reach) / Cell));
            int i1 = (int)Min(N - 2, Ceil((cx + reach) / Cell));
            int j0 = (int)Max(1, Floor((cz - reach) / Cell));
            int j1 = (int)Min(N - 2, Ceil((cz + reach) / Cell));
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    double dh = Shape(o, i * Cell, j * Cell);
                    int k = (j * N) + i;
                    if (dh != 0 && !double.IsNaN(dh))
                    {
                        Hts[k] = (float)Clamp(Hts[k] + (dh * a), Base[k] - Dig, Base[k] + Raise);
                    }
                }
            }

            MarkDirty(i0, j0, i1, j1);
        }

        Casts = Casts.FindAll(static o => o.T < o.Dur);
    }

    /// <summary>A whole-land checksum (the prototype's <c>TO.Land.sum</c>).</summary>
    public double Sum()
    {
        double s = 0;
        for (int i = 0; i < Hts.Length; i += 7)
        {
            s += (double)Hts[i] * ((i % 13) + 1);
        }

        return s;
    }
}
