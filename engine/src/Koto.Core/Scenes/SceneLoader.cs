using System.Globalization;
using System.Text.Json.Nodes;
using Koto.Core.Ecs;
using Koto.Math;

namespace Koto.Core.Scenes;

/// <summary>Finds a prefab by reference. The host supplies it (files on disk, a cooked pack, the editor's asset database).</summary>
/// <param name="prefab">The reference.</param>
/// <returns>The prefab.</returns>
public delegate PrefabDoc PrefabSource(AssetRef prefab);

/// <summary>
/// Turns a scene into entities: its own entities, then each prefab instance expanded (nested prefabs and variants
/// included) with its overrides, removals and additions applied. A prefab's entity placed in a scene gets a GUID
/// derived from the instance's GUID and its own, so the same file always loads to the same ids.
/// </summary>
public static class SceneLoader
{
    private const int MaxDepth = 16;

    /// <summary>Load a scene into a world.</summary>
    /// <param name="scene">The scene.</param>
    /// <param name="prefabs">Where prefabs come from.</param>
    /// <param name="world">The world to add to.</param>
    /// <returns>The new entities by GUID.</returns>
    public static Dictionary<Guid, Entity> Load(SceneDoc scene, PrefabSource prefabs, World world)
    {
        var flat = new List<EntityDef>();
        var from = new Dictionary<Guid, Guid>();
        foreach (EntityDef e in scene.Entities)
        {
            flat.Add(Clone(e));
        }

        foreach (PrefabInstanceDef i in scene.PrefabInstances)
        {
            Expand(i, prefabs, flat, from, 0);
        }

        var ids = new Dictionary<Guid, Entity>();
        foreach (EntityDef d in flat)
        {
            if (ids.ContainsKey(d.Id))
            {
                throw new FormatException($"entity {KotoFiles.Text(d.Id)} appears twice");
            }

            ids[d.Id] = world.Create();
        }

        foreach (EntityDef d in flat)
        {
            Entity e = ids[d.Id];
            world.Set(e, new EntityInfo(d.Id, d.Name, d.Active, from.GetValueOrDefault(d.Id)));
            if (d.Parent is Guid p)
            {
                world.Set(e, new Parent(ids.TryGetValue(p, out Entity pe) ? pe : throw new FormatException($"{d.Name}: parent {KotoFiles.Text(p)} not found")));
            }

            world.Set(e, ReadTransform(d.Components["Transform"] as JsonObject));
            var data = new SortedDictionary<string, JsonObject>(StringComparer.Ordinal);
            foreach ((string name, JsonNode? value) in d.Components)
            {
                if (name != "Transform")
                {
                    data[name] = value?.DeepClone().AsObject() ?? [];
                }
            }

            if (data.Count > 0)
            {
                world.Set(e, new DataComponents(data));
            }
        }

        return ids;
    }

    /// <summary>A prefab's entities, with nested prefabs and its variant base expanded (ids as inside the prefab).</summary>
    /// <param name="prefab">The prefab.</param>
    /// <param name="prefabs">Where nested prefabs come from.</param>
    public static List<EntityDef> Flatten(PrefabDoc prefab, PrefabSource prefabs) => Flatten(prefab, prefabs, [], 0);

    /// <summary>The GUID of a prefab's entity placed by an instance.</summary>
    /// <param name="instance">The instance's GUID.</param>
    /// <param name="entity">The entity's GUID inside the prefab.</param>
    public static Guid Derive(Guid instance, Guid entity)
    {
        // FNV-1a 64 over both GUIDs, twice with different offsets, shaped as a version 8 GUID
        Span<byte> a = stackalloc byte[32];
        instance.TryWriteBytes(a[..16]);
        entity.TryWriteBytes(a[16..]);
        Span<byte> g = stackalloc byte[16];
        BitConverter.TryWriteBytes(g[..8], Fnv(a, 14695981039346656037UL));
        BitConverter.TryWriteBytes(g[8..], Fnv(a, 0x9E3779B97F4A7C15UL));
        g[7] = (byte)((g[7] & 0x0F) | 0x80);
        g[8] = (byte)((g[8] & 0x3F) | 0x80);
        return new Guid(g);
    }

    private static ulong Fnv(ReadOnlySpan<byte> bytes, ulong h)
    {
        unchecked
        {
            foreach (byte b in bytes)
            {
                h ^= b;
                h *= 1099511628211UL;
            }
        }

        return h;
    }

    private static void Expand(PrefabInstanceDef inst, PrefabSource prefabs, List<EntityDef> into, Dictionary<Guid, Guid> from, int depth)
    {
        PrefabDoc p = prefabs(inst.Prefab);
        List<EntityDef> inner = Flatten(p, prefabs, [], depth + 1);
        Guid root = p.VariantOf is not null && !inner.Exists(e => e.Id == p.Root) ? RootOf(inner) : p.Root;

        var removed = new HashSet<Guid>(inst.RemovedEntities);
        bool changed = true;
        while (changed)
        {
            changed = false;
            foreach (EntityDef e in inner)
            {
                if (e.Parent is Guid par && removed.Contains(par) && removed.Add(e.Id))
                {
                    changed = true;
                }
            }
        }

        var byId = inner.ToDictionary(static e => e.Id);
        foreach (OverrideDef o in inst.Overrides)
        {
            Apply(byId, o);
        }

        foreach (EntityDef e in inner)
        {
            if (removed.Contains(e.Id))
            {
                continue;
            }

            EntityDef d = Clone(e);
            d.Id = Derive(inst.Id, e.Id);
            d.Parent = e.Parent is Guid par ? Derive(inst.Id, par) : null;
            if (e.Id == root)
            {
                d.Parent = inst.Parent;
                if (inst.Name is not null)
                {
                    d.Name = inst.Name;
                }

                if (inst.Transform is not null)
                {
                    JsonObject t = d.Components["Transform"] as JsonObject ?? [];
                    foreach ((string k, JsonNode? v) in inst.Transform)
                    {
                        t[k] = v?.DeepClone();
                    }

                    d.Components["Transform"] = t;
                }
            }

            from[d.Id] = inst.Id;
            into.Add(d);
        }

        foreach (EntityDef a in inst.AddedEntities)
        {
            EntityDef d = Clone(a);
            if (d.Parent is Guid par && byId.ContainsKey(par))
            {
                d.Parent = Derive(inst.Id, par);
            }

            from[d.Id] = inst.Id;
            into.Add(d);
        }
    }

    private static List<EntityDef> Flatten(PrefabDoc p, PrefabSource prefabs, List<EntityDef> into, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new FormatException($"prefabs nest deeper than {MaxDepth} (a prefab that contains itself?)");
        }

        if (p.VariantOf is not null)
        {
            List<EntityDef> b = Flatten(prefabs(p.VariantOf), prefabs, [], depth + 1);
            var byId = b.ToDictionary(static e => e.Id);
            foreach (OverrideDef o in p.BaseOverrides)
            {
                Apply(byId, o);
            }

            into.AddRange(b);
        }

        foreach (EntityDef e in p.Entities)
        {
            into.Add(Clone(e));
        }

        var none = new Dictionary<Guid, Guid>();
        foreach (PrefabInstanceDef i in p.PrefabInstances)
        {
            Expand(i, prefabs, into, none, depth + 1);
        }

        return into;
    }

    private static Guid RootOf(List<EntityDef> list)
    {
        foreach (EntityDef e in list)
        {
            if (e.Parent is null)
            {
                return e.Id;
            }
        }

        throw new FormatException("prefab has no root");
    }

    /// <summary>Set one value inside a component, by a dot-separated path (array items by number).</summary>
    private static void Apply(Dictionary<Guid, EntityDef> byId, OverrideDef o)
    {
        if (!byId.TryGetValue(o.Entity, out EntityDef? e))
        {
            throw new FormatException($"override names entity {KotoFiles.Text(o.Entity)}, which the prefab does not have");
        }

        JsonNode node = e.Components[o.Component] ??= new JsonObject();
        string[] parts = o.Path.Split('.');
        for (int i = 0; i < parts.Length; i++)
        {
            bool last = i == parts.Length - 1;
            string key = parts[i];
            if (node is JsonArray arr && int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out int at))
            {
                if (at >= arr.Count)
                {
                    throw new FormatException($"override path {o.Path}: index {at} is past the end");
                }

                if (last)
                {
                    arr[at] = o.Value?.DeepClone();
                }
                else
                {
                    node = arr[at] ?? throw new FormatException($"override path {o.Path}: {key} is null");
                }
            }
            else if (node is JsonObject obj)
            {
                if (last)
                {
                    obj[key] = o.Value?.DeepClone();
                }
                else
                {
                    node = obj[key] ??= new JsonObject();
                }
            }
            else
            {
                throw new FormatException($"override path {o.Path}: {key} is not inside an object or array");
            }
        }
    }

    private static EntityDef Clone(EntityDef e) => new()
    {
        Id = e.Id,
        Name = e.Name,
        Parent = e.Parent,
        Active = e.Active,
        Components = e.Components.DeepClone().AsObject(),
    };

    /// <summary>A transform from its JSON; missing fields take the identity's.</summary>
    /// <param name="t">The fields, or null.</param>
    public static Transform ReadTransform(JsonObject? t)
    {
        if (t is null)
        {
            return Transform.Identity;
        }

        Vec3d p = t["position"] is JsonArray pa ? new Vec3d((double)pa[0]!, (double)pa[1]!, (double)pa[2]!) : Vec3d.Zero;
        Quatd r = t["rotation"] is JsonArray ra ? new Quatd((double)ra[0]!, (double)ra[1]!, (double)ra[2]!, (double)ra[3]!) : Quatd.Identity;
        Vec3d s = t["scale"] is JsonArray sa ? new Vec3d((double)sa[0]!, (double)sa[1]!, (double)sa[2]!) : new Vec3d(1, 1, 1);
        return new Transform(p, r, s);
    }
}
