using Koto.Math;
using Koto.Net.Relay;
using Koto.Net.Session;
using Koto.Net.Transport;
using Koto.NetPlay.Sandbox;
using Koto.Samples.NetSandbox;

namespace Koto.Net.Tests;

/// <summary>
/// Player hosting, the Cosmic Shore way: the host's game runs the server with its own player inside, everyone else
/// joins through a relay by room code, the host owns the AI players and they replicate like anyone, a dropped
/// person's seat is held by an AI until they come back, and the match ends when the host leaves.
/// </summary>
public class HostBars
{
    private const double Dt = 1.0 / 120;
    private static readonly LinkConditions Internet = new(80, 8, 1);

    [Fact]
    public void Host_owned_AI_players_move_on_every_screen_with_no_extra_connections()
    {
        using var w = new World();
        w.Host.Server.AddAi(new SandboxAi(w.Land.SizeMetres, 3));
        w.Host.Server.AddAi(new SandboxAi(w.Land.SizeMetres, 4));
        var guest = w.JoinViaRelay(Internet);
        w.Run(6);

        Assert.Equal(ClientPhase.Ready, w.Host.Local!.Phase);
        Assert.Equal(ClientPhase.Ready, guest.Phase);
        Assert.Equal(2, w.Host.Server.AiIds.Count);
        Assert.Equal(2, w.Host.Server.ClientIds.Count);
        Assert.Equal(4, w.Host.Server.PlayerIds.Count);

        // Both AI vessels reach the guest's screen and keep moving there.
        var aiEntities = w.Host.Server.AiIds.Select(id => w.Host.Server.EntityOfPlayer(id)).ToList();
        var before = aiEntities.Select(e => guest.DrawPosition(e)!.Value).ToList();
        w.Run(2);
        for (int i = 0; i < aiEntities.Count; i++)
        {
            var now = guest.DrawPosition(aiEntities[i])!.Value;
            Assert.True(Dist(now, before[i]) > 5, $"AI {i} moved {Dist(now, before[i]):F1} m");
        }
    }

    [Fact]
    public void The_host_page_seat_count_turns_away_extra_people()
    {
        using var w = new World();
        w.Host.Server.PersonSeats = 2; // the host and one guest
        var a = w.JoinViaRelay(Internet);
        w.Run(3);
        var b = w.JoinViaRelay(Internet);
        w.Run(3);
        Assert.Equal(ClientPhase.Ready, a.Phase);
        Assert.Equal(ClientPhase.Denied, b.Phase);
        Assert.Equal(DenyReason.Full, b.Denied);
    }

    [Fact]
    public void A_dropped_person_s_seat_is_held_by_AI_and_reclaimed_with_the_same_character()
    {
        using var w = new World();
        w.Host.Server.SeatHolder = _ => new SandboxAi(w.Land.SizeMetres, 9);
        var (guest, socket) = w.JoinViaRelayWithSocket(Internet, key: 0xC0FFEE);
        w.Run(3);
        int id = guest.ClientId;
        uint entity = guest.Entity;
        int held = 0, reclaimed = 0, left = 0;
        w.Host.Server.SeatHeld += _ => held++;
        w.Host.Server.SeatReclaimed += _ => reclaimed++;
        w.Host.Server.Left += (_, _) => left++;

        // The guest's connection dies with no goodbye.
        socket.Dispose();
        w.Run(7);
        Assert.Equal(1, held);
        Assert.Equal(0, left);
        Assert.Contains(id, w.Host.Server.HeldSeats);
        var held1 = w.Game.VesselState(entity)!.Value.Position;
        w.Run(2);
        Assert.True(Dist(w.Game.VesselState(entity)!.Value.Position, held1) > 5, "the AI drives the held character");

        // They come back with the same player key: same id, same vessel, and the AI steps aside.
        var back = w.JoinViaRelay(Internet, key: 0xC0FFEE);
        w.Run(3);
        Assert.Equal(ClientPhase.Ready, back.Phase);
        Assert.Equal(id, back.ClientId);
        Assert.Equal(entity, back.Entity);
        Assert.Equal(1, reclaimed);
        Assert.Empty(w.Host.Server.HeldSeats);
        Assert.Empty(w.Host.Server.AiIds);
    }

    [Fact]
    public void When_the_host_leaves_every_guest_is_told_and_the_match_ends()
    {
        using var w = new World();
        var a = w.JoinViaRelay(Internet);
        var b = w.JoinViaRelay(Internet);
        w.Run(3);
        w.Host.Dispose();
        w.Run(1);
        Assert.True(w.Host.Closed);
        Assert.All([a, b], c =>
        {
            Assert.Equal(ClientPhase.Disconnected, c.Phase);
            Assert.True(c.HostClosed);
        });
    }

    [Fact]
    public void A_wrong_room_code_is_refused_by_the_relay()
    {
        using var w = new World();
        w.Run(0.5);
        var socket = w.Net.Open(Internet);
        var link = RelayTransport.Join(socket, w.RelaySocket.LocalAddress, w.Code == "AAAAAA" ? "BBBBBB" : "AAAAAA");
        for (int i = 0; i < 120; i++)
        {
            w.Step();
            link.Update(w.Time);
            link.TryReceive(out _, out _);
        }

        Assert.Equal(RelayState.NoRoom, link.State);
        Assert.True(RoomCode.TryParse(w.Code.ToLowerInvariant().Insert(3, "-"), out _));
        Assert.False(RoomCode.TryParse("O0O0O0", out _));
    }

    [Fact]
    public void The_host_s_own_player_never_misses_an_input_and_is_not_corrected_once_settled()
    {
        using var w = new World();
        w.Run(3);
        var local = w.Host.Local!;
        int settled = local.Predictor.Corrections;
        int missed = w.Host.Server.Link(local.ClientId)!.InputsMissed;
        w.Run(20);
        Assert.Equal(ClientPhase.Ready, local.Phase);
        Assert.Equal(settled, local.Predictor.Corrections);
        Assert.Equal(missed, w.Host.Server.Link(local.ClientId)!.InputsMissed);
    }

    private static double Dist(Vec3d a, Vec3d b) => System.Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Z - b.Z) * (a.Z - b.Z)));

    /// <summary>A relay, a host with its own player, and guests that join through the relay, on one virtual network.</summary>
    private sealed class World : IDisposable
    {
        private const int Chunks = 8;
        private readonly RelayServer _relay;
        private readonly RelayTransport _hostLink;
        private readonly List<(ClientSession Session, RelayTransport Link)> _guests = [];
        private ulong _nonce = 100;

        public World()
        {
            Net = new SimNetwork(5);
            RelaySocket = Net.Open();
            _relay = new RelayServer(RelaySocket);
            _hostLink = RelayTransport.Host(Net.Open(new LinkConditions(30, 2, 0)), RelaySocket.LocalAddress);
            Land = new SandboxLand(Chunks);
            Game = new SandboxServer(Land);
            Host = new ListenHost(_hostLink, Game);
            var mine = new SandboxLand(Chunks);
            Host.JoinLocal(new Bot(mine, 1), mine, playerKey: 1);
            while (_hostLink.State != RelayState.Open)
            {
                Step();
            }
        }

        public SimNetwork Net { get; }

        public SimSocket RelaySocket { get; }

        public SandboxLand Land { get; }

        public SandboxServer Game { get; }

        public ListenHost Host { get; }

        public string Code => _hostLink.Code;

        public double Time { get; private set; }

        public ClientSession JoinViaRelay(LinkConditions link, ulong key = 0) => JoinViaRelayWithSocket(link, key).Session;

        public (ClientSession Session, SimSocket Socket) JoinViaRelayWithSocket(LinkConditions link, ulong key = 0)
        {
            var socket = Net.Open(link);
            var relayLink = RelayTransport.Join(socket, RelaySocket.LocalAddress, Code, ++_nonce);
            var land = new SandboxLand(Chunks);
            var session = new ClientSession(relayLink, RelayTransport.HostAddress, new Bot(land, (uint)_nonce), land: land, nonce: _nonce) { PlayerKey = key };
            _guests.Add((session, relayLink));
            return (session, socket);
        }

        public void Step()
        {
            Time += Dt;
            Net.Advance(Dt);
            _relay.Update(Time);
            _hostLink.Update(Time);
            Host.RunTick(Time);
            foreach (var (s, l) in _guests)
            {
                l.Update(Time);
                s.RunTick(Time);
            }
        }

        public void Run(double seconds)
        {
            for (int i = 0; i < (int)System.Math.Round(seconds * 120); i++)
            {
                Step();
            }
        }

        public void Dispose() => Host.Dispose();
    }
}
