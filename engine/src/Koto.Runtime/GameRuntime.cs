using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Sim;

namespace Koto.Runtime;

/// <summary>
/// A game running on a world: the module's systems, stepped one fixed tick at a time. The editor's play mode, Game.exe
/// and the server each make one of these over a world loaded from a scene (rule 2: one runtime, three hosts).
/// </summary>
/// <remarks>
/// On start the module's component types move from the scene's JSON into typed stores. <see cref="Swap"/> replaces
/// the module between ticks (the hot reload) and <see cref="Detach"/> lets go of it: both write those components back
/// to JSON first, so the world keeps every value and holds no type from the old assembly.
/// </remarks>
public sealed class GameRuntime
{
    private GameRegistry registry = new();

    /// <summary>Start a module on a world.</summary>
    /// <param name="world">The world, loaded from a scene. The runtime owns it from now on.</param>
    /// <param name="seed">The scene's seed.</param>
    /// <param name="module">The game's module.</param>
    public GameRuntime(World world, uint seed, IGameModule module)
    {
        World = world;
        Random = new RandomStreams(seed);
        Attach(module);
    }

    /// <summary>The world.</summary>
    public World World { get; }

    /// <summary>The random streams.</summary>
    public RandomStreams Random { get; }

    /// <summary>Ticks run so far.</summary>
    public long Tick { get; private set; }

    /// <summary>Sim time so far, seconds.</summary>
    public double Time => Tick * SimLayer.Dt;

    /// <summary>The module running, or null once detached.</summary>
    public IGameModule? Module { get; private set; }

    /// <summary>The systems, in the order they run.</summary>
    public IReadOnlyList<string> Systems => [.. registry.Systems.Select(static s => s.Name)];

    /// <summary>The input the next tick sees; hosts set it before each <see cref="Step"/>.</summary>
    public Input.InputState Input { get; set; } = Koto.Runtime.Input.InputState.None;

    /// <summary>The module's view, or null.</summary>
    public View.IGameView? View => registry.GameView;

    /// <summary>The component types the module registered.</summary>
    public IReadOnlyList<ComponentBinding> Bindings => registry.Components;

    /// <summary>Run one tick: every system, in order.</summary>
    public void Step()
    {
        if (Module is null)
        {
            throw new InvalidOperationException("the runtime has no module (it was detached)");
        }

        var ctx = new TickContext(Tick, Random, Input);
        foreach ((string _, ISystem s) in registry.Systems)
        {
            s.Tick(World, in ctx);
        }

        Tick++;
    }

    /// <summary>Run several ticks.</summary>
    /// <param name="ticks">How many.</param>
    public void Run(long ticks)
    {
        for (long i = 0; i < ticks; i++)
        {
            Step();
        }
    }

    /// <summary>Replace the module between ticks (a hot reload): component data stays, the code changes.</summary>
    /// <param name="next">The new module.</param>
    public void Swap(IGameModule next)
    {
        Detach();
        Attach(next);
    }

    /// <summary>Write the module's components back to JSON and let go of the module, so its assembly can unload.</summary>
    public void Detach()
    {
        foreach (ComponentBinding c in registry.Components)
        {
            c.Unbind(World);
        }

        registry = new GameRegistry();
        Module = null;
    }

    /// <summary>One entity's component as JSON: typed ones written out, data ones copied. Null when it has none.</summary>
    /// <param name="e">The entity.</param>
    /// <param name="name">The component's name in scene files.</param>
    public JsonObject? Component(Entity e, string name)
    {
        if (name == "Transform")
        {
            Transform t = World.Has<Transform>(e) ? World.Get<Transform>(e) : Transform.Identity;
            return new JsonObject
            {
                ["position"] = new JsonArray(t.Position.X, t.Position.Y, t.Position.Z),
                ["rotation"] = new JsonArray(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W),
                ["scale"] = new JsonArray(t.Scale.X, t.Scale.Y, t.Scale.Z),
            };
        }

        if (registry.Components.FirstOrDefault(c => c.Name == name) is ComponentBinding b)
        {
            return b.Json(World, e);
        }

        return World.Has<DataComponents>(e) && World.Get<DataComponents>(e).Values.TryGetValue(name, out JsonObject? v) ? (JsonObject)v.DeepClone() : null;
    }

    /// <summary>Every component an entity has, by name, as JSON.</summary>
    /// <param name="e">The entity.</param>
    public SortedDictionary<string, JsonObject> ComponentsOf(Entity e)
    {
        var all = new SortedDictionary<string, JsonObject>(StringComparer.Ordinal) { ["Transform"] = Component(e, "Transform")! };
        if (World.Has<DataComponents>(e))
        {
            foreach ((string k, JsonObject v) in World.Get<DataComponents>(e).Values)
            {
                all[k] = (JsonObject)v.DeepClone();
            }
        }

        foreach (ComponentBinding b in registry.Components)
        {
            if (b.Json(World, e) is JsonObject j)
            {
                all[b.Name] = j;
            }
        }

        return all;
    }

    /// <summary>
    /// Set one entity's component from JSON while running (the editor's pokes). Transform takes position, rotation
    /// and scale arrays; a registered type is read by its binding; anything else is kept as data.
    /// </summary>
    /// <param name="e">The entity.</param>
    /// <param name="name">The component's name.</param>
    /// <param name="value">Its JSON.</param>
    public void SetComponent(Entity e, string name, JsonObject value)
    {
        // through text, so readers see parsed numbers (an in-memory JsonValue<int> will not read as a double)
        value = JsonNode.Parse(value.ToJsonString())!.AsObject();
        if (name == "Transform")
        {
            World.Set(e, SceneLoader.ReadTransform(value));
        }
        else if (registry.Components.FirstOrDefault(c => c.Name == name) is ComponentBinding b)
        {
            b.SetJson(World, e, value);
        }
        else
        {
            if (!World.Has<DataComponents>(e))
            {
                World.Set(e, new DataComponents(new SortedDictionary<string, JsonObject>(StringComparer.Ordinal)));
            }

            World.Get<DataComponents>(e).Values[name] = value;
        }
    }

    /// <summary>
    /// The running state's hash: the tick, the random streams and every entity's id, name, tree and components (typed
    /// ones as their JSON). Two runs from the same scene, seed and module hash the same on every tick.
    /// </summary>
    public string Hash()
    {
        var h = new StateHasher();
        h.Add(Tick);
        foreach ((string k, uint s) in Random.States)
        {
            Text(ref h, k);
            h.Add((long)s);
        }

        foreach (Entity e in World.Entities())
        {
            if (!World.Has<EntityInfo>(e))
            {
                continue;
            }

            EntityInfo info = World.Get<EntityInfo>(e);
            Text(ref h, info.Id.ToString("D"));
            Text(ref h, info.Name);
            h.Add(info.Active);
            Text(ref h, World.Has<Parent>(e) ? World.Get<EntityInfo>(World.Get<Parent>(e).Value).Id.ToString("D") : "");
            foreach ((string k, JsonObject v) in ComponentsOf(e))
            {
                Text(ref h, k);
                Text(ref h, v.ToJsonString());
            }
        }

        return h.Hex;
    }

    private void Attach(IGameModule module)
    {
        var next = new GameRegistry();
        module.Register(next);
        foreach (ComponentBinding c in next.Components)
        {
            c.Bind(World);
        }

        registry = next;
        Module = module;
    }

    private static void Text(ref StateHasher h, string s)
    {
        h.Add(s.Length);
        foreach (char c in s)
        {
            h.Add((long)c);
        }
    }
}
