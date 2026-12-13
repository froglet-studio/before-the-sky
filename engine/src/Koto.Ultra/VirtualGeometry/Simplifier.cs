using System.Numerics;

namespace Koto.Ultra.VirtualGeometry;

/// <summary>
/// Halves a patch of triangles by edge collapse, guided by quadric error (Garland and Heckbert). A vertex only ever
/// moves onto a neighbour, so the result uses a subset of the original vertices. Locked vertices never move: the
/// cluster hierarchy locks every vertex on a group's border, which is what keeps neighbouring clusters at different
/// detail levels joined without cracks.
/// </summary>
public static class Simplifier
{
    /// <summary>Simplify triangles towards a target count.</summary>
    /// <param name="positions">The mesh's vertex positions.</param>
    /// <param name="indices">The patch's triangles (mesh vertex indices).</param>
    /// <param name="locked">Vertices that must not move.</param>
    /// <param name="targetTriangles">Stop at or below this many triangles.</param>
    /// <param name="error">The largest distance from a removed vertex to the simplified surface, in mesh units.</param>
    /// <returns>The simplified triangles, winding kept.</returns>
    public static uint[] Simplify(ReadOnlySpan<Vector3> positions, ReadOnlySpan<uint> indices, IReadOnlySet<uint> locked, int targetTriangles, out float error)
    {
        // local numbering: vertices in first-use order, so the result never depends on hashing order
        var toLocal = new Dictionary<uint, int>();
        var global = new List<uint>();
        int triCount = indices.Length / 3;
        var tri = new int[triCount * 3];
        for (int i = 0; i < indices.Length; i++)
        {
            if (!toLocal.TryGetValue(indices[i], out int l))
            {
                toLocal[indices[i]] = l = global.Count;
                global.Add(indices[i]);
            }

            tri[i] = l;
        }

        int vc = global.Count;
        var pos = new Vector3[vc];
        var fixedV = new bool[vc];
        var q = new Quadric[vc];
        var fans = new List<int>[vc];
        var into = new int[vc];
        var version = new int[vc];
        for (int v = 0; v < vc; v++)
        {
            pos[v] = positions[(int)global[v]];
            fixedV[v] = locked.Contains(global[v]);
            fans[v] = [];
            into[v] = -1;
        }

        var alive = new bool[triCount];
        for (int t = 0; t < triCount; t++)
        {
            alive[t] = true;
            Vector3 a = pos[tri[t * 3]], b = pos[tri[(t * 3) + 1]], c = pos[tri[(t * 3) + 2]];
            Vector3 n = Vector3.Cross(b - a, c - a);
            float area2 = n.Length();
            if (area2 > 0)
            {
                Quadric qp = Quadric.Plane(n / area2, a) * (area2 * 0.5);
                for (int k = 0; k < 3; k++)
                {
                    q[tri[(t * 3) + k]] += qp;
                }
            }

            for (int k = 0; k < 3; k++)
            {
                fans[tri[(t * 3) + k]].Add(t);
            }
        }

        var heap = new PriorityQueue<(int From, int To, int VFrom, int VTo), (double Cost, int From, int To)>();
        void Push(int u, int v)
        {
            Quadric sum = q[u] + q[v];
            if (!fixedV[u])
            {
                heap.Enqueue((u, v, version[u], version[v]), (sum.Eval(pos[v]), u, v));
            }

            if (!fixedV[v])
            {
                heap.Enqueue((v, u, version[v], version[u]), (sum.Eval(pos[u]), v, u));
            }
        }

        for (int t = 0; t < triCount; t++)
        {
            for (int k = 0; k < 3; k++)
            {
                int u = tri[(t * 3) + k], v = tri[(t * 3) + ((k + 1) % 3)];
                Push(u, v);
            }
        }

        int live = triCount;
        var around = new HashSet<int>();
        var aroundB = new HashSet<int>();
        while (live > targetTriangles && heap.TryDequeue(out var e, out _))
        {
            (int a, int b, int va, int vb) = e;
            if (into[a] >= 0 || into[b] >= 0 || version[a] != va || version[b] != vb || !Shares(fans, tri, alive, a, b))
            {
                continue;
            }

            if (!CanCollapse(a, b, pos, tri, alive, fans, around, aroundB))
            {
                continue;
            }

            foreach (int t in fans[a])
            {
                if (!alive[t])
                {
                    continue;
                }

                bool hasB = tri[t * 3] == b || tri[(t * 3) + 1] == b || tri[(t * 3) + 2] == b;
                if (hasB)
                {
                    alive[t] = false;
                    live--;
                    continue;
                }

                for (int k = 0; k < 3; k++)
                {
                    if (tri[(t * 3) + k] == a)
                    {
                        tri[(t * 3) + k] = b;
                    }
                }

                fans[b].Add(t);
            }

            fans[a].Clear();
            fans[b].RemoveAll(t => !alive[t]);
            into[a] = b;
            q[b] += q[a];
            version[b]++;
            foreach (int n in Neighbours(b, fans, tri, alive))
            {
                Push(b, n);
            }
        }

        // the error: how far each original vertex now lies from the triangles around where it ended up
        float err = 0;
        for (int v = 0; v < vc; v++)
        {
            int r = v;
            while (into[r] >= 0)
            {
                r = into[r];
            }

            if (r == v)
            {
                continue;
            }

            float best = float.PositiveInfinity;
            foreach (int n in Neighbours(r, fans, tri, alive).Append(r))
            {
                foreach (int t in fans[n])
                {
                    if (alive[t])
                    {
                        best = MathF.Min(best, PointTriangleDistance(pos[v], pos[tri[t * 3]], pos[tri[(t * 3) + 1]], pos[tri[(t * 3) + 2]]));
                    }
                }
            }

            err = MathF.Max(err, float.IsPositiveInfinity(best) ? 0 : best);
        }

        error = err;
        var result = new List<uint>(live * 3);
        for (int t = 0; t < triCount; t++)
        {
            if (alive[t])
            {
                result.Add(global[tri[t * 3]]);
                result.Add(global[tri[(t * 3) + 1]]);
                result.Add(global[tri[(t * 3) + 2]]);
            }
        }

        return [.. result];
    }

    private static bool Shares(List<int>[] fans, int[] tri, bool[] alive, int a, int b)
    {
        foreach (int t in fans[a])
        {
            if (alive[t] && (tri[t * 3] == b || tri[(t * 3) + 1] == b || tri[(t * 3) + 2] == b))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<int> Neighbours(int v, List<int>[] fans, int[] tri, bool[] alive)
    {
        var seen = new SortedSet<int>();
        foreach (int t in fans[v])
        {
            if (!alive[t])
            {
                continue;
            }

            for (int k = 0; k < 3; k++)
            {
                int n = tri[(t * 3) + k];
                if (n != v)
                {
                    seen.Add(n);
                }
            }
        }

        return seen;
    }

    // a → b keeps the surface a manifold (the link condition) and flips no triangle
    private static bool CanCollapse(int a, int b, Vector3[] pos, int[] tri, bool[] alive, List<int>[] fans, HashSet<int> na, HashSet<int> nb)
    {
        na.Clear();
        nb.Clear();
        na.UnionWith(Neighbours(a, fans, tri, alive));
        nb.UnionWith(Neighbours(b, fans, tri, alive));
        int opposite = 0;
        foreach (int t in fans[a])
        {
            if (alive[t] && (tri[t * 3] == b || tri[(t * 3) + 1] == b || tri[(t * 3) + 2] == b))
            {
                opposite++;
            }
        }

        na.IntersectWith(nb);
        if (na.Count != opposite)
        {
            return false;
        }

        foreach (int t in fans[a])
        {
            if (!alive[t] || tri[t * 3] == b || tri[(t * 3) + 1] == b || tri[(t * 3) + 2] == b)
            {
                continue;
            }

            Vector3 p0 = pos[tri[t * 3]], p1 = pos[tri[(t * 3) + 1]], p2 = pos[tri[(t * 3) + 2]];
            Vector3 before = Vector3.Cross(p1 - p0, p2 - p0);
            p0 = tri[t * 3] == a ? pos[b] : p0;
            p1 = tri[(t * 3) + 1] == a ? pos[b] : p1;
            p2 = tri[(t * 3) + 2] == a ? pos[b] : p2;
            Vector3 after = Vector3.Cross(p1 - p0, p2 - p0);
            float lb = before.Length(), la = after.Length();
            if (la < 1e-12f || lb < 1e-12f || Vector3.Dot(before, after) < 0.2f * la * lb)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Distance from a point to a triangle (Ericson, Real-Time Collision Detection, 5.1.5).</summary>
    internal static float PointTriangleDistance(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0 && d2 <= 0)
        {
            return Vector3.Distance(p, a);
        }

        Vector3 bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0 && d4 <= d3)
        {
            return Vector3.Distance(p, b);
        }

        float vc = (d1 * d4) - (d3 * d2);
        if (vc <= 0 && d1 >= 0 && d3 <= 0)
        {
            return Vector3.Distance(p, a + (d1 / (d1 - d3) * ab));
        }

        Vector3 cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0 && d5 <= d6)
        {
            return Vector3.Distance(p, c);
        }

        float vb = (d5 * d2) - (d1 * d6);
        if (vb <= 0 && d2 >= 0 && d6 <= 0)
        {
            return Vector3.Distance(p, a + (d2 / (d2 - d6) * ac));
        }

        float va = (d3 * d6) - (d5 * d4);
        if (va <= 0 && (d4 - d3) >= 0 && (d5 - d6) >= 0)
        {
            return Vector3.Distance(p, b + ((d4 - d3) / ((d4 - d3) + (d5 - d6)) * (c - b)));
        }

        float denom = 1f / (va + vb + vc);
        return Vector3.Distance(p, a + (ab * (vb * denom)) + (ac * (vc * denom)));
    }

    // a symmetric 4 × 4 error quadric, upper triangle, in doubles
    private readonly record struct Quadric(double A, double B, double C, double D, double E, double F, double G, double H, double I, double J)
    {
        public static Quadric Plane(Vector3 n, Vector3 p)
        {
            double a = n.X, b = n.Y, c = n.Z, d = -Vector3.Dot(n, p);
            return new Quadric(a * a, a * b, a * c, a * d, b * b, b * c, b * d, c * c, c * d, d * d);
        }

        public static Quadric operator +(Quadric x, Quadric y) =>
            new(x.A + y.A, x.B + y.B, x.C + y.C, x.D + y.D, x.E + y.E, x.F + y.F, x.G + y.G, x.H + y.H, x.I + y.I, x.J + y.J);

        public static Quadric operator *(Quadric x, double s) =>
            new(x.A * s, x.B * s, x.C * s, x.D * s, x.E * s, x.F * s, x.G * s, x.H * s, x.I * s, x.J * s);

        public double Eval(Vector3 v)
        {
            double x = v.X, y = v.Y, z = v.Z;
            return (A * x * x) + (2 * B * x * y) + (2 * C * x * z) + (2 * D * x) + (E * y * y) + (2 * F * y * z) + (2 * G * y) + (H * z * z) + (2 * I * z) + J;
        }
    }
}
