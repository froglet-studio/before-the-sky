using System.Numerics;

namespace Koto.Ultra.Bvh;

/// <summary>An axis-aligned box. <see cref="Empty"/> grows from nothing; a box with Min past Max holds no point.</summary>
/// <param name="Min">Lowest corner.</param>
/// <param name="Max">Highest corner.</param>
public readonly record struct Aabb(Vector3 Min, Vector3 Max)
{
    /// <summary>The box that holds nothing; growing it by a point gives that point.</summary>
    public static Aabb Empty { get; } = new(new Vector3(float.PositiveInfinity), new Vector3(float.NegativeInfinity));

    /// <summary>Whether it holds no point.</summary>
    public bool IsEmpty => Min.X > Max.X || Min.Y > Max.Y || Min.Z > Max.Z;

    /// <summary>Its middle.</summary>
    public Vector3 Center => (Min + Max) * 0.5f;

    /// <summary>Its size on each axis.</summary>
    public Vector3 Extent => Max - Min;

    /// <summary>The box grown to hold a point.</summary>
    /// <param name="p">The point.</param>
    public Aabb Grow(Vector3 p) => new(Vector3.Min(Min, p), Vector3.Max(Max, p));

    /// <summary>The box grown to hold another box.</summary>
    /// <param name="b">The other box.</param>
    public Aabb Union(Aabb b) => new(Vector3.Min(Min, b.Min), Vector3.Max(Max, b.Max));

    /// <summary>Half its surface area, the cost weight the SAH uses; 0 when empty.</summary>
    public float HalfArea
    {
        get
        {
            if (IsEmpty)
            {
                return 0;
            }

            Vector3 e = Extent;
            return (e.X * e.Y) + (e.Y * e.Z) + (e.Z * e.X);
        }
    }

    /// <summary>Whether it holds a point (edges included).</summary>
    /// <param name="p">The point.</param>
    public bool Contains(Vector3 p) => p.X >= Min.X && p.Y >= Min.Y && p.Z >= Min.Z && p.X <= Max.X && p.Y <= Max.Y && p.Z <= Max.Z;

    /// <summary>The box around this box after a transform (its eight corners, transformed).</summary>
    /// <param name="m">Object to world.</param>
    public Aabb Transform(Matrix4x4 m)
    {
        if (IsEmpty)
        {
            return this;
        }

        Aabb r = Empty;
        for (int i = 0; i < 8; i++)
        {
            var c = new Vector3((i & 1) == 0 ? Min.X : Max.X, (i & 2) == 0 ? Min.Y : Max.Y, (i & 4) == 0 ? Min.Z : Max.Z);
            r = r.Grow(Vector3.Transform(c, m));
        }

        return r;
    }

    /// <summary>
    /// The slab test: the distance along a ray where it enters the box, or +∞ when it misses or enters past
    /// <paramref name="tMax"/>. Takes the ray's reciprocal direction, which infinities in it handle.
    /// </summary>
    /// <param name="origin">Ray origin.</param>
    /// <param name="invDir">1 / direction, per axis.</param>
    /// <param name="tMax">Farthest distance that counts.</param>
    public float Enter(Vector3 origin, Vector3 invDir, float tMax)
    {
        float tn = 0f, tf = tMax;
        if (!Slab(Min.X, Max.X, origin.X, invDir.X, ref tn, ref tf) || !Slab(Min.Y, Max.Y, origin.Y, invDir.Y, ref tn, ref tf) || !Slab(Min.Z, Max.Z, origin.Z, invDir.Z, ref tn, ref tf))
        {
            return float.PositiveInfinity;
        }

        return tn <= tf ? tn : float.PositiveInfinity;
    }

    // one axis of the slab test; a ray parallel to the slab (infinite inverse) is inside it or not, with no NaN
    private static bool Slab(float lo, float hi, float o, float inv, ref float tn, ref float tf)
    {
        if (float.IsInfinity(inv))
        {
            return o >= lo && o <= hi;
        }

        float a = (lo - o) * inv, b = (hi - o) * inv;
        if (a > b)
        {
            (a, b) = (b, a);
        }

        tn = MathF.Max(tn, a);
        tf = MathF.Min(tf, b);
        return true;
    }
}

/// <summary>A ray: origin, direction (any length; hit distances are in its units) and the farthest distance that counts.</summary>
/// <param name="Origin">Where it starts.</param>
/// <param name="Direction">Where it goes.</param>
/// <param name="TMax">How far it reaches, in units of <paramref name="Direction"/>.</param>
public readonly record struct Ray(Vector3 Origin, Vector3 Direction, float TMax = float.PositiveInfinity)
{
    /// <summary>1 / direction, per axis.</summary>
    public Vector3 InvDirection => new(1f / Direction.X, 1f / Direction.Y, 1f / Direction.Z);
}

/// <summary>What a ray hit: the distance, the triangle (within its mesh), its barycentrics, and the instance (TLAS only).</summary>
/// <param name="T">Distance along the ray, in units of its direction.</param>
/// <param name="Triangle">Triangle index in the mesh.</param>
/// <param name="U">Barycentric weight of the second corner.</param>
/// <param name="V">Barycentric weight of the third corner.</param>
/// <param name="Instance">The instance hit, or -1 for a bottom-level query.</param>
public readonly record struct RayHit(float T, int Triangle, float U, float V, int Instance = -1)
{
    /// <summary>No hit.</summary>
    public static RayHit None { get; } = new(float.PositiveInfinity, -1, 0, 0);

    /// <summary>Whether something was hit.</summary>
    public bool IsHit => Triangle >= 0;
}

/// <summary>Counts of the work a traversal did, which is what the BVH exists to cut.</summary>
public sealed class TraversalStats
{
    /// <summary>Box tests.</summary>
    public long BoxTests { get; set; }

    /// <summary>Triangle tests.</summary>
    public long TriangleTests { get; set; }

    /// <summary>Both.</summary>
    public long Total => BoxTests + TriangleTests;
}
