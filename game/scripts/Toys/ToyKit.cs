using Koto.Math;
using Koto.Physics;

namespace BeforeTheSky.Toys;

/// <summary>What a part is made of. Plain materials: each takes the four channels in its own way.</summary>
public enum Stuff
{
    /// <summary>Timber: light, takes everything but charge.</summary>
    Wood,

    /// <summary>Stone: heavy, takes weight and clock.</summary>
    Stone,

    /// <summary>Steel: heavy and strong.</summary>
    Steel,

    /// <summary>Glass: takes clock in full, and shatters.</summary>
    Glass,

    /// <summary>Felt: soft and light, takes size in full.</summary>
    Felt,

    /// <summary>Rubber: grips and bounces.</summary>
    Rubber,

    /// <summary>Copper: takes charge in full.</summary>
    Copper,

    /// <summary>Lead: very heavy, drinks weight.</summary>
    Lead,

    /// <summary>Sailcloth on a frame: hardly weighs a thing.</summary>
    Cloth,

    /// <summary>Ice: slides.</summary>
    Ice,
}

/// <summary>The materials' numbers.</summary>
public static class Stuffs
{
    private static readonly PhysMaterial[] All =
    [
        new(500, StaticFriction: 0.6, DynamicFriction: 0.5, Restitution: 0.1, FieldResponse: 1, TakeCharge: 0.2),
        new(2400, StaticFriction: 0.7, DynamicFriction: 0.6, FieldResponse: 1, TakeCharge: 0.1, TakeSpace: 0.6),
        new(7800, StaticFriction: 0.5, DynamicFriction: 0.4, Restitution: 0.2, FieldResponse: 1, TakeCharge: 0.8, TakeSpace: 0.4),
        new(2500, StaticFriction: 0.4, DynamicFriction: 0.3, Restitution: 0.1, FieldResponse: 1, TakeCharge: 0.4, TakeMass: 0.5, TakeSpace: 0.5),
        new(120, StaticFriction: 0.8, DynamicFriction: 0.7, FieldResponse: 1, TakeCharge: 0.3),
        new(700, StaticFriction: 1.3, DynamicFriction: 1.1, Restitution: 0.6, FieldResponse: 1, TakeCharge: 0),
        new(8900, StaticFriction: 0.5, DynamicFriction: 0.4, FieldResponse: 1, TakeSpace: 0.5),
        new(11300, StaticFriction: 0.6, DynamicFriction: 0.5, FieldResponse: 1, TakeCharge: 0.3, TakeMass: 1.25, TakeSpace: 0.3),
        new(60, StaticFriction: 0.5, DynamicFriction: 0.4, FieldResponse: 1, TakeCharge: 0),
        new(900, StaticFriction: 0.03, DynamicFriction: 0.02, FieldResponse: 1, TakeCharge: 0),
    ];

    /// <summary>A material's numbers.</summary>
    /// <param name="s">The stuff.</param>
    public static PhysMaterial Of(Stuff s) => All[(int)s];
}

/// <summary>What a part does besides being solid. Everything a contraption can do comes from these and the joins.</summary>
public enum Role
{
    /// <summary>Just a part.</summary>
    None,

    /// <summary>Blows air along its own +x (its power is the air's speed, m/s), and is pushed back by it.</summary>
    Fan,

    /// <summary>Sends a line along its own +z that lends whatever it holds and shows (its power is the line's, 0 to 1).</summary>
    Lamp,

    /// <summary>Turns lines aside.</summary>
    Mirror,

    /// <summary>A pressure pad: its signal is 1 while something other than its own contraption presses on it.</summary>
    Pad,

    /// <summary>An eye looking along its own +z: its signal is 1 while it sees something of another contraption.</summary>
    Eye,

    /// <summary>A seat: the player's sticks and buttons come out of it as signals.</summary>
    Seat,

    /// <summary>A drum: its signal goes round and round (see <see cref="Beat"/>) every <see cref="PartSpec.Period"/> seconds.</summary>
    Drum,

    /// <summary>A level: its signals are how far it leans, how fast it turns and how fast it rises.</summary>
    Level,

    /// <summary>A relay: its signal is worked out from what is wired into it (see <see cref="Logic"/>).</summary>
    Relay,

    /// <summary>A bell: rings when it is struck, and its signal is 1 for a moment.</summary>
    Bell,

    /// <summary>A popper: bursts when it is told to or struck hard, and throws everything near it.</summary>
    Popper,

    /// <summary>A chute: drops a copy of its load when its signal goes up.</summary>
    Chute,

    /// <summary>A burr: sticks to the first thing it touches.</summary>
    Burr,

    /// <summary>Fragile: shatters when it is struck hard.</summary>
    Fragile,

    /// <summary>A keel: leans whatever it is stuck to back upright, however it was knocked (its power is how hard, N·m a radian).</summary>
    Keel,

    /// <summary>A critter: an egg-shaped passenger who hops now and then and hates being dropped.</summary>
    Critter,
}

/// <summary>What a relay does with its inputs' sum.</summary>
public enum Logic
{
    /// <summary>Passes it on.</summary>
    Sum,

    /// <summary>1 while it is under half, else 0.</summary>
    Not,

    /// <summary>1 while it is at least <see cref="PartSpec.Period"/>, else 0: an AND, or a counter's comparator.</summary>
    AtLeast,

    /// <summary>Turns on and off by turns, each time it goes up.</summary>
    Toggle,

    /// <summary>Follows it <see cref="PartSpec.Period"/> seconds late.</summary>
    Later,

    /// <summary>Goes to 1 the first time it goes up, and stays.</summary>
    Latch,

    /// <summary>Follows it, but takes <see cref="PartSpec.Period"/> seconds over every whole step: sudden in, smooth out.</summary>
    Ease,

    /// <summary>Adds it up over time, between −1 and 1, a whole step every <see cref="PartSpec.Period"/> seconds: stays where it is put.</summary>
    Hold,
}

/// <summary>The shape of a drum's signal.</summary>
public enum Beat
{
    /// <summary>Smooth, −1 to 1.</summary>
    Wave,

    /// <summary>1 for the first part of each turn, else 0.</summary>
    Tap,

    /// <summary>1 for the first half, −1 for the second.</summary>
    Swing,

    /// <summary>Climbs evenly from 0 to 1, then starts over.</summary>
    Ramp,
}

/// <summary>Which signal of a part a wire takes.</summary>
public enum Out
{
    /// <summary>The part's own signal: a pad's press, an eye's sight, a drum's beat, a bell's ring, a relay's answer.</summary>
    Main,

    /// <summary>A seat: forward and back, −1 to 1.</summary>
    Drive,

    /// <summary>A seat: left and right, −1 to 1 (right is +).</summary>
    Steer,

    /// <summary>A seat: the stick's other way, −1 to 1 (up is +).</summary>
    Lift,

    /// <summary>A seat: the action button, 0 or 1.</summary>
    Act,

    /// <summary>A seat: the second button, 0 or 1.</summary>
    Act2,

    /// <summary>A level: how far it leans forward (+) or back, radians.</summary>
    Pitch,

    /// <summary>A level: how far it leans to its left (+) or right, radians.</summary>
    Roll,

    /// <summary>A level: how fast it tips forward, radians a second.</summary>
    PitchRate,

    /// <summary>A level: how fast it tips to its left, radians a second.</summary>
    RollRate,

    /// <summary>A level: how fast it turns to its left, radians a second.</summary>
    YawRate,

    /// <summary>A level: how fast it rises, m/s.</summary>
    Rise,

    /// <summary>A level: how fast it goes forward, m/s.</summary>
    Speed,

    /// <summary>A constant 1.</summary>
    One,
}

/// <summary>What a wire works at its far end. A thing wired from several places gets their sum.</summary>
public enum In
{
    /// <summary>A part's clamp: −1 squeezed to 1 stretched.</summary>
    Strain,

    /// <summary>A fan's air speed, a lamp's power or a drum's pace.</summary>
    Power,

    /// <summary>What a relay or a chute counts, or what sets a popper off.</summary>
    Input,

    /// <summary>A motor's turn rate (rad/s) or a winch's reel (m/s).</summary>
    Speed,

    /// <summary>A servo's angle (rad) or a piston's reach (m).</summary>
    Target,

    /// <summary>Lets a join go for good when it passes a half.</summary>
    Release,
}

/// <summary>How two parts are joined.</summary>
public enum Tie
{
    /// <summary>Stuck fast.</summary>
    Weld,

    /// <summary>Turns freely about an axis.</summary>
    Hinge,

    /// <summary>Turns about an axis by itself.</summary>
    Motor,

    /// <summary>Turns to an angle and holds it.</summary>
    Servo,

    /// <summary>Slides along an axis.</summary>
    Slider,

    /// <summary>Slides to a place and holds it.</summary>
    Piston,

    /// <summary>A rope: holds when taut.</summary>
    Rope,

    /// <summary>A rope on a reel.</summary>
    Winch,

    /// <summary>A spring.</summary>
    Spring,

    /// <summary>A ball joint: turns any way about a point.</summary>
    Ball,
}

/// <summary>One part of a blueprint.</summary>
public sealed record PartSpec
{
    /// <summary>Its shape at rest.</summary>
    public required Shape Shape { get; init; }

    /// <summary>What it is made of.</summary>
    public Stuff Stuff { get; init; }

    /// <summary>Where, metres from the blueprint's origin (y up from the ground, +z ahead).</summary>
    public Vec3d At { get; init; }

    /// <summary>Which way round.</summary>
    public Quatd Turn { get; init; } = Quatd.Identity;

    /// <summary>What it does.</summary>
    public Role Role { get; init; }

    /// <summary>Whether it is fixed to the world.</summary>
    public bool Fixed { get; init; }

    /// <summary>Its mass, kg; from its stuff when null.</summary>
    public double? Mass { get; init; }

    /// <summary>How much of a knock it gives back, 0 to 1; its stuff's own when null.</summary>
    public double? Bounce { get; init; }

    /// <summary>What it holds of each channel, in channel order (charge, mass, space, time).</summary>
    public double[] Holds { get; init; } = [0, 0, 0, 0];

    /// <summary>How far its clamp is wound at rest, −1 to 1. Wires add to it.</summary>
    public double Strain { get; init; }

    /// <summary>A fan's air speed or a lamp's power at rest. Wires add to it. A drum with a wire here turns at this many times its pace.</summary>
    public double Power { get; init; }

    /// <summary>A lamp's line: a narrow channel, not a cone.</summary>
    public bool Narrow { get; init; } = true;

    /// <summary>A fan's stream: it stays as narrow as it starts, as if it ran in a pipe, and does not spread and fade.</summary>
    public bool Tight { get; init; }

    /// <summary>A drum's turn, a relay's delay or its threshold.</summary>
    public double Period { get; init; } = 1;

    /// <summary>A drum's beat.</summary>
    public Beat Beat { get; init; }

    /// <summary>A relay's rule.</summary>
    public Logic Logic { get; init; }

    /// <summary>How much of the air's push it feels.</summary>
    public double AirCatch { get; init; } = 1;

    /// <summary>Parts of one contraption with the same number here (above 0) pass through each other: legs, cranks, spokes.</summary>
    public int Clear { get; init; }

    /// <summary>The size it is set down at, as a share of its own: a copy of a swollen thing is joined up where it was joined.</summary>
    public double Shown { get; init; } = 1;

    /// <summary>The speed it starts with, m/s, blueprint frame.</summary>
    public Vec3d Go { get; init; }

    /// <summary>The spin it starts with, rad/s, blueprint frame.</summary>
    public Vec3d Spin { get; init; }

    /// <summary>What a chute drops.</summary>
    public PartSpec? Load { get; init; }

    /// <summary>A colour for how it looks (#rrggbb), or null for its stuff's own.</summary>
    public string? Paint { get; init; }

    /// <summary>A name to find it by in bars and challenges, or null.</summary>
    public string? Tag { get; init; }
}

/// <summary>One join of a blueprint. B is −1 for the world.</summary>
public sealed record JoinSpec
{
    /// <summary>How.</summary>
    public required Tie Tie { get; init; }

    /// <summary>The first part.</summary>
    public required int A { get; init; }

    /// <summary>The second part, or −1 for the world. A motor turns B about A.</summary>
    public required int B { get; init; }

    /// <summary>Where on A, blueprint frame. A hinge's pin, a weld's seam.</summary>
    public Vec3d At { get; init; }

    /// <summary>A rope's, winch's or spring's other end, blueprint frame; the same point for the rest.</summary>
    public Vec3d To { get; init; }

    /// <summary>A hinge's or slider's axis, blueprint frame.</summary>
    public Vec3d Axis { get; init; } = Vec3d.Right;

    /// <summary>A motor's rate, a servo's or piston's top speed, a winch's reel at rest. Wires add to a motor's and a winch's.</summary>
    public double Speed { get; init; }

    /// <summary>The most force (N) or torque (N·m) its drive gives.</summary>
    public double Force { get; init; }

    /// <summary>A servo's angle or a piston's reach at rest. Wires add to it.</summary>
    public double Target { get; init; }

    /// <summary>A spring's stiffness, N/m.</summary>
    public double Stiffness { get; init; } = 2000;

    /// <summary>Damping, N·s/m or N·m·s.</summary>
    public double Damping { get; init; }

    /// <summary>A rope's or spring's length at rest, metres; as built when null.</summary>
    public double? Length { get; init; }

    /// <summary>The lowest angle or reach.</summary>
    public double Min { get; init; } = double.NegativeInfinity;

    /// <summary>The highest angle or reach.</summary>
    public double Max { get; init; } = double.PositiveInfinity;

    /// <summary>The force that breaks it, N.</summary>
    public double Break { get; init; } = double.PositiveInfinity;

    /// <summary>Whether what it joins still collide with each other.</summary>
    public bool Touch { get; init; }

    /// <summary>The part whose strain follows this spring's or rope's own stretch, or −1.</summary>
    public int Feels { get; init; } = -1;

    /// <summary>How much of the stretch that part reads.</summary>
    public double FeelGain { get; init; } = 1;
}

/// <summary>One wire of a blueprint, from a part's signal to a part or a join.</summary>
/// <param name="From">The part the signal comes from.</param>
/// <param name="Out">Which of its signals.</param>
/// <param name="To">The part or join it works.</param>
/// <param name="In">What it works there (<see cref="In.Speed"/>, <see cref="In.Target"/> and <see cref="In.Release"/> are joins', the rest parts').</param>
/// <param name="Gain">What the signal is multiplied by.</param>
/// <param name="Phase">For a drum: how far round the turn this wire listens, 0 to 1.</param>
public sealed record WireSpec(int From, Out Out, int To, In In, double Gain = 1, double Phase = 0)
{
    /// <summary>Whether its far end is a join.</summary>
    public bool ToJoin => In is In.Speed or In.Target or In.Release;
}

/// <summary>
/// A contraption as data: parts, joins and wires. The shelf's contraptions, what the player copies and what a challenge
/// sets out are all this one thing, so anything can be taken apart, changed and copied like anything else.
/// </summary>
public sealed class Blueprint
{
    /// <summary>Its name.</summary>
    public required string Name { get; init; }

    /// <summary>The shelf it stands on.</summary>
    public string Shelf { get; init; } = "Mine";

    /// <summary>What it is, in one line.</summary>
    public string Blurb { get; init; } = "";

    /// <summary>What to try, in one line.</summary>
    public string Try { get; init; } = "";

    /// <summary>Its parts.</summary>
    public List<PartSpec> Parts { get; } = [];

    /// <summary>Its joins.</summary>
    public List<JoinSpec> Joins { get; } = [];

    /// <summary>Its wires.</summary>
    public List<WireSpec> Wires { get; } = [];

    /// <summary>How far it reaches from its origin over the ground, metres.</summary>
    public double Reach
    {
        get
        {
            double r = 0;
            foreach (PartSpec p in Parts)
            {
                r = System.Math.Max(r, KMath.Hypot(p.At.X, p.At.Z) + p.Shape.Radius);
            }

            return r;
        }
    }
}

/// <summary>
/// Writes a blueprint in short calls. Each part call returns the part's number; joins take two of them and a point.
/// </summary>
/// <param name="name">Its name.</param>
/// <param name="shelf">Its shelf.</param>
/// <param name="blurb">What it is.</param>
/// <param name="tryThis">What to try.</param>
public sealed class Bench(string name, string shelf, string blurb, string tryThis = "")
{
    /// <summary>The blueprint.</summary>
    public Blueprint Print { get; } = new() { Name = name, Shelf = shelf, Blurb = blurb, Try = tryThis };

    /// <summary>A vector.</summary>
    /// <param name="x">x.</param>
    /// <param name="y">y.</param>
    /// <param name="z">z.</param>
    public static Vec3d V(double x, double y, double z) => new(x, y, z);

    /// <summary>A turn about an axis, in degrees.</summary>
    /// <param name="axis">The axis (unit).</param>
    /// <param name="degrees">How far.</param>
    public static Quatd Turn(Vec3d axis, double degrees) => QMath.AxisAngle(axis, degrees * KMath.PI / 180);

    /// <summary>The turn that points a part's +x along a direction.</summary>
    /// <param name="to">The direction (unit).</param>
    public static Quatd PointX(Vec3d to) => Point(Vec3d.Right, to);

    /// <summary>The turn that points a part's +z along a direction.</summary>
    /// <param name="to">The direction (unit).</param>
    public static Quatd PointZ(Vec3d to) => Point(Vec3d.Forward, to);

    private static Quatd Point(Vec3d from, Vec3d to)
    {
        to *= 1 / QMath.Len(to);
        double d = Vec3d.Dot(from, to);
        if (d > 0.999999)
        {
            return Quatd.Identity;
        }

        if (d < -0.999999)
        {
            return new Quatd(0, 1, 0, 0);
        }

        var c = Vec3d.Cross(from, to);
        return QMath.Normalize(new Quatd(c.X, c.Y, c.Z, 1 + d));
    }

    /// <summary>What a part holds, by channel.</summary>
    /// <param name="mass">Weight.</param>
    /// <param name="space">Size.</param>
    /// <param name="time">Clock.</param>
    /// <param name="charge">Charge.</param>
    public static double[] Holds(double mass = 0, double space = 0, double time = 0, double charge = 0) => [charge, mass, space, time];

    /// <summary>Add a part.</summary>
    /// <param name="p">The part.</param>
    public int Add(PartSpec p)
    {
        Print.Parts.Add(p);
        return Print.Parts.Count - 1;
    }

    /// <summary>A box by its full sizes.</summary>
    /// <param name="stuff">Its stuff.</param>
    /// <param name="at">Its middle.</param>
    /// <param name="size">Full width, height and depth.</param>
    /// <param name="turn">Which way round.</param>
    public int Box(Stuff stuff, Vec3d at, Vec3d size, Quatd? turn = null) =>
        Add(new PartSpec { Shape = Shape.Box(size * 0.5), Stuff = stuff, At = at, Turn = turn ?? Quatd.Identity });

    /// <summary>A box fixed to the world.</summary>
    /// <param name="stuff">Its stuff.</param>
    /// <param name="at">Its middle.</param>
    /// <param name="size">Full width, height and depth.</param>
    /// <param name="turn">Which way round.</param>
    public int Post(Stuff stuff, Vec3d at, Vec3d size, Quatd? turn = null) =>
        Add(new PartSpec { Shape = Shape.Box(size * 0.5), Stuff = stuff, At = at, Turn = turn ?? Quatd.Identity, Fixed = true });

    /// <summary>A bar between two points: a box whose long side runs from one to the other.</summary>
    /// <param name="stuff">Its stuff.</param>
    /// <param name="from">One end.</param>
    /// <param name="to">The other.</param>
    /// <param name="wide">Its width.</param>
    /// <param name="thick">Its thickness; the same as its width when 0.</param>
    /// <param name="post">Whether it is fixed to the world.</param>
    public int Bar(Stuff stuff, Vec3d from, Vec3d to, double wide, double thick = 0, bool post = false) => Add(new PartSpec
    {
        Shape = Shape.Box(new Vec3d(wide / 2, (thick == 0 ? wide : thick) / 2, QMath.Len(to - from) / 2)),
        Stuff = stuff,
        At = (from + to) * 0.5,
        Turn = PointZ(to - from),
        Fixed = post,
    });

    /// <summary>A ball.</summary>
    /// <param name="stuff">Its stuff.</param>
    /// <param name="at">Its middle.</param>
    /// <param name="r">Its radius.</param>
    public int Ball(Stuff stuff, Vec3d at, double r) => Add(new PartSpec { Shape = Shape.Sphere(r), Stuff = stuff, At = at });

    /// <summary>A wheel, disc or log about an axis (x unless given).</summary>
    /// <param name="stuff">Its stuff.</param>
    /// <param name="at">Its middle.</param>
    /// <param name="r">Its radius.</param>
    /// <param name="wide">Its full width along its axis.</param>
    /// <param name="axis">Its axis.</param>
    public int Wheel(Stuff stuff, Vec3d at, double r, double wide, Vec3d? axis = null) =>
        Add(new PartSpec { Shape = Shape.Cylinder(r, wide / 2), Stuff = stuff, At = at, Turn = PointX(axis ?? Vec3d.Right) });

    /// <summary>Change a part already added.</summary>
    /// <param name="part">Its number.</param>
    /// <param name="change">The change.</param>
    public int Set(int part, Func<PartSpec, PartSpec> change)
    {
        Print.Parts[part] = change(Print.Parts[part]);
        return part;
    }

    /// <summary>Let every part from one number on pass through the others of them.</summary>
    /// <param name="from">The first part's number.</param>
    /// <param name="group">A number for them.</param>
    public void Clear(int from = 0, int group = 1)
    {
        for (int i = from; i < Print.Parts.Count; i++)
        {
            Set(i, p => p with { Clear = group });
        }
    }

    /// <summary>The blueprint, its parts passing through each other wherever they were not told otherwise.</summary>
    public Blueprint Done()
    {
        for (int i = 0; i < Print.Parts.Count; i++)
        {
            Set(i, static p => p.Clear == 0 ? p with { Clear = 1 } : p);
        }

        return Print;
    }

    /// <summary>Add a join.</summary>
    /// <param name="j">The join.</param>
    public int Add(JoinSpec j)
    {
        Print.Joins.Add(j);
        return Print.Joins.Count - 1;
    }

    /// <summary>Stick parts to one part, each where it is.</summary>
    /// <param name="to">The part they are stuck to.</param>
    /// <param name="parts">The parts.</param>
    public void Weld(int to, params ReadOnlySpan<int> parts)
    {
        foreach (int p in parts)
        {
            Add(new JoinSpec { Tie = Tie.Weld, A = to, B = p, At = Print.Parts[p].At });
        }
    }

    /// <summary>A free hinge.</summary>
    /// <param name="a">One part.</param>
    /// <param name="b">The other, or −1.</param>
    /// <param name="at">The pin.</param>
    /// <param name="axis">Its axis.</param>
    /// <param name="min">Lowest angle, degrees.</param>
    /// <param name="max">Highest angle, degrees.</param>
    /// <param name="damping">Drag on the pin.</param>
    public int Hinge(int a, int b, Vec3d at, Vec3d axis, double min = double.NegativeInfinity, double max = double.PositiveInfinity, double damping = 0) => Add(new JoinSpec
    {
        Tie = Tie.Hinge,
        A = a,
        B = b,
        At = at,
        Axis = axis,
        Min = min * KMath.PI / 180,
        Max = max * KMath.PI / 180,
        Damping = damping,
    });

    /// <summary>A motor: turns b about a.</summary>
    /// <param name="a">What it stands on.</param>
    /// <param name="b">What it turns.</param>
    /// <param name="at">The shaft.</param>
    /// <param name="axis">Its axis.</param>
    /// <param name="speed">rad/s.</param>
    /// <param name="torque">N·m.</param>
    public int Motor(int a, int b, Vec3d at, Vec3d axis, double speed, double torque) =>
        Add(new JoinSpec { Tie = Tie.Motor, A = a, B = b, At = at, Axis = axis, Speed = speed, Force = torque });

    /// <summary>A servo: turns b to an angle about a.</summary>
    /// <param name="a">What it stands on.</param>
    /// <param name="b">What it turns.</param>
    /// <param name="at">The shaft.</param>
    /// <param name="axis">Its axis.</param>
    /// <param name="torque">N·m.</param>
    /// <param name="speed">Its top speed, rad/s.</param>
    /// <param name="target">Its angle at rest, degrees.</param>
    public int Servo(int a, int b, Vec3d at, Vec3d axis, double torque, double speed = 6, double target = 0) =>
        Add(new JoinSpec { Tie = Tie.Servo, A = a, B = b, At = at, Axis = axis, Speed = speed, Force = torque, Target = target * KMath.PI / 180 });

    /// <summary>A piston: slides b along an axis of a.</summary>
    /// <param name="a">What it stands on.</param>
    /// <param name="b">What it pushes.</param>
    /// <param name="at">Where.</param>
    /// <param name="axis">Its axis.</param>
    /// <param name="force">N.</param>
    /// <param name="speed">Its top speed, m/s.</param>
    /// <param name="min">Lowest reach.</param>
    /// <param name="max">Highest reach.</param>
    public int Piston(int a, int b, Vec3d at, Vec3d axis, double force, double speed, double min, double max) =>
        Add(new JoinSpec { Tie = Tie.Piston, A = a, B = b, At = at, Axis = axis, Force = force, Speed = speed, Min = min, Max = max });

    /// <summary>A slider with nothing driving it.</summary>
    /// <param name="a">The rail.</param>
    /// <param name="b">What slides, or −1.</param>
    /// <param name="at">Where.</param>
    /// <param name="axis">Its axis.</param>
    /// <param name="min">Lowest reach.</param>
    /// <param name="max">Highest reach.</param>
    /// <param name="damping">Drag.</param>
    public int Slide(int a, int b, Vec3d at, Vec3d axis, double min, double max, double damping = 0) =>
        Add(new JoinSpec { Tie = Tie.Slider, A = a, B = b, At = at, Axis = axis, Min = min, Max = max, Damping = damping });

    /// <summary>A rope between two points.</summary>
    /// <param name="a">One part.</param>
    /// <param name="b">The other, or −1.</param>
    /// <param name="at">Where on a.</param>
    /// <param name="to">Where on b.</param>
    /// <param name="length">Its length; taut as built when null.</param>
    public int Rope(int a, int b, Vec3d at, Vec3d to, double? length = null) =>
        Add(new JoinSpec { Tie = Tie.Rope, A = a, B = b, At = at, To = to, Length = length });

    /// <summary>A spring between two points.</summary>
    /// <param name="a">One part.</param>
    /// <param name="b">The other, or −1.</param>
    /// <param name="at">Where on a.</param>
    /// <param name="to">Where on b.</param>
    /// <param name="k">Stiffness, N/m.</param>
    /// <param name="damping">Damping, N·s/m.</param>
    /// <param name="length">Its length at rest; as built when null.</param>
    public int Spring(int a, int b, Vec3d at, Vec3d to, double k, double damping = 0, double? length = null) =>
        Add(new JoinSpec { Tie = Tie.Spring, A = a, B = b, At = at, To = to, Stiffness = k, Damping = damping, Length = length });

    /// <summary>A ball joint.</summary>
    /// <param name="a">One part.</param>
    /// <param name="b">The other, or −1.</param>
    /// <param name="at">The point.</param>
    public int Socket(int a, int b, Vec3d at) => Add(new JoinSpec { Tie = Tie.Ball, A = a, B = b, At = at, To = at });

    /// <summary>A small box with a role.</summary>
    /// <param name="role">The role.</param>
    /// <param name="at">Where.</param>
    /// <param name="size">Its side.</param>
    public int Gadget(Role role, Vec3d at, double size = 0.16) =>
        Add(new PartSpec { Shape = Shape.Box(new Vec3d(size / 2, size / 2, size / 2)), Stuff = Stuff.Wood, At = at, Role = role, Mass = 1, AirCatch = 0 });

    /// <summary>A seat for the player.</summary>
    /// <param name="at">Where.</param>
    public int Seat(Vec3d at) => Set(Gadget(Role.Seat, at, 0.3), static p => p with { Mass = 4, Paint = "#e8b04a" });

    /// <summary>A bell.</summary>
    /// <param name="at">Its middle.</param>
    /// <param name="r">Its radius.</param>
    public int Bell(Vec3d at, double r) => Add(new PartSpec { Shape = Shape.Cylinder(r, r), Turn = PointX(Vec3d.Up), Stuff = Stuff.Steel, Mass = 10, At = at, Role = Role.Bell, Paint = "#f2c230", Tag = "bell", Clear = 90, AirCatch = 0 });

    /// <summary>A critter.</summary>
    /// <param name="at">Its middle.</param>
    /// <param name="tag">A name to find it by.</param>
    public int Critter(Vec3d at, string? tag = null) => Add(new PartSpec
    {
        Shape = Shape.Sphere(0.2),
        Stuff = Stuff.Rubber,
        Mass = 5,
        At = at,
        Role = Role.Critter,
        Paint = "#f7c9d4",
        Tag = tag,
        AirCatch = 0.6,
        Clear = 3,
    });

    /// <summary>A drum.</summary>
    /// <param name="at">Where.</param>
    /// <param name="period">Its turn, seconds.</param>
    /// <param name="beat">Its beat.</param>
    public int Drum(Vec3d at, double period, Beat beat = Beat.Wave) => Set(Gadget(Role.Drum, at), p => p with { Period = period, Beat = beat, Paint = "#d86a4a" });

    /// <summary>A keel.</summary>
    /// <param name="at">Where.</param>
    /// <param name="power">How hard it holds upright, N·m a radian.</param>
    public int Keel(Vec3d at, double power) => Set(Gadget(Role.Keel, at, 0.2), p => p with { Power = power, Paint = "#7fd8c8" });

    /// <summary>A relay.</summary>
    /// <param name="at">Where.</param>
    /// <param name="logic">Its rule.</param>
    /// <param name="period">Its delay or threshold.</param>
    public int Relay(Vec3d at, Logic logic, double period = 0.5) => Set(Gadget(Role.Relay, at), p => p with { Period = period, Logic = logic, Paint = "#5a7fd8" });

    /// <summary>A pressure pad, a flat box fixed to the ground.</summary>
    /// <param name="at">Where.</param>
    /// <param name="size">Full sizes.</param>
    public int Pad(Vec3d at, Vec3d size) => Set(Post(Stuff.Steel, at, size), static p => p with { Role = Role.Pad, Paint = "#d84a5a" });

    /// <summary>A lamp: sends a line along a direction, lending what it holds.</summary>
    /// <param name="at">Where.</param>
    /// <param name="to">The direction.</param>
    /// <param name="holds">What it holds.</param>
    /// <param name="strain">How far its clamp is wound.</param>
    /// <param name="post">Whether it is fixed to the world.</param>
    /// <param name="narrow">A channel, not a cone.</param>
    public int Lamp(Vec3d at, Vec3d to, double[] holds, double strain, bool post = true, bool narrow = true) => Add(new PartSpec
    {
        Shape = Shape.Box(new Vec3d(0.14, 0.14, 0.2)),
        Stuff = Stuff.Lead,
        Mass = 12,
        At = at,
        Turn = PointZ(to),
        Role = Role.Lamp,
        Holds = holds,
        Strain = strain,
        Power = 1,
        Fixed = post,
        Narrow = narrow,
        AirCatch = 0,
    });

    /// <summary>A fan that blows along a direction.</summary>
    /// <param name="at">Where.</param>
    /// <param name="to">The way it blows.</param>
    /// <param name="r">Its radius.</param>
    /// <param name="power">The air's speed, m/s.</param>
    /// <param name="mass">Its mass, kg.</param>
    /// <param name="post">Whether it is fixed to the world.</param>
    public int Fan(Vec3d at, Vec3d to, double r, double power, double mass = 4, bool post = false) => Add(new PartSpec
    {
        Shape = Shape.Cylinder(r, 0.08),
        Stuff = Stuff.Wood,
        Mass = mass,
        At = at,
        Turn = PointX(to),
        Role = Role.Fan,
        Power = power,
        Fixed = post,
        AirCatch = 0.2,
    });

    /// <summary>Run a wire.</summary>
    /// <param name="from">The part the signal comes from.</param>
    /// <param name="output">Which signal.</param>
    /// <param name="to">The part or join.</param>
    /// <param name="input">What it works.</param>
    /// <param name="gain">Its gain.</param>
    /// <param name="phase">A drum's phase.</param>
    public void Wire(int from, Out output, int to, In input, double gain = 1, double phase = 0) => Print.Wires.Add(new WireSpec(from, output, to, input, gain, phase));
}
