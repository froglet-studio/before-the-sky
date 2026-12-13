using System.Text.Json.Nodes;
using Koto.Editor.Model;

namespace Koto.Editor.Tests;

/// <summary>
/// A <see cref="TestProject"/> with game scripts of its own: a small module (a counter, a spinner, a static that
/// counts ticks), so bars can compile, play, reload and build without the real game.
/// </summary>
public sealed class Scripted : IDisposable
{
    public const string Scene = "scenes/play.kscene";

    public static readonly string Module = """
        using System.Text.Json.Nodes;
        using Koto.Core;
        using Koto.Core.Ecs;
        using Koto.Math;
        using Koto.Runtime;

        [assembly: KotoGameModule(typeof(Bars.Module))]

        namespace Bars;

        public readonly record struct Counter(long Value, long Step);

        public readonly record struct Spin(double Rate);

        public readonly record struct Ticks(long Seen);

        public sealed class Module : IGameModule
        {
            public string Name => "Script bars";

            public void Register(GameRegistry game)
            {
                game.Component("Counter", static o => new Counter((long?)o["value"] ?? 0, (long?)o["step"] ?? 1), static c => new JsonObject { ["value"] = c.Value, ["step"] = c.Step });
                game.Component("Spin", static o => new Spin((double?)o["rate"] ?? 1), static s => new JsonObject { ["rate"] = s.Rate });
                game.Component("Ticks", static o => new Ticks((long?)o["seen"] ?? 0), static t => new JsonObject { ["seen"] = t.Seen });
                game.System("count", new CountSystem());
                game.System("spin", new SpinSystem());
                game.System("statics", new StaticSystem());
            }
        }

        public sealed class CountSystem : ISystem
        {
            public void Tick(World world, in TickContext tick) =>
                world.Query((Entity _, ref Counter c) => c = c with { Value = c.Value + (c.Step * /*FACTOR*/1/*END*/) });
        }

        public sealed class SpinSystem : ISystem
        {
            public void Tick(World world, in TickContext tick)
            {
                double dt = tick.Dt;
                world.Query((Entity _, ref Spin s, ref Transform t) => t = t with { Rotation = t.Rotation.Step(new Vec3d(0, s.Rate, 0), dt) });
            }
        }

        public sealed class StaticSystem : ISystem
        {
            // a static: play mode must start it fresh every time
            public static long Count;

            public void Tick(World world, in TickContext tick)
            {
                Count++;
                long now = Count;
                world.Query((Entity _, ref Ticks t) => t = t with { Seen = now });
                /*THROW*/
            }
        }
        """;

    public const string SceneText = """
        {
          "format": "koto.scene/0",
          "id": "5c0e7f9a-1b2c-4d3e-8f40-516273849500",
          "settings": { "seed": 3 },
          "entities": [
            { "id": "5c0e7f9a-1b2c-4d3e-8f40-516273849501", "name": "Clock", "components": { "Transform": { "position": [0, 0, 0] }, "Counter": { "value": 0, "step": 1 }, "Ticks": {} } },
            { "id": "5c0e7f9a-1b2c-4d3e-8f40-516273849502", "name": "Top", "components": { "Transform": { "position": [1, 1, 0] }, "Spin": { "rate": 2 } } },
            { "id": "5c0e7f9a-1b2c-4d3e-8f40-516273849503", "name": "Rock", "components": { "Transform": { "position": [0, 0, 3] } } }
          ]
        }
        """;

    public const string Clock = "5c0e7f9a-1b2c-4d3e-8f40-516273849501";
    public const string Top = "5c0e7f9a-1b2c-4d3e-8f40-516273849502";

    public Scripted()
    {
        P = new TestProject();
        Directory.CreateDirectory(Path.Combine(P.Dir, "scripts"));
        File.WriteAllText(Path.Combine(P.Dir, "scripts", "Bars.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <LangVersion>14</LangVersion>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
                <AssemblyName>Bars.Game</AssemblyName>
                <IsAotCompatible>true</IsAotCompatible>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="{Path.Combine(TestProject.Root, "engine", "src", "Koto.Runtime", "Koto.Runtime.csproj")}" />
              </ItemGroup>
            </Project>
            """);
        WriteModule(Module);
        File.WriteAllText(Path.Combine(P.Dir, Scene), SceneText);
        string proj = Path.Combine(P.Dir, "Test.kotoproj");
        JsonObject o = JsonNode.Parse(File.ReadAllText(proj))!.AsObject();
        o["scripts"] = "scripts/Bars.csproj";
        o["startupScene"] = Scene;
        o["buildTargets"] = new JsonArray(new JsonObject { ["name"] = "BarsGame", ["platform"] = OperatingSystem.IsWindows() ? "windows-x64" : "linux-x64", ["kind"] = "client" });
        File.WriteAllText(proj, o.ToJsonString());
    }

    public TestProject P { get; }

    public void WriteModule(string text)
    {
        string f = Path.Combine(P.Dir, "scripts", "Module.cs");
        File.WriteAllText(f, text);

        // a new write time even within the file system's resolution, so the change is seen
        File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddSeconds(Interlocked.Increment(ref bump)));
    }

    private static int bump;

    public EditorSession Open() => P.Open();

    public void Dispose() => P.Dispose();
}
