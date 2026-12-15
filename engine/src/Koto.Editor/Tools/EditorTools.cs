using System.Text.Json.Nodes;
using Koto.Core;
using Koto.Core.Scenes;
using Koto.Editor.Model;

namespace Koto.Editor.Tools;

/// <summary>Registers every tool the editor offers. Each area's tools are in their own file.</summary>
public static partial class EditorTools
{
    /// <summary>Register every tool on an editor.</summary>
    /// <param name="ed">The editor.</param>
    public static void RegisterAll(EditorSession ed)
    {
        SceneTools(ed);
        EntityTools(ed);
        PrefabTools(ed);
        ProjectTools(ed);
        AssetTools(ed);
        UndoTools(ed);
        LogTools(ed);
        ViewTools(ed);
        PlayTools(ed);
        NetTools(ed);
        BuildTools(ed);
        RenderTools(ed);
        SessionTools(ed);
    }

    /// <summary>A GUID as text.</summary>
    internal static JsonNode G(Guid g) => KotoFiles.Text(g);

    /// <summary>An entity as tools describe it.</summary>
    /// <param name="s">The scene.</param>
    /// <param name="id">The entity.</param>
    /// <param name="components">Whether to include its components.</param>
    internal static JsonObject EntityJson(SceneDocument s, Guid id, bool components = true)
    {
        EntityPlace place = s.Place(id);
        var o = new JsonObject
        {
            ["id"] = G(id),
            ["name"] = s.NameOf(id),
            ["parent"] = s.ParentOf(id) is Guid p ? G(p) : null,
        };
        if (!s.ActiveOf(id))
        {
            o["active"] = false;
        }

        if (place.Origin != EntityOrigin.Scene)
        {
            PrefabInstanceDef inst = s.Instance(place.Instance);
            o["prefab"] = new JsonObject
            {
                ["instance"] = G(inst.Id),
                ["prefab"] = s.Assets.Find(inst.Prefab.Guid)?.Path ?? inst.Prefab.Path,
                ["role"] = place.Origin switch
                {
                    EntityOrigin.InstanceRoot => "root",
                    EntityOrigin.InstancePart => "part",
                    _ => "added",
                },
                ["overridden"] = new JsonArray([.. inst.Overrides.Where(ov => ov.Entity == place.Inner).Select(ov => (JsonNode)$"{ov.Component}.{ov.Path}")]),
            };
        }

        var kids = s.Children(id);
        if (kids.Count > 0)
        {
            o["children"] = kids.Count;
        }

        if (components)
        {
            o["components"] = s.Components(id);
        }

        return o;
    }

    private static Guid Entity(EditorSession ed, Args a, string name = "id")
    {
        Guid id = a.Id(name);
        _ = ed.Scene.Place(id);
        return id;
    }
}
