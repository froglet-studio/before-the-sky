using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Koto.Commands;
using Koto.Core;
using Koto.Core.Scenes;
using Koto.Editor.Build;
using Koto.Editor.Play;
using Koto.Editor.Scripts;
using Koto.Editor.Tools;

namespace Koto.Editor.Model;

/// <summary>The scene view's camera: it orbits a target point.</summary>
public sealed class SceneCamera
{
    /// <summary>The point it looks at.</summary>
    public Vector3 Target = Vector3.Zero;

    /// <summary>Turn around the up axis, radians.</summary>
    public float Yaw = 0.7f;

    /// <summary>Tilt above the ground, radians.</summary>
    public float Pitch = 0.45f;

    /// <summary>Metres from the target.</summary>
    public float Distance = 12f;

    /// <summary>Vertical field of view, radians.</summary>
    public float Fov = 1.0f;

    /// <summary>Where the camera is.</summary>
    public Vector3 Position => Target + (Distance * new Vector3(MathF.Cos(Pitch) * MathF.Sin(Yaw), MathF.Sin(Pitch), MathF.Cos(Pitch) * MathF.Cos(Yaw)));

    /// <summary>Place the camera at a point, looking at another.</summary>
    /// <param name="position">Where it is.</param>
    /// <param name="target">What it looks at.</param>
    public void LookAt(Vector3 position, Vector3 target)
    {
        Vector3 d = position - target;
        Target = target;
        Distance = MathF.Max(0.1f, d.Length());
        Pitch = MathF.Asin(System.Math.Clamp(d.Y / Distance, -1f, 1f));
        Yaw = MathF.Atan2(d.X, d.Z);
    }

    /// <summary>The view matrix (System.Numerics, row vectors).</summary>
    public Matrix4x4 View => Matrix4x4.CreateLookAt(Position, Target, Vector3.UnitY);

    /// <summary>The projection matrix for an aspect ratio.</summary>
    /// <param name="aspect">Width over height.</param>
    public Matrix4x4 Projection(float aspect) => Matrix4x4.CreatePerspectiveFieldOfView(Fov, MathF.Max(0.01f, aspect), 0.05f, 2000f);
}

/// <summary>
/// One running editor: the project, its assets, the open scene, the command bus and every tool. The window, the MCP
/// server and the bars all drive this same object; nothing about it needs a window or a GPU.
/// </summary>
public sealed class EditorSession : IDisposable
{
    private FileSystemWatcher? watcher;
    private int watchPending;

    /// <summary>Open the editor on a project.</summary>
    /// <param name="project">The project.</param>
    /// <param name="log">The log, or a new one.</param>
    public EditorSession(Project project, EditorLog? log = null)
    {
        Log = log ?? new EditorLog();
        Project = project;
        Assets = new AssetDatabase(project, Log);
        Scene = new SceneDocument(NewSceneDoc(), null, Assets);
        Scripts = new ScriptHost(project.Doc["scripts"] is JsonNode sp ? project.Full((string)sp!) : null, Log);
        Play = new PlaySession(this);
        Net = new NetSession(this);
        Builds = new BuildRunner(this);
        Tools = new ToolRegistry(this);
        EditorTools.RegisterAll(this);
        string? startup = project.StartupScene;
        if (startup is not null && File.Exists(project.Full(startup)))
        {
            OpenScene(startup);
        }

        Log.Info("editor", $"opened project {project.Name} ({Assets.All.Count} assets)");
    }

    /// <summary>The log.</summary>
    public EditorLog Log { get; }

    /// <summary>The sessions this editor is one of, or null when it stands alone (headless bars).</summary>
    public EditorWorkspace? Workspace { get; internal set; }

    /// <summary>The main-thread dispatcher.</summary>
    public Dispatcher Dispatcher { get; } = new();

    /// <summary>The project.</summary>
    public Project Project { get; }

    /// <summary>The asset database.</summary>
    public AssetDatabase Assets { get; }

    /// <summary>The open scene.</summary>
    public SceneDocument Scene { get; private set; }

    /// <summary>The command bus: every change goes through it.</summary>
    public CommandBus Bus { get; } = new();

    /// <summary>The commands, by tool name.</summary>
    public CommandRegistry Commands { get; } = new();

    /// <summary>The game's scripts: compile, load, reload.</summary>
    public ScriptHost Scripts { get; }

    /// <summary>Play mode.</summary>
    public PlaySession Play { get; }

    /// <summary>Multiplayer: hosting, AI players, local copies and the M7 logs.</summary>
    public NetSession Net { get; }

    /// <summary>Cooks and builds.</summary>
    public BuildRunner Builds { get; }

    /// <summary>
    /// The transforms the scene view draws in place of the scene's own: the running copy's while playing, otherwise
    /// the ones being dragged (<see cref="Preview"/>).
    /// </summary>
    public IReadOnlyDictionary<Guid, Transform> ViewTransforms => Play.Active ? Play.Transforms : Preview;

    /// <summary>Every tool: the commands, and the queries and actions that change no scene.</summary>
    public ToolRegistry Tools { get; }

    /// <summary>The selected entity, or null.</summary>
    public Guid? Selected { get; set; }

    /// <summary>The selected asset (project relative), or null.</summary>
    public string? SelectedAsset { get; set; }

    /// <summary>The scene view's camera.</summary>
    public SceneCamera Camera { get; } = new();

    /// <summary>Transforms shown in place of the scene's while a gizmo or field is being dragged (UI only).</summary>
    public Dictionary<Guid, Transform> Preview { get; } = [];

    /// <summary>Draws the editor into pixels (set by the UI host when a GPU is open): width, height to PNG bytes.</summary>
    public Func<int, int, byte[]>? Screenshot { get; set; }

    /// <summary>Draws the running game's view (camera, world, HUD) at a size and returns a PNG; set by a host with a GPU.</summary>
    public Func<int, int, byte[]>? GameScreenshot { get; set; }

    /// <summary>Draws a scene with the M3 renderer (set by the UI host when a GPU is open): RGBA pixels and the
    /// frame's stats.</summary>
    public Func<Koto.Render.Frame.RenderScene, Koto.Render.RenderOptions, int, int, (byte[] Rgba, Koto.Render.FrameStats Stats)>? RenderFrame { get; set; }

    /// <summary>Raised after another scene is opened or made.</summary>
    public event Action? SceneOpened;

    /// <summary>Open a project from its file or folder.</summary>
    /// <param name="path">The <c>.kotoproj</c> or its folder.</param>
    /// <param name="log">The log, or a new one.</param>
    public static EditorSession Open(string path, EditorLog? log = null) => new(Project.Open(path), log);

    /// <summary>A new empty scene document.</summary>
    public static SceneDoc NewSceneDoc() => new()
    {
        Id = Guid.CreateVersion7(),
        Settings = new System.Text.Json.Nodes.JsonObject { ["seed"] = 1 },
    };

    /// <summary>Start an empty, unsaved scene. Undo history is cleared.</summary>
    public void NewScene()
    {
        Scene = new SceneDocument(NewSceneDoc(), null, Assets);
        Opened("new scene");
    }

    /// <summary>Open a scene file. Undo history is cleared.</summary>
    /// <param name="path">Project relative.</param>
    public void OpenScene(string path)
    {
        path = path.Replace('\\', '/');
        Taken(path);
        SceneDoc doc = KotoFiles.ReadScene(File.ReadAllText(Project.Inside(path)));
        Scene = new SceneDocument(doc, path, Assets);
        Opened($"opened {path}");
    }

    /// <summary>Save the scene, to its own path or a new one.</summary>
    /// <param name="path">Project relative, or null for the scene's own path.</param>
    /// <returns>The path written.</returns>
    public string SaveScene(string? path = null)
    {
        path = path?.Replace('\\', '/') ?? Scene.Path ?? throw new InvalidOperationException("the scene has never been saved: give a path");
        if (!path.EndsWith(".kscene", StringComparison.Ordinal))
        {
            throw new ArgumentException($"'{path}': scenes end in .kscene");
        }

        Taken(path);
        string full = Project.Inside(path);
        if (Scene.Path is not null && Scene.Path != path)
        {
            // "save as" makes a copy, and a copy takes a new id so two files never share one
            Scene.Doc.Id = Guid.CreateVersion7();
        }

        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        Scene.Doc.Schema ??= SchemaHint(path, "kscene");
        File.WriteAllText(full, Scene.Text);
        Scene.Path = path;
        Scene.MarkSaved();
        Assets.Rescan();
        Log.Info("editor", $"saved {path}");
        return path;
    }

    /// <summary>A scene is open in one session at a time: refuse one another session has.</summary>
    private void Taken(string path)
    {
        if (Workspace?.Holder(path, this) is WorkSession w)
        {
            throw new InvalidOperationException($"{path} is open in session {w.Number}: work on it there, or close that session first");
        }
    }

    /// <summary>The <c>$schema</c> hint for a new file: a relative path to engine/schemas when the project sits in the repo.</summary>
    /// <param name="path">The file, project relative.</param>
    /// <param name="kind">The schema's name (kscene, kprefab...).</param>
    public string SchemaHint(string path, string kind)
    {
        for (DirectoryInfo? d = new(Project.Root); d is not null; d = d.Parent)
        {
            string s = Path.Combine(d.FullName, "engine", "schemas", kind + ".schema.json");
            if (File.Exists(s))
            {
                string from = Path.GetDirectoryName(Project.Full(path))!;
                return Path.GetRelativePath(from, s).Replace(Path.DirectorySeparatorChar, '/');
            }
        }

        return $"https://froglet-studio.github.io/before-the-sky/schemas/{kind}.schema.json";
    }

    /// <summary>Run a command by tool name, as <paramref name="author"/>.</summary>
    /// <param name="name">The tool name.</param>
    /// <param name="args">Its arguments as JSON text.</param>
    /// <param name="author">Who asks.</param>
    /// <returns>The tool's result.</returns>
    public ToolOutput Run(string name, string args = "{}", string author = CommandBus.User)
    {
        using JsonDocument d = JsonDocument.Parse(args);
        return Tools.Call(name, d.RootElement.Clone(), author);
    }

    /// <summary>
    /// Compile the scripts now and, if playing, swap the new code in between ticks. A failed compile keeps the running
    /// code. Reports the compile, whether it swapped, and how many script load contexts are alive.
    /// </summary>
    public JsonObject ReloadScripts()
    {
        ScriptBuild b = Scripts.Compile();
        JsonObject o = EditorTools.ScriptJson(b);
        bool swapped = false;
        if (b.Ok && Play.Active)
        {
            ScriptLoad load = Scripts.Load();
            try
            {
                Play.Swap(load);
                swapped = true;
            }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                load.Dispose();
                Log.Error("scripts", $"the new scripts did not start; play stays on the old ones: {e.Message}");
                o["error"] = e.Message;
            }
        }

        o["generation"] = Scripts.Generation;
        o["swapped"] = swapped;
        o["liveContexts"] = Scripts.LiveContexts();
        return o;
    }

    /// <summary>Called after files change under the project: rescan assets, reread settings.</summary>
    /// <param name="paths">The project-relative paths.</param>
    public void AfterFilesChanged(IEnumerable<string> paths)
    {
        Assets.ForgetCache();
        Assets.Rescan();
        if (paths.Contains(Project.FileRelative))
        {
            Project.Reload();
        }
    }

    /// <summary>Drop a selection that no longer exists.</summary>
    public void FixSelection()
    {
        if (Selected is Guid g && !Scene.Contains(g))
        {
            Selected = null;
        }

        if (SelectedAsset is string a && !File.Exists(Project.Full(a)))
        {
            SelectedAsset = null;
        }
    }

    /// <summary>
    /// Watch the project folder, so edits Claude (or anyone) makes to files outside the editor show up: assets are
    /// rescanned, and the open scene reloads when its file changes and it has no unsaved edits.
    /// </summary>
    public void Watch()
    {
        watcher = new FileSystemWatcher(Project.Root) { IncludeSubdirectories = true, EnableRaisingEvents = true };
        void Changed(object? s, FileSystemEventArgs e)
        {
            if (Interlocked.Exchange(ref watchPending, 1) == 0)
            {
                _ = Task.Delay(250).ContinueWith(_ => Dispatcher.Post(OnDiskChanged), TaskScheduler.Default);
            }
        }

        watcher.Changed += Changed;
        watcher.Created += Changed;
        watcher.Deleted += Changed;
        watcher.Renamed += Changed;
    }

    private void OnDiskChanged()
    {
        Volatile.Write(ref watchPending, 0);
        Assets.ForgetCache();
        Assets.Rescan();
        Project.Reload();
        if (Scene.Path is string p && File.Exists(Project.Full(p)))
        {
            string disk = File.ReadAllText(Project.Full(p));
            if (disk != Scene.Text && !Scene.Dirty)
            {
                try
                {
                    Scene.Doc = KotoFiles.ReadScene(disk);
                    Scene.MarkSaved();
                    Bus.ClearHistory();
                    Log.Info("editor", $"{p} changed on disk; reloaded");
                }
                catch (Exception e) when (e is FormatException or JsonException)
                {
                    Log.Warn("editor", $"{p} changed on disk but does not read: {e.Message}");
                }
            }
        }

        if (!Scene.TryRebuild())
        {
            Log.Error("editor", $"the scene does not load: {Scene.LoadError}");
        }

        FixSelection();

        AfterScriptsSaved();
    }

    /// <summary>
    /// After a script is saved: recompile now, so errors show at once; while playing, the new code swaps in between
    /// ticks. Does nothing when no script changed.
    /// </summary>
    public void AfterScriptsSaved()
    {
        if (Scripts.Stale)
        {
            _ = ReloadScripts();
        }
    }

    private void Opened(string what)
    {
        Bus.ClearHistory();
        Selected = null;
        Preview.Clear();
        Log.Info("editor", what);
        SceneOpened?.Invoke();
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Net.Stop();
        watcher?.Dispose();
    }
}
