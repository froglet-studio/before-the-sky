using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Ecs;
using Koto.Core.Scenes;

namespace Koto.Editor.Model;

/// <summary>Where an entity in the open scene is written down, which decides how an edit to it is stored.</summary>
public enum EntityOrigin
{
    /// <summary>One of the scene's own entities: edits change it directly.</summary>
    Scene,

    /// <summary>The root of a prefab instance: name and transform live on the instance, the rest as overrides.</summary>
    InstanceRoot,

    /// <summary>Another entity a prefab placed: edits are overrides on the instance.</summary>
    InstancePart,

    /// <summary>An entity an instance adds to its prefab: edits change it directly.</summary>
    InstanceAdded,
}

/// <summary>Where one entity of the open scene comes from.</summary>
/// <param name="Origin">Which kind of place.</param>
/// <param name="Id">The entity's GUID in the scene.</param>
/// <param name="Instance">The prefab instance it belongs to, or <see cref="Guid.Empty"/>.</param>
/// <param name="Inner">Its GUID inside the prefab (what overrides name), or its own GUID.</param>
public sealed record EntityPlace(EntityOrigin Origin, Guid Id, Guid Instance, Guid Inner);

/// <summary>
/// The scene open in the editor: the file as written (<see cref="Doc"/>) and the world loaded from it. Commands
/// change the document and call <see cref="Rebuild"/>; the world is never edited on its own, so what is saved is
/// always what is shown.
/// </summary>
public sealed class SceneDocument
{
    private readonly Dictionary<Guid, EntityPlace> places = [];
    private readonly Dictionary<Guid, List<Guid>> children = [];
    private readonly List<Guid> roots = [];
    private string savedText;

    /// <summary>Open a scene document.</summary>
    /// <param name="doc">The scene.</param>
    /// <param name="path">Its project-relative path, or null while unsaved.</param>
    /// <param name="assets">Where prefabs come from.</param>
    public SceneDocument(SceneDoc doc, string? path, AssetDatabase assets)
    {
        Doc = doc;
        Path = path;
        Assets = assets;
        savedText = path is null ? "" : KotoFiles.Write(doc);
        World = new World();
        Rebuild();
    }

    /// <summary>The scene as written.</summary>
    public SceneDoc Doc { get; set; }

    /// <summary>Project relative, or null while unsaved.</summary>
    public string? Path { get; set; }

    /// <summary>The asset database prefabs come from.</summary>
    public AssetDatabase Assets { get; }

    /// <summary>The world loaded from <see cref="Doc"/>.</summary>
    public World World { get; private set; }

    /// <summary>The world's entities by GUID.</summary>
    public IReadOnlyDictionary<Guid, Entity> Entities { get; private set; } = new Dictionary<Guid, Entity>();

    /// <summary>Why the last rebuild failed, or null.</summary>
    public string? LoadError { get; private set; }

    /// <summary>Top-level entities, in load order.</summary>
    public IReadOnlyList<Guid> Roots => roots;

    /// <summary>Whether the document differs from the file last read or saved.</summary>
    public bool Dirty => Path is null ? Doc.Entities.Count + Doc.PrefabInstances.Count > 0 : KotoFiles.Write(Doc) != savedText;

    /// <summary>The scene's display name.</summary>
    public string Name => Path is null ? "Untitled" : System.IO.Path.GetFileNameWithoutExtension(Path);

    /// <summary>The canonical text of the document as it stands.</summary>
    public string Text => KotoFiles.Write(Doc);

    /// <summary>Remember the current text as saved.</summary>
    public void MarkSaved() => savedText = KotoFiles.Write(Doc);

    /// <summary>Reload the world from the document. Throws (and keeps the old world) when the document does not load.</summary>
    public void Rebuild()
    {
        var world = new World();
        Dictionary<Guid, Entity> ids = SceneLoader.Load(Doc, Assets.Prefab, world);
        var newPlaces = new Dictionary<Guid, EntityPlace>();
        foreach (EntityDef e in Doc.Entities)
        {
            newPlaces[e.Id] = new EntityPlace(EntityOrigin.Scene, e.Id, Guid.Empty, e.Id);
        }

        foreach (PrefabInstanceDef i in Doc.PrefabInstances)
        {
            PrefabDoc p = Assets.Prefab(i.Prefab);
            List<EntityDef> inner = SceneLoader.Flatten(p, Assets.Prefab);
            Guid root = RootOf(p, inner);
            foreach (EntityDef e in inner)
            {
                Guid id = SceneLoader.Derive(i.Id, e.Id);
                newPlaces[id] = new EntityPlace(e.Id == root ? EntityOrigin.InstanceRoot : EntityOrigin.InstancePart, id, i.Id, e.Id);
            }

            foreach (EntityDef a in i.AddedEntities)
            {
                newPlaces[a.Id] = new EntityPlace(EntityOrigin.InstanceAdded, a.Id, i.Id, a.Id);
            }
        }

        World = world;
        Entities = ids;
        places.Clear();
        children.Clear();
        roots.Clear();
        foreach ((Guid id, EntityPlace place) in newPlaces)
        {
            if (ids.ContainsKey(id))
            {
                places[id] = place;
            }
        }

        foreach (Entity e in world.Entities())
        {
            Guid id = world.Get<EntityInfo>(e).Id;
            if (world.Has<Parent>(e))
            {
                Guid parent = world.Get<EntityInfo>(world.Get<Parent>(e).Value).Id;
                if (!children.TryGetValue(parent, out List<Guid>? list))
                {
                    children[parent] = list = [];
                }

                list.Add(id);
            }
            else
            {
                roots.Add(id);
            }
        }

        LoadError = null;
    }

    /// <summary>Reload, keeping the old world and noting the reason when it fails (for outside edits).</summary>
    public bool TryRebuild()
    {
        try
        {
            Rebuild();
            return true;
        }
        catch (Exception e) when (e is FormatException or FileNotFoundException or KeyNotFoundException or InvalidOperationException)
        {
            LoadError = e.Message;
            return false;
        }
    }

    /// <summary>Whether the scene has an entity with this GUID.</summary>
    /// <param name="id">The GUID.</param>
    public bool Contains(Guid id) => Entities.ContainsKey(id);

    /// <summary>Where an entity comes from.</summary>
    /// <param name="id">The entity.</param>
    /// <exception cref="KeyNotFoundException">No such entity.</exception>
    public EntityPlace Place(Guid id) => places.TryGetValue(id, out EntityPlace? p) ? p : throw new KeyNotFoundException($"no entity {KotoFiles.Text(id)} in the scene");

    /// <summary>An entity's children, in load order.</summary>
    /// <param name="id">The entity.</param>
    public IReadOnlyList<Guid> Children(Guid id) => children.TryGetValue(id, out List<Guid>? c) ? c : [];

    /// <summary>An entity's name.</summary>
    /// <param name="id">The entity.</param>
    public string NameOf(Guid id) => World.Get<EntityInfo>(Entities[id]).Name;

    /// <summary>An entity's parent, or null at the top.</summary>
    /// <param name="id">The entity.</param>
    public Guid? ParentOf(Guid id)
    {
        Entity e = Entities[id];
        return World.Has<Parent>(e) ? World.Get<EntityInfo>(World.Get<Parent>(e).Value).Id : null;
    }

    /// <summary>The entity and everything under it.</summary>
    /// <param name="id">The entity.</param>
    public IEnumerable<Guid> Subtree(Guid id)
    {
        yield return id;
        foreach (Guid c in Children(id))
        {
            foreach (Guid d in Subtree(c))
            {
                yield return d;
            }
        }
    }

    /// <summary>The instance with this GUID.</summary>
    /// <param name="id">The instance's GUID.</param>
    public PrefabInstanceDef Instance(Guid id) =>
        Doc.PrefabInstances.Find(i => i.Id == id) ?? throw new KeyNotFoundException($"no prefab instance {KotoFiles.Text(id)} in the scene");

    /// <summary>An entity's components as the world holds them (overrides applied), by name.</summary>
    /// <param name="id">The entity.</param>
    public JsonObject Components(Guid id)
    {
        Entity e = Entities[id];
        var o = new JsonObject();
        Transform t = World.Has<Transform>(e) ? World.Get<Transform>(e) : Transform.Identity;
        o["Transform"] = new JsonObject
        {
            ["position"] = new JsonArray(t.Position.X, t.Position.Y, t.Position.Z),
            ["rotation"] = new JsonArray(t.Rotation.X, t.Rotation.Y, t.Rotation.Z, t.Rotation.W),
            ["scale"] = new JsonArray(t.Scale.X, t.Scale.Y, t.Scale.Z),
        };
        if (World.Has<DataComponents>(e))
        {
            foreach ((string k, JsonObject v) in World.Get<DataComponents>(e).Values)
            {
                o[k] = v.DeepClone();
            }
        }

        return o;
    }

    /// <summary>Whether an entity is active.</summary>
    /// <param name="id">The entity.</param>
    public bool ActiveOf(Guid id) => World.Get<EntityInfo>(Entities[id]).Active;

    /// <summary>A prefab's root entity GUID (inside the prefab).</summary>
    /// <param name="p">The prefab.</param>
    /// <param name="flat">Its flattened entities.</param>
    public static Guid RootOf(PrefabDoc p, List<EntityDef> flat)
    {
        if (p.VariantOf is null || flat.Exists(e => e.Id == p.Root))
        {
            return p.Root;
        }

        return flat.Find(static e => e.Parent is null)?.Id ?? throw new FormatException("prefab has no root");
    }
}
