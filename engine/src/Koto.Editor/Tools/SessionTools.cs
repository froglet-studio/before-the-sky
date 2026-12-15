using Koto.Editor.Model;

namespace Koto.Editor.Tools;

public static partial class EditorTools
{
    private static void SessionTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Add("session.list", "Every session open in the editor: its number, scene, whether it has unsaved changes, plays or hosts a multiplayer test, and its MCP endpoint. Each session is its own piece of work with its own scene, Claude and history.",
            S.None, ToolKind.Query, _ => new ToolOutput(Sessions(ed).State()));
        t.Add("session.open", "Open a new session beside this one, on a scene (or a new empty scene), with its own Claude, history and play, and give it focus. A scene is open in one session at a time.",
            S.Obj([], ("scene", S.Str("The scene, project relative (default: a new empty scene)"))), ToolKind.Action, a =>
            {
                EditorWorkspace w = Sessions(ed);
                w.Open(a.OptStr("scene"));
                return new ToolOutput(w.State());
            });
        t.Add("session.focus", "Show a session in the window and give it the keyboard and pad. Every session keeps running either way.",
            S.Obj(["session"], ("session", S.Int("Its number, from session.list"))), ToolKind.Action, a =>
            {
                EditorWorkspace w = Sessions(ed);
                w.Focus(Session(w, a.Int("session", 0)));
                return new ToolOutput(w.State());
            });
        t.Add("session.close", "Close another session: its Claude, play and multiplayer test stop. Refuses unsaved changes unless discard; a session cannot close itself, and the last one stays.",
            S.Obj(["session"], ("session", S.Int("Its number, from session.list")), ("discard", S.Bool("Close even with unsaved changes (they are lost)"))), ToolKind.Action, a =>
            {
                EditorWorkspace w = Sessions(ed);
                WorkSession s = Session(w, a.Int("session", 0));
                if (s.Editor == ed)
                {
                    throw new InvalidOperationException("a session cannot close itself: close it from another session, or from the Sessions panel");
                }

                w.Close(s, a.Bool("discard", false));
                return new ToolOutput(w.State());
            });
    }

    private static EditorWorkspace Sessions(EditorSession ed) =>
        ed.Workspace ?? throw new InvalidOperationException("this editor runs alone, with no sessions beside it");

    private static WorkSession Session(EditorWorkspace w, int number) =>
        w.Find(number) ?? throw new KeyNotFoundException($"no session {number}; session.list shows them");
}
