using System.Numerics;
using Koto.Ultra.VirtualGeometry;

namespace Koto.Ultra.Tests;

/// <summary>Virtual geometry: meshlets tile the mesh, the cluster hierarchy simplifies it, and every cut is crack-free.</summary>
public class VirtualGeometryBars
{
    private static readonly Lazy<(Vector3[] P, uint[] I, ClusterLod Lod)> Rock = new(() =>
    {
        (Vector3[] p, uint[] i) = Meshes.Rock(5);
        return (p, i, ClusterLod.Build(p, i));
    });

    private static void Watertight(ClusterLod lod, List<int> cut, string what)
    {
        // a closed mesh drawn from any cut must still be closed: every directed edge meets its twin exactly once
        var edges = new Dictionary<(uint, uint), int>();
        foreach (int c in cut)
        {
            uint[] t = lod.Clusters[c].Triangles;
            for (int i = 0; i < t.Length; i += 3)
            {
                for (int k = 0; k < 3; k++)
                {
                    (uint, uint) e = (t[i + k], t[i + ((k + 1) % 3)]);
                    edges[e] = edges.GetValueOrDefault(e) + 1;
                }
            }
        }

        foreach (((uint a, uint b), int n) in edges)
        {
            Assert.True(n == 1, $"{what}: edge {a}→{b} used {n} times");
            Assert.True(edges.ContainsKey((b, a)), $"{what}: edge {a}→{b} has no twin, a crack");
        }
    }

    [Fact]
    public void MeshletsTileTheMeshWithinTheirLimits()
    {
        (Vector3[] p, uint[] idx) = Meshes.Rock(4);
        MeshletSet set = MeshletBuilder.Build(p, idx);
        var seen = new HashSet<(uint, uint, uint)>();
        foreach ((int m, Meshlet ml) in set.Meshlets.Index())
        {
            Assert.InRange(ml.TriangleCount, 1, MeshletBuilder.MaxTriangles);
            Assert.InRange(ml.VertexCount, 3, MeshletBuilder.MaxVertices);
            foreach ((uint a, uint b, uint c) in set.Triangles(m))
            {
                Assert.True(seen.Add((a, b, c)), "a triangle landed in two meshlets");
                foreach (uint v in new[] { a, b, c })
                {
                    Assert.True(Vector3.Distance(p[v], ml.Bounds.Center) <= ml.Bounds.Radius * 1.0001f);
                }
            }
        }

        Assert.Equal(idx.Length / 3, seen.Count);
        for (int t = 0; t < idx.Length; t += 3)
        {
            Assert.Contains((idx[t], idx[t + 1], idx[t + 2]), seen);
        }

        // compact: most meshlets are nearly full, so the GPU does few, large dispatches (a greedy split leaves some
        // scraps; a graph partitioner would do better and can replace it without changing the format)
        double avg = set.Meshlets.Average(m => m.TriangleCount);
        Assert.True(avg > 90, $"meshlets average {avg:F0} triangles");
        Assert.True(set.Meshlets.Count(m => m.TriangleCount >= 96) * 3 > set.Meshlets.Length * 2, "fewer than two in three meshlets are nearly full");
    }

    [Fact]
    public void TheHierarchySimplifiesDownToAFewClusters()
    {
        ClusterLod lod = Rock.Value.Lod;
        Assert.True(lod.Levels >= 5, $"{lod.Levels} levels");
        int rootTris = lod.Clusters.Where(c => float.IsPositiveInfinity(c.ParentError)).Sum(c => c.TriangleCount);
        Assert.True(rootTris < lod.SourceTriangles / 20, $"the coarsest cut still has {rootTris} of {lod.SourceTriangles} triangles");
        foreach (Cluster c in lod.Clusters)
        {
            Assert.InRange(c.TriangleCount, 1, MeshletBuilder.MaxTriangles);
            Assert.True(c.ParentError >= c.Error, "a parent is never more exact than its child");
            Assert.True(c.ParentLod.Contains(c.Lod), "a parent's sphere holds its child's");
        }
    }

    [Fact]
    public void EveryCutIsWatertightAtEveryDistance()
    {
        // the crack bar: neighbours at different levels must still meet edge to edge
        ClusterLod lod = Rock.Value.Lod;
        var rng = new Random(9);
        int distinct = 0;
        int last = -1;
        foreach (float dist in new[] { 1.05f, 1.2f, 1.5f, 2f, 3f, 5f, 8f, 13f, 21f, 34f, 55f, 89f, 144f, 400f, 2000f })
        {
            for (int k = 0; k < 3; k++)
            {
                Vector3 eye = Meshes.RandomDir(rng) * dist;
                List<int> cut = lod.Select(LodView.From(eye, 1.0f, 1080f));
                Watertight(lod, cut, $"distance {dist}");
                int tris = cut.Sum(c => lod.Clusters[c].TriangleCount);
                distinct += tris != last ? 1 : 0;
                last = tris;
            }
        }

        Assert.True(distinct > 8, "the cut should change with distance");
    }

    [Fact]
    public void TheTriangleCountFollowsThePixels()
    {
        // the M8 lesson's widget: move the camera away from a rock and the drawn triangles fall
        ClusterLod lod = Rock.Value.Lod;
        int Tris(float d) => lod.Select(LodView.From(new Vector3(0, 0, d), 1.0f, 1080f)).Sum(c => lod.Clusters[c].TriangleCount);
        Assert.Equal(lod.SourceTriangles, lod.Select(LodView.From(new Vector3(0, 0, 3), 1.0f, 1080f, 0f)).Sum(c => lod.Clusters[c].TriangleCount));
        int prev = int.MaxValue;
        var counts = new List<int>();
        foreach (float d in new[] { 1.5f, 3f, 6f, 12f, 24f, 48f, 96f, 192f })
        {
            int n = Tris(d);
            Assert.True(n <= prev, $"at {d} m {n} triangles, more than {prev} nearer");
            counts.Add(n);
            prev = n;
        }

        Assert.True(counts[^1] < counts[0] / 10, $"from {counts[0]} triangles near to {counts[^1]} far");

        // and the error drawn never shows: each drawn cluster's error projects under the threshold
        var view = LodView.From(new Vector3(0, 0, 10), 1.0f, 1080f);
        foreach (int c in lod.Select(view))
        {
            Assert.True(view.Project(lod.Clusters[c].Error, lod.Clusters[c].Lod) <= 1f);
        }
    }

    [Fact]
    public void LockedBorderVerticesNeverMove()
    {
        (Vector3[] p, uint[] idx) = Meshes.Land(24, 10, 0, 0, (x, z) => 0.3f * MathF.Sin(x) * MathF.Cos(z * 0.7f));
        HashSet<uint> border = ClusterLod.BorderVertices(idx);
        uint[] simple = Simplifier.Simplify(p, idx, border, idx.Length / 3 / 4, out float err);
        Assert.True(simple.Length / 3 <= idx.Length / 3 / 2, $"only got down to {simple.Length / 3} of {idx.Length / 3}");
        Assert.True(border.SetEquals(ClusterLod.BorderVertices(simple)), "the patch's border changed");
        Assert.InRange(err, 0f, 0.6f);
    }

    [Fact]
    public void TheSameMeshAlwaysBuildsTheSameHierarchy()
    {
        (Vector3[] p, uint[] idx) = Meshes.Rock(4);
        ClusterLod a = ClusterLod.Build(p, idx), b = ClusterLod.Build(p, idx);
        Assert.Equal(a.Clusters.Count, b.Clusters.Count);
        for (int c = 0; c < a.Clusters.Count; c++)
        {
            Assert.Equal(a.Clusters[c].Triangles, b.Clusters[c].Triangles);
            Assert.Equal(a.Clusters[c].Error, b.Clusters[c].Error);
        }
    }
}
