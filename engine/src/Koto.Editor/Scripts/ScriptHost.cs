using System.Reflection;
using System.Runtime.Loader;
using Koto.Editor.Model;
using Koto.Runtime;

namespace Koto.Editor.Scripts;

/// <summary>
/// A loaded copy of the game's scripts: a collectible load context holding the compiled assembly, and the module made
/// from it. Disposing unloads the context; it is really freed once nothing holds a reference into it.
/// </summary>
public sealed class ScriptLoad : IDisposable
{
    private ScriptContext? context;

    internal ScriptLoad(ScriptContext context, IGameModule module, int generation, Koto.NetPlay.KotoNetGameAttribute? netGame)
    {
        this.context = context;
        Module = module;
        Generation = generation;
        NetGame = netGame;
    }

    /// <summary>The game's module, from this load.</summary>
    public IGameModule Module { get; private set; }

    /// <summary>The game's multiplayer kit and the scene component it plays, when the scripts name one.</summary>
    public Koto.NetPlay.KotoNetGameAttribute? NetGame { get; private set; }

    /// <summary>Which successful compile this is.</summary>
    public int Generation { get; }

    /// <summary>Unload the context.</summary>
    public void Dispose()
    {
        context?.Unload();
        context = null;
        Module = null!;
        NetGame = null;
    }
}

/// <summary>A collectible load context for one compile of the scripts. The engine and base library come from the editor's.</summary>
/// <param name="name">Its name.</param>
internal sealed class ScriptContext(string name) : AssemblyLoadContext(name, isCollectible: true)
{
    protected override Assembly? Load(AssemblyName assemblyName) => null;
}

/// <summary>
/// The game's scripts in the editor: compiled with Roslyn (<see cref="ScriptCompiler"/>), loaded into a fresh
/// collectible <see cref="AssemblyLoadContext"/> each time play starts or a reload swaps code in, and unloaded after.
/// It counts the load contexts still alive, so one that never unloads (a leak: an event, static cache or delegate
/// still pointing into old code) shows at once.
/// </summary>
public sealed class ScriptHost
{
    private readonly EditorLog log;
    private readonly List<WeakReference> contexts = [];
    private byte[]? image;
    private byte[]? pdb;
    private string stamp = "";

    /// <summary>Scripts for a project.</summary>
    /// <param name="csproj">The scripts project file (full path), or null when the project has none.</param>
    /// <param name="log">The log.</param>
    public ScriptHost(string? csproj, EditorLog log)
    {
        this.log = log;
        Project = csproj is not null && File.Exists(csproj) ? csproj : null;
        Folder = Project is null ? null : Path.GetDirectoryName(Project);
        AssemblyName = Project is null ? "" : ScriptCompiler.AssemblyName(Project);
    }

    /// <summary>The scripts project file, or null when the project has no scripts.</summary>
    public string? Project { get; }

    /// <summary>The scripts folder, or null.</summary>
    public string? Folder { get; }

    /// <summary>The assembly's name.</summary>
    public string AssemblyName { get; }

    /// <summary>The last compile, good or bad, or null before the first.</summary>
    public ScriptBuild? Last { get; private set; }

    /// <summary>How many compiles have succeeded.</summary>
    public int Generation { get; private set; }

    /// <summary>The module type the last good compile names, or null.</summary>
    public string? ModuleType { get; private set; }

    /// <summary>Whether a source file changed since the last good compile.</summary>
    public bool Stale => Folder is not null && (image is null || Stamp() != stamp);

    /// <summary>Compile the scripts now. A failed compile keeps the last good one.</summary>
    /// <returns>The result.</returns>
    public ScriptBuild Compile()
    {
        string folder = Folder ?? throw new InvalidOperationException("the project names no scripts project (\"scripts\" in the .kotoproj)");
        string now = Stamp();
        ScriptBuild b = ScriptCompiler.Compile(folder, AssemblyName);
        Last = b;
        if (!b.Ok)
        {
            log.Error("scripts", $"compile failed ({b.Errors.Count()} errors); keeping the last good scripts. First: {b.Errors.First()}");
            return b;
        }

        if (b.ModuleType is null)
        {
            log.Warn("scripts", "compiled, but no [assembly: KotoGameModule(typeof(...))] names the game's module");
        }

        image = b.Image;
        pdb = b.Pdb;
        stamp = now;
        ModuleType = b.ModuleType;
        Generation++;
        log.Info("scripts", $"compiled {b.Files} files in {b.Took.TotalMilliseconds:0} ms (generation {Generation}{(b.Diagnostics.Count > 0 ? $", {b.Diagnostics.Count} warnings" : "")})");
        return b;
    }

    /// <summary>Compile when a source changed since the last good compile. Throws when the scripts do not compile.</summary>
    public void EnsureCompiled()
    {
        if (Stale && !Compile().Ok && image is null)
        {
            throw new InvalidOperationException($"the scripts do not compile: {Last!.Errors.First()}");
        }
    }

    /// <summary>Load the last good compile into a new collectible context and make its module.</summary>
    /// <returns>The load; dispose it to unload.</returns>
    public ScriptLoad Load()
    {
        byte[] img = image ?? throw new InvalidOperationException("the scripts have not compiled yet");
        var ctx = new ScriptContext($"{AssemblyName}#{Generation}");
        lock (contexts)
        {
            contexts.Add(new WeakReference(ctx));
        }

        IGameModule module;
        Koto.NetPlay.KotoNetGameAttribute? net;
        try
        {
            (module, net) = MakeModule(ctx, img, pdb);
        }
        catch
        {
            ctx.Unload();
            throw;
        }

        return new ScriptLoad(ctx, module, Generation, net);
    }

    /// <summary>
    /// How many script load contexts are still alive. With <paramref name="collect"/>, runs the garbage collector first,
    /// so unloaded contexts are really gone; more than the number in use means something holds on to old code.
    /// </summary>
    /// <param name="collect">Collect first (slow; for tools and bars).</param>
    public int LiveContexts(bool collect = true)
    {
        if (collect)
        {
            for (int i = 0; i < 8; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }

        lock (contexts)
        {
            contexts.RemoveAll(static w => !w.IsAlive);
            return contexts.Count;
        }
    }

    // kept out of Load so no local in Load's frame holds the assembly
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (IGameModule Module, Koto.NetPlay.KotoNetGameAttribute? Net) MakeModule(ScriptContext ctx, byte[] img, byte[]? pdb)
    {
        using var a = new MemoryStream(img);
        using MemoryStream? p = pdb is null ? null : new MemoryStream(pdb);
        Assembly asm = ctx.LoadFromStream(a, p);
        Type type = asm.GetCustomAttribute<KotoGameModuleAttribute>()?.Module
            ?? throw new InvalidOperationException($"{asm.GetName().Name} has no [assembly: KotoGameModule(typeof(...))]");
        IGameModule module = Activator.CreateInstance(type) as IGameModule
            ?? throw new InvalidOperationException($"{type.FullName} is not an IGameModule");
        return (module, asm.GetCustomAttribute<Koto.NetPlay.KotoNetGameAttribute>());
    }

    private string Stamp()
    {
        if (Folder is null)
        {
            return "";
        }

        var h = new System.Text.StringBuilder();
        foreach (string f in ScriptCompiler.Sources(Folder))
        {
            var info = new FileInfo(f);
            h.Append(f).Append('|').Append(info.Length).Append('|').Append(info.LastWriteTimeUtc.Ticks).Append(';');
        }

        return h.ToString();
    }
}
