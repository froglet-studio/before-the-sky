using System.Text.Json.Nodes;
using Koto.Editor.Mcp;
using Koto.Editor.Ui;

namespace Koto.Editor.Model;

/// <summary>
/// One session of work in the editor: its own scene, undo history, play, multiplayer test, Claude and MCP endpoint.
/// Sessions run side by side; only the focused one is drawn and gets the keyboard and pad.
/// </summary>
public sealed class WorkSession : IDisposable
{
    private readonly bool owns;

    internal WorkSession(int number, EditorSession editor, bool owns)
    {
        Number = number;
        Editor = editor;
        this.owns = owns;
    }

    /// <summary>Its number, from 1, kept for its life (closing one does not renumber the rest).</summary>
    public int Number { get; }

    /// <summary>The session's editor: scene, tools, play.</summary>
    public EditorSession Editor { get; }

    /// <summary>Its MCP server (its own port), when the editor serves MCP.</summary>
    public McpHost? Mcp { get; set; }

    /// <summary>Its Claude, when the window has one.</summary>
    public ClaudePanel? Claude { get; set; }

    /// <summary>A name to show: the number and the scene.</summary>
    public string Title => $"{Number}. {Editor.Scene.Name}{(Editor.Scene.Dirty ? " *" : "")}";

    /// <summary>The session as tools describe it.</summary>
    /// <param name="focused">Whether it has focus.</param>
    public JsonObject Json(bool focused) => new()
    {
        ["session"] = Number,
        ["scene"] = Editor.Scene.Path,
        ["name"] = Editor.Scene.Name,
        ["dirty"] = Editor.Scene.Dirty,
        ["focused"] = focused,
        ["playing"] = Editor.Play.Active,
        ["together"] = Editor.Net.Active ? Editor.Net.Game : null,
        ["mcp"] = Mcp?.Endpoint?.ToString(),
        ["claude"] = Claude?.Session is not null,
    };

    /// <summary>Stop its Claude, MCP server, play and match; its editor too when the workspace opened it.</summary>
    public void Dispose()
    {
        Claude?.Dispose();
        Mcp?.DisposeAsync().AsTask().GetAwaiter().GetResult();
        if (Editor.Play.Active)
        {
            Editor.Play.Stop();
        }

        Editor.Net.Stop();
        if (owns)
        {
            Editor.Dispose();
        }
    }
}

/// <summary>
/// The editor's sessions: several pieces of work at once on one project, each on its own scene with its own Claude,
/// history, play and multiplayer test, all running every frame. A scene is open in one session at a time, so two
/// sessions never save over each other. The first session is the one the editor opened with.
/// </summary>
public sealed class EditorWorkspace : IDisposable
{
    /// <summary>The most sessions at once.</summary>
    public const int MaxSessions = 8;

    private readonly List<WorkSession> sessions = [];
    private readonly List<WorkSession> closing = [];
    private Action<WorkSession>? attach;
    private int next = 1;
    private int focus;

    /// <summary>A workspace whose first session is an editor already open.</summary>
    /// <param name="first">The editor (its owner disposes it).</param>
    public EditorWorkspace(EditorSession first) => Add(first, owns: false);

    /// <summary>The sessions, in the order they opened.</summary>
    public IReadOnlyList<WorkSession> Sessions => sessions;

    /// <summary>The session that is drawn and has the keyboard and pad.</summary>
    public WorkSession Focused => sessions[focus];

    /// <summary>The pad poller for play (the window sets it); only the focused session reads the pad.</summary>
    public Action<Koto.Runtime.Input.RawInput>? PollPad
    {
        get;
        set
        {
            field = value;
            Repad();
        }
    }

    /// <summary>
    /// Run for each session (the ones open now, and each one opened later): the window gives it an MCP server and
    /// a Claude. Bars leave it unset.
    /// </summary>
    public Action<WorkSession>? Attach
    {
        get => attach;
        set
        {
            attach = value;
            foreach (WorkSession s in sessions)
            {
                value?.Invoke(s);
            }
        }
    }

    /// <summary>Show the panels a developer edits by hand (hierarchy, inspector, files, history, play, network).</summary>
    public bool DeveloperOptions { get; set; }

    /// <summary>A session opened, closed or took focus.</summary>
    public event Action? Changed;

    /// <summary>Open a new session on a scene (or a new empty scene), and give it focus.</summary>
    /// <param name="scene">The scene, project relative; null for a new empty one.</param>
    /// <returns>The session.</returns>
    public WorkSession Open(string? scene)
    {
        if (sessions.Count >= MaxSessions)
        {
            throw new InvalidOperationException($"at most {MaxSessions} sessions at once: close one first");
        }

        if (scene is not null && Holder(scene, null) is WorkSession taken)
        {
            throw new InvalidOperationException($"{scene} is open in session {taken.Number}: work on it there (session.focus), or close that session first");
        }

        EditorSession first = sessions[0].Editor;
        var ed = new EditorSession(Project.Open(first.Project.File), new EditorLog { Echo = first.Log.Echo });
        try
        {
            if (scene is not null)
            {
                ed.OpenScene(scene);
            }
            else
            {
                ed.NewScene();
            }
        }
        catch
        {
            ed.Dispose();
            throw;
        }

        ed.Dispatcher.TakeOwnership();
        ed.Watch();
        WorkSession s = Add(ed, owns: true);
        attach?.Invoke(s);
        focus = sessions.Count - 1;
        Repad();
        Changed?.Invoke();
        return s;
    }

    /// <summary>Close a session: its Claude, play and match stop. The last session stays.</summary>
    /// <param name="s">The session.</param>
    /// <param name="discard">Close even with unsaved changes (they are lost).</param>
    public void Close(WorkSession s, bool discard = false)
    {
        if (sessions.Count == 1)
        {
            throw new InvalidOperationException("the last session stays open");
        }

        if (s.Editor.Scene.Dirty && !discard)
        {
            throw new InvalidOperationException($"session {s.Number} has unsaved changes to {s.Editor.Scene.Name}: save it first, or close with discard");
        }

        int i = sessions.IndexOf(s);
        if (i < 0)
        {
            return;
        }

        WorkSession had = Focused;
        sessions.RemoveAt(i);
        s.Dispose();
        focus = had == s ? System.Math.Min(i, sessions.Count - 1) : sessions.IndexOf(had);
        Repad();
        Changed?.Invoke();
    }

    /// <summary>Close a session at the start of the next frame (from its own UI, which is drawing it now).</summary>
    /// <param name="s">The session.</param>
    public void CloseLater(WorkSession s)
    {
        if (!closing.Contains(s))
        {
            closing.Add(s);
        }
    }

    /// <summary>Give a session focus: it is drawn, and gets the keyboard and pad.</summary>
    /// <param name="s">The session.</param>
    public void Focus(WorkSession s)
    {
        int i = sessions.IndexOf(s);
        if (i < 0 || i == focus)
        {
            return;
        }

        focus = i;
        Repad();
        Changed?.Invoke();
    }

    /// <summary>The session with this number, or null.</summary>
    /// <param name="number">Its number.</param>
    public WorkSession? Find(int number) => sessions.Find(s => s.Number == number);

    /// <summary>The session an editor belongs to, or null.</summary>
    /// <param name="ed">The editor.</param>
    public WorkSession? Of(EditorSession ed) => sessions.Find(s => s.Editor == ed);

    /// <summary>The session (other than <paramref name="asking"/>) that has a scene open, or null.</summary>
    /// <param name="scene">Project relative.</param>
    /// <param name="asking">The editor asking, or null.</param>
    public WorkSession? Holder(string scene, EditorSession? asking)
    {
        string p = scene.Replace('\\', '/');
        return sessions.Find(s => s.Editor != asking && string.Equals(s.Editor.Scene.Path, p, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>One frame for every session: its queued tool calls, its play and its match.</summary>
    /// <param name="dt">Real seconds since the last frame.</param>
    /// <returns>How many queued tool calls ran.</returns>
    public int Pump(double dt)
    {
        int ran = 0;
        foreach (WorkSession s in closing)
        {
            if (sessions.Count > 1 && sessions.Contains(s))
            {
                Close(s, discard: true);
            }
        }

        closing.Clear();
        foreach (WorkSession s in sessions.ToList())
        {
            if (!sessions.Contains(s))
            {
                continue; // closed by a tool call another session just ran
            }

            ran += s.Editor.Dispatcher.Pump();
            s.Editor.Play.Advance(dt);
            s.Editor.Net.Advance(dt);
        }

        return ran;
    }

    /// <summary>Every session, as tools describe them.</summary>
    public JsonObject State() => new()
    {
        ["focused"] = Focused.Number,
        ["sessions"] = new JsonArray([.. sessions.Select(s => (JsonNode)s.Json(s == Focused))]),
    };

    /// <summary>Close every session the workspace opened.</summary>
    public void Dispose()
    {
        foreach (WorkSession s in sessions)
        {
            s.Dispose();
        }

        sessions.Clear();
    }

    private WorkSession Add(EditorSession ed, bool owns)
    {
        var s = new WorkSession(next++, ed, owns);
        ed.Workspace = this;
        sessions.Add(s);
        return s;
    }

    private void Repad()
    {
        for (int i = 0; i < sessions.Count; i++)
        {
            sessions[i].Editor.Play.PollDevices = i == focus ? PollPad : null;
        }
    }
}
