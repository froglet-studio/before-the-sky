using Koto.Math;
using Koto.Sim;

namespace Koto.Physics;

/// <summary>What a land edit does.</summary>
public enum LandOp
{
    /// <summary>Take material out of a volume (a trench, a pit, a tunnel when it is under the surface).</summary>
    Dig,

    /// <summary>Put material into a volume, filling voids and trenches in it.</summary>
    Fill,

    /// <summary>Pile material on top of the surface over a footprint (a ramp, a wall), shaped by the form.</summary>
    Raise,
}

/// <summary>The shape of a land edit's volume.</summary>
public enum LandForm
{
    /// <summary>An ellipsoid with the edit's half extents.</summary>
    Ellipsoid,

    /// <summary>An axis-aligned box with the edit's half extents.</summary>
    Box,
}

/// <summary>
/// One land edit: tiny, deterministic and small enough to send over the network or keep in a chunk's edit log.
/// </summary>
/// <param name="Op">Dig, fill or raise.</param>
/// <param name="Form">Ellipsoid or box.</param>
/// <param name="Center">Centre of the volume (for raise, only x and z count).</param>
/// <param name="HalfExtents">Half extents; for raise, y is the height of the pile.</param>
/// <param name="Material">Material index for fill and raise.</param>
public readonly record struct LandEdit(LandOp Op, LandForm Form, Vec3d Center, Vec3d HalfExtents, byte Material = 0);

/// <summary>
/// Land you can add to and take from: a layered heightfield. Each column holds up to <see cref="MaxSpans"/> solid
/// spans, bottom to top, each of one material, so it can hold material layers and up to <see cref="MaxVoids"/> voids
/// (tunnels and overhangs). The world is cut into square chunks of <see cref="ChunkMetres"/>; an edit marks only the
/// chunks it touches dirty, and each chunk has a hash for networking. Nothing goes below the bedrock.
/// </summary>
public sealed class Land
{
    /// <summary>Most solid spans in one column.</summary>
    public const int MaxSpans = 8;

    /// <summary>Most voids (gaps between spans) in one column.</summary>
    public const int MaxVoids = 4;

    /// <summary>Chunk size, metres.</summary>
    public const double ChunkMetres = 32;

    private readonly double[] _bottom;
    private readonly double[] _top;
    private readonly byte[] _mat;
    private readonly byte[] _count;
    private readonly bool[] _dirty;
    private readonly ulong[] _chunkHash;
    private readonly bool[] _hashStale;
    private readonly List<LandEdit> _log = [];

    /// <summary>Make flat land: a bedrock layer, then the given layers on top, everywhere.</summary>
    /// <param name="nx">Columns along x.</param>
    /// <param name="nz">Columns along z.</param>
    /// <param name="cell">Column width, metres (32 must be a multiple of it).</param>
    /// <param name="originX">World x of the land's corner.</param>
    /// <param name="originZ">World z of the land's corner.</param>
    /// <param name="bedrock">The lowest height; nothing digs below it.</param>
    /// <param name="layers">(thickness, material) from the bottom up, above the bedrock.</param>
    public Land(int nx, int nz, double cell, double originX, double originZ, double bedrock, params (double Thickness, byte Material)[] layers)
    {
        double per = ChunkMetres / cell;
        if (per != KMath.Floor(per) || per < 1)
        {
            throw new ArgumentException("The column width must divide 32 m.");
        }

        Nx = nx;
        Nz = nz;
        Cell = cell;
        OriginX = originX;
        OriginZ = originZ;
        Bedrock = bedrock;
        ChunkCells = (int)per;
        ChunksX = (nx + ChunkCells - 1) / ChunkCells;
        ChunksZ = (nz + ChunkCells - 1) / ChunkCells;
        int n = nx * nz;
        _bottom = new double[n * MaxSpans];
        _top = new double[n * MaxSpans];
        _mat = new byte[n * MaxSpans];
        _count = new byte[n];
        _dirty = new bool[ChunksX * ChunksZ];
        _chunkHash = new ulong[ChunksX * ChunksZ];
        _hashStale = new bool[ChunksX * ChunksZ];
        Array.Fill(_hashStale, true);
        for (int c = 0; c < n; c++)
        {
            double y = bedrock - 1;
            int k = 0;
            Put(c, k++, y, bedrock, 0);
            y = bedrock;
            foreach (var (t, m) in layers)
            {
                if (k == MaxSpans)
                {
                    break;
                }

                Put(c, k++, y, y + t, m);
                y += t;
            }

            _count[c] = (byte)k;
        }
    }

    /// <summary>Columns along x.</summary>
    public int Nx { get; }

    /// <summary>Columns along z.</summary>
    public int Nz { get; }

    /// <summary>Column width, metres.</summary>
    public double Cell { get; }

    /// <summary>World x of the corner.</summary>
    public double OriginX { get; }

    /// <summary>World z of the corner.</summary>
    public double OriginZ { get; }

    /// <summary>The lowest height; digging stops here.</summary>
    public double Bedrock { get; }

    /// <summary>Columns along one side of a chunk.</summary>
    public int ChunkCells { get; }

    /// <summary>Chunks along x.</summary>
    public int ChunksX { get; }

    /// <summary>Chunks along z.</summary>
    public int ChunksZ { get; }

    /// <summary>Every edit applied, in order (the persistence log; replaying it on fresh land gives the same land).</summary>
    public IReadOnlyList<LandEdit> Log => _log;

    /// <summary>Raised after each edit with the column rectangle it touched (x0, z0, x1, z1 inclusive).</summary>
    public Action<int, int, int, int>? Changed { get; set; }

    private void Put(int c, int k, double b, double t, byte m)
    {
        int i = (c * MaxSpans) + k;
        _bottom[i] = b;
        _top[i] = t;
        _mat[i] = m;
    }

    /// <summary>Make the given column's top higher, as a generator would (no log entry; for building start land).</summary>
    /// <param name="ix">Column x.</param>
    /// <param name="iz">Column z.</param>
    /// <param name="height">The new top of the top span.</param>
    public void SetTop(int ix, int iz, double height)
    {
        int c = (iz * Nx) + ix;
        int k = _count[c] - 1;
        int i = (c * MaxSpans) + k;
        _top[i] = KMath.Max(height, _bottom[i] + 1e-3);
        MarkDirty(ix, iz, ix, iz);
    }

    /// <summary>How many spans a column has.</summary>
    /// <param name="ix">Column x.</param>
    /// <param name="iz">Column z.</param>
    public int SpanCount(int ix, int iz) => _count[(iz * Nx) + ix];

    /// <summary>One span of a column: bottom, top, material.</summary>
    /// <param name="ix">Column x.</param>
    /// <param name="iz">Column z.</param>
    /// <param name="k">0 is the bedrock span.</param>
    public (double Bottom, double Top, byte Material) Span(int ix, int iz, int k)
    {
        int i = ((((iz * Nx) + ix) * MaxSpans) + k);
        return (_bottom[i], _top[i], _mat[i]);
    }

    /// <summary>How many voids a column has.</summary>
    /// <param name="ix">Column x.</param>
    /// <param name="iz">Column z.</param>
    public int VoidCount(int ix, int iz)
    {
        int c = (iz * Nx) + ix, n = _count[c], v = 0;
        for (int k = 1; k < n; k++)
        {
            if (_bottom[(c * MaxSpans) + k] > _top[(c * MaxSpans) + k - 1])
            {
                v++;
            }
        }

        return v;
    }

    /// <summary>
    /// Cut [y0, y1) out of one column, for a game that shapes the land with its own shapes (a ramp along a heading, a
    /// tunnel's arch). It marks the column's chunk dirty but is not logged and does not raise <see cref="Changed"/>:
    /// such a game sends and logs its own casts, and tells its water when it is done. Nothing goes below the bedrock.
    /// </summary>
    /// <param name="ix">Column x.</param>
    /// <param name="iz">Column z.</param>
    /// <param name="y0">Bottom of the cut.</param>
    /// <param name="y1">Top of the cut.</param>
    /// <returns>The solid volume it took, m³.</returns>
    public double CutColumn(int ix, int iz, double y0, double y1)
    {
        double before = ColumnVolume(ix, iz);
        Subtract((iz * Nx) + ix, y0, y1);
        MarkDirty(ix, iz, ix, iz);
        return before - ColumnVolume(ix, iz);
    }

    /// <summary>
    /// Lay material over [y0, y1) in one column, filling what is empty there (see <see cref="CutColumn"/>).
    /// </summary>
    /// <param name="ix">Column x.</param>
    /// <param name="iz">Column z.</param>
    /// <param name="y0">Bottom.</param>
    /// <param name="y1">Top.</param>
    /// <param name="material">The material laid.</param>
    /// <returns>The solid volume it added, m³.</returns>
    public double LayColumn(int ix, int iz, double y0, double y1, byte material)
    {
        double before = ColumnVolume(ix, iz);
        Add((iz * Nx) + ix, y0, y1, material);
        MarkDirty(ix, iz, ix, iz);
        return ColumnVolume(ix, iz) - before;
    }

    /// <summary>The top of a column's highest span.</summary>
    /// <param name="ix">Column x (clamped).</param>
    /// <param name="iz">Column z (clamped).</param>
    public double ColumnTop(int ix, int iz)
    {
        ix = System.Math.Clamp(ix, 0, Nx - 1);
        iz = System.Math.Clamp(iz, 0, Nz - 1);
        int c = (iz * Nx) + ix;
        return _top[(c * MaxSpans) + _count[c] - 1];
    }

    /// <summary>The material at the top of a column.</summary>
    /// <param name="ix">Column x.</param>
    /// <param name="iz">Column z.</param>
    public byte TopMaterial(int ix, int iz)
    {
        int c = (iz * Nx) + ix;
        return _mat[(c * MaxSpans) + _count[c] - 1];
    }

    /// <summary>The surface height at a world point: column tops blended between column centres.</summary>
    /// <param name="x">World x.</param>
    /// <param name="z">World z.</param>
    public double Surface(double x, double z)
    {
        double fx = ((x - OriginX) / Cell) - 0.5, fz = ((z - OriginZ) / Cell) - 0.5;
        double flx = KMath.Floor(fx), flz = KMath.Floor(fz);
        int x0 = (int)flx, z0 = (int)flz;
        double tx = fx - flx, tz = fz - flz;
        double a = ColumnTop(x0, z0), b = ColumnTop(x0 + 1, z0), c = ColumnTop(x0, z0 + 1), d = ColumnTop(x0 + 1, z0 + 1);
        double ab = a + ((b - a) * tx), cd = c + ((d - c) * tx);
        return ab + ((cd - ab) * tz);
    }

    /// <summary>The surface's unit normal at a world point.</summary>
    /// <param name="x">World x.</param>
    /// <param name="z">World z.</param>
    public Vec3d Normal(double x, double z)
    {
        double e = Cell * 0.5;
        double dx = Surface(x + e, z) - Surface(x - e, z);
        double dz = Surface(x, z + e) - Surface(x, z - e);
        return new Vec3d(-dx, 2 * e, -dz).Normalized;
    }

    /// <summary>The column a world point is over, clamped to the land.</summary>
    /// <param name="x">World x.</param>
    /// <param name="z">World z.</param>
    public (int X, int Z) ColumnAt(double x, double z) =>
        ((int)KMath.Clamp(KMath.Floor((x - OriginX) / Cell), 0, Nx - 1), (int)KMath.Clamp(KMath.Floor((z - OriginZ) / Cell), 0, Nz - 1));

    /// <summary>
    /// How far a sphere at p of radius r is inside the land, and which way pushes it out. Above the top span it meets
    /// the smooth surface; inside a tunnel it meets the flat floor or ceiling of its column.
    /// </summary>
    /// <param name="p">Centre.</param>
    /// <param name="r">Radius (0 for a point).</param>
    /// <param name="normal">Out of the land.</param>
    /// <returns>Penetration depth, metres; 0 or less means no contact.</returns>
    public double Penetration(Vec3d p, double r, out Vec3d normal)
    {
        var (ix, iz) = ColumnAt(p.X, p.Z);
        int c = (iz * Nx) + ix, n = _count[c], b = c * MaxSpans;

        // solid runs: touching spans (layers) count as one piece of solid
        Span<double> rb = stackalloc double[MaxSpans];
        Span<double> rt = stackalloc double[MaxSpans];
        int runs = 0;
        for (int k = 0; k < n; k++)
        {
            if (runs > 0 && _bottom[b + k] <= rt[runs - 1])
            {
                rt[runs - 1] = KMath.Max(rt[runs - 1], _top[b + k]);
                continue;
            }

            rb[runs] = _bottom[b + k];
            rt[runs++] = _top[b + k];
        }

        // in or above the top run: the smooth surface
        if (runs == 1 || p.Y >= rb[runs - 1])
        {
            double s = Surface(p.X, p.Z);
            normal = Normal(p.X, p.Z);
            return r - ((p.Y - s) * normal.Y);
        }

        for (int k = runs - 2; k >= 0; k--)
        {
            if (p.Y >= rt[k])
            {
                // in the void between run k (floor) and run k + 1 (ceiling)
                double down = r - (p.Y - rt[k]), up = (p.Y + r) - rb[k + 1];
                if (down >= up)
                {
                    normal = Vec3d.Up;
                    return down;
                }

                normal = new Vec3d(0, -1, 0);
                return up;
            }

            if (p.Y >= rb[k] || k == 0)
            {
                // inside a buried run: out of its nearer face, always up from the bedrock's run
                double toTop = rt[k] - p.Y + r, toBottom = p.Y - rb[k] + r;
                if (k == 0 || toTop <= toBottom)
                {
                    normal = Vec3d.Up;
                    return toTop;
                }

                normal = new Vec3d(0, -1, 0);
                return toBottom;
            }
        }

        normal = Vec3d.Up;
        return 0;
    }

    /// <summary>Apply an edit: change the columns it covers, mark their chunks dirty, log it, raise <see cref="Changed"/>.</summary>
    /// <param name="e">The edit.</param>
    public void Apply(LandEdit e)
    {
        double hx = KMath.Abs(e.HalfExtents.X), hz = KMath.Abs(e.HalfExtents.Z);
        var (x0, z0) = ColumnAt(e.Center.X - hx, e.Center.Z - hz);
        var (x1, z1) = ColumnAt(e.Center.X + hx, e.Center.Z + hz);
        for (int iz = z0; iz <= z1; iz++)
        {
            for (int ix = x0; ix <= x1; ix++)
            {
                double cx = OriginX + ((ix + 0.5) * Cell), cz = OriginZ + ((iz + 0.5) * Cell);
                double k = Profile(e, cx, cz);
                if (k <= 0)
                {
                    continue;
                }

                int c = (iz * Nx) + ix;
                double hy = e.HalfExtents.Y * k;
                switch (e.Op)
                {
                    case LandOp.Dig:
                        Subtract(c, e.Center.Y - hy, e.Center.Y + hy);
                        break;
                    case LandOp.Fill:
                        Add(c, e.Center.Y - hy, e.Center.Y + hy, e.Material);
                        break;
                    case LandOp.Raise:
                        double t = _top[(c * MaxSpans) + _count[c] - 1];
                        Add(c, t, t + (2 * hy), e.Material);
                        break;
                }
            }
        }

        _log.Add(e);
        MarkDirty(x0, z0, x1, z1);
        Changed?.Invoke(x0, z0, x1, z1);
    }

    /// <summary>The edit's vertical scale at a column centre: 1 in the middle, 0 outside.</summary>
    private static double Profile(LandEdit e, double x, double z)
    {
        double dx = x - e.Center.X, dz = z - e.Center.Z;
        double hx = KMath.Abs(e.HalfExtents.X), hz = KMath.Abs(e.HalfExtents.Z);
        if (e.Form == LandForm.Box)
        {
            return KMath.Abs(dx) <= hx && KMath.Abs(dz) <= hz ? 1 : 0;
        }

        double q = ((dx / hx) * (dx / hx)) + ((dz / hz) * (dz / hz));
        return q >= 1 ? 0 : KMath.Sqrt(1 - q);
    }

    private void Subtract(int c, double y0, double y1)
    {
        y0 = KMath.Max(y0, Bedrock);
        if (y1 <= y0)
        {
            return;
        }

        Span<double> nb = stackalloc double[MaxSpans * 2];
        Span<double> nt = stackalloc double[MaxSpans * 2];
        Span<byte> nm = stackalloc byte[MaxSpans * 2];
        int n = _count[c], b = c * MaxSpans, m = 0;
        for (int k = 0; k < n; k++)
        {
            double sb = _bottom[b + k], st = _top[b + k];
            byte sm = _mat[b + k];
            if (st <= y0 || sb >= y1)
            {
                nb[m] = sb;
                nt[m] = st;
                nm[m++] = sm;
                continue;
            }

            if (sb < y0)
            {
                nb[m] = sb;
                nt[m] = y0;
                nm[m++] = sm;
            }

            if (st > y1)
            {
                nb[m] = y1;
                nt[m] = st;
                nm[m++] = sm;
            }
        }

        Commit(c, nb[..m], nt[..m], nm[..m]);
    }

    private void Add(int c, double y0, double y1, byte mat)
    {
        y0 = KMath.Max(y0, Bedrock);
        if (y1 <= y0)
        {
            return;
        }

        Span<double> nb = stackalloc double[(MaxSpans * 2) + 1];
        Span<double> nt = stackalloc double[(MaxSpans * 2) + 1];
        Span<byte> nm = stackalloc byte[(MaxSpans * 2) + 1];
        int n = _count[c], b = c * MaxSpans, m = 0;
        bool placed = false;
        for (int k = 0; k < n; k++)
        {
            double sb = _bottom[b + k], st = _top[b + k];
            byte sm = _mat[b + k];
            if (st <= y0)
            {
                nb[m] = sb;
                nt[m] = st;
                nm[m++] = sm;
                continue;
            }

            if (sb >= y1)
            {
                if (!placed)
                {
                    nb[m] = y0;
                    nt[m] = y1;
                    nm[m++] = mat;
                    placed = true;
                }

                nb[m] = sb;
                nt[m] = st;
                nm[m++] = sm;
                continue;
            }

            // overlaps: the old span keeps what lies outside [y0, y1]
            if (sb < y0)
            {
                nb[m] = sb;
                nt[m] = y0;
                nm[m++] = sm;
            }

            if (!placed)
            {
                nb[m] = y0;
                nt[m] = y1;
                nm[m++] = mat;
                placed = true;
            }

            if (st > y1)
            {
                nb[m] = y1;
                nt[m] = st;
                nm[m++] = sm;
            }
        }

        if (!placed)
        {
            nb[m] = y0;
            nt[m] = y1;
            nm[m++] = mat;
        }

        Commit(c, nb[..m], nt[..m], nm[..m]);
    }

    /// <summary>
    /// Store a column's new spans: merge touching spans of one material, then keep within the limits. Past
    /// <see cref="MaxVoids"/> the smallest void closes (filled with the material under it); past
    /// <see cref="MaxSpans"/> the thinnest layer joins the one under it.
    /// </summary>
    private void Commit(int c, Span<double> nb, Span<double> nt, Span<byte> nm)
    {
        int m = Merge(nb, nt, nm, nb.Length);
        while (true)
        {
            int voids = 0, smallest = -1;
            double gap = double.PositiveInfinity;
            for (int k = 1; k < m; k++)
            {
                double g = nb[k] - nt[k - 1];
                if (g > 0)
                {
                    voids++;
                    if (g < gap)
                    {
                        gap = g;
                        smallest = k;
                    }
                }
            }

            if (voids <= MaxVoids)
            {
                break;
            }

            nt[smallest - 1] = nb[smallest];
            m = Merge(nb, nt, nm, m);
        }

        while (m > MaxSpans)
        {
            int thin = 1;
            for (int k = 2; k < m; k++)
            {
                if (nt[k] - nb[k] < nt[thin] - nb[thin])
                {
                    thin = k;
                }
            }

            // join it to the span below (its top grows to cover it, voids between stay closed)
            nt[thin - 1] = nt[thin];
            for (int k = thin; k < m - 1; k++)
            {
                nb[k] = nb[k + 1];
                nt[k] = nt[k + 1];
                nm[k] = nm[k + 1];
            }

            m--;
        }

        int b = c * MaxSpans;
        for (int k = 0; k < m; k++)
        {
            _bottom[b + k] = nb[k];
            _top[b + k] = nt[k];
            _mat[b + k] = nm[k];
        }

        _count[c] = (byte)m;
    }

    private static int Merge(Span<double> nb, Span<double> nt, Span<byte> nm, int m)
    {
        int w = 0;
        for (int k = 0; k < m; k++)
        {
            if (nt[k] - nb[k] < 1e-9)
            {
                continue;
            }

            if (w > 0 && nm[w - 1] == nm[k] && nb[k] <= nt[w - 1])
            {
                nt[w - 1] = KMath.Max(nt[w - 1], nt[k]);
                continue;
            }

            nb[w] = nb[k];
            nt[w] = nt[k];
            nm[w] = nm[k];
            w++;
        }

        return w;
    }

    private void MarkDirty(int x0, int z0, int x1, int z1)
    {
        for (int cz = z0 / ChunkCells; cz <= z1 / ChunkCells; cz++)
        {
            for (int cx = x0 / ChunkCells; cx <= x1 / ChunkCells; cx++)
            {
                _dirty[(cz * ChunksX) + cx] = true;
                _hashStale[(cz * ChunksX) + cx] = true;
            }
        }
    }

    /// <summary>Whether a chunk changed since <see cref="ClearDirty"/> (a renderer re-meshes only these).</summary>
    /// <param name="cx">Chunk x.</param>
    /// <param name="cz">Chunk z.</param>
    public bool IsDirty(int cx, int cz) => _dirty[(cz * ChunksX) + cx];

    /// <summary>How many chunks are dirty.</summary>
    public int DirtyCount
    {
        get
        {
            int n = 0;
            foreach (bool d in _dirty)
            {
                n += d ? 1 : 0;
            }

            return n;
        }
    }

    /// <summary>Mark every chunk clean (after the renderer and network have read the changes).</summary>
    public void ClearDirty() => Array.Clear(_dirty);

    /// <summary>A chunk's hash: every span of every column in it, in order. Equal on two machines means equal land.</summary>
    /// <param name="cx">Chunk x.</param>
    /// <param name="cz">Chunk z.</param>
    public ulong ChunkHash(int cx, int cz)
    {
        int ci = (cz * ChunksX) + cx;
        if (!_hashStale[ci])
        {
            return _chunkHash[ci];
        }

        var h = new StateHasher();
        h.Add((long)cx);
        h.Add((long)cz);
        for (int iz = cz * ChunkCells; iz < System.Math.Min((cz + 1) * ChunkCells, Nz); iz++)
        {
            for (int ix = cx * ChunkCells; ix < System.Math.Min((cx + 1) * ChunkCells, Nx); ix++)
            {
                int c = (iz * Nx) + ix, n = _count[c];
                h.Add((long)n);
                for (int k = 0; k < n; k++)
                {
                    h.Add(_bottom[(c * MaxSpans) + k]);
                    h.Add(_top[(c * MaxSpans) + k]);
                    h.Add((long)_mat[(c * MaxSpans) + k]);
                }
            }
        }

        _chunkHash[ci] = h.Value;
        _hashStale[ci] = false;
        return h.Value;
    }

    /// <summary>All chunk hashes folded into one, for the world hash.</summary>
    public ulong Hash()
    {
        var h = new StateHasher();
        for (int cz = 0; cz < ChunksZ; cz++)
        {
            for (int cx = 0; cx < ChunksX; cx++)
            {
                h.Add(ChunkHash(cx, cz));
            }
        }

        return h.Value;
    }

    /// <summary>The solid volume of a column, m³ (above the bedrock).</summary>
    /// <param name="ix">Column x.</param>
    /// <param name="iz">Column z.</param>
    public double ColumnVolume(int ix, int iz)
    {
        int c = (iz * Nx) + ix;
        double v = 0;
        for (int k = 1; k < _count[c]; k++)
        {
            v += (_top[(c * MaxSpans) + k] - _bottom[(c * MaxSpans) + k]) * Cell * Cell;
        }

        return v;
    }
}
