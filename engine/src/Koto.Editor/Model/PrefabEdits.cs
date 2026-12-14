using System.Text.Json.Nodes;
using Koto.Core.Scenes;

namespace Koto.Editor.Model;

/// <summary>Prefab edits that write prefab files: make one from scene entities, and apply an instance's changes to it.</summary>
public static class PrefabEdits
{
    /// <summary>
    /// Make a prefab from one of the scene's own entities and everything under it, write it, and put an instance of it
    /// where the entities were. Prefab instances under the entity become nested prefabs.
    /// </summary>
    /// <param name="c">The edit.</param>
    /// <param name="id">The entity that becomes the prefab's root.</param>
    /// <param name="path">The new prefab's path, project relative, ending in .kprefab.</param>
    /// <returns>The new prefab's GUID and the instance's GUID.</returns>
    public static (Guid Prefab, Guid Instance) Create(EditContext c, Guid id, string path)
    {
        if (!path.EndsWith(".kprefab", StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{path}': prefabs end in .kprefab");
        }

        if (c.ReadFile(path) is not null)
        {
            throw new InvalidOperationException($"{path} already exists");
        }

        SceneDocument s = c.Scene;
        if (s.Place(id).Origin != EntityOrigin.Scene)
        {
            throw new InvalidOperationException($"{s.NameOf(id)} comes from a prefab instance; make prefabs from the scene's own entities");
        }

        var entities = new List<EntityDef>();
        var nested = new List<PrefabInstanceDef>();
        foreach (Guid d in s.Subtree(id))
        {
            EntityPlace place = s.Place(d);
            switch (place.Origin)
            {
                case EntityOrigin.Scene:
                    entities.Add(c.Doc.Entities.Find(e => e.Id == d)!);
                    break;
                case EntityOrigin.InstanceRoot:
                    nested.Add(s.Instance(place.Instance));
                    break;
                case EntityOrigin.InstancePart:
                    break;
                default:
                    throw new InvalidOperationException($"{s.NameOf(d)} was added to a prefab instance; apply or delete it first");
            }
        }

        EntityDef root = entities[0];
        JsonObject? oldTransform = root.Components["Transform"]?.DeepClone().AsObject();
        var prefab = new PrefabDoc
        {
            Schema = c.Editor.SchemaHint(path, "kprefab"),
            Id = Guid.CreateVersion7(),
            Root = root.Id,
            Entities = [.. entities.Select(Clone)],
            PrefabInstances = [.. nested],
        };
        EntityDef proot = prefab.Entities[0];
        Guid? parent = proot.Parent;
        proot.Parent = null;
        if (proot.Components["Transform"] is JsonObject t)
        {
            t.Remove("position");
            if (t.Count == 0)
            {
                proot.Components.Remove("Transform");
            }
        }

        c.WriteFile(path, KotoFiles.Write(prefab));
        c.Editor.AfterFilesChanged([path]);

        c.Doc.Entities.RemoveAll(e => entities.Contains(e));
        c.Doc.PrefabInstances.RemoveAll(nested.Contains);
        var inst = new PrefabInstanceDef
        {
            Id = Guid.CreateVersion7(),
            Prefab = new AssetRef(prefab.Id, path),
            Parent = parent,
            Transform = oldTransform?["position"] is JsonNode pos ? new JsonObject { ["position"] = pos.DeepClone() } : null,
        };
        c.Doc.PrefabInstances.Add(inst);
        return (prefab.Id, inst.Id);
    }

    /// <summary>
    /// Write an instance's overrides, removals and additions into its prefab, then clear them from the instance. The
    /// root's name and transform stay with the instance: they are where this one sits, not what the prefab is.
    /// </summary>
    /// <param name="c">The edit.</param>
    /// <param name="instance">The instance.</param>
    /// <returns>The prefab's path.</returns>
    public static string Apply(EditContext c, Guid instance)
    {
        PrefabInstanceDef inst = c.Scene.Instance(instance);
        AssetEntry entry = c.Editor.Assets.Find(inst.Prefab.Guid) ?? throw new KeyNotFoundException($"prefab {KotoFiles.Text(inst.Prefab.Guid)} is not in the project");
        PrefabDoc p = KotoFiles.ReadPrefab(c.ReadFile(entry.Path)!);
        AssetDatabase assets = c.Editor.Assets;
        foreach (OverrideDef o in inst.Overrides)
        {
            ApplyOverride(p, o, assets);
        }

        foreach (Guid r in inst.RemovedEntities)
        {
            if (p.Entities.Exists(e => e.Id == r))
            {
                var gone = new HashSet<Guid> { r };
                bool more = true;
                while (more)
                {
                    more = false;
                    foreach (EntityDef e in p.Entities)
                    {
                        if (e.Parent is Guid par && gone.Contains(par) && gone.Add(e.Id))
                        {
                            more = true;
                        }
                    }
                }

                if (gone.Contains(p.Root))
                {
                    throw new InvalidOperationException("an instance cannot remove its prefab's root");
                }

                p.Entities.RemoveAll(e => gone.Contains(e.Id));
                p.PrefabInstances.RemoveAll(n => n.Parent is Guid np && gone.Contains(np));
            }
            else
            {
                (PrefabInstanceDef n, Guid inner) = Nested(p, r, assets);
                n.RemovedEntities.Add(inner);
            }
        }

        foreach (EntityDef a in inst.AddedEntities)
        {
            p.Entities.Add(Clone(a));
        }

        c.WriteFile(entry.Path, KotoFiles.Write(p));
        c.Editor.AfterFilesChanged([entry.Path]);
        inst.Overrides.Clear();
        inst.RemovedEntities.Clear();
        inst.AddedEntities.Clear();
        return entry.Path;
    }

    private static void ApplyOverride(PrefabDoc p, OverrideDef o, AssetDatabase assets)
    {
        if (p.Entities.Find(e => e.Id == o.Entity) is EntityDef own)
        {
            JsonObject comp = own.Components[o.Component] as JsonObject ?? [];
            own.Components[o.Component] = comp;
            JsonPath.Set(comp, o.Path, o.Value);
            return;
        }

        if (p.VariantOf is not null && SceneLoader.Flatten(assets.Prefab(p.VariantOf), assets.Prefab).Exists(e => e.Id == o.Entity))
        {
            SceneEdits.Override(p.BaseOverrides, o.Entity, o.Component, o.Path, o.Value);
            return;
        }

        (PrefabInstanceDef n, Guid inner) = Nested(p, o.Entity, assets);
        SceneEdits.Override(n.Overrides, inner, o.Component, o.Path, o.Value);
    }

    /// <summary>The nested instance inside a prefab that placed an entity, and the entity's id inside that one.</summary>
    private static (PrefabInstanceDef Instance, Guid Inner) Nested(PrefabDoc p, Guid id, AssetDatabase assets)
    {
        foreach (PrefabInstanceDef n in p.PrefabInstances)
        {
            foreach (EntityDef e in SceneLoader.Flatten(assets.Prefab(n.Prefab), assets.Prefab))
            {
                if (SceneLoader.Derive(n.Id, e.Id) == id)
                {
                    return (n, e.Id);
                }
            }
        }

        throw new InvalidOperationException($"entity {KotoFiles.Text(id)} is not in the prefab");
    }

    private static EntityDef Clone(EntityDef e) => new()
    {
        Id = e.Id,
        Name = e.Name,
        Parent = e.Parent,
        Active = e.Active,
        Components = e.Components.DeepClone().AsObject(),
    };
}
