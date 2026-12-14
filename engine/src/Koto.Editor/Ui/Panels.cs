using System.Numerics;
using System.Text.Json.Nodes;
using Hexa.NET.ImGui;
using Koto.Commands;
using Koto.Editor.Model;
using Koto.Editor.Tools;

namespace Koto.Editor.Ui;

public sealed unsafe partial class EditorUi
{
    private const string EntityPayload = "KOTO_ENTITY", AssetPayload = "KOTO_ASSET";
    private string hierarchyFilter = "", projectFilter = "";
    private Guid? dragEntity;
    private string? dragAsset;
    private bool showDebug, showInfo = true, showWarnings = true;
    private long lastLogSeen;

    private void Hierarchy()
    {
        bool open = Open[HierarchyWindow];
        if (ImGui.Begin(HierarchyWindow, ref open))
        {
            if (ImGui.Button("+"))
            {
                ImGui.OpenPopup("create");
            }

            if (ImGui.BeginPopup("create"))
            {
                if (ImGui.MenuItem("Create Empty"))
                {
                    CreateEmpty(null);
                }

                if (ImGui.BeginMenu("Place Prefab"))
                {
                    PrefabMenu(null);
                    ImGui.EndMenu();
                }

                ImGui.EndPopup();
            }

            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##filter", "Search", ref hierarchyFilter, 128);
            Colored(Theme.Muted, $"{ed.Scene.Name}{(ed.Scene.Dirty ? " *" : "")}  ({ed.Scene.World.Count} entities)");
            if (ed.Scene.LoadError is string err)
            {
                Colored(Theme.Error, err);
            }

            ImGui.Separator();
            ImGui.BeginChild("tree", Vector2.Zero, ImGuiChildFlags.None, ImGuiWindowFlags.None);
            foreach (Guid id in ed.Scene.Roots.ToList())
            {
                Node(id);
            }

            // the empty space under the tree: drop here to move to the top, right-click to create
            Vector2 rest = ImGui.GetContentRegionAvail();
            ImGui.InvisibleButton("##empty", new Vector2(System.Math.Max(rest.X, 1), System.Math.Max(rest.Y, 40)));
            if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
            {
                ed.Selected = null;
            }

            DropTarget(null);
            if (ImGui.BeginPopupContextItem("empty"))
            {
                if (ImGui.MenuItem("Create Empty"))
                {
                    CreateEmpty(null);
                }

                ImGui.EndPopup();
            }

            ImGui.EndChild();
            if (ImGui.IsWindowFocused(ImGuiFocusedFlags.ChildWindows) && !ImGui.GetIO().WantTextInput && ed.Selected is Guid sel)
            {
                if (ImGui.IsKeyPressed(ImGuiKey.Delete))
                {
                    Do("entity.delete", new JsonObject { ["id"] = Text(sel) });
                }
                else if (ImGui.IsKeyPressed(ImGuiKey.F2))
                {
                    Ask("Rename entity", ed.Scene.NameOf(sel), sel);
                }
            }
        }

        ImGui.End();
        Open[HierarchyWindow] = open;
    }

    private bool Matches(Guid id) =>
        hierarchyFilter.Length == 0 || ed.Scene.NameOf(id).Contains(hierarchyFilter, StringComparison.OrdinalIgnoreCase) || ed.Scene.Children(id).Any(Matches);

    private void Node(Guid id)
    {
        if (!ed.Scene.Contains(id) || !Matches(id))
        {
            return;
        }

        EntityPlace place = ed.Scene.Place(id);
        IReadOnlyList<Guid> kids = ed.Scene.Children(id);
        ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.SpanAvailWidth | ImGuiTreeNodeFlags.OpenOnDoubleClick;
        if (kids.Count == 0)
        {
            flags |= ImGuiTreeNodeFlags.Leaf;
        }

        if (ed.Selected == id)
        {
            flags |= ImGuiTreeNodeFlags.Selected;
        }

        if (hierarchyFilter.Length > 0 || kids.Count < 8)
        {
            ImGui.SetNextItemOpen(true, ImGuiCond.Once);
        }

        Vector4 color = !ed.Scene.ActiveOf(id) ? Theme.Muted : place.Origin is EntityOrigin.InstanceRoot or EntityOrigin.InstancePart ? Theme.Prefab : new Vector4(0.92f, 0.92f, 0.94f, 1);
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        string mark = place.Origin == EntityOrigin.InstanceRoot ? "  [prefab]" : place.Origin == EntityOrigin.InstanceAdded ? "  +" : "";
        bool open = ImGui.TreeNodeEx($"{ed.Scene.NameOf(id)}{mark}###{Text(id)}", flags);
        ImGui.PopStyleColor();
        if (ImGui.IsItemClicked(ImGuiMouseButton.Left) && !ImGui.IsItemToggledOpen())
        {
            ed.Selected = id;
            ed.SelectedAsset = null;
        }

        if (ImGui.BeginDragDropSource(ImGuiDragDropFlags.None))
        {
            dragEntity = id;
            byte one = 1;
            ImGui.SetDragDropPayload(EntityPayload, &one, 1);
            ImGui.TextUnformatted(ed.Scene.NameOf(id));
            ImGui.EndDragDropSource();
        }

        DropTarget(id);
        if (ImGui.BeginPopupContextItem())
        {
            ed.Selected = id;
            if (ImGui.MenuItem("Create Empty Child"))
            {
                CreateEmpty(id);
            }

            if (ImGui.BeginMenu("Place Prefab Here"))
            {
                PrefabMenu(id);
                ImGui.EndMenu();
            }

            if (ImGui.MenuItem("Rename", "F2"))
            {
                Ask("Rename entity", ed.Scene.NameOf(id), id);
            }

            if (place.Origin == EntityOrigin.Scene && ImGui.MenuItem("Make Prefab..."))
            {
                Ask("Make prefab", $"prefabs/{Slug(ed.Scene.NameOf(id))}.kprefab", id);
            }

            if (place.Origin != EntityOrigin.Scene)
            {
                if (ImGui.MenuItem("Select Prefab Asset"))
                {
                    ed.SelectedAsset = ed.Assets.Find(ed.Scene.Instance(place.Instance).Prefab.Guid)?.Path;
                    ed.Selected = null;
                }

                if (ImGui.MenuItem("Apply Overrides to Prefab"))
                {
                    Do("prefab.apply", new JsonObject { ["instance"] = Text(place.Instance) });
                }

                if (ImGui.MenuItem("Revert Overrides"))
                {
                    Do("prefab.revert", new JsonObject { ["instance"] = Text(place.Instance) });
                }
            }

            if (ImGui.MenuItem("Frame", "F"))
            {
                Do("view.camera.set", new JsonObject { ["frame"] = Text(id) });
            }

            ImGui.Separator();
            if (ImGui.MenuItem("Delete", "Del"))
            {
                Do("entity.delete", new JsonObject { ["id"] = Text(id) });
            }

            ImGui.EndPopup();
        }

        if (open)
        {
            foreach (Guid k in kids.ToList())
            {
                Node(k);
            }

            ImGui.TreePop();
        }
    }

    /// <summary>Make the last item take dropped entities (reparent) and prefabs (place under it).</summary>
    private void DropTarget(Guid? parent)
    {
        if (!ImGui.BeginDragDropTarget())
        {
            return;
        }

        if (!ImGui.AcceptDragDropPayload(EntityPayload).IsNull && dragEntity is Guid e && e != parent)
        {
            var args = new JsonObject { ["id"] = Text(e) };
            if (parent is Guid p)
            {
                args["parent"] = Text(p);
            }

            Do("entity.reparent", args);
            dragEntity = null;
        }

        if (!ImGui.AcceptDragDropPayload(AssetPayload).IsNull && dragAsset is string a && ed.Assets.Find(a)?.Kind == AssetKind.Prefab)
        {
            var args = new JsonObject { ["prefab"] = a };
            if (parent is Guid p)
            {
                args["parent"] = Text(p);
            }

            Do("prefab.instantiate", args);
            dragAsset = null;
        }

        ImGui.EndDragDropTarget();
    }

    private static string Slug(string name)
    {
        string s = new([.. name.ToLowerInvariant().Select(static c => char.IsLetterOrDigit(c) ? c : '-')]);
        return s.Trim('-').Length > 0 ? s.Trim('-') : "prefab";
    }

    private void ProjectPanel()
    {
        bool open = Open[ProjectWindow];
        if (ImGui.Begin(ProjectWindow, ref open))
        {
            if (ImGui.Button("Refresh"))
            {
                ed.AfterFilesChanged([]);
            }

            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1);
            ImGui.InputTextWithHint("##pfilter", "Search files", ref projectFilter, 128);
            ImGui.BeginChild("files");
            FileRow(ed.Project.FileRelative, "project");
            foreach (string root in ed.Project.ContentRoots)
            {
                Folder(ed.Project.Full(root), root);
            }

            ImGui.EndChild();
        }

        ImGui.End();
        Open[ProjectWindow] = open;
    }

    private void Folder(string full, string label)
    {
        if (!Directory.Exists(full))
        {
            return;
        }

        ImGui.SetNextItemOpen(true, ImGuiCond.Once);
        if (!ImGui.TreeNodeEx($"{label}/###{full}", ImGuiTreeNodeFlags.SpanAvailWidth))
        {
            return;
        }

        foreach (string d in Directory.GetDirectories(full).Order(StringComparer.Ordinal))
        {
            if (!Path.GetFileName(d).StartsWith('.'))
            {
                Folder(d, Path.GetFileName(d));
            }
        }

        foreach (string f in Directory.GetFiles(full).Order(StringComparer.Ordinal))
        {
            if (f.EndsWith(".meta", StringComparison.Ordinal))
            {
                continue;
            }

            string rel = ed.Project.Relative(f);
            if (projectFilter.Length > 0 && !rel.Contains(projectFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            AssetEntry? a = ed.Assets.Find(rel);
            FileRow(rel, a?.Kind.ToString().ToLowerInvariant());
        }

        ImGui.TreePop();
    }

    private void FileRow(string rel, string? kind)
    {
        bool selected = ed.SelectedAsset == rel;
        Vector4 color = kind switch
        {
            null => Theme.Muted,
            "prefab" => Theme.Prefab,
            "scene" => new Vector4(0.75f, 0.88f, 0.62f, 1),
            _ => new Vector4(0.90f, 0.90f, 0.92f, 1),
        };
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        string tag = kind is null ? "" : $"  ({kind})";
        bool clicked = ImGui.Selectable($"{Path.GetFileName(rel)}{tag}###{rel}", selected, ImGuiSelectableFlags.AllowDoubleClick);
        ImGui.PopStyleColor();
        if (clicked)
        {
            ed.SelectedAsset = rel;
            ed.Selected = null;
            if (ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left) && kind == "scene")
            {
                Guard(() => Do("scene.open", new JsonObject { ["path"] = rel, ["discard"] = true }));
            }
        }

        if (kind == "prefab" && ImGui.BeginDragDropSource(ImGuiDragDropFlags.None))
        {
            dragAsset = rel;
            byte one = 1;
            ImGui.SetDragDropPayload(AssetPayload, &one, 1);
            ImGui.TextUnformatted(Path.GetFileName(rel));
            ImGui.EndDragDropSource();
        }

        if (kind is not null && kind != "project" && ImGui.BeginPopupContextItem())
        {
            ed.SelectedAsset = rel;
            if (kind == "scene" && ImGui.MenuItem("Open"))
            {
                Guard(() => Do("scene.open", new JsonObject { ["path"] = rel, ["discard"] = true }));
            }

            if (kind == "prefab" && ImGui.MenuItem("Place in Scene"))
            {
                Do("prefab.instantiate", new JsonObject { ["prefab"] = rel });
            }

            if (ImGui.MenuItem("Rename..."))
            {
                Ask("Rename asset", Path.GetFileName(rel));
            }

            if (ImGui.MenuItem("Find References"))
            {
                ToolOutput? r = Do("asset.refs", new JsonObject { ["asset"] = rel });
                ed.Log.Info("assets", $"{rel} is used by {r?.Json?["referencedBy"]?.ToJsonString() ?? "nothing"}{(r?.Json?["openScene"] is JsonValue v && v.GetValue<bool>() ? " and the open scene" : "")}");
            }

            if (ImGui.MenuItem("Validate"))
            {
                ToolOutput? r = Do("asset.validate", new JsonObject { ["asset"] = rel });
                bool ok = r?.Json?["ok"] is JsonValue ov && ov.GetValue<bool>();
                ed.Log.Write(ok ? LogLevel.Info : LogLevel.Warning, "assets", ok ? $"{rel} is valid" : $"{rel}: {r?.Json?["problems"]?.ToJsonString()}");
            }

            ImGui.EndPopup();
        }
    }

    private void Console()
    {
        bool open = Open[ConsoleWindow];
        if (ImGui.Begin(ConsoleWindow, ref open))
        {
            if (ImGui.Button("Clear"))
            {
                Do("log.clear");
            }

            ImGui.SameLine();
            ImGui.Checkbox("Debug", ref showDebug);
            ImGui.SameLine();
            ImGui.Checkbox("Info", ref showInfo);
            ImGui.SameLine();
            ImGui.Checkbox("Warnings", ref showWarnings);
            ImGui.Separator();
            ImGui.BeginChild("log");
            IReadOnlyList<LogLine> lines = ed.Log.Read(500);
            foreach (LogLine l in lines)
            {
                if ((l.Level == LogLevel.Debug && !showDebug) || (l.Level == LogLevel.Info && !showInfo) || (l.Level == LogLevel.Warning && !showWarnings))
                {
                    continue;
                }

                Vector4 c = l.Level switch
                {
                    LogLevel.Error => Theme.Error,
                    LogLevel.Warning => Theme.Warning,
                    LogLevel.Debug => Theme.Muted,
                    _ => l.Source == "claude" || l.Source == "mcp" ? Theme.Claude : new Vector4(0.85f, 0.85f, 0.88f, 1),
                };
                Colored(c, $"{l.Time.ToLocalTime():HH:mm:ss}  {l.Source,-7} {l.Text}");
            }

            if (lines.Count > 0 && lines[^1].Sequence != lastLogSeen)
            {
                lastLogSeen = lines[^1].Sequence;
                ImGui.SetScrollHereY(1f);
            }

            ImGui.EndChild();
        }

        ImGui.End();
        Open[ConsoleWindow] = open;
    }

    private void History()
    {
        bool open = Open[HistoryWindow];
        if (ImGui.Begin(HistoryWindow, ref open))
        {
            ImGui.BeginDisabled(!ed.Bus.CanUndo);
            if (ImGui.Button("Undo"))
            {
                Do("undo.undo");
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
            ImGui.BeginDisabled(!ed.Bus.CanRedo);
            if (ImGui.Button("Redo"))
            {
                Do("undo.redo");
            }

            ImGui.EndDisabled();
            ImGui.SameLine();
            Colored(Theme.Muted, "Changes by you and by Claude share one undo history.");
            ImGui.Separator();
            ImGui.BeginChild("journal");
            IReadOnlyList<JournalEntry> j = ed.Bus.Journal;
            foreach (JournalEntry e in j.Skip(System.Math.Max(0, j.Count - 300)))
            {
                string who = e.Author == "claude" ? "Claude" : e.Author == CommandBus.User ? "You" : e.Author;
                string verb = e.Kind switch
                {
                    JournalKind.Undo => "undid",
                    JournalKind.Redo => "redid",
                    _ => "",
                };
                Colored(e.Author == "claude" ? Theme.Claude : Theme.Muted, $"{e.Sequence,4}  {who,-6}");
                ImGui.SameLine();
                ImGui.TextUnformatted($"{verb}{(verb.Length > 0 ? " " : "")}{e.Description}");
            }

            if (ImGui.GetScrollY() >= ImGui.GetScrollMaxY() - 4)
            {
                ImGui.SetScrollHereY(1f);
            }

            ImGui.EndChild();
        }

        ImGui.End();
        Open[HistoryWindow] = open;
    }
}
