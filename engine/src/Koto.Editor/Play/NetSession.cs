using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Koto.Core.Scenes;
using Koto.Editor.Model;
using Koto.Editor.Scripts;
using Koto.Net.Prediction;
using Koto.Net.Relay;
using Koto.Net.Session;
using Koto.Net.Transport;
using Koto.NetPlay;
using Koto.NetPlay.Sandbox;
using Koto.NetTest;
using Koto.Runtime.Input;
using Koto.Sim;

namespace Koto.Editor.Play;

/// <summary>What a net session starts with.</summary>
public sealed record NetStartOptions
{
    /// <summary>People, the host (this editor) included.</summary>
    public int People { get; init; } = 2;

    /// <summary>AI players the host runs.</summary>
    public int Ai { get; init; }

    /// <summary>The .kbot the AI players play (null: wander).</summary>
    public string? AiBot { get; init; }

    /// <summary>Extra local copies to test with on this PC (0 to 3).</summary>
    public int Copies { get; init; }

    /// <summary>Background copies' frame rate (0: they draw nothing).</summary>
    public double BackgroundFps { get; init; } = 30;

    /// <summary>A relay (host:port) to host through, for people joining over the internet (null: none).</summary>
    public string? Relay { get; init; }

    /// <summary>A UDP port to host on directly, for the LAN (0: none).</summary>
    public int Port { get; init; }

    /// <summary>A .knettest plan: its roster fills the host page, and logs are written.</summary>
    public string? Plan { get; init; }

    /// <summary>Write the M7 logs even without a plan.</summary>
    public bool Logs { get; init; }

    /// <summary>Who started it: editor or mcp.</summary>
    public string StartedBy { get; init; } = "editor";

    /// <summary>
    /// What to host: null or "auto" for the open scene's own game (when the scripts name a multiplayer kit and the scene
    /// has its component), "sandbox" for the engine's test vessels.
    /// </summary>
    public string? Game { get; init; }
}

/// <summary>
/// Multiplayer from the editor: the editor hosts a listen server (the Cosmic Shore way) with its own player, the host
/// page's AI players and up to three extra local copies, and, given a relay, people join over the internet by room
/// code. It hosts the open scene's own game when the scripts name a multiplayer kit (<see cref="KotoNetGameAttribute"/>)
/// and the scene has the component it plays, else the engine's sandbox. Ticks run at 120 Hz from <see cref="Advance"/>;
/// with a plan or logs on, every participant writes its M7 log to a run folder that the judge reads.
/// </summary>
public sealed class NetSession(EditorSession editor)
{
    private readonly SimClock _clock = new();
    private readonly Dictionary<int, INetView?> _views = [];
    private ScriptLoad? _load;
    private INetGameKit? _kit;
    private InputSampler? _sampler;
    private NetStartOptions _options = new();
    private HostSettings? _settings;
    private RelayTransport? _relay;
    private UdpTransport? _udp;
    private double _now;
    private int _restarts;

    /// <summary>The running match, or null.</summary>
    public NetMatch? Match { get; private set; }

    /// <summary>Whether a session is running.</summary>
    public bool Active => Match is not null;

    /// <summary>The run folder logs go to (null: no logs).</summary>
    public string? RunFolder { get; private set; }

    /// <summary>The plan file, when one is running.</summary>
    public string? PlanPath { get; private set; }

    /// <summary>The room code people join with, once the relay has opened the room.</summary>
    public string? RoomCode => _relay?.State == Koto.Net.Relay.RelayState.Open ? _relay.Code : null;

    /// <summary>The relay link's state, when hosting through a relay.</summary>
    public RelayState? RelayLink => _relay?.State;

    /// <summary>The UDP address people on the LAN join, when hosting on a port.</summary>
    public IPEndPoint? Bound => _udp?.Bound;

    /// <summary>The person's pad for the copy with focus (the Network panel sets it from the keyboard). The game's own
    /// kit reads the project's input map first, when it has a pad of its own.</summary>
    public Func<uint, ClientSession, PlayerInput>? Pad { get; set; }

    /// <summary>The game being hosted: its scene component's name, or "sandbox".</summary>
    public string Game { get; private set; } = "sandbox";

    /// <summary>The person's actions on the last tick, from the project's input map (keys while the Game panel has focus, and the pad).</summary>
    public InputState LastInput { get; private set; } = InputState.None;

    /// <summary>How far real time is into the next tick, 0 to 1: views draw that far ahead.</summary>
    public double Alpha => Active ? _clock.Alpha : 0;

    /// <summary>What a copy's player sees, when the hosted game draws one (null: the Network panel's map is all).</summary>
    /// <param name="copy">The copy.</param>
    public INetView? ViewOf(PlayCopy copy)
    {
        if (!_views.TryGetValue(copy.Index, out INetView? v))
        {
            v = _kit?.CreateView(copy);
            _views[copy.Index] = v;
        }

        return v;
    }

    /// <summary>Start hosting.</summary>
    /// <param name="o">What to start with.</param>
    public void Start(NetStartOptions o)
    {
        if (Active)
        {
            throw new InvalidOperationException("a net session is already running; stop it first");
        }

        if (o.Copies is < 0 or > NetMatch.MaxExtraCopies)
        {
            throw new ArgumentException($"copies must be 0 to {NetMatch.MaxExtraCopies} (one editor plus three copies on one PC)");
        }

        _options = o;
        PlanPath = o.Plan is null ? null : editor.Project.Full(o.Plan);
        _settings = PlanPath is null ? HostSettings.With(System.Math.Max(1, o.People), o.Ai, Bot(o.AiBot)) : FromPlan(PlanPath);
        RunFolder = PlanPath is not null || o.Logs
            ? Path.Combine(editor.Project.Root, "Saved", "NetRuns", DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture))
            : null;
        _restarts = 0;
        _now = 0;
        _kit = PickKit(o.Game);
        _sampler = new InputSampler(InputMap.From(editor.Project.Doc["input"] as JsonObject));
        LastInput = InputState.None;
        Open(resume: false);
        editor.Log.Info("net", $"hosting {Game}: {_settings.PersonSeats} people, {_settings.Seats.Count(s => s.Kind == SeatKind.Ai)} AI, {o.Copies} copies{(RunFolder is null ? "" : ", logs in " + editor.Project.Relative(RunFolder))}");
    }

    /// <summary>The host quits: everyone is told, the match ends, logs close.</summary>
    public void Stop()
    {
        Match?.Dispose();
        Match = null;
        _relay = null;
        _udp = null;
        _views.Clear();
        _kit = null;
        _sampler = null;
        _load?.Dispose();
        _load = null;
        Game = "sandbox";
    }

    /// <summary>The host quits and reopens from its save, as M7's recovery step does; local copies rejoin their seats.</summary>
    public void Restart()
    {
        var m = Match ?? throw new InvalidOperationException("no net session");
        m.ServerLog?.Restart("down", WorldHash(m));
        int copies = m.Copies.Count - 1;
        int focus = m.Focus;
        m.Dispose();
        _views.Clear();
        _restarts++;
        Open(resume: true, copies);
        Match!.ServerLog?.Restart("up", WorldHash(Match));
        if (focus < Match.Copies.Count)
        {
            Match.FocusOn(focus);
        }
    }

    /// <summary>Run the ticks that are due.</summary>
    /// <param name="seconds">Seconds since the last frame.</param>
    public void Advance(double seconds)
    {
        if (Match is not { } m)
        {
            return;
        }

        editor.Play.PollDevices?.Invoke(editor.Play.Raw);
        int n = _clock.Advance(seconds);
        for (int i = 0; i < n; i++)
        {
            Tick(m);
        }
    }

    /// <summary>Run ticks now (bars and Claude, without waiting on real time).</summary>
    /// <param name="ticks">How many.</param>
    public void Step(int ticks)
    {
        var m = Match ?? throw new InvalidOperationException("no net session");
        for (int i = 0; i < ticks; i++)
        {
            Tick(m);
        }
    }

    private void Tick(NetMatch m)
    {
        if (_sampler is { } sampler)
        {
            // like play: each tick reads the held keys and pad, and a press is seen by one tick only
            sampler.Frame(editor.Play.Raw);
            LastInput = sampler.Tick();
        }

        _now += 1.0 / m.Host.Server.Config.TickHz;
        _relay?.Update(_now);
        m.RunTick(_now);
    }

    /// <summary>The session as tools report it.</summary>
    public JsonObject State()
    {
        if (Match is not { } m)
        {
            return new JsonObject { ["active"] = false };
        }

        var s = m.Host.Server;
        var copies = new JsonArray();
        foreach (var c in m.Copies)
        {
            var cs = c.Session;
            var cond = c.Link.Conditions;
            copies.Add(new JsonObject
            {
                ["index"] = c.Index,
                ["name"] = c.Name,
                ["phase"] = cs.Phase.ToString(),
                ["driver"] = c.Driver.ToString(),
                ["focused"] = c.Index == m.Focus,
                ["fps"] = m.Pacer.FpsOf(c.Index),
                ["rttMs"] = System.Math.Round(cs.RoundTrip * 1000, 1),
                ["corrections"] = cs.Predictor.Corrections,
                ["conditions"] = new JsonObject { ["rttMs"] = cond.RoundTripMs, ["jitterMs"] = cond.JitterMs, ["lossPct"] = cond.LossPercent },
            });
        }

        var seats = new JsonArray();
        foreach (var seat in m.Settings.Seats)
        {
            seats.Add(new JsonObject { ["kind"] = seat.Kind.ToString(), ["name"] = seat.Name, ["bot"] = seat.Bot is null ? null : editor.Project.Relative(seat.Bot) });
        }

        var players = new JsonArray();
        foreach (int id in s.PlayerIds)
        {
            players.Add(new JsonObject { ["id"] = id, ["name"] = m.NameOf(id), ["ai"] = id < 0 || s.HeldSeats.Contains(id), ["held"] = s.HeldSeats.Contains(id), ["entity"] = s.EntityOfPlayer(id) });
        }

        return new JsonObject
        {
            ["active"] = true,
            ["game"] = Game,
            ["tick"] = s.Tick,
            ["seats"] = seats,
            ["personSeats"] = s.PersonSeats,
            ["players"] = players,
            ["copies"] = copies,
            ["focus"] = m.Focus,
            ["backgroundFps"] = m.Pacer.BackgroundFps,
            ["relay"] = _options.Relay,
            ["relayState"] = _relay?.State.ToString(),
            ["roomCode"] = RoomCode,
            ["lan"] = _udp?.Bound.ToString(),
            ["restarts"] = _restarts,
            ["runFolder"] = RunFolder is null ? null : editor.Project.Relative(RunFolder),
            ["plan"] = PlanPath is null ? null : editor.Project.Relative(PlanPath),
        };
    }

    /// <summary>Judge the run's logs against its plan, write report.md and verdict.json beside them.</summary>
    /// <param name="plan">The plan (null: the running plan).</param>
    /// <param name="run">The run folder (null: this session's).</param>
    public Verdict Judge(string? plan, string? run)
    {
        string planPath = plan is null ? PlanPath ?? throw new InvalidOperationException("no plan: pass one") : editor.Project.Full(plan);
        string runPath = run is null ? RunFolder ?? throw new InvalidOperationException("no run folder: pass one") : editor.Project.Full(run);
        var v = Koto.NetTest.Judge.Decide(TestPlan.Read(File.ReadAllText(planPath)), NetRun.Load(runPath));
        File.WriteAllText(Path.Combine(runPath, "report.md"), Report.Markdown(v, Path.GetFileName(runPath.TrimEnd(Path.DirectorySeparatorChar))));
        File.WriteAllText(Path.Combine(runPath, "verdict.json"), Report.Json(v));
        return v;
    }

    private void Open(bool resume, int? copies = null)
    {
        IDatagramTransport? outside = null;
        if (_options.Relay is { } relayAt)
        {
            var sock = new UdpTransport(new IPEndPoint(IPAddress.Any, 0));
            _relay = RelayTransport.Host(sock, sock.AddressOf(IPEndPoint.Parse(relayAt)), (ulong)Environment.TickCount64);
            outside = _relay;
        }
        else if (_options.Port > 0)
        {
            _udp = new UdpTransport(new IPEndPoint(IPAddress.Any, _options.Port));
            outside = _udp;
        }

        string? store = RunFolder is null ? null : Path.Combine(RunFolder, "save");
        string? plan = PlanPath is null ? null : TestPlan.Read(File.ReadAllText(PlanPath)).Name;
        Match = new NetMatch(_kit ?? new SandboxKit(), _settings!, outside, RunFolder, _options.StartedBy, plan, "KotoEditor", store, _restarts == 0 ? "server" : $"server-{_restarts + 1}", resume);
        Match.Pacer.BackgroundFps = _options.BackgroundFps;
        INetGameKit kit = _kit ?? new SandboxKit();
        Match.Pad = (tick, client) => kit.Pad(LastInput, tick, client) ?? Pad?.Invoke(tick, client) ?? new PlayerInput(tick, 0, 0, 0, 0, 0, (long)System.Math.Round(client.ViewTick * 256));
        for (int i = 0; i < (copies ?? _options.Copies); i++)
        {
            Match.AddCopy();
        }
    }

    private string? Bot(string? path) => path is null ? null : editor.Project.Full(path);

    /// <summary>The scene's own game when the scripts name a kit and the scene has its component, else the sandbox.</summary>
    private INetGameKit PickKit(string? game)
    {
        Game = "sandbox";
        if (game is "sandbox" || editor.Scripts.Project is null)
        {
            return new SandboxKit();
        }

        editor.Scripts.EnsureCompiled();
        _load = editor.Scripts.Load();
        if (_load.NetGame is { } g)
        {
            foreach (EntityDef e in editor.Scene.Doc.Entities)
            {
                if (e.Active && e.Components[g.Component] is JsonObject c)
                {
                    Game = g.Component;
                    return Activator.CreateInstance(g.Kit, (JsonObject)c.DeepClone()) as INetGameKit
                        ?? throw new InvalidOperationException($"{g.Kit.FullName} is not an INetGameKit");
                }
            }
        }

        _load.Dispose();
        _load = null;
        if (game is not (null or "auto"))
        {
            throw new InvalidOperationException($"game '{game}': use auto (the open scene's own game) or sandbox");
        }

        return new SandboxKit();
    }

    private static string WorldHash(NetMatch m)
    {
        ulong h = 1469598103934665603UL;
        if (m.ServerLand is { } land)
        {
            foreach (var k in land.Chunks)
            {
                h = (h ^ land.Hash(k)) * 1099511628211UL;
            }
        }

        return h.ToString("x16", CultureInfo.InvariantCulture);
    }

    private static HostSettings FromPlan(string planPath)
    {
        var plan = TestPlan.Read(File.ReadAllText(planPath));
        string dir = Path.GetDirectoryName(planPath)!;
        string host = plan.Server.Host ?? plan.Participants.FirstOrDefault(p => p.Link == "local" && p.App != "AI")?.Id ?? "host";
        var seats = new List<Seat> { new(SeatKind.Person, host) };
        foreach (var p in plan.Participants.Where(p => p.Id != host))
        {
            seats.Add(p.App == "AI"
                ? new Seat(SeatKind.Ai, p.Id, p.Bot is null ? null : Path.GetFullPath(Path.Combine(dir, p.Bot)))
                : new Seat(SeatKind.Person, p.Id));
        }

        return new HostSettings { Seats = seats };
    }
}
