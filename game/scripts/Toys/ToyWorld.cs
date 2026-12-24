using Koto.Math;
using Koto.Physics;
using Koto.Sim;

namespace BeforeTheSky.Toys;

/// <summary>What the player does to the seat they sit in.</summary>
/// <param name="Drive">Forward and back.</param>
/// <param name="Steer">Right and left.</param>
/// <param name="Lift">Up and down.</param>
/// <param name="Act">The action button, held.</param>
/// <param name="Act2">The second button, held.</param>
public readonly record struct Sticks(double Drive = 0, double Steer = 0, double Lift = 0, double Act = 0, double Act2 = 0);

/// <summary>A part in the world.</summary>
public sealed class Piece
{
    /// <summary>What it was made from.</summary>
    public required PartSpec Spec { get; set; }

    /// <summary>Its body.</summary>
    public required Body Body { get; init; }

    /// <summary>The contraption it was put down with, for the shelf's name of it.</summary>
    public string From { get; set; } = "";

    /// <summary>Its signal now.</summary>
    public double Signal { get; internal set; }

    /// <summary>Its clamp as the player has wound it: added to its spec's and the wires'.</summary>
    public double Wound { get; set; }

    /// <summary>The strain it was given this tick.</summary>
    public double Strain { get; internal set; }

    /// <summary>A fan's or lamp's power this tick.</summary>
    public double Power { get; internal set; }

    /// <summary>What wires bring it this tick.</summary>
    public double Input { get; internal set; }

    /// <summary>A lamp's line.</summary>
    public FieldLine? Line { get; internal set; }

    /// <summary>A fan's stream.</summary>
    public Gust? Gust { get; internal set; }

    /// <summary>Ticks since it was made.</summary>
    public long Age { get; internal set; }

    /// <summary>How many times it has rung, dropped or gone off.</summary>
    public int Count { get; internal set; }

    /// <summary>Ticks since it last rang.</summary>
    public int Quiet { get; internal set; } = 100000;

    /// <summary>The hardest knock it has taken, m/s.</summary>
    public double WorstKnock { get; internal set; }

    /// <summary>The rigid clump it is part of (0 for none): parts of a clump never collide.</summary>
    public int Contraption { get; internal set; }

    internal int Batch;
    internal int Poked;
    internal double Wires;
    internal double StrainWires;
    internal double PowerWires;
    internal double Was;
    internal bool On;
    internal Vec3d VelocityWas;
    internal bool Pressed;
    internal bool Driven;
    internal double Rate = 1;
    internal readonly Queue<double> Late = new();
}

/// <summary>A join in the world.</summary>
public sealed class Link
{
    /// <summary>What it was made from.</summary>
    public required JoinSpec Spec { get; set; }

    /// <summary>Its joint.</summary>
    public required Joint Joint { get; init; }

    /// <summary>One part.</summary>
    public required Piece A { get; init; }

    /// <summary>The other, or null for the world.</summary>
    public required Piece? B { get; init; }

    internal double SpeedWires;
    internal double TargetWires;
    internal double ReleaseWires;
}

/// <summary>A wire in the world.</summary>
/// <param name="Spec">What it was made from.</param>
/// <param name="From">The part its signal comes from.</param>
/// <param name="ToPiece">The part it works, or null.</param>
/// <param name="ToLink">The join it works, or null.</param>
public sealed record Wire(WireSpec Spec, Piece From, Piece? ToPiece, Link? ToLink);

/// <summary>Something that happened this tick, for sound and sparks.</summary>
/// <param name="Kind">ring, pop, shatter, stick, snap, drop.</param>
/// <param name="At">Where.</param>
/// <param name="Size">How big, about 1.</param>
public readonly record struct Happening(string Kind, Vec3d At, double Size);

/// <summary>The world's dials: what the player can turn about everything at once.</summary>
public sealed class Dials : IField
{
    /// <summary>Gravity, in g.</summary>
    public double G { get; set; } = 1;

    /// <summary>Wind along +x, m/s.</summary>
    public double Breeze { get; set; }

    /// <inheritdoc/>
    public Vec3d Gravity(Vec3d p) => new(0, -9.81 * G, 0);

    /// <inheritdoc/>
    public Vec3d Wind(Vec3d p) => new(Breeze, 0, 0);
}

/// <summary>
/// The toybox: a physics world with parts, joins and wires in it. It knows nothing of input or drawing. Each tick it
/// reads the parts' signals, sums the wires, works the motors, clamps, fans and lamps, and steps the physics.
/// </summary>
public sealed class ToyWorld
{
    /// <summary>The most parts there may be; the oldest shards go first.</summary>
    public const int MostParts = 700;

    /// <summary>How hard a thing wound heavy pulls on what is near it (<see cref="EnergyLayer.WellPull"/>).</summary>
    public const double WellPull = 0.03;

    /// <summary>What keeps that pull finite close in, metres.</summary>
    public const double WellSoftening = 0.6;

    private readonly List<Piece> pieces = [];
    private readonly List<Link> links = [];
    private readonly List<Wire> wires = [];
    private readonly List<(Body A, Body? B, double Push, Vec3d At)> touches = [];
    private readonly Dictionary<int, Piece> byBody = [];
    private readonly List<Piece> shards = [];
    private readonly int bank;
    private uint dice = 1;
    private int batches;

    /// <summary>A toybox over some land.</summary>
    /// <param name="land">The land, or null for none.</param>
    public ToyWorld(Land? land = null)
    {
        W = new PhysicsWorld(new PhysicsSettings { Field = Dial, Gyroscopic = true, PanelAir = true, AirLift = true, EvenGrowth = true, Clumps = true, EscapeSpeed = 3 });
        if (land is not null)
        {
            W.SetLand(land);
        }

        // a soft knock still bounces: toys click
        W.RestitutionThreshold = 0.2;
        EnergyLayer e = W.Energy;
        e.WellPull = WellPull;
        e.WellSoftening = WellSoftening;

        // tuned for toys: size snaps, so a squeezed block let go is a push; clocks and weights follow a signal closely;
        // and nothing leaks, so a contraption left on a shelf still works
        e.MaxRatePerSecond[(int)Channel.Mass] = 14;
        e.MaxRatePerSecond[(int)Channel.Space] = 14;
        e.MaxRatePerSecond[(int)Channel.Time] = 12;
        e.StrainSmoothing = 0.03;
        for (int c = 0; c < 4; c++)
        {
            e.LeakPerSecond[c] = 0;
        }

        bank = e.AddSource(1e12, 1e12, 1e12, 1e12);
    }

    /// <summary>The physics.</summary>
    public PhysicsWorld W { get; }

    /// <summary>Gravity and wind.</summary>
    public Dials Dial { get; } = new();

    /// <summary>The parts.</summary>
    public IReadOnlyList<Piece> Pieces => pieces;

    /// <summary>The joins.</summary>
    public IReadOnlyList<Link> Links => links;

    /// <summary>The wires.</summary>
    public IReadOnlyList<Wire> Wires => wires;

    /// <summary>What happened this tick.</summary>
    public List<Happening> Happened { get; } = [];

    /// <summary>What the player does to the seat they sit in.</summary>
    public Sticks Sticks { get; set; }

    /// <summary>The seat they sit in; null for none.</summary>
    public Piece? Seat { get; set; }

    /// <summary>The piece on a body.</summary>
    /// <param name="b">The body.</param>
    public Piece? Of(Body b) => byBody.GetValueOrDefault(b.Id);

    /// <summary>The first live piece with a tag.</summary>
    /// <param name="tag">The tag.</param>
    public Piece? Tagged(string tag) => pieces.Find(p => p.Spec.Tag == tag);

    /// <summary>Put a contraption down.</summary>
    /// <param name="print">The blueprint.</param>
    /// <param name="at">Where its origin goes.</param>
    /// <param name="yaw">Which way it faces, radians about up.</param>
    /// <returns>Its pieces, in the blueprint's order.</returns>
    public List<Piece> Put(Blueprint print, Vec3d at, double yaw = 0)
    {
        Quatd turn = Quatd.Yaw(yaw);
        var made = new List<Piece>(print.Parts.Count);
        batches++;
        foreach (PartSpec p in print.Parts)
        {
            Piece m = Make(p, at + turn.Rotate(p.At), QMath.Mul(turn, p.Turn), turn.Rotate(p.Go), turn.Rotate(p.Spin), print.Name);
            m.Batch = batches;
            made.Add(m);
        }

        var joined = new List<Link>(print.Joins.Count);
        foreach (JoinSpec j in print.Joins)
        {
            joined.Add(Tie(j, made[j.A], j.B < 0 ? null : made[j.B], at + turn.Rotate(j.At), at + turn.Rotate(j.To), turn.Rotate(j.Axis), j.Feels < 0 ? null : made[j.Feels]));
        }

        // what is wound at rest starts wound, not on its way there
        foreach (Piece m in made)
        {
            Wind(m, m.Spec.Strain);
            W.Energy.Settle(m.Body);
        }

        foreach (WireSpec w in print.Wires)
        {
            wires.Add(new Wire(w, made[w.From], w.ToJoin ? null : made[w.To], w.ToJoin ? joined[w.To] : null));
        }

        Regroup();
        return made;
    }

    private void Wind(Piece p, double strain)
    {
        if (p.Spec.Holds.AsSpan().ContainsAnyExcept(0.0))
        {
            W.Energy.Clamp(p.Body, strain);
        }

        p.Strain = strain;
    }

    /// <summary>Make one part.</summary>
    private Piece Make(PartSpec p, Vec3d at, Quatd turn, Vec3d go, Vec3d spin, string from)
    {
        PhysMaterial stuff = Stuffs.Of(p.Stuff);
        if (p.Role == Role.Mirror)
        {
            // it turns a line aside and takes none of it
            stuff = stuff with { FieldResponse = 0 };
        }

        Body b = W.AddBody(p.Shape, at, p.Bounce is double back ? stuff with { Restitution = back } : stuff, p.Fixed ? 0 : p.Mass, turn);
        if (p.Shown != 1)
        {
            W.SetSize(b, p.Shown);
        }

        b.Velocity = go;
        b.AngularVelocity = spin;
        b.AirCatch = p.AirCatch;
        var piece = new Piece { Spec = p, Body = b, From = from, VelocityWas = go };
        for (int c = 0; c < 4; c++)
        {
            if (p.Holds[c] > 0)
            {
                W.Energy.Infuse(bank, b, (Channel)c, p.Holds[c]);
            }
        }

        if (p.Role == Role.Lamp)
        {
            piece.Line = W.Energy.Aim(b, Vec3d.Forward, p.Narrow);
        }
        else if (p.Role == Role.Fan)
        {
            piece.Gust = W.Air.Blow(b, Vec3d.Right);
            piece.Gust.Radius = p.Shape.HalfExtents.Y;
            piece.Gust.Spread = p.Tight ? 0.01 : piece.Gust.Spread;
        }
        else if (p.Role == Role.Mirror)
        {
            W.Energy.Mirror(b);
        }

        pieces.Add(piece);
        byBody[b.Id] = piece;
        return piece;
    }

    /// <summary>Make one join between two parts as they stand.</summary>
    /// <param name="j">What to make.</param>
    /// <param name="a">One part.</param>
    /// <param name="b">The other, or null for the world.</param>
    /// <param name="at">Where, world.</param>
    /// <param name="to">The other end, world, for ropes and springs.</param>
    /// <param name="axis">The axis, world.</param>
    /// <param name="feels">The part that reads its stretch.</param>
    public Link Tie(JoinSpec j, Piece a, Piece? b, Vec3d at, Vec3d to, Vec3d axis, Piece? feels = null)
    {
        Body ba = a.Body;
        Body? bb = b?.Body;
        Joint q;
        if (j.Tie is Toys.Tie.Rope or Toys.Tie.Winch or Toys.Tie.Spring or Toys.Tie.Ball)
        {
            Vec3d la = QMath.Scale(ba.Rotation.InverseRotate(at - ba.Position), 1 / ba.SizeScale);
            Vec3d lb = bb is null ? to : QMath.Scale(bb.Rotation.InverseRotate(to - bb.Position), 1 / bb.SizeScale);
            q = W.AddJoint(j.Tie == Toys.Tie.Spring ? JointKind.Link : JointKind.Rope, ba, bb, la, lb);
            if (j.Tie == Toys.Tie.Ball)
            {
                q.RestLength = 0;
            }
            else if (j.Length is double len)
            {
                q.RestLength = len;
            }

            q.Compliance = j.Tie == Toys.Tie.Spring ? 1 / j.Stiffness : j.Tie == Toys.Tie.Ball ? 0 : 2e-6;
        }
        else
        {
            q = W.Connect(j.Tie switch
            {
                Toys.Tie.Weld => JointKind.Fixed,
                Toys.Tie.Hinge => JointKind.Hinge,
                Toys.Tie.Motor or Toys.Tie.Servo => JointKind.Motor,
                _ => JointKind.Slider,
            }, ba, bb, at, axis);
        }

        q.Damping = j.Damping;
        q.BreakForce = j.Break;
        q.CollideConnected = j.Touch;
        switch (j.Tie)
        {
            case Toys.Tie.Hinge:
            case Toys.Tie.Motor:
            case Toys.Tie.Servo:
                q.MinAngle = j.Min;
                q.MaxAngle = j.Max;
                break;
            case Toys.Tie.Slider:
            case Toys.Tie.Piston:
                q.SlideMin = j.Min;
                q.SlideMax = j.Max;
                break;
            case Toys.Tie.Winch:
                q.ReelMin = double.IsInfinity(j.Min) ? 0.3 : j.Min;
                q.ReelMax = double.IsInfinity(j.Max) ? 40 : j.Max;
                q.ReelForce = j.Force > 0 ? j.Force : 5000;
                break;
        }

        q.Firm = true;
        q.MotorTorque = j.Force;
        q.MotorSpeed = j.Speed;
        q.Servo = j.Tie is Toys.Tie.Servo or Toys.Tie.Piston;
        q.Target = j.Target;
        var link = new Link { Spec = j, Joint = q, A = a, B = b };
        links.Add(link);
        if (feels is not null)
        {
            W.Energy.Feel(feels.Body, q, j.FeelGain);
        }

        return link;
    }

    /// <summary>Run a wire between live things.</summary>
    /// <param name="w">What to run.</param>
    /// <param name="from">The part the signal comes from.</param>
    /// <param name="piece">The part it works, or null.</param>
    /// <param name="link">The join it works, or null.</param>
    public Wire Run(WireSpec w, Piece from, Piece? piece, Link? link)
    {
        var wire = new Wire(w, from, piece, link);
        wires.Add(wire);
        return wire;
    }

    /// <summary>Take a wire out.</summary>
    /// <param name="w">The wire.</param>
    public void Cut(Wire w) => wires.Remove(w);

    /// <summary>Take a join out.</summary>
    /// <param name="l">The join.</param>
    public void Cut(Link l)
    {
        W.RemoveJoint(l.Joint);
        Forget(l);
        Regroup();
    }

    private void Forget(Link l)
    {
        links.Remove(l);
        wires.RemoveAll(w => w.ToLink == l);
    }

    /// <summary>Take a part out, with everything on it.</summary>
    /// <param name="p">The part.</param>
    public void Take(Piece p)
    {
        Drop(p);
        Regroup();
    }

    private void Drop(Piece p)
    {
        foreach (Link l in links.FindAll(l => l.A == p || l.B == p))
        {
            Forget(l);
        }

        wires.RemoveAll(w => w.From == p || w.ToPiece == p);
        if (p.Line is FieldLine line)
        {
            W.Energy.Drop(line);
        }

        if (p.Gust is Gust g)
        {
            W.Air.Drop(g);
        }

        W.RemoveBody(p.Body);
        pieces.Remove(p);
        shards.Remove(p);
        byBody.Remove(p.Body.Id);
        if (Seat == p)
        {
            Seat = null;
        }
    }

    /// <summary>Every part joined to a part, however far along (wires count when asked), in the order they were made.</summary>
    /// <param name="p">The part.</param>
    /// <param name="wired">Whether wires hold a contraption together too.</param>
    public List<Piece> Whole(Piece p, bool wired = true)
    {
        var seen = new HashSet<Piece> { p };
        var todo = new Queue<Piece>();
        todo.Enqueue(p);
        void See(Piece? q)
        {
            if (q is not null && seen.Add(q))
            {
                todo.Enqueue(q);
            }
        }

        while (todo.Count > 0)
        {
            Piece now = todo.Dequeue();
            foreach (Link l in links)
            {
                if (l.A == now || l.B == now)
                {
                    See(l.A);
                    See(l.B);
                }
            }

            if (!wired)
            {
                continue;
            }

            foreach (Wire w in wires)
            {
                if (w.From == now || w.ToPiece == now || w.ToLink?.A == now || w.ToLink?.B == now)
                {
                    See(w.From);
                    See(w.ToPiece);
                    See(w.ToLink?.A);
                    See(w.ToLink?.B);
                }
            }
        }

        return pieces.FindAll(seen.Contains);
    }

    /// <summary>
    /// Copy a contraption into a blueprint, as it stands now: its parts where they are, its joins, its wires and every
    /// clamp as wound. Its origin is on the ground under its middle.
    /// </summary>
    /// <param name="p">Any part of it.</param>
    /// <param name="name">What to call it.</param>
    public Blueprint Copy(Piece p, string name)
    {
        List<Piece> whole = Whole(p);
        Vec3d lo = whole[0].Body.Position, hi = lo;
        double floor = double.PositiveInfinity;
        foreach (Piece q in whole)
        {
            Vec3d at = q.Body.Position;
            lo = new Vec3d(KMath.Min(lo.X, at.X), 0, KMath.Min(lo.Z, at.Z));
            hi = new Vec3d(KMath.Max(hi.X, at.X), 0, KMath.Max(hi.Z, at.Z));
            floor = KMath.Min(floor, at.Y - q.Body.BoundRadius);
        }

        var middle = new Vec3d((lo.X + hi.X) / 2, KMath.Max(floor, W.Land?.Surface((lo.X + hi.X) / 2, (lo.Z + hi.Z) / 2) ?? 0), (lo.Z + hi.Z) / 2);
        var print = new Blueprint { Name = name, Blurb = "copied from the world" };
        foreach (Piece q in whole)
        {
            print.Parts.Add(q.Spec with { Shown = q.Body.SizeScale, At = q.Body.Position - middle, Turn = q.Body.Rotation, Strain = KMath.Clamp(q.Spec.Strain + q.Wound, -1, 1), Go = Vec3d.Zero, Spin = Vec3d.Zero });
        }

        var kept = new List<Link>();
        foreach (Link l in links)
        {
            int a = whole.IndexOf(l.A), b = l.B is null ? -1 : whole.IndexOf(l.B);
            if (a < 0)
            {
                continue;
            }

            // a servo or piston copied part way through its reach starts from there, so its rest moves with it
            Joint q = l.Joint;
            double off = l.Spec.Tie == Toys.Tie.Servo || l.Spec.Tie is Toys.Tie.Hinge ? q.Angle : l.Spec.Tie is Toys.Tie.Piston or Toys.Tie.Slider ? q.Offset : 0;
            print.Joins.Add(l.Spec with
            {
                A = a,
                B = b,
                At = q.WorldAnchorA - middle,
                To = q.WorldAnchorB - middle,
                Axis = QMath.Mul(q.A.Rotation, q.FrameA).Rotate(Vec3d.Right),
                Length = l.Spec.Tie is Toys.Tie.Rope or Toys.Tie.Winch or Toys.Tie.Spring ? q.RestLength : null,
                Target = l.Spec.Target - off,
                Min = l.Spec.Min - off,
                Max = l.Spec.Max - off,
                Feels = l.Spec.Feels < 0 ? -1 : FeelsOf(whole, l),
            });
            kept.Add(l);
        }

        foreach (Wire w in wires)
        {
            int from = whole.IndexOf(w.From), to = w.ToLink is null ? whole.IndexOf(w.ToPiece!) : kept.IndexOf(w.ToLink);
            if (from >= 0 && to >= 0)
            {
                print.Wires.Add(w.Spec with { From = from, To = to });
            }
        }

        return print;
    }

    // a felt spring is read by one of the parts it joins, by the way the shelf's are built
    private static int FeelsOf(List<Piece> whole, Link l) =>
        l.B is not null && l.B.Spec.Holds.AsSpan().ContainsAnyExcept(0.0) ? whole.IndexOf(l.B) : whole.IndexOf(l.A);

    /// <summary>Parts stuck fast to each other are one solid thing: they never collide with each other.</summary>
    private void Regroup()
    {
        var root = new Dictionary<Piece, Piece>();
        Piece Find(Piece p)
        {
            while (root.TryGetValue(p, out Piece? up))
            {
                p = up;
            }

            return p;
        }

        foreach (Link l in links)
        {
            if (l.Spec.Tie == Toys.Tie.Weld && l.B is not null && Find(l.A) is Piece a && Find(l.B) is Piece b && a != b)
            {
                root[b] = a;
            }
        }

        // parts marked clear of each other, of one contraption, count as one thing for this too
        var clear = new Dictionary<(int, int), Piece>();
        foreach (Piece p in pieces)
        {
            p.Contraption = 0;
            p.Body.Group = 0;
            if (p.Spec.Clear > 0 && !clear.TryAdd((p.Batch, p.Spec.Clear), p) && Find(clear[(p.Batch, p.Spec.Clear)]) is Piece a && Find(p) is Piece b && a != b)
            {
                root[b] = a;
            }
        }

        foreach (Piece p in pieces)
        {
            Piece r = Find(p);
            if (r != p)
            {
                r.Contraption = r.Body.Id + 1;
                p.Contraption = r.Body.Id + 1;
            }
        }

        foreach (Piece p in pieces)
        {
            p.Body.Group = p.Contraption;
        }
    }

    /// <summary>
    /// Poke a thing with a finger. If what it is part of has a seat or a pad, that goes down for half a second, as if someone
    /// had pressed it; a popper goes off; a bell rings; anything loose gets a flick.
    /// </summary>
    /// <param name="p">What the finger is on.</param>
    /// <param name="way">Which way it pokes (unit).</param>
    /// <param name="at">Where, world.</param>
    public void Poke(Piece p, Vec3d way, Vec3d at)
    {
        bool worked = false;
        foreach (Piece q in Whole(p))
        {
            if (q.Spec.Role is Role.Seat or Role.Pad)
            {
                q.Poked = 60;
                q.Body.Wake();
                worked = true;
            }
        }

        Happened.Add(new Happening("poke", at, 0.3));
        if (p.Spec.Role == Role.Popper)
        {
            Pop(p);
            return;
        }

        if (!worked && p.Body.InvMass > 0)
        {
            // a flick: the same speed whatever it weighs, up to what a hand can do
            Body b = p.Body;
            double push = KMath.Min(b.Mass * 3, 60);
            b.Velocity += way * (push / b.Mass);
            b.AngularVelocity += b.InvInertiaWorld(Vec3d.Cross(at - b.Position, way * push)) * 0.5;
            b.Wake();
        }
    }

    /// <summary>
    /// Pour a channel into a part, in place of whatever it held; or empty it.
    /// </summary>
    /// <param name="p">The part.</param>
    /// <param name="c">The channel, or null to empty it.</param>
    /// <param name="amount">How much.</param>
    public void Pour(Piece p, Channel? c, double amount)
    {
        double[] holds = [0, 0, 0, 0];
        for (int k = 0; k < 4; k++)
        {
            W.Energy.Drain(bank, p.Body, (Channel)k);
        }

        if (c is Channel to)
        {
            holds[(int)to] = amount;
            W.Energy.Infuse(bank, p.Body, to, amount);
        }

        p.Spec = p.Spec with { Holds = holds };
        W.Energy.Clamp(p.Body, p.Strain);
        p.Body.Wake();
    }

    /// <summary>Move a whole contraption by a step, wherever it is fixed to the world too.</summary>
    /// <param name="whole">Its parts.</param>
    /// <param name="by">How far.</param>
    public void Shift(List<Piece> whole, Vec3d by)
    {
        foreach (Piece p in whole)
        {
            p.Body.Position += by;
            p.Body.Wake();
        }

        foreach (Link l in links)
        {
            if (l.B is null && whole.Contains(l.A))
            {
                l.Joint.AnchorB += by;
            }
        }
    }

    /// <summary>Tell the world that joins were made by hand, so parts stuck fast stop colliding with each other.</summary>
    public void Joined() => Regroup();

    /// <summary>Tell the world that parts were set down by hand, so the change of speed is not taken for a knock.</summary>
    /// <param name="whole">The parts.</param>
    public static void Rested(List<Piece> whole)
    {
        foreach (Piece p in whole)
        {
            p.VelocityWas = p.Body.Velocity;
        }
    }

    /// <summary>Whether a contraption is fixed to the world anywhere.</summary>
    /// <param name="whole">Its parts.</param>
    public bool Rooted(List<Piece> whole) => whole.Exists(static p => p.Spec.Fixed) || links.Exists(l => l.B is null && whole.Contains(l.A));

    /// <summary>Put everything away.</summary>
    public void Clear()
    {
        while (pieces.Count > 0)
        {
            Drop(pieces[^1]);
        }

        Regroup();
    }

    /// <summary>The first part a ray meets, and where.</summary>
    /// <param name="from">Where it starts.</param>
    /// <param name="way">Its direction (unit).</param>
    /// <param name="far">How far it looks.</param>
    /// <param name="not">Parts it looks past.</param>
    /// <param name="slack">How wide of a part it may pass and still count, a share of the distance: small things stay easy to take.</param>
    public (Piece Piece, Vec3d At, double Far)? Look(Vec3d from, Vec3d way, double far, List<Piece>? not = null, double slack = 0.012)
    {
        (Piece Piece, Vec3d At, double Far)? best = null;
        double nearest = far;
        foreach (Piece p in pieces)
        {
            Body b = p.Body;
            Vec3d rel = b.Position - from;
            double along = Vec3d.Dot(rel, way), r = b.BoundRadius + (slack * along);
            if (along + r < 0 || along - r > nearest || QMath.Len2(rel - (way * along)) > r * r || (not?.Contains(p) ?? false))
            {
                continue;
            }

            Vec3d o = b.Rotation.InverseRotate(from - b.Position), d = b.Rotation.InverseRotate(way), h = b.HalfExtents;
            double grow = slack * KMath.Max(0, along);
            double t;
            if (b.Shape.Kind == ShapeKind.Sphere)
            {
                double c = QMath.Len2(o) - (r * r), half = Vec3d.Dot(o, d), disc = (half * half) - c;
                if (disc < 0)
                {
                    continue;
                }

                t = KMath.Max(0, -half - KMath.Sqrt(disc));
            }
            else
            {
                double lo = 0, hi = nearest;
                if (!Slab(o.X, d.X, h.X + grow, ref lo, ref hi) || !Slab(o.Y, d.Y, h.Y + grow, ref lo, ref hi) || !Slab(o.Z, d.Z, h.Z + grow, ref lo, ref hi))
                {
                    continue;
                }

                t = lo;
            }

            if (t < nearest)
            {
                nearest = t;
                best = (p, from + (way * t), t);
            }
        }

        return best;
    }

    private static bool Slab(double o, double d, double h, ref double lo, ref double hi)
    {
        if (KMath.Abs(d) < 1e-9)
        {
            return KMath.Abs(o) <= h;
        }

        double a = (-h - o) / d, b = (h - o) / d;
        lo = KMath.Max(lo, KMath.Min(a, b));
        hi = KMath.Min(hi, KMath.Max(a, b));
        return lo <= hi;
    }

    /// <summary>The point of a part nearest a world point (the point itself when it is inside).</summary>
    /// <param name="p">The part.</param>
    /// <param name="to">The world point.</param>
    public static Vec3d Nearest(Piece p, Vec3d to)
    {
        Body b = p.Body;
        Vec3d l = b.Rotation.InverseRotate(to - b.Position), h = b.HalfExtents;
        if (b.Shape.Kind == ShapeKind.Sphere)
        {
            double len = QMath.Len(l), r = b.BoundRadius;
            return len <= r ? to : b.Position + ((to - b.Position) * (r / len));
        }

        if (b.Shape.Kind == ShapeKind.Cylinder)
        {
            double round = KMath.Hypot(l.Y, l.Z), k = round > h.Y ? h.Y / round : 1;
            return b.WorldPoint(new Vec3d(KMath.Clamp(l.X, -h.X, h.X), l.Y * k, l.Z * k));
        }

        return b.WorldPoint(new Vec3d(KMath.Clamp(l.X, -h.X, h.X), KMath.Clamp(l.Y, -h.Y, h.Y), KMath.Clamp(l.Z, -h.Z, h.Z)));
    }

    /// <summary>One tick.</summary>
    public void Step()
    {
        Happened.Clear();
        Sense();
        Work();
        W.Step();
        After();
    }

    /// <summary>Run for some seconds.</summary>
    /// <param name="seconds">How long.</param>
    public void Run(double seconds)
    {
        int n = (int)System.Math.Round(seconds * 120);
        for (int i = 0; i < n; i++)
        {
            Step();
        }
    }

    /// <summary>What a wire carries now, before its gain.</summary>
    /// <param name="w">The wire.</param>
    public double Reads(Wire w) => SignalOf(w.From, w.Spec.Out, w.Spec.Phase);

    private double SignalOf(Piece p, Out o, double phase)
    {
        Body b = p.Body;
        switch (o)
        {
            case Out.Main:
                return p.Spec.Role == Role.Drum ? BeatOf(p, phase) : p.Signal;
            case Out.One:
                return 1;
            case Out.Drive:
                return Seat == p ? Sticks.Drive : 0;
            case Out.Steer:
                return Seat == p ? Sticks.Steer : 0;
            case Out.Lift:
                return Seat == p ? Sticks.Lift : 0;
            case Out.Act:
                return p.Poked > 0 ? 1 : Seat == p ? Sticks.Act : 0;
            case Out.Act2:
                return Seat == p ? Sticks.Act2 : 0;
            case Out.Pitch:
                return -KMath.Clamp(b.Rotation.Rotate(Vec3d.Forward).Y, -1, 1) * 1.2;
            case Out.Roll:
                return -KMath.Clamp(b.Rotation.Rotate(Vec3d.Right).Y, -1, 1) * 1.2;
            case Out.PitchRate:
                return b.Rotation.InverseRotate(b.AngularVelocity).X;
            case Out.RollRate:
                return -b.Rotation.InverseRotate(b.AngularVelocity).Z;
            case Out.YawRate:
                return b.AngularVelocity.Y;
            case Out.Rise:
                return b.Velocity.Y;
            default:
                return Vec3d.Dot(b.Velocity, b.Rotation.Rotate(Vec3d.Forward));
        }
    }

    /// <summary>A drum's beat now, for a wire listening some way round its turn. It keeps its own body's time.</summary>
    private static double BeatOf(Piece p, double phase)
    {
        double turn = (p.Was / p.Spec.Period) + phase;
        turn -= KMath.Floor(turn);
        return p.Spec.Beat switch
        {
            Beat.Wave => KMath.Sin(turn * 2 * KMath.PI),
            Beat.Tap => turn < 0.18 ? 1 : 0,
            Beat.Swing => turn < 0.5 ? 1 : -1,
            _ => turn,
        };
    }

    /// <summary>Read every part's signal.</summary>
    private void Sense()
    {
        foreach (Piece p in pieces)
        {
            p.Age++;
            p.Quiet++;
            p.Poked = p.Poked > 0 ? p.Poked - 1 : 0;
            switch (p.Spec.Role)
            {
                case Role.Drum:
                    p.Was += SimLayer.Dt * p.Body.ClockRate * p.Rate;
                    p.Signal = BeatOf(p, 0);
                    break;
                case Role.Pad:
                    p.Signal = p.Pressed || p.Poked > 0 ? 1 : 0;
                    break;
                case Role.Bell:
                    p.Signal = p.Quiet < 24 ? 1 : 0;
                    break;
                case Role.Eye:
                    p.Signal = Sees(p) ? 1 : 0;
                    break;
                case Role.Relay:
                    p.Signal = Answer(p);
                    break;
            }
        }
    }

    private static double Answer(Piece p)
    {
        double v = p.Input;
        bool up = v >= 0.5;
        switch (p.Spec.Logic)
        {
            case Logic.Sum:
                return v;
            case Logic.Not:
                return up ? 0 : 1;
            case Logic.AtLeast:
                return v >= p.Spec.Period ? 1 : 0;
            case Logic.Toggle:
                if (up && p.Was < 0.5)
                {
                    p.On = !p.On;
                }

                p.Was = v;
                return p.On ? 1 : 0;
            case Logic.Ease:
                double step = SimLayer.Dt / KMath.Max(0.01, p.Spec.Period);
                return p.Signal + KMath.Clamp(v - p.Signal, -step, step);
            case Logic.Hold:
                return KMath.Clamp(p.Signal + (v * SimLayer.Dt / KMath.Max(0.01, p.Spec.Period)), -1, 1);
            case Logic.Latch:
                p.On |= up;
                return p.On ? 1 : 0;
            default:
                p.Late.Enqueue(v);
                return p.Late.Count > p.Spec.Period * 120 ? p.Late.Dequeue() : 0;
        }
    }

    /// <summary>Whether an eye sees something of another contraption along its +z, within ten metres.</summary>
    private bool Sees(Piece eye)
    {
        Vec3d d = eye.Body.Rotation.Rotate(Vec3d.Forward), from = eye.Body.Position;
        foreach (Piece p in pieces)
        {
            if (p == eye || p.Spec.Fixed || (p.Contraption != 0 && p.Contraption == eye.Contraption) || p.From == eye.From)
            {
                continue;
            }

            Vec3d rel = p.Body.Position - from;
            double along = Vec3d.Dot(rel, d);
            if (along > 0 && along < 12 && QMath.Len(rel - (d * along)) < p.Body.BoundRadius + (0.25 * along))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Sum the wires and work everything they reach.</summary>
    private void Work()
    {
        foreach (Piece p in pieces)
        {
            p.Wires = 0;
            p.StrainWires = 0;
            p.PowerWires = 0;
            p.Driven = false;
        }

        foreach (Link l in links)
        {
            l.SpeedWires = 0;
            l.TargetWires = 0;
            l.ReleaseWires = 0;
        }

        foreach (Wire w in wires)
        {
            double v = SignalOf(w.From, w.Spec.Out, w.Spec.Phase) * w.Spec.Gain;
            switch (w.Spec.In)
            {
                case In.Strain:
                    w.ToPiece!.StrainWires += v;
                    break;
                case In.Power:
                    w.ToPiece!.PowerWires += v;
                    w.ToPiece.Driven = true;
                    break;
                case In.Input:
                    w.ToPiece!.Wires += v;
                    break;
                case In.Speed:
                    w.ToLink!.SpeedWires += v;
                    break;
                case In.Target:
                    w.ToLink!.TargetWires += v;
                    break;
                default:
                    w.ToLink!.ReleaseWires += v;
                    break;
            }
        }

        List<Piece>? going = null;
        for (int i = 0; i < pieces.Count; i++)
        {
            Piece p = pieces[i];
            bool rises = p.Wires >= 0.5 && p.Input < 0.5;
            p.Input = p.Wires;
            double strain = KMath.Clamp(p.Spec.Strain + p.Wound + p.StrainWires, -1, 1);
            if (strain != p.Strain || p.Age == 1)
            {
                Wind(p, strain);
            }

            p.Power = p.Spec.Power + p.PowerWires;
            p.Rate = p.Spec.Role == Role.Drum && p.Driven ? p.Power : 1;
            if (p.Gust is Gust g)
            {
                g.Speed = p.Power;
                if (p.Power != 0 && p.Body.Asleep)
                {
                    p.Body.Wake();
                }
            }
            else if (p.Line is FieldLine line)
            {
                line.Power = KMath.Clamp(p.Power, 0, 1);
            }
            else if (p.Spec.Role == Role.Keel)
            {
                Right(p);
            }
            else if (rises && p.Spec.Role == Role.Chute)
            {
                Release(p);
            }
            else if (rises && p.Spec.Role == Role.Popper)
            {
                (going ??= []).Add(p);
            }
        }

        if (going is not null)
        {
            foreach (Piece p in going)
            {
                Pop(p);
            }
        }

        bool cut = false;
        for (int i = 0; i < links.Count; i++)
        {
            Link l = links[i];
            Joint j = l.Joint;
            if (l.ReleaseWires >= 0.5)
            {
                W.RemoveJoint(j);
                Forget(l);
                Happened.Add(new Happening("snap", j.WorldAnchorA, 0.5));
                i--;
                cut = true;
                continue;
            }

            switch (l.Spec.Tie)
            {
                case Toys.Tie.Motor:
                    double speed = l.Spec.Speed + l.SpeedWires;
                    if (speed != j.MotorSpeed)
                    {
                        j.A.Wake();
                        j.B?.Wake();
                    }

                    j.MotorSpeed = speed;
                    break;
                case Toys.Tie.Winch:
                    j.ReelSpeed = l.Spec.Speed + l.SpeedWires;
                    break;
                case Toys.Tie.Servo:
                case Toys.Tie.Piston:
                    double target = l.Spec.Target + l.TargetWires;
                    if (l.Spec.Tie == Toys.Tie.Piston)
                    {
                        target = KMath.Clamp(target, l.Spec.Min, l.Spec.Max);
                    }

                    if (KMath.Abs(target - j.Target) > 1e-6)
                    {
                        j.A.Wake();
                        j.B?.Wake();
                    }

                    j.Target = target;
                    break;
            }
        }

        if (cut)
        {
            Regroup();
        }
    }

    /// <summary>A keel's turn toward upright, with just enough drag on the tipping to settle there.</summary>
    private static void Right(Piece p)
    {
        Body b = p.Body;
        if (b.Asleep || p.Power <= 0)
        {
            return;
        }

        Vec3d up = b.Rotation.Rotate(Vec3d.Up), lean = Vec3d.Cross(up, Vec3d.Up);
        double far = QMath.Len(lean);

        // past level it pulls at its full strength; dead upside down it picks its own forward to roll over
        if (up.Y < 0)
        {
            lean = far > 0.05 ? lean * (1 / far) : b.Rotation.Rotate(Vec3d.Forward);
        }

        Vec3d tipping = b.AngularVelocity;
        tipping -= Vec3d.Up * tipping.Y;
        b.Torque += (lean * p.Power) - (tipping * (p.Power * 0.22));
    }

    private void Release(Piece chute)
    {
        if (chute.Spec.Load is not PartSpec load || pieces.Count >= MostParts)
        {
            return;
        }

        Body b = chute.Body;
        Piece made = Make(load, b.WorldPoint(load.At), QMath.Mul(b.Rotation, load.Turn), b.PointVelocity(b.WorldPoint(load.At)) + b.Rotation.Rotate(load.Go), b.Rotation.Rotate(load.Spin), chute.From);
        chute.Count++;
        Litter(made);
        Happened.Add(new Happening("drop", made.Body.Position, 0.4));
    }

    /// <summary>Loose bits made while playing: only the newest hundred and forty stay.</summary>
    private void Litter(Piece p)
    {
        shards.Add(p);
        while (shards.Count > 140)
        {
            Drop(shards[0]);
        }
    }

    /// <summary>Burst: throw everything near away from it, and be gone.</summary>
    /// <param name="p">The popper.</param>
    public void Pop(Piece p)
    {
        if (!p.Body.Alive)
        {
            return;
        }

        Vec3d at = p.Body.Position;
        double size = p.Body.BoundRadius / 0.2;

        // like a pressure: the push on a thing goes with the face it shows, so light broad things fly furthest
        foreach (Piece q in pieces)
        {
            if (q == p || q.Body.InvMass == 0)
            {
                continue;
            }

            Vec3d d = q.Body.Position - at;
            double r = QMath.Len(d);
            if (r < 5 * size && r > 1e-6)
            {
                double push = 900 * size * size * q.Body.Shape.MeanArea(q.Body.SizeScale) / (0.4 + (r * r));
                double dv = KMath.Min(push * q.Body.InvMass, 30);
                q.Body.Wake();
                q.Body.Velocity += (d * (1 / r)).AddScaled(Vec3d.Up, 0.35) * dv;
                q.VelocityWas = q.Body.Velocity;
            }
        }

        Happened.Add(new Happening("pop", at, size));
        Drop(p);
        Regroup();
    }

    /// <summary>What the step did: presses, rings, sticks, breaks.</summary>
    private void After()
    {
        foreach (Piece p in pieces)
        {
            p.Pressed = false;
        }

        W.Touches(touches);
        foreach ((Body a, Body? b, double _, Vec3d _) in touches)
        {
            // a ball that rolls slows down and stops, or every ball ever thrown would roll to the end of the land
            Roll(a);
            if (b is not null)
            {
                Roll(b);
            }
        }

        List<(Piece Burr, Piece? To, Vec3d At)>? stuck = null;
        foreach ((Body a, Body? b, double push, Vec3d at) in touches)
        {
            Piece? pa = Of(a), pb = b is null ? null : Of(b);
            Touch(pa, pb, push, at, ref stuck);
            Touch(pb, pa, push, at, ref stuck);
        }

        if (stuck is not null)
        {
            foreach ((Piece burr, Piece? to, Vec3d at) in stuck)
            {
                burr.On = true;
                Tie(new JoinSpec { Tie = Toys.Tie.Weld, A = 0, B = 0, Break = 60000 }, burr, to, at, at, Vec3d.Right);
                Happened.Add(new Happening("stick", at, 0.5));
            }

            Regroup();
        }

        if (W.BrokenLastTick.Count > 0)
        {
            foreach (Joint j in W.BrokenLastTick)
            {
                if (links.Find(l => l.Joint == j) is Link l)
                {
                    Happened.Add(new Happening("snap", j.WorldAnchorA, 1));
                    Forget(l);
                }
            }

            Regroup();
        }

        Knocks();
    }

    private static void Touch(Piece? p, Piece? other, double push, Vec3d at, ref List<(Piece, Piece?, Vec3d)>? stuck)
    {
        if (p is null)
        {
            return;
        }

        if (p.Spec.Role == Role.Pad && other is not null && push > 2)
        {
            p.Pressed = true;
        }
        else if (p.Spec.Role == Role.Burr && !p.On && p.Age > 6 && !(stuck?.Exists(s => s.Item1 == p) ?? false))
        {
            (stuck ??= []).Add((p, other, at));
        }
    }

    private static void Roll(Body b)
    {
        if (b.Shape.Kind == ShapeKind.Sphere && b.InvMass > 0)
        {
            b.AngularVelocity *= 1 - (0.9 * SimLayer.Dt);
        }
    }

    private void Knocks()
    {
        List<Piece>? broken = null, popped = null;
        double g = QMath.Len(Dial.Gravity(Vec3d.Zero)) * SimLayer.Dt;
        foreach (Piece p in pieces)
        {
            Body b = p.Body;
            double knock = QMath.Len(b.Velocity - p.VelocityWas) - g;
            p.VelocityWas = b.Velocity;
            if (p.Age < 3)
            {
                continue;
            }

            p.WorstKnock = KMath.Max(p.WorstKnock, knock);
            switch (p.Spec.Role)
            {
                case Role.Bell when p.Quiet > 30 && (knock > 0.25 || (b.InvMass == 0 && Struck(b))):
                    p.Quiet = 0;
                    p.Count++;
                    Happened.Add(new Happening("ring", b.Position, b.BoundRadius * 3));
                    break;
                case Role.Fragile when knock > 2.2 || (b.InvMass == 0 && Struck(b)):
                    (broken ??= []).Add(p);
                    break;
                case Role.Popper when knock > 5:
                    (popped ??= []).Add(p);
                    break;
                case Role.Critter when p.Age % 240 == 0 && Next() < 0.35 && !b.Asleep && KMath.Abs(b.Velocity.Y) < 0.1:
                    // it hops to one side: a passenger with a mind of its own
                    double way = Next() * 2 * KMath.PI;
                    b.Velocity += new Vec3d(KMath.Sin(way) * 0.8, 2.2, KMath.Cos(way) * 0.8);
                    p.VelocityWas = b.Velocity;
                    break;
            }
        }

        if (popped is not null)
        {
            foreach (Piece p in popped)
            {
                Pop(p);
            }
        }

        if (broken is null)
        {
            return;
        }

        foreach (Piece p in broken)
        {
            Shatter(p);
        }

        Regroup();
    }

    private bool Struck(Body b)
    {
        foreach ((Body a, Body? o, double push, Vec3d _) in touches)
        {
            Body? other = a == b ? o : o == b ? a : null;
            if (other is not null && other.InvMass > 0 && push > 400)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Break a box into eight bits that keep its motion.</summary>
    private void Shatter(Piece p)
    {
        if (!p.Body.Alive)
        {
            return;
        }

        Body b = p.Body;
        Vec3d h = b.HalfExtents;
        Happened.Add(new Happening("shatter", b.Position, b.BoundRadius));
        var bits = new List<(Vec3d At, Vec3d Go)>();
        for (int k = 0; k < 8; k++)
        {
            var local = new Vec3d((k & 1) == 0 ? -h.X / 2 : h.X / 2, (k & 2) == 0 ? -h.Y / 2 : h.Y / 2, (k & 4) == 0 ? -h.Z / 2 : h.Z / 2);
            Vec3d at = b.WorldPoint(local);
            bits.Add((at, b.PointVelocity(at) + (b.Rotation.Rotate(local) * (1.5 + (2 * Next())))));
        }

        Quatd turn = b.Rotation;
        PartSpec bit = p.Spec with
        {
            Shape = Shape.Box(new Vec3d(KMath.Max(0.015, h.X * 0.47), KMath.Max(0.015, h.Y * 0.47), KMath.Max(0.015, h.Z * 0.47))),
            Role = Role.None,
            Fixed = false,
            Mass = p.Spec.Mass / 8,
            Tag = null,
            Holds = [0, 0, 0, 0],
        };
        string from = p.From;
        Drop(p);
        foreach ((Vec3d at, Vec3d go) in bits)
        {
            Litter(Make(bit, at, turn, go, Vec3d.Zero, from));
        }
    }

    /// <summary>The toybox's own dice, so the same play gives the same world.</summary>
    private double Next() => Mulberry32.Next(ref dice);
}
