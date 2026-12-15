using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Replication;
using Koto.Net.Session;
using Koto.Net.Transport;
using Koto.NetTest;
using Koto.NetTest.Bots;

namespace Koto.NetPlay;

/// <summary>Who drives a local copy right now.</summary>
public enum Driver
{
    /// <summary>The person, through the pad.</summary>
    Person,

    /// <summary>A bot playing a .kbot script.</summary>
    Bot,
}

/// <summary>
/// One copy of the game on the host's PC: the host's own player (copy 0) or one of up to three extra copies for testing
/// alone. Each is a full client with its own land and prediction, joined to the host over an in-process port.
/// </summary>
public sealed class PlayCopy
{
    internal PlayCopy(int index, string name, ClientSession session, IChunkWorld? land, NetMatch.Switch driver, ClientLog? log, ConditionedTransport link)
    {
        Link = link;
        Index = index;
        Name = name;
        Session = session;
        Land = land;
        Switch = driver;
        Log = log;
    }

    /// <summary>0 for the host's own player, then 1 to 3.</summary>
    public int Index { get; }

    /// <summary>Its name in logs.</summary>
    public string Name { get; }

    /// <summary>Its client session.</summary>
    public ClientSession Session { get; }

    /// <summary>Its land.</summary>
    public IChunkWorld? Land { get; }

    /// <summary>Its game (the kit's client half), whoever drives it.</summary>
    public IClientGame Game => Switch.Game;

    /// <summary>Who drives it now.</summary>
    public Driver Driver => Switch.Driver;

    /// <summary>Its log, when the match writes logs.</summary>
    public ClientLog? Log { get; }

    /// <summary>Its link to the host: set <see cref="ConditionedTransport.Conditions"/> to add latency, jitter and loss.</summary>
    public ConditionedTransport Link { get; }

    internal NetMatch.Switch Switch { get; }
}

/// <summary>
/// A hosted match: the host page's seats made real. The host's game runs the server (a listen server; outside players
/// come through the relay) with its own player as copy 0, the AI seats as host-owned AI players, and up to three
/// extra local copies for testing on one PC. One copy has focus: the person drives it at full frame rate while bots
/// drive the others, which draw less (<see cref="Pacer"/>). Switching focus hands the person's pad over and puts a
/// bot on the copy left behind. With a log folder, every participant writes its M7 net test log there.
/// </summary>
public sealed class NetMatch : IDisposable
{
    /// <summary>The most extra copies beside the host's own player (one editor plus three copies on one PC).</summary>
    public const int MaxExtraCopies = 3;

    private readonly INetGameKit _kit;
    private readonly HostSettings _settings;
    private readonly string? _logDir;
    private readonly List<PlayCopy> _copies = [];
    private const ulong CopyKey = 0x10CA1000UL;
    private readonly Dictionary<int, string> _aiNames = [];
    private readonly Dictionary<int, string> _personNames = [];
    private readonly Dictionary<int, IAiPilot> _ai = [];
    private readonly Dictionary<int, long> _shotIds = [];
    private readonly ServerLog? _serverLog;
    private readonly IServerGame _game;
    private readonly WorldStore? _store;
    private readonly bool _resume;
    private double _now;
    private uint _seed = 1;
    private string? _joiningAi;

    /// <summary>Start hosting.</summary>
    /// <param name="kit">The game.</param>
    /// <param name="settings">The host page.</param>
    /// <param name="outside">How outside players reach the host (a relay host link, UDP), or null for this PC only.</param>
    /// <param name="logDir">Where to write the M7 logs (null: none).</param>
    /// <param name="startedBy">mcp, editor or cli, for the server's hello line.</param>
    /// <param name="plan">The test plan's name, if one is running.</param>
    /// <param name="app">The host's app: KotoEditor or Game.</param>
    /// <param name="storeDir">The host's save folder for the land (null: not kept; a restart starts fresh).</param>
    /// <param name="serverLogName">The server log's name (server, or server-2 after a restart).</param>
    /// <param name="resume">The host reopened after a restart: copies' logs go on in their files.</param>
    public NetMatch(INetGameKit kit, HostSettings settings, IDatagramTransport? outside = null, string? logDir = null, string startedBy = "editor", string? plan = null, string app = "KotoEditor", string? storeDir = null, string serverLogName = "server", bool resume = false)
    {
        _resume = resume;
        _kit = kit;
        _settings = settings;
        _logDir = logDir;
        var (game, land) = kit.CreateServer();
        _game = game;
        ServerLand = land;
        _store = storeDir is null ? null : new WorldStore(storeDir);
        Host = new ListenHost(outside, game, kit.Config, _store);
        Host.Server.PersonSeats = System.Math.Max(1, settings.PersonSeats);
        if (logDir is not null)
        {
            Directory.CreateDirectory(logDir);
            _serverLog = new ServerLog(Open(serverLogName), Host.Server, land, NameOf, new LogIdentity { App = app, Human = true }, startedBy, plan);
        }

        kit.OnShots(game, OnShot);
        if (settings.HoldDroppedSeats)
        {
            Host.Server.SeatHolder = id => MakeAi(id, NameOf(id), settings.HoldBot);
        }

        foreach (var seat in settings.Seats.Where(s => s.Kind == SeatKind.Ai))
        {
            AddAi(seat.Name, seat.Bot);
        }

        AddCopy(app);
    }

    /// <summary>The listen server.</summary>
    public ListenHost Host { get; }

    /// <summary>The host's land.</summary>
    public IChunkWorld? ServerLand { get; }

    /// <summary>The host's game: the kit's server half.</summary>
    public IServerGame Game => _game;

    /// <summary>The host page.</summary>
    public HostSettings Settings => _settings;

    /// <summary>The local copies: the host's own player first.</summary>
    public IReadOnlyList<PlayCopy> Copies => _copies;

    /// <summary>Frame pacing for the local copies.</summary>
    public FramePacer Pacer { get; } = new();

    /// <summary>The copy with focus.</summary>
    public int Focus => Pacer.Focused;

    /// <summary>The person's pad: the input for a tick of the copy with focus. Null: the person idles.</summary>
    public Func<uint, ClientSession, PlayerInput>? Pad { get; set; }

    /// <summary>The script a bot plays on an unfocused copy (null: wander).</summary>
    public string? CopyBot { get; set; }

    /// <summary>The server's log, when logs are on.</summary>
    public ServerLog? ServerLog => _serverLog;

    /// <summary>AI players by player id, and the seat each fills.</summary>
    public IReadOnlyDictionary<int, string> AiPlayers => _aiNames;

    /// <summary>Add an extra local copy (at most <see cref="MaxExtraCopies"/>). A bot drives it until it has focus.</summary>
    /// <param name="app">Game (a copy) or KotoEditor.</param>
    /// <param name="bot">The .kbot its bot plays (null: <see cref="CopyBot"/>).</param>
    /// <param name="name">Its name in logs (null: copy and its number).</param>
    /// <returns>The copy.</returns>
    public PlayCopy AddCopy(string app = "Game", string? bot = null, string? name = null)
    {
        if (_copies.Count > MaxExtraCopies)
        {
            throw new InvalidOperationException($"at most {MaxExtraCopies} copies besides the host's own player");
        }

        int index = _copies.Count;
        name ??= index == 0 ? _settings.Seats[0].Name : FreePersonSeat() ?? $"copy{index}";
        uint seed = _seed++;
        var (game, land) = _kit.CreateClient(seed);
        ClientLog? log = null;
        var sw = new Switch(game, this, index, name, seed) { Bot = bot };
        ConditionedTransport? cond = null;
        var session = Host.JoinLocal(sw, land, playerKey: CopyKey + (ulong)index, wrap: port => cond = new ConditionedTransport(port, () => _now, seed));
        if (_logDir is not null)
        {
            log = new ClientLog(Open(name, _resume), session, land, new LogIdentity { Participant = name, App = app, Human = index == Focus, Link = "local" }, _kit.Config.TickHz, hello: !_resume);
        }

        sw.Log = log;
        var copy = new PlayCopy(index, name, session, land, sw, log, cond!);
        _copies.Add(copy);
        sw.Driver = index == Focus ? Driver.Person : Driver.Bot;
        return copy;
    }

    /// <summary>Give the person a different copy. The one left behind gets a bot, and the frame rates swap.</summary>
    /// <param name="index">The copy.</param>
    public void FocusOn(int index)
    {
        if (index < 0 || index >= _copies.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), $"there are {_copies.Count} copies");
        }

        int old = Pacer.Focused;
        Pacer.Focused = index;
        Pacer.Reset(old);
        Pacer.Reset(index);
        _copies[old].Switch.Driver = Driver.Bot;
        _copies[index].Switch.Driver = Driver.Person;
    }

    /// <summary>Put an AI player in the game (an AI seat on the host page).</summary>
    /// <param name="name">Its seat name.</param>
    /// <param name="bot">The .kbot it plays (null: wander).</param>
    /// <returns>Its player id.</returns>
    public int AddAi(string name, string? bot = null)
    {
        var ai = MakeAi(0, name, bot);
        _joiningAi = name;
        int id = Host.Server.AddAi(ai);
        _joiningAi = null;
        Wire(id, ai, name);
        return id;
    }

    /// <summary>Take an AI player out (its seat closed or turned over to a person).</summary>
    /// <param name="id">Its player id.</param>
    public bool RemoveAi(int id)
    {
        _ai.Remove(id);
        _aiNames.Remove(id);
        return Host.Server.RemoveAi(id);
    }

    /// <summary>Run one 120 Hz tick: the server, then every local copy, then the logs.</summary>
    /// <param name="now">The host's clock, seconds.</param>
    public void RunTick(double now)
    {
        if (Host.Closed)
        {
            return;
        }

        _now = now;
        Host.Server.RunTick(now);
        _serverLog?.AfterTick();
        foreach (var c in _copies)
        {
            c.Session.RunTick(now);
            c.Log?.AfterTick();
        }
    }

    /// <summary>The host leaves: everyone is told and the match ends; logs are closed.</summary>
    public void Dispose()
    {
        Host.Dispose();
        foreach (var c in _copies)
        {
            c.Session.Dispose();
            c.Log?.Dispose();
        }

        _serverLog?.Dispose();
        _store?.Dispose();
    }

    /// <summary>
    /// A player's name: its seat for an AI, its copy's name for a local copy, and for someone joining from outside the
    /// next person seat on the host page that nobody has taken (then p and its id).
    /// </summary>
    /// <param name="id">The player id.</param>
    public string NameOf(int id)
    {
        if (_aiNames.TryGetValue(id, out var n) || _personNames.TryGetValue(id, out n))
        {
            return n;
        }

        if (id < 0)
        {
            return _joiningAi ?? $"ai{-id}";
        }

        ulong key = Host.Server.KeyOf(id);
        if (key is >= CopyKey and < CopyKey + 4 && (int)(key - CopyKey) < _copies.Count)
        {
            n = _copies[(int)(key - CopyKey)].Name;
        }
        else
        {
            n = FreePersonSeat() ?? $"p{id}";
        }

        _personNames[id] = n;
        return n;
    }

    private string? FreePersonSeat()
    {
        var taken = _personNames.Values.Concat(_copies.Select(c => c.Name)).ToHashSet();
        return _settings.Seats.Skip(1).FirstOrDefault(s => s.Kind == SeatKind.Person && !taken.Contains(s.Name))?.Name;
    }

    private IAiPilot MakeAi(int id, string name, string? bot)
    {
        if (_kit.CreateAi(_game, name, bot) is { } own)
        {
            if (id != 0)
            {
                // a held seat: the game's AI plays under the person's id until they come back
                Wire(id, own, name);
            }

            return own;
        }

        var script = bot is null ? BotScripts.Wander() : BotScripts.Load(bot);
        var ai = new ScriptedAi(new BotBrain(script, (uint)(0xA1 + _ai.Count + (id & 0xFFFF)), _kit.Config.TickHz), _kit.Controls, name, _serverLog);
        if (id != 0)
        {
            // A held seat: the AI plays under the person's id until they come back.
            Wire(id, ai, name);
        }

        return ai;
    }

    private void Wire(int id, IAiPilot ai, string name)
    {
        _ai[id] = ai;
        if (id < 0)
        {
            _aiNames[id] = name;
        }

        if (ai is ScriptedAi scripted)
        {
            scripted.EditSink = e => Host.Server.RequestEdit(id, e);
        }
    }

    private void OnShot(int shooter, uint shotId, uint? hit)
    {
        // The shooter's own id when its input carried one (bots do), else the order the host judged it in.
        long shot = _shotIds[shooter] = shotId > 0 ? shotId : _shotIds.GetValueOrDefault(shooter) + 1;
        _serverLog?.Hit(shot, NameOf(shooter), hit is { } h ? $"target-{h}" : null, hit is not null);
    }

    private NetLogWriter Open(string participant, bool append = false) =>
        new(new StreamWriter(Path.Combine(_logDir!, participant + NetLog.Extension), append));

    /// <summary>A copy's game: prediction from the game, input from the person's pad or a bot.</summary>
    internal sealed class Switch(IClientGame game, NetMatch match, int index, string name, uint seed) : IClientGame
    {
        private ScriptedClient? _bot;

        public IClientGame Game => game;

        public Driver Driver { get; set; }

        public bool Same(EntityState predicted, EntityState server) => game.Same(predicted, server);

        public ClientLog? Log { get; set; }

        public string? Bot { get; init; }

        public EntityState Predict(EntityState state, PlayerInput input) => game.Predict(state, input);

        public void Tick(uint tick, ClientSession client) => game.Tick(tick, client);

        public PlayerInput Sample(uint tick, ClientSession client)
        {
            if (Driver == Driver.Person)
            {
                return match.Pad?.Invoke(tick, client) ?? new PlayerInput(tick, 0, 0, 0, 0, 0, (long)System.Math.Round(client.ViewTick * 256));
            }

            string? script = Bot ?? match.CopyBot;
            if (script is null && game is IClientBot own)
            {
                // no script asked for: the game's own autopilot drives the copy
                return own.Drive(tick, client);
            }

            _bot ??= new ScriptedClient(
                game,
                new BotBrain(script is null ? BotScripts.Wander() : BotScripts.Load(script), seed * 7919u + (uint)index, match._kit.Config.TickHz),
                match._kit.Controls,
                name,
                Log);
            return _bot.Sample(tick, client);
        }
    }
}
