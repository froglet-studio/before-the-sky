using System.Numerics;
using System.Text.Json.Nodes;
using Koto.Runtime.Input;
using Koto.Runtime.View;

namespace Koto.Runtime.Tests;

/// <summary>Input (devices to actions, sampled per tick) and the view layer's mesh builder.</summary>
public class InputBars
{
    private static InputMap Map() => InputMap.From(JsonNode.Parse("""
        { "drive": ["pad/rt", "key/w"], "steer": ["key/d", "-key/a", "pad/ls_x"], "hop": ["pad/a", "key/space"] }
        """)!.AsObject());

    [Fact]
    public void BindingsMapDevicesToActionsAndTheStrongestWins()
    {
        var raw = new RawInput();
        raw.Key("a", true);
        raw.SetPad("ls_x", 0.3f);
        raw.SetPad("rt", 0.4f);
        SortedDictionary<string, float> v = Map().Evaluate(raw);
        Assert.Equal(-1, v["steer"]); // "-key/a" reads as -1, stronger than the stick's 0.3
        Assert.Equal(0.4f, v["drive"]);
        raw.Key("w", true);
        Assert.Equal(1, Map().Evaluate(raw)["drive"]);
    }

    [Fact]
    public void APressBetweenTicksIsSeenByExactlyOneTick()
    {
        var sampler = new InputSampler(Map());
        var raw = new RawInput();
        raw.Key("space", true);
        sampler.Frame(raw);
        raw.Key("space", false);
        sampler.Frame(raw); // tapped and released inside one frame gap: no tick ran yet
        InputState first = sampler.Tick();
        Assert.True(first.Pressed("hop"));
        Assert.False(first.Down("hop"));
        Assert.False(sampler.Tick().Pressed("hop"));

        raw.Key("space", true);
        sampler.Frame(raw);
        Assert.True(sampler.Tick().Pressed("hop"));
        sampler.Frame(raw);
        InputState held = sampler.Tick();
        Assert.True(held.Down("hop"));
        Assert.False(held.Pressed("hop")); // holding is not pressing again
    }

    [Fact]
    public void ProjectInputMapsReadFromTheProjectFile()
    {
        InputMap map = InputMap.FromProject(File.ReadAllText(Path.Combine(TestScenes.Root, "game", "BeforeTheSky.kotoproj")));
        Assert.Contains("drive", map.Actions.Keys);
        Assert.Contains("mass", map.Actions.Keys);
        Assert.All(map.Actions.Values.SelectMany(static b => b), static b => Assert.Matches("^-?(pad|key|mouse)/[a-z0-9_]+$", b));
    }

    [Fact]
    public void MeshBuilderMakesClosedOutwardShapesPerMaterial()
    {
        ViewMesh m = new MeshBuilder("t")
            .Box(0, Vector3.One, Matrix4x4.Identity)
            .Sphere(1, 1, 12, Matrix4x4.CreateTranslation(3, 0, 0))
            .Cylinder(0, 0.5f, 0.5f, 2, 10, Matrix4x4.CreateTranslation(-3, 0, 0))
            .Build();
        Assert.Equal(2, m.SubMeshes.Count);
        Assert.Equal(0, m.Indices.Length % 3);
        Assert.Equal(0, m.Vertices.Length % 8);
        int count = m.Vertices.Length / 8;
        Assert.All(m.Indices, i => Assert.InRange((int)i, 0, count - 1));

        // every normal is unit length, and each triangle's winding agrees with its normals (faces point out)
        for (int t = 0; t < m.Indices.Length; t += 3)
        {
            Vector3 a = P(m, m.Indices[t]), b = P(m, m.Indices[t + 1]), c = P(m, m.Indices[t + 2]);
            Vector3 face = Vector3.Cross(b - a, c - a);
            if (face.LengthSquared() < 1e-10f)
            {
                continue; // degenerate at a pole
            }

            Vector3 n = N(m, m.Indices[t]) + N(m, m.Indices[t + 1]) + N(m, m.Indices[t + 2]);
            Assert.True(Vector3.Dot(face, n) > 0, $"triangle {t / 3} winds inward");
        }

        for (int v = 0; v < count; v++)
        {
            Assert.InRange(N(m, (uint)v).Length(), 0.99f, 1.01f);
        }
    }

    private static Vector3 P(ViewMesh m, uint i) => new(m.Vertices[i * 8], m.Vertices[(i * 8) + 1], m.Vertices[(i * 8) + 2]);

    private static Vector3 N(ViewMesh m, uint i) => new(m.Vertices[(i * 8) + 3], m.Vertices[(i * 8) + 4], m.Vertices[(i * 8) + 5]);
}
