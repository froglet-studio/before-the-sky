using System.Text.Json.Nodes;
using BeforeTheSky.Play;
using BeforeTheSky.Sim;
using Koto.Math;
using Koto.Net;
using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Replication;
using Koto.Net.Session;
using Koto.NetPlay;
using Koto.NetTest.Bots;
using Koto.Runtime.Input;

[assembly: KotoNetGame(typeof(BeforeTheSky.Net.OverlandKit), "Overland")]

namespace BeforeTheSky.Net;

/// <summary>
/// Overland as a hostable multiplayer game: the host runs the mission with a rider per seat (the prototype's autopilot
/// in the AI seats), each copy predicts its own craft, and the land's casts reach everyone as edits. The editor hosts it
/// when the open scene has an <see cref="Overland"/> component, with that component's seed, tier, pilot and kind.
/// </summary>
public sealed class OverlandKit : INetGameKit
{
    private readonly OverlandPad pad = new();

    /// <summary>A kit for a scene's Overland component.</summary>
    /// <param name="overland">The component's JSON (null: seed 1, tier 1, the charge pilot).</param>
    public OverlandKit(JsonObject? overland) =>
        Setup = overland is null ? new Overland(1, 1, Pilot.Charge, null, null, false, null) : Overland.Read(overland);

    /// <summary>The mission every copy plays.</summary>
    public Overland Setup { get; }

    /// <inheritdoc/>
    /// <remarks>The whole 512 m land is relevant to everyone (its far corner is 724 m from the near one).</remarks>
    public NetConfig Config { get; init; } = new() { RelevanceRadius = 760 };

    /// <inheritdoc/>
    public IBotControls Controls => OverlandControls.Instance;

    /// <inheritdoc/>
    public (IServerGame Game, IChunkWorld? Land) CreateServer()
    {
        var server = new OverlandServer(Setup);
        return (server, server.Land);
    }

    /// <inheritdoc/>
    public (IClientGame Game, IChunkWorld? Land) CreateClient(uint seed)
    {
        var client = new OverlandClient(Setup);
        return (client, client.Land);
    }

    /// <inheritdoc/>
    public IAiPilot? CreateAi(IServerGame server, string name, string? bot) =>
        bot is null && server is OverlandServer host ? new OverlandAi(host) : null;

    /// <inheritdoc/>
    public PlayerInput? Pad(InputState input, uint tick, ClientSession client) => pad.Read(input, tick, client);

    /// <inheritdoc/>
    public INetView? CreateView(PlayCopy copy) => new OverlandNetView(copy);
}

/// <summary>
/// The person's pad for a copy, as the single-player game reads it: drive and brake, steer with a short ramp on the
/// keys, a drift when braking hard in a turn, and every button held as its bit (the host sees a press once).
/// </summary>
public sealed class OverlandPad
{
    private static readonly (string Action, ushort Bit)[] Buttons =
    [
        ("hop", NetInput.Hop), ("boost", NetInput.Boost), ("upheaval", NetInput.Upheaval), ("arc", NetInput.Arc),
        ("fold", NetInput.Fold), ("still", NetInput.Still), ("overdrive", NetInput.Overdrive), ("right", NetInput.Right),
    ];

    private double steerKeys;

    /// <summary>The input for one tick.</summary>
    /// <param name="input">The actions now.</param>
    /// <param name="tick">The tick.</param>
    /// <param name="client">The copy's session (its predicted craft decides a drift).</param>
    public PlayerInput Read(InputState input, uint tick, ClientSession client)
    {
        double throttle = System.Math.Clamp(input.Axis("drive") - input.Axis("brake"), -1, 1);
        double steer = Steer(input, OverlandServer.Dt);
        double pitch = Dead(input.Axis("pitch"), 0.2);
        EntityState me = client.Predictor.Current;
        double forward = Vec3d.Dot(me.Velocity, me.Rotation.Rotate(Vec3d.Forward));
        bool hand = input.Down("drift");
        bool drift = hand || (input.Axis("brake") > 0.3 && System.Math.Abs(steer) > 0.35 && forward > 12);
        var mi = new MissionInput
        {
            Throttle = drift && !hand ? System.Math.Max(0, throttle) : throttle,
            Steer = steer,
            Pitch = pitch != 0 ? pitch : throttle,
            Handbrake = drift,
        };
        PlayerInput p = NetInput.Encode(mi, tick, (long)System.Math.Round(client.ViewTick * 256));
        ushort held = p.Buttons;
        foreach ((string action, ushort bit) in Buttons)
        {
            if (input.Down(action) || input.Pressed(action))
            {
                held |= bit;
            }
        }

        return p with { Buttons = held };
    }

    private double Steer(InputState input, double dt)
    {
        double stick = Dead(input.Axis("steer"), 0.12);
        if (stick != 0)
        {
            steerKeys = System.Math.Sign(stick) * System.Math.Pow(System.Math.Abs(stick), 1.6);
            return steerKeys;
        }

        double want = System.Math.Sign(input.Axis("steer_keys"));
        double rate = want == 0 ? 7 : System.Math.Sign(want) != System.Math.Sign(steerKeys) ? 9 : 4.5;
        steerKeys += System.Math.Clamp(want - steerKeys, -rate * dt, rate * dt);
        return steerKeys;
    }

    private static double Dead(double v, double zone) => System.Math.Abs(v) > zone ? v : 0;
}

/// <summary>
/// How a .kbot script drives a rider, when a seat asks for one: throttle and steer toward where the script wants to
/// go. Every rider but the bot's own is a target named "target-" and its id.
/// </summary>
public sealed class OverlandControls : IBotControls
{
    /// <summary>The one instance (it holds no state).</summary>
    public static readonly OverlandControls Instance = new();

    /// <inheritdoc/>
    public PlayerInput Pad(in BotInput bot, in EntityState self, uint tick, long viewTick)
    {
        var move = new Vec3d(bot.Move.X, 0, bot.Move.Z);
        double len = System.Math.Min(1, move.Length);
        var mi = new MissionInput();
        if (len > 1e-6)
        {
            Vec3d fwd = self.Rotation.Rotate(Vec3d.Forward);
            double diff = System.Math.IEEERemainder(System.Math.Atan2(move.X, move.Z) - System.Math.Atan2(fwd.X, fwd.Z), 2 * System.Math.PI);
            mi.Steer = System.Math.Clamp(-diff * 2.2, -1, 1);
            mi.Throttle = len;
        }

        return NetInput.Encode(mi, tick, viewTick);
    }

    /// <inheritdoc/>
    public EditCommand? Edit(in BotInput bot, in EntityState self) => null;

    /// <inheritdoc/>
    public string? Name(in EntityState e) => e.Kind == RiderState.Kind ? $"target-{e.Id}" : null;
}
