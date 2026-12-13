using System.Reflection;
using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Ecs;

namespace Koto.Runtime.Tests;

/// <summary>Bars for the runtime: systems in order, determinism, module swaps that keep data, and layering.</summary>
public class RuntimeBars
{
    [Fact]
    public void SystemsRunInTheOrderTheyAreRegisteredOncePerTick()
    {
        var module = new TestModule();
        GameRuntime rt = TestScenes.Start(module);
        rt.Run(3);
        Assert.Equal(["count", "walk", "count", "walk", "count", "walk"], module.Trace);
        Assert.Equal(3, rt.Tick);
        Assert.Equal(["count", "walk"], rt.Systems);
    }

    [Fact]
    public void ComponentsTheModuleRegistersBecomeTypedAndTheRestStayData()
    {
        GameRuntime rt = TestScenes.Start();
        Entity clock = Find(rt.World, "Clock");
        Entity walker = Find(rt.World, "Walker");
        Assert.Equal(new Counter(5, 2), rt.World.Get<Counter>(clock));
        Assert.False(rt.World.Get<DataComponents>(walker).Values.ContainsKey("Walker"));
        Assert.True(rt.World.Get<DataComponents>(walker).Values.ContainsKey("Tag"));
        rt.Run(10);
        Assert.Equal(25, rt.World.Get<Counter>(clock).Value);
        Assert.Equal(25, (long)rt.Component(clock, "Counter")!["value"]!);
    }

    [Fact]
    public void SameSceneSameSeedSameHashOnEveryTick()
    {
        GameRuntime a = TestScenes.Start();
        GameRuntime b = TestScenes.Start();
        for (int i = 0; i < 240; i++)
        {
            a.Step();
            b.Step();
            Assert.Equal(a.Hash(), b.Hash());
        }

        Assert.NotEqual(TestScenes.Start().Hash(), a.Hash());
    }

    [Fact]
    public void RandomStreamsAreSplitByPurpose()
    {
        var a = new RandomStreams(7);
        var b = new RandomStreams(7);
        double first = a.Next("dice");
        for (int i = 0; i < 100; i++)
        {
            b.Next("placement"); // another system drawing more never moves the dice stream
        }

        Assert.Equal(first, b.Next("dice"));
        Assert.NotEqual(a.Next("dice"), new RandomStreams(8).Next("dice"));
    }

    [Fact]
    public void SwappingTheModuleKeepsEveryValueAndChangesTheCode()
    {
        GameRuntime rt = TestScenes.Start();
        rt.Run(100);
        string before = rt.Hash();
        var next = new TestModule();
        rt.Swap(next);
        Assert.Equal(before, rt.Hash());
        rt.Run(1);
        Assert.Equal(["count", "walk"], next.Trace);

        // a fresh run with no swap reaches the same state: the swap changed nothing but the code
        GameRuntime straight = TestScenes.Start();
        straight.Run(101);
        Assert.Equal(straight.Hash(), rt.Hash());
    }

    [Fact]
    public void DetachWritesTypedComponentsBackAndDropsTheirStores()
    {
        GameRuntime rt = TestScenes.Start();
        rt.Run(4);
        rt.Detach();
        Assert.DoesNotContain(rt.World.Stores, s => s.Type == typeof(Counter) || s.Type == typeof(Walker));
        JsonObject counter = rt.World.Get<DataComponents>(Find(rt.World, "Clock")).Values["Counter"];
        Assert.Equal(13, (long)counter["value"]!);
        Assert.Throws<InvalidOperationException>(rt.Step);
    }

    [Fact]
    public void SetComponentPokesTypedDataAndTransforms()
    {
        GameRuntime rt = TestScenes.Start();
        Entity clock = Find(rt.World, "Clock");
        rt.SetComponent(clock, "Counter", new JsonObject { ["value"] = 100, ["step"] = 1 });
        rt.SetComponent(clock, "Transform", new JsonObject { ["position"] = new JsonArray(1, 2, 3) });
        rt.SetComponent(clock, "Note", new JsonObject { ["text"] = "hi" });
        rt.Step();
        Assert.Equal(101, rt.World.Get<Counter>(clock).Value);
        Assert.Equal(2, rt.World.Get<Transform>(clock).Position.Y);
        Assert.Equal("hi", (string?)rt.Component(clock, "Note")!["text"]);
    }

    [Fact]
    public void RuntimeAndPlayerStayOffTheEditorGpuAndNetwork()
    {
        string[] banned = ["Koto.Editor", "Koto.Gpu", "Koto.Commands", "Hexa.NET.ImGui", "ModelContextProtocol", "Microsoft.AspNetCore", "Microsoft.CodeAnalysis", "System.Net.Http", "System.Net.Sockets"];
        foreach (Assembly asm in (Assembly[])[typeof(GameRuntime).Assembly, typeof(Koto.Player.PlayerHost).Assembly])
        {
            // the player is the game's window: it draws through Koto.Gpu (its surface) and Koto.Present, never the editor
            bool player = asm == typeof(Koto.Player.PlayerHost).Assembly;
            string[] bad = [.. asm.GetReferencedAssemblies().Select(static r => r.Name!).Where(n => banned.Any(b => n.StartsWith(b, StringComparison.Ordinal)) && !(player && n == "Koto.Gpu"))];
            Assert.True(bad.Length == 0, $"{asm.GetName().Name} references {string.Join(", ", bad)}");
        }
    }

    internal static Entity Find(World w, string name) => w.Entities().First(e => w.Has<EntityInfo>(e) && w.Get<EntityInfo>(e).Name == name);
}
