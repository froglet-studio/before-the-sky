using Koto.Net.Land;
using Koto.Net.Session;
using Koto.Net.Transport;
using Koto.Net.Wire;
using Koto.NetPlay.Sandbox;
using Koto.Samples.NetSandbox;
using Koto.Sim;

namespace Koto.Net.Tests;

/// <summary>The server trusts nothing: garbage is dropped and counted, floods are rate-limited, edits are checked.</summary>
public class SecurityBars
{
    [Fact]
    public void Ten_thousand_garbage_packets_are_dropped_and_play_goes_on()
    {
        using var bed = new TestBed(new TestBedOptions { Bots = 2, Link = LinkConditions.Perfect, EditEveryTicks = 0 });
        bed.Run(1);
        var attacker = bed.Net.Open();
        uint rng = 77;
        for (int i = 0; i < 10000; i++)
        {
            var bytes = new byte[1 + (int)(Mulberry32.Next(ref rng) * 80)];
            for (int k = 0; k < bytes.Length; k++)
            {
                bytes[k] = (byte)(Mulberry32.Next(ref rng) * 256);
            }

            // Half carry Koto's header, so they get past the first check and into the parsers.
            if (i % 2 == 0 && bytes.Length >= 4)
            {
                bytes[0] = 0x4B;
                bytes[1] = 0x54;
                bytes[2] = NetLayer.ProtocolVersion;
                bytes[3] = (byte)(1 + (i % 7));
            }

            attacker.Send(bed.ServerSocket.LocalAddress, bytes);
            if (i % 100 == 0)
            {
                bed.Run(1 / 120.0);
            }
        }

        bed.Run(1);
        Assert.True(bed.Server.Stats.BadPackets > 1000);
        Assert.Equal(2, bed.Server.ClientIds.Count);
        Assert.All(bed.Clients, c => Assert.Equal(ClientPhase.Ready, c.Session.Phase));
    }

    [Fact]
    public void A_connect_request_alone_allocates_nothing()
    {
        using var bed = new TestBed(new TestBedOptions { Bots = 0, EditEveryTicks = 0 });
        var s = bed.Net.Open();
        for (int i = 0; i < 500; i++)
        {
            var w = new ByteWriter();
            ServerSession.Header(w, (Session.PacketType)1);
            w.U64((ulong)i);
            s.Send(bed.ServerSocket.LocalAddress, w.Span);
        }

        bed.Run(0.5);
        Assert.Empty(bed.Server.ClientIds);
    }

    [Fact]
    public void Input_floods_are_rate_limited()
    {
        using var bed = new TestBed(new TestBedOptions { Bots = 1, Link = LinkConditions.Perfect, EditEveryTicks = 0, Config = new NetConfig { InputEveryTicks = 1 } });
        bed.Run(3);
        Assert.True(bed.Server.Stats.RateLimited > 0);
        Assert.Equal(ClientPhase.Ready, bed.Clients[0].Session.Phase);
    }

    [Fact]
    public void Edits_out_of_reach_or_too_big_are_refused()
    {
        using var bed = new TestBed(new TestBedOptions { Bots = 1, Link = LinkConditions.Perfect, EditEveryTicks = 0 });
        bed.Run(1);
        var me = bed.Clients[0].Session.Predictor.Current;
        bed.Clients[0].Session.RequestEdit(new EditCommand(1, me.X + 200_000, 0, me.Z, 3000, 500));
        bed.Clients[0].Session.RequestEdit(new EditCommand(1, me.X, 0, me.Z, 50_000, 500));
        bed.Clients[0].Session.RequestEdit(new EditCommand(1, me.X, 0, me.Z, 3000, 500));
        bed.Run(1);
        Assert.Equal(2, bed.Server.Stats.EditsRefused);
        Assert.Equal(1, bed.Server.Stats.Edits);
    }
}
