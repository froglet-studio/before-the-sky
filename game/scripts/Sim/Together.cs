using Koto.Math;
using static Koto.Math.KMath;

namespace BeforeTheSky.Sim;

#pragma warning disable CS1591 // A rider's fields are the mission's own per-player fields, one for one (see Mission.cs).

/// <summary>
/// One player's own share of a mission played together: their craft, hull, dice, gun, combo and the rest of what the
/// single-player mission keeps for its one driver. The land, foes, posts, the beat and the clock stay the mission's,
/// shared by every rider.
/// </summary>
public sealed class Rider
{
    /// <summary>Who this is: the seat's number, stable for the whole mission.</summary>
    public int Seat;

    public Pilot Pilot;
    public string Vehicle = "buggy";
    public Craft Craft = null!;
    public double Hull, MaxHull;
    public Build Build = new();
    public Ranks Ranks = new();
    public int HopsPerBeat;
    public List<char> Held = [];
    public int Pool = 15;
    public List<Minted> Mint = [];
    public Stats Stats = new();
    public GunState Gun = new();
    public Combo Combo = new();
    public double Charged, Score, Shards, Od, Tempest, TempestT, Drift, Slam, FlipT, SteerIn, Overload, Draft;
    public int Hops = 1, Stomp;
    public Trick? Trick;
    public List<PastSnap> Past = [];
    public RelicHeld? Borrowed;
    public bool Close;

    /// <summary>Wrecked or sunk, waiting to come back (<see cref="DownT"/> seconds).</summary>
    public bool Down;

    /// <summary>Seconds until a downed rider comes back.</summary>
    public double DownT;

    /// <summary>How many times this rider went down.</summary>
    public int Downs;

    /// <summary>Why the rider last went down.</summary>
    public EndReason DownWhy;

    /// <summary>Where the craft was before this tick's move (rings check the path between).</summary>
    public Vec3d PrevP;

    /// <summary>
    /// A copy to keep: the craft, dice, gun, combo and trick are its own; the stats, build and ranks are shared (a client
    /// keeps one per predicted tick, to rewind to).
    /// </summary>
    public Rider Clone()
    {
        var r = (Rider)MemberwiseClone();
        r.Craft = Craft.Clone();
        r.Held = [.. Held];
        r.Mint = Mint.ConvertAll(static m => new Minted { D = m.D, Until = m.Until });
        r.Gun = new GunState { Heat = Gun.Heat, Cd = Gun.Cd, Over = Gun.Over, Fid = Gun.Fid, Fn = Gun.Fn };
        r.Combo = new Combo { N = Combo.N, T = Combo.T, Best = Combo.Best };
        r.Trick = Trick is null ? null : new Trick { Yaw = Trick.Yaw, Pitch = Trick.Pitch, Roll = Trick.Roll, T = Trick.T };
        r.Past = [];
        return r;
    }
}

/// <summary>
/// A mission played together: one shared world (land, foes, posts, the beat, the clock) and a <see cref="Rider"/> per
/// player. Each tick every rider moves with their own input, then the world steps once, and the beat's marks, posts
/// and foes deal with every rider. Single play (<see cref="Step"/>) is untouched: its code path and its parity traces
/// are exactly as before, and <see cref="Riders"/> stays null.
/// </summary>
/// <remarks>
/// The mission's per-player fields (<see cref="Craft"/>, <see cref="Hull"/>, <see cref="Held"/> ...) hold one rider's
/// state at a time; <see cref="Use"/> swaps a rider in, so every single-player rule runs for that rider unchanged.
/// Foes chase, and mark, whichever rider is nearest. A wreck or a sinking downs only that rider, who comes back at the
/// start after <see cref="RespawnAfter"/> seconds; the mission is lost when night falls or every rider is down at once,
/// and won when the posts are lit. Convoy, rally and survival need one driver, so together they play as posts.
/// </remarks>
public sealed partial class Mission
{
    /// <summary>Seconds a downed rider waits before coming back.</summary>
    public const double RespawnAfter = 5;

    /// <summary>The riders, when played together; null in single play.</summary>
    public List<Rider>? Riders;

    /// <summary>Played together: the seat of the rider each of <see cref="Events"/> happened to (-1: the world's).</summary>
    public List<int> EventSeats = [];

    /// <summary>Where riders start and come back: x, z and the facing yaw.</summary>
    public double[] Start = [256, 256, 0];

    private Rider? on;
    private bool joinedAny;

    /// <summary>The rider whose state the mission's per-player fields hold now, or null.</summary>
    public Rider? Current => on;

    /// <summary>Make a mission to play together. Nobody rides until <see cref="Join"/>.</summary>
    /// <param name="o">The options; the pilot is the first rider's.</param>
    public static Mission Together(MissionOptions o)
    {
        string? kind = o.Kind is "convoy" or "rally" or "survive" ? "posts" : o.Kind;
        var opts = new MissionOptions
        {
            Seed = o.Seed,
            Tier = o.Tier,
            Pilot = o.Pilot,
            Kind = kind,
            Vehicle = o.Vehicle,
            Build = o.Build,
            Hull = o.Hull,
            Leg = o.Leg,
            Boss = o.Boss,
            Weather = o.Weather,
            WeatherGiven = o.WeatherGiven,
            BossType = o.BossType,
            Heat = o.Heat,
            OdStart = o.OdStart,
            ClockBonus = o.ClockBonus,
        };
        Mission m = Make(opts);
        m.Riders = [];
        Vec3d f = m.Craft.Q.Rotate(Vec3d.Forward);
        m.Start = [m.Craft.P.X, m.Craft.P.Z, Atan2(f.X, f.Z)];
        return m;
    }

    /// <summary>A player joins: their rider starts beside the others at the start.</summary>
    /// <param name="seat">Their seat (stable).</param>
    /// <param name="pilot">Their pilot.</param>
    /// <param name="vehicle">Their vehicle, or null for the pilot's own.</param>
    /// <returns>The rider.</returns>
    public Rider Join(int seat, Pilot pilot, string? vehicle = null)
    {
        List<Rider> riders = Riders ?? throw new InvalidOperationException("this mission is played alone: make it with Mission.Together");
        if (riders.Exists(r => r.Seat == seat))
        {
            throw new InvalidOperationException($"seat {seat} already rides");
        }

        string veh = vehicle is not null && Array.IndexOf(CraftSpec.Keys, vehicle) >= 0 ? vehicle : Defs.Vehicle(pilot);
        if (on is not null)
        {
            Keep(on);
        }

        var r = new Rider { Seat = seat };
        if (!joinedAny)
        {
            // the first rider takes the mission's own player: the start, and the dice rolled when it began
            Keep(r);
        }
        else
        {
            r.Build = new Build();
            r.Ranks = r.Build.Ranks;
            r.HopsPerBeat = r.Build.Hops;
            r.Pool = 15;
        }

        joinedAny = true;
        r.Pilot = pilot;
        r.Vehicle = veh;
        r.MaxHull = Defs.Hull(pilot) + r.Build.Hull;
        r.Hull = r.MaxHull;
        r.Craft = SpawnCraft(veh, riders.Count);
        r.PrevP = r.Craft.P;
        Load(r);
        on = r;
        if (riders.Count > 0)
        {
            Roll();
            Keep(r);
        }

        riders.Add(r);
        return r;
    }

    /// <summary>A player leaves: their rider is gone.</summary>
    /// <param name="seat">Their seat.</param>
    /// <returns>Whether they were riding.</returns>
    public bool Leave(int seat)
    {
        Rider? r = Riders?.Find(x => x.Seat == seat);
        if (r is null)
        {
            return false;
        }

        if (on == r)
        {
            on = null;
        }

        Riders!.Remove(r);
        if (on is null && Riders.Count > 0)
        {
            Load(Riders[0]);
            on = Riders[0];
        }

        return true;
    }

    /// <summary>The rider in a seat, or null.</summary>
    /// <param name="seat">The seat.</param>
    public Rider? RiderOf(int seat)
    {
        if (on is not null)
        {
            Keep(on);
        }

        return Riders?.Find(x => x.Seat == seat);
    }

    /// <summary>Write the per-player fields back to the rider in use: do it before reading or changing a rider directly.</summary>
    public void Sync()
    {
        if (on is not null)
        {
            Keep(on);
        }
    }

    /// <summary>Read the rider in use back into the per-player fields: do it after changing that rider directly.</summary>
    public void Reload()
    {
        if (on is not null)
        {
            Load(on);
        }
    }

    /// <summary>Hurt a seat's rider, as a hit would: at no hull left they go down (the mission is lost when everyone is).</summary>
    /// <param name="seat">The seat.</param>
    /// <param name="n">The damage.</param>
    public void Hurt(int seat, double n)
    {
        if (RiderOf(seat) is Rider r && !r.Down)
        {
            Use(r);
            HurtCraft(n);
            Sync();
        }
    }

    /// <summary>Put another state of a seat's rider in its place and use it (a client rewinding its own prediction).</summary>
    /// <param name="r">The rider's state; its seat must ride.</param>
    public void Restore(Rider r)
    {
        List<Rider> riders = Riders ?? throw new InvalidOperationException("this mission is played alone");
        int i = riders.FindIndex(x => x.Seat == r.Seat);
        if (i < 0)
        {
            throw new InvalidOperationException($"seat {r.Seat} does not ride");
        }

        if (on == riders[i])
        {
            on = null;
        }

        riders[i] = r;
        Load(r);
        on = r;
    }

    /// <summary>Make a rider's state the mission's per-player state, so the single-player rules run for them.</summary>
    /// <param name="r">The rider.</param>
    public void Use(Rider r)
    {
        if (on == r)
        {
            return;
        }

        if (on is not null)
        {
            Keep(on);
        }

        Load(r);
        on = r;
    }

    /// <summary>
    /// A rider's own move for one step: the button (hop, boost, right, or any cast), the craft, its glide and tricks,
    /// righting itself and the drift turbo. A client predicting its own craft runs exactly this, with
    /// <paramref name="predicting"/> set (casts are left to the host, whose land changes reach the client as edits).
    /// </summary>
    /// <param name="input">The rider's input.</param>
    /// <param name="dt">The step, seconds.</param>
    /// <param name="predicting">Only the moves a client can predict: hop, boost and right.</param>
    public void Move(MissionInput input, double dt, bool predicting = false)
    {
        SteerIn = input.Steer;
        if (input.Act is string a && (!predicting || a is "hop" or "boost" or "right"))
        {
            Act(a);
        }

        Craft c = Craft;
        if (on is not null)
        {
            on.PrevP = c.P;
        }

        c.Step(Land, new CraftInput { Throttle = input.Throttle, Steer = input.Steer, Pitch = input.Pitch, Handbrake = input.Handbrake, Boost = input.Boost }, dt);
        StepGlide(c, dt);
        StepTricks(dt);
        FlipT = c.Flipped && Hypot(c.V.X, c.V.Z) < 4 ? FlipT + dt : 0;
        if (FlipT > 1.2)
        {
            c.Right(Land);
            FlipT = 0;
            Emit(EventKind.Righted);
        }

        DriftTurbo(input, dt);
        if (Slam > 0 && c.Air == 0 && Trick is null)
        {
            Slam = Max(0, Slam - dt);
        }
    }

    /// <summary>Advance a mission played together one step.</summary>
    /// <param name="inputOf">Each rider's input, by seat (null: none this step).</param>
    /// <param name="dt">The step, seconds.</param>
    public Mission StepTogether(Func<int, MissionInput?> inputOf, double dt)
    {
        List<Rider> riders = Riders ?? throw new InvalidOperationException("this mission is played alone: use Step");
        Events = [];
        EventSeats = [];
        if (Over || riders.Count == 0)
        {
            return this;
        }

        T += dt;
        Tick++;
        foreach (Rider r in riders)
        {
            Use(r);
            if (r.Down)
            {
                r.DownT -= dt;
                if (r.DownT <= 0)
                {
                    Respawn(r);
                }

                continue;
            }

            Move(inputOf(r.Seat) ?? new MissionInput(), dt);
        }

        Land.Step(dt);
        foreach (Rider r in riders)
        {
            if (r.Down)
            {
                continue;
            }

            Use(r);
            StepRings(r.PrevP);
            StepDraft(dt);
            if (Craft.Glide > 0 && Craft.Air > 0)
            {
                Stats.Glide += dt;
            }

            StepPads();
            StepSpires();
            StepRelics(dt);
            StepPods();
            if (Craft.Air > 0)
            {
                Stats.Air += dt;
            }
        }

        Use(Runner());
        StepFoes(dt);
        foreach (Rider r in riders)
        {
            if (r.Down || Over)
            {
                continue;
            }

            Use(r);
            Collide();
            FireGun(dt);
            Goals();
            StepTempest(dt);
            if (Combo.T > 0)
            {
                Combo.T = Max(0, Combo.T - dt);
                if (Combo.T == 0)
                {
                    if (Combo.N >= 3)
                    {
                        Emit(EventKind.ComboEnd, 0, 0, 0, Combo.N);
                    }

                    Combo.N = 0;
                }
            }

            Charged = Max(0, Charged - dt);
            Overload = Max(0, Overload - dt);
            if (Tick % 30 == 0)
            {
                Craft c = Craft;
                Past.Add(new PastSnap { P = c.P, V = c.V, Q = c.Q, Hull = Hull });
                if (Past.Count > 17)
                {
                    Past.RemoveAt(0);
                }
            }
        }

        if (Over)
        {
            return this;
        }

        BeatTogether(dt);
        foreach (Rider r in riders)
        {
            if (!r.Down && !Over && r.Craft.P.Y < Land.Water - 6)
            {
                Use(r);
                End(false, EndReason.Sank);
            }
        }

        return this;
    }

    /// <summary>The rider who runs the world's share of a step: the first one riding, else the first.</summary>
    private Rider Runner()
    {
        foreach (Rider r in Riders!)
        {
            if (!r.Down)
            {
                return r;
            }
        }

        return Riders![0];
    }

    /// <summary>The craft a foe goes after: the nearest rider's, or the one craft in single play.</summary>
    public Craft TargetOf(Foe f)
    {
        if (Riders is null)
        {
            return Craft;
        }

        Craft? best = null;
        double bestD = double.PositiveInfinity;
        foreach (Rider r in Riders)
        {
            if (r.Down)
            {
                continue;
            }

            double d = Hypot(r.Craft.P.X - f.X, r.Craft.P.Z - f.Z);
            if (d < bestD)
            {
                bestD = d;
                best = r.Craft;
            }
        }

        return best ?? Craft;
    }

    private void StepTempest(double dt)
    {
        if (Tempest <= 0)
        {
            return;
        }

        Tempest = Max(0, Tempest - dt);
        TempestT -= dt;
        if (TempestT > 0)
        {
            return;
        }

        TempestT = 1.0 / 3;
        double cx = Craft.P.X;
        double cz = Craft.P.Z;
        List<Foe> live = Foes.FindAll(f => f.Alive && Hypot(f.X - cx, f.Z - cz) < 60);
        if (live.Count > 0)
        {
            Foe f = live[(int)Floor(Rand(Stream.Foes) * live.Count)];
            Emit(EventKind.Strike, f.X, f.Y, f.Z, 0, f.Id);
            HurtFoe(f, 3 * (f.Still != 0 ? 2 : 1), "od");
        }
    }

    private void BeatTogether(double dt)
    {
        BeatState b = Beat;
        double before = b.T / Defs.Beat;
        b.T += dt;
        double now = b.T / Defs.Beat;
        Use(Runner());
        if (before < 0.3 && now >= 0.3)
        {
            for (int fi = 0; fi < Foes.Count; fi++)
            {
                Foe f = Foes[fi];
                if (f.Alive && f.Plan is null)
                {
                    PlanFoe(f);
                }
            }

            StepWeather();
        }

        foreach (Zone zn in Zones)
        {
            Foe? f = FindFoe(zn.By);
            if (zn.Kind == ZoneKind.Heavy)
            {
                if (f is not null && !b.Planted)
                {
                    zn.X = f.X;
                    zn.Z = f.Z;
                }

                continue;
            }

            if (!zn.Follows || b.Planted)
            {
                continue;
            }

            // a following mark tracks the rider its foe is after
            Craft c = f is not null ? TargetOf(f) : NearestCraft(zn.X, zn.Z);
            zn.X += (c.P.X + (c.V.X * 1.2) - zn.X) * Min(1, dt * 1.6);
            zn.Z += (c.P.Z + (c.V.Z * 1.2) - zn.Z) * Min(1, dt * 1.6);
        }

        if (before < Defs.Plant && now >= Defs.Plant)
        {
            b.Planted = true;
            foreach (Zone z in Zones)
            {
                z.Planted = true;
            }

            Emit(EventKind.Plant);
        }

        if (b.T >= Defs.Beat)
        {
            DownbeatTogether();
            if (!Over)
            {
                BeatBeginTogether();
            }
        }
    }

    private Craft NearestCraft(double x, double z)
    {
        Craft best = Craft;
        double bestD = double.PositiveInfinity;
        foreach (Rider r in Riders!)
        {
            double d = Hypot(r.Craft.P.X - x, r.Craft.P.Z - z);
            if (!r.Down && d < bestD)
            {
                bestD = d;
                best = r.Craft;
            }
        }

        return best;
    }

    /// <summary>The downbeat: every other rider takes their marks and lights their posts, then the runner's downbeat
    /// does the world's share (and its own), checks the posts and runs the clock down.</summary>
    private void DownbeatTogether()
    {
        Rider runner = Runner();
        List<Zone> zones = Zones;
        foreach (Rider r in Riders!)
        {
            if (r == runner || r.Down || Over)
            {
                continue;
            }

            Use(r);
            RiderBeat(zones);
        }

        if (Over)
        {
            return;
        }

        Use(runner);
        Downbeat();
    }

    private void RiderBeat(List<Zone> zones)
    {
        Craft c = Craft;
        double above = c.P.Y - Land.H(c.P.X, c.P.Z);
        bool airborne = c.Air > 0.15 && above > 2.0;
        foreach (Zone zn in zones)
        {
            Foe? f = zn.By != 0 ? FindFoe(zn.By) : null;
            if (zn.By != 0 && (f is null || !f.Alive || f.Still != 0))
            {
                continue;
            }

            double d = Hypot(c.P.X - zn.X, c.P.Z - zn.Z);
            bool inside = d < zn.R + 1.2;
            if (!inside && d < zn.R + 4.5 && !Close)
            {
                Close = true;
                Feat(150, 1, "close");
                Emit(EventKind.Close, c.P.X, 0, c.P.Z);
            }

            if (zn.Kind is ZoneKind.Heavy or ZoneKind.BossStomp && inside && !airborne)
            {
                double dx = c.P.X - zn.X;
                double dz = c.P.Z - zn.Z;
                double l = Or(Hypot(dx, dz), 1);
                c.V = new Vec3d(c.V.X + (dx / l * 9), c.V.Y + 7, c.V.Z + (dz / l * 9));
            }

            if (!inside)
            {
                continue;
            }

            if (airborne)
            {
                Stats.Dodged++;
                Feat(200, 1, "dodge");
                Emit(EventKind.Dodge, c.P.X, 0, c.P.Z);
                continue;
            }

            HurtCraft(zn.Dmg);
            if (on is { Down: true })
            {
                return;
            }
        }

        Close = false;
        foreach (Post p in Posts)
        {
            if (p.Lit || p.Kind != "post")
            {
                continue;
            }

            if (Hypot(c.P.X - p.X, c.P.Z - p.Z) < Defs.PostR + Build.Reach)
            {
                p.Lit = true;
                Hull = Min(MaxHull, Hull + 4);
                Feat(500, 1, "post");
                AddShard(2, p.X, p.Z);
                Emit(EventKind.Post, p.X, 0, p.Z, 0, p.Id);
            }
        }
    }

    /// <summary>A new beat: the runner's begins it (the world's share, and their own hops and dice); then every other
    /// rider gets their hops back and rolls.</summary>
    private void BeatBeginTogether()
    {
        Rider runner = Runner();
        Use(runner);
        BeatBegin();
        foreach (Rider r in Riders!)
        {
            if (r == runner)
            {
                continue;
            }

            Use(r);
            Hops = HopsPerBeat != 0 ? HopsPerBeat : 1;
            int n = Beat.N;
            Mint = Mint.FindAll(x => x.Until >= n);
            Roll();
        }
    }

    /// <summary>The rider in use is wrecked or sunk: down until they come back. Everyone down at once loses.</summary>
    private void Downed(EndReason why)
    {
        Rider? r = on;
        if (r is null || r.Down)
        {
            return;
        }

        Keep(r);
        r.Down = true;
        r.DownT = RespawnAfter;
        r.Downs++;
        r.DownWhy = why;
        Emit(EventKind.Lose, Craft.P.X, Craft.P.Y, Craft.P.Z, (int)why);
        if (Riders!.TrueForAll(static x => x.Down))
        {
            Over = true;
            Won = false;
            Why = why;
        }
    }

    private void Respawn(Rider r)
    {
        int index = Riders!.IndexOf(r);
        r.Down = false;
        r.DownT = 0;
        Hull = Max(1, Round(MaxHull * 0.6));
        Craft = SpawnCraft(Vehicle, index);
        Trick = null;
        Drift = 0;
        Slam = 0;
        FlipT = 0;
        Stomp = 0;
        r.PrevP = Craft.P;
        Emit(EventKind.Righted, Craft.P.X, Craft.P.Y, Craft.P.Z);
    }

    /// <summary>A craft at the start, the n-th rider's place in a staggered row behind it.</summary>
    private Craft SpawnCraft(string vehicle, int n)
    {
        double yaw = Start[2];
        double fx = Sin(yaw);
        double fz = Cos(yaw);
        double side = n == 0 ? 0 : ((n + 1) / 2) * 6.5 * (n % 2 == 1 ? 1 : -1);
        double back = n * 2.5;
        double x = Clamp(Start[0] + (fz * side) - (fx * back), 20, Land.Size - 20);
        double z = Clamp(Start[1] - (fx * side) - (fz * back), 20, Land.Size - 20);
        return Craft.Make(CraftSpec.Of(vehicle), new Vec3d(x, Land.H(x, z) + 1.6, z), yaw);
    }

    private void Load(Rider r)
    {
        Pilot = r.Pilot;
        Vehicle = r.Vehicle;
        Craft = r.Craft;
        Hull = r.Hull;
        MaxHull = r.MaxHull;
        Build = r.Build;
        Ranks = r.Ranks;
        HopsPerBeat = r.HopsPerBeat;
        Held = r.Held;
        Pool = r.Pool;
        Mint = r.Mint;
        Stats = r.Stats;
        Gun = r.Gun;
        Combo = r.Combo;
        Charged = r.Charged;
        Score = r.Score;
        Shards = r.Shards;
        Od = r.Od;
        Tempest = r.Tempest;
        TempestT = r.TempestT;
        Drift = r.Drift;
        Slam = r.Slam;
        FlipT = r.FlipT;
        SteerIn = r.SteerIn;
        Overload = r.Overload;
        Draft = r.Draft;
        Hops = r.Hops;
        Stomp = r.Stomp;
        Trick = r.Trick;
        Past = r.Past;
        Borrowed = r.Borrowed;
        Close = r.Close;
    }

    private void Keep(Rider r)
    {
        r.Pilot = Pilot;
        r.Vehicle = Vehicle;
        r.Craft = Craft;
        r.Hull = Hull;
        r.MaxHull = MaxHull;
        r.Build = Build;
        r.Ranks = Ranks;
        r.HopsPerBeat = HopsPerBeat;
        r.Held = Held;
        r.Pool = Pool;
        r.Mint = Mint;
        r.Stats = Stats;
        r.Gun = Gun;
        r.Combo = Combo;
        r.Charged = Charged;
        r.Score = Score;
        r.Shards = Shards;
        r.Od = Od;
        r.Tempest = Tempest;
        r.TempestT = TempestT;
        r.Drift = Drift;
        r.Slam = Slam;
        r.FlipT = FlipT;
        r.SteerIn = SteerIn;
        r.Overload = Overload;
        r.Draft = Draft;
        r.Hops = Hops;
        r.Stomp = Stomp;
        r.Trick = Trick;
        r.Past = Past;
        r.Borrowed = Borrowed;
        r.Close = Close;
    }
}
