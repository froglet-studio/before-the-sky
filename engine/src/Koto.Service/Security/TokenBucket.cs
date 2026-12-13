namespace Koto.Service.Security;

/// <summary>
/// Per-connection rate limit, counted in whole ticks so it is deterministic: a burst of <see cref="Capacity"/>
/// messages, refilled at <see cref="RefillPerSecond"/>. Tokens are counted in 1/ticksPerSecond units, so each
/// tick adds exactly <see cref="RefillPerSecond"/> units: integers only, no rounding drift, no wall clock.
/// </summary>
public sealed class TokenBucket
{
    private long _tokens;
    private long _lastTick;

    /// <summary>A full bucket at <paramref name="startTick"/>.</summary>
    public TokenBucket(int capacity, int refillPerSecond, int ticksPerSecond = 120, long startTick = 0)
    {
        if (capacity < 1 || refillPerSecond < 0 || ticksPerSecond < 1) throw new ArgumentException("Bad bucket.");
        Capacity = capacity;
        RefillPerSecond = refillPerSecond;
        TicksPerSecond = ticksPerSecond;
        _tokens = (long)capacity * ticksPerSecond;
        _lastTick = startTick;
    }

    /// <summary>Largest burst.</summary>
    public int Capacity { get; }
    /// <summary>Messages per second allowed on average.</summary>
    public int RefillPerSecond { get; }
    /// <summary>The sim's tick rate.</summary>
    public int TicksPerSecond { get; }
    /// <summary>Messages refused so far; a server can drop a connection that keeps climbing.</summary>
    public long Refused { get; private set; }

    /// <summary>Takes one message's worth at <paramref name="tick"/>. False means drop the message.</summary>
    public bool TryTake(long tick, int cost = 1)
    {
        if (tick > _lastTick)
        {
            _tokens = Math.Min((long)Capacity * TicksPerSecond, _tokens + (tick - _lastTick) * RefillPerSecond);
            _lastTick = tick;
        }
        if (_tokens < (long)cost * TicksPerSecond) { Refused++; return false; }
        _tokens -= (long)cost * TicksPerSecond;
        return true;
    }
}
