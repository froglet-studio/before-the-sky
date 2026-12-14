using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Scenes;
using Koto.Editor.Model;

namespace Koto.Editor.Tools;

public static partial class EditorTools
{
    private static void SceneTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Add("scene.new", "Start a new, empty, unsaved scene (clears undo).", S.None, ToolKind.Action, _ =>
        {
            ed.NewScene();
            return new ToolOutput(new JsonObject { ["id"] = G(ed.Scene.Doc.Id) });
        });
        t.Add("scene.open", "Open a scene file (clears undo). Refuses when the open scene has unsaved edits unless discard is true.",
            S.Obj(["path"], ("path", S.Str("The .kscene, project relative")), ("discard", S.Bool("Throw away unsaved edits to the open scene"))),
            ToolKind.Action, a =>
            {
                if (ed.Scene.Dirty && !a.Bool("discard", false))
                {
                    throw new ToolException($"{ed.Scene.Name} has unsaved edits: call scene.save first, or pass discard: true");
                }

                ed.OpenScene(a.Str("path"));
                return new ToolOutput(SceneSummary(ed));
            });
        t.Add("scene.save", "Save the open scene to its file, or to a new path (save as).",
            S.Obj([], ("path", S.Str("Project relative .kscene; needed the first time"))), ToolKind.Action, a =>
            {
                string path = ed.SaveScene(a.OptStr("path"));
                return new ToolOutput(new JsonObject { ["path"] = path, ["id"] = G(ed.Scene.Doc.Id), ["hash"] = WorldHash.Of(ed.Scene.World) });
            });
        t.Add("scene.query", "The open scene: path, settings, and its entity tree (ids, names, prefab instances).",
            S.Obj([], ("root", S.Id("Only this entity's subtree")), ("depth", S.Int("Levels to include (default all)")), ("components", S.Bool("Include each entity's components (default false)"))),
            ToolKind.Query, a =>
            {
                JsonObject o = SceneSummary(ed);
                int depth = a.Int("depth", int.MaxValue);
                bool comps = a.Bool("components", false);
                IEnumerable<Guid> top = a.OptId("root") is Guid r ? [Entity(ed, a, "root")] : ed.Scene.Roots;
                o["entities"] = new JsonArray([.. top.Select(id => Tree(ed.Scene, id, depth, comps))]);
                return new ToolOutput(o);
            });
        t.Add("scene.hash", "Hashes of the open scene: of the loaded world (ids, names, tree, transforms, components) and of its saved text.",
            S.None, ToolKind.Query, _ => new ToolOutput(new JsonObject
            {
                ["world"] = WorldHash.Of(ed.Scene.World),
                ["text"] = TextHash(ed.Scene.Text),
                ["entities"] = ed.Scene.World.Count,
                ["dirty"] = ed.Scene.Dirty,
            }));
        t.Command("scene.set", "Set one of the open scene's settings (seed, sky, land...) by field path; value null removes it.",
            S.Obj(["field"], ("field", S.Str("Dot path inside settings, like seed")), ("value", S.Any("The new value; null or absent removes the field"))),
            a =>
            {
                string field = a.Str("field");
                JsonNode? value = a.Node("value");
                return ($"Set scene {field}", c =>
                {
                    c.Doc.Settings ??= [];
                    if (value is null)
                    {
                        JsonPath.Remove(c.Doc.Settings, field);
                    }
                    else
                    {
                        JsonPath.Set(c.Doc.Settings, field, value);
                    }

                    return null;
                }
                );
            });
    }

    internal static JsonObject SceneSummary(EditorSession ed) => new()
    {
        ["path"] = ed.Scene.Path,
        ["id"] = G(ed.Scene.Doc.Id),
        ["dirty"] = ed.Scene.Dirty,
        ["settings"] = ed.Scene.Doc.Settings?.DeepClone(),
        ["entityCount"] = ed.Scene.World.Count,
        ["prefabInstances"] = ed.Scene.Doc.PrefabInstances.Count,
        ["loadError"] = ed.Scene.LoadError,
    };

    private static JsonObject Tree(SceneDocument s, Guid id, int depth, bool comps)
    {
        JsonObject o = EntityJson(s, id, comps);
        o.Remove("children");
        o.Remove("parent");
        if (s.Children(id).Count > 0)
        {
            o["children"] = depth > 1
                ? new JsonArray([.. s.Children(id).Select(c => Tree(s, c, depth - 1, comps))])
                : s.Children(id).Count;
        }

        return o;
    }

    internal static string TextHash(string text)
    {
        ulong h = 14695981039346656037UL;
        foreach (byte b in System.Text.Encoding.UTF8.GetBytes(text))
        {
            h = unchecked((h ^ b) * 1099511628211UL);
        }

        return h.ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void EntityTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Command("entity.create", "Make an entity, at the top or under a parent; returns its id.",
            S.Obj([], ("name", S.Str("Its name (default Entity)")), ("parent", S.Id("The parent entity")), ("position", S.Vec3("Local position, metres")),
                ("components", S.AnyObj("Components by name, each an object of fields")), ("id", S.Id("Its GUID (default: a new one)"))),
            a =>
            {
                var def = new EntityDef
                {
                    Id = a.OptId("id") ?? Guid.CreateVersion7(),
                    Name = a.OptStr("name") ?? "Entity",
                    Parent = a.OptId("parent"),
                    Components = a.Obj("components") ?? [],
                };
                if (a.Vec3("position") is not null)
                {
                    JsonObject tr = def.Components["Transform"] as JsonObject ?? [];
                    tr["position"] = a.Node("position");
                    def.Components["Transform"] = tr;
                }

                return ($"Create {def.Name}", c =>
                {
                    SceneEdits.Create(c, def);
                    c.Editor.Selected = def.Id;
                    return new JsonObject { ["id"] = G(def.Id) };
                }
                );
            });
        t.Command("entity.delete", "Delete an entity and everything under it (a prefab's part is removed from that instance).",
            S.Obj(["id"], ("id", S.Id("The entity"))), a =>
            {
                Guid id = Entity(ed, a);
                return ($"Delete {ed.Scene.NameOf(id)}", c =>
                {
                    SceneEdits.Delete(c, id);
                    return null;
                }
                );
            });
        t.Command("entity.set",
            "Change an entity: its name, active, a component field (component + field + value), a whole component (component + value), or remove a component (component + remove). On prefab entities the change is stored as an instance override.",
            S.Obj(["id"], ("id", S.Id("The entity")), ("name", S.Str("New name")), ("active", S.Bool("On or off")), ("component", S.Str("Component name, like Transform or RigidBody")),
                ("field", S.Str("Dot path inside the component, like position or position.1")), ("value", S.Any("The new value")), ("remove", S.Bool("Remove the component"))),
            a =>
            {
                Guid id = Entity(ed, a);
                string? component = a.OptStr("component");
                string? field = a.OptStr("field");
                bool remove = a.Bool("remove", false);
                JsonNode? value = a.Node("value");
                string? name = a.OptStr("name");
                bool? active = a.Has("active") ? a.Bool("active", true) : null;
                if (component is null && (field is not null || a.Has("value") || remove))
                {
                    throw new ToolException("entity.set: field, value and remove need a component");
                }

                if (component is not null && !remove && !a.Has("value"))
                {
                    throw new ToolException("entity.set: give a value (or remove: true) with the component");
                }

                if (name is null && active is null && component is null)
                {
                    throw new ToolException("entity.set: nothing to change; give name, active or component");
                }

                string what = component is null ? (name is not null ? "name" : "active") : field is null ? component : $"{component}.{field}";
                return ($"Set {ed.Scene.NameOf(id)} {what}", c =>
                {
                    if (name is not null)
                    {
                        SceneEdits.Rename(c, id, name);
                    }

                    if (active is bool on)
                    {
                        SceneEdits.SetActive(c, id, on);
                    }

                    if (component is not null)
                    {
                        if (remove)
                        {
                            SceneEdits.RemoveComponent(c, id, component);
                        }
                        else
                        {
                            SceneEdits.SetField(c, id, component, field, value);
                        }
                    }

                    return null;
                }
                );
            });
        t.Command("entity.reparent", "Move an entity under another, or to the top when parent is absent or null.",
            S.Obj(["id"], ("id", S.Id("The entity")), ("parent", S.Id("The new parent; absent or null for the top"))), a =>
            {
                Guid id = Entity(ed, a);
                Guid? parent = a.OptId("parent");
                return ($"Move {ed.Scene.NameOf(id)} under {(parent is Guid p ? ed.Scene.NameOf(p) : "the scene")}", c =>
                {
                    SceneEdits.Reparent(c, id, parent);
                    return null;
                }
                );
            });
        t.Add("entity.get", "One entity: name, parent, prefab instance and overridden fields, and its components with overrides applied.",
            S.Obj(["id"], ("id", S.Id("The entity"))), ToolKind.Query, a => new ToolOutput(EntityJson(ed.Scene, Entity(ed, a))));
        t.Add("entity.find", "Find entities by name (case-insensitive substring), by component, or by prefab.",
            S.Obj([], ("name", S.Str("Part of the name")), ("component", S.Str("A component they have")), ("prefab", S.Str("A prefab path or GUID they come from"))),
            ToolKind.Query, a =>
            {
                string? name = a.OptStr("name");
                string? comp = a.OptStr("component");
                Guid? prefab = a.OptStr("prefab") is string pf ? ed.Assets.Resolve(pf).Id : null;
                var found = new JsonArray();
                foreach (Guid id in ed.Scene.Roots.SelectMany(ed.Scene.Subtree))
                {
                    if (name is not null && !ed.Scene.NameOf(id).Contains(name, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    if (comp is not null && !ed.Scene.Components(id).ContainsKey(comp))
                    {
                        continue;
                    }

                    EntityPlace place = ed.Scene.Place(id);
                    if (prefab is Guid pg && (place.Origin == EntityOrigin.Scene || ed.Scene.Instance(place.Instance).Prefab.Guid != pg))
                    {
                        continue;
                    }

                    found.Add(EntityJson(ed.Scene, id, false));
                }

                return new ToolOutput(found);
            });
    }

    private static void PrefabTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Command("prefab.instantiate", "Place a prefab in the open scene; returns the instance's id and its root entity's id.",
            S.Obj(["prefab"], ("prefab", S.Str("The .kprefab, by project path or GUID")), ("parent", S.Id("Entity to place it under")), ("name", S.Str("Name for its root (default the prefab's)")),
                ("position", S.Vec3("Local position, metres")), ("rotation", new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "number" }, ["minItems"] = 4, ["maxItems"] = 4, ["description"] = "Quaternion [x, y, z, w]" }),
                ("scale", S.Vec3("Scale per axis")), ("id", S.Id("The instance's GUID (default: a new one)"))),
            a =>
            {
                AssetEntry p = ed.Assets.Resolve(a.Str("prefab"));
                if (p.Kind != AssetKind.Prefab)
                {
                    throw new ToolException($"{p.Path} is a {p.Kind}, not a prefab");
                }

                var inst = new PrefabInstanceDef
                {
                    Id = a.OptId("id") ?? Guid.CreateVersion7(),
                    Name = a.OptStr("name"),
                    Prefab = new AssetRef(p.Id, p.Path),
                    Parent = a.OptId("parent"),
                };
                var tr = new JsonObject();
                if (a.Vec3("position") is not null)
                {
                    tr["position"] = a.Node("position");
                }

                if (a.Node("rotation") is JsonArray rot)
                {
                    tr["rotation"] = rot;
                }

                if (a.Vec3("scale") is not null)
                {
                    tr["scale"] = a.Node("scale");
                }

                inst.Transform = tr.Count > 0 ? tr : null;
                return ($"Place {Path.GetFileNameWithoutExtension(p.Path)}", c =>
                {
                    if (inst.Parent is Guid par)
                    {
                        c.Scene.Place(par);
                    }

                    if (c.Doc.PrefabInstances.Exists(i => i.Id == inst.Id))
                    {
                        throw new InvalidOperationException($"an instance {KotoFiles.Text(inst.Id)} is already in the scene");
                    }

                    c.Doc.PrefabInstances.Add(inst);
                    PrefabDoc doc = ed.Assets.Prefab(inst.Prefab);
                    Guid root = SceneLoader.Derive(inst.Id, SceneDocument.RootOf(doc, SceneLoader.Flatten(doc, ed.Assets.Prefab)));
                    c.Editor.Selected = root;
                    return new JsonObject { ["instance"] = G(inst.Id), ["root"] = G(root) };
                }
                );
            });
        t.Command("prefab.create", "Make a prefab file from one of the scene's own entities and its children, and replace them with an instance of it.",
            S.Obj(["id", "path"], ("id", S.Id("The entity that becomes the prefab's root")), ("path", S.Str("The new .kprefab, project relative"))), a =>
            {
                Guid id = Entity(ed, a);
                string path = a.Str("path");
                return ($"Make prefab {path}", c =>
                {
                    (Guid prefab, Guid inst) = PrefabEdits.Create(c, id, path);
                    return new JsonObject { ["prefab"] = G(prefab), ["path"] = path, ["instance"] = G(inst) };
                }
                );
            });
        t.Command("prefab.apply", "Write an instance's overrides, removed and added entities into its prefab file (every instance updates).",
            S.Obj(["instance"], ("instance", S.Id("The prefab instance (or any of its entities)"))), a =>
            {
                Guid inst = InstanceOf(ed, a.Id("instance"));
                return ($"Apply {ed.Scene.Instance(inst).Prefab.Path} overrides", c => new JsonObject { ["prefab"] = PrefabEdits.Apply(c, inst) });
            });
        t.Command("prefab.revert", "Drop an instance's overrides: all of them (with removed and added entities), or those of one entity, component or field.",
            S.Obj(["instance"], ("instance", S.Id("The prefab instance (or any of its entities)")), ("entity", S.Id("Only this entity's overrides")),
                ("component", S.Str("Only this component's")), ("field", S.Str("Only this field (and under it)"))), a =>
            {
                Guid inst = InstanceOf(ed, a.Id("instance"));
                Guid? entity = a.OptId("entity");
                string? comp = a.OptStr("component");
                string? field = a.OptStr("field");
                Guid? inner = entity is Guid e ? ed.Scene.Place(e).Inner : null;
                return ("Revert overrides", c =>
                {
                    PrefabInstanceDef i = c.Scene.Instance(inst);
                    int n = i.Overrides.RemoveAll(o => (inner is null || o.Entity == inner) && (comp is null || o.Component == comp) && (field is null || JsonPath.Under(o.Path, field)));
                    if (inner is null && comp is null && field is null)
                    {
                        n += i.RemovedEntities.Count + i.AddedEntities.Count;
                        i.RemovedEntities.Clear();
                        i.AddedEntities.Clear();
                    }

                    return n == 0 ? throw new InvalidOperationException("nothing to revert") : new JsonObject { ["reverted"] = n };
                }
                );
            });
        t.Add("prefab.overrides", "What an instance changes on its prefab: overrides, removed and added entities, and its root transform.",
            S.Obj(["instance"], ("instance", S.Id("The prefab instance (or any of its entities)"))), ToolKind.Query, a =>
            {
                PrefabInstanceDef i = ed.Scene.Instance(InstanceOf(ed, a.Id("instance")));
                return new ToolOutput(new JsonObject
                {
                    ["instance"] = G(i.Id),
                    ["prefab"] = ed.Assets.Find(i.Prefab.Guid)?.Path ?? i.Prefab.Path,
                    ["name"] = i.Name,
                    ["transform"] = i.Transform?.DeepClone(),
                    ["overrides"] = new JsonArray([.. i.Overrides.Select(o => (JsonNode)new JsonObject
                    {
                        ["entity"] = G(o.Entity),
                        ["component"] = o.Component,
                        ["path"] = o.Path,
                        ["value"] = o.Value?.DeepClone(),
                    })]),
                    ["removedEntities"] = new JsonArray([.. i.RemovedEntities.Select(G)]),
                    ["addedEntities"] = new JsonArray([.. i.AddedEntities.Select(e => (JsonNode)G(e.Id))]),
                });
            });
    }

    private static Guid InstanceOf(EditorSession ed, Guid id)
    {
        if (ed.Scene.Doc.PrefabInstances.Exists(i => i.Id == id))
        {
            return id;
        }

        EntityPlace p = ed.Scene.Place(id);
        return p.Origin != EntityOrigin.Scene ? p.Instance : throw new ToolException($"{ed.Scene.NameOf(id)} is not part of a prefab instance");
    }
}
