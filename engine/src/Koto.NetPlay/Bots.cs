using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Replication;
using Koto.Net.Session;
using Koto.NetTest.Bots;

namespace Koto.NetPlay;

/// <summary>
/// How a game turns a bot's intent (move this way, aim there, dig) into the same pad input and edit requests a
/// person makes, and what it calls the things a bot can target. Each game supplies one.
/// </summary>
public interface IBotControls
{
    /// <summary>The pad input for a bot's intent.</summary>
    /// <param name="bot">What the bot wants this tick.</param>
    /// <param name="self">The bot's own entity now.</param>
    /// <param name="tick">The tick the input is for.</param>
    /// <param name="viewTick">The server tick the bot's screen shows, in 1/256 ticks (for lag compensation).</param>
    PlayerInput Pad(in BotInput bot, in EntityState self, uint tick, long viewTick);

    /// <summary>The land edit a bot's dig or raise asks for (null: none this tick).</summary>
    /// <param name="bot">What the bot wants this tick.</param>
    /// <param name="self">The bot's own entity now.</param>
    EditCommand? Edit(in BotInput bot, in EntityState self);

    /// <summary>What bot scripts call an entity (scripts pick targets by name prefix), or null if it is not a target.</summary>
    /// <param name="e">The entity.</param>
    string? Name(in EntityState e);
}

/// <summary>Where a bot's act and shot lines go (a net test log, or nowhere).</summary>
public interface IBotLog
{
    /// <summary>A bot started a test action.</summary>
    /// <param name="who">The player.</param>
    /// <param name="kind">drive, walk, dig, raise or fill.</param>
    void Act(string who, string kind);

    /// <summary>A bot fired.</summary>
    /// <param name="who">The player.</param>
    /// <param name="shot">The shot's id for this player.</param>
    /// <param name="target">What it aimed at.</param>
    /// <param name="lookedHit">Whether its screen showed a hit.</param>
    void Shot(string who, long shot, string? target, bool lookedHit);
}

/// <summary>
/// An AI player the host owns, playing a .kbot script: <see cref="BotBrain"/> behind an <see cref="IBotHost"/> over
/// the server's world. It sees the present and has no connection; the host page puts one in each AI seat, and one holds a
/// dropped person's seat.
/// </summary>
/// <param name="brain">The script being played.</param>
/// <param name="controls">The game's mapping from intent to input.</param>
/// <param name="who">The player's name in logs.</param>
/// <param name="log">Where its act lines go (null: nowhere).</param>
public sealed class ScriptedAi(BotBrain brain, IBotControls controls, string who, IBotLog? log = null) : IAiPilot
{
    private readonly ViewHost _host = new(controls);

    /// <summary>The player's name in logs.</summary>
    public string Who => who;

    /// <summary>The brain.</summary>
    public BotBrain Brain => brain;

    /// <summary>Where its land edits go: the host sets it to the server's <see cref="ServerSession.RequestEdit"/> for its id.</summary>
    public Func<EditCommand, bool>? EditSink { get; set; }

    /// <inheritdoc/>
    public PlayerInput Think(AiView view)
    {
        _host.View = view;
        var bot = BotRunner.Tick(brain, _host);
        if (bot.Act is { } act)
        {
            log?.Act(who, act);
        }

        if (view.Self.Id != 0 && controls.Edit(bot, view.Self) is { } edit)
        {
            EditSink?.Invoke(edit);
        }

        var pad = controls.Pad(bot, view.Self, view.Tick, (long)view.Tick << 8);
        return bot.Shot > 0 ? pad with { Shot = (uint)bot.Shot } : pad;
    }

    private sealed class ViewHost(IBotControls controls) : IBotHost
    {
        private readonly List<BotTarget> _targets = [];

        public AiView View { get; set; } = null!;

        public BotView Observe()
        {
            _targets.Clear();
            foreach (var e in View.World)
            {
                if (e.State.Id != View.Self.Id && controls.Name(e.State) is { } name)
                {
                    _targets.Add(new BotTarget(name, e.State.Position, e.State.Velocity));
                }
            }

            return new BotView(View.Tick, View.Self.Position, _targets);
        }

        public void Apply(in BotInput input)
        {
            // ScriptedAi reads the returned input itself.
        }
    }
}

/// <summary>
/// A test bot on a client: plays a .kbot script through the client's own connection, so it exercises the same net path
/// as a person. It sees what that client's screen shows (its predicted self, everyone else interpolated) and sends pad
/// input and edit requests. Local play hands a copy to one of these when the person switches to another copy.
/// </summary>
/// <param name="game">The game's client side (its prediction step).</param>
/// <param name="brain">The script being played.</param>
/// <param name="controls">The game's mapping from intent to input.</param>
/// <param name="who">The player's name in logs.</param>
/// <param name="log">Where its act and shot lines go (null: nowhere).</param>
public sealed class ScriptedClient(IClientGame game, BotBrain brain, IBotControls controls, string who, IBotLog? log = null) : IClientGame
{
    private readonly List<BotTarget> _targets = [];

    /// <summary>The brain.</summary>
    public BotBrain Brain => brain;

    /// <inheritdoc/>
    public EntityState Predict(EntityState state, PlayerInput input) => game.Predict(state, input);

    /// <inheritdoc/>
    public PlayerInput Sample(uint tick, ClientSession client)
    {
        if (!client.Predictor.Started)
        {
            return default;
        }

        var host = new Host(this, client);
        var bot = BotRunner.Tick(brain, host);
        var self = client.Predictor.Current;
        if (bot.Act is { } act)
        {
            log?.Act(who, act);
        }

        if ((bot.Buttons & BotButtons.Fire) != 0 && bot.Shot > 0)
        {
            log?.Shot(who, bot.Shot, bot.Target, bot.Target is not null);
        }

        if (client.Phase == ClientPhase.Ready && controls.Edit(bot, self) is { } edit)
        {
            client.RequestEdit(edit);
        }

        var pad = controls.Pad(bot, self, tick, (long)System.Math.Round(client.ViewTick * 256));
        return bot.Shot > 0 ? pad with { Shot = (uint)bot.Shot } : pad;
    }

    private sealed class Host(ScriptedClient owner, ClientSession client) : IBotHost
    {
        public BotView Observe()
        {
            var targets = owner._targets;
            targets.Clear();
            foreach (var (id, ip) in client.Remote)
            {
                if (id != client.Entity && owner.Controls.Name(ip.Latest) is { } name && client.DrawPosition(id) is { } p)
                {
                    targets.Add(new BotTarget(name, p, ip.Latest.Velocity));
                }
            }

            return new BotView(client.Tick, client.Predictor.DrawPosition, targets);
        }

        public void Apply(in BotInput input)
        {
            // ScriptedClient.Sample turns the input into pad input and edits itself.
        }
    }

    private IBotControls Controls => controls;
}

/// <summary>Reads .kbot scripts by path, once each.</summary>
public static class BotScripts
{
    private static readonly Dictionary<string, BotScript> Cache = [];

    /// <summary>The script at a path.</summary>
    /// <param name="path">The .kbot file.</param>
    public static BotScript Load(string path)
    {
        lock (Cache)
        {
            string full = Path.GetFullPath(path);
            if (!Cache.TryGetValue(full, out var s))
            {
                s = BotScript.Read(File.ReadAllText(full));
                Cache[full] = s;
            }

            return s;
        }
    }

    /// <summary>A script that wanders forever, for when none is named.</summary>
    /// <param name="radius">How far from where it starts, metres.</param>
    public static BotScript Wander(double radius = 40) => new()
    {
        Name = "wander",
        Loop = true,
        Steps = [new BotStep { Do = "wander", Seconds = 60, Radius = radius, Mode = "drive" }],
    };
}
