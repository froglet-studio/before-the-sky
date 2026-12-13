using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Koto.Core.Scenes;

/// <summary>An asset by GUID, with an optional path kept only as a hint for people.</summary>
/// <param name="Guid">The truth.</param>
/// <param name="Path">The hint, or null.</param>
public sealed record AssetRef(Guid Guid, string? Path);

/// <summary>An entity as a file writes it.</summary>
public sealed class EntityDef
{
    /// <summary>Its GUID.</summary>
    public Guid Id;

    /// <summary>Its name.</summary>
    public string Name = "";

    /// <summary>Its parent's GUID, or null at the top.</summary>
    public Guid? Parent;

    /// <summary>Whether it takes part.</summary>
    public bool Active = true;

    /// <summary>Components by type name; each value is the component's fields.</summary>
    public JsonObject Components = [];
}

/// <summary>One changed value on an entity inside a prefab instance.</summary>
/// <param name="Entity">The entity's id inside the prefab.</param>
/// <param name="Component">The component's type name.</param>
/// <param name="Path">The field path, dot separated (array items by number).</param>
/// <param name="Value">The new value.</param>
public sealed record OverrideDef(Guid Entity, string Component, string Path, JsonNode? Value);

/// <summary>A prefab placed in a scene or in another prefab, and what it changes.</summary>
public sealed class PrefabInstanceDef
{
    /// <summary>Its GUID.</summary>
    public Guid Id;

    /// <summary>Its name, or null for the prefab's root name.</summary>
    public string? Name;

    /// <summary>The prefab.</summary>
    public AssetRef Prefab = new(Guid.Empty, null);

    /// <summary>The entity its root hangs under, or null.</summary>
    public Guid? Parent;

    /// <summary>Transform fields that replace the root's.</summary>
    public JsonObject? Transform;

    /// <summary>Changed values.</summary>
    public List<OverrideDef> Overrides = [];

    /// <summary>Prefab entities it leaves out (with their children).</summary>
    public List<Guid> RemovedEntities = [];

    /// <summary>Entities it adds.</summary>
    public List<EntityDef> AddedEntities = [];
}

/// <summary>A scene file (<c>.kscene</c>, <c>koto.scene/0</c>).</summary>
public sealed class SceneDoc
{
    /// <summary>The format this reads and writes.</summary>
    public const string Format = "koto.scene/0";

    /// <summary>The <c>$schema</c> hint, kept as found.</summary>
    public string? Schema;

    /// <summary>Its GUID.</summary>
    public Guid Id;

    /// <summary>The settings object as written (seed, gravity field, land), or null.</summary>
    public JsonObject? Settings;

    /// <summary>The scene's own entities.</summary>
    public List<EntityDef> Entities = [];

    /// <summary>The prefabs placed in it.</summary>
    public List<PrefabInstanceDef> PrefabInstances = [];

    /// <summary>The scene's seed (0 when unset).</summary>
    public uint Seed => Settings?["seed"] is JsonValue v ? v.GetValue<uint>() : 0;
}

/// <summary>A prefab file (<c>.kprefab</c>, <c>koto.prefab/0</c>).</summary>
public sealed class PrefabDoc
{
    /// <summary>The format this reads and writes.</summary>
    public const string Format = "koto.prefab/0";

    /// <summary>The <c>$schema</c> hint, kept as found.</summary>
    public string? Schema;

    /// <summary>Its GUID.</summary>
    public Guid Id;

    /// <summary>The base prefab when this is a variant.</summary>
    public AssetRef? VariantOf;

    /// <summary>For a variant: values it changes on the base.</summary>
    public List<OverrideDef> BaseOverrides = [];

    /// <summary>The root entity.</summary>
    public Guid Root;

    /// <summary>Its entities (for a variant, only what it adds).</summary>
    public List<EntityDef> Entities = [];

    /// <summary>Nested prefabs.</summary>
    public List<PrefabInstanceDef> PrefabInstances = [];
}

/// <summary>
/// Reads and writes scenes and prefabs. Saving writes one canonical form (fixed key order, two-space indent, no
/// default values), so saving what was loaded is a fixed point and diffs stay small.
/// </summary>
public static class KotoFiles
{
    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, IndentSize = 2 };

    /// <summary>Read a scene.</summary>
    /// <param name="json">The file's text.</param>
    public static SceneDoc ReadScene(string json)
    {
        JsonObject o = Root(json, SceneDoc.Format);
        return new SceneDoc
        {
            Schema = (string?)o["$schema"],
            Id = Id(o["id"]),
            Settings = o["settings"]?.AsObject().DeepClone().AsObject(),
            Entities = Entities(o["entities"]),
            PrefabInstances = Instances(o["prefabInstances"]),
        };
    }

    /// <summary>Read a prefab.</summary>
    /// <param name="json">The file's text.</param>
    public static PrefabDoc ReadPrefab(string json)
    {
        JsonObject o = Root(json, PrefabDoc.Format);
        return new PrefabDoc
        {
            Schema = (string?)o["$schema"],
            Id = Id(o["id"]),
            VariantOf = o["variantOf"] is JsonNode v ? Ref(v) : null,
            BaseOverrides = Overrides(o["baseOverrides"]),
            Root = Id(o["root"]),
            Entities = Entities(o["entities"]),
            PrefabInstances = Instances(o["prefabInstances"]),
        };
    }

    /// <summary>Write a scene in the canonical form.</summary>
    /// <param name="s">The scene.</param>
    public static string Write(SceneDoc s)
    {
        var o = new JsonObject();
        if (s.Schema is not null)
        {
            o["$schema"] = s.Schema;
        }

        o["format"] = SceneDoc.Format;
        o["id"] = Text(s.Id);
        if (s.Settings is not null)
        {
            o["settings"] = s.Settings.DeepClone();
        }

        o["entities"] = new JsonArray([.. s.Entities.Select(Entity)]);
        if (s.PrefabInstances.Count > 0)
        {
            o["prefabInstances"] = new JsonArray([.. s.PrefabInstances.Select(Instance)]);
        }

        return o.ToJsonString(Pretty) + "\n";
    }

    /// <summary>Write a prefab in the canonical form.</summary>
    /// <param name="p">The prefab.</param>
    public static string Write(PrefabDoc p)
    {
        var o = new JsonObject();
        if (p.Schema is not null)
        {
            o["$schema"] = p.Schema;
        }

        o["format"] = PrefabDoc.Format;
        o["id"] = Text(p.Id);
        if (p.VariantOf is not null)
        {
            o["variantOf"] = Ref(p.VariantOf);
        }

        if (p.BaseOverrides.Count > 0)
        {
            o["baseOverrides"] = new JsonArray([.. p.BaseOverrides.Select(Override)]);
        }

        o["root"] = Text(p.Root);
        o["entities"] = new JsonArray([.. p.Entities.Select(Entity)]);
        if (p.PrefabInstances.Count > 0)
        {
            o["prefabInstances"] = new JsonArray([.. p.PrefabInstances.Select(Instance)]);
        }

        return o.ToJsonString(Pretty) + "\n";
    }

    /// <summary>A GUID as the formats write it: lower case, 8-4-4-4-12.</summary>
    /// <param name="g">The GUID.</param>
    public static string Text(Guid g) => g.ToString("D", CultureInfo.InvariantCulture);

    private static JsonObject Root(string json, string format)
    {
        JsonObject o = JsonNode.Parse(json)?.AsObject() ?? throw new FormatException("not a JSON object");
        string? f = (string?)o["format"];
        return f == format ? o : throw new FormatException($"format is {f ?? "missing"}, want {format}");
    }

    private static Guid Id(JsonNode? n)
    {
        string s = (string?)n ?? throw new FormatException("missing id");
        return Guid.ParseExact(s, "D");
    }

    private static AssetRef Ref(JsonNode n) => new(Id(n["guid"]), (string?)n["path"]);

    private static JsonObject Ref(AssetRef r)
    {
        var o = new JsonObject { ["guid"] = Text(r.Guid) };
        if (r.Path is not null)
        {
            o["path"] = r.Path;
        }

        return o;
    }

    private static List<EntityDef> Entities(JsonNode? n) => n is JsonArray a ? [.. a.Select(static e => ReadEntity(e!))] : [];

    private static EntityDef ReadEntity(JsonNode e) => new()
    {
        Id = Id(e["id"]),
        Name = (string?)e["name"] ?? throw new FormatException("entity without a name"),
        Parent = e["parent"] is JsonNode p ? Id(p) : null,
        Active = e["active"] is not JsonNode act || (bool)act,
        Components = e["components"]?.DeepClone().AsObject() ?? [],
    };

    private static JsonObject Entity(EntityDef e)
    {
        var o = new JsonObject { ["id"] = Text(e.Id), ["name"] = e.Name };
        if (e.Parent is Guid p)
        {
            o["parent"] = Text(p);
        }

        if (!e.Active)
        {
            o["active"] = false;
        }

        if (e.Components.Count > 0)
        {
            o["components"] = e.Components.DeepClone();
        }

        return o;
    }

    private static List<OverrideDef> Overrides(JsonNode? n) => n is JsonArray a
        ? [.. a.Select(static x => new OverrideDef(Id(x!["entity"]), (string)x["component"]!, (string)x["path"]!, x["value"]?.DeepClone()))]
        : [];

    private static JsonObject Override(OverrideDef d) => new()
    {
        ["entity"] = Text(d.Entity),
        ["component"] = d.Component,
        ["path"] = d.Path,
        ["value"] = d.Value?.DeepClone(),
    };

    private static List<PrefabInstanceDef> Instances(JsonNode? n) => n is JsonArray a
        ? [.. a.Select(static x => new PrefabInstanceDef
        {
            Id = Id(x!["id"]),
            Name = (string?)x["name"],
            Prefab = Ref(x["prefab"]!),
            Parent = x["parent"] is JsonNode p ? Id(p) : null,
            Transform = x["transform"]?.DeepClone().AsObject(),
            Overrides = Overrides(x["overrides"]),
            RemovedEntities = x["removedEntities"] is JsonArray r ? [.. r.Select(Id)] : [],
            AddedEntities = Entities(x["addedEntities"]),
        })]
        : [];

    private static JsonObject Instance(PrefabInstanceDef i)
    {
        var o = new JsonObject { ["id"] = Text(i.Id) };
        if (i.Name is not null)
        {
            o["name"] = i.Name;
        }

        o["prefab"] = Ref(i.Prefab);
        if (i.Parent is Guid p)
        {
            o["parent"] = Text(p);
        }

        if (i.Transform is not null)
        {
            o["transform"] = i.Transform.DeepClone();
        }

        if (i.Overrides.Count > 0)
        {
            o["overrides"] = new JsonArray([.. i.Overrides.Select(Override)]);
        }

        if (i.RemovedEntities.Count > 0)
        {
            o["removedEntities"] = new JsonArray([.. i.RemovedEntities.Select(static g => (JsonNode)Text(g))]);
        }

        if (i.AddedEntities.Count > 0)
        {
            o["addedEntities"] = new JsonArray([.. i.AddedEntities.Select(Entity)]);
        }

        return o;
    }
}
