using Koto.Math;

namespace Koto.Physics;

/// <summary>
/// Moving air that comes out of a body (a fan's stream): a cone from the body along an axis of its own frame. It adds to
/// the world's wind, and it pushes its body back as hard as it throws the air, so a fan is an engine too.
/// </summary>
public sealed class Gust
{
    internal Gust(Body source, Vec3d axis)
    {
        Source = source;
        Axis = axis;
    }

    /// <summary>The body it blows out of.</summary>
    public Body Source { get; }

    /// <summary>The way it blows, in the body's frame (unit).</summary>
    public Vec3d Axis { get; set; }

    /// <summary>How fast the air leaves, m/s (below 0 sucks; 0 is off).</summary>
    public double Speed { get; set; }

    /// <summary>The mouth's radius, metres: the stream is this wide where it leaves and widens from there.</summary>
    public double Radius { get; set; } = 0.4;

    /// <summary>How much the stream widens, metres a metre.</summary>
    public double Spread { get; set; } = 0.18;

    /// <summary>How far it reaches, metres.</summary>
    public double Reach { get; set; } = 14;

    /// <summary>
    /// How strongly a stream draws things in toward its middle, as a share of its speed: what lets a ball hang in a jet.
    /// </summary>
    public double Draw { get; set; } = 0.25;

    /// <summary>The push back on its body, as a multiple of the air's own (density × mouth × speed²).</summary>
    public double Kick { get; set; } = 1;

    /// <summary>The stream's velocity at a world point, m/s.</summary>
    /// <param name="p">The point.</param>
    public Vec3d At(Vec3d p)
    {
        if (Speed == 0 || !Source.Alive)
        {
            return Vec3d.Zero;
        }

        double scale = Source.SizeScale;
        var d = Source.Rotation.Rotate(Axis);
        var rel = p - Source.Position;
        double along = Vec3d.Dot(rel, d);
        if (along <= 0 || along > Reach * scale)
        {
            return Vec3d.Zero;
        }

        var side = rel - (d * along);
        double r = QMath.Len(side), mouth = Radius * scale, wide = mouth + (Spread * along);
        if (r > wide * 1.5)
        {
            return Vec3d.Zero;
        }

        // the middle is steady, the edge fades to nothing, and the stream slows as it widens and ends
        double t = r <= wide * 0.5 ? 1 : 1 - ((r - (wide * 0.5)) / wide);
        double v = Speed * t * (mouth / wide) * (1 - (along / (Reach * scale)));
        var flow = d * v;
        return r > 1e-6 ? flow.AddScaled(side, -Draw * KMath.Abs(v) / wide) : flow;
    }
}

/// <summary>
/// The air as a thing to build with. With <see cref="PhysicsSettings.PanelAir"/> on, each face of a body is pushed along
/// its own normal by the air it meets, at four places, so where the push lands turns the body too. One rule then makes
/// wings, sails, kites, parachutes, windmills and propellers out of plain boards. Under water the same rule holds with
/// water's weight, which is what a paddle needs.
/// <para>force on a face = ½ × density × area × speed × (speed square on to it) × <see cref="FaceForce"/>, softened as the
/// board stalls</para>
/// </summary>
public sealed class Air
{
    private readonly PhysicsWorld _world;
    private readonly List<Gust> _gusts = [];

    internal Air(PhysicsWorld world) => _world = world;

    /// <summary>The gusts in the world.</summary>
    public IReadOnlyList<Gust> Gusts => _gusts;

    /// <summary>
    /// How hard air pushes on a board that cuts it at a shallow angle. A long real wing is near 6, a stubby one near 3;
    /// it is data because gliders made of planks should fly.
    /// </summary>
    public double FaceForce { get; set; } = 4.5;

    /// <summary>How much a board stalls: head on, the push is FaceForce / (1 + Stall).</summary>
    public double Stall { get; set; } = 2.2;

    /// <summary>The push on a ball, as a drag coefficient.</summary>
    public double BallDrag { get; set; } = 0.5;

    /// <summary>What air weighs for lift, kg/m³ (<see cref="PhysicsSettings.AirLift"/>); heavier air floats things sooner.</summary>
    public double LiftDensity { get; set; } = 1.2;

    /// <summary>Blow a stream out of a body.</summary>
    /// <param name="source">The body.</param>
    /// <param name="axis">The way it blows, in the body's frame.</param>
    public Gust Blow(Body source, Vec3d axis)
    {
        var g = new Gust(source, axis * (1 / QMath.Len(axis)));
        _gusts.Add(g);
        return g;
    }

    /// <summary>Take a gust away.</summary>
    /// <param name="g">The gust.</param>
    public void Drop(Gust g) => _gusts.Remove(g);

    /// <summary>The air's velocity at a point: the world's wind and every gust.</summary>
    /// <param name="p">World point.</param>
    /// <param name="not">A body whose own gusts are left out (a fan does not blow on itself).</param>
    public Vec3d WindAt(Vec3d p, Body? not = null)
    {
        var v = _world.Field.Wind(p);
        foreach (var g in _gusts)
        {
            if (g.Speed != 0 && g.Source != not)
            {
                v += g.At(p);
            }
        }

        return v;
    }

    internal void Apply()
    {
        var settings = _world.Settings;
        double rho = settings.AirDensity;
        foreach (var g in _gusts)
        {
            var s = g.Source;
            if (g.Speed == 0 || !s.Alive || s.InvMass == 0)
            {
                continue;
            }

            double r = g.Radius * s.SizeScale;
            s.Force += s.Rotation.Rotate(g.Axis) * (-g.Kick * rho * KMath.PI * r * r * g.Speed * KMath.Abs(g.Speed));
        }

        if (!settings.PanelAir && !settings.AirLift)
        {
            return;
        }

        foreach (var b in _world.Bodies)
        {
            if (!b.Alive || b.InvMass == 0)
            {
                continue;
            }

            if (settings.AirLift && (!b.Asleep || b.Mass < LiftDensity * b.Shape.Volume(b.SizeScale)))
            {
                b.Force += _world.Field.Gravity(b.Position) * (-LiftDensity * b.Shape.Volume(b.SizeScale));
            }

            if (settings.PanelAir && b.AirCatch > 0)
            {
                Push(b, rho);
            }
        }
    }

    private void Push(Body b, double rho)
    {
        var middle = WindAt(b.Position, b);
        if (b.Asleep)
        {
            // a sleeping thing stays asleep in still air; a real wind wakes it
            if (QMath.Len2(middle) < 4)
            {
                return;
            }

            b.Wake();
        }

        double wet = Wetness(b.Position, rho, out bool any);
        if (b.Shape.Kind == ShapeKind.Sphere || b.LockRotation)
        {
            double r = b.BoundRadius;
            var rel = middle - b.Velocity;
            double k = 0.5 * rho * BallDrag * b.AirCatch * KMath.PI * r * r * QMath.Len(rel);
            b.Force += rel * KMath.Min(k, 0.5 * b.Mass / Dt);
            return;
        }

        var h = b.HalfExtents;
        double most = 0.125 * b.Mass / Dt;
        for (int i = 0; i < 3; i++)
        {
            double hu = i == 0 ? h.Y : h.X, hv = i == 2 ? h.Y : h.Z;
            double area = 4 * hu * hv;
            if (area < 0.004)
            {
                continue;
            }

            var n = b.Rotation.Rotate(i == 0 ? Vec3d.Right : i == 1 ? Vec3d.Up : Vec3d.Forward);

            // a small face is pushed at its middle; a big one at four places, so a gust on one half turns it
            int points = area < 0.03 ? 1 : 4;
            var u = b.Rotation.Rotate(i == 0 ? Vec3d.Up : Vec3d.Right) * (points == 1 ? 0 : hu * 0.5);
            var v = b.Rotation.Rotate(i == 2 ? Vec3d.Up : Vec3d.Forward) * (points == 1 ? 0 : hv * 0.5);
            for (int k = 0; k < points; k++)
            {
                var arm = (u * ((k & 1) == 0 ? 1 : -1)) + (v * ((k & 2) == 0 ? 1 : -1));
                var p = b.Position + arm;
                double density = any ? Wetness(p, rho, out _) : wet;
                var wind = density > rho * 2 ? Vec3d.Zero : _gusts.Count == 0 ? middle : WindAt(p, b);
                var rel = wind - b.PointVelocity(p);
                double speed = QMath.Len(rel);
                if (speed < 1e-4)
                {
                    continue;
                }

                double into = Vec3d.Dot(rel, n), sine = KMath.Abs(into) / speed;
                double f = 0.5 * density * b.AirCatch * (area / points) * speed * FaceForce / (1 + (Stall * sine));

                // never more than would stop this share of the body in the tick, so a feather in a gale stays calm
                var force = n * (into * KMath.Min(f, most));
                b.Force += force;
                b.Torque += Vec3d.Cross(arm, force);
            }
        }
    }

    /// <summary>What the fluid at a point weighs: the air's density, or the water's under its surface.</summary>
    private double Wetness(Vec3d p, double rho, out bool any)
    {
        any = false;
        if (_world.Water is not Water w || p.X < w.OriginX || p.Z < w.OriginZ || p.X > w.OriginX + (w.Nx * w.Cell) || p.Z > w.OriginZ + (w.Nz * w.Cell))
        {
            return rho;
        }

        int i = w.CellAt(p.X, p.Z);
        double depth = w.Depths[i];
        any = depth > 0.02;
        return any && p.Y < w.Ground[i] + depth && p.Y > w.Ground[i] - 0.5 ? w.Density : rho;
    }

    private static double Dt => Koto.Sim.SimLayer.Dt;
}
