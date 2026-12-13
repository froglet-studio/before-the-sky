namespace Koto.Sim;

/// <summary>
/// The fixed-step clock. A host (editor, game, server) feeds it real elapsed time; it says how many whole ticks to
/// run, so the sim always advances in steps of exactly <see cref="SimLayer.Dt"/> whatever the frame rate.
/// </summary>
/// <param name="maxTicksPerAdvance">The most ticks one <see cref="Advance"/> may ask for, so a long stall
/// (a breakpoint, a hitch) does not freeze the host catching up. Time beyond it is dropped.</param>
public sealed class SimClock(int maxTicksPerAdvance = 8)
{
    private double _carry;

    /// <summary>Ticks run so far.</summary>
    public long Tick { get; private set; }

    /// <summary>Sim time so far, in seconds: <see cref="Tick"/> times <see cref="SimLayer.Dt"/>.</summary>
    public double Time => Tick * SimLayer.Dt;

    /// <summary>How far the leftover real time is into the next tick, 0 to 1, for drawing between ticks.</summary>
    public double Alpha => _carry / SimLayer.Dt;

    /// <summary>Add real elapsed time and return how many ticks to run now.</summary>
    /// <param name="seconds">Real time since the last call, seconds. Negative or NaN counts as none.</param>
    public int Advance(double seconds)
    {
        if (!(seconds > 0))
        {
            return 0;
        }

        _carry += seconds;
        int n = 0;
        while (_carry >= SimLayer.Dt && n < maxTicksPerAdvance)
        {
            _carry -= SimLayer.Dt;
            n++;
        }

        if (n == maxTicksPerAdvance && _carry >= SimLayer.Dt)
        {
            _carry = 0;
        }

        Tick += n;
        return n;
    }
}
