using System.Numerics;

namespace Koto.Ultra.Bvh;

/// <summary>What the acceleration structures cost so far: the numbers the "what does a dig cost?" check reads.</summary>
public sealed class AccelStats
{
    /// <summary>Bottom-level builds (a new or replaced mesh).</summary>
    public int BlasBuilds { get; internal set; }

    /// <summary>Triangles those builds covered.</summary>
    public long TrianglesBuilt { get; internal set; }

    /// <summary>Bottom-level refits (a mesh that moved its vertices).</summary>
    public int BlasRefits { get; internal set; }

    /// <summary>Top-level rebuilds (any instance or mesh changed since the last commit).</summary>
    public int TlasBuilds { get; internal set; }
}

/// <summary>
/// A scene's two-level acceleration structure, as ray queries see it. Each mesh has its own bottom-level BVH (BLAS);
/// instances place meshes in the world, and a small top-level BVH (TLAS) over the instances' boxes is rebuilt on
/// <see cref="Commit"/> when anything changed. That is how Koto keeps rays cheap to update:
/// <list type="bullet">
/// <item>static land and props build their BLAS once;</item>
/// <item>moving things change only their instance transform (no BLAS work at all);</item>
/// <item>deforming things refit their BLAS (<see cref="Deform"/>);</item>
/// <item>dug or filled land replaces only the chunks that changed (<see cref="SetMesh"/> on those chunks).</item>
/// </list>
/// </summary>
public sealed class AccelScene
{
    private readonly Dictionary<string, Blas> _meshes = new(StringComparer.Ordinal);
    private readonly List<Instance?> _instances = [];
    private (Aabb Box, int Instance)[] _tlasItems = [];
    private BvhNode[] _tlas = [];
    private bool _dirty;

    /// <summary>Its costs so far.</summary>
    public AccelStats Stats { get; } = new();

    /// <summary>The top-level nodes after the last commit; leaves hold one instance each, indexed into <see cref="TlasInstanceOrder"/>.</summary>
    public ReadOnlySpan<BvhNode> TlasNodes => _tlas;

    /// <summary>The instance order the top-level leaves index into.</summary>
    public IEnumerable<int> TlasInstanceOrder => _tlasItems.Select(i => i.Instance);

    /// <summary>Whether changes are waiting for <see cref="Commit"/>.</summary>
    public bool IsDirty => _dirty;

    /// <summary>A mesh's BLAS.</summary>
    /// <param name="id">Its id.</param>
    public Blas Mesh(string id) => _meshes[id];

    /// <summary>Add a mesh, or replace one (a chunk of land that was dug): builds its BLAS.</summary>
    /// <param name="id">Its id, such as a GUID or a chunk's coordinates.</param>
    /// <param name="positions">Vertex positions, object space.</param>
    /// <param name="indices">Triangles.</param>
    public void SetMesh(string id, ReadOnlySpan<Vector3> positions, ReadOnlySpan<uint> indices)
    {
        var blas = new Blas(positions, indices);
        _meshes[id] = blas;
        Stats.BlasBuilds++;
        Stats.TrianglesBuilt += blas.TriangleCount;
        _dirty = true;
    }

    /// <summary>Move a mesh's vertices, keeping its triangles: refits its BLAS.</summary>
    /// <param name="id">Its id.</param>
    /// <param name="positions">New positions.</param>
    public void Deform(string id, ReadOnlySpan<Vector3> positions)
    {
        _meshes[id].Refit(positions);
        Stats.BlasRefits++;
        _dirty = true;
    }

    /// <summary>Place a mesh in the world.</summary>
    /// <param name="mesh">Mesh id.</param>
    /// <param name="transform">Object to world.</param>
    /// <returns>The instance's handle.</returns>
    public int AddInstance(string mesh, Matrix4x4 transform)
    {
        if (!_meshes.ContainsKey(mesh))
        {
            throw new KeyNotFoundException($"no mesh {mesh}");
        }

        _instances.Add(Instance.Make(mesh, transform));
        _dirty = true;
        return _instances.Count - 1;
    }

    /// <summary>Move an instance.</summary>
    /// <param name="instance">Its handle.</param>
    /// <param name="transform">Object to world.</param>
    public void MoveInstance(int instance, Matrix4x4 transform)
    {
        Instance i = _instances[instance] ?? throw new KeyNotFoundException($"instance {instance} was removed");
        _instances[instance] = Instance.Make(i.Mesh, transform);
        _dirty = true;
    }

    /// <summary>Take an instance out. Its handle is not reused.</summary>
    /// <param name="instance">Its handle.</param>
    public void RemoveInstance(int instance)
    {
        _instances[instance] = null;
        _dirty = true;
    }

    /// <summary>Rebuild the top level if anything changed. Rays see the scene as of the last commit.</summary>
    public void Commit()
    {
        if (!_dirty)
        {
            return;
        }

        var items = new List<(Aabb, int)>();
        for (int i = 0; i < _instances.Count; i++)
        {
            if (_instances[i] is { } inst)
            {
                items.Add((_meshes[inst.Mesh].Bounds.Transform(inst.ToWorld), i));
            }
        }

        _tlasItems = [.. items];
        var nodes = new List<BvhNode>();
        if (_tlasItems.Length > 0)
        {
            nodes.Add(default);
            BuildTop(nodes, 0, 0, _tlasItems.Length);
        }

        _tlas = [.. nodes];
        Stats.TlasBuilds++;
        _dirty = false;
    }

    /// <summary>The nearest hit in the world.</summary>
    /// <param name="ray">World-space ray.</param>
    /// <param name="stats">Counts the work, when given.</param>
    public RayHit Intersect(Ray ray, TraversalStats? stats = null) => Trace(ray, false, stats);

    /// <summary>Whether anything in the world blocks a ray: a shadow ray.</summary>
    /// <param name="ray">World-space ray.</param>
    /// <param name="stats">Counts the work, when given.</param>
    public bool Occluded(Ray ray, TraversalStats? stats = null) => Trace(ray, true, stats).IsHit;

    private RayHit Trace(Ray ray, bool anyHit, TraversalStats? stats)
    {
        if (_dirty)
        {
            throw new InvalidOperationException("the scene changed since its last Commit");
        }

        if (_tlas.Length == 0)
        {
            return RayHit.None;
        }

        Vector3 inv = ray.InvDirection;
        RayHit best = RayHit.None with { T = ray.TMax };
        var stack = new Stack<int>();
        stack.Push(0);
        while (stack.Count > 0)
        {
            BvhNode node = _tlas[stack.Pop()];
            if (stats != null)
            {
                stats.BoxTests++;
            }

            if (node.Bounds.Enter(ray.Origin, inv, best.T) == float.PositiveInfinity)
            {
                continue;
            }

            if (!node.IsLeaf)
            {
                stack.Push(node.First + 1);
                stack.Push(node.First);
                continue;
            }

            int id = _tlasItems[node.First].Instance;
            Instance inst = _instances[id]!;

            // the ray goes into object space with the same parameter t, since the map is affine
            var local = new Ray(Vector3.Transform(ray.Origin, inst.ToObject), Vector3.TransformNormal(ray.Direction, inst.ToObject), best.T);
            Blas blas = _meshes[inst.Mesh];
            RayHit h = anyHit ? (blas.Occluded(local, stats) ? new RayHit(0, 0, 0, 0) : RayHit.None) : blas.Intersect(local, stats);
            if (h.IsHit)
            {
                best = h with { Instance = id };
                if (anyHit)
                {
                    return best;
                }
            }
        }

        return best.IsHit ? best : RayHit.None;
    }

    // median split on the longest axis of the instances' centres: instance counts are small, and this is quick to redo every frame
    private void BuildTop(List<BvhNode> nodes, int node, int first, int count)
    {
        Aabb bounds = Aabb.Empty, cb = Aabb.Empty;
        for (int k = first; k < first + count; k++)
        {
            bounds = bounds.Union(_tlasItems[k].Box);
            cb = cb.Grow(_tlasItems[k].Box.Center);
        }

        if (count == 1)
        {
            nodes[node] = new BvhNode(bounds, first, 1);
            return;
        }

        Vector3 e = cb.Extent;
        int axis = e.X >= e.Y && e.X >= e.Z ? 0 : (e.Y >= e.Z ? 1 : 2);
        Array.Sort(_tlasItems, first, count, Comparer<(Aabb Box, int Instance)>.Create((a, b) =>
        {
            int c = Axis(a.Box.Center, axis).CompareTo(Axis(b.Box.Center, axis));
            return c != 0 ? c : a.Instance.CompareTo(b.Instance);
        }));
        int half = count / 2;
        int left = nodes.Count;
        nodes.Add(default);
        nodes.Add(default);
        nodes[node] = new BvhNode(bounds, left, 0);
        BuildTop(nodes, left, first, half);
        BuildTop(nodes, left + 1, first + half, count - half);
    }

    private static float Axis(Vector3 v, int a) => a switch { 0 => v.X, 1 => v.Y, _ => v.Z };

    private sealed record Instance(string Mesh, Matrix4x4 ToWorld, Matrix4x4 ToObject)
    {
        public static Instance Make(string mesh, Matrix4x4 toWorld)
        {
            if (!Matrix4x4.Invert(toWorld, out Matrix4x4 inv))
            {
                throw new ArgumentException("an instance's transform must be invertible");
            }

            return new Instance(mesh, toWorld, inv);
        }
    }
}
