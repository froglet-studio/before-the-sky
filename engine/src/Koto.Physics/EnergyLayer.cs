using Koto.Math;
using Koto.Sim;

namespace Koto.Physics;

/// <summary>The four channels of the game's energy-field layer, by what each one changes.</summary>
public enum Channel
{
    /// <summary>Changes a body's charge.</summary>
    Charge,

    /// <summary>Changes a body's mass.</summary>
    Mass,

    /// <summary>Changes a body's size.</summary>
    Space,

    /// <summary>Changes a body's clock rate.</summary>
    Time,
}

/// <summary>
/// A line from a body: it lends what the body shows of its own to whatever lies along it. Open, it spreads as a cone
/// and fades with the square of the distance; confined, it stays a narrow channel and fades slowly.
/// </summary>
public sealed class FieldLine
{
    internal FieldLine(Body source, Vec3d axis, bool confined)
    {
        Source = source;
        Axis = axis;
        Confined = confined;
    }

    /// <summary>The body whose state it carries.</summary>
    public Body Source { get; }

    /// <summary>The way it points, in the source's own frame (unit): it turns with the body.</summary>
    public Vec3d Axis { get; set; }

    /// <summary>Whether it is a narrow channel that holds its strength, rather than an open cone.</summary>
    public bool Confined { get; set; }

    /// <summary>How strongly it is driven, 0 (off) to 1.</summary>
    public double Power { get; set; } = 1;

    /// <summary>The bodies it reached in the last tick.</summary>
    public IReadOnlyList<Body> Reached => Hits;

    /// <summary>
    /// Where the line ran in the last tick: from its source, to each mirror it met, to its end. Two points when nothing
    /// turned it aside.
    /// </summary>
    public IReadOnlyList<Vec3d> Path => Points;

    internal List<Vec3d> Points { get; } = [];

    /// <summary>The mirrors it met, one for each turn in <see cref="Path"/>.</summary>
    internal List<Body> Mirrors { get; } = [];

    internal List<Body> Hits { get; } = [];
}

/// <summary>
/// The energy-field layer under the rigid-body physics (its in-world name stays in canon). Each body can hold an
/// amount in each of four channels. Sources (crystals) give it out; every body leaks back toward zero into the
/// ambient reservoir. Nothing is made or destroyed, only moved, which the ledger bar checks: per channel, bodies plus
/// reservoir plus sources always equal what the sources started with.
/// <para>
/// One law for all four channels: what a body holds shows only as far as the body is strained. Stretched it shows
/// more, squeezed it shows less, at rest it shows nothing:
/// <c>factor = exp(ShowPerUnit × response × take × held × strain)</c> for mass, size and clock rate, and
/// <c>charge = ShowPerUnit × response × take × held × strain</c> (linear and signed) for charge. A material sets how
/// strongly each channel shows in it (<see cref="PhysMaterial.Take"/>), how long it keeps what it holds
/// (<see cref="PhysMaterial.Hold"/>) and how easily a force strains it (<see cref="PhysMaterial.Give"/>).
/// </para>
/// <para>
/// A body's state reaches others only along a line (<see cref="Aim"/>): the line lends what its source shows, in
/// mass, size, clock and charge, to every responsive body along it, weakened by distance and by the target's take.
/// Lines add in the exponent, so where two cross their factors multiply. Charged bodies push and pull each other
/// (<see cref="ChargeForce"/>), so a line that lends charge to a far body gives a near one a grip on it.
/// </para>
/// <para>
/// Strain comes from a clamp (<see cref="Clamp"/>, which holds any strain for nothing) or from the hand
/// (<see cref="Grip"/>, which is a force and so reaches only as far as the part's stuff and section allow).
/// Every law and rate here is data, so tuning the fiction is tuning, not a rewrite. The numbers are the ones the
/// browser lab settled (<c>labs/shared</c>), and <c>FieldLawBars</c> holds this layer to that lab's readings.
/// </para>
/// </summary>
public sealed class EnergyLayer
{
    private readonly PhysicsWorld _world;
    private readonly List<State> _states = [];
    private readonly List<double[]> _sources = [];
    private readonly double[] _reservoir = new double[4];
    private readonly double[] _created = new double[4];
    private readonly List<FieldLine> _lines = [];
    private readonly List<Body> _charged = [];
    private readonly List<Body> _mirrors = [];

    internal EnergyLayer(PhysicsWorld world) => _world = world;

    /// <summary>The lines in the world.</summary>
    public IReadOnlyList<FieldLine> Lines => _lines;

    /// <summary>An open line fades as OpenReach² / (OpenReach² + distance²): half strength at this distance, metres.</summary>
    public double OpenReach { get; set; } = 4;

    /// <summary>Half the angle of an open line's cone, radians.</summary>
    public double OpenHalfAngle { get; set; } = 0.35;

    /// <summary>Half the width of a confined line, metres.</summary>
    public double ConfinedHalfWidth { get; set; } = 0.4;

    /// <summary>A confined line fades as exp(−distance / ConfinedLength), metres.</summary>
    public double ConfinedLength { get; set; } = 60;

    /// <summary>No line reaches further than this, metres.</summary>
    public double LineRange { get; set; } = 80;

    /// <summary>
    /// The force between two charged bodies is ChargeForce × q₁ × q₂ / (distance² + ChargeSoftening²), newtons with
    /// charges in coulombs: like charges push apart, unlike pull together. The default is the real constant.
    /// </summary>
    public double ChargeForce { get; set; } = 8.9875517923e9;

    /// <summary>Keeps the force between charged bodies finite when they touch, metres.</summary>
    public double ChargeSoftening { get; set; } = 0.2;

    /// <summary>Charged bodies further apart than this do not feel each other, metres.</summary>
    public double ChargeRange { get; set; } = 40;

    /// <summary>
    /// Point a line out of a body along an axis of its own frame. Whatever the body shows of its own (its mass, size
    /// and clock factors and its charge) is lent to the responsive bodies along the line.
    /// </summary>
    /// <param name="source">The body whose state the line carries.</param>
    /// <param name="axis">The way it points, in the body's frame.</param>
    /// <param name="confined">True for a narrow channel that keeps its strength; false for an open cone.</param>
    public FieldLine Aim(Body source, Vec3d axis, bool confined = false)
    {
        Of(source);
        var line = new FieldLine(source, axis * (1 / QMath.Len(axis)), confined);
        _lines.Add(line);
        return line;
    }

    /// <summary>
    /// How hard a body the layer has made heavy pulls on everything near it: force = WellPull × (what it has gained, kg) ×
    /// (the other's mass) / (distance² + softening²). A body made light pushes away, faintly. 0 turns it off, which is
    /// the default; ordinary weight never pulls, so only a thing the layer has changed is a well.
    /// </summary>
    public double WellPull { get; set; }

    /// <summary>Keeps a well's pull finite close in, metres.</summary>
    public double WellSoftening { get; set; } = 0.6;

    /// <summary>A well reaches this far, metres.</summary>
    public double WellRange { get; set; } = 30;

    /// <summary>How many mirrors a line can turn at.</summary>
    public int MostTurns { get; set; } = 8;

    /// <summary>
    /// Let a body read its strain from a joint too: a spring that is pulled long stretches what it is made of, so whatever
    /// that holds shows by the load on it. Strain = the joint's own strain × gain, on top of any clamp or grip.
    /// </summary>
    /// <param name="b">The body that reads it.</param>
    /// <param name="j">A rope or a link.</param>
    /// <param name="gain">How much of the joint's strain it reads; below 0 reads it the other way round.</param>
    public void Feel(Body b, Joint j, double gain)
    {
        var s = Of(b);
        s.Felt = j;
        s.FeltGain = gain;
        b.Wake();
    }

    /// <summary>
    /// Whether a body lies on a line's path, whatever the line's power, and how much of the source's state reaches
    /// it there (1 at the source, falling with distance).
    /// </summary>
    /// <param name="line">The line.</param>
    /// <param name="o">The body.</param>
    /// <param name="strength">The share that reaches it, 0 to 1.</param>
    public bool Covers(FieldLine line, Body o, out double strength)
    {
        strength = 0;
        var src = line.Source;
        if (o == src || !o.Alive || !src.Alive)
        {
            return false;
        }

        var d = src.Rotation.Rotate(line.Axis);
        if (line.Mirrors.Count > 0)
        {
            return CoversPath(line, o, out strength);
        }

        var rel = o.Position - src.Position;
        double along = Vec3d.Dot(rel, d);
        if (along <= 0 || along > LineRange)
        {
            return false;
        }

        double aside = QMath.Len(rel - (d * along));
        double width = line.Confined ? ConfinedHalfWidth : KMath.Tan(OpenHalfAngle) * along;
        if (aside > width + o.BoundRadius)
        {
            return false;
        }

        strength = line.Confined
            ? KMath.Exp(-along / ConfinedLength)
            : OpenReach * OpenReach / ((OpenReach * OpenReach) + (along * along));
        return true;
    }

    private bool CoversPath(FieldLine line, Body o, out double strength)
    {
        strength = 0;
        double before = 0;
        for (int i = 0; i + 1 < line.Points.Count; i++)
        {
            var from = line.Points[i];
            var step = line.Points[i + 1] - from;
            double len = QMath.Len(step);
            if (len < 1e-9)
            {
                continue;
            }

            var d = step * (1 / len);
            var rel = o.Position - from;
            double along = Vec3d.Dot(rel, d);
            bool last = i + 2 == line.Points.Count;
            if (along > 0 && (last || along < len + o.BoundRadius))
            {
                double far = before + along;
                double width = line.Confined ? ConfinedHalfWidth : KMath.Tan(OpenHalfAngle) * far;
                if (far <= LineRange && QMath.Len(rel - (d * along)) <= width + o.BoundRadius)
                {
                    strength = line.Confined ? KMath.Exp(-far / ConfinedLength) : OpenReach * OpenReach / ((OpenReach * OpenReach) + (far * far));
                    return true;
                }
            }

            before += len;
        }

        return false;
    }

    /// <summary>Follow a line from its source, turning it at each mirror it meets.</summary>
    private void Trace(FieldLine line)
    {
        line.Points.Clear();
        line.Mirrors.Clear();
        var at = line.Source.Position;
        var d = line.Source.Rotation.Rotate(line.Axis);
        double left = LineRange;
        Body from = line.Source;
        line.Points.Add(at);
        while (_mirrors.Count > 0 && line.Mirrors.Count < MostTurns)
        {
            Body? hit = null;
            double near = left;
            var normal = Vec3d.Zero;
            foreach (var m in _mirrors)
            {
                if (m != from && m.Alive && MeetsBox(m, at, d, out double t, out var n) && t < near)
                {
                    near = t;
                    hit = m;
                    normal = n;
                }
            }

            if (hit is null)
            {
                break;
            }

            at = at.AddScaled(d, near);
            left -= near;
            line.Points.Add(at);
            line.Mirrors.Add(hit);
            d = d.AddScaled(normal, -2 * Vec3d.Dot(d, normal));
            from = hit;
        }

        line.Points.Add(at.AddScaled(d, left));
    }

    /// <summary>Where a ray meets a body's box (a ball counts as its box).</summary>
    private static bool MeetsBox(Body m, Vec3d at, Vec3d d, out double t, out Vec3d normal)
    {
        var o = m.Rotation.InverseRotate(at - m.Position);
        var v = m.Rotation.InverseRotate(d);
        var h = m.HalfExtents;
        double enter = 0, leave = double.PositiveInfinity;
        int face = -1;
        double sign = 1;
        t = 0;
        normal = Vec3d.Zero;
        for (int i = 0; i < 3; i++)
        {
            double oi = i == 0 ? o.X : i == 1 ? o.Y : o.Z, vi = i == 0 ? v.X : i == 1 ? v.Y : v.Z, hi = i == 0 ? h.X : i == 1 ? h.Y : h.Z;
            if (KMath.Abs(vi) < 1e-12)
            {
                if (KMath.Abs(oi) > hi)
                {
                    return false;
                }

                continue;
            }

            double t0 = (-hi - oi) / vi, t1 = (hi - oi) / vi;
            if (t0 > t1)
            {
                (t0, t1) = (t1, t0);
            }

            if (t0 > enter)
            {
                enter = t0;
                face = i;
                sign = vi > 0 ? -1 : 1;
            }

            leave = KMath.Min(leave, t1);
        }

        if (face < 0 || enter > leave)
        {
            return false;
        }

        t = enter;
        normal = m.Rotation.Rotate(face == 0 ? new Vec3d(sign, 0, 0) : face == 1 ? new Vec3d(0, sign, 0) : new Vec3d(0, 0, sign));
        return true;
    }

    /// <summary>Make a body a mirror: lines that meet it bounce off it instead of going on.</summary>
    /// <param name="b">The body.</param>
    public void Mirror(Body b) => _mirrors.Add(b);

    /// <summary>Whether a body turns lines aside.</summary>
    /// <param name="b">The body.</param>
    public bool IsMirror(Body b) => _mirrors.Contains(b);

    private void Wells(double dt)
    {
        double soft = WellSoftening * WellSoftening, range = WellRange * WellRange;
        foreach (var a in _world.Bodies)
        {
            if (!a.Alive || a.Id >= _states.Count || KMath.Abs(_states[a.Id].Log[1]) < 1e-3)
            {
                continue;
            }

            // what it has gained over its own weight; a fixed body counts as what its stuff would weigh
            double own = a.BaseMass > 0 ? a.BaseMass : a.Material.Density * a.Shape.Volume(1);
            double gained = own * (KMath.Exp(_states[a.Id].Log[1]) - 1);
            foreach (var b in _world.Bodies)
            {
                if (b == a || !b.Alive || b.InvMass == 0)
                {
                    continue;
                }

                // where they will be, on average, over the tick this push lasts: a push read off old places feeds an orbit
                var d = a.Position - b.Position + ((a.Velocity - b.Velocity) * (0.4375 * dt));
                double r2 = QMath.Len2(d);
                if (r2 > range || r2 < 1e-9)
                {
                    continue;
                }

                var pull = d * (WellPull * gained * b.Mass / ((r2 + soft) * KMath.Sqrt(r2)));
                if (b.Asleep && QMath.Len2(pull) < 0.25 * b.Mass * b.Mass)
                {
                    continue;
                }

                b.Force += pull;
                a.Force -= pull;
                EnergyAdded += dt * (Vec3d.Dot(pull, b.Velocity * b.ClockRate) - Vec3d.Dot(pull, a.Velocity * a.ClockRate));
            }
        }
    }

    /// <summary>Take a line away.</summary>
    /// <param name="line">The line.</param>
    public void Drop(FieldLine line) => _lines.Remove(line);

    /// <summary>What the lines lend a body now in a channel: the factor for mass, size and clock (1 is none).</summary>
    /// <param name="b">The body.</param>
    /// <param name="c">The channel.</param>
    public double Lent(Body b, Channel c) =>
        b.Id < _states.Count && c != Channel.Charge ? KMath.Exp(_states[b.Id].Lent[(int)c]) : 1;

    /// <summary>Share of what a body holds that leaks away per second, per channel, before the material's hold.</summary>
    public double[] LeakPerSecond { get; } = [0.003, 0.003, 0.003, 0.003];

    /// <summary>
    /// What one unit shows at full strain, per channel: coulombs for charge, and the natural log of the factor for
    /// mass, size and clock rate (so 60 units at 0.03 make a fully stretched body e^1.8 ≈ 6 times its mass).
    /// </summary>
    public double[] ShowPerUnit { get; } = [2e-6, 0.03, 0.012, 0.012];

    /// <summary>The fastest a shown property moves, per second: coulombs for charge, natural-log units for the rest.</summary>
    public double[] MaxRatePerSecond { get; } = [0.02, 3, 0.6, 6];

    /// <summary>
    /// The least a body's mass, size and clock factors can be, as natural logs (index by channel; charge unused):
    /// 0.001 of its mass, a quarter of its size, a fiftieth of its clock rate.
    /// </summary>
    public double[] LeastLog { get; } = [0, -6.907755278982137, -1.3862943611198906, -3.912023005428146];

    /// <summary>The most they can be, as natural logs: 50 times its mass, 4 times its size, 20 times its clock rate.</summary>
    public double[] MostLog { get; } = [0, 3.912023005428146, 1.3862943611198906, 2.995732273553991];

    /// <summary>A wash multiplies the leak by 2^(door × this): 5 makes a sealed body keep 32 times as long.</summary>
    public double LeakDoor { get; set; } = 5;

    /// <summary>The hand's grip, newtons. What it can strain depends on the part (<see cref="HandReach"/>).</summary>
    public double HandGrip { get; set; } = 2500;

    /// <summary>Seconds over which the strain a body reads follows what is set on it.</summary>
    public double StrainSmoothing { get; set; } = 0.15;

    /// <summary>
    /// Energy the layer has added to the world by changing masses and sizes, J, signed (kinetic plus potential in the
    /// body's own gravity). A bar that checks for free energy subtracts this, as it does the effects' log.
    /// </summary>
    public double EnergyAdded { get; private set; }

    /// <summary>What has leaked out of bodies into the ambient field, per channel.</summary>
    public ReadOnlySpan<double> Reservoir => _reservoir;

    /// <summary>Add a source (a crystal) holding amounts in each channel; returns its id.</summary>
    /// <param name="amounts">Four amounts, in channel order.</param>
    public int AddSource(params double[] amounts)
    {
        var a = new double[4];
        for (int c = 0; c < 4 && c < amounts.Length; c++)
        {
            a[c] = amounts[c];
            _created[c] += amounts[c];
        }

        _sources.Add(a);
        return _sources.Count - 1;
    }

    /// <summary>What a source has left.</summary>
    /// <param name="source">Its id.</param>
    /// <param name="c">The channel.</param>
    public double SourceLeft(int source, Channel c) => _sources[source][(int)c];

    private State Of(Body b)
    {
        while (_states.Count <= b.Id)
        {
            _states.Add(new State());
        }

        return _states[b.Id];
    }

    /// <summary>What a body holds in a channel.</summary>
    /// <param name="b">The body.</param>
    /// <param name="c">The channel.</param>
    public double HeldBy(Body b, Channel c) => b.Id < _states.Count ? _states[b.Id].Held[(int)c] : 0;

    /// <summary>Move an amount from a source into a body (as much as the source has).</summary>
    /// <param name="source">The source's id.</param>
    /// <param name="b">The body.</param>
    /// <param name="c">The channel.</param>
    /// <param name="amount">How much.</param>
    /// <returns>How much moved.</returns>
    public double Infuse(int source, Body b, Channel c, double amount)
    {
        var s = _sources[source];
        double moved = System.Math.Clamp(amount, 0, s[(int)c]);
        s[(int)c] -= moved;
        Of(b).Held[(int)c] += moved;
        b.Wake();
        return moved;
    }

    /// <summary>
    /// Hold a body at a strain with a clamp. A clamp is not a force: it holds any body at any strain, for nothing,
    /// until it is released. The body reads the clamp alone, whatever the hand does.
    /// </summary>
    /// <param name="b">The body.</param>
    /// <param name="strain">−1 (squeezed) to +1 (stretched).</param>
    /// <param name="bend">−1 to +1: one face stretched and the other squeezed by this much.</param>
    public void Clamp(Body b, double strain, double bend = 0)
    {
        var s = Of(b);
        s.Clamped = true;
        s.Clamp = KMath.Clamp(strain, -1, 1);
        s.ClampBend = KMath.Clamp(bend, -1, 1);
        b.Wake();
    }

    /// <summary>Take a body's clamp off: it eases back to rest.</summary>
    /// <param name="b">The body.</param>
    public void Release(Body b)
    {
        var s = Of(b);
        s.Clamped = false;
        s.Clamp = 0;
        s.ClampBend = 0;
        b.Wake();
    }

    /// <summary>
    /// How far the hand can strain a body, 0 to 1. The grip is a force: stretch and squeeze work the body's smallest
    /// cross-section (force / (give × section)); a bend is a lever over its length (1.5 F L / (give × w t²)), so a long
    /// thin bar bends in the hand and a block does not. A material with no give cannot be strained by hand at all.
    /// </summary>
    /// <param name="b">The body.</param>
    /// <param name="bend">True for a bend, false for stretch and squeeze.</param>
    public double HandReach(Body b, bool bend)
    {
        double give = b.Material.Give;
        if (give <= 0)
        {
            return 0;
        }

        // the three full sizes at rest, smallest first
        double x, y, z;
        if (b.Shape.Kind == ShapeKind.Sphere)
        {
            x = y = z = 2 * b.Shape.Radius;
        }
        else
        {
            var h = b.Shape.HalfExtents;
            x = 2 * h.X;
            y = 2 * h.Y;
            z = 2 * h.Z;
        }

        double t = KMath.Min(x, KMath.Min(y, z));
        double l = KMath.Max(x, KMath.Max(y, z));
        double w = x + y + z - t - l;
        double reach = bend ? 1.5 * HandGrip * l / (give * w * t * t) : HandGrip / (give * t * w);
        return KMath.Min(1, reach);
    }

    /// <summary>
    /// The hand's grip on a body: a wish to stretch (+1), squeeze (−1) or bend it. What the body gives is the wish
    /// times <see cref="HandReach"/>. A clamped body ignores the hand. Call <see cref="LetGo"/> when the hand leaves.
    /// </summary>
    /// <param name="b">The body.</param>
    /// <param name="wish">−1 to +1.</param>
    /// <param name="bendWish">−1 to +1.</param>
    /// <returns>The share of the wish the body gives, 0 to 1 (the bend's when a bend is asked for).</returns>
    public double Grip(Body b, double wish, double bendWish = 0)
    {
        var s = Of(b);
        double ks = HandReach(b, false);
        double kb = HandReach(b, true);
        s.Gripped = wish != 0 || bendWish != 0;
        s.Grip = KMath.Clamp(wish, -1, 1) * ks;
        s.GripBend = KMath.Clamp(bendWish, -1, 1) * kb;
        b.Wake();
        return bendWish != 0 ? kb : ks;
    }

    /// <summary>The hand lets a body go.</summary>
    /// <param name="b">The body.</param>
    public void LetGo(Body b)
    {
        var s = Of(b);
        s.Gripped = false;
        s.Grip = 0;
        s.GripBend = 0;
        b.Wake();
    }

    /// <summary>The factor a body shows now in a channel: its mass, size or clock rate over its own at rest (1 for charge).</summary>
    /// <param name="b">The body.</param>
    /// <param name="c">The channel.</param>
    public double Shown(Body b, Channel c) =>
        b.Id < _states.Count && c != Channel.Charge ? KMath.Exp(_states[b.Id].Log[(int)c]) : 1;

    /// <summary>The charge the layer shows on one face of a body, coulombs: face 0 is the stretched side of a bend.</summary>
    /// <param name="b">The body.</param>
    /// <param name="face">0 or 1.</param>
    public double FaceCharge(Body b, int face)
    {
        if (b.Id >= _states.Count)
        {
            return 0;
        }

        double k = ShowPerUnit[0] * b.Material.FieldResponse * b.Material.TakeCharge * _states[b.Id].Held[0];
        return 0.5 * k * KMath.Clamp(b.Strain + (face == 0 ? b.Bend : -b.Bend), -1, 1);
    }

    /// <summary>Seconds for half of what a body holds in a channel to leak away, as it stands now.</summary>
    /// <param name="b">The body.</param>
    /// <param name="c">The channel.</param>
    public double HalfLife(Body b, Channel c)
    {
        double rate = LeakRate(b, (int)c);
        return rate > 0 ? 0.6931471805599453 / rate : double.PositiveInfinity;
    }

    private double LeakRate(Body b, int c) =>
        LeakPerSecond[c] * b.Material.Hold * KMath.Exp(0.6931471805599453 * b.Door * LeakDoor) * b.ClockRate;

    /// <summary>The ledger total for a channel: bodies plus reservoir plus sources.</summary>
    /// <param name="c">The channel.</param>
    public double Total(Channel c)
    {
        double t = _reservoir[(int)c];
        foreach (var s in _states)
        {
            t += s.Held[(int)c];
        }

        foreach (var s in _sources)
        {
            t += s[(int)c];
        }

        return t;
    }

    /// <summary>What the sources started with in a channel (the ledger's other side).</summary>
    /// <param name="c">The channel.</param>
    public double Created(Channel c) => _created[(int)c];

    /// <summary>Leak, follow the strain, then show what each responsive body holds as far as it is strained.</summary>
    internal void Step(double dt)
    {
        double follow = KMath.Min(1, dt / StrainSmoothing);
        for (int id = 0; id < _states.Count; id++)
        {
            var s = _states[id];
            var b = _world.Bodies[id];
            double[] h = s.Held;
            for (int c = 0; c < 4; c++)
            {
                if (h[c] == 0)
                {
                    continue;
                }

                // a removed body gives everything back; a live one leaks on its own clock, by its stuff and its wash
                double leak = b.Alive ? h[c] * KMath.Min(1, LeakRate(b, c) * dt) : h[c];
                h[c] -= leak;
                _reservoir[c] += leak;
            }

            if (!b.Alive)
            {
                continue;
            }

            // the strain it reads: a clamp's alone, or else the hand's
            double wantStrain = s.Clamped ? s.Clamp : s.Gripped ? s.Grip : 0;
            if (s.Felt is Joint felt && !felt.Broken)
            {
                wantStrain = KMath.Clamp(wantStrain + (felt.Strain * s.FeltGain), -1, 1);
            }

            double wantBend = s.Clamped ? s.ClampBend : s.Gripped ? s.GripBend : 0;
            b.Strain = Settle(b.Strain, wantStrain, follow);
            b.Bend = Settle(b.Bend, wantBend, follow);

            for (int c = 0; c < 4; c++)
            {
                s.Lent[c] = 0;
            }

            double r = b.Material.FieldResponse;
            if (r == 0)
            {
                continue;
            }

            Own(b, s, r, dt);
        }

        Lend();
        _charged.Clear();
        for (int id = 0; id < _states.Count; id++)
        {
            var b = _world.Bodies[id];
            if (b.Alive && b.Material.FieldResponse != 0)
            {
                Show(b, _states[id], dt);
                if (b.Charge != 0)
                {
                    _charged.Add(b);
                }
            }
        }

        PushAndPull(dt);
        if (WellPull != 0)
        {
            Wells(dt);
        }
    }

    /// <summary>
    /// Charged bodies push and pull each other, equal and opposite, for the coming tick. The work those forces do
    /// goes on the layer's log like every other energy it adds.
    /// </summary>
    private void PushAndPull(double dt)
    {
        if (ChargeForce == 0)
        {
            return;
        }

        double soft = ChargeSoftening * ChargeSoftening, range = ChargeRange * ChargeRange;
        for (int i = 0; i < _charged.Count; i++)
        {
            var a = _charged[i];
            for (int k = i + 1; k < _charged.Count; k++)
            {
                var b = _charged[k];
                var d = b.Position - a.Position;
                double r2 = QMath.Len2(d);
                if (r2 > range || r2 < 1e-12 || (a.InvMass == 0 && b.InvMass == 0))
                {
                    continue;
                }

                // along d from a to b: positive pushes them apart
                double f = ChargeForce * a.Charge * b.Charge / (r2 + soft);
                var push = d * (f / KMath.Sqrt(r2));
                a.Force -= push;
                b.Force += push;
                EnergyAdded += dt * (Vec3d.Dot(push, b.Velocity * b.ClockRate) - Vec3d.Dot(push, a.Velocity * a.ClockRate));
            }
        }
    }

    /// <summary>Every line lends what its source shows of its own to the responsive bodies along it.</summary>
    private void Lend()
    {
        foreach (var line in _lines)
        {
            line.Hits.Clear();
            Trace(line);
            var src = line.Source;
            if (!src.Alive || line.Power <= 0)
            {
                continue;
            }

            double[] own = _states[src.Id].Own;
            double charge = _states[src.Id].OwnCharge;
            if (own[1] == 0 && own[2] == 0 && own[3] == 0 && charge == 0)
            {
                continue;
            }

            foreach (var o in _world.Bodies)
            {
                double r = o.Material.FieldResponse;
                if (r == 0 || !Covers(line, o, out double f))
                {
                    continue;
                }

                f *= line.Power;
                var t = Of(o);
                t.Lent[0] += f * charge * r * o.Material.TakeCharge;
                for (int c = 1; c < 4; c++)
                {
                    t.Lent[c] += f * own[c] * r * o.Material.Take((Channel)c);
                }

                line.Hits.Add(o);
            }
        }
    }

    /// <summary>Pour what a body holds in a channel back into a source.</summary>
    /// <param name="source">The source, from <see cref="AddSource"/>.</param>
    /// <param name="b">The body.</param>
    /// <param name="c">The channel.</param>
    /// <returns>How much came out.</returns>
    public double Drain(int source, Body b, Channel c)
    {
        var s = Of(b);
        double had = s.Held[(int)c];
        s.Held[(int)c] = 0;
        _sources[source][(int)c] += had;
        b.Wake();
        return had;
    }

    /// <summary>
    /// Bring a body at once to what its clamp calls for, instead of getting there at the layer's own pace: for setting a scene
    /// out with things already wound.
    /// </summary>
    /// <param name="b">The body.</param>
    public void Settle(Body b)
    {
        var s = Of(b);
        double r = b.Material.FieldResponse;
        if (!s.Clamped || r == 0)
        {
            return;
        }

        b.Strain = s.Clamp;
        b.Bend = s.ClampBend;
        Own(b, s, r, double.PositiveInfinity);
        for (int c = 1; c < 4; c++)
        {
            s.Log[c] = KMath.Clamp(s.Own[c], LeastLog[c], MostLog[c]);
        }

        b.Charge = s.OwnCharge;
        if (b.BaseMass > 0)
        {
            b.SetMass(b.BaseMass * KMath.Exp(s.Log[(int)Channel.Mass]));
        }

        _world.SetSize(b, KMath.Exp(s.Log[(int)Channel.Space]));
        b.ClockRate = KMath.Exp(s.Log[(int)Channel.Time]);
    }

    private static double Settle(double now, double want, double follow)
    {
        double next = now + ((want - now) * follow);
        return KMath.Abs(next - want) < 1e-9 ? want : next;
    }

    /// <summary>What a body shows of its own: what it holds, as far as it is strained.</summary>
    private void Own(Body b, State s, double r, double dt)
    {
        double[] h = s.Held;
        for (int c = 1; c < 4; c++)
        {
            double take = b.Material.Take((Channel)c);
            double want = ShowPerUnit[c] * r * take * h[c] * b.Strain;
            want = KMath.Clamp(want, LeastLog[c], MostLog[c]);
            double step = MaxRatePerSecond[c] * dt;
            s.Own[c] += KMath.Clamp(want - s.Own[c], -step, step);
        }

        s.OwnCharge = ShowPerUnit[0] * r * b.Material.TakeCharge * h[0] * b.Strain;
    }

    /// <summary>Show a body's own state and what the lines lend it, together.</summary>
    private void Show(Body b, State s, double dt)
    {
        double[] log = s.Log;
        bool changed = false;
        for (int c = 1; c < 4; c++)
        {
            double want = KMath.Clamp(s.Own[c] + s.Lent[c], LeastLog[c], MostLog[c]);
            double step = MaxRatePerSecond[c] * dt;
            double next = log[c] + KMath.Clamp(want - log[c], -step, step);
            if (next != log[c])
            {
                log[c] = next;
                changed = true;
            }
        }

        b.Charge = s.OwnCharge + s.Lent[0];
        if (!changed)
        {
            return;
        }

        double before = EnergyOf(b);
        if (b.BaseMass > 0)
        {
            b.SetMass(b.BaseMass * KMath.Exp(log[(int)Channel.Mass]));
        }

        double size = KMath.Exp(log[(int)Channel.Space]);
        if (size != b.SizeScale)
        {
            _world.SetSize(b, size);
        }

        b.ClockRate = KMath.Exp(log[(int)Channel.Time]);
        b.Wake();
        EnergyAdded += EnergyOf(b) - before;
    }

    private static double EnergyOf(Body b) =>
        b.InvMass > 0 ? b.KineticEnergy - (Vec3d.Dot(b.Gravity, b.Position) / b.InvMass) : 0;

    /// <summary>Hash of every amount held, every clamp and grip, what is shown, the reservoir and the sources.</summary>
    public ulong Hash()
    {
        var hs = new StateHasher();
        foreach (var s in _states)
        {
            foreach (double v in s.Held)
            {
                hs.Add(v);
            }

            foreach (double v in s.Log)
            {
                hs.Add(v);
            }

            foreach (double v in s.Own)
            {
                hs.Add(v);
            }

            hs.Add(s.Clamped ? 1.0 : 0.0);
            hs.Add(s.Clamp);
            hs.Add(s.ClampBend);
            hs.Add(s.Gripped ? 1.0 : 0.0);
            hs.Add(s.Grip);
            hs.Add(s.GripBend);
        }

        foreach (var line in _lines)
        {
            hs.Add((long)line.Source.Id);
            hs.Add(line.Axis.X);
            hs.Add(line.Axis.Y);
            hs.Add(line.Axis.Z);
            hs.Add(line.Confined ? 1.0 : 0.0);
            hs.Add(line.Power);
        }

        foreach (double v in _reservoir)
        {
            hs.Add(v);
        }

        foreach (var s in _sources)
        {
            foreach (double v in s)
            {
                hs.Add(v);
            }
        }

        return hs.Value;
    }

    private sealed class State
    {
        public readonly double[] Held = new double[4];

        // ln of the mass, size and clock factors shown now (index by channel; charge unused)
        public readonly double[] Log = new double[4];

        // ln of the factors it shows of its own, before any line; and what the lines lend it this tick
        public readonly double[] Own = new double[4];
        public readonly double[] Lent = new double[4];
        public double OwnCharge;
        public bool Clamped;
        public double Clamp;
        public double ClampBend;
        public bool Gripped;
        public double Grip;
        public double GripBend;
        public Joint? Felt;
        public double FeltGain;
    }
}
