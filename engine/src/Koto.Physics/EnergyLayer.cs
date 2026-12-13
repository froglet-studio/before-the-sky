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
/// reservoir plus sources always equal what the sources started with. Bodies whose material answers the field
/// (<see cref="PhysMaterial.FieldResponse"/> not 0) change mass, size and clock rate with what they hold. Every law
/// and rate here is data, so tuning the fiction is tuning, not a rewrite.
/// </summary>
public sealed class EnergyLayer
{
    private readonly PhysicsWorld _world;
    private readonly List<double[]> _held = [];
    private readonly List<double[]> _sources = [];
    private readonly double[] _reservoir = new double[4];
    private readonly double[] _created = new double[4];

    internal EnergyLayer(PhysicsWorld world) => _world = world;

    /// <summary>Share of what a body holds that leaks away per second, per channel.</summary>
    public double[] LeakPerSecond { get; } = [0.1, 0.1, 0.1, 0.1];

    /// <summary>Mass gained per unit held in the mass channel, as a share of the body's mass (times its response).</summary>
    public double MassPerUnit { get; set; } = 0.1;

    /// <summary>Size gained per unit held in the space channel, as a share (times its response).</summary>
    public double SizePerUnit { get; set; } = 0.1;

    /// <summary>Clock rate gained per unit held in the time channel (times its response); negative slows.</summary>
    public double ClockPerUnit { get; set; } = -0.1;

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

    private double[] Held(Body b)
    {
        while (_held.Count <= b.Id)
        {
            _held.Add(new double[4]);
        }

        return _held[b.Id];
    }

    /// <summary>What a body holds in a channel.</summary>
    /// <param name="b">The body.</param>
    /// <param name="c">The channel.</param>
    public double HeldBy(Body b, Channel c) => b.Id < _held.Count ? _held[b.Id][(int)c] : 0;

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
        Held(b)[(int)c] += moved;
        return moved;
    }

    /// <summary>The ledger total for a channel: bodies plus reservoir plus sources.</summary>
    /// <param name="c">The channel.</param>
    public double Total(Channel c)
    {
        double t = _reservoir[(int)c];
        foreach (var h in _held)
        {
            t += h[(int)c];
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

    /// <summary>Leak, then apply each responsive body's mass, size and clock from what it holds.</summary>
    internal void Step(double dt)
    {
        for (int id = 0; id < _held.Count; id++)
        {
            var h = _held[id];
            var b = _world.Bodies[id];
            for (int c = 0; c < 4; c++)
            {
                if (h[c] == 0)
                {
                    continue;
                }

                // a removed body gives everything back
                double leak = b.Alive ? h[c] * System.Math.Min(1, LeakPerSecond[c] * dt) : h[c];
                h[c] -= leak;
                _reservoir[c] += leak;
            }

            double r = b.Material.FieldResponse;
            if (!b.Alive || r == 0)
            {
                continue;
            }

            if (b.BaseMass > 0)
            {
                b.SetMass(b.BaseMass * System.Math.Max(0.01, 1 + (MassPerUnit * r * h[(int)Channel.Mass])));
            }

            double size = System.Math.Max(0.01, 1 + (SizePerUnit * r * h[(int)Channel.Space]));
            if (size != b.SizeScale)
            {
                _world.SetSize(b, size);
            }

            b.ClockRate = System.Math.Max(0, 1 + (ClockPerUnit * r * h[(int)Channel.Time]));
        }
    }

    /// <summary>Hash of every amount held, the reservoir and the sources.</summary>
    public ulong Hash()
    {
        var hs = new StateHasher();
        foreach (var h in _held)
        {
            foreach (double v in h)
            {
                hs.Add(v);
            }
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
}
