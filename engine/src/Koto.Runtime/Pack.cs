using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Koto.Core.Scenes;

namespace Koto.Runtime;

/// <summary>One asset in a pack: where it came from and which blob holds its cooked bytes.</summary>
/// <param name="Path">Its project-relative path when it was cooked.</param>
/// <param name="Guid">Its GUID, or <see cref="Guid.Empty"/> for files that have none.</param>
/// <param name="Kind">What it is: <c>scene</c>, <c>prefab</c>, <c>material</c>, <c>physics</c>, <c>file</c>...</param>
/// <param name="Blob">The SHA-256 of its cooked bytes, lower-case hex: the blob's name.</param>
/// <param name="Size">Its cooked size, bytes.</param>
public sealed record PackEntry(string Path, Guid Guid, string Kind, string Blob, long Size);

/// <summary>
/// The layout of <c>data.kpak</c>, the cooked data a build ships beside Game.exe. Blobs are stored once each under the
/// SHA-256 of their bytes (content addressed), so identical assets cost nothing twice.
/// <code>
/// 0   "KPAK"            magic
/// 4   u32               layout version (1)
/// 8   u64               manifest offset
/// 16  u64               manifest length
/// 24  blobs...          each 16-byte aligned
///     manifest          UTF-8 JSON: format, project, version, startupScene, cooker, entries[], blobs{hash: [offset, length]}
/// </code>
/// All integers are little-endian.
/// </summary>
public static class PackLayout
{
    /// <summary>The first four bytes.</summary>
    public static ReadOnlySpan<byte> Magic => "KPAK"u8;

    /// <summary>The layout version this code reads and writes.</summary>
    public const uint Version = 1;

    /// <summary>The manifest's format name.</summary>
    public const string Format = "koto.pack/1";

    /// <summary>The header's size in bytes.</summary>
    public const int HeaderSize = 24;

    /// <summary>The SHA-256 of some bytes, as lower-case hex.</summary>
    /// <param name="bytes">The bytes.</param>
    public static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}

/// <summary>Writes a pack. Add every cooked asset, then <see cref="Write"/>.</summary>
public sealed class PackWriter
{
    private readonly List<PackEntry> entries = [];
    private readonly SortedDictionary<string, byte[]> blobs = new(StringComparer.Ordinal);

    /// <summary>The entries added so far.</summary>
    public IReadOnlyList<PackEntry> Entries => entries;

    /// <summary>How many distinct blobs the pack holds.</summary>
    public int BlobCount => blobs.Count;

    /// <summary>Add a cooked asset. A blob already in the pack is not stored again.</summary>
    /// <param name="path">Its project-relative path.</param>
    /// <param name="guid">Its GUID, or empty.</param>
    /// <param name="kind">What it is.</param>
    /// <param name="cooked">Its cooked bytes.</param>
    /// <returns>The entry.</returns>
    public PackEntry Add(string path, Guid guid, string kind, byte[] cooked)
    {
        if (entries.Exists(e => e.Path == path))
        {
            throw new InvalidOperationException($"'{path}' is already in the pack");
        }

        string hash = PackLayout.Hash(cooked);
        blobs.TryAdd(hash, cooked);
        var entry = new PackEntry(path, guid, kind, hash, cooked.Length);
        entries.Add(entry);
        return entry;
    }

    /// <summary>Write the pack.</summary>
    /// <param name="to">Where.</param>
    /// <param name="info">The manifest's other fields: project, version, startupScene, cooker...</param>
    public void Write(Stream to, JsonObject info)
    {
        Span<byte> header = stackalloc byte[PackLayout.HeaderSize];
        PackLayout.Magic.CopyTo(header);
        BinaryPrimitives.WriteUInt32LittleEndian(header[4..], PackLayout.Version);
        long start = to.Position;
        to.Write(header);
        var where = new JsonObject();
        foreach ((string hash, byte[] bytes) in blobs)
        {
            Pad(to, start);
            where[hash] = new JsonArray(to.Position - start, bytes.Length);
            to.Write(bytes);
        }

        var manifest = (JsonObject)info.DeepClone();
        manifest["format"] = PackLayout.Format;
        manifest["entries"] = new JsonArray([.. entries.OrderBy(static e => e.Path, StringComparer.Ordinal).Select(static e => (JsonNode)new JsonObject
        {
            ["path"] = e.Path,
            ["guid"] = e.Guid == Guid.Empty ? null : KotoFiles.Text(e.Guid),
            ["kind"] = e.Kind,
            ["blob"] = e.Blob,
            ["size"] = e.Size,
        })]);
        manifest["blobs"] = where;
        byte[] m = Encoding.UTF8.GetBytes(manifest.ToJsonString());
        long at = to.Position - start;
        to.Write(m);
        long end = to.Position;
        BinaryPrimitives.WriteUInt64LittleEndian(header[8..], (ulong)at);
        BinaryPrimitives.WriteUInt64LittleEndian(header[16..], (ulong)m.Length);
        to.Position = start;
        to.Write(header);
        to.Position = end;
    }

    private static void Pad(Stream s, long start)
    {
        long n = (16 - ((s.Position - start) % 16)) % 16;
        for (long i = 0; i < n; i++)
        {
            s.WriteByte(0);
        }
    }
}

/// <summary>Reads a pack: its manifest, and each asset's bytes, checked against their hash.</summary>
public sealed class PackReader : IDisposable
{
    private readonly Stream stream;
    private readonly Dictionary<string, PackEntry> byPath = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, PackEntry> byGuid = [];
    private readonly Dictionary<string, (long Offset, long Length)> blobs = new(StringComparer.Ordinal);
    private readonly Dictionary<Guid, PrefabDoc> prefabs = [];

    /// <summary>Read a pack's header and manifest.</summary>
    /// <param name="stream">The pack, seekable. The reader owns it.</param>
    /// <exception cref="FormatException">Not a pack, or a layout this code does not read.</exception>
    public PackReader(Stream stream)
    {
        this.stream = stream;
        Span<byte> header = stackalloc byte[PackLayout.HeaderSize];
        stream.Position = 0;
        stream.ReadExactly(header);
        if (!header[..4].SequenceEqual(PackLayout.Magic))
        {
            throw new FormatException("not a Koto pack (no KPAK header)");
        }

        uint version = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (version != PackLayout.Version)
        {
            throw new FormatException($"pack layout {version}, this build reads {PackLayout.Version}");
        }

        long at = (long)BinaryPrimitives.ReadUInt64LittleEndian(header[8..]);
        long length = (long)BinaryPrimitives.ReadUInt64LittleEndian(header[16..]);
        if (at < PackLayout.HeaderSize || length <= 0 || at + length > stream.Length)
        {
            throw new FormatException("the pack's manifest is out of range (a cut-off file?)");
        }

        byte[] m = new byte[length];
        stream.Position = at;
        stream.ReadExactly(m);
        Manifest = JsonNode.Parse(m)?.AsObject() ?? throw new FormatException("the pack's manifest is not a JSON object");
        if ((string?)Manifest["format"] != PackLayout.Format)
        {
            throw new FormatException($"pack manifest format {(string?)Manifest["format"]}, want {PackLayout.Format}");
        }

        foreach ((string hash, JsonNode? v) in Manifest["blobs"]!.AsObject())
        {
            blobs[hash] = ((long)v![0]!, (long)v[1]!);
        }

        foreach (JsonNode? n in Manifest["entries"]!.AsArray())
        {
            var e = new PackEntry((string)n!["path"]!, n["guid"] is JsonNode g ? Guid.Parse((string)g!) : Guid.Empty, (string)n["kind"]!, (string)n["blob"]!, (long)n["size"]!);
            byPath[e.Path] = e;
            if (e.Guid != Guid.Empty)
            {
                byGuid[e.Guid] = e;
            }
        }
    }

    /// <summary>Open a pack file.</summary>
    /// <param name="path">The file.</param>
    public static PackReader Open(string path) => new(File.OpenRead(path));

    /// <summary>The manifest.</summary>
    public JsonObject Manifest { get; }

    /// <summary>Every entry, by path.</summary>
    public IReadOnlyCollection<PackEntry> Entries => byPath.Values;

    /// <summary>The project's startup scene, or null.</summary>
    public string? StartupScene => (string?)Manifest["startupScene"];

    /// <summary>The entry at a path, or null.</summary>
    /// <param name="path">Project relative.</param>
    public PackEntry? Find(string path) => byPath.GetValueOrDefault(path.Replace('\\', '/'));

    /// <summary>The entry with a GUID, or null.</summary>
    /// <param name="guid">The GUID.</param>
    public PackEntry? Find(Guid guid) => byGuid.GetValueOrDefault(guid);

    /// <summary>An entry's bytes, checked against its hash.</summary>
    /// <param name="e">The entry.</param>
    /// <exception cref="InvalidDataException">The bytes do not match their hash (a damaged pack).</exception>
    public byte[] Read(PackEntry e)
    {
        (long offset, long length) = blobs.TryGetValue(e.Blob, out var b) ? b : throw new InvalidDataException($"{e.Path}: blob {e.Blob} is missing");
        byte[] bytes = new byte[length];
        stream.Position = offset;
        stream.ReadExactly(bytes);
        return PackLayout.Hash(bytes) == e.Blob ? bytes : throw new InvalidDataException($"{e.Path}: its bytes do not match their hash; the pack is damaged");
    }

    /// <summary>A scene from the pack.</summary>
    /// <param name="path">Project relative.</param>
    public SceneDoc Scene(string path) =>
        KotoFiles.ReadScene(Encoding.UTF8.GetString(Read(Find(path) ?? throw new FileNotFoundException($"'{path}' is not in the pack"))));

    /// <summary>A prefab by reference (GUID first, then path): a <see cref="PrefabSource"/> for the scene loader.</summary>
    /// <param name="r">The reference.</param>
    public PrefabDoc Prefab(AssetRef r)
    {
        if (prefabs.TryGetValue(r.Guid, out PrefabDoc? p))
        {
            return p;
        }

        PackEntry e = Find(r.Guid) ?? (r.Path is string path ? Find(path) : null) ?? throw new FileNotFoundException($"prefab {KotoFiles.Text(r.Guid)} ({r.Path}) is not in the pack");
        p = KotoFiles.ReadPrefab(Encoding.UTF8.GetString(Read(e)));
        prefabs[r.Guid] = p;
        return p;
    }

    /// <inheritdoc/>
    public void Dispose() => stream.Dispose();
}
