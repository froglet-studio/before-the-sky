using System.Text.Json.Nodes;
using Koto.Core.Scenes;

namespace Koto.Editor.Model;

/// <summary>
/// The edits the entity and prefab tools make to a scene document, written once so the UI, scripts and Claude all
/// store a change the same way: directly on the scene's own entities, as instance fields or overrides on a prefab's.
/// </summary>
public static class SceneEdits
{
    /// <summary>Set a component's field, or the whole component when <paramref name="field"/> is null.</summary>
    /// <param name="c">The edit.</param>
    /// <param name="id">The entity.</param>
    /// <param name="component">The component's type name.</param>
    /// <param name="field">A dot path inside it, or null.</param>
    /// <param name="value">The value.</param>
    public static void SetField(EditContext c, Guid id, string component, string? field, JsonNode? value)
    {
        CheckComponentName(component);
        EntityPlace place = c.Scene.Place(id);
        if (field is null && value is not JsonObject)
        {
            throw new ArgumentException($"setting the whole {component} needs an object value");
        }

        switch (place.Origin)
        {
            case EntityOrigin.Scene or EntityOrigin.InstanceAdded:
                EntityDef e = Def(c, place);
                if (field is null)
                {
                    e.Components[component] = value!.DeepClone();
                }
                else
                {
                    JsonObject comp = e.Components[component] as JsonObject ?? [];
                    e.Components[component] = comp;
                    JsonPath.Set(comp, field, value);
                }

                break;
            case EntityOrigin.InstanceRoot when component == "Transform":
                PrefabInstanceDef inst = c.Scene.Instance(place.Instance);
                JsonObject current = c.Scene.Components(id)["Transform"]!.AsObject();
                if (field is null)
                {
                    current = value!.AsObject();
                }
                else
                {
                    JsonPath.Set(current, field, value);
                }

                inst.Transform ??= [];
                foreach ((string k, JsonNode? v) in current)
                {
                    if (field is null || JsonPath.Under(field, k))
                    {
                        inst.Transform[k] = v?.DeepClone();
                    }
                }

                break;
            default:
                PrefabInstanceDef owner = c.Scene.Instance(place.Instance);
                if (field is null)
                {
                    if (value!.AsObject().Count == 0)
                    {
                        throw new ArgumentException($"adding an empty {component} to a prefab's entity: give at least one field, or add it in the prefab");
                    }

                    foreach ((string k, JsonNode? v) in value.AsObject())
                    {
                        Override(owner.Overrides, place.Inner, component, k, v);
                    }
                }
                else
                {
                    Override(owner.Overrides, place.Inner, component, field, value);
                }

                break;
        }
    }

    /// <summary>Add or replace an override; overrides under the same path go, since the new one covers them.</summary>
    /// <param name="list">The overrides.</param>
    /// <param name="entity">The entity inside the prefab.</param>
    /// <param name="component">The component.</param>
    /// <param name="path">The field path.</param>
    /// <param name="value">The value.</param>
    public static void Override(List<OverrideDef> list, Guid entity, string component, string path, JsonNode? value)
    {
        list.RemoveAll(o => o.Entity == entity && o.Component == component && o.Path != path && JsonPath.Under(o.Path, path));
        var def = new OverrideDef(entity, component, path, value?.DeepClone());
        int at = list.FindIndex(o => o.Entity == entity && o.Component == component && o.Path == path);
        if (at >= 0)
        {
            list[at] = def;
        }
        else
        {
            list.Add(def);
        }
    }

    /// <summary>Remove a component from one of the scene's own entities (or an instance's added one).</summary>
    /// <param name="c">The edit.</param>
    /// <param name="id">The entity.</param>
    /// <param name="component">The component.</param>
    public static void RemoveComponent(EditContext c, Guid id, string component)
    {
        EntityPlace place = c.Scene.Place(id);
        if (place.Origin is not (EntityOrigin.Scene or EntityOrigin.InstanceAdded))
        {
            throw new InvalidOperationException($"{c.Scene.NameOf(id)} comes from a prefab: remove {component} in the prefab, or apply after removing it there");
        }

        if (!Def(c, place).Components.Remove(component))
        {
            throw new KeyNotFoundException($"{c.Scene.NameOf(id)} has no {component}");
        }
    }

    /// <summary>Rename an entity.</summary>
    /// <param name="c">The edit.</param>
    /// <param name="id">The entity.</param>
    /// <param name="name">The new name.</param>
    public static void Rename(EditContext c, Guid id, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        EntityPlace place = c.Scene.Place(id);
        switch (place.Origin)
        {
            case EntityOrigin.InstanceRoot:
                c.Scene.Instance(place.Instance).Name = name;
                break;
            case EntityOrigin.InstancePart:
                throw new InvalidOperationException($"{c.Scene.NameOf(id)} comes from a prefab and only the root's name can change per instance; rename it in the prefab");
            default:
                Def(c, place).Name = name;
                break;
        }
    }

    /// <summary>Turn an entity on or off.</summary>
    /// <param name="c">The edit.</param>
    /// <param name="id">The entity.</param>
    /// <param name="active">On or off.</param>
    public static void SetActive(EditContext c, Guid id, bool active)
    {
        EntityPlace place = c.Scene.Place(id);
        if (place.Origin is not (EntityOrigin.Scene or EntityOrigin.InstanceAdded))
        {
            throw new InvalidOperationException($"{c.Scene.NameOf(id)} comes from a prefab: the format has no active override yet, so change it in the prefab");
        }

        Def(c, place).Active = active;
    }

    /// <summary>Move an entity under another, or to the top.</summary>
    /// <param name="c">The edit.</param>
    /// <param name="id">The entity.</param>
    /// <param name="parent">The new parent, or null.</param>
    public static void Reparent(EditContext c, Guid id, Guid? parent)
    {
        EntityPlace place = c.Scene.Place(id);
        if (parent is Guid p)
        {
            c.Scene.Place(p);
            if (c.Scene.Subtree(id).Contains(p))
            {
                throw new InvalidOperationException($"{c.Scene.NameOf(p)} is under {c.Scene.NameOf(id)}; an entity cannot go under itself");
            }
        }

        switch (place.Origin)
        {
            case EntityOrigin.Scene:
                Def(c, place).Parent = parent;
                break;
            case EntityOrigin.InstanceRoot:
                c.Scene.Instance(place.Instance).Parent = parent;
                break;
            case EntityOrigin.InstanceAdded:
                Def(c, place).Parent = parent is Guid pp ? Inner(c, pp, place.Instance) : null;
                break;
            default:
                throw new InvalidOperationException($"{c.Scene.NameOf(id)} comes from a prefab; move the whole instance, or change the prefab");
        }
    }

    /// <summary>Delete an entity and everything under it.</summary>
    /// <param name="c">The edit.</param>
    /// <param name="id">The entity.</param>
    public static void Delete(EditContext c, Guid id)
    {
        foreach (Guid d in c.Scene.Subtree(id).ToList())
        {
            EntityPlace place = c.Scene.Place(d);
            switch (place.Origin)
            {
                case EntityOrigin.Scene:
                    c.Doc.Entities.RemoveAll(e => e.Id == d);
                    break;
                case EntityOrigin.InstanceRoot:
                    c.Doc.PrefabInstances.RemoveAll(i => i.Id == place.Instance);
                    break;
                case EntityOrigin.InstanceAdded:
                    c.Doc.PrefabInstances.Find(i => i.Id == place.Instance)?.AddedEntities.RemoveAll(e => e.Id == d);
                    break;
                case EntityOrigin.InstancePart:
                    PrefabInstanceDef? inst = c.Doc.PrefabInstances.Find(i => i.Id == place.Instance);
                    if (inst is not null && !inst.RemovedEntities.Contains(place.Inner))
                    {
                        inst.RemovedEntities.Add(place.Inner);
                        inst.Overrides.RemoveAll(o => o.Entity == place.Inner);
                    }

                    break;
            }
        }
    }

    /// <summary>Make an entity, under a parent or at the top. Under a prefab's entity it is added to that instance.</summary>
    /// <param name="c">The edit.</param>
    /// <param name="def">The new entity (its parent is a scene id).</param>
    public static void Create(EditContext c, EntityDef def)
    {
        if (c.Scene.Contains(def.Id))
        {
            throw new InvalidOperationException($"an entity {KotoFiles.Text(def.Id)} is already in the scene");
        }

        if (def.Parent is Guid p)
        {
            EntityPlace pp = c.Scene.Place(p);
            if (pp.Origin != EntityOrigin.Scene)
            {
                def.Parent = Inner(c, p, pp.Instance);
                c.Scene.Instance(pp.Instance).AddedEntities.Add(def);
                return;
            }
        }

        c.Doc.Entities.Add(def);
    }

    /// <summary>The id a parent has inside an instance's prefab (or its own, for added entities).</summary>
    private static Guid Inner(EditContext c, Guid parent, Guid instance)
    {
        EntityPlace pp = c.Scene.Place(parent);
        if (pp.Instance != instance)
        {
            throw new InvalidOperationException($"{c.Scene.NameOf(parent)} belongs to another prefab instance");
        }

        return pp.Inner;
    }

    /// <summary>The written entity for a scene or added entity.</summary>
    private static EntityDef Def(EditContext c, EntityPlace place) => place.Origin == EntityOrigin.Scene
        ? c.Doc.Entities.Find(e => e.Id == place.Id)!
        : c.Scene.Instance(place.Instance).AddedEntities.Find(e => e.Id == place.Id)!;

    private static void CheckComponentName(string component)
    {
        if (component.Length == 0 || !char.IsUpper(component[0]) || !component.All(char.IsLetterOrDigit))
        {
            throw new ArgumentException($"'{component}' is not a component name (PascalCase letters and digits, like RigidBody)");
        }
    }
}
