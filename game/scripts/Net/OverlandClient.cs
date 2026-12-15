using BeforeTheSky.Play;
using BeforeTheSky.Sim;
using Koto.Math;
using Koto.Net.Prediction;
using Koto.Net.Replication;
using Koto.Net.Session;
using Koto.NetPlay;

namespace BeforeTheSky.Net;

/// <summary>Another player's rider as this copy sees it, a little in the past.</summary>
/// <param name="Id">Its entity id.</param>
/// <param name="Seat">Its seat (player id).</param>
/// <param name="P">Position.</param>
/// <param name="Q">Rotation.</param>
/// <param name="V">Velocity.</param>
/// <param name="A">Its packed state (see <see cref="RiderState"/>).</param>
/// <param name="Score">Its score.</param>
public readonly record struct OtherRider(uint Id, int Seat, Vec3d P, Quatd Q, Vec3d V, int A, int Score);

/// <summary>
/// A copy's half of Overland played together. It keeps its own copy of the mission: the land (kept alike by the host's
/// casts, laid in over the same ticks), and one rider, its player's, predicted with exactly the code the host runs for
/// it (<see cref="Mission.Move"/>, which leaves casts to the host). Each predicted tick's rider is kept, so a correction
/// rewinds to it and takes only the host's position, speed and rotation. Foes, posts, marks, shells and the beat are
/// mirrored from what the host replicates, for the view and for the autopilot that drives a copy nobody has focus on.
/// </summary>
public sealed class OverlandClient : IClientGame, IClientBot
{
    private const int Ring = 512;
    private const double NearMetres = 0.3, NearSpeed = 1.0, NearTurn = 0.9986;
    private readonly Overland setup;
    private readonly (uint Tick, Rider? R, EntityState State, ushort Buttons)[] hist = new (uint, Rider?, EntityState, ushort)[Ring];
    private readonly Dictionary<int, Foe> foes = [];
    private readonly List<OtherRider> others = [];
    private Bot bot = new();
    private uint newest;
    private int lastSeed;
    private bool wasOver;

    /// <summary>A copy of the mission a scene's <see cref="Overland"/> sets up.</summary>
    /// <param name="setup">The scene's settings (the host's are the same).</param>
    public OverlandClient(Overland setup)
    {
        this.setup = setup;
        Land = new OverlandLand(Sim.Land.Flat(0), host: false) { OnReset = seed => Rebuild(seed, keepHeights: false) };
        Rebuild(setup.Seed, keepHeights: false);
    }

    /// <summary>This copy's mission: the land, the mirrored world, and its own rider.</summary>
    public Mission M => Session.M;

    /// <summary>The mission as the view draws it.</summary>
    public OverlandSession Session { get; private set; } = null!;

    /// <summary>This copy's land, for the net layer.</summary>
    public OverlandLand Land { get; }

    /// <summary>The other riders, as of the last <see cref="Mirror"/>.</summary>
    public IReadOnlyList<OtherRider> Others => others;

    /// <summary>Missions this copy has seen, this one included.</summary>
    public int Runs { get; private set; }

    /// <inheritdoc/>
    public PlayerInput Sample(uint tick, ClientSession client) => new(tick, 0, 0, 0, 0, 0, (long)System.Math.Round(client.ViewTick * 256));

    /// <inheritdoc/>
    public void Tick(uint tick, ClientSession client)
    {
        M.Land.Step(OverlandServer.Dt);
        M.Tick = tick;
        Mirror(client);
    }

    /// <inheritdoc/>
    public EntityState Predict(EntityState state, PlayerInput input)
    {
        uint prev = input.Tick - 1;
        var h = hist[prev % Ring];
        bool have = h.Tick == prev && h.R is not null;
        Rider r = have ? h.R!.Clone() : Fresh(state);
        if (!have || h.State != state)
        {
            Adopt(r, state);
        }

        M.Restore(r);
        bool live = input.Tick > newest;
        int events = M.Events.Count;
        if (!r.Down && !M.Over)
        {
            M.Move(NetInput.Decode(input, have ? h.Buttons : (ushort)0), OverlandServer.Dt, predicting: true);
        }

        M.Sync();
        if (live)
        {
            // the player sees each predicted tick's events once (a replay after a correction does not show them again)
            newest = input.Tick;
            for (int i = events; i < M.Events.Count; i++)
            {
                Session.Feed.Add(M.Events[i]);
                Session.FeedCount++;
            }

            if (Session.Feed.Count > 512)
            {
                Session.Feed.RemoveRange(0, Session.Feed.Count - 512);
            }
        }

        M.Events.Clear();
        EntityState after = RiderState.Of(r, state.Id);
        hist[input.Tick % Ring] = (input.Tick, r.Clone(), after, input.Buttons);
        return after;
    }

    /// <inheritdoc/>
    public bool Same(EntityState predicted, EntityState server)
    {
        if (predicted.Kind != server.Kind || RiderState.Down(predicted.A) != RiderState.Down(server.A)
            || System.Math.Abs(RiderState.Hull(predicted.A) - RiderState.Hull(server.A)) > 0.5)
        {
            return false;
        }

        // a craft has more to it than the wire carries (its spin, its wheels): close is the same
        return (predicted.Position - server.Position).Length <= NearMetres
            && (predicted.Velocity - server.Velocity).Length <= NearSpeed
            && System.Math.Abs(Dot(predicted.Rotation, server.Rotation)) >= NearTurn;
    }

    /// <inheritdoc/>
    public PlayerInput Drive(uint tick, ClientSession client)
    {
        long view = (long)System.Math.Round(client.ViewTick * 256);
        if (M.Over || client.Predictor.Current.Id == 0 || M.Current is not { Down: false })
        {
            return new PlayerInput(tick, 0, 0, 0, 0, 0, view);
        }

        MissionInput mi = bot.Input(M, OverlandServer.Dt);
        return NetInput.Encode(mi, tick, view);
    }

    /// <summary>Bring the mirrored world up to what the host last sent, drawn a little in the past.</summary>
    /// <param name="client">The copy's session.</param>
    public void Mirror(ClientSession client)
    {
        double at = client.ViewTick;
        others.Clear();
        M.Zones.Clear();
        M.Shells.Clear();
        var seen = new HashSet<int>();
        EntityState? info = null;
        foreach ((uint id, Interpolator ip) in client.Remote)
        {
            EntityState s = ip.Latest;
            switch (s.Kind)
            {
                case RiderState.Kind:
                    others.Add(new OtherRider(id, RiderState.SeatOf(id), ip.PositionAt(at), ip.RotationAt(at), s.Velocity, s.A, s.B));
                    break;
                case WorldState.FoeKind:
                    {
                        Foe f = FoeOf(s.B, s.A);
                        Vec3d p = ip.PositionAt(at);
                        Vec3d fwd = ip.RotationAt(at).Rotate(Vec3d.Forward);
                        f.X = p.X;
                        f.Y = p.Y;
                        f.Z = p.Z;
                        f.Yaw = System.Math.Atan2(fwd.X, fwd.Z);
                        f.Vx = s.Velocity.X;
                        f.Vz = s.Velocity.Z;
                        f.MaxHp = 255;
                        f.Hp = (s.A >> 8) & 255;
                        f.Rage = ((s.A >> 16) & 1) != 0;
                        f.Elite = ((s.A >> 17) & 1) != 0 ? f.Elite ?? "elite" : null;
                        f.Still = (s.A >> 18) & 1;
                        f.Alive = true;
                        seen.Add(f.Id);
                        break;
                    }

                case WorldState.PostKind:
                    {
                        Post? p = M.Posts.Find(x => x.Id == s.B);
                        if (p is null)
                        {
                            p = new Post { Id = s.B, Kind = WorldState.PostKinds[System.Math.Min(WorldState.PostKinds.Length - 1, s.A & 255)], X = s.Position.X, Z = s.Position.Z };
                            M.Posts.Add(p);
                        }

                        p.Lit = ((s.A >> 8) & 1) != 0;
                        break;
                    }

                case WorldState.ZoneKind_:
                    M.Zones.Add(new Zone
                    {
                        Id = (int)(id - 0x30000u),
                        By = s.B,
                        Kind = (ZoneKind)((s.A >> 16) & 255),
                        X = s.Position.X,
                        Z = s.Position.Z,
                        R = (s.A & 65535) / 100.0,
                        Planted = ((s.A >> 24) & 1) != 0,
                        Follows = ((s.A >> 25) & 1) != 0,
                    });
                    break;
                case WorldState.ShellKind:
                    {
                        double flight = System.Math.Max(0.05, s.Velocity.Y);
                        M.Shells.Add(new Shell
                        {
                            Id = (int)(id - 0x40000u),
                            X = s.Position.X,
                            Z = s.Position.Z,
                            Fy = s.Position.Y,
                            Fx = s.Velocity.X,
                            Fz = s.Velocity.Z,
                            At = flight,
                            T = System.Math.Max(0, flight - (s.B / 1000.0)),
                            R = s.A / 100.0,
                        });
                        break;
                    }

                case WorldState.InfoKind:
                    info = s;
                    break;
                default:
                    break;
            }
        }

        foreach (Foe f in M.Foes)
        {
            if (!seen.Contains(f.Id))
            {
                f.Alive = false;
            }
        }

        if (info is EntityState i)
        {
            Info(i);
        }

        if (client.Own is EntityState own && M.Current is Rider me)
        {
            // what only the host knows: hull after a hit, the score, the dice left
            me.Score = own.B;
            M.Score = own.B;
        }
    }

    private void Info(EntityState s)
    {
        if (s.B != M.Seed && s.B != lastSeed)
        {
            // joined while the host plays a later mission: its land came with the join, so keep it
            Rebuild(s.B, keepHeights: true);
        }

        lastSeed = s.B;
        bool over = (s.A & 1) != 0;
        M.Over = over;
        M.Won = ((s.A >> 1) & 1) != 0;
        M.Why = (EndReason)((s.A >> 2) & 15);
        M.Beat.T = s.Vx / 1000.0;
        M.Beat.N = s.Vy;
        M.Clock = s.Vz / 10.0;
        for (int i = 0; i < M.Spires.Count && i < 32; i++)
        {
            M.Spires[i].Up = ((s.Rot >> i) & 1) != 0;
        }

        for (int i = 0; i < M.Pods.Count && i < 32; i++)
        {
            M.Pods[i].Up = ((s.Rot >> (32 + i)) & 1) != 0;
        }

        if (over && !wasOver)
        {
            Session.EndT = 0;
        }

        Session.EndT += over ? OverlandServer.Dt : 0;
        wasOver = over;
    }

    private static double Dot(Quatd a, Quatd b) => (a.X * b.X) + (a.Y * b.Y) + (a.Z * b.Z) + (a.W * b.W);

    private Foe FoeOf(int id, int a)
    {
        if (!foes.TryGetValue(id, out Foe? f))
        {
            f = M.Foes.Find(x => x.Id == id);
            if (f is null)
            {
                f = new Foe { Id = id, Type = (FoeType)(a & 255) };
                M.Foes.Add(f);
            }

            foes[id] = f;
        }

        return f;
    }

    private Rider Fresh(EntityState state)
    {
        Rider r = (M.Current ?? M.Riders![0]).Clone();
        string vehicle = RiderState.Vehicle(state.A);
        r.Vehicle = vehicle;
        r.Pilot = RiderState.PilotOf(state.A);
        Vec3d fwd = state.Rotation.Rotate(Vec3d.Forward);
        r.Craft = Craft.Make(CraftSpec.Of(vehicle), state.Position, System.Math.Atan2(fwd.X, fwd.Z));
        return r;
    }

    private static void Adopt(Rider r, EntityState s)
    {
        string vehicle = RiderState.Vehicle(s.A);
        if (vehicle != r.Vehicle)
        {
            Vec3d fwd = s.Rotation.Rotate(Vec3d.Forward);
            r.Vehicle = vehicle;
            r.Craft = Craft.Make(CraftSpec.Of(vehicle), s.Position, System.Math.Atan2(fwd.X, fwd.Z));
        }

        r.Pilot = RiderState.PilotOf(s.A);
        r.Craft.P = s.Position;
        r.Craft.V = s.Velocity;
        r.Craft.Q = s.Rotation;
        r.Hull = RiderState.Hull(s.A);
        r.MaxHull = System.Math.Max(r.MaxHull, r.Hull);
        r.Hops = RiderState.Hops(s.A);
        r.Down = RiderState.Down(s.A);
        r.Score = s.B;
        int dice = RiderState.BoostDice(s.A);
        r.Mint.RemoveAll(static m => m.D == 'A');
        r.Held.RemoveAll(static d => d == 'A');
        for (int i = 0; i < dice; i++)
        {
            r.Held.Add('A');
        }
    }

    private void Rebuild(int seed, bool keepHeights)
    {
        Mission? old = Session?.M;
        Mission m = Mission.Together(new MissionOptions { Seed = seed, Tier = setup.Tier, Pilot = setup.Pilot, Vehicle = setup.Vehicle, Kind = setup.Kind });
        m.Join(0, setup.Pilot, setup.Vehicle);
        if (keepHeights && old is not null)
        {
            m.Land.Hts = old.Land.Hts;
            m.Land.Casts = old.Land.Casts;
        }

        Land.World = m.Land;
        Runs++;
        Session = new OverlandSession { M = m, Runs = Runs, Shape = new ShapePowers(), DayLength = System.Math.Max(1, m.Clock) };
        Array.Clear(hist);
        foes.Clear();
        bot = new Bot();
        lastSeed = seed;
        wasOver = false;
    }
}
