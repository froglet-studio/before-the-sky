using Koto.Math;

namespace Koto.World.Regions;

/// <summary>A simulated body as region servers pass it around: a stable id and its double-precision state.</summary>
public readonly record struct BodyState(int Id, Vec3d Position, Vec3d Velocity);

/// <summary>
/// A spike of seamless server regions: one server per region, all in one process, talking through a fake network with
/// a fixed one-way latency in ticks. It shows the handoff protocol, not the transport (M6's job).
/// </summary>
/// <remarks>
/// <para>The handoff, for a body owned by A that has gone <see cref="RegionGrid.Hysteresis"/> past the border into B:</para>
/// <list type="number">
/// <item>At tick t0, A picks the handoff tick T = t0 + latency + 1 and sends B a proposal carrying the body's state at
/// t0. (The client is told the same, so it opens its connection to B before T.)</item>
/// <item>B gets it before T, replays the body from t0 to the present with the same deterministic step, and keeps a
/// warm copy stepping in lock-step with A's.</item>
/// <item>A steps the body for the last time at T−1 and sends B that final state. From T, B is the owner and A keeps a
/// read-only ghost.</item>
/// <item>When A's final state arrives, B checks it against its warm copy at T−1. On a mismatch B takes A's state and
/// replays to the present (a correction, counted), so A's word on everything before T stands.</item>
/// </list>
/// <para>Exactly one server steps the body on every tick, with no gap, at any latency.</para>
/// </remarks>
public sealed class RegionCluster
{
    private readonly RegionGrid _grid;
    private readonly int _latency;
    private readonly Func<BodyState, long, BodyState> _step;
    private readonly SortedDictionary<RegionId, Server> _servers = [];
    private readonly List<Message> _wire = [];
    private readonly Dictionary<int, List<RegionId>> _ownersThisTick = [];
    private long _seq;

    /// <summary>Makes a cluster on a grid, with a one-way latency in ticks (at least 1) and the body step every server runs.</summary>
    public RegionCluster(RegionGrid grid, int latencyTicks, Func<BodyState, long, BodyState> step)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(latencyTicks, 1);
        _grid = grid;
        _latency = latencyTicks;
        _step = step;
    }

    /// <summary>The last finished tick.</summary>
    public long Tick { get; private set; }

    /// <summary>Handoffs completed (ownership moved).</summary>
    public int Handoffs { get; private set; }

    /// <summary>Times a new owner's warm copy disagreed with the old owner's final state and was corrected.</summary>
    public int Corrections { get; private set; }

    /// <summary>For bars only: a change applied to a warm copy after each of its steps, to stand in for a desync.</summary>
    public Func<RegionId, long, BodyState, BodyState>? WarmFault { get; set; }

    /// <summary>Called after every tick with each body's authoritative state and the servers that stepped it as owner.</summary>
    /// <remarks>A plain callback, not an event: an event's thread-safe accessors would pull in System.Threading.</remarks>
    public Action<long, BodyState, IReadOnlyList<RegionId>>? Ticked { get; set; }

    /// <summary>Adds a body, owned by the region it starts in.</summary>
    public void Spawn(BodyState body) => ServerFor(_grid.At(body.Position)).Owned[body.Id] = body;

    /// <summary>The region that owns a body now, if any.</summary>
    public RegionId? OwnerOf(int id) => _servers.Where(s => s.Value.Owned.ContainsKey(id)).Select(s => (RegionId?)s.Key).FirstOrDefault();

    /// <summary>The regions holding a read-only ghost of a body now.</summary>
    public IReadOnlyList<RegionId> GhostsOf(int id) => [.. _servers.Where(s => s.Value.Ghosts.ContainsKey(id)).Select(s => s.Key)];

    /// <summary>Runs one tick on every server.</summary>
    public void Step()
    {
        var t = ++Tick;
        Deliver(t);
        _ownersThisTick.Clear();
        var authoritative = new SortedDictionary<int, BodyState>();

        foreach (var (id, server) in _servers.ToList())
        {
            // Take over bodies whose handoff tick has come.
            foreach (var (body, at) in server.Incoming.Where(i => i.Value.At == t).Select(i => (i.Key, i.Value.At)).ToList())
            {
                server.Owned[body] = server.Warm[body];
                server.Warm.Remove(body);
                server.Incoming.Remove(body);
                server.History[body] = new() { [t - 1] = server.Owned[body] };
                Handoffs++;
            }

            foreach (var body in server.Owned.Keys.Order().ToList())
            {
                var next = _step(server.Owned[body], t);
                server.Owned[body] = next;
                Remember(server, body, t, next);
                authoritative[body] = next;
                Owners(body).Add(id);

                foreach (var r in _grid.Interested(next.Position).Where(r => r != id))
                {
                    Send(new Message(t + _latency, id, r, Kind.Ghost, next, t));
                }
            }

            foreach (var body in server.Warm.Keys.Order().ToList())
            {
                var next = _step(server.Warm[body], t);
                server.Warm[body] = WarmFault?.Invoke(id, t, next) ?? next;
                Remember(server, body, t, server.Warm[body]);
            }

            // Hand off: finish the ones due, start new ones.
            foreach (var body in server.Owned.Keys.Order().ToList())
            {
                if (server.Outgoing.TryGetValue(body, out var o))
                {
                    if (o.At == t + 1)
                    {
                        Send(new Message(t + _latency, id, o.To, Kind.Final, server.Owned[body], t));
                        server.Ghosts[body] = server.Owned[body];
                        server.Owned.Remove(body);
                        server.Outgoing.Remove(body);
                        server.History.Remove(body);
                    }

                    continue;
                }

                var to = _grid.NextOwner(id, server.Owned[body].Position);
                if (to != id)
                {
                    var at = t + _latency + 1;
                    server.Outgoing[body] = (to, at);
                    Send(new Message(t + _latency, id, to, Kind.Propose, server.Owned[body], t, at));
                }
            }
        }

        foreach (var (body, state) in authoritative)
        {
            Ticked?.Invoke(t, state, Owners(body));
        }
    }

    private void Deliver(long t)
    {
        foreach (var m in _wire.Where(m => m.Arrive <= t).OrderBy(m => m.Seq).ToList())
        {
            _wire.Remove(m);
            var to = ServerFor(m.To);
            var id = m.Body.Id;
            switch (m.Kind)
            {
                case Kind.Ghost when !to.Owned.ContainsKey(id) && !to.Warm.ContainsKey(id):
                    to.Ghosts[id] = m.Body;
                    break;
                case Kind.Propose:
                    to.Ghosts.Remove(id);
                    to.Incoming[id] = (m.From, m.HandoffAt);
                    to.History[id] = new() { [m.StateTick] = m.Body };
                    to.Warm[id] = Replay(to.History[id], m.Body, m.StateTick, t - 1);
                    break;
                case Kind.Final:
                    Verify(to, m.Body, m.StateTick, t - 1);
                    break;
                default:
                    break;
            }
        }
    }

    // The old owner's final word on tick `at`. If the new owner's copy at that tick differs, take the old owner's and replay.
    private void Verify(Server s, BodyState final, long at, long now)
    {
        var id = final.Id;
        if (s.History.TryGetValue(id, out var h) && h.TryGetValue(at, out var mine) && mine == final)
        {
            return;
        }

        Corrections++;
        s.History[id] = new() { [at] = final };
        var fixedState = Replay(s.History[id], final, at, now);
        if (s.Owned.ContainsKey(id))
        {
            s.Owned[id] = fixedState;
        }
        else
        {
            s.Warm[id] = fixedState;
        }
    }

    private BodyState Replay(Dictionary<long, BodyState> history, BodyState from, long fromTick, long toTick)
    {
        var b = from;
        for (var k = fromTick + 1; k <= toTick; k++)
        {
            b = _step(b, k);
            history[k] = b;
        }

        return b;
    }

    private static void Remember(Server s, int body, long t, BodyState state)
    {
        if (!s.History.TryGetValue(body, out var h))
        {
            return;
        }

        h[t] = state;
        h.Remove(t - 64); // only the recent past is ever verified
    }

    private List<RegionId> Owners(int body)
    {
        if (!_ownersThisTick.TryGetValue(body, out var l))
        {
            l = [];
            _ownersThisTick[body] = l;
        }

        return l;
    }

    private void Send(Message m) => _wire.Add(m with { Seq = ++_seq });

    private Server ServerFor(RegionId r)
    {
        if (!_servers.TryGetValue(r, out var s))
        {
            s = new Server();
            _servers[r] = s;
        }

        return s;
    }

    private enum Kind
    {
        Ghost,
        Propose,
        Final,
    }

    private sealed record Message(long Arrive, RegionId From, RegionId To, Kind Kind, BodyState Body, long StateTick, long HandoffAt = 0, long Seq = 0);

    private sealed class Server
    {
        public readonly Dictionary<int, BodyState> Owned = [];
        public readonly Dictionary<int, BodyState> Warm = [];
        public readonly Dictionary<int, BodyState> Ghosts = [];
        public readonly Dictionary<int, (RegionId From, long At)> Incoming = [];
        public readonly Dictionary<int, (RegionId To, long At)> Outgoing = [];
        public readonly Dictionary<int, Dictionary<long, BodyState>> History = [];
    }
}
