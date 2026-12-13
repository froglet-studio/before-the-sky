using System.Numerics;
using Koto.Ultra.Bvh;

namespace Koto.Ultra.Tests;

/// <summary>Ray queries' CPU twin: the BVH finds what brute force finds, with far less work, and updates cheaply.</summary>
public class BvhBars
{
    private static void SameHit(RayHit want, RayHit got, string what)
    {
        Assert.Equal(want.IsHit, got.IsHit);
        if (want.IsHit)
        {
            // two triangles can tie at a shared edge; the distance must still match
            Assert.True(MathF.Abs(want.T - got.T) <= 1e-4f * MathF.Max(1, want.T), $"{what}: brute force hit at {want.T}, the BVH at {got.T}");
        }
    }

    [Fact]
    public void TheBvhFindsTheSameNearestHitAsTestingEveryTriangle()
    {
        foreach ((Vector3[] p, uint[] i) in new[] { Meshes.Soup(3000, 1), Meshes.Rock(4) })
        {
            var blas = new Blas(p, i);
            var rng = new Random(3);
            int hits = 0;
            for (int r = 0; r < 2000; r++)
            {
                // aim at random points in the mesh's box, so most rays have something to find
                Aabb box = blas.Bounds;
                var o = new Vector3(Meshes.Rand(rng), Meshes.Rand(rng), Meshes.Rand(rng)) * 12f;
                Vector3 aim = box.Center + (new Vector3(Meshes.Rand(rng), Meshes.Rand(rng), Meshes.Rand(rng)) * box.Extent * 0.5f);
                var ray = new Ray(o, (aim - o) * (0.05f + (0.1f * (float)rng.NextDouble())));
                RayHit want = blas.IntersectBruteForce(ray);
                SameHit(want, blas.Intersect(ray), $"ray {r}");
                Assert.Equal(want.IsHit, blas.Occluded(ray));
                hits += want.IsHit ? 1 : 0;
            }

            Assert.True(hits > 600, $"only {hits} rays hit; the bar is not testing much");
        }
    }

    [Fact]
    public void AShadowRayStopsAtItsLightAndSkipsMostOfTheScene()
    {
        // the M8 lesson's claim: a ray that misses a big box skips everything in it
        (Vector3[] p, uint[] i) = Meshes.Soup(20000, 2, box: 30f, size: 0.4f);
        var blas = new Blas(p, i);
        var stats = new TraversalStats();
        var rng = new Random(4);
        var light = new Vector3(0, 60, 0);
        const int rays = 1000;
        for (int r = 0; r < rays; r++)
        {
            var o = new Vector3(Meshes.Rand(rng) * 30, -31, Meshes.Rand(rng) * 30);

            // the direction runs to the light with t = 1 at the light, so TMax 1 stops there
            bool blocked = blas.Occluded(new Ray(o, light - o, 1f), stats);
            Assert.Equal(blas.IntersectBruteForce(new Ray(o, light - o, 1f)).IsHit, blocked);
            Assert.False(blas.Occluded(new Ray(light, light - o, 1f)), "a ray leaving the light upward should hit nothing");
        }

        double perRay = (double)stats.Total / rays;
        Assert.True(perRay < 0.02 * blas.TriangleCount, $"{perRay:F0} tests a shadow ray against {blas.TriangleCount} triangles");
    }

    [Fact]
    public void ARefitAfterTheMeshMovesStillFindsEveryHit()
    {
        (Vector3[] p, uint[] i) = Meshes.Rock(4);
        var blas = new Blas(p, i);
        int nodes = blas.Nodes.Length;

        // a squash and a wobble, as a deforming body would; triangles stay put in the index list
        Vector3[] moved = p.Select(v => new Vector3(v.X * 1.4f, (v.Y * 0.6f) + (0.1f * MathF.Sin(v.X * 5)), v.Z)).ToArray();
        blas.Refit(moved);
        Assert.Equal(nodes, blas.Nodes.Length);
        var fresh = new Blas(moved, i);
        var rng = new Random(5);
        for (int r = 0; r < 1500; r++)
        {
            var o = new Vector3(Meshes.Rand(rng), Meshes.Rand(rng), Meshes.Rand(rng)) * 4f;
            var ray = new Ray(o, Meshes.RandomDir(rng));
            SameHit(fresh.IntersectBruteForce(ray), blas.Intersect(ray), $"refit ray {r}");
        }

        // every node's box holds its children's: the property a refit must keep
        ReadOnlySpan<BvhNode> n = blas.Nodes;
        for (int k = 0; k < n.Length; k++)
        {
            if (!n[k].IsLeaf)
            {
                Assert.Equal(n[k].Bounds, n[k].Bounds.Union(n[n[k].First].Bounds).Union(n[n[k].First + 1].Bounds));
            }
        }
    }

    [Fact]
    public void InstancesFindTheSameHitsAsTheirTrianglesPlacedInTheWorld()
    {
        var scene = new AccelScene();
        (Vector3[] rp, uint[] ri) = Meshes.Rock(3);
        scene.SetMesh("rock", rp, ri);
        var world = new List<Vector3>();
        var worldIdx = new List<uint>();
        var rng = new Random(6);
        for (int k = 0; k < 40; k++)
        {
            Matrix4x4 m = Matrix4x4.CreateScale(0.5f + (float)rng.NextDouble(), 0.5f + (float)rng.NextDouble(), 1f)
                * Matrix4x4.CreateFromYawPitchRoll(Meshes.Rand(rng) * 3, Meshes.Rand(rng), 0)
                * Matrix4x4.CreateTranslation(Meshes.Rand(rng) * 15, Meshes.Rand(rng) * 3, Meshes.Rand(rng) * 15);
            scene.AddInstance("rock", m);
            uint b = (uint)world.Count;
            world.AddRange(rp.Select(v => Vector3.Transform(v, m)));
            worldIdx.AddRange(ri.Select(x => x + b));
        }

        scene.Commit();
        var flat = new Blas([.. world], [.. worldIdx]);
        for (int r = 0; r < 1500; r++)
        {
            var o = new Vector3(Meshes.Rand(rng) * 18, Meshes.Rand(rng) * 6, Meshes.Rand(rng) * 18);
            var ray = new Ray(o, Meshes.RandomDir(rng), 40f);
            RayHit want = flat.IntersectBruteForce(ray);
            RayHit got = scene.Intersect(ray);
            SameHit(want, got, $"world ray {r}");
            Assert.Equal(want.IsHit, scene.Occluded(ray));
            if (got.IsHit)
            {
                // the flat mesh holds the instances in order, so the hit names the same instance and triangle
                Assert.Equal(want.Triangle / (ri.Length / 3), got.Instance);
                Assert.Equal(want.Triangle % (ri.Length / 3), got.Triangle);
            }
        }
    }

    [Fact]
    public void DiggingRebuildsOnlyTheChunksThatChanged()
    {
        // the M8 check "what does a dig cost?": land in 4 × 4 chunks; a dig touches one chunk
        var scene = new AccelScene();
        static float Hill(float x, float z) => 2f * MathF.Sin(x * 0.2f) * MathF.Cos(z * 0.15f);
        for (int cz = 0; cz < 4; cz++)
        {
            for (int cx = 0; cx < 4; cx++)
            {
                (Vector3[] p, uint[] i) = Meshes.Land(32, 16, cx * 16, cz * 16, Hill);
                scene.SetMesh($"land:{cx},{cz}", p, i);
                scene.AddInstance($"land:{cx},{cz}", Matrix4x4.Identity);
            }
        }

        (Vector3[] crate, uint[] ci) = Meshes.Rock(2);
        scene.SetMesh("crate", crate, ci);
        int mover = scene.AddInstance("crate", Matrix4x4.CreateTranslation(8, 6, 8));
        scene.Commit();
        AccelStats s = scene.Stats;
        Assert.Equal(17, s.BlasBuilds);

        // a trench through chunk (1, 2)
        var downAt = new Vector3(24, 20, 40);
        RayHit before = scene.Intersect(new Ray(downAt, -Vector3.UnitY));
        static float Dug(float x, float z) => Hill(x, z) - (MathF.Abs(x - 24) < 3 ? 4f : 0f);
        (Vector3[] dp, uint[] di) = Meshes.Land(32, 16, 16, 32, Dug);
        long trianglesBefore = s.TrianglesBuilt;
        scene.SetMesh("land:1,2", dp, di);

        // the crate moves every frame: that is an instance change, never a BLAS build
        for (int frame = 0; frame < 30; frame++)
        {
            scene.MoveInstance(mover, Matrix4x4.CreateTranslation(8 + (frame * 0.3f), 6, 8));
            scene.Commit();
        }

        Assert.Equal(18, s.BlasBuilds);
        Assert.Equal(32 * 32 * 2, s.TrianglesBuilt - trianglesBefore);
        RayHit after = scene.Intersect(new Ray(downAt, -Vector3.UnitY));
        Assert.True(after.T > before.T + 3.9f, $"the ray should fall 4 m deeper into the trench: {before.T} then {after.T}");
    }

    [Fact]
    public void TheSameMeshAlwaysBuildsTheSameTree()
    {
        (Vector3[] p, uint[] i) = Meshes.Rock(4);
        var a = new Blas(p, i);
        var b = new Blas(p, i);
        Assert.True(a.Nodes.SequenceEqual(b.Nodes));
        Assert.True(a.TriangleOrder.SequenceEqual(b.TriangleOrder));
        foreach (BvhNode n in a.Nodes)
        {
            Assert.True(!n.IsLeaf || n.Count <= Blas.MaxLeaf, $"a leaf holds {n.Count} triangles");
        }
    }
}
