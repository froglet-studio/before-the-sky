using System.Numerics;

namespace Koto.Ultra.Tests;

/// <summary>Non-canon test meshes: a lumpy closed rock (an icosphere with noise), land in chunks, triangle soup.</summary>
internal static class Meshes
{
    /// <summary>A closed, welded icosphere pushed in and out by smooth noise: a stand-in for a dense scanned rock.</summary>
    public static (Vector3[] Positions, uint[] Indices) Rock(int subdivisions, float lumps = 0.18f, int seed = 7)
    {
        float t = (1f + MathF.Sqrt(5f)) / 2f;
        var pos = new List<Vector3>
        {
            new(-1, t, 0), new(1, t, 0), new(-1, -t, 0), new(1, -t, 0),
            new(0, -1, t), new(0, 1, t), new(0, -1, -t), new(0, 1, -t),
            new(t, 0, -1), new(t, 0, 1), new(-t, 0, -1), new(-t, 0, 1),
        };
        var tris = new List<(int, int, int)>
        {
            (0, 11, 5), (0, 5, 1), (0, 1, 7), (0, 7, 10), (0, 10, 11), (1, 5, 9), (5, 11, 4), (11, 10, 2), (10, 7, 6), (7, 1, 8),
            (3, 9, 4), (3, 4, 2), (3, 2, 6), (3, 6, 8), (3, 8, 9), (4, 9, 5), (2, 4, 11), (6, 2, 10), (8, 6, 7), (9, 8, 1),
        };
        for (int s = 0; s < subdivisions; s++)
        {
            var mids = new Dictionary<(int, int), int>();
            int Mid(int a, int b)
            {
                (int, int) k = a < b ? (a, b) : (b, a);
                if (!mids.TryGetValue(k, out int m))
                {
                    m = pos.Count;
                    pos.Add((pos[a] + pos[b]) * 0.5f);
                    mids[k] = m;
                }

                return m;
            }

            var next = new List<(int, int, int)>();
            foreach ((int a, int b, int c) in tris)
            {
                int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                next.Add((a, ab, ca));
                next.Add((b, bc, ab));
                next.Add((c, ca, bc));
                next.Add((ab, bc, ca));
            }

            tris = next;
        }

        var rng = new Random(seed);
        var waves = Enumerable.Range(0, 6).Select(_ => (Dir: Vector3.Normalize(new Vector3(Rand(rng), Rand(rng), Rand(rng))), F: 1.5f + (3f * (float)rng.NextDouble()), P: 6.28f * (float)rng.NextDouble())).ToArray();
        var outPos = pos.Select(p =>
        {
            Vector3 n = Vector3.Normalize(p);
            float h = 0;
            foreach ((Vector3 dir, float f, float ph) in waves)
            {
                h += MathF.Sin((Vector3.Dot(n, dir) * f) + ph) / waves.Length;
            }

            return n * (1f + (lumps * h));
        }).ToArray();
        return (outPos, tris.SelectMany(x => new[] { (uint)x.Item1, (uint)x.Item2, (uint)x.Item3 }).ToArray());
    }

    /// <summary>A square of land, <paramref name="cells"/> quads a side, starting at (x0, z0), with a height function.</summary>
    public static (Vector3[] Positions, uint[] Indices) Land(int cells, float size, float x0, float z0, Func<float, float, float> height)
    {
        int n = cells + 1;
        var p = new Vector3[n * n];
        for (int z = 0; z < n; z++)
        {
            for (int x = 0; x < n; x++)
            {
                float wx = x0 + (x * size / cells), wz = z0 + (z * size / cells);
                p[x + (z * n)] = new Vector3(wx, height(wx, wz), wz);
            }
        }

        var idx = new List<uint>();
        for (int z = 0; z < cells; z++)
        {
            for (int x = 0; x < cells; x++)
            {
                uint a = (uint)(x + (z * n)), b = a + 1, c = a + (uint)n, d = c + 1;
                idx.AddRange([a, c, b, b, c, d]);
            }
        }

        return (p, [.. idx]);
    }

    /// <summary>Random triangles in a box.</summary>
    public static (Vector3[] Positions, uint[] Indices) Soup(int count, int seed, float box = 10f, float size = 0.6f)
    {
        var rng = new Random(seed);
        var p = new Vector3[count * 3];
        for (int t = 0; t < count; t++)
        {
            var c = new Vector3(Rand(rng), Rand(rng), Rand(rng)) * box;
            for (int k = 0; k < 3; k++)
            {
                p[(t * 3) + k] = c + (new Vector3(Rand(rng), Rand(rng), Rand(rng)) * size);
            }
        }

        return (p, Enumerable.Range(0, count * 3).Select(i => (uint)i).ToArray());
    }

    public static float Rand(Random r) => ((float)r.NextDouble() * 2f) - 1f;

    public static Vector3 RandomDir(Random r)
    {
        while (true)
        {
            var v = new Vector3(Rand(r), Rand(r), Rand(r));
            float l = v.Length();
            if (l > 0.05f && l <= 1f)
            {
                return v / l;
            }
        }
    }
}
