using Koto.Math;
using Koto.Physics;

namespace BeforeTheSky.Toys;

/// <summary>
/// The ground the toys are played on: a flat yard, a long field to throw things down, a pond, a gorge to get across and
/// a hill with a ramp off it. +z is ahead, down the field; +x is left.
/// </summary>
public static class Playground
{
    /// <summary>Its corner nearest behind and to the right.</summary>
    public const double MinX = -80, MinZ = -64;

    /// <summary>How many metres it is across and along.</summary>
    public const int Wide = 160, Long = 256;

    /// <summary>The pond's level.</summary>
    public const double PondLevel = -0.35;

    /// <summary>The gorge: where its near and far edges are, behind the yard.</summary>
    public const double GorgeNear = -26, GorgeFar = -38;

    /// <summary>The pond's middle, and how far it reaches.</summary>
    public const double PondX = 48, PondZ = 4, PondHalfX = 22, PondHalfZ = 24;

    /// <summary>The top of the hill.</summary>
    public const double HillX = -46, HillZ = 0, HillTop = 9;

    /// <summary>How high the ground is meant to be at a place.</summary>
    /// <param name="x">World x.</param>
    /// <param name="z">World z.</param>
    public static double Height(double x, double z)
    {
        double h = 0;

        // the pond: a bowl with a shelving edge
        double px = (x - PondX) / PondHalfX, pz = (z - PondZ) / PondHalfZ, p = KMath.Hypot(px, pz);
        h -= 2.6 * Ease((1.05 - p) / 0.35);

        // the gorge: steep sides, across from the hill to the pond's corner
        if (x < 24)
        {
            double across = KMath.Min(GorgeNear - z, z - GorgeFar);
            h -= 9 * Ease((across + 0.5) / 1.6) * Ease((22 - x) / 6);
        }

        // the hill: a long way up from the yard's back, a flat top, and a ramp off its far side down the field
        double up = Ease((KMath.Abs(x - HillX) - 14) / -6);
        double along = z < HillZ ? Ease((z - HillZ + 24) / 22) : z < HillZ + 8 ? 1 : z < HillZ + 30 ? 1 - ((z - HillZ - 8) / 22) : 0;
        h += HillTop * up * along;

        // the kicker at the foot of the ramp
        if (z > HillZ + 24 && z < HillZ + 36)
        {
            h = KMath.Max(h, 2.6 * up * Ease((z - HillZ - 24) / 12));
        }

        // three bumps to rattle a buggy
        for (int i = 0; i < 6; i++)
        {
            double bz = 14 + (i * 5), d = KMath.Hypot((x - 26) / 4, (z - 30 - bz) / 1.6);
            h += 0.55 * Ease(1 - d);
        }

        return h;
    }

    private static double Ease(double t)
    {
        t = KMath.Clamp(t, 0, 1);
        return t * t * (3 - (2 * t));
    }

    /// <summary>The land.</summary>
    public static Land Land()
    {
        var land = new Land(Wide, Long, 1, MinX, MinZ, -14, (2, 1), (0.5, 2));
        for (int iz = 0; iz < Long; iz++)
        {
            for (int ix = 0; ix < Wide; ix++)
            {
                land.SetTop(ix, iz, Height(MinX + ix + 0.5, MinZ + iz + 0.5));
            }
        }

        return land;
    }

    /// <summary>The pond, full.</summary>
    /// <param name="land">The land.</param>
    public static Water Pond(Land land)
    {
        var w = new Water((int)(2 * PondHalfX) + 8, (int)(2 * PondHalfZ) + 8, 1, PondX - PondHalfX - 4, PondZ - PondHalfZ - 4) { MostDrag = 0.3, Rights = true };
        for (int iz = 0; iz < w.Nz; iz++)
        {
            for (int ix = 0; ix < w.Nx; ix++)
            {
                double x = w.OriginX + ix + 0.5, z = w.OriginZ + iz + 0.5;
                double deep = PondLevel - land.Surface(x, z);
                if (deep > 0)
                {
                    w.AddVolume(x, z, deep);
                }
            }
        }

        return w;
    }

    /// <summary>A toybox on it.</summary>
    public static ToyWorld Open()
    {
        Land land = Land();
        var w = new ToyWorld(land);
        w.W.SetWater(Pond(land));
        return w;
    }
}
