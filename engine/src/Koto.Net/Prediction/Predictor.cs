using Koto.Net.Replication;

namespace Koto.Net.Prediction;

/// <summary>
/// Client-side prediction for the one entity a player controls. Each tick it applies the player's input at once with
/// the game's own step (the same code the server runs) and remembers the input and the result. When a snapshot says
/// what the server had after some tick, it compares: equal (the usual case) does nothing; different means something
/// the client could not know happened (a gust, a hit, a push), so it takes the server's state and replays every input
/// since. Small corrections are smoothed for drawing; big ones snap.
/// </summary>
/// <param name="step">The game's step for this entity: state after one tick of input. Must be deterministic.</param>
/// <param name="snapMetres">Corrections bigger than this snap instead of smoothing.</param>
/// <param name="same">Whether a prediction agrees with the server's state (null: exactly equal).</param>
public sealed class Predictor(Func<EntityState, PlayerInput, EntityState> step, double snapMetres = 2.0, Func<EntityState, EntityState, bool>? same = null)
{
    private const int Ring = 512;
    private readonly (uint Tick, PlayerInput Input, EntityState After, bool Live)[] _hist = new (uint, PlayerInput, EntityState, bool)[Ring];
    private Koto.Math.Vec3d _visualError;

    /// <summary>The predicted state now.</summary>
    public EntityState Current { get; private set; }

    /// <summary>True once a starting state is known.</summary>
    public bool Started { get; private set; }

    /// <summary>The newest tick predicted.</summary>
    public uint Tick { get; private set; }

    /// <summary>Corrections so far (server state differed from the prediction for that tick).</summary>
    public int Corrections { get; private set; }

    /// <summary>Snapshots checked so far.</summary>
    public int Checks { get; private set; }

    /// <summary>Where to draw the entity: the prediction plus the remaining smoothed error.</summary>
    public Koto.Math.Vec3d DrawPosition => Current.Position + _visualError;

    /// <summary>Start predicting from a known state, as of a tick.</summary>
    /// <param name="state">The entity's state after <paramref name="tick"/>.</param>
    /// <param name="tick">Its tick.</param>
    public void Start(EntityState state, uint tick)
    {
        Array.Clear(_hist);
        Current = state;
        Tick = tick;
        Started = true;
        _hist[tick % Ring] = (tick, default, state, true);
    }

    /// <summary>Predict one tick ahead with this input.</summary>
    /// <param name="input">The input; its tick must be <see cref="Tick"/> + 1.</param>
    public void Advance(PlayerInput input)
    {
        Current = step(Current, input);
        Tick = input.Tick;
        _hist[Tick % Ring] = (Tick, input, Current, true);
        _visualError *= 0.9;
        if (_visualError.Length < 0.001)
        {
            _visualError = Koto.Math.Vec3d.Zero;
        }
    }

    /// <summary>The input stored for a tick, if it is still in the history.</summary>
    /// <param name="tick">The tick.</param>
    /// <param name="input">The input.</param>
    public bool TryInput(uint tick, out PlayerInput input)
    {
        var h = _hist[tick % Ring];
        input = h.Input;
        return h.Live && h.Tick == tick && tick != 0;
    }

    /// <summary>Check the server's state after <paramref name="serverTick"/> and correct if it differs.</summary>
    /// <param name="server">The server's state.</param>
    /// <param name="serverTick">The tick it is for.</param>
    /// <returns>True if this was a correction.</returns>
    public bool Reconcile(EntityState server, uint serverTick)
    {
        if (!Started || serverTick > Tick || Tick - serverTick >= Ring - 1)
        {
            Start(server, serverTick);
            return false;
        }

        var h = _hist[serverTick % Ring];
        Checks++;
        if (h.Live && h.Tick == serverTick && (same is null ? h.After == server : same(h.After, server)))
        {
            return false;
        }

        Corrections++;
        var drawnBefore = DrawPosition;
        var s = server;
        _hist[serverTick % Ring] = (serverTick, h.Tick == serverTick ? h.Input : default, s, true);
        for (uint t = serverTick + 1; t <= Tick; t++)
        {
            var e = _hist[t % Ring];
            if (!e.Live || e.Tick != t)
            {
                break;
            }

            s = step(s, e.Input);
            _hist[t % Ring] = (t, e.Input, s, true);
        }

        Current = s;
        var err = drawnBefore - Current.Position;
        _visualError = err.Length > snapMetres ? Koto.Math.Vec3d.Zero : err;
        return true;
    }
}
