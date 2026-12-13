using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using Hexa.NET.ImGui;
using Koto.Core;
using Koto.Core.Scenes;
using Koto.Editor.Model;

namespace Koto.Editor.Ui;

public sealed unsafe partial class EditorUi
{
    private readonly Dictionary<string, JsonNode?> pending = [];
    private readonly Dictionary<string, Vector3> pendingVec = [];
    private string nameBuffer = "";
    private Guid nameFor;

    private void Inspector()
    {
        bool open = Open[InspectorWindow];
        if (ImGui.Begin(InspectorWindow, ref open))
        {
            if (ed.Selected is Guid id && ed.Scene.Contains(id))
            {
                EntityInspector(id);
            }
            else if (ed.SelectedAsset == ed.Project.FileRelative)
            {
                Colored(Theme.Muted, "Project settings");
                ImGui.TextUnformatted(ed.Project.FileRelative);
                ImGui.Separator();
                JsonEditor("proj", ed.Project.Doc, "", static k => k is not ("$schema" or "format"), (f, v) => Do("project.settings.set", new JsonObject { ["field"] = f, ["value"] = v }), static _ => false);
            }
            else if (ed.SelectedAsset is string a && ed.Assets.Find(a) is AssetEntry asset)
            {
                AssetInspector(asset);
            }
            else
            {
                Colored(Theme.Muted, "Scene settings");
                ImGui.TextUnformatted(ed.Scene.Path ?? "Untitled (not saved yet)");
                ImGui.Separator();
                JsonEditor("scene", ed.Scene.Doc.Settings ?? [], "", static _ => true, (f, v) => Do("scene.set", new JsonObject { ["field"] = f, ["value"] = v }), static _ => false);
                ImGui.Spacing();
                Colored(Theme.Muted, "Select an entity or a file to edit it.");
            }
        }

        ImGui.End();
        Open[InspectorWindow] = open;
    }

    private void EntityInspector(Guid id)
    {
        SceneDocument s = ed.Scene;
        EntityPlace place = s.Place(id);
        string g = Text(id);

        bool active = s.ActiveOf(id);
        ImGui.BeginDisabled(place.Origin is EntityOrigin.InstanceRoot or EntityOrigin.InstancePart);
        if (ImGui.Checkbox("##active", ref active))
        {
            Do("entity.set", new JsonObject { ["id"] = g, ["active"] = active });
        }

        ImGui.EndDisabled();
        ImGui.SameLine();
        if (nameFor != id || !ImGui.IsAnyItemActive())
        {
            if (nameFor != id || !pending.ContainsKey("name"))
            {
                nameBuffer = s.NameOf(id);
            }

            nameFor = id;
        }

        ImGui.SetNextItemWidth(-1);
        ImGui.BeginDisabled(place.Origin == EntityOrigin.InstancePart);
        ImGui.InputText("##name", ref nameBuffer, 128);
        if (ImGui.IsItemDeactivatedAfterEdit() && nameBuffer.Trim().Length > 0 && nameBuffer != s.NameOf(id))
        {
            Do("entity.set", new JsonObject { ["id"] = g, ["name"] = nameBuffer.Trim() });
        }

        ImGui.EndDisabled();
        Colored(Theme.Muted, g);

        var overridden = new HashSet<string>(StringComparer.Ordinal);
        if (place.Origin != EntityOrigin.Scene)
        {
            PrefabInstanceDef inst = s.Instance(place.Instance);
            foreach (OverrideDef o in inst.Overrides.Where(o => o.Entity == place.Inner))
            {
                overridden.Add($"{o.Component}.{o.Path}");
            }

            if (place.Origin == EntityOrigin.InstanceRoot)
            {
                foreach (string k in inst.Transform?.Select(static kv => kv.Key) ?? [])
                {
                    overridden.Add($"Transform.{k}");
                }
            }

            PrefabBar(inst, place);
        }

        ImGui.Separator();
        TransformEditor(id, place, overridden);
        JsonObject comps = s.Components(id);
        foreach ((string name, JsonNode? value) in comps)
        {
            if (name == "Transform")
            {
                continue;
            }

            ImGui.PushID(name);
            bool openHeader = ImGui.CollapsingHeader(name, ImGuiTreeNodeFlags.DefaultOpen);
            if (ImGui.BeginPopupContextItem("comp"))
            {
                if (place.Origin is EntityOrigin.Scene or EntityOrigin.InstanceAdded && ImGui.MenuItem("Remove Component"))
                {
                    Do("entity.set", new JsonObject { ["id"] = g, ["component"] = name, ["remove"] = true });
                }

                if (place.Origin is EntityOrigin.InstanceRoot or EntityOrigin.InstancePart && ImGui.MenuItem("Revert Component"))
                {
                    Do("prefab.revert", new JsonObject { ["instance"] = Text(place.Instance), ["entity"] = g, ["component"] = name });
                }

                ImGui.EndPopup();
            }

            if (openHeader && value is JsonObject obj)
            {
                string comp = name;
                JsonEditor($"{g}/{comp}", obj, "", static _ => true,
                    (f, v) => Do("entity.set", new JsonObject { ["id"] = g, ["component"] = comp, ["field"] = f, ["value"] = v }),
                    f => overridden.Contains($"{comp}.{f}"),
                    f => Do("prefab.revert", new JsonObject { ["instance"] = Text(place.Instance), ["entity"] = g, ["component"] = comp, ["field"] = f }));
            }

            ImGui.PopID();
        }

        ImGui.Spacing();
        if (ImGui.Button("Add Component", new Vector2(-1, 0)))
        {
            Ask("Add component", "", id);
        }
    }

    private void PrefabBar(PrefabInstanceDef inst, EntityPlace place)
    {
        string path = ed.Assets.Find(inst.Prefab.Guid)?.Path ?? inst.Prefab.Path ?? "?";
        int changes = inst.Overrides.Count + inst.RemovedEntities.Count + inst.AddedEntities.Count;
        ImGui.PushStyleColor(ImGuiCol.Text, Theme.Prefab);
        ImGui.TextUnformatted($"Prefab  {Path.GetFileName(path)}{(place.Origin == EntityOrigin.InstancePart ? "  (part)" : "")}");
        ImGui.PopStyleColor();
        if (ImGui.SmallButton("Select"))
        {
            ed.SelectedAsset = path;
            ed.Selected = null;
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(changes == 0);
        if (ImGui.SmallButton($"Revert ({changes})"))
        {
            Do("prefab.revert", new JsonObject { ["instance"] = Text(inst.Id) });
        }

        ImGui.SameLine();
        if (ImGui.SmallButton("Apply to prefab"))
        {
            Do("prefab.apply", new JsonObject { ["instance"] = Text(inst.Id) });
        }

        ImGui.EndDisabled();
    }

    private void TransformEditor(Guid id, EntityPlace place, HashSet<string> overridden)
    {
        if (!ImGui.CollapsingHeader("Transform", ImGuiTreeNodeFlags.DefaultOpen))
        {
            return;
        }

        Transform t = SceneMath.TransformOf(ed.Scene, id, ed.Preview);
        string g = Text(id);
        var pos = new Vector3((float)t.Position.X, (float)t.Position.Y, (float)t.Position.Z);
        var rot = new Quaternion((float)t.Rotation.X, (float)t.Rotation.Y, (float)t.Rotation.Z, (float)t.Rotation.W);
        var scale = new Vector3((float)t.Scale.X, (float)t.Scale.Y, (float)t.Scale.Z);
        Vec3Field(g, "position", "Position", pos, 0.05f, overridden, place, v => t with { Position = new Koto.Math.Vec3d(v.X, v.Y, v.Z) },
            v => new JsonArray(SceneMath.Round(v.X), SceneMath.Round(v.Y), SceneMath.Round(v.Z)));
        Vec3Field(g, "rotation", "Rotation", SceneMath.ToEuler(rot), 0.5f, overridden, place, v =>
        {
            Quaternion q = SceneMath.FromEuler(v);
            return t with { Rotation = new Koto.Math.Quatd(q.X, q.Y, q.Z, q.W) };
        }, v =>
        {
            Quaternion q = SceneMath.FromEuler(v);
            return new JsonArray(SceneMath.Round(q.X), SceneMath.Round(q.Y), SceneMath.Round(q.Z), SceneMath.Round(q.W));
        });
        Vec3Field(g, "scale", "Scale", scale, 0.02f, overridden, place, v => t with { Scale = new Koto.Math.Vec3d(v.X, v.Y, v.Z) },
            v => new JsonArray(SceneMath.Round(v.X), SceneMath.Round(v.Y), SceneMath.Round(v.Z)));
    }

    private void Vec3Field(string g, string field, string label, Vector3 shown, float speed, HashSet<string> overridden, EntityPlace place, Func<Vector3, Transform> preview, Func<Vector3, JsonNode> json)
    {
        string key = $"{g}/Transform/{field}";
        Vector3 v = pendingVec.TryGetValue(key, out Vector3 p) ? p : shown;
        bool over = overridden.Contains($"Transform.{field}");
        OverrideMark(over);
        if (ImGui.DragFloat3(label, ref v, speed))
        {
            pendingVec[key] = v;
            ed.Preview[Guid.Parse(g)] = preview(v);
        }

        if (ImGui.IsItemDeactivatedAfterEdit() && pendingVec.Remove(key, out Vector3 done))
        {
            ed.Preview.Remove(Guid.Parse(g));
            Do("entity.set", new JsonObject { ["id"] = g, ["component"] = "Transform", ["field"] = field, ["value"] = json(done) });
        }
        else if (!ImGui.IsItemActive() && pendingVec.Remove(key))
        {
            ed.Preview.Remove(Guid.Parse(g));
        }

        if (over && place.Origin != EntityOrigin.Scene && ImGui.BeginPopupContextItem($"rv{field}"))
        {
            if (ImGui.MenuItem("Revert"))
            {
                if (place.Origin == EntityOrigin.InstanceRoot)
                {
                    ed.Log.Info("editor", "a prefab root's transform is where this instance sits; set it rather than revert it");
                }
                else
                {
                    Do("prefab.revert", new JsonObject { ["instance"] = Text(place.Instance), ["entity"] = g, ["component"] = "Transform", ["field"] = field });
                }
            }

            ImGui.EndPopup();
        }
    }

    private static void OverrideMark(bool on)
    {
        if (!on)
        {
            return;
        }

        Vector2 at = ImGui.GetCursorScreenPos();
        float h = ImGui.GetFrameHeight();
        ImGui.GetWindowDrawList().AddRectFilled(at - new Vector2(6, 0), at - new Vector2(3, -h), Theme.U32(Theme.Prefab));
    }

    private void AssetInspector(AssetEntry asset)
    {
        Colored(Theme.Muted, asset.Kind.ToString());
        ImGui.TextUnformatted(asset.Path);
        Colored(Theme.Muted, Text(asset.Id));
        if (asset.Kind == AssetKind.Scene && ImGui.Button("Open Scene"))
        {
            Guard(() => Do("scene.open", new JsonObject { ["path"] = asset.Path, ["discard"] = true }));
        }

        if (asset.Kind == AssetKind.Prefab && ImGui.Button("Place in Scene"))
        {
            Do("prefab.instantiate", new JsonObject { ["prefab"] = asset.Path });
        }

        ImGui.Separator();
        if (asset.Kind is AssetKind.Scene or AssetKind.Imported)
        {
            return;
        }

        JsonObject? doc;
        try
        {
            doc = JsonNode.Parse(File.ReadAllText(ed.Project.Full(asset.Path)))?.AsObject();
        }
        catch (Exception e) when (e is IOException or System.Text.Json.JsonException)
        {
            Colored(Theme.Error, e.Message);
            return;
        }

        if (doc is not null)
        {
            string path = asset.Path;
            JsonEditor($"asset/{path}", doc, "", static k => k is not ("$schema" or "format" or "id" or "root"), (f, v) => Do("asset.set", new JsonObject { ["asset"] = path, ["field"] = f, ["value"] = v }), static _ => false);
        }
    }

    /// <summary>Edit a JSON object's fields: numbers, booleans, strings, small number arrays (vectors, colours), nested objects and lists.</summary>
    private void JsonEditor(string key, JsonObject obj, string prefix, Func<string, bool> show, Action<string, JsonNode?> commit, Func<string, bool> overridden, Action<string>? revert = null)
    {
        foreach ((string name, JsonNode? value) in obj.ToList())
        {
            if (prefix.Length == 0 && !show(name))
            {
                continue;
            }

            JsonValueEditor(key, name, value, prefix.Length == 0 ? name : $"{prefix}.{name}", commit, overridden, revert);
        }
    }

    private void JsonValueEditor(string key, string label, JsonNode? value, string path, Action<string, JsonNode?> commit, Func<string, bool> overridden, Action<string>? revert)
    {
        string k = $"{key}/{path}";
        ImGui.PushID(path);
        bool over = overridden(path);
        switch (value)
        {
            case JsonValue v when v.TryGetValue(out bool b):
                OverrideMark(over);
                if (ImGui.Checkbox(label, ref b))
                {
                    commit(path, b);
                }

                break;
            case JsonValue v when v.TryGetValue(out string? text):
                OverrideMark(over);
                string buf = pending.TryGetValue(k, out JsonNode? pv) ? (string?)pv ?? "" : text ?? "";
                if (ImGui.InputText(label, ref buf, 512))
                {
                    pending[k] = buf;
                }

                if (ImGui.IsItemDeactivatedAfterEdit() && pending.Remove(k, out JsonNode? done))
                {
                    commit(path, done);
                }
                else if (!ImGui.IsItemActive())
                {
                    pending.Remove(k);
                }

                break;
            case JsonValue v when v.TryGetValue(out double d) || (v.TryGetValue(out long l) && (d = l) == l):
                OverrideMark(over);
                float f = pending.TryGetValue(k, out JsonNode? pn) ? (float)(double)pn! : (float)d;
                if (ImGui.DragFloat(label, ref f, Speed(d), 0, 0, "%.6g"))
                {
                    pending[k] = SceneMath.Round(f);
                }

                if (ImGui.IsItemDeactivatedAfterEdit() && pending.Remove(k, out JsonNode? dn))
                {
                    commit(path, dn);
                }
                else if (!ImGui.IsItemActive())
                {
                    pending.Remove(k);
                }

                break;
            case JsonArray a when a.Count is >= 2 and <= 4 && a.All(static x => x is JsonValue xv && (xv.TryGetValue(out double _) || xv.TryGetValue(out long _))):
                OverrideMark(over);
                VectorEditor(k, label, a, path, commit);
                break;
            case JsonObject o when o["guid"] is JsonValue && o.Count <= 2:
                OverrideMark(over);
                Colored(Theme.Prefab, $"{label}: {(string?)o["path"] ?? (string?)o["guid"]}");
                break;
            case JsonObject o:
                if (ImGui.TreeNodeEx(label, ImGuiTreeNodeFlags.DefaultOpen))
                {
                    JsonEditor(key, o, path, static _ => true, commit, overridden, revert);
                    ImGui.TreePop();
                }

                break;
            case JsonArray a:
                if (ImGui.TreeNodeEx($"{label} [{a.Count}]", ImGuiTreeNodeFlags.None))
                {
                    for (int i = 0; i < a.Count; i++)
                    {
                        JsonValueEditor(key, i.ToString(CultureInfo.InvariantCulture), a[i], $"{path}.{i}", commit, overridden, revert);
                    }

                    ImGui.TreePop();
                }

                break;
            default:
                Colored(Theme.Muted, $"{label}: null");
                break;
        }

        if (over && revert is not null && ImGui.BeginPopupContextItem("revert"))
        {
            if (ImGui.MenuItem("Revert to prefab"))
            {
                revert(path);
            }

            ImGui.EndPopup();
        }

        ImGui.PopID();
    }

    private void VectorEditor(string k, string label, JsonArray a, string path, Action<string, JsonNode?> commit)
    {
        float[] now = [.. a.Select(static x => (float)(double)x!.AsValue().GetValue<double>())];
        if (pending.TryGetValue(k, out JsonNode? p) && p is JsonArray pa)
        {
            now = [.. pa.Select(static x => (float)(double)x!)];
        }

        bool colour = label.Contains("color", StringComparison.OrdinalIgnoreCase) || label.Contains("colour", StringComparison.OrdinalIgnoreCase);
        bool changed;
        if (now.Length == 2)
        {
            var v = new Vector2(now[0], now[1]);
            changed = ImGui.DragFloat2(label, ref v, 0.05f);
            now = [v.X, v.Y];
        }
        else if (now.Length == 3)
        {
            var v = new Vector3(now[0], now[1], now[2]);
            changed = colour ? ImGui.ColorEdit3(label, ref v) : ImGui.DragFloat3(label, ref v, 0.05f);
            now = [v.X, v.Y, v.Z];
        }
        else
        {
            var v = new Vector4(now[0], now[1], now[2], now[3]);
            changed = colour ? ImGui.ColorEdit4(label, ref v) : ImGui.DragFloat4(label, ref v, 0.05f);
            now = [v.X, v.Y, v.Z, v.W];
        }

        if (changed)
        {
            pending[k] = new JsonArray([.. now.Select(static x => (JsonNode)SceneMath.Round(x))]);
            if (colour && !ImGui.IsItemActive())
            {
                commit(path, pending[k]);
                pending.Remove(k);
                return;
            }
        }

        if (ImGui.IsItemDeactivatedAfterEdit() && pending.Remove(k, out JsonNode? done))
        {
            commit(path, done);
        }
        else if (!ImGui.IsItemActive() && !ImGui.IsPopupOpen("", ImGuiPopupFlags.AnyPopupId))
        {
            pending.Remove(k);
        }
    }

    private static float Speed(double v) => (float)System.Math.Clamp(System.Math.Abs(v) * 0.01, 0.001, 10);
}
