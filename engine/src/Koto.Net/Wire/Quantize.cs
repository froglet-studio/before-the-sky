using Koto.Math;

namespace Koto.Net.Wire;

/// <summary>
/// How state shrinks on the wire: positions to whole millimetres, velocities to millimetres a second, and rotations
/// as "smallest three" (the largest of a unit quaternion's four parts is dropped and rebuilt from the other three).
/// </summary>
public static class Quantize
{
    /// <summary>Bits per kept quaternion part. 15 bits over ±1/√2 is a step of about 0.00004, under 0.01°.</summary>
    public const int RotBits = 15;

    private const double RotRange = 0.70710678118654752;
    private const int RotMax = (1 << RotBits) - 1;

    /// <summary>Metres to whole millimetres (rounded half away from zero, clamped to the int range).</summary>
    /// <param name="metres">The length.</param>
    public static int Mm(double metres)
    {
        double v = System.Math.Round(metres * 1000.0, MidpointRounding.AwayFromZero);
        return v >= int.MaxValue ? int.MaxValue : v <= int.MinValue ? int.MinValue : (int)v;
    }

    /// <summary>Millimetres back to metres.</summary>
    /// <param name="mm">The length in millimetres.</param>
    public static double Metres(int mm) => mm / 1000.0;

    /// <summary>Pack a rotation as smallest three: 2 bits for which part was dropped, then 3 × <see cref="RotBits"/>.</summary>
    /// <param name="q">The rotation (normalized here).</param>
    public static ulong PackRotation(Quatd q)
    {
        double len = System.Math.Sqrt((q.X * q.X) + (q.Y * q.Y) + (q.Z * q.Z) + (q.W * q.W));
        if (!(len > 1e-12))
        {
            q = Quatd.Identity;
            len = 1;
        }

        Span<double> c = [q.X / len, q.Y / len, q.Z / len, q.W / len];
        int big = 0;
        for (int i = 1; i < 4; i++)
        {
            if (System.Math.Abs(c[i]) > System.Math.Abs(c[big]))
            {
                big = i;
            }
        }

        // q and -q are the same rotation: flip so the dropped part is positive and can be rebuilt with +sqrt.
        double sign = c[big] < 0 ? -1 : 1;
        ulong bits = (ulong)big;
        int shift = 2;
        for (int i = 0; i < 4; i++)
        {
            if (i == big)
            {
                continue;
            }

            double v = System.Math.Clamp(c[i] * sign, -RotRange, RotRange);
            ulong u = (ulong)System.Math.Round((v + RotRange) / (2 * RotRange) * RotMax, MidpointRounding.AwayFromZero);
            bits |= u << shift;
            shift += RotBits;
        }

        return bits;
    }

    /// <summary>Unpack what <see cref="PackRotation"/> packed.</summary>
    /// <param name="bits">The packed rotation.</param>
    public static Quatd UnpackRotation(ulong bits)
    {
        int big = (int)(bits & 3);
        Span<double> c = stackalloc double[4];
        int shift = 2;
        double sum = 0;
        for (int i = 0; i < 4; i++)
        {
            if (i == big)
            {
                continue;
            }

            ulong u = (bits >> shift) & RotMax;
            shift += RotBits;
            double v = (u / (double)RotMax * 2 * RotRange) - RotRange;
            c[i] = v;
            sum += v * v;
        }

        c[big] = System.Math.Sqrt(System.Math.Max(0, 1 - sum));
        return new Quatd(c[0], c[1], c[2], c[3]);
    }

    /// <summary>The angle between two rotations, in radians.</summary>
    /// <param name="a">One rotation.</param>
    /// <param name="b">The other.</param>
    public static double AngleBetween(Quatd a, Quatd b)
    {
        double d = System.Math.Abs((a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z) + (a.W * b.W));
        return 2 * System.Math.Acos(System.Math.Min(1, d));
    }
}
