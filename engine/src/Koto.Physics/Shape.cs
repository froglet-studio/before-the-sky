using Koto.Math;

namespace Koto.Physics;

/// <summary>The kinds of collision shape.</summary>
public enum ShapeKind
{
    /// <summary>A ball of a radius.</summary>
    Sphere,

    /// <summary>A box of half extents.</summary>
    Box,

    /// <summary>A disc, drum or log: round about its own x axis, so a hinge along x makes it a wheel.</summary>
    Cylinder,
}

/// <summary>
/// A collision shape at size scale 1. The body's <see cref="Body.SizeScale"/> scales it at run time, so a shape is
/// never edited when a body grows or shrinks.
/// </summary>
/// <param name="Kind">Sphere, box or cylinder.</param>
/// <param name="Radius">The bounding radius, metres (a sphere's own radius).</param>
/// <param name="HalfExtents">Half extents, metres; a cylinder's are (half length, radius, radius).</param>
public readonly record struct Shape(ShapeKind Kind, double Radius, Vec3d HalfExtents)
{
    /// <summary>A sphere of radius r.</summary>
    /// <param name="r">Metres.</param>
    public static Shape Sphere(double r) => new(ShapeKind.Sphere, r, new Vec3d(r, r, r));

    /// <summary>A box of half extents h.</summary>
    /// <param name="h">Metres.</param>
    public static Shape Box(Vec3d h) => new(ShapeKind.Box, KMath.Hypot(h.X, h.Y, h.Z), h);

    /// <summary>A cylinder about the body's x axis.</summary>
    /// <param name="r">Its radius, metres.</param>
    /// <param name="half">Half its length along x, metres.</param>
    public static Shape Cylinder(double r, double half) => new(ShapeKind.Cylinder, KMath.Hypot(r, half), new Vec3d(half, r, r));

    /// <summary>The volume at scale s.</summary>
    /// <param name="s">The size scale.</param>
    public double Volume(double s) => Kind == ShapeKind.Sphere
        ? 4.0 / 3.0 * KMath.PI * (Radius * s) * (Radius * s) * (Radius * s)
        : Kind == ShapeKind.Cylinder ? 2 * KMath.PI * (HalfExtents.X * s) * (HalfExtents.Y * s) * (HalfExtents.Y * s)
        : 8 * (HalfExtents.X * s) * (HalfExtents.Y * s) * (HalfExtents.Z * s);

    /// <summary>The mean projected area over all directions (a quarter of the surface area), m², for drag.</summary>
    /// <param name="s">The size scale.</param>
    public double MeanArea(double s)
    {
        if (Kind == ShapeKind.Sphere)
        {
            return KMath.PI * (Radius * s) * (Radius * s);
        }

        if (Kind == ShapeKind.Cylinder)
        {
            double cr = HalfExtents.Y * s;
            return 0.5 * KMath.PI * cr * (cr + (2 * HalfExtents.X * s));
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

        if (Kind == ShapeKind.Cylinder)
        {
            double cr = HalfExtents.Y * s, l = 2 * HalfExtents.X * s;
            double across = m / 12 * ((3 * cr * cr) + (l * l));
            return new Vec3d(0.5 * m * cr * cr, across, across);
        }

        double x = 2 * HalfExtents.X * s, y = 2 * HalfExtents.Y * s, z = 2 * HalfExtents.Z * s;
        return new Vec3d(m / 12 * ((y * y) + (z * z)), m / 12 * ((x * x) + (z * z)), m / 12 * ((x * x) + (y * y)));
    }
}
