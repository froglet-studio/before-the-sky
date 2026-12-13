using Koto.Math;

namespace Koto.Physics;

/// <summary>The kinds of collision shape.</summary>
public enum ShapeKind
{
    /// <summary>A ball of a radius.</summary>
    Sphere,

    /// <summary>A box of half extents.</summary>
    Box,
}

/// <summary>
/// A collision shape at size scale 1. The body's <see cref="Body.SizeScale"/> scales it at run time, so a shape is
/// never edited when a body grows or shrinks.
/// </summary>
/// <param name="Kind">Sphere or box.</param>
/// <param name="Radius">The sphere's radius, metres.</param>
/// <param name="HalfExtents">The box's half extents, metres.</param>
public readonly record struct Shape(ShapeKind Kind, double Radius, Vec3d HalfExtents)
{
    /// <summary>A sphere of radius r.</summary>
    /// <param name="r">Metres.</param>
    public static Shape Sphere(double r) => new(ShapeKind.Sphere, r, new Vec3d(r, r, r));

    /// <summary>A box of half extents h.</summary>
    /// <param name="h">Metres.</param>
    public static Shape Box(Vec3d h) => new(ShapeKind.Box, KMath.Hypot(h.X, h.Y, h.Z), h);

    /// <summary>The volume at scale s.</summary>
    /// <param name="s">The size scale.</param>
    public double Volume(double s) => Kind == ShapeKind.Sphere
        ? 4.0 / 3.0 * KMath.PI * (Radius * s) * (Radius * s) * (Radius * s)
        : 8 * (HalfExtents.X * s) * (HalfExtents.Y * s) * (HalfExtents.Z * s);

    /// <summary>The mean projected area over all directions (a quarter of the surface area), m², for drag.</summary>
    /// <param name="s">The size scale.</param>
    public double MeanArea(double s)
    {
        if (Kind == ShapeKind.Sphere)
        {
            return KMath.PI * (Radius * s) * (Radius * s);
        }

        double x = HalfExtents.X * s, y = HalfExtents.Y * s, z = HalfExtents.Z * s;
        return 2 * ((x * y) + (y * z) + (x * z));
    }

    /// <summary>The diagonal of the inertia tensor for mass m at scale s (body frame).</summary>
    /// <param name="m">kg.</param>
    /// <param name="s">The size scale.</param>
    public Vec3d Inertia(double m, double s)
    {
        if (Kind == ShapeKind.Sphere)
        {
            double r = Radius * s;
            double i = 0.4 * m * r * r;
            return new Vec3d(i, i, i);
        }

        double x = 2 * HalfExtents.X * s, y = 2 * HalfExtents.Y * s, z = 2 * HalfExtents.Z * s;
        return new Vec3d(m / 12 * ((y * y) + (z * z)), m / 12 * ((x * x) + (z * z)), m / 12 * ((x * x) + (y * y)));
    }
}
