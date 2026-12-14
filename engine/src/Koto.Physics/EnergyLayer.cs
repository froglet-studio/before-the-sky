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

    internal EnergyLayer(PhysicsWorld world) => _world = world;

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
            double wantBend = s.Clamped ? s.ClampBend : s.Gripped ? s.GripBend : 0;
            b.Strain = Settle(b.Strain, wantStrain, follow);
            b.Bend = Settle(b.Bend, wantBend, follow);

            double r = b.Material.FieldResponse;
            if (r == 0)
            {
                continue;
            }

            Show(b, s, r, dt);
        }
    }

    private static double Settle(double now, double want, double follow)
    {
        double next = now + ((want - now) * follow);
        return KMath.Abs(next - want) < 1e-9 ? want : next;
    }

    private void Show(Body b, State s, double r, double dt)
    {
        double[] h = s.Held;
        double[] log = s.Log;
        bool changed = false;
        for (int c = 1; c < 4; c++)
        {
            double take = b.Material.Take((Channel)c);
            double want = ShowPerUnit[c] * r * take * h[c] * b.Strain;
            want = KMath.Clamp(want, LeastLog[c], MostLog[c]);
            double step = MaxRatePerSecond[c] * dt;
            double next = log[c] + KMath.Clamp(want - log[c], -step, step);
            if (next != log[c])
            {
                log[c] = next;
                changed = true;
            }
        }

        b.Charge = ShowPerUnit[0] * r * b.Material.TakeCharge * h[0] * b.Strain;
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

            hs.Add(s.Clamped ? 1.0 : 0.0);
            hs.Add(s.Clamp);
            hs.Add(s.ClampBend);
            hs.Add(s.Gripped ? 1.0 : 0.0);
            hs.Add(s.Grip);
            hs.Add(s.GripBend);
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
        public bool Clamped;
        public double Clamp;
        public double ClampBend;
        public bool Gripped;
        public double Grip;
        public double GripBend;
    }
}
