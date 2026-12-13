using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using Koto.Render.Assets;
using Koto.Render.Frame;

namespace Koto.Render.Tests;

/// <summary>Meshes and materials: glTF (text and binary) reads with node transforms, materials and rebuilt normals;
/// built-in meshes face outward; .kmat parameters become a material; scenes become draws, lights and a camera.</summary>
public class AssetBars
{
    private static string BeaconPath => Path.Combine(TestKit.Game, "test-scenes", "meshes", "beacon.gltf");

    private static void FacesOutward(MeshData m, Vector3 centre)
    {
        for (int i = 0; i < m.Indices.Length; i += 3)
        {
            Vector3 P(uint k) => new(m.Vertices[k * 8], m.Vertices[(k * 8) + 1], m.Vertices[(k * 8) + 2]);
            Vector3 N(uint k) => new(m.Vertices[(k * 8) + 3], m.Vertices[(k * 8) + 4], m.Vertices[(k * 8) + 5]);
            Vector3 a = P(m.Indices[i]), b = P(m.Indices[i + 1]), c = P(m.Indices[i + 2]);
            Vector3 face = Vector3.Cross(b - a, c - a);
            if (face.LengthSquared() < 1e-12f)
            {
                continue; // a sliver at a sphere's pole
            }

            Vector3 mid = (a + b + c) / 3;
            Assert.True(Vector3.Dot(face, mid - centre) > 0, $"{m.Name}: triangle {i / 3} winds inward");
            Assert.True(Vector3.Dot(N(m.Indices[i]), face) > 0, $"{m.Name}: triangle {i / 3}'s normal points against its face");
            Assert.InRange(N(m.Indices[i]).Length(), 0.99f, 1.01f);
        }
    }

    [Fact]
    public void BuiltInMeshesFaceOutward()
    {
        FacesOutward(Primitives.Cube, Vector3.Zero);
        FacesOutward(Primitives.Sphere, Vector3.Zero);
        FacesOutward(Primitives.Plane, new Vector3(0, -1, 0));
        Assert.Equal(12, Primitives.Cube.TriangleCount);
        Assert.Equal((new Vector3(-0.5f), new Vector3(0.5f)), Primitives.Cube.Bounds);
        Assert.Null(Primitives.Named("koto:teapot"));
    }

    [Fact]
    public void GltfReadsNodesMaterialsAndNormals()
    {
        MeshData m = Gltf.Load(File.ReadAllBytes(BeaconPath), "beacon.gltf");
        Assert.Equal(2, m.SubMeshes.Count);
        Assert.Equal(16 + 8, m.TriangleCount);
        Assert.Equal(2, m.Materials.Count);
        Assert.Equal(0.85f, m.Materials[0].Roughness, 4);
        Assert.Equal(6f, m.Materials[1].EmissiveStrength);
        Assert.Equal(1, m.SubMeshes[1].Material);

        // the crystal node sits 2.6 m up, scaled 1.6 tall: its top is at 2.6 + 0.8
        Assert.Equal(3.4f, m.Bounds.Max.Y, 3);
        Assert.Equal(0f, m.Bounds.Min.Y, 3);

        // the crystal had no normals: they were rebuilt flat, one vertex per corner, facing out of the crystal
        SubMesh crystal = m.SubMeshes[1];
        var sub = new MeshData("crystal", m.Vertices, m.Indices[crystal.FirstIndex..(crystal.FirstIndex + crystal.IndexCount)]);
        FacesOutward(sub, new Vector3(0, 2.6f, 0));
    }

    [Fact]
    public void GlbReadsTheSame()
    {
        // pack the .gltf as a .glb: its JSON with the buffer moved into the binary chunk
        var json = (JsonObject)JsonNode.Parse(File.ReadAllText(BeaconPath))!;
        string uri = json["buffers"]![0]!["uri"]!.GetValue<string>();
        byte[] bin = Convert.FromBase64String(uri[(uri.IndexOf(',', StringComparison.Ordinal) + 1)..]);
        ((JsonObject)json["buffers"]![0]!).Remove("uri");
        byte[] js = Encoding.UTF8.GetBytes(json.ToJsonString());
        int jsLen = (js.Length + 3) & ~3, binLen = (bin.Length + 3) & ~3;
        var glb = new byte[12 + 8 + jsLen + 8 + binLen];
        BinaryPrimitives.WriteUInt32LittleEndian(glb, 0x46546C67);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(8), (uint)glb.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(12), (uint)jsLen);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(16), 0x4E4F534A);
        glb.AsSpan(20, jsLen).Fill((byte)' ');
        js.CopyTo(glb, 20);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(20 + jsLen), (uint)binLen);
        BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(24 + jsLen), 0x004E4942);
        bin.CopyTo(glb, 28 + jsLen);

        MeshData a = Gltf.Load(File.ReadAllBytes(BeaconPath), "beacon"), b = Gltf.Load(glb, "beacon.glb");
        Assert.Equal(a.Vertices, b.Vertices);
        Assert.Equal(a.Indices, b.Indices);
    }

    [Fact]
    public void BrokenGltfIsRefusedWithAReason()
    {
        Assert.Contains("version", Assert.Throws<FormatException>(() => Gltf.Load("{\"asset\":{\"version\":\"1.0\"}}"u8.ToArray(), "old")).Message);
        Assert.Contains("side file", Assert.Throws<FormatException>(() => Gltf.Load("{\"asset\":{\"version\":\"2.0\"},\"buffers\":[{\"uri\":\"a.bin\",\"byteLength\":4}]}"u8.ToArray(), "side")).Message);
        Assert.Contains("no triangles", Assert.Throws<FormatException>(() => Gltf.Load("{\"asset\":{\"version\":\"2.0\"}}"u8.ToArray(), "empty")).Message);
    }

    [Fact]
    public void KmatParametersBecomeAMaterial()
    {
        var m = MaterialData.FromKmat((JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(TestKit.Game, "test-scenes", "materials", "brushed-metal.kmat")))!);
        Assert.Equal(1f, m.Metallic);
        Assert.Equal(0.3f, m.Roughness, 4);
        var grey = MaterialData.FromKmat((JsonObject)JsonNode.Parse(File.ReadAllText(Path.Combine(TestKit.Game, "test-scenes", "grey.kmat")))!);
        Assert.Equal(0.8f, grey.Roughness, 4);
        Assert.Throws<FormatException>(() => MaterialData.FromKmat(new JsonObject { ["shader"] = "shaders/water.wgsl" }));
    }

    [Fact]
    public void TheYardBecomesDrawsLightsAndACamera()
    {
        RenderScene s = TestKit.Yard(out RenderAssets assets);
        Assert.Empty(assets.Problems);
        Assert.Equal(6, s.Draws.Count);
        Assert.Equal(48 + 1 + 1, s.Lights.Count);
        Assert.Single(s.Lights, l => l.Kind == LightKind.Spot);
        Assert.Equal(new Vector3(14, 7, 16), s.Camera.Position);
        Assert.Equal(55 * MathF.PI / 180, s.Camera.FovY, 4);

        // the camera's rotation points it at the middle of the yard
        Vector3 fwd = Vector3.Normalize(s.Camera.Target - s.Camera.Position);
        Assert.True(Vector3.Dot(fwd, Vector3.Normalize(new Vector3(0, 1, 0) - s.Camera.Position)) > 0.999f);

        // the spot points down; the glow pod doesn't cast shadows; materials came from .kmat files
        Assert.True(s.Lights.Single(l => l.Kind == LightKind.Spot).Direction.Y < -0.8f);
        Assert.Contains(s.Draws, d => !d.CastsShadow && d.Materials[0].EmissiveStrength == 8);
        Assert.Contains(s.Draws, d => d.Materials[0].Metallic == 1);
        Assert.Equal(EnvironmentSettings.Noon, s.Environment);
    }

    [Fact]
    public void EnvironmentOverridesApplyOnTopOfAPreset()
    {
        EnvironmentSettings e = SceneExtract.Environment(new JsonObject { ["preset"] = "storm", ["exposure"] = 2.5, ["fogColor"] = new JsonArray(0.1, 0.2, 0.3) }, EnvironmentSettings.Noon);
        Assert.Equal(2.5f, e.Exposure);
        Assert.Equal(new Vector3(0.1f, 0.2f, 0.3f), e.FogColor);
        Assert.Equal(EnvironmentSettings.Storm.SunColor, e.SunColor);
        Assert.Throws<FormatException>(() => SceneExtract.Environment(new JsonObject { ["preset"] = "sunny" }, EnvironmentSettings.Noon));
    }

    [Fact]
    public void MissingAssetsAreReportedNotFatal()
    {
        var assets = new RenderAssets(_ => null);
        Assert.Null(assets.Mesh(new JsonObject { ["guid"] = Guid.NewGuid().ToString() }));
        Assert.Equal(MaterialData.Default, assets.Material(new JsonObject { ["path"] = "nowhere.kmat" }));
        Assert.Equal(2, assets.Problems.Count);
    }
}
