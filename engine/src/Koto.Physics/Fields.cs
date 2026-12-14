using Koto.Math;

namespace Koto.Physics;

/// <summary>
/// Gravity and wind as a field that depends on where you are. Nothing in the solver assumes g = 9.81 downward:
/// every body and every water cell samples the field.
/// </summary>
public interface IField
{
    /// <summary>Gravity at a point, m/s².</summary>
    /// <param name="p">World position.</param>
    Vec3d Gravity(Vec3d p);

    /// <summary>Wind (air velocity) at a point, m/s.</summary>
    /// <param name="p">World position.</param>
    Vec3d Wind(Vec3d p);
}

/// <summary>The same gravity and wind everywhere.</summary>
/// <param name="G">Gravity, m/s².</param>
/// <param name="W">Wind, m/s.</param>
public sealed record UniformField(Vec3d G, Vec3d W) : IField
{
    /// <summary>Earth-like: 9.81 m/s² down, no wind.</summary>
    public static readonly UniformField Earth = new(new Vec3d(0, -9.81, 0), Vec3d.Zero);

    /// <inheritdoc/>
    public Vec3d Gravity(Vec3d p) => G;

    /// <inheritdoc/>
    public Vec3d Wind(Vec3d p) => W;
}

/// <summary>
/// Gravity that changes with latitude, an analytic field: along the z axis, from <see cref="PoleZ"/> to
/// <see cref="RimZ"/>, its strength goes from <see cref="PoleG"/> to <see cref="RimG"/> geometrically (so each
/// equal step south multiplies it by the same factor). It always points down. Wind blows along +x and grows with
/// latitude the same way.
/// </summary>
/// <param name="PoleZ">z of the pole, metres.</param>
/// <param name="RimZ">z of the rim, metres.</param>
/// <param name="PoleG">Strength at the pole, m/s².</param>
/// <param name="RimG">Strength at the rim, m/s².</param>
/// <param name="PoleWind">Wind speed at the pole, m/s.</param>
/// <param name="RimWind">Wind speed at the rim, m/s.</param>
public sealed record LatitudeField(double PoleZ, double RimZ, double PoleG, double RimG, double PoleWind = 0, double RimWind = 0) : IField
{
    /// <summary>0 at the pole, 1 at the rim, clamped.</summary>
    /// <param name="p">World position.</param>
    public double Latitude(Vec3d p) => KMath.Clamp((p.Z - PoleZ) / (RimZ - PoleZ), 0, 1);

    /// <summary>The strength at a latitude, m/s².</summary>
    /// <param name="t">0 to 1.</param>
    public double Strength(double t) => PoleG * KMath.Exp(t * Ln(RimG / PoleG));

    /// <inheritdoc/>
    public Vec3d Gravity(Vec3d p) => new(0, -Strength(Latitude(p)), 0);

    /// <inheritdoc/>
    public Vec3d Wind(Vec3d p)
    {
        double t = Latitude(p);
        return new Vec3d(PoleWind + ((RimWind - PoleWind) * t), 0, 0);
    }

    /// <summary>Natural log by Newton's method on Koto's exp, so the field needs nothing from the C library.</summary>
    private static double Ln(double x)
    {
        if (x <= 0)
        {
            return double.NegativeInfinity;
        }

        // start from the binary exponent, then refine: y ← y + 2(x − e^y)/(x + e^y)
        long bits = BitConverter.DoubleToInt64Bits(x);
        int e = (int)((bits >> 52) & 0x7FF) - 1023;
        double y = e * 0.6931471805599453;
        for (int i = 0; i < 40; i++)
        {
            double ey = KMath.Exp(y);
            double d = 2 * (x - ey) / (x + ey);
            y += d;
            if (KMath.Abs(d) < 1e-17)
            {
                break;
            }
        }

        return y;
    }
}

/// <summary>
/// A field sampled from a grid of cells over the ground plane (x, z), as a <c>.gfield</c> file's grid stores it.
/// Inside a cell the value is constant (cell-centred, nearest), so each cell is one exact gravity, which is what the
/// free-fall bar checks; blending between cells is <see cref="Smooth"/>.
/// </summary>
public sealed class GridField : IField
{
    private readonly Vec3d[] _g;
    private readonly Vec3d[] _w;

    /// <summary>Make a grid field.</summary>
    /// <param name="originX">World x of the grid's corner.</param>
    /// <param name="originZ">World z of the grid's corner.</param>
    /// <param name="cell">Cell size, metres.</param>
    /// <param name="nx">Cells along x.</param>
    /// <param name="nz">Cells along z.</param>
    /// <param name="gravity">nx·nz gravity vectors, row by row (x fastest).</param>
    /// <param name="wind">nx·nz wind vectors, or null for none.</param>
    public GridField(double originX, double originZ, double cell, int nx, int nz, Vec3d[] gravity, Vec3d[]? wind = null)
    {
        if (gravity.Length != nx * nz || (wind is not null && wind.Length != nx * nz))
        {
            throw new ArgumentException("A grid field needs nx·nz values.");
        }

        OriginX = originX;
        OriginZ = originZ;
        Cell = cell;
        Nx = nx;
        Nz = nz;
        _g = gravity;
        _w = wind ?? new Vec3d[nx * nz];
    }

    /// <summary>World x of the grid's corner.</summary>
    public double OriginX { get; }

    /// <summary>World z of the grid's corner.</summary>
    public double OriginZ { get; }

    /// <summary>Cell size, metres.</summary>
    public double Cell { get; }

    /// <summary>Cells along x.</summary>
    public int Nx { get; }

    /// <summary>Cells along z.</summary>
    public int Nz { get; }

    /// <summary>Blend bilinearly between cell centres instead of holding each cell constant.</summary>
    public bool Smooth { get; init; }

    /// <inheritdoc/>
    public Vec3d Gravity(Vec3d p) => Sample(_g, p);

    /// <inheritdoc/>
    public Vec3d Wind(Vec3d p) => Sample(_w, p);

    private Vec3d Sample(Vec3d[] v, Vec3d p)
    {
        double fx = (p.X - OriginX) / Cell, fz = (p.Z - OriginZ) / Cell;
        if (!Smooth)
        {
            int ix = (int)KMath.Clamp(KMath.Floor(fx), 0, Nx - 1), iz = (int)KMath.Clamp(KMath.Floor(fz), 0, Nz - 1);
            return v[(iz * Nx) + ix];
        }

        fx = KMath.Clamp(fx - 0.5, 0, Nx - 1);
        fz = KMath.Clamp(fz - 0.5, 0, Nz - 1);
        int x0 = (int)KMath.Floor(fx), z0 = (int)KMath.Floor(fz);
        int x1 = System.Math.Min(x0 + 1, Nx - 1), z1 = System.Math.Min(z0 + 1, Nz - 1);
        double tx = fx - x0, tz = fz - z0;
        var a = Lerp(v[(z0 * Nx) + x0], v[(z0 * Nx) + x1], tx);
        var b = Lerp(v[(z1 * Nx) + x0], v[(z1 * Nx) + x1], tx);
        return Lerp(a, b, tz);
    }

    private static Vec3d Lerp(Vec3d a, Vec3d b, double t) => a + ((b - a) * t);
}
