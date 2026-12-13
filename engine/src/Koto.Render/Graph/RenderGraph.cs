namespace Koto.Render.Graph;

/// <summary>What a graph resource is.</summary>
public enum ResourceKind
{
    /// <summary>An image: a render target, a depth buffer, a shadow map array.</summary>
    Texture,

    /// <summary>A GPU buffer, such as the cluster light lists.</summary>
    Buffer,
}

/// <summary>Texel formats the renderer's graph images use.</summary>
public enum PixelFormat
{
    /// <summary>Not an image.</summary>
    None,

    /// <summary>8 bits per channel, display encoded (the final frame).</summary>
    Rgba8,

    /// <summary>Half floats per channel: the HDR scene colour and bloom chain.</summary>
    Rgba16Float,

    /// <summary>One float channel.</summary>
    R32Float,

    /// <summary>32-bit float depth.</summary>
    Depth32,
}

/// <summary>The shape of a graph resource. Two transients can share memory only when their shapes are equal.</summary>
/// <param name="Kind">Texture or buffer.</param>
/// <param name="Width">Pixels (textures).</param>
/// <param name="Height">Pixels (textures).</param>
/// <param name="Layers">Array layers (textures), 1 for a plain image.</param>
/// <param name="Format">Texel format (textures).</param>
/// <param name="Size">Bytes (buffers).</param>
public sealed record ResourceDesc(ResourceKind Kind, int Width, int Height, int Layers, PixelFormat Format, long Size)
{
    /// <summary>A 2D image (or an array of them).</summary>
    /// <param name="width">Pixels.</param>
    /// <param name="height">Pixels.</param>
    /// <param name="format">Texel format.</param>
    /// <param name="layers">Array layers.</param>
    public static ResourceDesc Texture(int width, int height, PixelFormat format, int layers = 1) =>
        new(ResourceKind.Texture, System.Math.Max(1, width), System.Math.Max(1, height), System.Math.Max(1, layers), format, 0);

    /// <summary>A buffer of a size.</summary>
    /// <param name="size">Bytes.</param>
    public static ResourceDesc Buffer(long size) => new(ResourceKind.Buffer, 0, 0, 0, PixelFormat.None, size);

    /// <summary>Bytes of GPU memory it takes.</summary>
    public long Bytes => Kind == ResourceKind.Buffer ? Size : (long)Width * Height * Layers * Format switch
    {
        PixelFormat.Rgba16Float => 8,
        PixelFormat.None => 0,
        _ => 4,
    };
}

/// <summary>A resource of one graph, named by its index.</summary>
/// <param name="Index">Its index in the graph.</param>
public readonly record struct ResourceHandle(int Index);

/// <summary>Why a graph cannot be built or a pass touched what it didn't declare.</summary>
/// <param name="message">What went wrong.</param>
public sealed class RenderGraphException(string message) : Exception(message);

/// <summary>What a pass declares while the graph is set up: what it creates, reads and writes.</summary>
public sealed class PassBuilder
{
    private readonly RenderGraph graph;
    private readonly RenderGraph.PassNode node;

    internal PassBuilder(RenderGraph graph, RenderGraph.PassNode node)
    {
        this.graph = graph;
        this.node = node;
    }

    /// <summary>A new transient image or buffer, alive only while some pass uses it. The pass writes it.</summary>
    /// <param name="name">Its name in reports.</param>
    /// <param name="desc">Its shape.</param>
    public ResourceHandle Create(string name, ResourceDesc desc)
    {
        ResourceHandle h = graph.AddResource(name, desc, imported: false, output: false);
        return Write(h);
    }

    /// <summary>The pass reads this resource (as a texture, a buffer, or a read-only depth attachment).</summary>
    /// <param name="h">The resource.</param>
    public ResourceHandle Read(ResourceHandle h)
    {
        graph.Check(h);
        if (!node.Reads.Contains(h.Index))
        {
            node.Reads.Add(h.Index);
        }

        return h;
    }

    /// <summary>The pass writes this resource. To keep what was there (load, blend), read it too.</summary>
    /// <param name="h">The resource.</param>
    public ResourceHandle Write(ResourceHandle h)
    {
        graph.Check(h);
        if (!node.Writes.Contains(h.Index))
        {
            node.Writes.Add(h.Index);
        }

        return h;
    }

    /// <summary>Keep this pass even if nothing reads what it writes (a readback, a timestamp).</summary>
    public void SideEffect() => node.SideEffect = true;
}

/// <summary>What a pass may touch while it runs: only the resources it declared.</summary>
public sealed class PassContext
{
    private readonly CompiledGraph compiled;
    private readonly RenderGraph.PassNode node;
    private readonly Func<int, ResourceDesc, object> physical;

    internal PassContext(CompiledGraph compiled, RenderGraph.PassNode node, Func<int, ResourceDesc, object> physical)
    {
        this.compiled = compiled;
        this.node = node;
        this.physical = physical;
    }

    /// <summary>The pass's name.</summary>
    public string Pass => node.Name;

    /// <summary>The GPU object behind a resource this pass declared. Touching anything else throws: that is the
    /// debug check that keeps the graph's ordering and memory sharing honest.</summary>
    /// <typeparam name="T">The object's type, as the executor made it.</typeparam>
    /// <param name="h">The resource.</param>
    public T Get<T>(ResourceHandle h)
    {
        if (!node.Reads.Contains(h.Index) && !node.Writes.Contains(h.Index))
        {
            string name = h.Index >= 0 && h.Index < compiled.Resources.Count ? compiled.Resources[h.Index].Name : $"#{h.Index}";
            throw new RenderGraphException($"pass {node.Name} touched {name}, which it did not declare");
        }

        return (T)physical(h.Index, compiled.Resources[h.Index].Desc);
    }

    /// <summary>The shape of a resource this pass declared.</summary>
    /// <param name="h">The resource.</param>
    public ResourceDesc Desc(ResourceHandle h) => compiled.Resources[h.Index].Desc;
}

/// <summary>
/// A frame's plan. Passes declare what they read and write; <see cref="Compile"/> drops every pass whose output
/// nothing needs, orders the rest, works out how long each transient lives, and lets transients that are never alive
/// at once share one physical resource. Passes run in the order they were added (a pass can only read what an
/// earlier pass wrote), minus the culled ones, so the same setup always gives the same plan.
/// </summary>
public sealed class RenderGraph
{
    private readonly List<ResourceNode> resources = [];
    private readonly List<PassNode> passes = [];

    /// <summary>Bring in a resource the graph does not own, such as the window's image or a persistent buffer.</summary>
    /// <param name="name">Its name in reports.</param>
    /// <param name="desc">Its shape.</param>
    /// <param name="output">Whether it is a result of the frame: passes that feed it are kept.</param>
    public ResourceHandle Import(string name, ResourceDesc desc, bool output = true) => AddResource(name, desc, imported: true, output);

    /// <summary>Add a pass.</summary>
    /// <param name="name">Its name in reports.</param>
    /// <param name="setup">Declares what it creates, reads and writes; runs now.</param>
    /// <param name="execute">Records the pass's GPU work; runs when the compiled graph runs, if the pass was kept.</param>
    public void AddPass(string name, Action<PassBuilder> setup, Action<PassContext> execute)
    {
        var node = new PassNode(name, execute);
        passes.Add(node);
        setup(new PassBuilder(this, node));
        if (node.Writes.Count == 0 && !node.SideEffect)
        {
            throw new RenderGraphException($"pass {name} writes nothing; declare what it writes, or mark it SideEffect");
        }
    }

    /// <summary>Plan the frame: cull, order, find lifetimes, share memory.</summary>
    public CompiledGraph Compile()
    {
        // who wrote each resource last, as passes were added: a read depends on that writer
        var lastWriter = new int[resources.Count];
        Array.Fill(lastWriter, -1);
        var deps = new List<int>[passes.Count];
        for (int p = 0; p < passes.Count; p++)
        {
            PassNode n = passes[p];
            deps[p] = [];
            foreach (int r in n.Reads)
            {
                if (lastWriter[r] < 0)
                {
                    if (!resources[r].Imported)
                    {
                        throw new RenderGraphException($"pass {n.Name} reads {resources[r].Name} before any pass writes it");
                    }

                    continue;
                }

                deps[p].Add(lastWriter[r]);
            }

            foreach (int r in n.Writes)
            {
                lastWriter[r] = p;
            }
        }

        // keep: passes with side effects, the last writer of each output, and everything they read from
        var keep = new bool[passes.Count];
        var stack = new Stack<int>();
        for (int p = 0; p < passes.Count; p++)
        {
            if (passes[p].SideEffect)
            {
                stack.Push(p);
            }
        }

        for (int r = 0; r < resources.Count; r++)
        {
            if (resources[r].Output && lastWriter[r] >= 0)
            {
                stack.Push(lastWriter[r]);
            }
        }

        while (stack.Count > 0)
        {
            int p = stack.Pop();
            if (keep[p])
            {
                continue;
            }

            keep[p] = true;
            foreach (int d in deps[p])
            {
                stack.Push(d);
            }
        }

        var order = new List<PassNode>();
        var culled = new List<string>();
        for (int p = 0; p < passes.Count; p++)
        {
            if (keep[p])
            {
                order.Add(passes[p]);
            }
            else
            {
                culled.Add(passes[p].Name);
            }
        }

        // lifetimes over the kept order
        var first = new int[resources.Count];
        var last = new int[resources.Count];
        Array.Fill(first, -1);
        Array.Fill(last, -1);
        for (int i = 0; i < order.Count; i++)
        {
            foreach (int r in order[i].Reads.Concat(order[i].Writes))
            {
                if (first[r] < 0)
                {
                    first[r] = i;
                }

                last[r] = System.Math.Max(last[r], i);
            }
        }

        // share: a transient takes the first slot of the same shape that is free before it starts
        var slotOf = new int[resources.Count];
        Array.Fill(slotOf, -1);
        var slots = new List<(ResourceDesc Desc, int FreeAfter)>();
        foreach (int r in Enumerable.Range(0, resources.Count).Where(r => !resources[r].Imported && first[r] >= 0).OrderBy(r => first[r]).ThenBy(r => r))
        {
            int found = -1;
            for (int s = 0; s < slots.Count; s++)
            {
                if (slots[s].Desc == resources[r].Desc && slots[s].FreeAfter < first[r])
                {
                    found = s;
                    break;
                }
            }

            if (found < 0)
            {
                found = slots.Count;
                slots.Add((resources[r].Desc, last[r]));
            }
            else
            {
                slots[found] = (resources[r].Desc, last[r]);
            }

            slotOf[r] = found;
        }

        var infos = resources.Select((n, i) => new ResourceInfo(n.Name, n.Desc, n.Imported, n.Output, first[i], last[i], slotOf[i])).ToList();
        return new CompiledGraph(order, culled, infos, [.. slots.Select(s => s.Desc)]);
    }

    internal ResourceHandle AddResource(string name, ResourceDesc desc, bool imported, bool output)
    {
        resources.Add(new ResourceNode(name, desc, imported, output));
        return new ResourceHandle(resources.Count - 1);
    }

    internal void Check(ResourceHandle h)
    {
        if (h.Index < 0 || h.Index >= resources.Count)
        {
            throw new RenderGraphException($"resource #{h.Index} is not in this graph");
        }
    }

    internal sealed record ResourceNode(string Name, ResourceDesc Desc, bool Imported, bool Output);

    internal sealed class PassNode(string name, Action<PassContext> execute)
    {
        public string Name { get; } = name;

        public Action<PassContext> Execute { get; } = execute;

        public List<int> Reads { get; } = [];

        public List<int> Writes { get; } = [];

        public bool SideEffect { get; set; }
    }
}

/// <summary>A resource as the plan sees it.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Desc">Its shape.</param>
/// <param name="Imported">Owned outside the graph.</param>
/// <param name="Output">A result of the frame.</param>
/// <param name="FirstPass">Index in the kept order of the first pass that touches it, or -1 when none does.</param>
/// <param name="LastPass">Index of the last pass that touches it, or -1.</param>
/// <param name="Slot">The physical slot a transient lives in, or -1 (imported, or unused).</param>
public sealed record ResourceInfo(string Name, ResourceDesc Desc, bool Imported, bool Output, int FirstPass, int LastPass, int Slot);

/// <summary>The planned frame: kept passes in order, what was culled, and where each transient lives.</summary>
public sealed class CompiledGraph
{
    private readonly List<RenderGraph.PassNode> order;

    internal CompiledGraph(List<RenderGraph.PassNode> order, List<string> culled, List<ResourceInfo> resources, List<ResourceDesc> slots)
    {
        this.order = order;
        Culled = culled;
        Resources = resources;
        Slots = slots;
    }

    /// <summary>The passes that run, in order.</summary>
    public IReadOnlyList<string> Passes => [.. order.Select(p => p.Name)];

    /// <summary>The passes dropped because nothing needed what they wrote.</summary>
    public IReadOnlyList<string> Culled { get; }

    /// <summary>Every resource, by handle index.</summary>
    public IReadOnlyList<ResourceInfo> Resources { get; }

    /// <summary>The physical transients the frame needs, by slot.</summary>
    public IReadOnlyList<ResourceDesc> Slots { get; }

    /// <summary>Bytes the transients would take with no sharing.</summary>
    public long TransientBytes => Resources.Where(r => r.Slot >= 0).Sum(r => r.Desc.Bytes);

    /// <summary>Bytes they take with sharing.</summary>
    public long PhysicalBytes => Slots.Sum(s => s.Bytes);

    /// <summary>The passes each pass reads from or writes, as declared (for reports and the debug check).</summary>
    /// <param name="pass">A kept pass's name.</param>
    public (IReadOnlyList<string> Reads, IReadOnlyList<string> Writes) Declared(string pass)
    {
        RenderGraph.PassNode n = order.First(p => p.Name == pass);
        return ([.. n.Reads.Select(r => Resources[r].Name)], [.. n.Writes.Select(r => Resources[r].Name)]);
    }

    /// <summary>Run the kept passes in order.</summary>
    /// <param name="physical">Gives the GPU object for a resource: its handle index and shape. Transients are
    /// looked up by <see cref="ResourceInfo.Slot"/>, so resources sharing a slot get the same object.</param>
    public void Execute(Func<int, ResourceDesc, object> physical)
    {
        foreach (RenderGraph.PassNode p in order)
        {
            p.Execute(new PassContext(this, p, physical));
        }
    }
}
