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

    /// <summary>The rotation at a (fractional) server tick: the shorter way between the two states around it, or the
    /// nearest end's.</summary>
    /// <param name="tick">The server tick, fractional.</param>
    public Koto.Math.Quatd RotationAt(double tick)
    {
        if (_buf.Count == 0)
        {
            return Koto.Math.Quatd.Identity;
        }

        if (tick <= _buf[0].Tick)
        {
            return _buf[0].State.Rotation;
        }

        for (int i = 1; i < _buf.Count; i++)
        {
            if (_buf[i].Tick >= tick)
            {
                var (t0, a) = _buf[i - 1];
                var (t1, b) = _buf[i];
                return Nlerp(a.Rotation, b.Rotation, (tick - t0) / (t1 - t0));
            }
        }

        return _buf[^1].State.Rotation;
    }

    /// <summary>The state received nearest at or before a server tick (its game fields, for drawing), or the oldest.</summary>
    /// <param name="tick">The server tick, fractional.</param>
    public EntityState StateAt(double tick)
    {
        var s = _buf[0].State;
        foreach (var (t, st) in _buf)
        {
            if (t > tick)
            {
                break;
            }

            s = st;
        }

        return s;
    }

    private static Koto.Math.Quatd Nlerp(Koto.Math.Quatd a, Koto.Math.Quatd b, double k)
    {
        double dot = (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z) + (a.W * b.W);
        double s = dot < 0 ? -1 : 1;
        double x = a.X + (((s * b.X) - a.X) * k), y = a.Y + (((s * b.Y) - a.Y) * k), z = a.Z + (((s * b.Z) - a.Z) * k), w = a.W + (((s * b.W) - a.W) * k);
        double l = System.Math.Sqrt((x * x) + (y * y) + (z * z) + (w * w));
        return l < 1e-12 ? b : new Koto.Math.Quatd(x / l, y / l, z / l, w / l);
    }
}
