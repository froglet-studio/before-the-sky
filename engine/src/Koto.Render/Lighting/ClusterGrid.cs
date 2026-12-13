using System.Numerics;
using Koto.Render.Frame;

namespace Koto.Render.Lighting;

/// <summary>
/// Clustered light binning: the view is split into 16 × 9 screen tiles and 24 depth slices (exponential in depth),
/// and each cluster lists the lights whose range touches its box. A pixel then shades only its own cluster's lights.
/// This is the CPU twin of <c>Shaders/cluster.wgsl</c>: the same maths, so bars check the GPU's lists against it.
/// </summary>
public sealed class ClusterGrid
{
    /// <summary>Tiles across.</summary>
    public const int X = 16;

    /// <summary>Tiles down.</summary>
    public const int Y = 9;

    /// <summary>Depth slices.</summary>
    public const int Z = 24;

    /// <summary>Clusters in all.</summary>
    public const int Count = X * Y * Z;

    /// <summary>Most lights one cluster lists; more are dropped and counted in <see cref="Overflow"/>.</summary>
    public const int MaxPerCluster = 127;

    /// <summary>Most local lights one frame takes.</summary>
    public const int MaxLights = 512;

    /// <summary>u32 words per cluster in the list buffer: the count, then the light indices.</summary>
    public const int Stride = MaxPerCluster + 1;

    private ClusterGrid(int[] lists, int overflow)
    {
        Lists = lists;
        Overflow = overflow;
    }

    /// <summary>The list buffer as the GPU writes it: per cluster, the count then the indices.</summary>
    public int[] Lists { get; }

    /// <summary>Light entries dropped because a cluster was full.</summary>
    public int Overflow { get; }

    /// <summary>A cluster's lights.</summary>
    /// <param name="cluster">Its index.</param>
    public ReadOnlySpan<int> Lights(int cluster) => Lists.AsSpan((cluster * Stride) + 1, Lists[cluster * Stride]);

    /// <summary>The cluster index of tile (x, y from the top) and slice z.</summary>
    /// <param name="x">Tile across.</param>
    /// <param name="y">Tile down.</param>
    /// <param name="z">Slice.</param>
    public static int Index(int x, int y, int z) => x + (X * (y + (Y * z)));

    /// <summary>The slice a view depth falls in.</summary>
    /// <param name="depth">Metres in front of the camera.</param>
    /// <param name="near">Near plane.</param>
    /// <param name="far">Far plane.</param>
    public static int Slice(float depth, float near, float far) =>
        System.Math.Clamp((int)MathF.Floor(MathF.Log(depth / near) / MathF.Log(far / near) * Z), 0, Z - 1);

    /// <summary>The cluster a pixel falls in.</summary>
    /// <param name="px">Pixel x (0 at left).</param>
    /// <param name="py">Pixel y (0 at top).</param>
    /// <param name="width">Target width.</param>
    /// <param name="height">Target height.</param>
    /// <param name="depth">View depth, metres.</param>
    /// <param name="near">Near plane.</param>
    /// <param name="far">Far plane.</param>
    public static int ClusterAt(float px, float py, float width, float height, float depth, float near, float far)
    {
        int tx = System.Math.Clamp((int)MathF.Floor(px / width * X), 0, X - 1);
        int ty = System.Math.Clamp((int)MathF.Floor(py / height * Y), 0, Y - 1);
        return Index(tx, ty, Slice(depth, near, far));
    }

    /// <summary>A cluster's box in view space.</summary>
    /// <param name="x">Tile across.</param>
    /// <param name="y">Tile down.</param>
    /// <param name="z">Slice.</param>
    /// <param name="xScale">Projection's x scale (M11).</param>
    /// <param name="yScale">Projection's y scale (M22).</param>
    /// <param name="near">Near plane.</param>
    /// <param name="far">Far plane.</param>
    public static (Vector3 Min, Vector3 Max) Bounds(int x, int y, int z, float xScale, float yScale, float near, float far)
    {
        float nx0 = -1f + (2f * x / X), nx1 = -1f + (2f * (x + 1) / X);
        float ny0 = 1f - (2f * (y + 1) / Y), ny1 = 1f - (2f * y / Y);
        float d0 = near * MathF.Pow(far / near, (float)z / Z), d1 = near * MathF.Pow(far / near, (float)(z + 1) / Z);
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        foreach (float d in (ReadOnlySpan<float>)[d0, d1])
        {
            foreach (float nx in (ReadOnlySpan<float>)[nx0, nx1])
            {
                foreach (float ny in (ReadOnlySpan<float>)[ny0, ny1])
                {
                    var p = new Vector3(nx * d / xScale, ny * d / yScale, -d);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
            }
        }

        return (min, max);
    }

    /// <summary>Squared distance from a point to a box (0 inside).</summary>
    /// <param name="p">The point.</param>
    /// <param name="min">Box min.</param>
    /// <param name="max">Box max.</param>
    public static float DistanceSquared(Vector3 p, Vector3 min, Vector3 max)
    {
        Vector3 d = p - Vector3.Clamp(p, min, max);
        return Vector3.Dot(d, d);
    }

    /// <summary>Bin lights into clusters for a camera.</summary>
    /// <param name="camera">The camera.</param>
    /// <param name="aspect">Width over height.</param>
    /// <param name="lights">The lights, at most <see cref="MaxLights"/>.</param>
    public static ClusterGrid Build(RenderCamera camera, float aspect, IReadOnlyList<RenderLight> lights)
    {
        Matrix4x4 view = camera.View, proj = camera.Projection(aspect);
        int n = System.Math.Min(lights.Count, MaxLights);
        var centres = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            centres[i] = Vector3.Transform(lights[i].Position, view);
        }

        var lists = new int[Count * Stride];
        int overflow = 0;
        for (int z = 0; z < Z; z++)
        {
            for (int y = 0; y < Y; y++)
            {
                for (int x = 0; x < X; x++)
                {
                    (Vector3 min, Vector3 max) = Bounds(x, y, z, proj.M11, proj.M22, camera.Near, camera.Far);
                    int c = Index(x, y, z) * Stride, count = 0;
                    for (int i = 0; i < n; i++)
                    {
                        float r = lights[i].Range;
                        if (DistanceSquared(centres[i], min, max) <= r * r)
                        {
                            if (count < MaxPerCluster)
                            {
                                lists[c + 1 + count++] = i;
                            }
                            else
                            {
                                overflow++;
                            }
                        }
                    }

                    lists[c] = count;
                }
            }
        }

        return new ClusterGrid(lists, overflow);
    }

    /// <summary>How strongly a light reaches a distance: inverse square, windowed to zero at its range.</summary>
    /// <param name="distance">Metres.</param>
    /// <param name="range">The light's range.</param>
    public static float Attenuation(float distance, float range)
    {
        float r = distance / range;
        float w = System.Math.Clamp(1f - (r * r * r * r), 0f, 1f);
        return w * w / System.Math.Max(distance * distance, 0.0001f);
    }
}
