using Koto.Sim;

namespace Koto.Net.Transport;

/// <summary>
/// Puts injected latency, jitter and loss on a real transport, both ways, for testing on one PC: a local copy can
/// play as if it were across the internet. Half the round trip (plus jitter) is added to each packet in each
/// direction; loss drops a packet in either direction. Time comes from the caller's clock.
/// </summary>
/// <param name="inner">The transport underneath.</param>
/// <param name="clock">The current time, seconds.</param>
/// <param name="seed">Seed for loss and jitter.</param>
public sealed class ConditionedTransport(IDatagramTransport inner, Func<double> clock, uint seed = 1) : IDatagramTransport
{
    private readonly PriorityQueue<(NetAddress To, byte[] Data), (double, long)> _out = new();
    private readonly PriorityQueue<(NetAddress From, byte[] Data), (double, long)> _in = new();
    private uint _rng = seed;
    private long _order;

    /// <summary>What packets go through now.</summary>
    public LinkConditions Conditions { get; set; }

    /// <inheritdoc/>
    public NetAddress LocalAddress => inner.LocalAddress;

    /// <inheritdoc/>
    public void Send(NetAddress to, ReadOnlySpan<byte> data)
    {
        if (Conditions == default)
        {
            Flush();
            inner.Send(to, data);
            return;
        }

        if (!Lost())
        {
            _out.Enqueue((to, data.ToArray()), (clock() + Delay(), _order++));
        }

        Flush();
    }

    /// <inheritdoc/>
    public bool TryReceive(out NetAddress from, out byte[] data)
    {
        Flush();
        double now = clock();
        while (inner.TryReceive(out var f, out var d))
        {
            if (Conditions == default)
            {
                _in.Enqueue((f, d), (now, _order++));
            }
            else if (!Lost())
            {
                _in.Enqueue((f, d), (now + Delay(), _order++));
            }
        }

        if (_in.TryPeek(out var p, out var due) && due.Item1 <= now)
        {
            _in.Dequeue();
            (from, data) = p;
            return true;
        }

        from = default;
        data = [];
        return false;
    }

    /// <inheritdoc/>
    public void Dispose() => inner.Dispose();

    private void Flush()
    {
        double now = clock();
        while (_out.TryPeek(out var p, out var due) && due.Item1 <= now)
        {
            _out.Dequeue();
            inner.Send(p.To, p.Data);
        }
    }

    private bool Lost() => Conditions.LossPercent > 0 && Mulberry32.Next(ref _rng) * 100 < Conditions.LossPercent;

    private double Delay() => ((Conditions.RoundTripMs / 2) + (Mulberry32.Next(ref _rng) * Conditions.JitterMs)) / 1000;
}
