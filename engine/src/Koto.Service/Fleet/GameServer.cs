namespace Koto.Service.Fleet;

/// <summary>Where a hosted server is in its life. Only the moves in <see cref="GameServer"/> are legal.</summary>
public enum ServerState
{
    /// <summary>The machine is starting; no players yet.</summary>
    Booting,
    /// <summary>Taking players.</summary>
    Ready,
    /// <summary>Taking no new players; saves and exits once empty or at its drain deadline.</summary>
    Draining,
    /// <summary>Gone. Terminal.</summary>
    Stopped,
}

/// <summary>
/// One hosted server as the fleet manager sees it. The lifecycle is Booting → Ready → Draining → Stopped, and any
/// state may fail to Stopped. A draining server never takes players again: that is what makes scaling down safe.
/// </summary>
public sealed class GameServer
{
    /// <summary>Creates a booting server.</summary>
    public GameServer(string id, long startedAt, FleetPolicy policy)
    {
        Id = id;
        StartedAt = startedAt;
        ReadyAt = startedAt + policy.BootSeconds;
        Seats = policy.SeatsPerServer;
    }

    /// <summary>Fleet-unique id; plans order servers by it when all else is equal.</summary>
    public string Id { get; }
    /// <summary>When the machine was started.</summary>
    public long StartedAt { get; }
    /// <summary>When it finishes booting.</summary>
    public long ReadyAt { get; }
    /// <summary>Seats on this server.</summary>
    public int Seats { get; }
    /// <summary>Current state.</summary>
    public ServerState State { get; private set; } = ServerState.Booting;
    /// <summary>Players on it now.</summary>
    public int Players { get; private set; }
    /// <summary>When a draining server must be empty; meaningless otherwise.</summary>
    public long DrainDeadline { get; private set; }
    /// <summary>Seats a player could take now (zero unless Ready).</summary>
    public int FreeSeats => State == ServerState.Ready ? Seats - Players : 0;

    /// <summary>Moves a booting server to Ready once its boot time has passed. Returns whether it changed.</summary>
    public bool TryFinishBoot(long now)
    {
        if (State != ServerState.Booting || now < ReadyAt) return false;
        State = ServerState.Ready;
        return true;
    }

    /// <summary>Seats <paramref name="count"/> players. Only a Ready server with room may take them.</summary>
    public void Join(int count)
    {
        if (State != ServerState.Ready) throw new InvalidOperationException($"{Id} is {State}; only a Ready server takes players.");
        if (count < 0 || Players + count > Seats) throw new InvalidOperationException($"{Id} has {FreeSeats} free seats, not {count}.");
        Players += count;
    }

    /// <summary>Players leave on their own (session over).</summary>
    public void Leave(int count)
    {
        if (count < 0 || count > Players) throw new InvalidOperationException($"{Id} has {Players} players, can't lose {count}.");
        Players -= count;
    }

    /// <summary>Stops taking players; the server will save and exit when empty or at the deadline.</summary>
    public void BeginDrain(long now, FleetPolicy policy)
    {
        if (State != ServerState.Ready) throw new InvalidOperationException($"{Id} is {State}; only a Ready server drains.");
        State = ServerState.Draining;
        DrainDeadline = now + policy.DrainTimeoutSeconds;
    }

    /// <summary>
    /// Advances a draining server: stops it once empty, or at the deadline. Returns the players it had to move off
    /// (zero for a clean drain).
    /// </summary>
    public int StepDrain(long now)
    {
        if (State != ServerState.Draining) return 0;
        if (Players == 0) { State = ServerState.Stopped; return 0; }
        if (now < DrainDeadline) return 0;
        int moved = Players;
        Players = 0;
        State = ServerState.Stopped;
        return moved;
    }

    /// <summary>The machine died or failed its health check: it stops at once and returns the players it held.</summary>
    public int Fail()
    {
        int lost = Players;
        Players = 0;
        State = ServerState.Stopped;
        return lost;
    }
}
