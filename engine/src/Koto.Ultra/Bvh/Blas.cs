using System.Numerics;

namespace Koto.Ultra.Bvh;

/// <summary>
/// One BVH node, laid out as the GPU will read it. An interior node's children sit at <see cref="First"/> and
/// <see cref="First"/> + 1; a leaf (<see cref="Count"/> &gt; 0) holds <see cref="Count"/> triangles starting at
/// <see cref="First"/> in the BVH's triangle order.
/// </summary>
/// <param name="Bounds">Box around everything below.</param>
/// <param name="First">Left child, or first triangle for a leaf.</param>
/// <param name="Count">Triangles in a leaf, 0 for an interior node.</param>
public readonly record struct BvhNode(Aabb Bounds, int First, int Count)
{
    /// <summary>Whether it holds triangles.</summary>
    public bool IsLeaf => Count > 0;
}

/// <summary>
/// A bottom-level acceleration structure: a BVH over one mesh's triangles, in object space. Built once with a binned
/// surface-area heuristic; when the mesh moves its vertices but keeps its triangles (skinning, a wobble, a squash),
/// <see cref="Refit"/> updates the boxes in place without rebuilding the tree. This is the CPU twin of what
/// wgpu's acceleration structure builds on the GPU, and the reference the Ultra passes' ray queries are checked against.
/// </summary>
public sealed class Blas
{
    /// <summary>Most triangles a leaf holds.</summary>
    public const int MaxLeaf = 4;

    /// <summary>Deepest a leaf sits; past it, splits fall back to the median, so a traversal stack of this size always fits.</summary>
    public const int MaxDepth = 96;

    private const int Bins = 12;

    // SAH costs, relative: one box test = 1, one triangle test = TriangleCost
    private const float TriangleCost = 1.2f;

    private readonly Vector3[] _positions;
    private readonly uint[] _indices;
    private int[] _order = [];
    private BvhNode[] _nodes = [];
    private int _nodeCount;

    /// <summary>Build a BVH over a mesh.</summary>
    /// <param name="positions">Vertex positions, object space.</param>
    /// <param name="indices">Triangles, three indices each.</param>
    public Blas(ReadOnlySpan<Vector3> positions, ReadOnlySpan<uint> indices)
    {
        if (indices.Length % 3 != 0)
        {
            throw new ArgumentException($"{indices.Length} indices is not whole triangles");
        }

        foreach (uint i in indices)
        {
            if (i >= positions.Length)
            {
                throw new ArgumentException($"index {i} past {positions.Length} vertices");
            }
        }

        _positions = positions.ToArray();
        _indices = indices.ToArray();
        Build();
    }

    /// <summary>Triangles.</summary>
    public int TriangleCount => _indices.Length / 3;

    /// <summary>The nodes; the root is node 0.</summary>
    public ReadOnlySpan<BvhNode> Nodes => _nodes.AsSpan(0, _nodeCount);

    /// <summary>The triangle order leaves index into.</summary>
    public ReadOnlySpan<int> TriangleOrder => _order;

    /// <summary>Box around the whole mesh, object space.</summary>
    public Aabb Bounds => _nodeCount == 0 ? Aabb.Empty : _nodes[0].Bounds;

    /// <summary>The vertex positions it holds.</summary>
    public ReadOnlySpan<Vector3> Positions => _positions;

    /// <summary>The triangles it holds.</summary>
    public ReadOnlySpan<uint> Indices => _indices;

    /// <summary>
    /// Move the vertices and refit every box bottom up, keeping the tree. Cheap (linear, no sorting) and right for
    /// motion that keeps triangles near their neighbours; a mesh torn far apart should be rebuilt instead.
    /// </summary>
    /// <param name="positions">The new positions, one for each vertex.</param>
    public void Refit(ReadOnlySpan<Vector3> positions)
    {
        if (positions.Length != _positions.Length)
        {
            throw new ArgumentException($"refit has {positions.Length} vertices, the mesh {_positions.Length}");
        }

        positions.CopyTo(_positions);

        // children always come after their parent, so a reverse walk sees both children first
        for (int n = _nodeCount - 1; n >= 0; n--)
        {
            BvhNode node = _nodes[n];
            Aabb b = Aabb.Empty;
            if (node.IsLeaf)
            {
                for (int k = 0; k < node.Count; k++)
                {
                    b = b.Union(TriangleBox(_order[node.First + k]));
                }
            }
            else
            {
                b = _nodes[node.First].Bounds.Union(_nodes[node.First + 1].Bounds);
            }

            _nodes[n] = node with { Bounds = b };
        }
    }

    /// <summary>The nearest triangle a ray hits, in object space.</summary>
    /// <param name="ray">The ray.</param>
    /// <param name="stats">Counts the work, when given.</param>
    public RayHit Intersect(Ray ray, TraversalStats? stats = null) => Trace(ray, false, stats);

    /// <summary>Whether anything blocks a ray before its <see cref="Ray.TMax"/>: a shadow ray, which stops at the first hit.</summary>
    /// <param name="ray">The ray.</param>
    /// <param name="stats">Counts the work, when given.</param>
    public bool Occluded(Ray ray, TraversalStats? stats = null) => Trace(ray, true, stats).IsHit;

    /// <summary>The same test without the BVH: every triangle. The reference the bars compare against.</summary>
    /// <param name="ray">The ray.</param>
    public RayHit IntersectBruteForce(Ray ray)
    {
        RayHit best = RayHit.None with { T = ray.TMax };
        for (int t = 0; t < TriangleCount; t++)
        {
            if (TriangleHit(ray, t, best.T, out float d, out float u, out float v))
            {
                best = new RayHit(d, t, u, v);
            }
        }

        return best.IsHit ? best : RayHit.None;
    }

    /// <summary>
    /// Möller–Trumbore: whether a ray crosses a triangle nearer than <paramref name="tMax"/>, from either side.
    /// Hits exactly at the origin don't count, so a ray leaving a surface does not hit the surface it left.
    /// </summary>
    internal bool TriangleHit(Ray ray, int tri, float tMax, out float t, out float u, out float v)
    {
        t = u = v = 0;
        Vector3 a = _positions[_indices[tri * 3]], b = _positions[_indices[(tri * 3) + 1]], c = _positions[_indices[(tri * 3) + 2]];
        Vector3 e1 = b - a, e2 = c - a;
        Vector3 p = Vector3.Cross(ray.Direction, e2);
        float det = Vector3.Dot(e1, p);
        if (MathF.Abs(det) < 1e-12f)
        {
            return false;
        }

        float inv = 1f / det;
        Vector3 s = ray.Origin - a;
        u = Vector3.Dot(s, p) * inv;
        if (u < 0 || u > 1)
        {
            return false;
        }

        Vector3 q = Vector3.Cross(s, e1);
        v = Vector3.Dot(ray.Direction, q) * inv;
        if (v < 0 || u + v > 1)
        {
            return false;
        }

        t = Vector3.Dot(e2, q) * inv;
        return t > 0 && t < tMax;
    }

    private RayHit Trace(Ray ray, bool anyHit, TraversalStats? stats)
    {
        if (_nodeCount == 0)
        {
            return RayHit.None;
        }

        Vector3 inv = ray.InvDirection;
        RayHit best = RayHit.None with { T = ray.TMax };
        Span<int> stack = stackalloc int[MaxDepth + 1];
        int sp = 0;
        stack[sp++] = 0;
        long boxes = 0, tris = 0;
        while (sp > 0)
        {
            BvhNode node = _nodes[stack[--sp]];
            boxes++;
            if (node.Bounds.Enter(ray.Origin, inv, best.T) == float.PositiveInfinity)
            {
                continue;
            }

            if (node.IsLeaf)
            {
                for (int k = 0; k < node.Count; k++)
                {
                    int tri = _order[node.First + k];
                    tris++;
                    if (TriangleHit(ray, tri, best.T, out float t, out float u, out float v))
                    {
                        best = new RayHit(t, tri, u, v);
                        if (anyHit)
                        {
                            sp = 0;
                            break;
                        }
                    }
                }

                continue;
            }

            // visit the nearer child first so the far one is often culled by the shortened ray
            float dl = _nodes[node.First].Bounds.Enter(ray.Origin, inv, best.T);
            float dr = _nodes[node.First + 1].Bounds.Enter(ray.Origin, inv, best.T);
            boxes += 2;
            (int near, int far, float dn, float df) = dl <= dr
                ? (node.First, node.First + 1, dl, dr)
                : (node.First + 1, node.First, dr, dl);
            if (df != float.PositiveInfinity)
            {
                stack[sp++] = far;
            }

            if (dn != float.PositiveInfinity)
            {
                stack[sp++] = near;
            }
        }

        if (stats != null)
        {
            stats.BoxTests += boxes;
            stats.TriangleTests += tris;
        }

        return best.IsHit ? best : RayHit.None;
    }

    private Aabb TriangleBox(int tri) =>
        Aabb.Empty.Grow(_positions[_indices[tri * 3]]).Grow(_positions[_indices[(tri * 3) + 1]]).Grow(_positions[_indices[(tri * 3) + 2]]);

    private void Build()
    {
        int n = TriangleCount;
        _order = new int[n];
        var boxes = new Aabb[n];
        var centers = new Vector3[n];
        for (int t = 0; t < n; t++)
        {
            _order[t] = t;
            boxes[t] = TriangleBox(t);
            centers[t] = boxes[t].Center;
        }

        _nodes = new BvhNode[System.Math.Max(1, (2 * n) - 1)];
        _nodeCount = 0;
        if (n == 0)
        {
            return;
        }

        _nodes[_nodeCount++] = default;
        var work = new Stack<(int Node, int First, int Count, int Depth)>();
        work.Push((0, 0, n, 0));
        while (work.Count > 0)
        {
            (int node, int first, int count, int depth) = work.Pop();
            Aabb bounds = Aabb.Empty, cbounds = Aabb.Empty;
            for (int k = first; k < first + count; k++)
            {
                bounds = bounds.Union(boxes[_order[k]]);
                cbounds = cbounds.Grow(centers[_order[k]]);
            }

            int axis = 0;
            float pos = float.NaN;
            int split = count <= 1 ? -1 : FindSplit(first, count, bounds, cbounds, boxes, centers, out axis, out pos);
            if (split >= 0 && depth >= MaxDepth - 8)
            {
                pos = float.NaN;
            }

            if (split < 0)
            {
                _nodes[node] = new BvhNode(bounds, first, count);
                continue;
            }

            // partition by the chosen plane (bin boundary); a degenerate split falls back to the median by index
            int mid = Partition(first, count, centers, axis, pos);
            if (mid == first || mid == first + count)
            {
                mid = first + (count / 2);
            }

            int left = _nodeCount;
            _nodeCount += 2;
            _nodes[node] = new BvhNode(bounds, left, 0);
            work.Push((left + 1, mid, first + count - mid, depth + 1));
            work.Push((left, first, mid - first, depth + 1));
        }
    }

    // binned SAH; returns -1 when a leaf is cheaper (or forced, at MaxLeaf and below with no useful split)
    private int FindSplit(int first, int count, Aabb bounds, Aabb cbounds, Aabb[] boxes, Vector3[] centers, out int bestAxis, out float bestPos)
    {
        bestAxis = -1;
        bestPos = 0;
        float bestCost = float.PositiveInfinity;
        Span<int> binCount = stackalloc int[Bins];
        var binBox = new Aabb[Bins];
        Span<float> rightArea = stackalloc float[Bins];
        Span<int> rightCount = stackalloc int[Bins];
        for (int axis = 0; axis < 3; axis++)
        {
            float lo = Get(cbounds.Min, axis), hi = Get(cbounds.Max, axis);
            if (hi - lo < 1e-9f)
            {
                continue;
            }

            binCount.Clear();
            Array.Fill(binBox, Aabb.Empty);
            float scale = Bins / (hi - lo);
            for (int k = first; k < first + count; k++)
            {
                int b = System.Math.Min(Bins - 1, (int)((Get(centers[_order[k]], axis) - lo) * scale));
                binCount[b]++;
                binBox[b] = binBox[b].Union(boxes[_order[k]]);
            }

            Aabb acc = Aabb.Empty;
            int c = 0;
            for (int b = Bins - 1; b > 0; b--)
            {
                acc = acc.Union(binBox[b]);
                c += binCount[b];
                rightArea[b] = acc.HalfArea;
                rightCount[b] = c;
            }

            acc = Aabb.Empty;
            c = 0;
            for (int b = 0; b < Bins - 1; b++)
            {
                acc = acc.Union(binBox[b]);
                c += binCount[b];
                float cost = (acc.HalfArea * c) + (rightArea[b + 1] * rightCount[b + 1]);
                if (c > 0 && rightCount[b + 1] > 0 && cost < bestCost)
                {
                    bestCost = cost;
                    bestAxis = axis;
                    bestPos = lo + ((b + 1) / scale);
                }
            }
        }

        float area = bounds.HalfArea;
        float leafCost = count * TriangleCost;
        float splitCost = area > 0 ? 1f + (TriangleCost * bestCost / area) : float.PositiveInfinity;
        if (bestAxis < 0)
        {
            // every centre in one spot: split by index if the leaf would be too big
            if (count > MaxLeaf)
            {
                bestAxis = 0;
                bestPos = float.NaN;
                return 0;
            }

            return -1;
        }

        return count <= MaxLeaf && leafCost <= splitCost ? -1 : 0;
    }

    private int Partition(int first, int count, Vector3[] centers, int axis, float pos)
    {
        if (float.IsNaN(pos))
        {
            return first + (count / 2);
        }

        int i = first, j = first + count - 1;
        while (i <= j)
        {
            if (Get(centers[_order[i]], axis) < pos)
            {
                i++;
            }
            else
            {
                (_order[i], _order[j]) = (_order[j], _order[i]);
                j--;
            }
        }

        return i;
    }

    private static float Get(Vector3 v, int axis) => axis switch { 0 => v.X, 1 => v.Y, _ => v.Z };
}
