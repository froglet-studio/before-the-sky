using System.Text.Json.Nodes;
using Koto.Core.Ecs;

namespace Koto.Runtime;

/// <summary>
/// A game's code as the runtime sees it: one type in the game's scripts assembly that registers its systems and
/// component types. The editor finds it through <see cref="KotoGameModuleAttribute"/> when it loads freshly compiled
/// scripts; a build writes <c>new TheModule()</c> into Game.exe's entry point, so no reflection runs in a build.
/// </summary>
public interface IGameModule
{
    /// <summary>The game's name, for logs and reports.</summary>
    string Name { get; }

    /// <summary>Register every system and component type. Called again on each hot reload.</summary>
    /// <param name="game">Where they go.</param>
    void Register(GameRegistry game);
}

/// <summary>Names the scripts assembly's <see cref="IGameModule"/>.</summary>
/// <param name="module">The module type: public, with a public constructor taking no arguments.</param>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class KotoGameModuleAttribute(Type module) : Attribute
{
    /// <summary>The module type.</summary>
    public Type Module { get; } = module;
}

/// <summary>
/// A system: code that runs once per tick over the world. Systems hold no game state of their own; state lives in
/// components, so a hot reload swaps the code and keeps everything the world holds.
/// </summary>
public interface ISystem
{
    /// <summary>Run one tick.</summary>
    /// <param name="world">The world.</param>
    /// <param name="tick">The tick being run.</param>
    void Tick(World world, in TickContext tick);
}

/// <summary>What a system knows about the tick it runs in.</summary>
/// <param name="Number">The tick's number, from 0.</param>
/// <param name="Random">The seeded random streams, split by purpose.</param>
/// <param name="Input">The players' input for this tick, by action (empty on a server or in a bar that gives none).</param>
public readonly record struct TickContext(long Number, RandomStreams Random, Input.InputState Input)
{
    /// <summary>One tick, in seconds (1/120).</summary>
    public double Dt => Koto.Sim.SimLayer.Dt;

    /// <summary>Sim time at the start of this tick, in seconds.</summary>
    public double Time => Number * Koto.Sim.SimLayer.Dt;
}

/// <summary>
/// What a module registers: systems in the order they run, and component types with their JSON form. A component
/// type a module registers is read from the scene's JSON into a typed store when play starts, and written back to
/// JSON when the module is swapped or play stops, so script-defined types never outlive their assembly.
/// </summary>
public sealed class GameRegistry
{
    private readonly List<(string Name, ISystem System)> systems = [];
    private readonly List<ComponentBinding> components = [];
    private View.IGameView? view;

    /// <summary>The systems, in the order they run.</summary>
    public IReadOnlyList<(string Name, ISystem System)> Systems => systems;

    /// <summary>The component types.</summary>
    public IReadOnlyList<ComponentBinding> Components => components;

    /// <summary>The game's view, or null when it draws nothing of its own (the scene's meshes are drawn as they are).</summary>
    public View.IGameView? GameView => view;

    /// <summary>Add a system; systems run in the order they are added.</summary>
    /// <param name="name">Its name, for logs and the profiler.</param>
    /// <param name="system">The system.</param>
    public void System(string name, ISystem system)
    {
        if (systems.Exists(s => s.Name == name))
        {
            throw new InvalidOperationException($"a system named '{name}' is already registered");
        }

        systems.Add((name, system));
    }

    /// <summary>Set the game's view: what windowed hosts draw each frame. One per module.</summary>
    /// <param name="gameView">The view.</param>
    public void View(View.IGameView gameView)
    {
        if (view is not null)
        {
            throw new InvalidOperationException("the module already set a view");
        }

        view = gameView;
    }

    /// <summary>Add a component type, by the name scenes use for it, with how to read and write its JSON.</summary>
    /// <typeparam name="T">The component's C# type.</typeparam>
    /// <param name="name">The name in scene files (<c>Spin</c>, <c>RigidBody</c>...).</param>
    /// <param name="read">Reads the scene's JSON into the type; missing fields take defaults.</param>
    /// <param name="write">Writes the type back as JSON.</param>
    public void Component<T>(string name, Func<JsonObject, T> read, Func<T, JsonObject> write)
    {
        if (name == "Transform" || components.Exists(c => c.Name == name))
        {
            throw new InvalidOperationException($"the component '{name}' is already registered");
        }

        components.Add(new ComponentBinding<T>(name, read, write));
    }
}
