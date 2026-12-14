using Koto.Math;
using Koto.Sim;

namespace Koto.Physics;

/// <summary>
/// Liquid at the small scale: splashes and poured liquid as position-based fluid particles (Macklin and Müller's
/// PBF). Each particle carries a fixed volume. A particle that falls back under the water's surface, or comes to rest
/// on the ground for <see cref="SettleTicks"/> ticks, goes back into the shallow-water grid, so liquid volume is conserved across the
/// two scales. Neighbours are found through a spatial hash whose order depends only on positions and indices.
/// </summary>
public sealed class Fluid
{
    private const int TableSize = 1 << 14;

    private readonly List<Vec3d> _x = [];
    private readonly List<Vec3d> _v = [];
    private readonly List<int> _rest = [];
    private Vec3d[] _p = [];
    private double[] _lambda = [];
    private double[] _density = [];
    private readonly int[] _cellStart = new int[TableSize + 1];
    private readonly int[] _cursor = new int[TableSize];
    private int[] _sorted = [];
    private int[] _key = [];

    /// <summary>Make an empty particle system.</summary>
    /// <param name="spacing">Rest spacing between particles, metres (each carries spacing³ of liquid).</param>
    public Fluid(double spacing)
    {
        Spacing = spacing;
        H = spacing * 2;
    }

    /// <summary>Rest spacing, metres.</summary>
    public double Spacing { get; }

    /// <summary>Kernel radius, metres.</summary>
    public double H { get; }

    /// <summary>Rest density, kg/m³.</summary>
    public double RestDensity { get; set; } = 1000;

    /// <summary>Density solve iterations per substep.</summary>
    public int Iterations { get; set; } = 3;

    /// <summary>Substeps per tick.</summary>
    public int Substeps { get; set; } = 2;

    /// <summary>XSPH viscosity (0 to 1).</summary>
    public double Viscosity { get; set; } = 0.02;

    /// <summary>A particle slower than this (m/s) is at rest.</summary>
    public double SettleSpeed { get; set; } = 0.3;

    /// <summary>Ticks at rest before it joins the water grid.</summary>
    public int SettleTicks { get; set; } = 30;

    /// <summary>The volume each particle carries, m³.</summary>
    public double ParticleVolume => Spacing * Spacing * Spacing;

    /// <summary>How many particles there are.</summary>
    public int Count => _x.Count;

    /// <summary>Particle positions, for drawing.</summary>
    public IReadOnlyList<Vec3d> Positions => _x;

    /// <summary>Particle velocities.</summary>
    public IReadOnlyList<Vec3d> Velocities => _v;

    /// <summary>Total volume in particles, m³.</summary>
    public double Volume() => _x.Count * ParticleVolume;

    /// <summary>Add one particle.</summary>
    /// <param name="x">Position.</param>
    /// <param name="v">Velocity.</param>
    public void Add(Vec3d x, Vec3d v)
    {
        _x.Add(x);
        _v.Add(v);
        _rest.Add(0);
    }

    /// <summary>Add a block of particles at rest spacing.</summary>
    /// <param name="min">The block's low corner.</param>
    /// <param name="nx">Particles along x.</param>
    /// <param name="ny">Particles along y.</param>
    /// <param name="nz">Particles along z.</param>
    /// <param name="v">Their velocity.</param>
    public void AddBlock(Vec3d min, int nx, int ny, int nz, Vec3d v)
    {
        for (int y = 0; y < ny; y++)
        {
            for (int z = 0; z < nz; z++)
            {
                for (int x = 0; x < nx; x++)
                {
                    Add(min + new Vec3d((x + 0.5) * Spacing, (y + 0.5) * Spacing, (z + 0.5) * Spacing), v);
                }
            }
        }
    }

    /// <summary>The mean density over particles with at least a few neighbours, as a share of rest density.</summary>
    public double MeanDensityRatio()
    {
        double sum = 0;
        int n = 0;
        for (int i = 0; i < _density.Length && i < _x.Count; i++)
        {
            if (_density[i] > 0)
            {
                sum += _density[i];
                n++;
            }
        }

        return n == 0 ? 0 : sum / n / RestDensity;
    }

    private double Mass => RestDensity * ParticleVolume;

    private double Poly6(double r2)
    {
        double h2 = H * H;
        if (r2 >= h2)
        {
            return 0;
        }

        double d = h2 - r2;
        return 315.0 / (64.0 * KMath.PI * H * H * H * H * H * H * H * H * H) * d * d * d;
    }

    private Vec3d SpikyGrad(Vec3d r)
    {
        double l = QMath.Len(r);
        if (l >= H || l < 1e-12)
        {
            return Vec3d.Zero;
        }

        double d = H - l;
        double k = -45.0 / (KMath.PI * H * H * H * H * H * H) * d * d / l;
        return r * k;
    }

    private int Hash(Vec3d p)
    {
        int ix = (int)KMath.Floor(p.X / H), iy = (int)KMath.Floor(p.Y / H), iz = (int)KMath.Floor(p.Z / H);
        return HashCell(ix, iy, iz);
    }

    private static int HashCell(int ix, int iy, int iz) =>
        (int)((uint)((ix * 92837111) ^ (iy * 689287499) ^ (iz * 283923481)) % TableSize);

    private void BuildGrid(int n)
    {
        if (_sorted.Length < n)
        {
            _sorted = new int[n * 2];
            _key = new int[n * 2];
        }

        Array.Clear(_cellStart);
        for (int i = 0; i < n; i++)
        {
            _key[i] = Hash(_p[i]);
            _cellStart[_key[i] + 1]++;
        }

        for (int k = 0; k < TableSize; k++)
        {
            _cellStart[k + 1] += _cellStart[k];
        }

        // counting sort, stable: particles in a bucket stay in index order
        Array.Copy(_cellStart, _cursor, TableSize);
        for (int i = 0; i < n; i++)
        {
            _sorted[_cursor[_key[i]]++] = i;
        }
    }

    /// <summary>Visit every particle within H of particle i (itself included).</summary>
    private void Neighbours<TState>(int i, ref TState state, NeighbourFn<TState> fn)
    {
        var p = _p[i];
        int ix = (int)KMath.Floor(p.X / H), iy = (int)KMath.Floor(p.Y / H), iz = (int)KMath.Floor(p.Z / H);
        double h2 = H * H;
        Span<int> seen = stackalloc int[27];
        int nseen = 0;
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int k = HashCell(ix + dx, iy + dy, iz + dz);
                    bool dup = false;
                    for (int s = 0; s < nseen; s++)
                    {
                        dup |= seen[s] == k;
                    }

                    if (dup)
                    {
                        continue;
                    }

                    seen[nseen++] = k;
                    for (int s = _cellStart[k]; s < _cellStart[k + 1]; s++)
                    {
                        int j = _sorted[s];
                        var r = p - _p[j];
                        double r2 = QMath.Len2(r);
                        if (r2 < h2)
                        {
                            fn(j, r, r2, ref state);
                        }
                    }
                }
            }
        }
    }

    private delegate void NeighbourFn<TState>(int j, Vec3d r, double r2, ref TState state);

    /// <summary>One tick.</summary>
    /// <param name="dt">Seconds.</param>
    /// <param name="field">Gravity.</param>
    /// <param name="land">Land to collide with, if any.</param>
    /// <param name="water">Water grid that settled particles join, if any.</param>
    public void Step(double dt, IField field, Land? land, Water? water)
    {
        int n = _x.Count;
        if (n == 0)
        {
            return;
        }

        if (_p.Length < n)
        {
            _p = new Vec3d[n * 2];
            _lambda = new double[n * 2];
            _density = new double[n * 2];
        }

        double h = dt / Substeps;
        double r = Spacing * 0.5;
        double invRho = 1 / RestDensity;
        double eps = 0.01 / (Spacing * Spacing);
        double scorrW = Poly6(0.04 * H * H);
        for (int s = 0; s < Substeps; s++)
        {
            for (int i = 0; i < n; i++)
            {
                var v = _v[i].AddScaled(field.Gravity(_x[i]), h);
                _v[i] = v;
                _p[i] = _x[i].AddScaled(v, h);
            }

            BuildGrid(n);
            for (int it = 0; it < Iterations; it++)
            {
                // λ per particle from its density error
                for (int i = 0; i < n; i++)
                {
                    var st = (Rho: 0.0, Grad: Vec3d.Zero, Sum2: 0.0, Self: this);
                    Neighbours(i, ref st, static (int j, Vec3d rv, double r2, ref (double Rho, Vec3d Grad, double Sum2, Fluid Self) t) =>
                    {
                        t.Rho += t.Self.Mass * t.Self.Poly6(r2);
                        var g = t.Self.SpikyGrad(rv) * (t.Self.Mass / t.Self.RestDensity);
                        t.Grad += g;
                        t.Sum2 += QMath.Len2(g);
                    });
                    _density[i] = st.Rho;
                    double c = KMath.Max(st.Rho * invRho - 1, 0);
                    _lambda[i] = -c / (st.Sum2 + QMath.Len2(st.Grad) + eps);
                }

                // position corrections, with the tensile term that keeps particles from clumping
                for (int i = 0; i < n; i++)
                {
                    var st = (Dp: Vec3d.Zero, Li: _lambda[i], I: i, Self: this, Sw: scorrW);
                    Neighbours(i, ref st, static (int j, Vec3d rv, double r2, ref (Vec3d Dp, double Li, int I, Fluid Self, double Sw) t) =>
                    {
                        if (j == t.I)
                        {
                            return;
                        }

                        double ratio = t.Self.Poly6(r2) / t.Sw;
                        double scorr = -0.0001 * ratio * ratio * ratio * ratio;
                        t.Dp = t.Dp.AddScaled(t.Self.SpikyGrad(rv), (t.Li + t.Self._lambda[j] + scorr) * t.Self.Mass / t.Self.RestDensity);
                    });
                    _p[i] = _p[i] + st.Dp;
                }

                for (int i = 0; i < n; i++)
                {
                    if (land is not null)
                    {
                        double d = land.Penetration(_p[i], r, out var nrm);
                        if (d > 0)
                        {
                            _p[i] = _p[i].AddScaled(nrm, d);
                        }
                    }
                }
            }

            for (int i = 0; i < n; i++)
            {
                _v[i] = (_p[i] - _x[i]) * (1 / h);
            }

            // XSPH viscosity
            if (Viscosity > 0)
            {
                var nv = new Vec3d[n];
                for (int i = 0; i < n; i++)
                {
                    var st = (Dv: Vec3d.Zero, Vi: _v[i], Self: this);
                    Neighbours(i, ref st, static (int j, Vec3d rv, double r2, ref (Vec3d Dv, Vec3d Vi, Fluid Self) t) =>
                    {
                        t.Dv = t.Dv.AddScaled(t.Self._v[j] - t.Vi, t.Self.Poly6(r2) * t.Self.Mass / t.Self.RestDensity);
                    });
                    nv[i] = _v[i].AddScaled(st.Dv, Viscosity);
                }

                for (int i = 0; i < n; i++)
                {
                    _v[i] = nv[i];
                }
            }

            for (int i = 0; i < n; i++)
            {
                _x[i] = _p[i];
            }
        }

        if (water is not null)
        {
            Settle(water);
        }
    }

    /// <summary>Particles at rest on the ground or the water go back into the water grid.</summary>
    private void Settle(Water water)
    {
        int w = 0;
        double vol = ParticleVolume;
        for (int i = 0; i < _x.Count; i++)
        {
            var x = _x[i];
            int c = water.CellAt(x.X, x.Z);
            double surface = water.Ground[c] + water.Depths[c];
            bool low = x.Y - surface < Spacing * 3;
            int rest = QMath.Len(_v[i]) < SettleSpeed && low ? _rest[i] + 1 : 0;

            // back under the water's surface, or at rest on the ground for long enough: it rejoins the grid
            bool under = water.Depths[c] > 0 && x.Y < surface;
            if (under || rest >= SettleTicks)
            {
                water.AddVolume(x.X, x.Z, vol);
                continue;
            }

            _x[w] = x;
            _v[w] = _v[i];
            _rest[w] = rest;
            w++;
        }

        _x.RemoveRange(w, _x.Count - w);
        _v.RemoveRange(w, _v.Count - w);
        _rest.RemoveRange(w, _rest.Count - w);
    }

    /// <summary>Take liquid out of the water grid at a point and throw it as particles (a splash).</summary>
    /// <param name="water">The grid.</param>
    /// <param name="at">Where; the particles start just above the surface.</param>
    /// <param name="count">How many particles (fewer if the cell runs dry).</param>
    /// <param name="velocity">Their velocity.</param>
    /// <returns>How many were made.</returns>
    public int Splash(Water water, Vec3d at, int count, Vec3d velocity)
    {
        int c = water.CellAt(at.X, at.Z);
        double surface = water.Ground[c] + water.Depths[c];
        int side = System.Math.Max(1, (int)KMath.Ceil(KMath.Sqrt(count)));
        int made = 0;
        for (int k = 0; k < count; k++)
        {
            if (water.Depths[c] * water.Cell * water.Cell < ParticleVolume)
            {
                break;
            }

            water.AddVolume(at.X, at.Z, -ParticleVolume);
            var off = new Vec3d(((k % side) - (side / 2.0)) * Spacing, (1 + (k / side / side)) * Spacing, (((k / side) % side) - (side / 2.0)) * Spacing);
            Add(new Vec3d(at.X, surface, at.Z) + off, velocity);
            made++;
        }

        return made;
    }

    /// <summary>Hash of every particle's position and velocity.</summary>
    public ulong Hash()
    {
        var h = new StateHasher();
        h.Add((long)_x.Count);
        for (int i = 0; i < _x.Count; i++)
        {
            h.Add(_x[i].X);
            h.Add(_x[i].Y);
            h.Add(_x[i].Z);
            h.Add(_v[i].X);
            h.Add(_v[i].Y);
            h.Add(_v[i].Z);
        }

        return h.Value;
    }
}
