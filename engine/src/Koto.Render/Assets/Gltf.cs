using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;

namespace Koto.Render.Assets;

/// <summary>
/// Reads glTF 2.0 meshes: <c>.gltf</c> (JSON, with buffers as data URIs or side files) and <c>.glb</c> (binary).
/// Every triangle primitive of every node in the default scene is baked into one <see cref="MeshData"/> with node
/// transforms applied, one submesh per primitive, and the file's metallic-roughness factors as materials. Missing
/// normals are rebuilt flat. Textures, skins and morph targets come later in M3 (skinning with characters).
/// </summary>
public static class Gltf
{
    private const uint GlbMagic = 0x46546C67; // "glTF"
    private const uint ChunkJson = 0x4E4F534A;
    private const uint ChunkBin = 0x004E4942;

    /// <summary>Read a .gltf or .glb.</summary>
    /// <param name="bytes">The file.</param>
    /// <param name="name">Its name, for errors and reports.</param>
    /// <param name="sideFile">Reads a buffer named by a relative URI (for .gltf with .bin files); null refuses them.</param>
    public static MeshData Load(byte[] bytes, string name, Func<string, byte[]>? sideFile = null)
    {
        JsonObject root;
        byte[]? bin = null;
        if (bytes.Length >= 12 && BinaryPrimitives.ReadUInt32LittleEndian(bytes) == GlbMagic)
        {
            (root, bin) = ReadGlb(bytes, name);
        }
        else
        {
            root = JsonNode.Parse(bytes) as JsonObject ?? throw new FormatException($"{name}: not a glTF JSON object");
        }

        string version = root["asset"]?["version"]?.GetValue<string>() ?? "";
        if (!version.StartsWith("2.", StringComparison.Ordinal))
        {
            throw new FormatException($"{name}: glTF version {version} is not 2.x");
        }

        var buffers = new List<byte[]>();
        foreach (JsonNode? b in root["buffers"] as JsonArray ?? [])
        {
            string? uri = b?["uri"]?.GetValue<string>();
            if (uri is null)
            {
                buffers.Add(bin ?? throw new FormatException($"{name}: a buffer has no uri and there is no GLB binary chunk"));
            }
            else if (uri.StartsWith("data:", StringComparison.Ordinal))
            {
                int comma = uri.IndexOf(',', StringComparison.Ordinal);
                if (comma < 0 || !uri[..comma].EndsWith(";base64", StringComparison.Ordinal))
                {
                    throw new FormatException($"{name}: only base64 data URIs are read");
                }

                buffers.Add(Convert.FromBase64String(uri[(comma + 1)..]));
            }
            else
            {
                buffers.Add(sideFile is null ? throw new FormatException($"{name}: buffer {uri} is a side file and none can be read here") : sideFile(Uri.UnescapeDataString(uri)));
            }
        }

        var reader = new Reader(root, buffers, name);
        var materials = new List<MaterialData>();
        foreach (JsonNode? m in root["materials"] as JsonArray ?? [])
        {
            JsonNode? pbr = m?["pbrMetallicRoughness"];
            float[] bc = Floats(pbr?["baseColorFactor"], [1, 1, 1, 1]);
            float[] em = Floats(m?["emissiveFactor"], [0, 0, 0]);
            float strength = m?["extensions"]?["KHR_materials_emissive_strength"]?["emissiveStrength"]?.GetValue<float>() ?? 1f;
            materials.Add(new MaterialData(
                new Vector4(bc[0], bc[1], bc[2], bc[3]),
                pbr?["roughnessFactor"]?.GetValue<float>() ?? 1f,
                pbr?["metallicFactor"]?.GetValue<float>() ?? 1f,
                new Vector3(em[0], em[1], em[2]),
                em.Any(static e => e > 0) ? strength : 0f));
        }

        var verts = new List<float>();
        var indices = new List<uint>();
        var subs = new List<SubMesh>();
        JsonArray nodes = root["nodes"] as JsonArray ?? [];
        int sceneIndex = root["scene"]?.GetValue<int>() ?? 0;
        JsonArray roots = root["scenes"]?[sceneIndex]?["nodes"] as JsonArray
            ?? [.. Enumerable.Range(0, nodes.Count).Where(i => !nodes.Any(n => (n?["children"] as JsonArray)?.Any(c => c!.GetValue<int>() == i) == true)).Select(i => (JsonNode)i)];

        void Visit(int ni, Matrix4x4 parent, int depth)
        {
            if (depth > 64)
            {
                throw new FormatException($"{name}: node tree deeper than 64 (a cycle?)");
            }

            JsonNode n = nodes[ni] ?? throw new FormatException($"{name}: node {ni} is missing");
            Matrix4x4 world = Local(n) * parent;
            if (n["mesh"] is JsonNode mi)
            {
                AddMesh(reader, root["meshes"]![mi.GetValue<int>()]!, world, verts, indices, subs, materials.Count);
            }

            foreach (JsonNode? c in n["children"] as JsonArray ?? [])
            {
                Visit(c!.GetValue<int>(), world, depth + 1);
            }
        }

        foreach (JsonNode? r in roots)
        {
            Visit(r!.GetValue<int>(), Matrix4x4.Identity, 0);
        }

        if (indices.Count == 0)
        {
            throw new FormatException($"{name}: no triangles in the default scene");
        }

        return new MeshData(name, [.. verts], [.. indices], subs, materials);
    }

    private static (JsonObject Json, byte[]? Bin) ReadGlb(byte[] bytes, string name)
    {
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4));
        uint length = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8));
        if (version != 2 || length > bytes.Length)
        {
            throw new FormatException($"{name}: GLB version {version} or length {length} is wrong");
        }

        JsonObject? json = null;
        byte[]? bin = null;
        for (int at = 12; at + 8 <= length;)
        {
            int size = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at));
            uint type = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 4));
            if (at + 8 + size > length)
            {
                throw new FormatException($"{name}: GLB chunk runs past the end");
            }

            byte[] data = bytes.AsSpan(at + 8, size).ToArray();
            if (type == ChunkJson)
            {
                json = JsonNode.Parse(Encoding.UTF8.GetString(data)) as JsonObject;
            }
            else if (type == ChunkBin && bin is null)
            {
                bin = data;
            }

            at += 8 + ((size + 3) & ~3);
        }

        return (json ?? throw new FormatException($"{name}: GLB has no JSON chunk"), bin);
    }

    private static Matrix4x4 Local(JsonNode n)
    {
        if (n["matrix"] is JsonArray m)
        {
            // glTF stores column-major for column vectors; read in order, that is System.Numerics' row-vector form
            float[] f = Floats(m, []);
            return new Matrix4x4(f[0], f[1], f[2], f[3], f[4], f[5], f[6], f[7], f[8], f[9], f[10], f[11], f[12], f[13], f[14], f[15]);
        }

        float[] t = Floats(n["translation"], [0, 0, 0]), r = Floats(n["rotation"], [0, 0, 0, 1]), s = Floats(n["scale"], [1, 1, 1]);
        return Matrix4x4.CreateScale(s[0], s[1], s[2])
            * Matrix4x4.CreateFromQuaternion(new Quaternion(r[0], r[1], r[2], r[3]))
            * Matrix4x4.CreateTranslation(t[0], t[1], t[2]);
    }

    private static void AddMesh(Reader rd, JsonNode mesh, Matrix4x4 world, List<float> verts, List<uint> indices, List<SubMesh> subs, int materialCount)
    {
        Matrix4x4 normalM = Matrix4x4.Invert(world, out Matrix4x4 inv) ? Matrix4x4.Transpose(inv) : world;
        bool flip = world.GetDeterminant() < 0;
        foreach (JsonNode? prim in mesh["primitives"] as JsonArray ?? [])
        {
            int mode = prim?["mode"]?.GetValue<int>() ?? 4;
            if (mode != 4)
            {
                continue; // points and lines are not drawn by the lit pipeline
            }

            JsonNode attrs = prim!["attributes"] ?? throw new FormatException($"{rd.Name}: primitive without attributes");
            float[] pos = rd.Floats(attrs["POSITION"]?.GetValue<int>() ?? throw new FormatException($"{rd.Name}: primitive without POSITION"), 3);
            int count = pos.Length / 3;
            float[]? nrm = attrs["NORMAL"] is JsonNode ni ? rd.Floats(ni.GetValue<int>(), 3) : null;
            float[]? uv = attrs["TEXCOORD_0"] is JsonNode ti ? rd.Floats(ti.GetValue<int>(), 2) : null;
            uint[] idx = prim["indices"] is JsonNode ii ? rd.Indices(ii.GetValue<int>()) : [.. Enumerable.Range(0, count).Select(static i => (uint)i)];
            if (flip)
            {
                for (int i = 0; i < idx.Length; i += 3)
                {
                    (idx[i + 1], idx[i + 2]) = (idx[i + 2], idx[i + 1]);
                }
            }

            var p = new Vector3[count];
            var n = new Vector3[count];
            for (int i = 0; i < count; i++)
            {
                p[i] = Vector3.Transform(new Vector3(pos[3 * i], pos[(3 * i) + 1], pos[(3 * i) + 2]), world);
                if (nrm is not null)
                {
                    n[i] = Vector3.Normalize(Vector3.TransformNormal(new Vector3(nrm[3 * i], nrm[(3 * i) + 1], nrm[(3 * i) + 2]), normalM));
                }
            }

            uint baseVertex = (uint)(verts.Count / MeshData.VertexFloats);
            int firstIndex = indices.Count;
            if (nrm is null)
            {
                // flat: one vertex per corner, so each face keeps its own normal
                for (int i = 0; i < idx.Length; i += 3)
                {
                    Vector3 a = p[idx[i]], b = p[idx[i + 1]], c = p[idx[i + 2]];
                    Vector3 fn = Vector3.Cross(b - a, c - a);
                    fn = fn.LengthSquared() > 0 ? Vector3.Normalize(fn) : Vector3.UnitY;
                    for (int k = 0; k < 3; k++)
                    {
                        uint vi = idx[i + k];
                        Push(verts, p[vi], fn, uv, (int)vi);
                        indices.Add((uint)(verts.Count / MeshData.VertexFloats) - 1);
                    }
                }
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    Push(verts, p[i], n[i], uv, i);
                }

                foreach (uint i in idx)
                {
                    if (i >= count)
                    {
                        throw new FormatException($"{rd.Name}: index {i} past {count} vertices");
                    }

                    indices.Add(baseVertex + i);
                }
            }

            int mat = prim["material"]?.GetValue<int>() ?? -1;
            subs.Add(new SubMesh(firstIndex, indices.Count - firstIndex, mat >= 0 && mat < materialCount ? mat : 0));
        }
    }

    private static void Push(List<float> verts, Vector3 p, Vector3 n, float[]? uv, int i) =>
        verts.AddRange([p.X, p.Y, p.Z, n.X, n.Y, n.Z, uv is null ? 0 : uv[2 * i], uv is null ? 0 : uv[(2 * i) + 1]]);

    private static float[] Floats(JsonNode? n, float[] d) => n is JsonArray a ? [.. a.Select(static x => x!.GetValue<float>())] : d;

    private sealed class Reader(JsonObject root, List<byte[]> buffers, string name)
    {
        public string Name => name;

        public float[] Floats(int accessor, int components)
        {
            (byte[] buf, int offset, int stride, int count, int ctype, int comps, bool normalized) = View(accessor);
            if (comps != components)
            {
                throw new FormatException($"{name}: accessor {accessor} has {comps} components, want {components}");
            }

            var f = new float[count * comps];
            for (int i = 0; i < count; i++)
            {
                for (int c = 0; c < comps; c++)
                {
                    int at = offset + (i * stride);
                    f[(i * comps) + c] = ctype switch
                    {
                        5126 => BinaryPrimitives.ReadSingleLittleEndian(buf.AsSpan(at + (4 * c))),
                        5121 => buf[at + c] / (normalized ? 255f : 1f),
                        5123 => BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(at + (2 * c))) / (normalized ? 65535f : 1f),
                        _ => throw new FormatException($"{name}: accessor {accessor} component type {ctype} is not read for vertex data"),
                    };
                }
            }

            return f;
        }

        public uint[] Indices(int accessor)
        {
            (byte[] buf, int offset, int stride, int count, int ctype, int _, bool _) = View(accessor);
            var r = new uint[count];
            for (int i = 0; i < count; i++)
            {
                int at = offset + (i * stride);
                r[i] = ctype switch
                {
                    5121 => buf[at],
                    5123 => BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(at)),
                    5125 => BinaryPrimitives.ReadUInt32LittleEndian(buf.AsSpan(at)),
                    _ => throw new FormatException($"{name}: index component type {ctype}"),
                };
            }

            return r;
        }

        private (byte[] Buf, int Offset, int Stride, int Count, int CType, int Comps, bool Normalized) View(int accessor)
        {
            JsonNode a = root["accessors"]?[accessor] ?? throw new FormatException($"{name}: accessor {accessor} is missing");
            if (a["sparse"] is not null)
            {
                throw new FormatException($"{name}: sparse accessors are not read");
            }

            int ctype = a["componentType"]!.GetValue<int>();
            int count = a["count"]!.GetValue<int>();
            int comps = a["type"]!.GetValue<string>() switch
            {
                "SCALAR" => 1,
                "VEC2" => 2,
                "VEC3" => 3,
                "VEC4" => 4,
                string t => throw new FormatException($"{name}: accessor type {t} is not read"),
            };
            int csize = ctype switch
            {
                5120 or 5121 => 1,
                5122 or 5123 => 2,
                _ => 4,
            };
            JsonNode bv = root["bufferViews"]?[a["bufferView"]?.GetValue<int>() ?? throw new FormatException($"{name}: accessor {accessor} has no bufferView")]
                ?? throw new FormatException($"{name}: bufferView missing");
            byte[] buf = buffers[bv["buffer"]!.GetValue<int>()];
            int offset = (bv["byteOffset"]?.GetValue<int>() ?? 0) + (a["byteOffset"]?.GetValue<int>() ?? 0);
            int stride = bv["byteStride"]?.GetValue<int>() ?? (csize * comps);
            if (count > 0 && offset + (stride * (count - 1)) + (csize * comps) > buf.Length)
            {
                throw new FormatException($"{name}: accessor {accessor} runs past its buffer");
            }

            return (buf, offset, stride, count, ctype, comps, a["normalized"]?.GetValue<bool>() ?? false);
        }
    }
}
