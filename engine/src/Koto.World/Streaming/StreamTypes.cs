using Koto.Math;

namespace Koto.World.Streaming;

/// <summary>A chunk of the world on the ground plane, in chunk units (chunk X covers [X·size, (X+1)·size) metres).</summary>
public readonly record struct ChunkKey(int X, int Z) : IComparable<ChunkKey>
{
    /// <summary>The chunk holding a world position.</summary>
    public static ChunkKey At(Vec3d p, double chunkSize) =>
        new((int)System.Math.Floor(p.X / chunkSize), (int)System.Math.Floor(p.Z / chunkSize));

    /// <summary>The chunk's centre on the ground plane (Y = 0).</summary>
    public Vec3d Centre(double chunkSize) => new((X + 0.5) * chunkSize, 0, (Z + 0.5) * chunkSize);

    /// <summary>Ring distance: the Chebyshev distance in chunks, so rings are squares around the camera's chunk.</summary>
    public int Ring(ChunkKey other) => System.Math.Max(System.Math.Abs(X - other.X), System.Math.Abs(Z - other.Z));

    /// <inheritdoc />
    public int CompareTo(ChunkKey other) => X != other.X ? X.CompareTo(other.X) : Z.CompareTo(other.Z);
}

/// <summary>One streaming viewpoint: a camera (player view, server interest centre or editor view) and its velocity.</summary>
public readonly record struct StreamViewer(Vec3d Position, Vec3d Velocity);

/// <summary>How a chunk is ordered: closest first, or closest and ahead of travel first.</summary>
public enum StreamOrder
{
    /// <summary>Distance only. The failure mode the lesson warns about: holes open up ahead while it loads behind.</summary>
    DistanceOnly,

    /// <summary>Distance, minus a bonus for chunks ahead of the viewer's direction of travel.</summary>
    AheadFirst,
}

/// <summary>
/// Streaming settings. Detail levels are rings: ring 0..<see cref="FullRings"/> at full detail (LOD 0), then one ring
/// per coarser level up to <see cref="LodRings"/> more. Beyond that nothing is wanted.
/// </summary>
/// <param name="ChunkSize">Chunk edge in metres.</param>
/// <param name="FullRings">Rings at full detail around the viewer's chunk (0 means just its own chunk).</param>
/// <param name="LodRings">Rings of coarser detail outside the full rings; each ring out is one LOD coarser.</param>
/// <param name="UploadBudget">Upload cost units the main thread may spend per frame (stands in for ~ms of GPU upload and build).</param>
/// <param name="MaxReadsInFlight">Background reads (disk and decompress) allowed at once.</param>
/// <param name="ReadFrames">Frames a background read takes before its chunk can be uploaded.</param>
/// <param name="EvictMargin">Extra rings kept before a chunk is dropped, so a viewer on a border does not thrash.</param>
/// <param name="AheadMetres">How far, in metres, a chunk straight ahead is pulled forward in the queue.</param>
public sealed record StreamSettings(
    double ChunkSize = 64,
    int FullRings = 2,
    int LodRings = 3,
    int UploadBudget = 4,
    int MaxReadsInFlight = 16,
    int ReadFrames = 3,
    int EvictMargin = 1,
    double AheadMetres = 160)
{
    /// <summary>The outermost ring anything is wanted in.</summary>
    public int OuterRing => FullRings + LodRings;

    /// <summary>LOD for a ring, or -1 when the ring is outside the wanted area.</summary>
    public int LodFor(int ring) => ring <= FullRings ? 0 : ring <= OuterRing ? ring - FullRings : -1;

    /// <summary>
    /// Upload cost of a chunk at a LOD: full detail costs 4, each coarser level a quarter of the one before, never
    /// less than 1. Real costs come from M4's land chunks and M3's mesh uploads; this keeps the scheduler honest.
    /// </summary>
    public static int UploadCost(int lod) => lod <= 0 ? 4 : 1;
}
