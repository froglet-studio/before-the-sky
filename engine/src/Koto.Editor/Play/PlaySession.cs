using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Editor.Model;
using Koto.Editor.Scripts;
using Koto.Runtime;
using Koto.Runtime.Input;
using Koto.Sim;

namespace Koto.Editor.Play;

/// <summary>A value to write back to the scene when play stops.</summary>
/// <param name="Entity">The entity.</param>
/// <param name="Component">The component.</param>
/// <param name="Author">Who asked to keep it; the write-back command runs as them.</param>
public sealed record PlayKeep(Guid Entity, string Component, string Author);

/// <summary>
/// Play mode. Play loads the open scene into a new world (the copy) and runs the game's module on it; the scene the
/// editor edits is never touched. Stop throws the copy away, unloads the scripts, and writes back only the values
/// someone asked to keep, as ordinary undoable commands. The scene's hash before Play must equal its hash after Stop
/// (bar E7).
/// </summary>
public sealed class PlaySession
{
    private readonly EditorSession ed;
    private readonly List<PlayKeep> keeps = [];
    private readonly Dictionary<Guid, Transform> transforms = [];
    private SimClock clock = new();
    private ScriptLoad? load;
    private Dictionary<Guid, Entity> ids = [];
    private InputSampler sampler = new(new InputMap());

    /// <summary>Play mode for an editor.</summary>
    /// <param name="editor">The editor.</param>
    public PlaySession(EditorSession editor) => ed = editor;

    /// <summary>
    /// The devices as the game sees them: the Game panel holds keys here while it has focus, <c>play.input</c> sets
    /// them by hand (Claude, bars), and <see cref="PollDevices"/> adds a pad each frame.
    /// </summary>
    public RawInput Raw { get; } = new();

    /// <summary>Reads devices the editor library cannot see (the pad, through the window host), once a frame.</summary>
    public Action<RawInput>? PollDevices { get; set; }

    /// <summary>The input the last tick ran with (the view's look stick reads it).</summary>
    public InputState LastInput { get; private set; } = InputState.None;

    /// <summary>The project's input map, as play started with it.</summary>
    public InputMap Map => sampler.Map;

    /// <summary>Whether play mode is on.</summary>
    public bool Active => Runtime is not null;

    /// <summary>Whether ticks are held (play.step still runs them).</summary>
    public bool Paused { get; set; }

    /// <summary>The running game, or null.</summary>
    public GameRuntime? Runtime { get; private set; }

    /// <summary>The scene's world hash and text hash when play started.</summary>
    public (string World, string Text)? HashBefore { get; private set; }

    /// <summary>The scripts generation running.</summary>
    public int Generation => load?.Generation ?? 0;

    /// <summary>The values to keep on Stop.</summary>
    public IReadOnlyList<PlayKeep> Keeps => keeps;

    /// <summary>Each scene entity's transform in the running copy, for the scene view.</summary>
    public IReadOnlyDictionary<Guid, Transform> Transforms => transforms;

    /// <summary>The error that paused play, or null.</summary>
    public string? Error { get; private set; }

    /// <summary>Raised after play starts or stops.</summary>
    public event Action? Changed;

    /// <summary>The scene's hashes now: the loaded world's and the text's.</summary>
    public (string World, string Text) SceneHash() => (WorldHash.Of(ed.Scene.World), Tools.EditorTools.TextHash(ed.Scene.Text));

    /// <summary>Start playing the open scene: compile the scripts if they changed, load them fresh, copy the world.</summary>
    /// <param name="paused">Start paused (step with <see cref="Step"/>).</param>
    public void Start(bool paused = false)
    {
        if (Active)
        {
            throw new InvalidOperationException("already playing");
        }

        if (ed.Scene.LoadError is string err)
        {
            throw new InvalidOperationException($"the scene does not load: {err}");
        }

        ed.Scripts.EnsureCompiled();
        HashBefore = SceneHash();
        var world = new World();
        ids = SceneLoader.Load(ed.Scene.Doc, ed.Assets.Prefab, world);
        load = ed.Scripts.Load();
        try
        {
            Runtime = new GameRuntime(world, ed.Scene.Doc.Seed, load.Module);
        }
        catch
        {
            load.Dispose();
            load = null;
            throw;
        }

        clock = new SimClock();
        sampler = new InputSampler(InputMap.From(ed.Project.Doc["input"] as JsonObject));
        LastInput = InputState.None;
        keeps.Clear();
        Error = null;
        Paused = paused;
        Refresh();
        ed.Log.Info("play", $"playing {ed.Scene.Name}: {world.Count} entities, systems [{string.Join(", ", Runtime.Systems)}], scripts generation {load.Generation}");
        Changed?.Invoke();
    }

    /// <summary>How far real time is into the next tick, 0 to 1 (0 while paused): the view draws that far ahead.</summary>
    public double Alpha => Active && !Paused ? clock.Alpha : 0;

    /// <summary>Run ticks for real elapsed time (the window's frame loop). Does nothing while paused or stopped.</summary>
    /// <param name="seconds">Real seconds since the last call.</param>
    public void Advance(double seconds)
    {
        if (!Active || Paused)
        {
            return;
        }

        PollDevices?.Invoke(Raw);

        int n = clock.Advance(seconds);
        if (n > 0)
        {
            Step(n);
        }
    }

    /// <summary>Run ticks now, paused or not. An exception from game code pauses play and is logged with its stack.</summary>
    /// <param name="ticks">How many.</param>
    /// <returns>Whether every tick ran.</returns>
    public bool Step(int ticks = 1)
    {
        GameRuntime rt = Runtime ?? throw new InvalidOperationException("not playing");
        try
        {
            for (int i = 0; i < ticks; i++)
            {
                // each tick reads the held devices (a step by hand too); a press is seen by one tick only
                sampler.Frame(Raw);
                rt.Input = LastInput = sampler.Tick();
                rt.Step();
            }

            return true;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Paused = true;
            Error = $"tick {rt.Tick}: {e.GetType().Name}: {e.Message}";
            ed.Log.Error("play", $"game code threw on tick {rt.Tick}; play is paused.\n{e}");
            return false;
        }
        finally
        {
            Refresh();
        }
    }

    /// <summary>Swap freshly compiled scripts into the running game, between ticks. Component data stays.</summary>
    /// <param name="next">The new load.</param>
    public void Swap(ScriptLoad next)
    {
        GameRuntime rt = Runtime ?? throw new InvalidOperationException("not playing");
        ScriptLoad? old = load;
        rt.Swap(next.Module);
        load = next;
        old?.Dispose();
        Refresh();
    }

    /// <summary>The running copy's entity for a scene entity.</summary>
    /// <param name="id">The scene entity's GUID.</param>
    public Entity EntityOf(Guid id)
    {
        GameRuntime rt = Runtime ?? throw new InvalidOperationException("not playing");
        return ids.TryGetValue(id, out Entity e) && rt.World.IsAlive(e) ? e : throw new KeyNotFoundException($"no entity {KotoFiles.Text(id)} in the running copy");
    }

    /// <summary>Change a component in the running copy (a poke: lost on Stop unless kept).</summary>
    /// <param name="id">The entity.</param>
    /// <param name="component">The component.</param>
    /// <param name="field">A dot path inside it, or null for the whole component.</param>
    /// <param name="value">The value.</param>
    public void Set(Guid id, string component, string? field, JsonNode? value)
    {
        GameRuntime rt = Runtime ?? throw new InvalidOperationException("not playing");
        Entity e = EntityOf(id);
        JsonObject next;
        if (field is null)
        {
            next = value as JsonObject ?? throw new ArgumentException("a whole component's value must be a JSON object");
        }
        else
        {
            next = rt.Component(e, component) ?? [];
            JsonPath.Set(next, field, value?.DeepClone());
        }

        rt.SetComponent(e, component, next);
        Refresh();
    }

    /// <summary>Keep a component's value from the running copy: on Stop it is written to the scene as a command.</summary>
    /// <param name="id">The entity.</param>
    /// <param name="component">The component.</param>
    /// <param name="author">Who asks.</param>
    public void Keep(Guid id, string component, string author)
    {
        GameRuntime rt = Runtime ?? throw new InvalidOperationException("not playing");
        if (rt.Component(EntityOf(id), component) is null)
        {
            throw new KeyNotFoundException($"the running copy's {ed.Scene.NameOf(id)} has no {component}");
        }

        keeps.RemoveAll(k => k.Entity == id && k.Component == component);
        keeps.Add(new PlayKeep(id, component, author));
    }

    /// <summary>
    /// Stop: read the kept values, throw the copy away, unload the scripts, check the scene is as it was (E7), then write
    /// the kept values back as commands.
    /// </summary>
    /// <returns>What happened: ticks run, the final hash, the scene's hashes before and after, what was kept.</returns>
    public JsonObject Stop()
    {
        GameRuntime rt = Runtime ?? throw new InvalidOperationException("not playing");
        var kept = new List<(PlayKeep Keep, JsonObject Value)>();
        foreach (PlayKeep k in keeps)
        {
            if (ids.TryGetValue(k.Entity, out Entity e) && rt.World.IsAlive(e) && rt.Component(e, k.Component) is JsonObject v)
            {
                kept.Add((k, v));
            }
        }

        long ticks = rt.Tick;
        string hash = rt.Hash();
        rt.Detach();
        Runtime = null;
        load?.Dispose();
        load = null;
        ids = [];
        transforms.Clear();
        keeps.Clear();
        (string World, string Text) before = HashBefore!.Value;
        (string World, string Text) after = SceneHash();
        bool same = before == after;
        if (!same)
        {
            ed.Log.Error("play", $"the scene changed during play (world {before.World} -> {after.World}, text {before.Text} -> {after.Text}); play must never edit the scene");
        }

        var applied = new JsonArray();
        foreach ((PlayKeep k, JsonObject v) in kept)
        {
            if (!ed.Scene.Contains(k.Entity))
            {
                continue;
            }

            var args = new JsonObject { ["id"] = KotoFiles.Text(k.Entity), ["component"] = k.Component, ["value"] = v };
            ed.Run("entity.set", args.ToJsonString(), k.Author);
            applied.Add(new JsonObject { ["id"] = KotoFiles.Text(k.Entity), ["component"] = k.Component, ["value"] = v.DeepClone() });
        }

        ed.Log.Info("play", $"stopped after {ticks} ticks; scene {(same ? "unchanged" : "CHANGED")}{(applied.Count > 0 ? $", kept {applied.Count} values" : "")}");
        Changed?.Invoke();
        return new JsonObject
        {
            ["ticks"] = ticks,
            ["hash"] = hash,
            ["sceneHashBefore"] = before.World + ":" + before.Text,
            ["sceneHashAfter"] = after.World + ":" + after.Text,
            ["sceneUnchanged"] = same,
            ["kept"] = applied,
        };
    }

    /// <summary>The running state, for tools and the UI.</summary>
    public JsonObject State()
    {
        if (Runtime is not GameRuntime rt)
        {
            return new JsonObject { ["playing"] = false, ["scriptsGeneration"] = ed.Scripts.Generation };
        }

        return new JsonObject
        {
            ["playing"] = true,
            ["paused"] = Paused,
            ["tick"] = rt.Tick,
            ["time"] = rt.Time,
            ["hash"] = rt.Hash(),
            ["entities"] = rt.World.Count,
            ["systems"] = new JsonArray([.. rt.Systems.Select(static s => (JsonNode)s)]),
            ["components"] = new JsonArray([.. rt.Bindings.Select(static b => (JsonNode)b.Name)]),
            ["scriptsGeneration"] = Generation,
            ["error"] = Error,
            ["keeps"] = new JsonArray([.. keeps.Select(static k => (JsonNode)new JsonObject { ["id"] = KotoFiles.Text(k.Entity), ["component"] = k.Component })]),
        };
    }

    private void Refresh()
    {
        transforms.Clear();
        if (Runtime is not GameRuntime rt)
        {
            return;
        }

        foreach ((Guid id, Entity e) in ids)
        {
            if (rt.World.IsAlive(e) && rt.World.Has<Transform>(e))
            {
                transforms[id] = rt.World.Get<Transform>(e);
            }
        }
    }
}
