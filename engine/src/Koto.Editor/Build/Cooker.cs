using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Koto.Core.Scenes;
using Koto.Editor.Model;
using Koto.Runtime;

namespace Koto.Editor.Build;

/// <summary>What a cook did.</summary>
/// <param name="Pack">The pack written.</param>
/// <param name="Entries">Assets in it.</param>
/// <param name="Blobs">Distinct blobs in it (identical assets share one).</param>
/// <param name="Cooked">Assets cooked this time.</param>
/// <param name="Reused">Assets whose cooked bytes came from the cache.</param>
/// <param name="Bytes">The pack's size.</param>
/// <param name="BuildId">The build id written into the pack.</param>
/// <param name="Took">How long it took.</param>
public sealed record CookResult(string Pack, int Entries, int Blobs, int Cooked, int Reused, long Bytes, string BuildId, TimeSpan Took)
{
    /// <summary>As JSON, for tools.</summary>
    public JsonObject Json() => new()
    {
        ["pack"] = Pack,
        ["entries"] = Entries,
        ["blobs"] = Blobs,
        ["cooked"] = Cooked,
        ["reused"] = Reused,
        ["bytes"] = Bytes,
        ["build"] = BuildId,
        ["ms"] = (long)Took.TotalMilliseconds,
    };
}

/// <summary>
/// The cook: turns the project's editable files into the forms a game loads and packs them into <c>data.kpak</c>.
/// Each asset's cooked bytes are cached under a key that hashes everything the result depends on (the source bytes,
/// its <c>.meta</c> import settings, its kind and <see cref="Version"/>), so changing one asset re-cooks only that one
/// and changing the cooker re-cooks everything. Blobs in the pack are named by the hash of their bytes, so identical
/// assets are stored once.
/// </summary>
/// <remarks>
/// M5 cooks Koto's text formats to compact JSON (no <c>$schema</c>, no indentation) after checking that scenes and
/// prefabs read, and copies imported files as they are. GPU-ready textures and meshes come with the renderer (M3).
/// </remarks>
/// <param name="project">The project.</param>
/// <param name="assets">Its assets.</param>
/// <param name="cache">The cook cache folder (default: Library/cook in the project).</param>
public sealed class Cooker(Project project, AssetDatabase assets, string? cache = null)
{
    /// <summary>The cooker's version: part of every cache key, so a change to how assets cook re-cooks them all.</summary>
    public const string CurrentVersion = "koto-cook/1";

    /// <summary>The version used for cache keys (bars change it to see everything re-cook).</summary>
    public string Version { get; init; } = CurrentVersion;

    /// <summary>The cache folder.</summary>
    public string Cache { get; } = cache ?? project.Full("Library/cook");

    /// <summary>Cook every asset into a pack.</summary>
    /// <param name="packPath">Where the pack goes.</param>
    /// <param name="buildId">The build id to write in it (default: the time and a hash of its contents).</param>
    /// <exception cref="FormatException">An asset does not read.</exception>
    public CookResult Cook(string packPath, string? buildId = null)
    {
        var clock = Stopwatch.StartNew();
        string? startup = project.StartupScene;
        if (startup is not null && assets.Find(startup) is null)
        {
            throw new FileNotFoundException($"the startup scene {startup} is not in a content root, so it would not be in the build");
        }

        var pack = new PackWriter();
        int cooked = 0, reused = 0;
        foreach (AssetEntry a in assets.All)
        {
            (byte[] bytes, bool hit) = CookOne(a.Path, Kind(a.Kind));
            pack.Add(a.Path, a.Id, Kind(a.Kind), bytes);
            (hit ? ref reused : ref cooked)++;
        }

        // the project file rides along: the game reads its name, version and input map from it
        (byte[] proj, bool projHit) = CookOne(project.FileRelative, "project");
        pack.Add(project.FileRelative, Guid.Empty, "project", proj);
        (projHit ? ref reused : ref cooked)++;

        var info = new JsonObject
        {
            ["project"] = project.Name,
            ["version"] = (string?)project.Doc["version"] ?? "",
            ["startupScene"] = startup,
            ["cooker"] = Version,
        };
        string id = buildId ?? $"{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Short(pack)}";
        info["build"] = id;
        string full = Path.GetFullPath(packPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        string temp = full + ".tmp";
        using (FileStream f = File.Create(temp))
        {
            pack.Write(f, info);
        }

        File.Move(temp, full, overwrite: true);
        return new CookResult(full, pack.Entries.Count, pack.BlobCount, cooked, reused, new FileInfo(full).Length, id, clock.Elapsed);
    }

    /// <summary>The pack's kind name for an asset kind.</summary>
    /// <param name="k">The asset kind.</param>
    public static string Kind(AssetKind k) => k switch
    {
        AssetKind.Scene => "scene",
        AssetKind.Prefab => "prefab",
        AssetKind.Material => "material",
        AssetKind.Physics => "physics",
        AssetKind.Data => "data",
        _ => "file",
    };

    private (byte[] Bytes, bool Hit) CookOne(string rel, string kind)
    {
        string full = project.Full(rel);
        byte[] source = File.ReadAllBytes(full);
        string meta = AssetDatabase.MetaOf(full);
        byte[] settings = File.Exists(meta) ? File.ReadAllBytes(meta) : [];
        string key = Key(kind, source, settings);
        string cached = Path.Combine(Cache, key[..2], key);
        if (File.Exists(cached))
        {
            return (File.ReadAllBytes(cached), true);
        }

        byte[] bytes;
        try
        {
            bytes = Cook(rel, kind, source);
        }
        catch (Exception e) when (e is FormatException or System.Text.Json.JsonException or InvalidOperationException)
        {
            throw new FormatException($"{rel} does not cook: {e.Message}", e);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(cached)!);
        File.WriteAllBytes(cached + ".tmp", bytes);
        File.Move(cached + ".tmp", cached, overwrite: true);
        return (bytes, false);
    }

    private string Key(string kind, byte[] source, byte[] settings)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        h.AppendData(Encoding.UTF8.GetBytes($"{Version}\0{kind}\0{source.Length}\0"));
        h.AppendData(source);
        h.AppendData("\0"u8);
        h.AppendData(settings);
        return Convert.ToHexStringLower(h.GetHashAndReset());
    }

    private static byte[] Cook(string rel, string kind, byte[] source)
    {
        if (kind == "file")
        {
            return source;
        }

        string text = Encoding.UTF8.GetString(source);
        if (kind == "scene")
        {
            _ = KotoFiles.ReadScene(text);
        }
        else if (kind == "prefab")
        {
            _ = KotoFiles.ReadPrefab(text);
        }

        JsonObject o = JsonNode.Parse(text)?.AsObject() ?? throw new FormatException($"{rel} is not a JSON object");
        o.Remove("$schema");
        return Encoding.UTF8.GetBytes(o.ToJsonString());
    }

    private static string Short(PackWriter pack)
    {
        var sb = new StringBuilder();
        foreach (PackEntry e in pack.Entries.OrderBy(static e => e.Path, StringComparer.Ordinal))
        {
            sb.Append(e.Path).Append('=').Append(e.Blob).Append('\n');
        }

        return PackLayout.Hash(Encoding.UTF8.GetBytes(sb.ToString()))[..12];
    }
}
