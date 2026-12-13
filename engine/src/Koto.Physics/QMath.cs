using Koto.Math;

namespace Koto.Physics;

/// <summary>Quaternion helpers the solver needs beyond <see cref="Quatd"/>, each in a fixed operation order.</summary>
public static class QMath
{
    /// <summary>The Hamilton product a·b (apply b, then a).</summary>
    /// <param name="a">The left rotation.</param>
    /// <param name="b">The right rotation.</param>
    public static Quatd Mul(Quatd a, Quatd b) => new(
        (a.W * b.X) + (a.X * b.W) + (a.Y * b.Z) - (a.Z * b.Y),
        (a.W * b.Y) - (a.X * b.Z) + (a.Y * b.W) + (a.Z * b.X),
        (a.W * b.Z) + (a.X * b.Y) - (a.Y * b.X) + (a.Z * b.W),
        (a.W * b.W) - (a.X * b.X) - (a.Y * b.Y) - (a.Z * b.Z));

    /// <summary>The conjugate (the inverse of a unit quaternion).</summary>
    /// <param name="q">The rotation.</param>
    public static Quatd Conj(Quatd q) => new(-q.X, -q.Y, -q.Z, q.W);

    /// <summary>q scaled to unit length; a zero quaternion becomes the identity.</summary>
    /// <param name="q">The quaternion.</param>
    public static Quatd Normalize(Quatd q)
    {
        double l = KMath.Hypot(q.X, q.Y, q.Z, q.W);
        if (l == 0 || double.IsNaN(l))
        {
            return Quatd.Identity;
        }

        return new Quatd(q.X / l, q.Y / l, q.Z / l, q.W / l);
    }

    /// <summary>q turned by the small rotation vector r (world frame): q + ½·[r, 0]·q, renormalised.</summary>
    /// <param name="q">The rotation.</param>
    /// <param name="r">The rotation vector, radians.</param>
    public static Quatd AddRotation(Quatd q, Vec3d r)
    {
        var d = Mul(new Quatd(r.X, r.Y, r.Z, 0), q);
        return Normalize(new Quatd(q.X + (0.5 * d.X), q.Y + (0.5 * d.Y), q.Z + (0.5 * d.Z), q.W + (0.5 * d.W)));
    }

    /// <summary>A rotation of angle a (radians) about the unit axis.</summary>
    /// <param name="axis">A unit vector.</param>
    /// <param name="a">The angle.</param>
    public static Quatd AxisAngle(Vec3d axis, double a)
    {
        double s = KMath.Sin(a / 2);
        return new Quatd(axis.X * s, axis.Y * s, axis.Z * s, KMath.Cos(a / 2));
    }

    /// <summary>The scaled vector a·s, as a convenience.</summary>
    /// <param name="a">The vector.</param>
    /// <param name="s">The scale.</param>
    public static Vec3d Scale(Vec3d a, double s) => new(a.X * s, a.Y * s, a.Z * s);

    /// <summary>-a.</summary>
    /// <param name="a">The vector.</param>
    public static Vec3d Neg(Vec3d a) => new(-a.X, -a.Y, -a.Z);

    /// <summary>The squared length.</summary>
    /// <param name="a">The vector.</param>
    public static double Len2(Vec3d a) => (a.X * a.X) + (a.Y * a.Y) + (a.Z * a.Z);

    /// <summary>The length, by square root (faster than hypot, still exact to IEEE).</summary>
    /// <param name="a">The vector.</param>
    public static double Len(Vec3d a) => KMath.Sqrt(Len2(a));
}
