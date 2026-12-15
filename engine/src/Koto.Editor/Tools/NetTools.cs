using System.Text.Json.Nodes;
using Koto.Editor.Model;
using Koto.Editor.Play;
using Koto.NetTest;

namespace Koto.Editor.Tools;

public static partial class EditorTools
{
    private static void NetTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Add("net.session_start", "Host a multiplayer session from the editor (a listen server, the Cosmic Shore way): the editor's own player, the host page's AI players, up to 3 extra local copies, and people over the internet through a relay by room code. It hosts the open scene's own game when the scripts name a multiplayer kit and the scene has its component (Overland in the overland scene), else the sandbox. With a .knettest plan its roster fills the seats and every participant writes its M7 log.",
            S.Obj([], ("people", S.Int("People, the host included (default 2)")), ("ai", S.Int("AI players the host runs (default 0)")),
                ("ai_bot", S.Str("The .kbot the AI players play, project-relative (default: wander)")), ("copies", S.Int("Extra local copies on this PC, 0 to 3 (default 0)")),
                ("background_fps", S.Num("Frame rate of copies without focus; 0 draws nothing (default 30)")), ("relay", S.Str("Relay host:port to host through (people join with the room code)")),
                ("port", S.Int("UDP port to host on directly, for the LAN")), ("plan", S.Str("A .knettest plan, project-relative")), ("logs", S.Bool("Write the M7 logs without a plan")),
                ("ticks", S.Int("Run this many ticks at once before answering (default 0)")), ("game", S.Str("auto (default: the open scene's own game) or sandbox"))), ToolKind.Action, a =>
            {
                ed.Net.Start(new NetStartOptions
                {
                    People = a.Int("people", 2),
                    Ai = a.Int("ai", 0),
                    AiBot = a.OptStr("ai_bot"),
                    Copies = a.Int("copies", 0),
                    BackgroundFps = a.Num("background_fps", 30),
                    Relay = a.OptStr("relay"),
                    Port = a.Int("port", 0),
                    Plan = a.OptStr("plan"),
                    Logs = a.Bool("logs", false),
                    StartedBy = "mcp",
                    Game = a.OptStr("game"),
                });
                StepNet(ed, a.Int("ticks", 0));
                return new ToolOutput(ed.Net.State());
            });
        t.Add("play.clients", "Test multiplayer alone: host the open scene's game (or the sandbox) with the editor's player plus up to 3 local copies that bots (or the game's own autopilot) drive, and AI players if asked. The focused copy draws at 60 fps in the Game panel, the rest at background_fps (0: no drawing); net.focus moves the person's pad and the frame rate.",
            S.Obj(["copies"], ("copies", S.Int("Extra copies, 0 to 3")), ("ai", S.Int("AI players too (default 0)")), ("background_fps", S.Num("Frame rate of copies without focus (default 30)")), ("bot", S.Str("The .kbot the copies' bots play (default: the game's autopilot, or wander)")),
                ("game", S.Str("auto (default: the open scene's own game) or sandbox"))),
            ToolKind.Action, a =>
            {
                int copies = a.Int("copies", 1);
                ed.Net.Start(new NetStartOptions { People = 1 + copies, Ai = a.Int("ai", 0), Copies = copies, BackgroundFps = a.Num("background_fps", 30), StartedBy = "mcp", Game = a.OptStr("game") });
                if (a.OptStr("bot") is string bot)
                {
                    ed.Net.Match!.CopyBot = ed.Project.Full(bot);
                }

                return new ToolOutput(ed.Net.State());
            });
        t.Add("net.session_stop", "The host quits: everyone is told goodbye, the match ends and the logs close.",
            S.None, ToolKind.Action, _ =>
            {
                ed.Net.Stop();
                return new ToolOutput(ed.Net.State());
            });
        t.Add("net.state", "The session: seats, players (AI and held seats marked), local copies with phase, driver, frame rate, round trip and corrections, the room code, and the run folder.",
            S.None, ToolKind.Query, _ => new ToolOutput(ed.Net.State()));
        t.Add("net.step", "Run session ticks now (120 a second), without waiting on real time.",
            S.Obj(["ticks"], ("ticks", S.Int("How many, at most 432000 (an hour)"))), ToolKind.Action, a =>
            {
                StepNet(ed, a.Int("ticks", 1));
                return new ToolOutput(ed.Net.State());
            });
        t.Add("net.focus", "Give the person a different local copy: it gets the pad and 60 fps, the one left behind gets a bot and the background rate.",
            S.Obj(["copy"], ("copy", S.Int("The copy, 0 for the editor's own player"))), ToolKind.Action, a =>
            {
                NetNeed(ed).FocusOn(a.Int("copy", 0));
                return new ToolOutput(ed.Net.State());
            });
        t.Add("net.client_spawn", "Add local copies that bots drive with a .kbot script (at most 3 copies in all).",
            S.Obj(["bot"], ("bot", S.Str("The .kbot, project-relative")), ("count", S.Int("How many (default 1)"))), ToolKind.Action, a =>
            {
                var m = NetNeed(ed);
                string bot = ed.Project.Full(a.Str("bot"));
                for (int i = 0; i < a.Int("count", 1); i++)
                {
                    m.AddCopy("Game", bot);
                }

                return new ToolOutput(ed.Net.State());
            });
        t.Add("net.ai_add", "Fill a seat with an AI player the host runs (synced to everyone like any character).",
            S.Obj([], ("name", S.Str("Its seat name (default aiN)")), ("bot", S.Str("The .kbot it plays, project-relative (default: wander)"))), ToolKind.Action, a =>
            {
                var m = NetNeed(ed);
                int id = m.AddAi(a.OptStr("name") ?? $"ai{m.AiPlayers.Count + 1}", a.OptStr("bot") is string b ? ed.Project.Full(b) : null);
                return new ToolOutput(new JsonObject { ["id"] = id, ["state"] = ed.Net.State() });
            });
        t.Add("net.ai_remove", "Take an AI player out (its seat closes).",
            S.Obj(["id"], ("id", S.Int("Its player id (negative)"))), ToolKind.Action, a =>
            {
                bool ok = NetNeed(ed).RemoveAi(a.Int("id", 0));
                return new ToolOutput(new JsonObject { ["removed"] = ok, ["state"] = ed.Net.State() });
            });
        t.Add("net.conditions", "Put latency, jitter and loss on a local copy's link (both ways), to test as if it were across the internet.",
            S.Obj(["copy"], ("copy", S.Int("The copy")), ("rtt_ms", S.Num("Round trip, ms")), ("jitter_ms", S.Num("Extra one-way delay up to this, ms")), ("loss_pct", S.Num("Packet loss each way, percent"))),
            ToolKind.Action, a =>
            {
                var m = NetNeed(ed);
                int copy = a.Int("copy", 0);
                if (copy < 0 || copy >= m.Copies.Count)
                {
                    throw new ToolException($"net.conditions: there are {m.Copies.Count} copies");
                }

                m.Copies[copy].Link.Conditions = new Koto.Net.Transport.LinkConditions(a.Num("rtt_ms", 0), a.Num("jitter_ms", 0), a.Num("loss_pct", 0));
                return new ToolOutput(ed.Net.State());
            });
        t.Add("net.server_restart", "The host quits and reopens from its save (M7's recovery step). The land comes back from the world store; local copies rejoin their seats.",
            S.None, ToolKind.Action, _ =>
            {
                NetNeed(ed);
                ed.Net.Restart();
                return new ToolOutput(ed.Net.State());
            });
        t.Add("net.logs_collect", "Gather the run's .knetlog files into one folder (the run folder by default, where they are written) and list them.",
            S.Obj([], ("to", S.Str("Copy them here too, project-relative"))), ToolKind.Action, a =>
            {
                string run = ed.Net.RunFolder ?? throw new ToolException("net.logs_collect: no run folder (start with a plan or logs: true)");
                var files = Directory.GetFiles(run, "*" + NetLog.Extension).Order().ToList();
                if (a.OptStr("to") is string to)
                {
                    string dest = ed.Project.Full(to);
                    Directory.CreateDirectory(dest);
                    foreach (string f in files)
                    {
                        File.Copy(f, Path.Combine(dest, Path.GetFileName(f)), overwrite: true);
                    }

                    run = dest;
                }

                return new ToolOutput(new JsonObject { ["folder"] = ed.Project.Relative(run), ["files"] = new JsonArray([.. files.Select(f => (JsonNode)Path.GetFileName(f))]) });
            });
        t.Add("nettest.judge", "Judge a run's logs against a .knettest plan: the eight M7 criteria, each pass, fail or no evidence, with findings. Writes report.md and verdict.json into the run folder.",
            S.Obj([], ("plan", S.Str("The plan, project-relative (default: the running one)")), ("run", S.Str("The run folder, project-relative (default: this session's)"))), ToolKind.Action, a =>
            {
                Verdict v = ed.Net.Judge(a.OptStr("plan"), a.OptStr("run"));
                return new ToolOutput(JsonNode.Parse(Report.Json(v)));
            });
    }

    private static Koto.NetPlay.NetMatch NetNeed(EditorSession ed) =>
        ed.Net.Match ?? throw new ToolException("no net session; start one with net.session_start or play.clients");

    private static void StepNet(EditorSession ed, int ticks)
    {
        if (ticks > 0)
        {
            ed.Net.Step(System.Math.Min(ticks, 432_000));
        }
    }
}
