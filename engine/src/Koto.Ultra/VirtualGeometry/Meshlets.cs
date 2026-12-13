using System.Numerics;

namespace Koto.Ultra.VirtualGeometry;

/// <summary>A sphere: what culling and LOD tests use.</summary>
/// <param name="Center">Middle.</param>
/// <param name="Radius">Radius.</param>
public readonly record struct Sphere(Vector3 Center, float Radius)
{
    /// <summary>A sphere around points (centre of their box, radius to the farthest).</summary>
    /// <param name="points">The points.</param>
    public static Sphere Around(IEnumerable<Vector3> points)
    {
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        var list = points as IReadOnlyCollection<Vector3> ?? [.. points];
        foreach (Vector3 p in list)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }

        Vector3 c = (min + max) * 0.5f;
        float r = 0;
        foreach (Vector3 p in list)
        {
            r = MathF.Max(r, Vector3.Distance(c, p));
        }

        return new Sphere(c, r);
    }

    /// <summary>The smallest sphere (of this simple kind) holding all of some spheres: centred on their boxes' middle.</summary>
    /// <param name="spheres">The spheres.</param>
    public static Sphere Enclosing(IReadOnlyList<Sphere> spheres)
    {
        Vector3 min = new(float.PositiveInfinity), max = new(float.NegativeInfinity);
        foreach (Sphere s in spheres)
        {
            min = Vector3.Min(min, s.Center - new Vector3(s.Radius));
            max = Vector3.Max(max, s.Center + new Vector3(s.Radius));
        }

        Vector3 c = (min + max) * 0.5f;
        float r = 0;
        foreach (Sphere s in spheres)
        {
            r = MathF.Max(r, Vector3.Distance(c, s.Center) + s.Radius);
        }

        return new Sphere(c, r);
    }

    /// <summary>Whether it holds another sphere entirely (with a little slack for rounding).</summary>
    /// <param name="s">The other.</param>
    public bool Contains(Sphere s) => Vector3.Distance(Center, s.Center) + s.Radius <= Radius * 1.0001f + 1e-6f;
}

/// <summary>
/// A meshlet: up to <see cref="MeshletBuilder.MaxTriangles"/> neighbouring triangles and the vertices they use.
/// Its triangles index its own vertex list with bytes, as a mesh shader or a visibility-buffer pass reads them.
/// </summary>
/// <param name="VertexOffset">First entry in <see cref="MeshletSet.Vertices"/>.</param>
/// <param name="VertexCount">How many vertices.</param>
/// <param name="TriangleOffset">First triangle in <see cref="MeshletSet.LocalTriangles"/> (×3 for the byte index).</param>
/// <param name="TriangleCount">How many triangles.</param>
/// <param name="Bounds">Sphere around its vertices, for culling.</param>
public readonly record struct Meshlet(int VertexOffset, int VertexCount, int TriangleOffset, int TriangleCount, Sphere Bounds);

/// <summary>A mesh split into meshlets.</summary>
/// <param name="Meshlets">The meshlets.</param>
/// <param name="Vertices">Each meshlet's vertices, as indices into the mesh's vertex array.</param>
/// <param name="LocalTriangles">Each meshlet's triangles, three bytes each, indexing its own vertices.</param>
public sealed record MeshletSet(Meshlet[] Meshlets, uint[] Vertices, byte[] LocalTriangles)
{
    /// <summary>A meshlet's triangles as mesh vertex indices.</summary>
    /// <param name="m">Which meshlet.</param>
    public IEnumerable<(uint A, uint B, uint C)> Triangles(int m)
    {
        Meshlet ml = Meshlets[m];
        for (int t = 0; t < ml.TriangleCount; t++)
        {
            int o = (ml.TriangleOffset + t) * 3;
            yield return (Vertices[ml.VertexOffset + LocalTriangles[o]], Vertices[ml.VertexOffset + LocalTriangles[o + 1]], Vertices[ml.VertexOffset + LocalTriangles[o + 2]]);
        }
    }
}

/// <summary>
/// Splits triangles into meshlets. Greedy and deterministic: a meshlet grows from a seed by taking the neighbouring
/// triangle that adds the fewest new vertices (then the nearest), until it holds 128 triangles or 128 vertices; the next
/// seed is a free neighbour of the last meshlet, so meshlets stay compact and tile the surface.
/// </summary>
public static class MeshletBuilder
{
    /// <summary>Most triangles in a meshlet (Nanite's cluster size).</summary>
    public const int MaxTriangles = 128;

    /// <summary>Most vertices in a meshlet (fits a byte index).</summary>
    public const int MaxVertices = 128;

    /// <summary>Split triangles into meshlets.</summary>
    /// <param name="positions">The mesh's vertex positions.</param>
    /// <param name="indices">Triangles to split, three mesh vertex indices each.</param>
    /// <param name="maxTriangles">Triangle cap.</param>
    /// <param name="maxVertices">Vertex cap.</param>
    public static MeshletSet Build(ReadOnlySpan<Vector3> positions, ReadOnlySpan<uint> indices, int maxTriangles = MaxTriangles, int maxVertices = MaxVertices)
    {
        if (maxVertices > 256 || maxVertices < 3 || maxTriangles < 1)
        {
            throw new ArgumentException("meshlet caps must allow a triangle and fit a byte index");
        }

        int triCount = indices.Length / 3;
        uint[] idx = indices.ToArray();
        var centroid = new Vector3[triCount];
        for (int t = 0; t < triCount; t++)
        {
            centroid[t] = (positions[(int)idx[t * 3]] + positions[(int)idx[(t * 3) + 1]] + positions[(int)idx[(t * 3) + 2]]) / 3f;
        }

        // triangles meeting at a vertex count as neighbours (a superset of edge neighbours, and robust on cracks)
        var byVertex = new Dictionary<uint, List<int>>();
        for (int t = 0; t < triCount; t++)
        {
            for (int k = 0; k < 3; k++)
            {
                if (!byVertex.TryGetValue(idx[(t * 3) + k], out List<int>? l))
                {
                    byVertex[idx[(t * 3) + k]] = l = [];
                }

                l.Add(t);
            }
        }

        var used = new bool[triCount];
        var meshlets = new List<Meshlet>();
        var verts = new List<uint>();
        var local = new List<byte>();
        int nextFree = 0, done = 0;
        int seed = triCount > 0 ? 0 : -1;
        var map = new Dictionary<uint, byte>();
        var candidates = new SortedSet<int>();
        var tris = new List<int>();
        Vector3[] pos = positions.ToArray();
        while (done < triCount)
        {
            if (seed < 0 || used[seed])
            {
                while (used[nextFree])
                {
                    nextFree++;
                }

                seed = nextFree;
            }

            map.Clear();
            candidates.Clear();
            tris.Clear();
            Vector3 sum = Vector3.Zero;
            int t = seed;
            while (true)
            {
                used[t] = true;
                done++;
                tris.Add(t);
                sum += centroid[t];
                for (int k = 0; k < 3; k++)
                {
                    uint v = idx[(t * 3) + k];
                    if (!map.ContainsKey(v))
                    {
                        map[v] = (byte)map.Count;
                        foreach (int n in byVertex[v])
                        {
                            if (!used[n])
                            {
                                candidates.Add(n);
                            }
                        }
                    }
                }

                candidates.Remove(t);
                if (tris.Count >= maxTriangles)
                {
                    break;
                }

                Vector3 center = sum / tris.Count;
                int best = -1, bestNew = int.MaxValue;
                float bestDist = float.PositiveInfinity;
                foreach (int c in candidates)
                {
                    int fresh = (map.ContainsKey(idx[c * 3]) ? 0 : 1) + (map.ContainsKey(idx[(c * 3) + 1]) ? 0 : 1) + (map.ContainsKey(idx[(c * 3) + 2]) ? 0 : 1);
                    if (map.Count + fresh > maxVertices)
                    {
                        continue;
                    }

                    float d = Vector3.DistanceSquared(center, centroid[c]);
                    if (fresh < bestNew || (fresh == bestNew && d < bestDist))
                    {
                        (best, bestNew, bestDist) = (c, fresh, d);
                    }
                }

                if (best < 0)
                {
                    break;
                }

                t = best;
            }

            // the next meshlet starts next to this one, at the free triangle most boxed in by used ones, so corners
            // fill first and no islands of a few triangles are left behind
            seed = -1;
            int fewest = int.MaxValue;
            foreach (int c in candidates)
            {
                int free = 0;
                for (int k = 0; k < 3; k++)
                {
                    foreach (int n in byVertex[idx[(c * 3) + k]])
                    {
                        free += used[n] ? 0 : 1;
                    }
                }

                if (!used[c] && free < fewest)
                {
                    (seed, fewest) = (c, free);
                }
            }

            int vOff = verts.Count, tOff = local.Count / 3;
            var ordered = map.OrderBy(kv => kv.Value).Select(kv => kv.Key).ToArray();
            verts.AddRange(ordered);
            foreach (int tri in tris)
            {
                local.Add(map[idx[tri * 3]]);
                local.Add(map[idx[(tri * 3) + 1]]);
                local.Add(map[idx[(tri * 3) + 2]]);
            }

            meshlets.Add(new Meshlet(vOff, ordered.Length, tOff, tris.Count, Sphere.Around(ordered.Select(v => pos[v]))));
        }

        return new MeshletSet([.. meshlets], [.. verts], [.. local]);
    }
}
