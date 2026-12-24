using Koto.Math;
using Koto.Sim;

namespace Koto.Physics;

/// <summary>
/// Liquid on the land at the large scale: a shallow-water heightfield solved with virtual pipes (each cell trades
/// water with its four neighbours through pipes whose flow speeds up with the difference in surface height). It
/// conserves volume exactly up to rounding, never goes negative, and settles flat. It steps at 30 Hz. Gravity is
/// sampled per cell from the field. Bodies in it feel buoyancy and drag.
/// </summary>
public sealed class Water
{
    private readonly double[] _depth;
    private readonly double[] _ground;
    private readonly double[] _fl;
    private readonly double[] _fr;
    private readonly double[] _fd;
    private readonly double[] _fu;

    /// <summary>Make a dry grid.</summary>
    /// <param name="nx">Cells along x.</param>
    /// <param name="nz">Cells along z.</param>
    /// <param name="cell">Cell size, metres.</param>
    /// <param name="originX">World x of the corner.</param>
    /// <param name="originZ">World z of the corner.</param>
    public Water(int nx, int nz, double cell, double originX, double originZ)
    {
        Nx = nx;
        Nz = nz;
        Cell = cell;
        OriginX = originX;
        OriginZ = originZ;
        int n = nx * nz;
        _depth = new double[n];
        _ground = new double[n];
        _fl = new double[n];
        _fr = new double[n];
        _fd = new double[n];
        _fu = new double[n];
    }

    /// <summary>Cells along x.</summary>
    public int Nx { get; }

    /// <summary>Cells along z.</summary>
    public int Nz { get; }

    /// <summary>Cell size, metres.</summary>
    public double Cell { get; }

    /// <summary>World x of the corner.</summary>
    public double OriginX { get; }

    /// <summary>World z of the corner.</summary>
    public double OriginZ { get; }

    /// <summary>Liquid density, kg/m³.</summary>
    public double Density { get; set; } = 1000;

    /// <summary>Linear drag on bodies in the liquid, per second, times the mass of liquid they push aside.</summary>
    public double LinearDrag { get; set; } = 1;

    /// <summary>
    /// The largest share of a body's speed the drag may take in one tick. A light thing thrown into water has far more drag
    /// than weight; without a limit (the default) one step can turn it round harder than it came.
    /// </summary>
    public double MostDrag { get; set; } = double.PositiveInfinity;

    /// <summary>
    /// Lift where the water is, not at the middle: boats ride upright and roll back. Off by default: worlds that recorded a
    /// hash without it keep it.
    /// </summary>
    public bool Rights { get; set; }

    /// <summary>Flow kept from one step to the next (below 1 lets waves die down).</summary>
    public double Damping { get; set; } = 0.995;

    /// <summary>Depth per cell, metres (row by row, x fastest). Read it to draw the surface.</summary>
    public ReadOnlySpan<double> Depths => _depth;

    /// <summary>Ground height per cell, metres.</summary>
    public ReadOnlySpan<double> Ground => _ground;

    /// <summary>The cell a world point is over, clamped.</summary>
    /// <param name="x">World x.</param>
    /// <param name="z">World z.</param>
    public int CellAt(double x, double z)
    {
        int ix = (int)KMath.Clamp(KMath.Floor((x - OriginX) / Cell), 0, Nx - 1);
        int iz = (int)KMath.Clamp(KMath.Floor((z - OriginZ) / Cell), 0, Nz - 1);
        return (iz * Nx) + ix;
    }

    /// <summary>Depth at a cell.</summary>
    /// <param name="ix">Cell x.</param>
    /// <param name="iz">Cell z.</param>
    public double Depth(int ix, int iz) => _depth[(iz * Nx) + ix];

    /// <summary>The liquid's surface height at a cell (ground plus depth).</summary>
    /// <param name="ix">Cell x.</param>
    /// <param name="iz">Cell z.</param>
    public double SurfaceAt(int ix, int iz) => _ground[(iz * Nx) + ix] + _depth[(iz * Nx) + ix];

    /// <summary>Set flat ground everywhere (when there is no land).</summary>
    /// <param name="height">Metres.</param>
    public void SetFlatGround(double height) => Array.Fill(_ground, height);

    /// <summary>Set one cell's ground.</summary>
    /// <param name="ix">Cell x.</param>
    /// <param name="iz">Cell z.</param>
    /// <param name="height">Metres.</param>
    public void SetGround(int ix, int iz, double height) => _ground[(iz * Nx) + ix] = height;

    /// <summary>Read the ground from the land for the cells over a rectangle of land columns.</summary>
    /// <param name="land">The land.</param>
    /// <param name="x0">First column x.</param>
    /// <param name="z0">First column z.</param>
    /// <param name="x1">Last column x.</param>
    /// <param name="z1">Last column z.</param>
    public void RefreshGround(Land land, int x0, int z0, int x1, int z1)
    {
        double wx0 = land.OriginX + (x0 * land.Cell), wz0 = land.OriginZ + (z0 * land.Cell);
        double wx1 = land.OriginX + ((x1 + 1) * land.Cell), wz1 = land.OriginZ + ((z1 + 1) * land.Cell);
        int cx0 = System.Math.Max(0, (int)KMath.Floor((wx0 - OriginX) / Cell) - 1);
        int cz0 = System.Math.Max(0, (int)KMath.Floor((wz0 - OriginZ) / Cell) - 1);
        int cx1 = System.Math.Min(Nx - 1, (int)KMath.Floor((wx1 - OriginX) / Cell) + 1);
        int cz1 = System.Math.Min(Nz - 1, (int)KMath.Floor((wz1 - OriginZ) / Cell) + 1);
        for (int iz = cz0; iz <= cz1; iz++)
        {
            for (int ix = cx0; ix <= cx1; ix++)
            {
                _ground[(iz * Nx) + ix] = land.Surface(OriginX + ((ix + 0.5) * Cell), OriginZ + ((iz + 0.5) * Cell));
            }
        }
    }

    /// <summary>Pour a volume of liquid into the cell over a point.</summary>
    /// <param name="x">World x.</param>
    /// <param name="z">World z.</param>
    /// <param name="volume">m³ (negative takes it out, never below dry).</param>
    /// <returns>The volume actually added or (negative) taken.</returns>
    public double AddVolume(double x, double z, double volume)
    {
        int i = CellAt(x, z);
        double a = Cell * Cell;
        double d = KMath.Max(0, _depth[i] + (volume / a));
        double moved = (d - _depth[i]) * a;
        _depth[i] = d;
        return moved;
    }

    /// <summary>Total liquid volume, m³.</summary>
    public double Volume()
    {
        double v = 0;
        foreach (double d in _depth)
        {
            v += d;
        }

        return v * Cell * Cell;
    }

    /// <summary>One water step of dt seconds.</summary>
    /// <param name="dt">Seconds (4 ticks at 30 Hz).</param>
    /// <param name="field">Gravity per cell.</param>
    public void Step(double dt, IField field)
    {
        double a = Cell * Cell;
        for (int iz = 0; iz < Nz; iz++)
        {
            for (int ix = 0; ix < Nx; ix++)
            {
                int i = (iz * Nx) + ix;
                double h = _ground[i] + _depth[i];
                var c = new Vec3d(OriginX + ((ix + 0.5) * Cell), h, OriginZ + ((iz + 0.5) * Cell));
                double g = QMath.Len(field.Gravity(c));
                double k = dt * Cell * g;
                _fl[i] = ix > 0 ? KMath.Max(0, (_fl[i] * Damping) + (k * (h - _ground[i - 1] - _depth[i - 1]))) : 0;
                _fr[i] = ix < Nx - 1 ? KMath.Max(0, (_fr[i] * Damping) + (k * (h - _ground[i + 1] - _depth[i + 1]))) : 0;
                _fd[i] = iz > 0 ? KMath.Max(0, (_fd[i] * Damping) + (k * (h - _ground[i - Nx] - _depth[i - Nx]))) : 0;
                _fu[i] = iz < Nz - 1 ? KMath.Max(0, (_fu[i] * Damping) + (k * (h - _ground[i + Nx] - _depth[i + Nx]))) : 0;
                double sum = _fl[i] + _fr[i] + _fd[i] + _fu[i];
                if (sum > 0)
                {
                    // never send out more than the cell holds
                    double s = KMath.Min(1, _depth[i] * a / (sum * dt));
                    _fl[i] *= s;
                    _fr[i] *= s;
                    _fd[i] *= s;
                    _fu[i] *= s;
                }
            }
        }

        for (int iz = 0; iz < Nz; iz++)
        {
            for (int ix = 0; ix < Nx; ix++)
            {
                int i = (iz * Nx) + ix;
                double inflow = (ix > 0 ? _fr[i - 1] : 0) + (ix < Nx - 1 ? _fl[i + 1] : 0) + (iz > 0 ? _fu[i - Nx] : 0) + (iz < Nz - 1 ? _fd[i + Nx] : 0);
                double outflow = _fl[i] + _fr[i] + _fd[i] + _fu[i];
                _depth[i] = KMath.Max(0, _depth[i] + (dt * (inflow - outflow) / a));
            }
        }
    }

    /// <summary>Buoyancy and drag on every body in the liquid, added to its force for this tick.</summary>
    internal void ApplyForces(List<Body> bodies, IField field, double dt)
    {
        foreach (var b in bodies)
        {
            b.Submerged = 0;
            if (!b.Alive || b.InvMass == 0)
            {
                continue;
            }

            int i = CellAt(b.Position.X, b.Position.Z);
            if (_depth[i] <= 0)
            {
                continue;
            }

            double surface = _ground[i] + _depth[i];
            double hv;
            if (b.Shape.Kind == ShapeKind.Sphere || b.LockRotation)
            {
                hv = b.BoundRadius;
            }
            else
            {
                var h = b.HalfExtents;
                hv = (h.X * KMath.Abs(b.Rotation.Rotate(Vec3d.Right).Y)) + (h.Y * KMath.Abs(b.Rotation.Rotate(Vec3d.Up).Y)) + (h.Z * KMath.Abs(b.Rotation.Rotate(Vec3d.Forward).Y));
            }

            double f = KMath.Clamp((surface - (b.Position.Y - hv)) / (2 * hv), 0, 1);
            if (f <= 0)
            {
                continue;
            }

            b.Submerged = f;
            if (Rights && !b.LockRotation && b.Shape.Kind != ShapeKind.Sphere)
            {
                Right(b, field, dt);
                continue;
            }

            double full = b.Shape.Volume(b.SizeScale);
            var g = field.Gravity(b.Position);
            var force = g * (-Density * full * f);

            // drag on the wet part, and the liquid's hold on its spin
            double area = b.Shape.MeanArea(b.SizeScale);
            double speed = QMath.Len(b.Velocity);
            double form = 0.5 * Density * area * f * speed, linear = Density * full * f * LinearDrag;
            double most = MostDrag * b.Mass / dt;
            if (form + linear > most)
            {
                force = force.AddScaled(b.Velocity, -most);
            }
            else
            {
                force = force.AddScaled(b.Velocity, -form);
                force = force.AddScaled(b.Velocity, -linear);
            }

            b.Force += force;
            if (!b.LockRotation)
            {
                b.AngularVelocity *= KMath.Max(0, 1 - (2 * f * dt));
            }
        }
    }

    /// <summary>
    /// Lift and drag on the eight eighths of a body, each where it is: the deeper side is pushed up harder, so a raft rides
    /// level, a boat rolls back and a pole tips over to lie flat.
    /// </summary>
    private void Right(Body b, IField field, double dt)
    {
        var h = b.HalfExtents;
        Vec3d x = b.Rotation.Rotate(Vec3d.Right) * (h.X / 2), y = b.Rotation.Rotate(Vec3d.Up) * (h.Y / 2), z = b.Rotation.Rotate(Vec3d.Forward) * (h.Z / 2);
        double tall = KMath.Abs(x.Y) + KMath.Abs(y.Y) + KMath.Abs(z.Y);
        double full = b.Shape.Volume(b.SizeScale) / 8, area = b.Shape.MeanArea(b.SizeScale) / 8, share = b.Mass / 8, wet = 0;
        for (int i = 0; i < 8; i++)
        {
            var arm = (x * ((i & 1) == 0 ? 1 : -1)) + (y * ((i & 2) == 0 ? 1 : -1)) + (z * ((i & 4) == 0 ? 1 : -1));
            var p = b.Position + arm;
            int c = CellAt(p.X, p.Z);
            if (c < 0 || _depth[c] <= 0.001)
            {
                continue;
            }

            double f = KMath.Clamp((_ground[c] + _depth[c] - (p.Y - tall)) / (2 * tall), 0, 1);
            if (f <= 0)
            {
                continue;
            }

            wet += f / 8;
            var v = b.PointVelocity(p);
            double drag = ((0.5 * Density * area * f * QMath.Len(v)) + (Density * full * f * LinearDrag));
            var force = (field.Gravity(p) * (-Density * full * f)).AddScaled(v, -KMath.Min(drag, MostDrag * share / dt));
            b.Force += force;
            b.Torque += Vec3d.Cross(arm, force);
        }

        b.AngularVelocity *= KMath.Max(0, 1 - (0.5 * wet * dt));
    }

    /// <summary>Hash of every cell's depth.</summary>
    public ulong Hash()
    {
        var h = new StateHasher();
        foreach (double d in _depth)
        {
            h.Add(d);
        }

        return h.Value;
    }
}
