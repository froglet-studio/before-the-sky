using Koto.Math;

namespace Koto.World.Regions;

/// <summary>A server region: one square of the world, owned by one server process.</summary>
public readonly record struct RegionId(int X, int Z) : IComparable<RegionId>
{
    /// <inheritdoc />
    public int CompareTo(RegionId other) => X != other.X ? X.CompareTo(other.X) : Z.CompareTo(other.Z);

    /// <inheritdoc />
    public override string ToString() => $"r({X},{Z})";
}

/// <summary>
/// Splits the ground plane into square regions. Near a border, neighbours keep read-only ghosts of what the owner
/// simulates, out to <see cref="GhostMargin"/>. Ownership changes only once a body is <see cref="Hysteresis"/> metres
/// past a border, so something driving along the line does not bounce between servers.
/// </summary>
/// <param name="Size">Region edge, in metres.</param>
/// <param name="GhostMargin">How far into a neighbour a region's ghosts reach, in metres.</param>
/// <param name="Hysteresis">How far past a border a body must be before a handoff starts, in metres (less than the ghost margin).</param>
public sealed record RegionGrid(double Size = 2048, double GhostMargin = 128, double Hysteresis = 16)
{
    /// <summary>The region a position is in.</summary>
    public RegionId At(Vec3d p) => new((int)System.Math.Floor(p.X / Size), (int)System.Math.Floor(p.Z / Size));

    /// <summary>Regions that must know about a body at this position: its own, plus every neighbour within the ghost margin.</summary>
    public IReadOnlyList<RegionId> Interested(Vec3d p)
    {
        var list = new List<RegionId>(4);
        for (var dz = -1; dz <= 1; dz++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var r = new RegionId(At(p).X + dx, At(p).Z + dz);
                if (DistanceTo(r, p) <= GhostMargin)
                {
                    list.Add(r);
                }
            }
        }

        list.Sort();
        return list;
    }

    /// <summary>
    /// Where a body owned by <paramref name="owner"/> should go next: <paramref name="owner"/> itself until the body is
    /// more than <see cref="Hysteresis"/> past the border, then the region it is in.
    /// </summary>
    public RegionId NextOwner(RegionId owner, Vec3d p)
    {
        var here = At(p);
        return here == owner || DistanceTo(owner, p) <= Hysteresis ? owner : here;
    }

    /// <summary>Distance from a position to a region's square on the ground plane (0 inside it).</summary>
    public double DistanceTo(RegionId r, Vec3d p)
    {
        var dx = System.Math.Max(System.Math.Max(r.X * Size - p.X, 0), p.X - ((r.X + 1) * Size));
        var dz = System.Math.Max(System.Math.Max(r.Z * Size - p.Z, 0), p.Z - ((r.Z + 1) * Size));
        return KMath.Hypot(dx, dz, 0);
    }

    /// <summary>
    /// The referee for an interaction between bodies owned by two regions (a hit, a contact, a grab): always the lower
    /// region id. Both servers know both owners (ghosts carry them), so both name the same referee without talking.
    /// </summary>
    public static RegionId Referee(RegionId a, RegionId b) => a.CompareTo(b) <= 0 ? a : b;
}
