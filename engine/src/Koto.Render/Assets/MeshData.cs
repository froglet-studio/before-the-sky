using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;

namespace Koto.Render.Assets;

/// <summary>A run of a mesh's indices drawn with one material.</summary>
/// <param name="FirstIndex">First index.</param>
/// <param name="IndexCount">How many indices.</param>
/// <param name="Material">Index into the mesh's own materials (glTF), or into the draw's.</param>
public readonly record struct SubMesh(int FirstIndex, int IndexCount, int Material);

/// <summary>
/// A triangle mesh on the CPU: interleaved vertices (position, normal, uv: 8 floats), 32-bit indices, counter-clockwise
/// front faces, and the materials it came with (from glTF). The renderer uploads it once and keeps it by reference.
/// </summary>
public sealed class MeshData
{
    /// <summary>Floats per vertex.</summary>
    public const int VertexFloats = 8;

    /// <summary>Make a mesh.</summary>
    /// <param name="name">Its name in reports.</param>
    /// <param name="vertices">Interleaved position, normal, uv.</param>
    /// <param name="indices">Triangles.</param>
    /// <param name="subMeshes">Runs of indices by material; one covering everything when null.</param>
    /// <param name="materials">Materials it came with.</param>
    public MeshData(string name, float[] vertices, uint[] indices, IReadOnlyList<SubMesh>? subMeshes = null, IReadOnlyList<MaterialData>? materials = null)
    {
        if (vertices.Length % VertexFloats != 0 || indices.Length % 3 != 0)
        {
            throw new ArgumentException($"mesh {name}: {vertices.Length} floats or {indices.Length} indices is not whole vertices or triangles");
        }

        int count = vertices.Length / VertexFloats;
        foreach (uint i in indices)
        {
            if (i >= count)
            {
                throw new ArgumentException($"mesh {name}: index {i} past {count} vertices");
            }
        }

        Name = name;
        Vertices = vertices;
        Indices = indices;
        SubMeshes = subMeshes ?? [new SubMesh(0, indices.Length, 0)];
        Materials = materials ?? [];
        Vector3 min = new(float.MaxValue), max = new(float.MinValue);
        for (int v = 0; v < vertices.Length; v += VertexFloats)
        {
            var p = new Vector3(vertices[v], vertices[v + 1], vertices[v + 2]);
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }

        Bounds = count == 0 ? (Vector3.Zero, Vector3.Zero) : (min, max);
    }

    /// <summary>Its name.</summary>
    public string Name { get; }

    /// <summary>Interleaved position, normal, uv.</summary>
    public float[] Vertices { get; }

    /// <summary>Triangles.</summary>
    public uint[] Indices { get; }

    /// <summary>Runs of indices by material.</summary>
    public IReadOnlyList<SubMesh> SubMeshes { get; }

    /// <summary>Materials it came with (glTF); the draw's own materials win.</summary>
    public IReadOnlyList<MaterialData> Materials { get; }

    /// <summary>Object-space box.</summary>
    public (Vector3 Min, Vector3 Max) Bounds { get; }

    /// <summary>Vertices.</summary>
    public int VertexCount => Vertices.Length / VertexFloats;

    /// <summary>Triangles.</summary>
    public int TriangleCount => Indices.Length / 3;
}

/// <summary>
/// A lit material's numbers: what <c>.kmat</c> parameters set (<c>baseColor</c>, <c>roughness</c>, <c>metallic</c>,
/// <c>emissive</c>, <c>emissiveStrength</c>). Textures and custom WGSL come later; the built-in lit model draws it.
/// </summary>
/// <param name="BaseColor">Linear RGBA.</param>
/// <param name="Roughness">0 smooth to 1 matte.</param>
/// <param name="Metallic">0 paint to 1 metal.</param>
/// <param name="Emissive">Linear RGB the surface gives off.</param>
/// <param name="EmissiveStrength">Multiplies <paramref name="Emissive"/>.</param>
public sealed record MaterialData(Vector4 BaseColor, float Roughness = 0.5f, float Metallic = 0f, Vector3 Emissive = default, float EmissiveStrength = 0f)
{
    /// <summary>Mid grey, fairly rough.</summary>
    public static MaterialData Default { get; } = new(new Vector4(0.5f, 0.5f, 0.5f, 1f), 0.7f);

    /// <summary>The shaders the built-in lit model answers to in a <c>.kmat</c>.</summary>
    public static readonly string[] LitShaders = ["shaders/lit.wgsl", "koto:lit"];

    /// <summary>Read a <c>.kmat</c>'s parameters. Unknown parameters are kept in the file and ignored here.</summary>
    /// <param name="kmat">The file's JSON.</param>
    /// <param name="name">For errors.</param>
    public static MaterialData FromKmat(JsonObject kmat, string name = "material")
    {
        if (kmat["shader"] is JsonValue s && !LitShaders.Contains(s.GetValue<string>()))
        {
            throw new FormatException($"{name}: shader {s} is not the built-in lit model; custom WGSL materials arrive later in M3");
        }

        JsonObject p = kmat["parameters"] as JsonObject ?? [];
        Vector4 baseColor = Vec(p["baseColor"], new Vector4(0.5f, 0.5f, 0.5f, 1));
        Vector4 emissive = Vec(p["emissive"], Vector4.Zero);
        return new MaterialData(
            baseColor,
            Clamp01(Num(p["roughness"], 0.5f)),
            Clamp01(Num(p["metallic"], 0f)),
            new Vector3(emissive.X, emissive.Y, emissive.Z),
            System.Math.Max(0, Num(p["emissiveStrength"], emissive == Vector4.Zero ? 0 : 1)));
    }

    private static float Clamp01(float v) => System.Math.Clamp(v, 0f, 1f);

    private static float Num(JsonNode? n, float d) => n is JsonValue v ? (float)v.GetValue<double>() : d;

    private static Vector4 Vec(JsonNode? n, Vector4 d)
    {
        if (n is not JsonArray a)
        {
            return d;
        }

        float At(int i, float dv) => i < a.Count ? (float)a[i]!.GetValue<double>() : dv;
        return new Vector4(At(0, d.X), At(1, d.Y), At(2, d.Z), At(3, 1));
    }

    /// <inheritdoc/>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"base {BaseColor}, rough {Roughness}, metal {Metallic}");
}
