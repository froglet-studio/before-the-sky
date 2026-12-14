namespace Koto.Math;

/// <summary>
/// A double-precision 3-vector for the sim (y is up). Every operation is written out in a fixed order, so the
/// same inputs give the same bits on every machine.
/// </summary>
/// <param name="X">The x component.</param>
/// <param name="Y">The y component (up).</param>
/// <param name="Z">The z component.</param>
public readonly record struct Vec3d(double X, double Y, double Z)
{
    /// <summary>(0, 0, 0).</summary>
    public static readonly Vec3d Zero = new(0, 0, 0);

    /// <summary>(0, 1, 0), up.</summary>
    public static readonly Vec3d Up = new(0, 1, 0);

    /// <summary>(0, 0, 1), forward at yaw 0.</summary>
    public static readonly Vec3d Forward = new(0, 0, 1);

    /// <summary>(1, 0, 0), the body's x axis.</summary>
    public static readonly Vec3d Right = new(1, 0, 0);

    /// <summary>The sum.</summary>
    public static Vec3d operator +(Vec3d a, Vec3d b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    /// <summary>The difference.</summary>
    public static Vec3d operator -(Vec3d a, Vec3d b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    /// <summary>Scaled by s.</summary>
    public static Vec3d operator *(Vec3d a, double s) => new(a.X * s, a.Y * s, a.Z * s);

    /// <summary>The dot product, summed x, then y, then z.</summary>
    public static double Dot(Vec3d a, Vec3d b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z);

    /// <summary>The cross product.</summary>
    public static Vec3d Cross(Vec3d a, Vec3d b) =>
        new((a.Y * b.Z) - (a.Z * b.Y), (a.Z * b.X) - (a.X * b.Z), (a.X * b.Y) - (a.Y * b.X));

    /// <summary>The length (V8's hypot of the three).</summary>
    public double Length => KMath.Hypot(X, Y, Z);

    /// <summary>The unit vector along this one; a zero vector stays zero.</summary>
    public Vec3d Normalized
    {
        get
        {
            double l = KMath.Hypot(X, Y, Z);
            if (l == 0 || double.IsNaN(l))
            {
                l = 1;
            }

            return new Vec3d(X / l, Y / l, Z / l);
        }
    }

    /// <summary>This plus a times s, each component computed as <c>this + a * s</c>.</summary>
    public Vec3d AddScaled(Vec3d a, double s) => new(X + (a.X * s), Y + (a.Y * s), Z + (a.Z * s));

    /// <summary>"(x, y, z)". Written out because the record's own printer would follow <see cref="Normalized"/> forever.</summary>
    public override string ToString() => FormattableString.Invariant($"({X}, {Y}, {Z})");

    /// <summary>The component by index: 0 x, 1 y, 2 z.</summary>
    /// <param name="i">0, 1 or 2.</param>
    public double this[int i] => i switch
    {
        0 => X,
        1 => Y,
        2 => Z,
        _ => throw new ArgumentOutOfRangeException(nameof(i)),
    };
}
