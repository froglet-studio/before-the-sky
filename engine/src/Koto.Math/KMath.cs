namespace Koto.Math;

/// <summary>
/// Deterministic scalar maths: the same bits on every machine, every runtime and every build.
/// </summary>
/// <remarks>
/// <para>
/// <c>System.Math.Sin</c> and its friends call the platform's C library, which differs between Windows, Linux and
/// macOS in the last bit, and a sim that runs on several machines (an editor, a server, clients) drifts apart on
/// that bit. Koto's sim calls these instead. The transcendental functions are a port of FreeBSD's msun / Sun's
/// fdlibm as V8 ships it (<c>src/base/ieee754.cc</c>), so they also give exactly what Node gives for
/// <c>Math.sin</c> and the others: the JS prototype and the C# sim agree bit for bit (the trace parity bars).
/// </para>
/// <para>
/// Every function here is plain IEEE-754 double arithmetic in a fixed order. The .NET JIT never contracts
/// <c>a * b + c</c> into a fused multiply-add, and <see cref="Sqrt"/>, <see cref="Floor"/> and the rest are exact
/// IEEE operations, so no step can round differently on another CPU.
/// </para>
/// <para>
/// fdlibm: Copyright (C) 1993-2004 by Sun Microsystems, Inc. All rights reserved. Developed at SunSoft, a Sun
/// Microsystems, Inc. business. Permission to use, copy, modify, and distribute this software is freely granted,
/// provided that this notice is preserved.
/// </para>
/// </remarks>
public static class KMath
{
    /// <summary>π, the double nearest it (JS <c>Math.PI</c>).</summary>
    public const double PI = 3.141592653589793;

    // ── bits ──

    private static int High(double d) => (int)(BitConverter.DoubleToUInt64Bits(d) >> 32);

    private static uint Low(double d) => (uint)BitConverter.DoubleToUInt64Bits(d);

    private static double FromWords(int hi, uint lo) =>
        BitConverter.UInt64BitsToDouble(((ulong)(uint)hi << 32) | lo);

    private static double WithLow(double d, uint lo) =>
        BitConverter.UInt64BitsToDouble((BitConverter.DoubleToUInt64Bits(d) & 0xFFFF_FFFF_0000_0000UL) | lo);

    private static double WithHigh(double d, int hi) =>
        BitConverter.UInt64BitsToDouble((BitConverter.DoubleToUInt64Bits(d) & 0x0000_0000_FFFF_FFFFUL) | ((ulong)(uint)hi << 32));

    // ── exact IEEE operations (named here so sim code never reaches for System.Math) ──

    /// <summary>The square root, correctly rounded (IEEE-754).</summary>
    public static double Sqrt(double x) => System.Math.Sqrt(x);

    /// <summary>The absolute value.</summary>
    public static double Abs(double x) => System.Math.Abs(x);

    /// <summary>The largest integer not above x.</summary>
    public static double Floor(double x) => System.Math.Floor(x);

    /// <summary>The smallest integer not below x.</summary>
    public static double Ceil(double x) => System.Math.Ceiling(x);

    /// <summary>JS <c>Math.min</c> of two: NaN if either is NaN, and -0 below +0.</summary>
    public static double Min(double a, double b)
    {
        if (double.IsNaN(a) || double.IsNaN(b))
        {
            return double.NaN;
        }

        if (a == b)
        {
            return double.IsNegative(a) ? a : b;
        }

        return a < b ? a : b;
    }

    /// <summary>JS <c>Math.max</c> of two: NaN if either is NaN, and +0 above -0.</summary>
    public static double Max(double a, double b)
    {
        if (double.IsNaN(a) || double.IsNaN(b))
        {
            return double.NaN;
        }

        if (a == b)
        {
            return double.IsNegative(a) ? b : a;
        }

        return a > b ? a : b;
    }

    /// <summary>JS <c>Math.sign</c>: -1, -0, +0, 1 or NaN.</summary>
    public static double Sign(double x) => x > 0 ? 1 : x < 0 ? -1 : x;

    /// <summary>JS <c>Math.round</c>: to the nearest integer, halves toward +∞, keeping -0.</summary>
    public static double Round(double x)
    {
        if (double.IsNaN(x) || double.IsInfinity(x) || x == 0)
        {
            return x;
        }

        double r = System.Math.Floor(x);
        if (x - r >= 0.5)
        {
            r += 1;
        }

        return r == 0 && x < 0 ? -0.0 : r;
    }

    /// <summary>The value clamped to [a, b], written as the prototype writes it.</summary>
    public static double Clamp(double v, double a, double b) => v < a ? a : v > b ? b : v;

    /// <summary>JS <c>Math.hypot</c> as V8 computes it: scaled by the largest, Kahan-summed, then one square root.</summary>
    public static double Hypot(double a, double b)
    {
        double x = System.Math.Abs(a);
        double y = System.Math.Abs(b);
        if (double.IsInfinity(x) || double.IsInfinity(y))
        {
            return double.PositiveInfinity;
        }

        if (double.IsNaN(x) || double.IsNaN(y))
        {
            return double.NaN;
        }

        double max = 0;
        if (x > max)
        {
            max = x;
        }

        if (y > max)
        {
            max = y;
        }

        if (max == 0)
        {
            return 0;
        }

        double sum = 0;
        double comp = 0;
        Kahan(x / max, ref sum, ref comp);
        Kahan(y / max, ref sum, ref comp);
        return System.Math.Sqrt(sum) * max;
    }

    /// <summary>JS <c>Math.hypot</c> of three, as V8 computes it.</summary>
    public static double Hypot(double a, double b, double c)
    {
        double x = System.Math.Abs(a);
        double y = System.Math.Abs(b);
        double z = System.Math.Abs(c);
        if (double.IsInfinity(x) || double.IsInfinity(y) || double.IsInfinity(z))
        {
            return double.PositiveInfinity;
        }

        if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(z))
        {
            return double.NaN;
        }

        double max = 0;
        if (x > max)
        {
            max = x;
        }

        if (y > max)
        {
            max = y;
        }

        if (z > max)
        {
            max = z;
        }

        if (max == 0)
        {
            return 0;
        }

        double sum = 0;
        double comp = 0;
        Kahan(x / max, ref sum, ref comp);
        Kahan(y / max, ref sum, ref comp);
        Kahan(z / max, ref sum, ref comp);
        return System.Math.Sqrt(sum) * max;
    }

    /// <summary>JS <c>Math.hypot</c> of four, as V8 computes it.</summary>
    public static double Hypot(double a, double b, double c, double d)
    {
        double x = System.Math.Abs(a);
        double y = System.Math.Abs(b);
        double z = System.Math.Abs(c);
        double w = System.Math.Abs(d);
        if (double.IsInfinity(x) || double.IsInfinity(y) || double.IsInfinity(z) || double.IsInfinity(w))
        {
            return double.PositiveInfinity;
        }

        if (double.IsNaN(x) || double.IsNaN(y) || double.IsNaN(z) || double.IsNaN(w))
        {
            return double.NaN;
        }

        double max = 0;
        if (x > max)
        {
            max = x;
        }

        if (y > max)
        {
            max = y;
        }

        if (z > max)
        {
            max = z;
        }

        if (w > max)
        {
            max = w;
        }

        if (max == 0)
        {
            return 0;
        }

        double sum = 0;
        double comp = 0;
        Kahan(x / max, ref sum, ref comp);
        Kahan(y / max, ref sum, ref comp);
        Kahan(z / max, ref sum, ref comp);
        Kahan(w / max, ref sum, ref comp);
        return System.Math.Sqrt(sum) * max;
    }

    private static void Kahan(double n, ref double sum, ref double comp)
    {
        double summand = (n * n) - comp;
        double preliminary = sum + summand;
        comp = (preliminary - sum) - summand;
        sum = preliminary;
    }

    /// <summary>JS <c>Math.imul</c>: the low 32 bits of the product, signed.</summary>
    public static int Imul(int a, int b) => unchecked(a * b);

    // ── fdlibm ──

    private static readonly int[] TwoOverPi =
    [
        0xA2F983, 0x6E4E44, 0x1529FC, 0x2757D1, 0xF534DD, 0xC0DB62, 0x95993C,
        0x439041, 0xFE5163, 0xABDEBB, 0xC561B7, 0x246E3A, 0x424DD2, 0xE00649,
        0x2EEA09, 0xD1921C, 0xFE1DEB, 0x1CB129, 0xA73EE8, 0x8235F5, 0x2EBB44,
        0x84E99C, 0x7026B4, 0x5F7E41, 0x3991D6, 0x398353, 0x39F49C, 0x845F8B,
        0xBDF928, 0x3B1FF8, 0x97FFDE, 0x05980F, 0xEF2F11, 0x8B5A0A, 0x6D1F6D,
        0x367ECF, 0x27CB09, 0xB74F46, 0x3F669E, 0x5FEA2D, 0x7527BA, 0xC7EBE5,
        0xF17B3D, 0x0739F7, 0x8A5292, 0xEA6BFB, 0x5FB11F, 0x8D5D08, 0x560330,
        0x46FC7B, 0x6BABF0, 0xCFBC20, 0x9AF436, 0x1DA9E3, 0x91615E, 0xE61B08,
        0x659985, 0x5F14A0, 0x68408D, 0xFFD880, 0x4D7327, 0x310606, 0x1556CA,
        0x73A8C9, 0x60E27B, 0xC08C6B,
    ];

    private static readonly int[] NPio2Hw =
    [
        0x3FF921FB, 0x400921FB, 0x4012D97C, 0x401921FB, 0x401F6A7A, 0x4022D97C,
        0x4025FDBB, 0x402921FB, 0x402C463A, 0x402F6A7A, 0x4031475C, 0x4032D97C,
        0x40346B9C, 0x4035FDBB, 0x40378FDB, 0x403921FB, 0x403AB41B, 0x403C463A,
        0x403DD85A, 0x403F6A7A, 0x40407E4C, 0x4041475C, 0x4042106C, 0x4042D97C,
        0x4043A28C, 0x40446B9C, 0x404534AC, 0x4045FDBB, 0x4046C6CB, 0x40478FDB,
        0x404858EB, 0x404921FB,
    ];

    private static readonly double[] PIo2 =
    [
        1.57079625129699707031e+00, 7.54978941586159635335e-08, 5.39030252995776476554e-15,
        3.28200341580791294123e-22, 1.27065575308067607349e-29, 1.22933308981111328932e-36,
        2.73370053816464559624e-44, 2.16741683877804819444e-51,
    ];

    private static int RemPio2(double x, out double y0, out double y1)
    {
        const double half = 5.00000000000000000000e-01;
        const double two24 = 1.67772160000000000000e+07;
        const double invpio2 = 6.36619772367581382433e-01;
        const double pio2_1 = 1.57079632673412561417e+00;
        const double pio2_1t = 6.07710050650619224932e-11;
        const double pio2_2 = 6.07710050630396597660e-11;
        const double pio2_2t = 2.02226624879595063154e-21;
        const double pio2_3 = 2.02226624871116645580e-21;
        const double pio2_3t = 8.47842766036889956997e-32;

        double z;
        int hx = High(x);
        int ix = hx & 0x7FFFFFFF;
        if (ix <= 0x3FE921FB)
        {
            y0 = x;
            y1 = 0;
            return 0;
        }

        if (ix < 0x4002D97C)
        {
            if (hx > 0)
            {
                z = x - pio2_1;
                if (ix != 0x3FF921FB)
                {
                    y0 = z - pio2_1t;
                    y1 = (z - y0) - pio2_1t;
                }
                else
                {
                    z -= pio2_2;
                    y0 = z - pio2_2t;
                    y1 = (z - y0) - pio2_2t;
                }

                return 1;
            }
            else
            {
                z = x + pio2_1;
                if (ix != 0x3FF921FB)
                {
                    y0 = z + pio2_1t;
                    y1 = (z - y0) + pio2_1t;
                }
                else
                {
                    z += pio2_2;
                    y0 = z + pio2_2t;
                    y1 = (z - y0) + pio2_2t;
                }

                return -1;
            }
        }

        if (ix <= 0x413921FB)
        {
            double t = System.Math.Abs(x);
            int n = (int)((t * invpio2) + half);
            double fn = n;
            double r = t - (fn * pio2_1);
            double w = fn * pio2_1t;
            if (n < 32 && ix != NPio2Hw[n - 1])
            {
                y0 = r - w;
            }
            else
            {
                int j = ix >> 20;
                y0 = r - w;
                int high = High(y0);
                int i = j - ((high >> 20) & 0x7FF);
                if (i > 16)
                {
                    t = r;
                    w = fn * pio2_2;
                    r = t - w;
                    w = (fn * pio2_2t) - ((t - r) - w);
                    y0 = r - w;
                    high = High(y0);
                    i = j - ((high >> 20) & 0x7FF);
                    if (i > 49)
                    {
                        t = r;
                        w = fn * pio2_3;
                        r = t - w;
                        w = (fn * pio2_3t) - ((t - r) - w);
                        y0 = r - w;
                    }
                }
            }

            y1 = (r - y0) - w;
            if (hx < 0)
            {
                y0 = -y0;
                y1 = -y1;
                return -n;
            }

            return n;
        }

        if (ix >= 0x7FF00000)
        {
            y0 = y1 = x - x;
            return 0;
        }

        // set z = scalbn(|x|, ilogb(x) - 23)
        Span<double> tx = stackalloc double[3];
        z = WithLow(0, Low(x));
        int e0 = (ix >> 20) - 1046;
        z = WithHigh(z, ix - (int)((uint)e0 << 20));
        for (int i = 0; i < 2; i++)
        {
            tx[i] = (int)z;
            z = (z - tx[i]) * two24;
        }

        tx[2] = z;
        int nx = 3;
        while (tx[nx - 1] == 0)
        {
            nx--;
        }

        Span<double> y = stackalloc double[3];
        int nn = KernelRemPio2(tx, y, e0, nx);
        if (hx < 0)
        {
            y0 = -y[0];
            y1 = -y[1];
            return -nn;
        }

        y0 = y[0];
        y1 = y[1];
        return nn;
    }

    // __kernel_rem_pio2 with prec = 2 (the only precision the double functions use)
    private static int KernelRemPio2(Span<double> x, Span<double> y, int e0, int nx)
    {
        const double two24 = 1.67772160000000000000e+07;
        const double twon24 = 5.96046447753906250000e-08;
        const int jk = 4; // init_jk[2]
        int jp = jk;

        Span<int> iq = stackalloc int[20];
        Span<double> f = stackalloc double[20];
        Span<double> fq = stackalloc double[20];
        Span<double> q = stackalloc double[20];

        int jx = nx - 1;
        int jv = (e0 - 3) / 24;
        if (jv < 0)
        {
            jv = 0;
        }

        int q0 = e0 - (24 * (jv + 1));

        int j = jv - jx;
        int m = jx + jk;
        for (int i = 0; i <= m; i++, j++)
        {
            f[i] = j < 0 ? 0.0 : TwoOverPi[j];
        }

        double fw;
        for (int i = 0; i <= jk; i++)
        {
            fw = 0.0;
            for (j = 0; j <= jx; j++)
            {
                fw += x[j] * f[jx + i - j];
            }

            q[i] = fw;
        }

        int jz = jk;
        double z;
        int n;
        int ih;
        int carry;
        while (true)
        {
            int i;
            for (i = 0, j = jz, z = q[jz]; j > 0; i++, j--)
            {
                fw = (int)(twon24 * z);
                iq[i] = (int)(z - (two24 * fw));
                z = q[j - 1] + fw;
            }

            z = System.Math.ScaleB(z, q0);
            z -= 8.0 * System.Math.Floor(z * 0.125);
            n = (int)z;
            z -= n;
            ih = 0;
            if (q0 > 0)
            {
                i = iq[jz - 1] >> (24 - q0);
                n += i;
                iq[jz - 1] -= i << (24 - q0);
                ih = iq[jz - 1] >> (23 - q0);
            }
            else if (q0 == 0)
            {
                ih = iq[jz - 1] >> 23;
            }
            else if (z >= 0.5)
            {
                ih = 2;
            }

            if (ih > 0)
            {
                n += 1;
                carry = 0;
                for (i = 0; i < jz; i++)
                {
                    j = iq[i];
                    if (carry == 0)
                    {
                        if (j != 0)
                        {
                            carry = 1;
                            iq[i] = 0x1000000 - j;
                        }
                    }
                    else
                    {
                        iq[i] = 0xFFFFFF - j;
                    }
                }

                if (q0 > 0)
                {
                    switch (q0)
                    {
                        case 1:
                            iq[jz - 1] &= 0x7FFFFF;
                            break;
                        case 2:
                            iq[jz - 1] &= 0x3FFFFF;
                            break;
                        default:
                            break;
                    }
                }

                if (ih == 2)
                {
                    z = 1.0 - z;
                    if (carry != 0)
                    {
                        z -= System.Math.ScaleB(1.0, q0);
                    }
                }
            }

            if (z == 0)
            {
                j = 0;
                for (i = jz - 1; i >= jk; i--)
                {
                    j |= iq[i];
                }

                if (j == 0)
                {
                    int k;
                    for (k = 1; jk >= k && iq[jk - k] == 0; k++)
                    {
                    }

                    for (i = jz + 1; i <= jz + k; i++)
                    {
                        f[jx + i] = TwoOverPi[jv + i];
                        fw = 0.0;
                        for (j = 0; j <= jx; j++)
                        {
                            fw += x[j] * f[jx + i - j];
                        }

                        q[i] = fw;
                    }

                    jz += k;
                    continue;
                }
            }

            break;
        }

        if (z == 0.0)
        {
            jz -= 1;
            q0 -= 24;
            while (iq[jz] == 0)
            {
                jz--;
                q0 -= 24;
            }
        }
        else
        {
            z = System.Math.ScaleB(z, -q0);
            if (z >= two24)
            {
                fw = (int)(twon24 * z);
                iq[jz] = (int)(z - (two24 * fw));
                jz += 1;
                q0 += 24;
                iq[jz] = (int)fw;
            }
            else
            {
                iq[jz] = (int)z;
            }
        }

        fw = System.Math.ScaleB(1.0, q0);
        for (int i = jz; i >= 0; i--)
        {
            q[i] = fw * iq[i];
            fw *= twon24;
        }

        for (int i = jz; i >= 0; i--)
        {
            fw = 0.0;
            for (int k = 0; k <= jp && k <= jz - i; k++)
            {
                fw += PIo2[k] * q[i + k];
            }

            fq[jz - i] = fw;
        }

        fw = 0.0;
        for (int i = jz; i >= 0; i--)
        {
            fw += fq[i];
        }

        y[0] = ih == 0 ? fw : -fw;
        fw = fq[0] - fw;
        for (int i = 1; i <= jz; i++)
        {
            fw += fq[i];
        }

        y[1] = ih == 0 ? fw : -fw;
        return n & 7;
    }

    private static double KernelCos(double x, double y)
    {
        const double one = 1.00000000000000000000e+00;
        const double C1 = 4.16666666666666019037e-02;
        const double C2 = -1.38888888888741095749e-03;
        const double C3 = 2.48015872894767294178e-05;
        const double C4 = -2.75573143513906633035e-07;
        const double C5 = 2.08757232129817482790e-09;
        const double C6 = -1.13596475577881948265e-11;

        int ix = High(x) & 0x7FFFFFFF;
        if (ix < 0x3E400000)
        {
            if ((int)x == 0)
            {
                return one;
            }
        }

        double z = x * x;
        double r = z * (C1 + (z * (C2 + (z * (C3 + (z * (C4 + (z * (C5 + (z * C6))))))))));
        if (ix < 0x3FD33333)
        {
            return one - ((0.5 * z) - ((z * r) - (x * y)));
        }

        double qx = ix > 0x3FE90000 ? 0.28125 : FromWords(ix - 0x00200000, 0);
        double iz = (0.5 * z) - qx;
        double a = one - qx;
        return a - (iz - ((z * r) - (x * y)));
    }

    private static double KernelSin(double x, double y, int iy)
    {
        const double half = 5.00000000000000000000e-01;
        const double S1 = -1.66666666666666324348e-01;
        const double S2 = 8.33333333332248946124e-03;
        const double S3 = -1.98412698298579493134e-04;
        const double S4 = 2.75573137070700676789e-06;
        const double S5 = -2.50507602534068634195e-08;
        const double S6 = 1.58969099521155010221e-10;

        int ix = High(x) & 0x7FFFFFFF;
        if (ix < 0x3E400000)
        {
            if ((int)x == 0)
            {
                return x;
            }
        }

        double z = x * x;
        double v = z * x;
        double r = S2 + (z * (S3 + (z * (S4 + (z * (S5 + (z * S6)))))));
        if (iy == 0)
        {
            return x + (v * (S1 + (z * r)));
        }

        return x - (((z * ((half * y) - (v * r))) - y) - (v * S1));
    }

    private static readonly double[] TanT =
    [
        3.33333333333334091986e-01, 1.33333333333201242699e-01, 5.39682539762260521377e-02,
        2.18694882948595424599e-02, 8.86323982359930005737e-03, 3.59207910759131235356e-03,
        1.45620945432529025516e-03, 5.88041240820264096874e-04, 2.46463134818469906812e-04,
        7.81794442939557092300e-05, 7.14072491382608190305e-05, -1.85586374855275456654e-05,
        2.59073051863633712884e-05,
    ];

    private static double KernelTan(double x, double y, int iy)
    {
        const double one = 1.0;
        const double pio4 = 7.85398163397448278999e-01;
        const double pio4lo = 3.06161699786838301793e-17;
        double[] T = TanT;
        double z;
        double r;
        double v;
        double w;
        double s;

        int hx = High(x);
        int ix = hx & 0x7FFFFFFF;
        if (ix < 0x3E300000)
        {
            if ((int)x == 0)
            {
                uint low = Low(x);
                if (((ix | (int)low) | (iy + 1)) == 0)
                {
                    return one / System.Math.Abs(x);
                }

                if (iy == 1)
                {
                    return x;
                }

                z = w = x + y;
                z = WithLow(z, 0);
                v = y - (z - x);
                double a = -one / w;
                double t = WithLow(a, 0);
                s = one + (t * z);
                return t + (a * (s + (t * v)));
            }
        }

        if (ix >= 0x3FE59428)
        {
            if (hx < 0)
            {
                x = -x;
                y = -y;
            }

            z = pio4 - x;
            w = pio4lo - y;
            x = z + w;
            y = 0.0;
        }

        z = x * x;
        w = z * z;
        r = T[1] + (w * (T[3] + (w * (T[5] + (w * (T[7] + (w * (T[9] + (w * T[11])))))))));
        v = z * (T[2] + (w * (T[4] + (w * (T[6] + (w * (T[8] + (w * (T[10] + (w * T[12]))))))))));
        s = z * x;
        r = y + (z * ((s * (r + v)) + y));
        r += T[0] * s;
        w = x + r;
        if (ix >= 0x3FE59428)
        {
            v = iy;
            return (1 - ((hx >> 30) & 2)) * (v - (2.0 * (x - (((w * w) / (w + v)) - r))));
        }

        if (iy == 1)
        {
            return w;
        }

        z = WithLow(w, 0);
        v = r - (z - x);
        double a2 = -1.0 / w;
        double t2 = WithLow(a2, 0);
        s = 1.0 + (t2 * z);
        return t2 + (a2 * (s + (t2 * v)));
    }

    /// <summary>The sine of x (radians), as fdlibm and V8 compute it.</summary>
    public static double Sin(double x)
    {
        int ix = High(x) & 0x7FFFFFFF;
        if (ix <= 0x3FE921FB)
        {
            return KernelSin(x, 0.0, 0);
        }

        if (ix >= 0x7FF00000)
        {
            return x - x;
        }

        int n = RemPio2(x, out double y0, out double y1);
        return (n & 3) switch
        {
            0 => KernelSin(y0, y1, 1),
            1 => KernelCos(y0, y1),
            2 => -KernelSin(y0, y1, 1),
            _ => -KernelCos(y0, y1),
        };
    }

    /// <summary>The cosine of x (radians), as fdlibm and V8 compute it.</summary>
    public static double Cos(double x)
    {
        int ix = High(x) & 0x7FFFFFFF;
        if (ix <= 0x3FE921FB)
        {
            return KernelCos(x, 0.0);
        }

        if (ix >= 0x7FF00000)
        {
            return x - x;
        }

        int n = RemPio2(x, out double y0, out double y1);
        return (n & 3) switch
        {
            0 => KernelCos(y0, y1),
            1 => -KernelSin(y0, y1, 1),
            2 => -KernelCos(y0, y1),
            _ => KernelSin(y0, y1, 1),
        };
    }

    /// <summary>The tangent of x (radians), as fdlibm and V8 compute it.</summary>
    public static double Tan(double x)
    {
        int ix = High(x) & 0x7FFFFFFF;
        if (ix <= 0x3FE921FB)
        {
            return KernelTan(x, 0.0, 1);
        }

        if (ix >= 0x7FF00000)
        {
            return x - x;
        }

        int n = RemPio2(x, out double y0, out double y1);
        return KernelTan(y0, y1, 1 - ((n & 1) << 1));
    }

    private static readonly double[] AtanHi =
    [
        4.63647609000806093515e-01, 7.85398163397448278999e-01, 9.82793723247329054082e-01, 1.57079632679489655800e+00,
    ];

    private static readonly double[] AtanLo =
    [
        2.26987774529616870924e-17, 3.06161699786838301793e-17, 1.39033110312309984516e-17, 6.12323399573676603587e-17,
    ];

    private static readonly double[] AT =
    [
        3.33333333333329318027e-01, -1.99999999998764832476e-01, 1.42857142725034663711e-01,
        -1.11111104054623557880e-01, 9.09088713343650656196e-02, -7.69187620504482999495e-02,
        6.66107313738753120669e-02, -5.83357013379057348645e-02, 4.97687799461593236017e-02,
        -3.65315727442169155270e-02, 1.62858201153657823623e-02,
    ];

    /// <summary>The arc tangent of x, as fdlibm and V8 compute it.</summary>
    public static double Atan(double x)
    {
        const double one = 1.0;
        const double huge = 1.0e300;
        int id;
        int hx = High(x);
        int ix = hx & 0x7FFFFFFF;
        if (ix >= 0x44100000)
        {
            uint low = Low(x);
            if (ix > 0x7FF00000 || (ix == 0x7FF00000 && low != 0))
            {
                return x + x;
            }

            return hx > 0 ? AtanHi[3] + AtanLo[3] : -AtanHi[3] - AtanLo[3];
        }

        if (ix < 0x3FDC0000)
        {
            if (ix < 0x3E400000)
            {
                if (huge + x > one)
                {
                    return x;
                }
            }

            id = -1;
        }
        else
        {
            x = System.Math.Abs(x);
            if (ix < 0x3FF30000)
            {
                if (ix < 0x3FE60000)
                {
                    id = 0;
                    x = ((2.0 * x) - one) / (2.0 + x);
                }
                else
                {
                    id = 1;
                    x = (x - one) / (x + one);
                }
            }
            else
            {
                if (ix < 0x40038000)
                {
                    id = 2;
                    x = (x - 1.5) / (one + (1.5 * x));
                }
                else
                {
                    id = 3;
                    x = -1.0 / x;
                }
            }
        }

        double z = x * x;
        double w = z * z;
        double s1 = z * (AT[0] + (w * (AT[2] + (w * (AT[4] + (w * (AT[6] + (w * (AT[8] + (w * AT[10]))))))))));
        double s2 = w * (AT[1] + (w * (AT[3] + (w * (AT[5] + (w * (AT[7] + (w * AT[9]))))))));
        if (id < 0)
        {
            return x - (x * (s1 + s2));
        }

        z = AtanHi[id] - (((x * (s1 + s2)) - AtanLo[id]) - x);
        return hx < 0 ? -z : z;
    }

    /// <summary>The angle of the point (x, y) from the +x axis, as fdlibm and V8 compute it.</summary>
    public static double Atan2(double y, double x)
    {
        const double tiny = 1.0e-300;
        const double pi_o_4 = 7.8539816339744827900E-01;
        const double pi_o_2 = 1.5707963267948965580E+00;
        const double pi = 3.1415926535897931160E+00;
        const double pi_lo = 1.2246467991473531772E-16;

        int hx = High(x);
        uint lx = Low(x);
        int ix = hx & 0x7FFFFFFF;
        int hy = High(y);
        uint ly = Low(y);
        int iy = hy & 0x7FFFFFFF;
        if (((uint)ix | ((lx | (uint)(-(int)lx)) >> 31)) > 0x7FF00000 ||
            ((uint)iy | ((ly | (uint)(-(int)ly)) >> 31)) > 0x7FF00000)
        {
            return x + y;
        }

        if (((hx - 0x3FF00000) | (int)lx) == 0)
        {
            return Atan(y);
        }

        int m = ((hy >> 31) & 1) | ((hx >> 30) & 2);

        if ((iy | (int)ly) == 0)
        {
            switch (m)
            {
                case 0:
                case 1:
                    return y;
                case 2:
                    return pi + tiny;
                default:
                    return -pi - tiny;
            }
        }

        if ((ix | (int)lx) == 0)
        {
            return hy < 0 ? -pi_o_2 - tiny : pi_o_2 + tiny;
        }

        if (ix == 0x7FF00000)
        {
            if (iy == 0x7FF00000)
            {
                return m switch
                {
                    0 => pi_o_4 + tiny,
                    1 => -pi_o_4 - tiny,
                    2 => (3.0 * pi_o_4) + tiny,
                    _ => (-3.0 * pi_o_4) - tiny,
                };
            }

            return m switch
            {
                0 => 0.0,
                1 => -0.0,
                2 => pi + tiny,
                _ => -pi - tiny,
            };
        }

        if (iy == 0x7FF00000)
        {
            return hy < 0 ? -pi_o_2 - tiny : pi_o_2 + tiny;
        }

        double z;
        int k = (iy - ix) >> 20;
        if (k > 60)
        {
            z = pi_o_2 + (0.5 * pi_lo);
            m &= 1;
        }
        else if (hx < 0 && k < -60)
        {
            z = 0.0;
        }
        else
        {
            z = Atan(System.Math.Abs(y / x));
        }

        return m switch
        {
            0 => z,
            1 => -z,
            2 => pi - (z - pi_lo),
            _ => (z - pi_lo) - pi,
        };
    }

    /// <summary>The arc cosine of x, as fdlibm and V8 compute it.</summary>
    public static double Acos(double x)
    {
        const double one = 1.00000000000000000000e+00;
        const double pi = 3.14159265358979311600e+00;
        const double pio2_hi = 1.57079632679489655800e+00;
        const double pio2_lo = 6.12323399573676603587e-17;
        const double pS0 = 1.66666666666666657415e-01;
        const double pS1 = -3.25565818622400915405e-01;
        const double pS2 = 2.01212532134862925881e-01;
        const double pS3 = -4.00555345006794114027e-02;
        const double pS4 = 7.91534994289814532176e-04;
        const double pS5 = 3.47933107596021167570e-05;
        const double qS1 = -2.40339491173441421878e+00;
        const double qS2 = 2.02094576023350569471e+00;
        const double qS3 = -6.88283971605453293030e-01;
        const double qS4 = 7.70381505559019352791e-02;

        double z, p, q, r, w, s;
        int hx = High(x);
        int ix = hx & 0x7FFFFFFF;
        if (ix >= 0x3FF00000)
        {
            uint lx = Low(x);
            if (((ix - 0x3FF00000) | (int)lx) == 0)
            {
                return hx > 0 ? 0.0 : pi + (2.0 * pio2_lo);
            }

            return double.NaN;
        }

        if (ix < 0x3FE00000)
        {
            if (ix <= 0x3C600000)
            {
                return pio2_hi + pio2_lo;
            }

            z = x * x;
            p = z * (pS0 + (z * (pS1 + (z * (pS2 + (z * (pS3 + (z * (pS4 + (z * pS5))))))))));
            q = one + (z * (qS1 + (z * (qS2 + (z * (qS3 + (z * qS4)))))));
            r = p / q;
            return pio2_hi - (x - (pio2_lo - (x * r)));
        }

        if (hx < 0)
        {
            z = (one + x) * 0.5;
            p = z * (pS0 + (z * (pS1 + (z * (pS2 + (z * (pS3 + (z * (pS4 + (z * pS5))))))))));
            q = one + (z * (qS1 + (z * (qS2 + (z * (qS3 + (z * qS4)))))));
            s = System.Math.Sqrt(z);
            r = p / q;
            w = (r * s) - pio2_lo;
            return pi - (2.0 * (s + w));
        }

        z = (one - x) * 0.5;
        s = System.Math.Sqrt(z);
        double df = WithLow(s, 0);
        double c = (z - (df * df)) / (s + df);
        p = z * (pS0 + (z * (pS1 + (z * (pS2 + (z * (pS3 + (z * (pS4 + (z * pS5))))))))));
        q = one + (z * (qS1 + (z * (qS2 + (z * (qS3 + (z * qS4)))))));
        r = p / q;
        w = (r * s) + c;
        return 2.0 * (df + w);
    }

    /// <summary>e to the x, as fdlibm and V8 compute it.</summary>
    public static double Exp(double x)
    {
        const double one = 1.0;
        const double o_threshold = 7.09782712893383973096e+02;
        const double u_threshold = -7.45133219101941108420e+02;
        const double invln2 = 1.44269504088896338700e+00;
        const double P1 = 1.66666666666666019037e-01;
        const double P2 = -2.77777777770155933842e-03;
        const double P3 = 6.61375632143793436117e-05;
        const double P4 = -1.65339022054652515390e-06;
        const double P5 = 4.13813679705723846039e-08;
        const double E = 2.718281828459045;
        const double huge = 1.0e+300;
        const double twom1000 = 9.33263618503218878990e-302;
        const double two1023 = 8.988465674311579539e307;
        ReadOnlySpan<double> halF = [0.5, -0.5];
        ReadOnlySpan<double> ln2HI = [6.93147180369123816490e-01, -6.93147180369123816490e-01];
        ReadOnlySpan<double> ln2LO = [1.90821492927058770002e-10, -1.90821492927058770002e-10];

        double y, hi = 0.0, lo = 0.0, c, t, twopk;
        int k = 0;
        uint hx = (uint)High(x);
        int xsb = (int)((hx >> 31) & 1);
        hx &= 0x7FFFFFFF;

        if (hx >= 0x40862E42)
        {
            if (hx >= 0x7FF00000)
            {
                uint lx = Low(x);
                if (((hx & 0xFFFFF) | lx) != 0)
                {
                    return x + x;
                }

                return xsb == 0 ? x : 0.0;
            }

            if (x > o_threshold)
            {
                return huge * huge;
            }

            if (x < u_threshold)
            {
                return twom1000 * twom1000;
            }
        }

        if (hx > 0x3FD62E42)
        {
            if (hx < 0x3FF0A2B2)
            {
                if (x == 1.0)
                {
                    return E;
                }

                hi = x - ln2HI[xsb];
                lo = ln2LO[xsb];
                k = 1 - xsb - xsb;
            }
            else
            {
                k = (int)((invln2 * x) + halF[xsb]);
                t = k;
                hi = x - (t * ln2HI[0]);
                lo = t * ln2LO[0];
            }

            x = hi - lo;
        }
        else if (hx < 0x3E300000)
        {
            if (huge + x > one)
            {
                return one + x;
            }
        }
        else
        {
            k = 0;
        }

        t = x * x;
        twopk = k >= -1021
            ? FromWords(0x3FF00000 + (int)((uint)k << 20), 0)
            : FromWords(0x3FF00000 + (int)((uint)(k + 1000) << 20), 0);
        c = x - (t * (P1 + (t * (P2 + (t * (P3 + (t * (P4 + (t * P5)))))))));
        if (k == 0)
        {
            return one - (((x * c) / (c - 2.0)) - x);
        }

        y = one - ((lo - ((x * c) / (2.0 - c))) - hi);
        if (k >= -1021)
        {
            if (k == 1024)
            {
                return y * 2.0 * two1023;
            }

            return y * twopk;
        }

        return y * twopk * twom1000;
    }

    /// <summary>e to the x, minus one, accurate near zero, as fdlibm and V8 compute it.</summary>
    public static double Expm1(double x)
    {
        const double one = 1.0;
        const double tiny = 1.0e-300;
        const double o_threshold = 7.09782712893383973096e+02;
        const double ln2_hi = 6.93147180369123816490e-01;
        const double ln2_lo = 1.90821492927058770002e-10;
        const double invln2 = 1.44269504088896338700e+00;
        const double Q1 = -3.33333333333331316428e-02;
        const double Q2 = 1.58730158725481460165e-03;
        const double Q3 = -7.93650757867487942473e-05;
        const double Q4 = 4.00821782732936239552e-06;
        const double Q5 = -2.01099218183624371326e-07;
        const double huge = 1.0e+300;

        double y, hi, lo, c = 0, t, e, hxs, hfx, r1, twopk;
        int k;
        uint hx = (uint)High(x);
        uint xsb = hx & 0x80000000;
        hx &= 0x7FFFFFFF;

        if (hx >= 0x4043687A)
        {
            if (hx >= 0x40862E42)
            {
                if (hx >= 0x7FF00000)
                {
                    uint low = Low(x);
                    if (((hx & 0xFFFFF) | low) != 0)
                    {
                        return x + x;
                    }

                    return xsb == 0 ? x : -1.0;
                }

                if (x > o_threshold)
                {
                    return huge * huge;
                }
            }

            if (xsb != 0)
            {
                if (x + tiny < 0.0)
                {
                    return tiny - one;
                }
            }
        }

        if (hx > 0x3FD62E42)
        {
            if (hx < 0x3FF0A2B2)
            {
                if (xsb == 0)
                {
                    hi = x - ln2_hi;
                    lo = ln2_lo;
                    k = 1;
                }
                else
                {
                    hi = x + ln2_hi;
                    lo = -ln2_lo;
                    k = -1;
                }
            }
            else
            {
                k = (int)((invln2 * x) + (xsb == 0 ? 0.5 : -0.5));
                t = k;
                hi = x - (t * ln2_hi);
                lo = t * ln2_lo;
            }

            x = hi - lo;
            c = (hi - x) - lo;
        }
        else if (hx < 0x3C900000)
        {
            t = huge + x;
            return x - (t - (huge + x));
        }
        else
        {
            k = 0;
        }

        hfx = 0.5 * x;
        hxs = x * hfx;
        r1 = one + (hxs * (Q1 + (hxs * (Q2 + (hxs * (Q3 + (hxs * (Q4 + (hxs * Q5)))))))));
        t = 3.0 - (r1 * hfx);
        e = hxs * ((r1 - t) / (6.0 - (x * t)));
        if (k == 0)
        {
            return x - ((x * e) - hxs);
        }

        twopk = FromWords(0x3FF00000 + (int)((uint)k << 20), 0);
        e = (x * (e - c)) - c;
        e -= hxs;
        if (k == -1)
        {
            return (0.5 * (x - e)) - 0.5;
        }

        if (k == 1)
        {
            if (x < -0.25)
            {
                return -2.0 * (e - (x + 0.5));
            }

            return one + (2.0 * (x - e));
        }

        if (k <= -2 || k > 56)
        {
            y = one - (e - x);
            y = k == 1024 ? y * 2.0 * 8.98846567431158e+307 : y * twopk;
            return y - one;
        }

        t = one;
        if (k < 20)
        {
            t = WithHigh(t, 0x3FF00000 - (0x200000 >> k));
            y = t - (e - x);
            y *= twopk;
        }
        else
        {
            t = WithHigh(t, (0x3FF - k) << 20);
            y = x - (e + t);
            y += one;
            y *= twopk;
        }

        return y;
    }

    /// <summary>The hyperbolic tangent of x, as fdlibm and V8 compute it.</summary>
    public static double Tanh(double x)
    {
        const double tiny = 1.0e-300;
        const double one = 1.0;
        const double two = 2.0;
        const double huge = 1.0e300;
        double t, z;
        int jx = High(x);
        int ix = jx & 0x7FFFFFFF;

        if (ix >= 0x7FF00000)
        {
            return jx >= 0 ? (one / x) + one : (one / x) - one;
        }

        if (ix < 0x40360000)
        {
            if (ix < 0x3E300000)
            {
                if (huge + x > one)
                {
                    return x;
                }
            }

            if (ix >= 0x3FF00000)
            {
                t = Expm1(two * System.Math.Abs(x));
                z = one - (two / (t + two));
            }
            else
            {
                t = Expm1(-two * System.Math.Abs(x));
                z = -t / (t + two);
            }
        }
        else
        {
            z = one - tiny;
        }

        return jx >= 0 ? z : -z;
    }
}
