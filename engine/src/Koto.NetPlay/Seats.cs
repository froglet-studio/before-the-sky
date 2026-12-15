using Koto.Net;
using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Session;

namespace Koto.NetPlay;

/// <summary>Who sits in a seat on the host page.</summary>
public enum SeatKind
{
    /// <summary>A person: the host, a copy on the host's PC, or someone joining through the relay.</summary>
    Person,

    /// <summary>An AI player the host runs, synced to everyone like any character.</summary>
    Ai,

    /// <summary>Nobody: the seat is closed.</summary>
    Open,
}

/// <summary>One seat on the host page.</summary>
/// <param name="Kind">Who sits there.</param>
/// <param name="Name">Its name in logs and on the page (a roster id in an M7 test).</param>
/// <param name="Bot">For an AI seat, the .kbot script it plays (null: wander).</param>
public sealed record Seat(SeatKind Kind, string Name, string? Bot = null);

/// <summary>
/// The host page: the match's seats, in order (seat 0 is the host's own), and what holds a dropped person's seat.
/// The host picks a person or an AI for each seat; AI players run inside the host's game and no extra copy is needed.
/// </summary>
public sealed record HostSettings
{
    /// <summary>The seats. Seat 0 is the host.</summary>
    public IReadOnlyList<Seat> Seats { get; init; } = [new(SeatKind.Person, "host")];

    /// <summary>The .kbot an AI plays while it holds a dropped person's seat (null: wander). Null with <see cref="HoldDroppedSeats"/> off.</summary>
    public string? HoldBot { get; init; }

    /// <summary>An AI holds a dropped person's seat until they come back (Cosmic Shore's rule). Off: their character goes.</summary>
    public bool HoldDroppedSeats { get; init; } = true;

    /// <summary>Seats for people, the host's included.</summary>
    public int PersonSeats => Seats.Count(s => s.Kind == SeatKind.Person);

    /// <summary>A page with the host, some more people and some AI.</summary>
    /// <param name="people">People, the host included (at least 1).</param>
    /// <param name="ai">AI players.</param>
    /// <param name="bot">The script the AI play (null: wander).</param>
    public static HostSettings With(int people, int ai, string? bot = null)
    {
        var seats = new List<Seat> { new(SeatKind.Person, "host") };
        for (int i = 1; i < people; i++)
        {
            seats.Add(new Seat(SeatKind.Person, $"p{i + 1}"));
        }

        for (int i = 0; i < ai; i++)
        {
            seats.Add(new Seat(SeatKind.Ai, $"ai{i + 1}", bot));
        }

        return new HostSettings { Seats = seats };
    }
}

/// <summary>What Koto.NetPlay needs from a game to host it: its server and client halves and its bot controls.</summary>
public interface INetGameKit
{
    /// <summary>Rates and limits.</summary>
    NetConfig Config { get; }

    /// <summary>How bots drive this game.</summary>
    IBotControls Controls { get; }

    /// <summary>Make the server half, with its land.</summary>
    (IServerGame Game, IChunkWorld? Land) CreateServer();

    /// <summary>Make a client half, with its own land copy fresh from the seed.</summary>
    /// <param name="seed">A seed for anything random on the client.</param>
    (IClientGame Game, IChunkWorld? Land) CreateClient(uint seed);

    /// <summary>Report each shot the server judges (shooter, the shooter's shot id or 0, entity hit or null) to <paramref name="judged"/>.</summary>
    /// <param name="server">The server half <see cref="CreateServer"/> made.</param>
    /// <param name="judged">Where to report.</param>
    void OnShots(IServerGame server, Action<int, uint, uint?> judged)
    {
    }

    /// <summary>
    /// The game's own AI for an AI seat (or a dropped person's held seat), driving through the server half; null for
    /// the engine's scripted bot (<see cref="ScriptedAi"/>, playing a .kbot through <see cref="Controls"/>).
    /// </summary>
    /// <param name="server">The server half.</param>
    /// <param name="name">The seat's name.</param>
    /// <param name="bot">The seat's .kbot, if one was given.</param>
    IAiPilot? CreateAi(IServerGame server, string name, string? bot) => null;

    /// <summary>The person's pad for a copy: the game's actions this tick (from the project's input map) as the net input.</summary>
    /// <param name="input">The actions.</param>
    /// <param name="tick">The tick the input is for.</param>
    /// <param name="client">The copy's session.</param>
    /// <returns>The input, or null to use the engine's plain mapping.</returns>
    PlayerInput? Pad(Koto.Runtime.Input.InputState input, uint tick, ClientSession client) => null;

    /// <summary>What a copy's player sees, drawn by the host's renderer (null: the game draws nothing; the editor shows
    /// its map of dots).</summary>
    /// <param name="copy">The copy.</param>
    INetView? CreateView(PlayCopy copy) => null;
}

/// <summary>
/// A client half that can drive itself: the game's own autopilot, playing a copy nobody has focus on when no .kbot
/// script was asked for (in place of the engine's scripted bot).
/// </summary>
public interface IClientBot
{
    /// <summary>The autopilot's input for a tick.</summary>
    /// <param name="tick">The tick.</param>
    /// <param name="client">The copy's session, for what its player can see.</param>
    PlayerInput Drive(uint tick, ClientSession client);
}

/// <summary>A copy's view of a hosted match: fills a frame for the renderer, like a game's <c>IGameView</c>.</summary>
public interface INetView
{
    /// <summary>Fill the frame: camera, meshes, lights and HUD for this copy's player.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="alpha">How far real time is into the next 120 Hz tick, 0 to 1 (draw between ticks).</param>
    /// <param name="match">The match, for the room code, the seats and the other players' names.</param>
    void Draw(Koto.Runtime.View.ViewFrame frame, double alpha, NetMatch match);
}

/// <summary>
/// Names the scripts assembly's multiplayer kit, for the editor to host: the kit's type has a public constructor taking
/// the scene component it plays (a <c>System.Text.Json.Nodes.JsonObject</c>, or null).
/// </summary>
/// <param name="kit">The <see cref="INetGameKit"/> type.</param>
/// <param name="component">The scene component the kit plays (the editor hosts it when the open scene has one).</param>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class KotoNetGameAttribute(Type kit, string component) : Attribute
{
    /// <summary>The kit's type.</summary>
    public Type Kit { get; } = kit;

    /// <summary>The scene component it plays.</summary>
    public string Component { get; } = component;
}
