using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Math;

namespace Koto.Runtime.Tests;

/// <summary>A counter that ticks up, and a random walker: a small game for the runtime's bars (no canon, no physics).</summary>
public readonly record struct Counter(long Value, long Step);

public readonly record struct Walker(double Speed);

public sealed class CountSystem(List<string> trace) : ISystem
{
    public void Tick(World world, in TickContext tick)
    {
        trace.Add("count");
        world.Query((Entity _, ref Counter c) => c = c with { Value = c.Value + c.Step });
    }
}

public sealed class WalkSystem(List<string> trace, string stream = "walk") : ISystem
{
    public void Tick(World world, in TickContext tick)
    {
        trace.Add("walk");
        RandomStreams r = tick.Random;
        double dt = tick.Dt;
        world.Query((Entity _, ref Walker w, ref Transform t) =>
            t = t with { Position = t.Position + (new Vec3d(r.Next(stream) - 0.5, 0, r.Next(stream) - 0.5) * (w.Speed * dt)) });
    }
}

public sealed class TestModule(List<string>? trace = null, string stream = "walk") : IGameModule
{
    public List<string> Trace { get; } = trace ?? [];

    public string Name => "Runtime bars";

    public void Register(GameRegistry game)
    {
        game.Component("Counter", static o => new Counter((long?)o["value"] ?? 0, (long?)o["step"] ?? 1), static c => new JsonObject { ["value"] = c.Value, ["step"] = c.Step });
        game.Component("Walker", static o => new Walker((double?)o["speed"] ?? 1), static w => new JsonObject { ["speed"] = w.Speed });
        game.System("count", new CountSystem(Trace));
        game.System("walk", new WalkSystem(Trace, stream));
    }
}

public static class TestScenes
{
    public const string Json = """
        {
          "format": "koto.scene/0",
          "id": "0b7a1d7e-55f2-4a4e-9a51-3c1d1c3a0001",
          "settings": { "seed": 42 },
          "entities": [
            { "id": "0b7a1d7e-55f2-4a4e-9a51-3c1d1c3a0002", "name": "Clock", "components": { "Transform": { "position": [0, 0, 0] }, "Counter": { "value": 5, "step": 2 } } },
            { "id": "0b7a1d7e-55f2-4a4e-9a51-3c1d1c3a0003", "name": "Walker", "components": { "Transform": { "position": [1, 0, 0] }, "Walker": { "speed": 3 }, "Tag": { "kind": "test" } } },
            { "id": "0b7a1d7e-55f2-4a4e-9a51-3c1d1c3a0004", "name": "Rock", "components": { "Transform": { "position": [0, 2, 0] } } }
          ]
        }
        """;

    public static SceneDoc Scene => KotoFiles.ReadScene(Json);

    public static GameRuntime Start(IGameModule? module = null)
    {
        SceneDoc doc = Scene;
        var world = new World();
        SceneLoader.Load(doc, static r => throw new FileNotFoundException(r.Path), world);
        return new GameRuntime(world, doc.Seed, module ?? new TestModule());
    }

    public static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Koto.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Koto.slnx not found");
    }
}
