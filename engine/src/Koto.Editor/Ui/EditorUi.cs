using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hexa.NET.ImGui;
using Koto.Core.Scenes;
using Koto.Editor.Claude;
using Koto.Editor.Mcp;
using Koto.Editor.Model;
using Koto.Editor.Tools;

namespace Koto.Editor.Ui;

/// <summary>
/// The editor's window contents. By default it is built around Claude: the sessions, the Claude panel, and the output
/// (the game, the scene and the log). <see cref="EditorWorkspace.DeveloperOptions"/> adds the panels for editing by
/// hand: hierarchy, inspector, project files, history, play and network. Every change it makes is a tool call on the
/// command bus, the same calls Claude makes through MCP, so a click and a tool call are undone the same way.
/// </summary>
public sealed unsafe partial class EditorUi
{
    /// <summary>The window titles, which are also the dock ids.</summary>
    public const string HierarchyWindow = "Hierarchy", InspectorWindow = "Inspector", SceneWindow = "Scene", ProjectWindow = "Project",
        ConsoleWindow = "Console", HistoryWindow = "History", ClaudeWindow = "Claude", PlayWindow = "Play", GameWindow = "Game";

    /// <summary>The panels for editing by hand, shown with developer options on.</summary>
    public static readonly IReadOnlySet<string> DeveloperWindows = new HashSet<string> { HierarchyWindow, InspectorWindow, ProjectWindow, HistoryWindow, PlayWindow, NetWindow };

    private readonly EditorSession ed;
    private readonly DockLayout layout;
    private bool devAlone;
    private string status = "";
    private Vector4 statusColor = Theme.Muted;
    private double statusUntil;
    private double time;
    private string? popup;
    private string popupText = "";
    private Guid? popupEntity;
    private Action? afterSave;

    /// <summary>Make the UI for an editor.</summary>
    /// <param name="editor">The editor.</param>
    /// <param name="claude">The Claude panel's state, or null to leave the panel out.</param>
    /// <param name="layout">The dock layout every session's UI shares (null: its own).</param>
    public EditorUi(EditorSession editor, ClaudePanel? claude = null, DockLayout? layout = null)
    {
        ed = editor;
        Claude = claude;
        this.layout = layout ?? new DockLayout();
        ed.Log.Written += l =>
        {
            if (l.Level >= LogLevel.Warning)
            {
                ShowStatus(l.Text, l.Level == LogLevel.Error ? Theme.Error : Theme.Warning);
            }
        };
    }

    /// <summary>The Claude panel, or null.</summary>
    public ClaudePanel? Claude { get; }

    /// <summary>The MCP server, for the status line, or null.</summary>
    public McpHost? Mcp { get; set; }

    /// <summary>The sessions beside this one, or null when the editor runs alone.</summary>
    public EditorWorkspace? Workspace => ed.Workspace;

    /// <summary>Show the panels for editing by hand (shared by every session).</summary>
    public bool DeveloperOptions
    {
        get => Workspace?.DeveloperOptions ?? devAlone;
        set
        {
            if (Workspace is { } w)
            {
                w.DeveloperOptions = value;
            }
            else
            {
                devAlone = value;
            }
        }
    }

    /// <summary>Which panels are open, by window title.</summary>
    public Dictionary<string, bool> Open { get; } = new()
    {
        [SessionsWindow] = true,
        [HierarchyWindow] = true,
        [InspectorWindow] = true,
        [SceneWindow] = true,
        [ProjectWindow] = true,
        [ConsoleWindow] = true,
        [HistoryWindow] = true,
        [ClaudeWindow] = true,
        [PlayWindow] = true,
        [GameWindow] = true,
        [NetWindow] = true,
    };

    /// <summary>Draws the running game into a texture for the Game panel: width, height, seconds; null when there is nothing to show.</summary>
    public Func<int, int, double, ulong?>? GameFrame { get; set; }

    /// <summary>Set when the person asks to quit (File, Exit).</summary>
    public bool QuitRequested { get; set; }

    /// <summary>Quit, asking Save / Don't save / Cancel first when the scene has unsaved changes (the window's close box).</summary>
    public void RequestQuit() => Guard(() => QuitRequested = true);

    /// <summary>The last status line (tool errors and notes), for the bars.</summary>
    public string Status => status;

    /// <summary>Build one frame of the UI. Call between <c>ImGui.NewFrame</c> and <c>ImGui.Render</c>.</summary>
    /// <param name="dt">Seconds since the last frame.</param>
    public void Draw(float dt)
    {
        time += dt;
        MenuBar();
        Dock();
        Shortcuts();
        if (Shown(SessionsWindow))
        {
            SessionsPanel();
        }

        if (Shown(HierarchyWindow))
        {
            Hierarchy();
        }

        if (Open[SceneWindow])
        {
            SceneView();
        }

        if (Shown(InspectorWindow))
        {
            Inspector();
        }

        if (Shown(ProjectWindow))
        {
            ProjectPanel();
        }

        if (Open[ConsoleWindow])
        {
            Console();
        }

        if (Shown(HistoryWindow))
        {
            History();
        }

        if (Shown(PlayWindow))
        {
            PlayPanel();
        }

        if (Open[GameWindow])
        {
            GamePanel(dt);
        }

        if (Shown(NetWindow))
        {
            NetPanel();
        }

        if (Claude is not null && Open[ClaudeWindow])
        {
            ClaudeView();
        }

        Popups();
    }

    /// <summary>Whether a panel is drawn: open, and either an AI-first panel or developer options are on.</summary>
    /// <param name="window">The window title.</param>
    public bool Shown(string window) => Open[window] && (DeveloperOptions || !DeveloperWindows.Contains(window));

    /// <summary>Run a tool as the person. A refusal shows in the status line and the log; nothing changes.</summary>
    /// <param name="tool">The tool name.</param>
    /// <param name="args">Its arguments.</param>
    /// <returns>The result, or null when it failed.</returns>
    public ToolOutput? Do(string tool, JsonObject? args = null)
    {
        try
        {
            using JsonDocument d = JsonDocument.Parse((args ?? []).ToJsonString());
            return ed.Tools.Call(tool, d.RootElement, Koto.Commands.CommandBus.User);
        }
        catch (ToolException e)
        {
            ed.Log.Error("editor", $"{tool}: {e.Message}");
            return null;
        }
    }

    private void ShowStatus(string text, Vector4 color)
    {
        status = text;
        statusColor = color;
        statusUntil = time + 6;
    }

    private void MenuBar()
    {
        if (!ImGui.BeginMainMenuBar())
        {
            return;
        }

        if (ImGui.BeginMenu("File"))
        {
            if (ImGui.MenuItem("New Scene", "Ctrl+N"))
            {
                Guard(() => Do("scene.new"));
            }

            if (ImGui.BeginMenu("Open Scene"))
            {
                foreach (AssetEntry s in ed.Assets.All.Where(static a => a.Kind == AssetKind.Scene))
                {
                    if (ImGui.MenuItem(s.Path, "", s.Path == ed.Scene.Path, true))
                    {
                        string path = s.Path;
                        Guard(() => Do("scene.open", new JsonObject { ["path"] = path, ["discard"] = true }));
                    }
                }

                ImGui.EndMenu();
            }

            if (ImGui.MenuItem("Save Scene", "Ctrl+S"))
            {
                Save();
            }

            if (ImGui.MenuItem("Save Scene As..."))
            {
                Ask("Save scene as", $"scenes/{ed.Scene.Name}.kscene");
            }

            ImGui.Separator();
            if (ImGui.MenuItem("Validate Project"))
            {
                ToolOutput? r = Do("asset.validate");
                bool ok = r?.Json?["ok"] is JsonValue v && v.GetValue<bool>();
                ed.Log.Write(ok ? LogLevel.Info : LogLevel.Warning, "assets", ok ? $"every file is valid ({r!.Json!["checked"]} checked)" : r?.Json?["problems"]?.ToJsonString() ?? "validation failed");
            }

            ImGui.Separator();
            if (ImGui.MenuItem("Exit"))
            {
                Guard(() => QuitRequested = true);
            }

            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("Edit"))
        {
            string undo = ed.Bus.NextUndo is { } u ? $"Undo {u.Description}{(ed.Bus.NextUndoAuthor == "claude" ? " (Claude)" : "")}" : "Undo";
            if (ImGui.MenuItem(undo, "Ctrl+Z", false, ed.Bus.CanUndo))
            {
                Do("undo.undo");
            }

            string redo = ed.Bus.NextRedo is { } r ? $"Redo {r.Description}" : "Redo";
            if (ImGui.MenuItem(redo, "Ctrl+Y", false, ed.Bus.CanRedo))
            {
                Do("undo.redo");
            }

            ImGui.Separator();
            if (ImGui.MenuItem("Delete", "Del", false, ed.Selected is not null))
            {
                Do("entity.delete", new JsonObject { ["id"] = Text(ed.Selected!.Value) });
            }

            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("Entity"))
        {
            if (ImGui.MenuItem("Create Empty"))
            {
                CreateEmpty(null);
            }

            if (ImGui.MenuItem("Create Empty Child", "", false, ed.Selected is not null))
            {
                CreateEmpty(ed.Selected);
            }

            if (ImGui.BeginMenu("Place Prefab"))
            {
                PrefabMenu(ed.Selected);
                ImGui.EndMenu();
            }

            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("Window"))
        {
            bool dev = DeveloperOptions;
            if (ImGui.MenuItem("Developer options", "", dev, true))
            {
                // the hand-editing panels come and go, and the layout is rebuilt around them
                DeveloperOptions = !dev;
            }

            ImGui.Separator();
            foreach (string w in Open.Keys.ToList())
            {
                if ((w == ClaudeWindow && Claude is null) || (!DeveloperOptions && DeveloperWindows.Contains(w)))
                {
                    continue;
                }

                bool on = Open[w];
                if (ImGui.MenuItem(w, "", on, true))
                {
                    Open[w] = !on;
                }
            }

            ImGui.Separator();
            if (ImGui.MenuItem("Reset Layout"))
            {
                layout.Built = null;
            }

            ImGui.EndMenu();
        }

        PlayControls();

        // the right end: the scene, the MCP server, and the last note
        string right = $"{ed.Project.Name}  |  {ed.Scene.Name}{(ed.Scene.Dirty ? " *" : "")}  |  MCP {(Mcp?.Endpoint is Uri u2 ? u2.Authority : "off")}";
        if (time < statusUntil && status.Length > 0)
        {
            string s = status.Length > 90 ? status[..87] + "..." : status;
            ImGui.SameLine(ImGui.GetWindowWidth() - ImGui.CalcTextSize(right).X - ImGui.CalcTextSize(s).X - 40);
            Colored(statusColor, s, wrap: false);
        }

        ImGui.SameLine(ImGui.GetWindowWidth() - ImGui.CalcTextSize(right).X - 12);
        Colored(Theme.Muted, right, wrap: false);
        ImGui.EndMainMenuBar();
    }

    private void PrefabMenu(Guid? parent)
    {
        foreach (AssetEntry p in ed.Assets.All.Where(static a => a.Kind == AssetKind.Prefab))
        {
            if (ImGui.MenuItem(p.Path))
            {
                var args = new JsonObject { ["prefab"] = p.Path };
                if (parent is Guid g)
                {
                    args["parent"] = Text(g);
                }

                Do("prefab.instantiate", args);
            }
        }
    }

    private void CreateEmpty(Guid? parent)
    {
        var args = new JsonObject { ["name"] = "Entity" };
        if (parent is Guid g)
        {
            args["parent"] = Text(g);
        }

        Do("entity.create", args);
    }

    private void Save()
    {
        if (ed.Scene.Path is null)
        {
            Ask("Save scene as", "scenes/untitled.kscene");
        }
        else
        {
            Do("scene.save");
        }
    }

    /// <summary>Run an action that would throw away unsaved edits only after asking.</summary>
    private void Guard(Action then)
    {
        if (ed.Scene.Dirty)
        {
            afterSave = then;
            popup = "Unsaved changes";
        }
        else
        {
            then();
        }
    }

    private void Ask(string title, string initial, Guid? entity = null)
    {
        popup = title;
        popupText = initial;
        popupEntity = entity;
    }

    private void Dock()
    {
        ImGuiViewportPtr vp = ImGui.GetMainViewport();
        uint id = ImGui.GetID("KotoDock");
        bool dev = DeveloperOptions;
        if (layout.Built != dev)
        {
            layout.Built = dev;
            ImGuiP.DockBuilderRemoveNode(id);
            ImGuiP.DockBuilderAddNode(id, (ImGuiDockNodeFlags)(1 << 10));
            ImGuiP.DockBuilderSetNodeSize(id, vp.WorkSize);
            uint left, rest, claude, output, bottom, top;
            ImGuiP.DockBuilderSplitNode(id, ImGuiDir.Left, dev ? 0.17f : 0.15f, &left, &rest);
            if (dev)
            {
                // by hand too: the hierarchy under the sessions, the inspector on the right, the tools under the output
                uint sessions, hierarchy, right, center;
                ImGuiP.DockBuilderSplitNode(left, ImGuiDir.Up, 0.32f, &sessions, &hierarchy);
                ImGuiP.DockBuilderSplitNode(rest, ImGuiDir.Right, 0.24f, &right, &center);
                ImGuiP.DockBuilderSplitNode(center, ImGuiDir.Left, 0.38f, &claude, &output);
                ImGuiP.DockBuilderSplitNode(output, ImGuiDir.Down, 0.32f, &bottom, &top);
                ImGuiP.DockBuilderDockWindow(SessionsWindow, sessions);
                ImGuiP.DockBuilderDockWindow(HierarchyWindow, hierarchy);
                ImGuiP.DockBuilderDockWindow(InspectorWindow, right);
                ImGuiP.DockBuilderDockWindow(ProjectWindow, bottom);
                ImGuiP.DockBuilderDockWindow(HistoryWindow, bottom);
                ImGuiP.DockBuilderDockWindow(PlayWindow, bottom);
                ImGuiP.DockBuilderDockWindow(NetWindow, bottom);
            }
            else
            {
                // Claude first: the sessions, the conversation, and what it makes (the game, the scene, the log)
                ImGuiP.DockBuilderSplitNode(rest, ImGuiDir.Left, 0.40f, &claude, &output);
                ImGuiP.DockBuilderSplitNode(output, ImGuiDir.Down, 0.26f, &bottom, &top);
                ImGuiP.DockBuilderDockWindow(SessionsWindow, left);
            }

            ImGuiP.DockBuilderDockWindow(ClaudeWindow, claude);
            ImGuiP.DockBuilderDockWindow(SceneWindow, top);
            ImGuiP.DockBuilderDockWindow(GameWindow, top);
            ImGuiP.DockBuilderDockWindow(ConsoleWindow, bottom);
            ImGuiP.DockBuilderFinish(id);
            sceneToFront = 2; // the Game tab shares the scene's node; the scene starts in front
        }

        ImGui.DockSpaceOverViewport(id, vp);
    }

    private void Shortcuts()
    {
        ImGuiIOPtr io = ImGui.GetIO();
        if (io.WantTextInput)
        {
            return;
        }

        // while the game has the keyboard, only Ctrl+P (stop) is the editor's
        if (GameHasKeys && !(io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.P)))
        {
            return;
        }

        if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.Z) && !io.KeyShift)
        {
            Do("undo.undo");
        }
        else if (io.KeyCtrl && (ImGui.IsKeyPressed(ImGuiKey.Y) || (io.KeyShift && ImGui.IsKeyPressed(ImGuiKey.Z))))
        {
            Do("undo.redo");
        }
        else if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.S))
        {
            Save();
        }
        else if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.P))
        {
            Do(ed.Play.Active ? "play.stop" : "play.start");
        }
        else if (io.KeyCtrl && ImGui.IsKeyPressed(ImGuiKey.N))
        {
            Guard(() => Do("scene.new"));
        }
    }

    private void Popups()
    {
        if (popup is not null && !ImGui.IsPopupOpen(popup))
        {
            ImGui.OpenPopup(popup);
        }

        if (ImGui.BeginPopupModal("Unsaved changes"))
        {
            ImGui.TextUnformatted($"{ed.Scene.Name} has unsaved changes.");
            if (ImGui.Button("Save"))
            {
                if (ed.Scene.Path is null)
                {
                    Close();
                    Ask("Save scene as", "scenes/untitled.kscene");
                }
                else if (Do("scene.save") is not null)
                {
                    Close();
                    afterSave?.Invoke();
                    afterSave = null;
                }
            }

            ImGui.SameLine();
            if (ImGui.Button("Don't save"))
            {
                Close();
                ed.Scene.MarkSaved();
                afterSave?.Invoke();
                afterSave = null;
            }

            ImGui.SameLine();
            if (ImGui.Button("Cancel"))
            {
                Close();
                afterSave = null;
            }

            ImGui.EndPopup();
        }

        TextPopup("Save scene as", "Path (project relative)", "Save", t =>
        {
            if (Do("scene.save", new JsonObject { ["path"] = t }) is not null)
            {
                afterSave?.Invoke();
                afterSave = null;
                return true;
            }

            return false;
        });
        TextPopup("Rename entity", "Name", "Rename", t => Do("entity.set", new JsonObject { ["id"] = Text(popupEntity!.Value), ["name"] = t }) is not null);
        TextPopup("Make prefab", "New prefab path", "Make", t => Do("prefab.create", new JsonObject { ["id"] = Text(popupEntity!.Value), ["path"] = t }) is not null);
        TextPopup("Rename asset", "New file name", "Rename", t => Do("asset.rename", new JsonObject { ["asset"] = ed.SelectedAsset!, ["name"] = t }) is not null);
        TextPopup("Add component", "Component name (like RigidBody)", "Add", t => Do("entity.set", new JsonObject { ["id"] = Text(popupEntity!.Value), ["component"] = t, ["value"] = new JsonObject() }) is not null);
    }

    private void TextPopup(string title, string label, string ok, Func<string, bool> run)
    {
        if (!ImGui.BeginPopupModal(title))
        {
            return;
        }

        ImGui.TextUnformatted(label);
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
        }

        ImGui.SetNextItemWidth(360);
        bool enter = ImGui.InputText("##text", ref popupText, 260, ImGuiInputTextFlags.EnterReturnsTrue);
        if ((ImGui.Button(ok) || enter) && popupText.Trim().Length > 0 && run(popupText.Trim()))
        {
            Close();
        }

        ImGui.SameLine();
        if (ImGui.Button("Cancel"))
        {
            Close();
        }

        ImGui.EndPopup();
    }

    private void Close()
    {
        popup = null;
        ImGui.CloseCurrentPopup();
    }

    internal static string Text(Guid g) => KotoFiles.Text(g);

    internal static void Colored(Vector4 color, string text, bool wrap = true)
    {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.PushTextWrapPos(wrap ? 0 : -1);
        ImGui.TextUnformatted(text);
        ImGui.PopTextWrapPos();
        ImGui.PopStyleColor();
    }
}
