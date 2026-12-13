using Koto.Net.Replication;

namespace Koto.Net.Prediction;

/// <summary>
/// Draws things the client does not control a little in the past, between two snapshots it already has, so they
/// move smoothly even though updates come 30 times a second and some are lost.
/// </summary>
public sealed class Interpolator
{
    private readonly List<(uint Tick, EntityState State)> _buf = [];

    /// <summary>Remember a state the server sent for a tick.</summary>
    /// <param name="tick">The server tick.</param>
    /// <param name="s">The state.</param>
    public void Push(uint tick, EntityState s)
    {
        int i = _buf.Count;
        while (i > 0 && _buf[i - 1].Tick >= tick)
        {
            if (_buf[i - 1].Tick == tick)
            {
                return;
            }

            i--;
        }

        _buf.Insert(i, (tick, s));
        if (_buf.Count > 32)
        {
            _buf.RemoveAt(0);
        }
    }

    /// <summary>The newest state received.</summary>
    public EntityState Latest => _buf[^1].State;

    /// <summary>The position at a (fractional) server tick: between the two states around it, or the nearest end.</summary>
    /// <param name="tick">The server tick, fractional.</param>
    public Koto.Math.Vec3d PositionAt(double tick)
    {
        if (_buf.Count == 0)
        {
            return Koto.Math.Vec3d.Zero;
        }

        if (tick <= _buf[0].Tick)
        {
            return _buf[0].State.Position;
        }

        for (int i = 1; i < _buf.Count; i++)
        {
            if (_buf[i].Tick >= tick)
            {
                var (t0, a) = _buf[i - 1];
                var (t1, b) = _buf[i];
                double k = (tick - t0) / (t1 - t0);
                return a.Position + ((b.Position - a.Position) * k);
            }
        }

        // Past the newest: extrapolate a little with its velocity (at most 100 ms), then hold.
        var (tn, last) = _buf[^1];
        double dt = System.Math.Min(0.1, (tick - tn) / Koto.Sim.SimLayer.TickHz);
        return last.Position + (last.Velocity * dt);
    }
}
