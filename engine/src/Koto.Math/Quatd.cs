namespace Koto.Math;

/// <summary>
/// A double-precision unit quaternion [x, y, z, w] for the sim's rotations, with the same fixed operation order
/// as the prototype's <c>TO.Q</c>.
/// </summary>
/// <param name="X">The x component.</param>
/// <param name="Y">The y component.</param>
/// <param name="Z">The z component.</param>
/// <param name="W">The w (scalar) component.</param>
public readonly record struct Quatd(double X, double Y, double Z, double W)
{
    /// <summary>No rotation.</summary>
    public static readonly Quatd Identity = new(0, 0, 0, 1);

    /// <summary>Rotate v by this rotation.</summary>
    /// <param name="v">The vector.</param>
    public Vec3d Rotate(Vec3d v)
    {
        double tx = 2 * ((Y * v.Z) - (Z * v.Y));
        double ty = 2 * ((Z * v.X) - (X * v.Z));
        double tz = 2 * ((X * v.Y) - (Y * v.X));
        return new Vec3d(
            v.X + (W * tx) + ((Y * tz) - (Z * ty)),
            v.Y + (W * ty) + ((Z * tx) - (X * tz)),
            v.Z + (W * tz) + ((X * ty) - (Y * tx)));
    }

    /// <summary>Rotate v by the inverse of this rotation (world to body).</summary>
    /// <param name="v">The vector.</param>
    public Vec3d InverseRotate(Vec3d v) => new Quatd(-X, -Y, -Z, W).Rotate(v);

    /// <summary>This rotation advanced by angular velocity w (world frame) over dt, renormalised.</summary>
    /// <param name="w">Angular velocity, rad/s, world frame.</param>
    /// <param name="dt">The step, seconds.</param>
    public Quatd Step(Vec3d w, double dt)
    {
        double h = 0.5 * dt;
        double ox = X + (h * ((w.X * W) + (w.Y * Z) - (w.Z * Y)));
        double oy = Y + (h * ((w.Y * W) + (w.Z * X) - (w.X * Z)));
        double oz = Z + (h * ((w.Z * W) + (w.X * Y) - (w.Y * X)));
        double os = W - (h * ((w.X * X) + (w.Y * Y) + (w.Z * Z)));
        double l = KMath.Hypot(ox, oy, oz, os);
        if (l == 0 || double.IsNaN(l))
        {
            l = 1;
        }

        return new Quatd(ox / l, oy / l, oz / l, os / l);
    }

    /// <summary>A rotation of angle a about the y axis (a yaw; 0 faces +z).</summary>
    /// <param name="a">The angle, radians.</param>
    public static Quatd Yaw(double a) => new(0, KMath.Sin(a / 2), 0, KMath.Cos(a / 2));
}
