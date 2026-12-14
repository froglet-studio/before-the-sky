using System.Text.Json;
using System.Text.Json.Nodes;
using Koto.Core.Scenes;

namespace Koto.Editor.Model;

/// <summary>What an asset is, from its extension.</summary>
public enum AssetKind
{
    /// <summary>A <c>.kscene</c>.</summary>
    Scene,

    /// <summary>A <c>.kprefab</c>.</summary>
    Prefab,

    /// <summary>A <c>.kmat</c>.</summary>
    Material,

    /// <summary>A <c>.kphys</c>.</summary>
    Physics,

    /// <summary>Another Koto text format with an id (<c>.kgraph</c>, <c>.gfield</c>...).</summary>
    Data,

    /// <summary>An imported source (glTF, PNG, WAV...) with a <c>.meta</c> sidecar.</summary>
    Imported,
}

/// <summary>One asset the database knows.</summary>
/// <param name="Id">Its GUID: the truth every reference holds.</param>
/// <param name="Path">Project relative, forward slashes.</param>
/// <param name="Kind">What it is.</param>
public sealed record AssetEntry(Guid Id, string Path, AssetKind Kind);

/// <summary>
/// Every asset in the project's content roots, by GUID and by path. Koto's text formats carry their own <c>id</c>;
/// imported files get theirs from a <c>.meta</c> sidecar. Rebuilt by <see cref="Rescan"/> after any file change.
/// </summary>
public sealed class AssetDatabase
{
    /// <summary>Koto text formats that carry an id, by extension.</summary>
    public static readonly IReadOnlyDictionary<string, AssetKind> TextKinds = new Dictionary<string, AssetKind>(StringComparer.OrdinalIgnoreCase)
    {
        [".kscene"] = AssetKind.Scene,
        [".kprefab"] = AssetKind.Prefab,
        [".kmat"] = AssetKind.Material,
        [".kphys"] = AssetKind.Physics,
        [".kgraph"] = AssetKind.Data,
        [".gfield"] = AssetKind.Data,
        [".kland"] = AssetKind.Data,
    };

    private readonly Project project;
    private readonly EditorLog log;
    private readonly Dictionary<Guid, AssetEntry> byId = [];
    private readonly Dictionary<string, AssetEntry> byPath = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (DateTime Stamp, PrefabDoc Doc)> prefabCache = new(StringComparer.Ordinal);

    /// <summary>Make the database for a project and scan it.</summary>
    /// <param name="project">The project.</param>
    /// <param name="log">Where problems are reported.</param>
    public AssetDatabase(Project project, EditorLog log)
    {
        this.project = project;
        this.log = log;
        Rescan();
    }

    /// <summary>Every asset, sorted by path.</summary>
    public IReadOnlyList<AssetEntry> All => [.. byPath.Values.OrderBy(static a => a.Path, StringComparer.Ordinal)];

    /// <summary>Raised after a rescan.</summary>
    public event Action? Changed;

    /// <summary>Scan the content roots again.</summary>
    public void Rescan()
    {
        byId.Clear();
        byPath.Clear();
        foreach (string root in project.ContentRoots)
        {
            string dir = project.Full(root);
            foreach (string file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                string rel = project.Relative(file);
                if (byPath.ContainsKey(rel) || rel.EndsWith(".meta", StringComparison.Ordinal))
                {
                    continue;
                }

                AssetEntry? entry = Identify(file, rel);
                if (entry is null)
                {
                    continue;
                }

                if (byId.TryGetValue(entry.Id, out AssetEntry? twin))
                {
                    log.Warn("assets", $"{rel} has the same id as {twin.Path} ({KotoFiles.Text(entry.Id)}); keeping {twin.Path}");
                    continue;
                }

                byId[entry.Id] = entry;
                byPath[rel] = entry;
            }
        }

        Changed?.Invoke();
    }

    /// <summary>The asset with this GUID, or null.</summary>
    /// <param name="id">The GUID.</param>
    public AssetEntry? Find(Guid id) => byId.GetValueOrDefault(id);

    /// <summary>The asset at this project-relative path, or null.</summary>
    /// <param name="path">The path.</param>
    public AssetEntry? Find(string path) => byPath.GetValueOrDefault(path);

    /// <summary>An asset named by GUID text or by path.</summary>
    /// <param name="guidOrPath">Either.</param>
    /// <exception cref="KeyNotFoundException">Neither names an asset.</exception>
    public AssetEntry Resolve(string guidOrPath) =>
        (Guid.TryParse(guidOrPath, out Guid g) ? Find(g) : Find(guidOrPath.Replace('\\', '/')))
        ?? throw new KeyNotFoundException($"no asset '{guidOrPath}' in the project");

    /// <summary>Read a prefab by reference (GUID first; the path is only a hint). Cached until the file changes.</summary>
    /// <param name="r">The reference.</param>
    public PrefabDoc Prefab(AssetRef r)
    {
        AssetEntry entry = Find(r.Guid) ?? throw new FileNotFoundException($"prefab {KotoFiles.Text(r.Guid)} ({r.Path ?? "no path"}) is not in the project");
        if (entry.Kind != AssetKind.Prefab)
        {
            throw new FormatException($"{entry.Path} is a {entry.Kind}, not a prefab");
        }

        string full = project.Full(entry.Path);
        DateTime stamp = File.GetLastWriteTimeUtc(full);
        if (prefabCache.TryGetValue(entry.Path, out var hit) && hit.Stamp == stamp)
        {
            return hit.Doc;
        }

        PrefabDoc doc = KotoFiles.ReadPrefab(File.ReadAllText(full));
        prefabCache[entry.Path] = (stamp, doc);
        return doc;
    }

    /// <summary>Forget cached prefabs (after a command rewrites one within the file system's time resolution).</summary>
    public void ForgetCache() => prefabCache.Clear();

    /// <summary>The meta sidecar's path for an imported file.</summary>
    /// <param name="path">The file, project relative.</param>
    public static string MetaOf(string path) => path + ".meta";

    private AssetEntry? Identify(string file, string rel)
    {
        string ext = Path.GetExtension(file);
        try
        {
            if (TextKinds.TryGetValue(ext, out AssetKind kind))
            {
                using JsonDocument d = JsonDocument.Parse(File.ReadAllText(file));
                return d.RootElement.TryGetProperty("id", out JsonElement id) && Guid.TryParse(id.GetString(), out Guid g)
                    ? new AssetEntry(g, rel, kind)
                    : null;
            }

            string meta = file + ".meta";
            if (File.Exists(meta))
            {
                JsonNode? m = JsonNode.Parse(File.ReadAllText(meta));
                return Guid.TryParse((string?)m?["guid"], out Guid g) ? new AssetEntry(g, rel, AssetKind.Imported) : null;
            }
        }
        catch (Exception e) when (e is JsonException or IOException or FormatException or InvalidOperationException)
        {
            log.Warn("assets", $"{rel}: {e.Message}");
        }

        return null;
    }
}
