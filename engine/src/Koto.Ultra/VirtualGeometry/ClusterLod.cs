using System.Numerics;

namespace Koto.Ultra.VirtualGeometry;

/// <summary>
/// One cluster in the hierarchy: up to 128 triangles at one level of detail, with the two (error, sphere) pairs the
/// per-frame cut compares. Every cluster made from the same group shares its <see cref="Lod"/>, and every cluster of
/// that group shares the <see cref="ParentLod"/>, so a group always switches detail as one piece.
/// </summary>
/// <param name="Level">0 for the source triangles, one more each time they were simplified.</param>
/// <param name="Triangles">Its triangles, mesh vertex indices.</param>
/// <param name="Bounds">Sphere around its triangles, for culling.</param>
/// <param name="Error">How far its surface may stray from the source, in mesh units (0 at level 0).</param>
/// <param name="Lod">The sphere its error is measured over.</param>
/// <param name="ParentError">Error of the coarser clusters that replace its group, or +∞ for a root.</param>
/// <param name="ParentLod">The sphere the parent error is measured over.</param>
/// <param name="Group">The group it belongs to at its level (the group its parents were made from), or -1 for a root.</param>
public sealed record Cluster(int Level, uint[] Triangles, Sphere Bounds, float Error, Sphere Lod, float ParentError, Sphere ParentLod, int Group)
{
    /// <summary>Triangles.</summary>
    public int TriangleCount => Triangles.Length / 3;
}

/// <summary>A camera, for picking detail: where it is and how many pixels a unit at unit distance covers.</summary>
/// <param name="Position">Camera position, in the mesh's space.</param>
/// <param name="PixelsPerUnit">Screen height in pixels ÷ (2 tan(fov_y / 2)).</param>
/// <param name="ThresholdPixels">The most error, in pixels, a drawn cluster may show (1 means "looks exact").</param>
public readonly record struct LodView(Vector3 Position, float PixelsPerUnit, float ThresholdPixels = 1f)
{
    /// <summary>A view from a vertical field of view and screen height.</summary>
    /// <param name="position">Camera position.</param>
    /// <param name="fovY">Vertical field of view, radians.</param>
    /// <param name="screenHeight">Pixels down.</param>
    /// <param name="thresholdPixels">Error allowed, pixels.</param>
    public static LodView From(Vector3 position, float fovY, float screenHeight, float thresholdPixels = 1f) =>
        new(position, screenHeight / (2f * MathF.Tan(fovY / 2f)), thresholdPixels);

    /// <summary>An error over a sphere, projected to pixels (as seen from the sphere's nearest point).</summary>
    /// <param name="error">Error in mesh units.</param>
    /// <param name="over">The sphere it applies to.</param>
    public float Project(float error, Sphere over)
    {
        if (float.IsPositiveInfinity(error))
        {
            return float.PositiveInfinity;
        }

        float d = Vector3.Distance(Position, over.Center) - over.Radius;
        return d <= 1e-6f ? (error > 0 ? float.PositiveInfinity : 0) : error * PixelsPerUnit / d;
    }
}

/// <summary>
/// Virtual geometry's cluster hierarchy (the idea behind Nanite): the mesh is cut into 128-triangle clusters; groups of
/// about four neighbouring clusters are merged, simplified to half with their outer border locked, and cut again into
/// clusters one level coarser; and so on until a few clusters remain. Each frame, a cluster is drawn when its own error
/// looks small enough on screen and its parent's does not. Because errors only grow going up and every parent's
/// sphere holds its children's, exactly one level covers each part of the surface: no gaps, no overlaps, no cracks.
/// The GPU does the same test per cluster in compute; this builds the hierarchy (offline, at import) and is the twin
/// the GPU's cut is checked against.
/// </summary>
public sealed class ClusterLod
{
    /// <summary>Clusters merged into one group before simplifying.</summary>
    public const int GroupSize = 4;

    /// <summary>A group whose simplification keeps more than this share of its triangles is undone; its clusters are regrouped one round later.</summary>
    public const float MinReduction = 0.85f;

    /// <summary>Deepest level built.</summary>
    public const int MaxLevels = 24;

    private ClusterLod(Vector3[] positions, List<Cluster> clusters, int sourceTriangles)
    {
        Positions = positions;
        Clusters = clusters;
        SourceTriangles = sourceTriangles;
    }

    /// <summary>The mesh's vertex positions (simplified levels reuse them; no vertex is ever moved or added).</summary>
    public IReadOnlyList<Vector3> Positions { get; }

    /// <summary>Every cluster of every level.</summary>
    public IReadOnlyList<Cluster> Clusters { get; }

    /// <summary>Triangles in the source mesh.</summary>
    public int SourceTriangles { get; }

    /// <summary>Levels built.</summary>
    public int Levels => Clusters.Max(c => c.Level) + 1;

    /// <summary>Build the hierarchy for a mesh.</summary>
    /// <param name="positions">Vertex positions.</param>
    /// <param name="indices">Triangles.</param>
    public static ClusterLod Build(ReadOnlySpan<Vector3> positions, ReadOnlySpan<uint> indices)
    {
        Vector3[] pos = positions.ToArray();
        var clusters = new List<Cluster>();
        MeshletSet first = MeshletBuilder.Build(pos, indices);
        var current = new List<int>();
        for (int m = 0; m < first.Meshlets.Length; m++)
        {
            uint[] t = first.Triangles(m).SelectMany(x => new[] { x.A, x.B, x.C }).ToArray();
            Sphere b = first.Meshlets[m].Bounds;
            current.Add(clusters.Count);
            clusters.Add(new Cluster(0, t, b, 0, b, float.PositiveInfinity, b, -1));
        }

        int groupId = 0;
        for (int level = 0; level < MaxLevels - 1 && current.Count > 1; level++)
        {
            var next = new List<int>();
            bool progress = false;
            foreach (List<int> group in GroupClusters(clusters, current))
            {
                uint[] tris = group.SelectMany(c => clusters[c].Triangles).ToArray();
                HashSet<uint> border = BorderVertices(tris);
                uint[] simple = Simplifier.Simplify(pos, tris, border, tris.Length / 3 / 2, out float err);
                if (simple.Length > tris.Length * MinReduction)
                {
                    // too little came off (a group with mostly border): carry its clusters up to be regrouped next round
                    next.AddRange(group);
                    continue;
                }

                progress = true;

                // errors only grow up the tree, and the parent sphere holds every child's: the cut's two guarantees
                float groupError = group.Max(c => clusters[c].Error) + err;
                Sphere lod = Sphere.Enclosing(group.Select(c => clusters[c].Lod).ToList());
                foreach (int c in group)
                {
                    clusters[c] = clusters[c] with { ParentError = groupError, ParentLod = lod, Group = groupId };
                }

                MeshletSet split = MeshletBuilder.Build(pos, simple);
                for (int m = 0; m < split.Meshlets.Length; m++)
                {
                    uint[] t = split.Triangles(m).SelectMany(x => new[] { x.A, x.B, x.C }).ToArray();
                    next.Add(clusters.Count);
                    clusters.Add(new Cluster(level + 1, t, split.Meshlets[m].Bounds, groupError, lod, float.PositiveInfinity, lod, -1));
                }

                groupId++;
            }

            if (!progress)
            {
                break;
            }

            current = next;
        }

        return new ClusterLod(pos, clusters, indices.Length / 3);
    }

    /// <summary>
    /// The per-frame cut: every cluster whose own error looks under the threshold while its parent's does not. Clusters
    /// are returned in hierarchy order. Culling (frustum, occlusion) is a separate step on the GPU.
    /// </summary>
    /// <param name="view">The camera.</param>
    public List<int> Select(LodView view)
    {
        var drawn = new List<int>();
        for (int c = 0; c < Clusters.Count; c++)
        {
            Cluster k = Clusters[c];
            if (view.Project(k.Error, k.Lod) <= view.ThresholdPixels && view.Project(k.ParentError, k.ParentLod) > view.ThresholdPixels)
            {
                drawn.Add(c);
            }
        }

        return drawn;
    }

    /// <summary>Vertices on the border of a patch: on an edge that only one of its triangles uses.</summary>
    /// <param name="tris">The patch's triangles.</param>
    public static HashSet<uint> BorderVertices(ReadOnlySpan<uint> tris)
    {
        var edges = new Dictionary<(uint, uint), int>();
        for (int t = 0; t < tris.Length; t += 3)
        {
            for (int k = 0; k < 3; k++)
            {
                uint a = tris[t + k], b = tris[t + ((k + 1) % 3)];
                (uint, uint) e = a < b ? (a, b) : (b, a);
                edges[e] = edges.GetValueOrDefault(e) + 1;
            }
        }

        var border = new HashSet<uint>();
        foreach (((uint a, uint b), int n) in edges)
        {
            if (n == 1)
            {
                border.Add(a);
                border.Add(b);
            }
        }

        return border;
    }

    // greedy grouping by shared edges: seed at the first free cluster next to the last group, then add the free
    // neighbour sharing the most edges with the group, up to GroupSize (a stand-in for the graph partitioner Nanite uses)
    private static List<List<int>> GroupClusters(List<Cluster> clusters, List<int> ids)
    {
        var edgeOwners = new Dictionary<(uint, uint), List<int>>();
        foreach (int c in ids)
        {
            uint[] t = clusters[c].Triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                for (int k = 0; k < 3; k++)
                {
                    uint a = t[i + k], b = t[i + ((k + 1) % 3)];
                    (uint, uint) e = a < b ? (a, b) : (b, a);
                    if (!edgeOwners.TryGetValue(e, out List<int>? o))
                    {
                        edgeOwners[e] = o = [];
                    }

                    if (o.Count == 0 || o[^1] != c)
                    {
                        o.Add(c);
                    }
                }
            }
        }

        var shared = ids.ToDictionary(c => c, _ => new SortedDictionary<int, int>());
        foreach (List<int> owners in edgeOwners.Values)
        {
            for (int i = 0; i < owners.Count; i++)
            {
                for (int j = 0; j < owners.Count; j++)
                {
                    if (i != j)
                    {
                        shared[owners[i]][owners[j]] = shared[owners[i]].GetValueOrDefault(owners[j]) + 1;
                    }
                }
            }
        }

        var free = new SortedSet<int>(ids);
        var groups = new List<List<int>>();
        int seed = -1;
        while (free.Count > 0)
        {
            if (seed < 0 || !free.Contains(seed))
            {
                seed = free.Min;
            }

            var g = new List<int> { seed };
            free.Remove(seed);
            var score = new SortedDictionary<int, int>();
            void Touch(int c)
            {
                foreach ((int n, int w) in shared[c])
                {
                    if (free.Contains(n))
                    {
                        score[n] = score.GetValueOrDefault(n) + w;
                    }
                }
            }

            Touch(seed);
            while (g.Count < GroupSize && score.Count > 0)
            {
                int best = score.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key).First().Key;
                score.Remove(best);
                g.Add(best);
                free.Remove(best);
                Touch(best);
            }

            groups.Add(g);
            seed = score.Keys.FirstOrDefault(free.Contains, -1);
        }

        return groups;
    }
}
