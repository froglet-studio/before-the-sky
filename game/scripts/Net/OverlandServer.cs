using BeforeTheSky.Play;
using BeforeTheSky.Sim;
using Koto.Net.Land;
using Koto.Net.Prediction;
using Koto.Net.Session;

namespace BeforeTheSky.Net;

/// <summary>
/// The host's half of Overland played together: one <see cref="Mission"/> with a rider per player (people and the
/// host's AI alike), stepped with everyone's input each 120 Hz tick. Every cast the mission makes is rounded to what
/// the wire carries and sent to the others as a land edit. When a mission ends the next starts by itself a few seconds
/// later with the next seed, and every copy is told to make the fresh land.
/// </summary>
public sealed class OverlandServer : IServerGame
{
    /// <summary>The step, seconds.</summary>
    public const double Dt = 1.0 / Koto.Sim.SimLayer.TickHz;

    private static readonly Pilot[] Pilots = [Pilot.Charge, Pilot.Mass, Pilot.Space, Pilot.Time];
    private readonly Overland setup;
    private readonly OverlandLand land;
    private readonly Dictionary<int, ushort> held = [];
    private readonly Dictionary<int, MissionInput> aiInput = [];
    private readonly Dictionary<int, MissionInput> inputs = [];
    private readonly Dictionary<int, (Pilot Pilot, string? Vehicle)> chosen = [];
    private readonly List<LandCast> casts = [];
    private double endT;
    private int nextPilot = 1;
    private bool hostChosen;

    /// <summary>Host the mission a scene's <see cref="Overland"/> sets up.</summary>
    /// <param name="setup">Seed, tier, the host's pilot and vehicle, and the kind.</param>
    public OverlandServer(Overland setup)
    {
        this.setup = setup;
        M = NewMission(setup.Seed);
        land = new OverlandLand(M.Land, host: true);
    }

    /// <summary>The mission being played.</summary>
    public Mission M { get; private set; }

    /// <summary>Missions played so far, this one included.</summary>
    public int Runs { get; private set; } = 1;

    /// <summary>Casts sent to the other copies so far.</summary>
    public long CastsSent { get; private set; }

    /// <inheritdoc/>
    public IChunkWorld? Land => land;

    /// <inheritdoc/>
    public uint OnJoin(int clientId)
    {
        if (M.RiderOf(clientId) is null)
        {
            if (!chosen.TryGetValue(clientId, out var pick))
            {
                // the first person (the host's own player) takes the scene's pilot and vehicle; everyone else, AI too,
                // the next pilot in turn, in that pilot's own vehicle
                if (clientId > 0 && !hostChosen)
                {
                    hostChosen = true;
                    pick = (setup.Pilot, setup.Vehicle);
                }
                else
                {
                    pick = (Pilots[(Array.IndexOf(Pilots, setup.Pilot) + nextPilot++) % Pilots.Length], null);
                }

                chosen[clientId] = pick;
            }

            M.Join(clientId, pick.Pilot, pick.Vehicle);
        }

        return RiderState.IdOf(clientId);
    }

    /// <inheritdoc/>
    public void OnLeave(int clientId)
    {
        M.Leave(clientId);
        held.Remove(clientId);
        aiInput.Remove(clientId);
    }

    /// <summary>An AI rider's input for the coming tick, given whole (no wire rounding, no missed presses).</summary>
    /// <param name="seat">Its seat.</param>
    /// <param name="input">The input.</param>
    public void Drive(int seat, MissionInput input) => aiInput[seat] = input;

    /// <inheritdoc/>
    public void Step(ServerTick tick)
    {
        if (M.Over)
        {
            endT += Dt;
            if (endT >= OverlandSystem.NextAfter)
            {
                Next(tick);
            }

            return;
        }

        inputs.Clear();
        foreach (int id in tick.Clients)
        {
            PlayerInput pi = tick.InputOf(id);
            ushort before = held.GetValueOrDefault(id);
            held[id] = pi.Buttons;
            inputs[id] = aiInput.Remove(id, out MissionInput? mi) ? mi : NetInput.Decode(pi, before);
        }

        M.StepTogether(seat => inputs.TryGetValue(seat, out MissionInput? x) ? x : null, Dt);
        Flush(tick);
        if (M.Over)
        {
            endT = 0;
        }
    }

    /// <inheritdoc/>
    public void Collect(List<ReplicatedEntity> into)
    {
        M.Sync();
        foreach (Rider r in M.Riders!)
        {
            into.Add(new ReplicatedEntity(RiderState.Of(r, RiderState.IdOf(r.Seat)), 4));
        }

        foreach (Foe f in M.Foes)
        {
            if (f.Alive)
            {
                into.Add(new ReplicatedEntity(WorldState.Foe(f), f.Def.Boss ? 2 : 1));
            }
        }

        foreach (Post p in M.Posts)
        {
            into.Add(new ReplicatedEntity(WorldState.Post(p, M.Land.H(p.X, p.Z)), 0.5f));
        }

        foreach (Zone z in M.Zones)
        {
            into.Add(new ReplicatedEntity(WorldState.Zone(z, M.Land.H(z.X, z.Z)), 2));
        }

        foreach (Shell s in M.Shells)
        {
            into.Add(new ReplicatedEntity(WorldState.Shell(s), 2));
        }

        into.Add(new ReplicatedEntity(WorldState.Info(M), 3));
    }

    /// <inheritdoc/>
    public bool AllowEdit(int clientId, in EditCommand edit) => false;

    private Mission NewMission(int seed)
    {
        Mission m = Mission.Together(new MissionOptions { Seed = seed, Tier = setup.Tier, Pilot = setup.Pilot, Vehicle = setup.Vehicle, Kind = setup.Kind });
        m.Land.OnCast = c =>
        {
            // what every copy lays in: the cast as the wire carries it
            NetCast.Round(c);
            casts.Add(c);
        };
        return m;
    }

    private void Flush(ServerTick tick)
    {
        foreach (LandCast c in casts)
        {
            tick.Edit(NetCast.Encode(c));
            CastsSent++;
        }

        casts.Clear();
    }

    private void Next(ServerTick tick)
    {
        Runs++;
        int seed = setup.Seed + Runs - 1;
        var seats = M.Riders!.ConvertAll(static r => r.Seat);
        casts.Clear();
        M = NewMission(seed);
        foreach (int seat in seats)
        {
            (Pilot pilot, string? vehicle) = chosen[seat];
            M.Join(seat, pilot, vehicle);
        }

        land.World = M.Land;
        endT = 0;
        tick.Edit(NetCast.Reset(seed));
    }
}

/// <summary>An AI rider: the prototype's autopilot, driving its rider on the host.</summary>
/// <param name="server">The host's game.</param>
public sealed class OverlandAi(OverlandServer server) : IAiPilot
{
    private Bot bot = new();
    private Mission? playing;

    /// <inheritdoc/>
    public PlayerInput Think(AiView view)
    {
        Mission m = server.M;
        if (view.Self.Id == 0 || m.Over)
        {
            return default;
        }

        int seat = RiderState.SeatOf(view.Self.Id);
        if (m.RiderOf(seat) is not Rider r || r.Down)
        {
            return default;
        }

        if (!ReferenceEquals(playing, m))
        {
            // a fresh mission: a fresh autopilot, with nothing remembered from the last
            playing = m;
            bot = new Bot();
        }

        m.Use(r);
        MissionInput mi = bot.Input(m, OverlandServer.Dt);
        server.Drive(seat, mi);
        return NetInput.Encode(mi, view.Tick);
    }
}
