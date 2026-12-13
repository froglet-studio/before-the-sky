using Koto.Math;

namespace Koto.Net.Interest;

/// <summary>
/// The world split into square cells on the ground plane (64 m by default). Rebuilt each tick from every
/// replicated thing's position; a query visits only the cells a circle touches, so finding what is near a player
/// costs the same in a small arena and a huge open world.
/// </summary>
/// <param name="cellSize">Cell edge, metres.</param>
public sealed class InterestGrid(double cellSize = 64)
{
    private readonly Dictionary<(int, int), List<int>> _cells = [];
    private readonly List<List<int>> _spare = [];
    private readonly List<(uint Id, Vec3d Pos)> _items = [];

    /// <summary>Cell edge, metres.</summary>
    public double CellSize => cellSize;

    /// <summary>Cells holding something.</summary>
    public int OccupiedCells => _cells.Count;

    /// <summary>Empty the grid.</summary>
    public void Clear()
    {
        foreach (var l in _cells.Values)
        {
            l.Clear();
            _spare.Add(l);
        }

        _cells.Clear();
        _items.Clear();
    }

    /// <summary>The cell a position falls in.</summary>
    /// <param name="p">The position.</param>
    public (int X, int Z) CellOf(Vec3d p) => ((int)System.Math.Floor(p.X / cellSize), (int)System.Math.Floor(p.Z / cellSize));

    /// <summary>Put a thing in its cell.</summary>
    /// <param name="id">Its id.</param>
    /// <param name="p">Its position.</param>
    public void Add(uint id, Vec3d p)
    {
        var c = CellOf(p);
        if (!_cells.TryGetValue(c, out var l))
        {
            l = _spare.Count > 0 ? _spare[^1] : [];
            if (_spare.Count > 0)
            {
                _spare.RemoveAt(_spare.Count - 1);
            }

            _cells[c] = l;
        }

        l.Add(_items.Count);
        _items.Add((id, p));
    }

    /// <summary>Everything within <paramref name="radius"/> of <paramref name="center"/> (on the ground plane), with its distance.</summary>
    /// <param name="center">Where.</param>
    /// <param name="radius">How far, metres.</param>
    /// <param name="into">Gets (id, distance) pairs.</param>
    public void Query(Vec3d center, double radius, List<(uint Id, double Distance)> into)
    {
        var lo = CellOf(new Vec3d(center.X - radius, 0, center.Z - radius));
        var hi = CellOf(new Vec3d(center.X + radius, 0, center.Z + radius));
        double r2 = radius * radius;
        for (int cx = lo.X; cx <= hi.X; cx++)
        {
            for (int cz = lo.Z; cz <= hi.Z; cz++)
            {
                if (!_cells.TryGetValue((cx, cz), out var l))
                {
                    continue;
                }

                foreach (int i in l)
                {
                    var (id, p) = _items[i];
                    double dx = p.X - center.X, dz = p.Z - center.Z;
                    double d2 = (dx * dx) + (dz * dz);
                    if (d2 <= r2)
                    {
                        into.Add((id, System.Math.Sqrt(d2)));
                    }
                }
            }
        }
    }
}
