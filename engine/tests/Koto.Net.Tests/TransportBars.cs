using Koto.Net.Transport;
using Koto.Net.Wire;
using Koto.Sim;

namespace Koto.Net.Tests;

/// <summary>The in-memory network injects what it says it does; connections deliver reliable data once and in order over loss.</summary>
public class TransportBars
{
    [Fact]
    public void The_sim_network_delays_jitters_and_drops_as_asked()
    {
        var net = new SimNetwork(4);
        var a = net.Open(new LinkConditions(100, 20, 2));
        var b = net.Open();
        int sent = 20000;
        for (int i = 0; i < sent; i++)
        {
            a.Send(b.LocalAddress, [1, 2, 3]);
        }

        net.Advance(0.0499);
        Assert.False(b.TryReceive(out _, out _));
        net.Advance(0.0202);
        int got = 0;
        while (b.TryReceive(out _, out _))
        {
            got++;
        }

        double loss = 1 - (got / (double)sent);
        Assert.InRange(loss, 0.015, 0.025);
    }

    [Fact]
    public void Reliable_messages_arrive_once_in_order_through_heavy_loss_and_reordering()
    {
        var net = new SimNetwork(8);
        var sa = net.Open(new LinkConditions(80, 40, 20));
        var sb = net.Open();
        var ca = new Connection();
        var cb = new Connection();
        var expected = new List<byte[]>();
        uint rng = 1;
        for (int i = 0; i < 300; i++)
        {
            var m = new byte[i == 150 ? 100_000 : 1 + (int)(Mulberry32.Next(ref rng) * 50)];
            for (int k = 0; k < m.Length; k++)
            {
                m[k] = (byte)(i + k);
            }

            expected.Add(m);
            ca.QueueReliable(m);
        }

        var got = new List<byte[]>();
        var w = new ByteWriter();
        double now = 0;
        int settle = 240;
        for (int tick = 0; tick < 120 * 60 && settle > 0; tick++)
        {
            if (got.Count == expected.Count)
            {
                settle--;
            }

            now += 1 / 120.0;
            net.Advance(1 / 120.0);
            w.Clear();
            ca.WritePacket(w, [], now, 1000);
            sa.Send(sb.LocalAddress, w.Span);
            w.Clear();
            cb.WritePacket(w, [], now, 0);
            sb.Send(sa.LocalAddress, w.Span);
            while (sb.TryReceive(out _, out var data))
            {
                var r = new ByteReader(data);
                cb.ReadPacket(ref r, now, out _, out _);
                while (cb.TryTakeReliable(out var m))
                {
                    got.Add(m);
                }
            }

            while (sa.TryReceive(out _, out var data))
            {
                var r = new ByteReader(data);
                ca.ReadPacket(ref r, now, out _, out _);
            }
        }

        Assert.Equal(expected.Count, got.Count);
        for (int i = 0; i < expected.Count; i++)
        {
            Assert.Equal(expected[i], got[i]);
        }

        Assert.Equal(0, ca.ReliableBacklog);
    }

    [Fact]
    public void Acks_name_exactly_the_packets_that_arrived()
    {
        var a = new Connection();
        var b = new Connection();
        var w = new ByteWriter();
        var delivered = new HashSet<ushort>();
        uint rng = 2;
        for (int i = 0; i < 200; i++)
        {
            w.Clear();
            ushort seq = a.WritePacket(w, [], i, 0);
            if (Mulberry32.Next(ref rng) < 0.7)
            {
                var r = new ByteReader(w.Span);
                b.ReadPacket(ref r, i, out _, out _);
                delivered.Add(seq);
            }

            w.Clear();
            b.WritePacket(w, [], i, 0);
            var rb = new ByteReader(w.Span);
            a.ReadPacket(ref rb, i, out _, out _);
        }

        var acked = new List<ushort>();
        a.DrainAcked(acked);
        Assert.Equal(delivered.Order(), acked.Order());
    }
}
