using Hexa.NET.ImGui;
using Koto.Editor.Model;

namespace Koto.Editor.Ui;

/// <summary>The shared dock layout: built once for every session's UI, and again when developer options change.</summary>
public sealed class DockLayout
{
    /// <summary>Null until built; then whether it was built with developer options on.</summary>
    public bool? Built { get; set; }
}

/// <summary>The Sessions panel: every piece of work open in the editor, which one is shown, and starting another.</summary>
public sealed unsafe partial class EditorUi
{
    /// <summary>The Sessions panel's title.</summary>
    public const string SessionsWindow = "Sessions";

    private void SessionsPanel()
    {
        bool open = Open[SessionsWindow];
        if (ImGui.Begin(SessionsWindow, ref open))
        {
            if (Workspace is not EditorWorkspace w)
            {
                Colored(Theme.Muted, "This editor runs one session.");
            }
            else
            {
                Sessions(w);
            }
        }

        ImGui.End();
        Open[SessionsWindow] = open;
    }

    private void Sessions(EditorWorkspace w)
    {
        foreach (WorkSession s in w.Sessions)
        {
            bool focused = s == w.Focused;
            if (ImGui.Selectable($"{s.Title}##session{s.Number}", focused) && !focused)
            {
                w.Focus(s);
            }

            if (ImGui.BeginPopupContextItem($"##session-menu{s.Number}"))
            {
                if (ImGui.MenuItem("Close session", "", false, w.Sessions.Count > 1))
                {
                    if (s.Editor.Scene.Dirty)
                    {
                        ShowStatus($"session {s.Number} has unsaved changes: save them there first", Theme.Warning);
                    }
                    else
                    {
                        w.CloseLater(s);
                    }
                }

                ImGui.EndPopup();
            }

            string doing = s.Editor.Play.Active ? "playing"
                : s.Editor.Net.Active ? $"together: {s.Editor.Net.Game}"
                : s.Claude?.Session is { Busy: true } ? "Claude is working"
                : "";
            if (doing.Length > 0)
            {
                ImGui.Indent();
                Colored(Theme.Muted, doing);
                ImGui.Unindent();
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        Colored(Theme.Muted, "Start another session on");
        foreach (AssetEntry a in ed.Assets.All.Where(static a => a.Kind == AssetKind.Scene))
        {
            if (w.Holder(a.Path, null) is null && ImGui.Selectable($"+ {a.Path}##open-{a.Path}"))
            {
                string path = a.Path;
                Do("session.open", new System.Text.Json.Nodes.JsonObject { ["scene"] = path });
            }
        }

        if (ImGui.Selectable("+ a new empty scene##open-new"))
        {
            Do("session.open");
        }

        if (ImGui.IsItemHovered())
        {
            ImGui.SetTooltip("Each session has its own scene, Claude, history and play; they all keep running side by side.");
        }
    }
}
