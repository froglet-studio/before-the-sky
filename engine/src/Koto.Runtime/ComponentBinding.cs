using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Ecs;

namespace Koto.Runtime;

/// <summary>A component type a module registered: its scene name and how to move it between JSON and a typed store.</summary>
public abstract class ComponentBinding
{
    /// <summary>The name in scene files.</summary>
    public abstract string Name { get; }

    /// <summary>The C# type.</summary>
    public abstract Type Type { get; }

    /// <summary>Move every entity's JSON for this component into the typed store.</summary>
    /// <param name="world">The world.</param>
    public abstract void Bind(World world);

    /// <summary>Move every typed value back to JSON and drop the typed store, so the type's assembly can unload.</summary>
    /// <param name="world">The world.</param>
    public abstract void Unbind(World world);

    /// <summary>One entity's component as JSON, or null when it has none.</summary>
    /// <param name="world">The world.</param>
    /// <param name="e">The entity.</param>
    public abstract JsonObject? Json(World world, Entity e);

    /// <summary>Set one entity's component from JSON (adding it when absent).</summary>
    /// <param name="world">The world.</param>
    /// <param name="e">The entity.</param>
    /// <param name="value">The component's JSON.</param>
    public abstract void SetJson(World world, Entity e, JsonObject value);
}

/// <summary>A component binding for one type.</summary>
/// <typeparam name="T">The component's C# type.</typeparam>
/// <param name="name">The name in scene files.</param>
/// <param name="read">JSON to the type.</param>
/// <param name="write">The type to JSON.</param>
internal sealed class ComponentBinding<T>(string name, Func<JsonObject, T> read, Func<T, JsonObject> write) : ComponentBinding
{
    public override string Name => name;

    public override Type Type => typeof(T);

    public override void Bind(World world)
    {
        var moved = new List<(Entity E, T Value)>();
        world.Query((Entity e, ref DataComponents d) =>
        {
            if (d.Values.Remove(name, out JsonObject? json))
            {
                moved.Add((e, read(json)));
            }
        });
        foreach ((Entity e, T v) in moved)
        {
            world.Set(e, v);
        }
    }

    public override void Unbind(World world)
    {
        var back = new List<(Entity E, JsonObject Json)>();
        world.Query((Entity e, ref T v) => back.Add((e, write(v))));
        foreach ((Entity e, JsonObject json) in back)
        {
            Data(world, e)[name] = json;
        }

        world.DropStore(typeof(T));
    }

    public override JsonObject? Json(World world, Entity e) => world.Has<T>(e) ? write(world.Get<T>(e)) : null;

    public override void SetJson(World world, Entity e, JsonObject value) => world.Set(e, read(value));

    private static SortedDictionary<string, JsonObject> Data(World world, Entity e)
    {
        if (!world.Has<DataComponents>(e))
        {
            world.Set(e, new DataComponents(new SortedDictionary<string, JsonObject>(StringComparer.Ordinal)));
        }

        return world.Get<DataComponents>(e).Values;
    }
}
