using Koto.Math;

namespace Koto.Physics;

/// <summary>
/// Bodies stuck fast to each other, solved as the one rigid thing they are (<see cref="PhysicsSettings.Clumps"/>). A weld
/// solved like any other joint wobbles, and one that ties many light parts to a small hub can shake itself to pieces; here a
/// push on any part moves the whole, exactly, and the welds cost nothing. The parts stay bodies: each has its own shape,
/// contacts, mass, size and strain, and welds with a strength to test (rated, or with a break force) stay joints.
/// </summary>
internal sealed class Clump
{
    private readonly Body[] _members;
    private readonly int[] _parent;
    private readonly Joint?[] _weld;
    private readonly Vec3d[] _at;
    private readonly Quatd[] _turn;
    private readonly double[] _sizes;
    private readonly double[] _masses;
    private Vec3d _i0, _i1, _i2;
    private Vec3d _inv0, _inv1, _inv2;

    internal Clump(List<Body> members, List<int> parents, List<Joint?> welds)
    {
        _members = [.. members];
        _parent = [.. parents];
        _weld = [.. welds];
        _at = new Vec3d[_members.Length];
        _turn = new Quatd[_members.Length];
        _sizes = new double[_members.Length];
        _masses = new double[_members.Length];
        foreach (var b in _members)
        {
            b.Clump = this;
        }
    }

    internal Vec3d Position;
    internal Quatd Rotation;
    internal Vec3d Velocity;
    internal Vec3d Spin;
    internal double InvMass;
    internal bool Moves;

    private Vec3d _prevPosition;
    private Quatd _prevRotation;
    private double _stepDt;
    private double _clock = 1;

    /// <summary>World inverse inertia times v.</summary>
    internal Vec3d InvInertiaTimes(Vec3d v)
    {
        var a = Rotation.InverseRotate(v);
        return Rotation.Rotate(new Vec3d(Vec3d.Dot(_inv0, a), Vec3d.Dot(_inv1, a), Vec3d.Dot(_inv2, a)));
    }

    internal double GeneralInvMass(Vec3d r, Vec3d n)
    {
        if (!Moves)
        {
            return 0;
        }

        return InvMass + AngularInvMass(Vec3d.Cross(r, n));
    }

    internal double AngularInvMass(Vec3d n)
    {
        if (!Moves)
        {
            return 0;
        }

        var a = Rotation.InverseRotate(n);
        return Vec3d.Dot(a, new Vec3d(Vec3d.Dot(_inv0, a), Vec3d.Dot(_inv1, a), Vec3d.Dot(_inv2, a)));
    }

    internal void ApplyPositional(Vec3d p, Vec3d r)
    {
        if (Moves)
        {
            Position = Position.AddScaled(p, InvMass);
            Rotation = QMath.AddRotation(Rotation, InvInertiaTimes(Vec3d.Cross(r, p)));
            Place();
        }
    }

    internal void ApplyAngular(Vec3d p)
    {
        if (Moves)
        {
            Rotation = QMath.AddRotation(Rotation, InvInertiaTimes(p));
            Place();
        }
    }

    internal void ApplyImpulse(Vec3d j, Vec3d r)
    {
        if (Moves)
        {
            Velocity = Velocity.AddScaled(j, InvMass);
            Spin += InvInertiaTimes(Vec3d.Cross(r, j));
            Spread();
        }
    }

    internal void ApplyAngularImpulse(Vec3d j)
    {
        if (Moves)
        {
            Spin += InvInertiaTimes(j);
            Spread();
        }
    }

    /// <summary>
    /// At the start of a tick: read the whole's motion from its parts' (whatever pushed, moved or changed one of them since),
    /// keeping the momentum they have between them.
    /// </summary>
    internal void Gather()
    {
        bool awake = false, held = false, stale = false;
        double clock = 0, mass = 0;
        for (int i = 0; i < _members.Length; i++)
        {
            var b = _members[i];
            awake |= !b.Asleep;
            held |= b.HoldTicks > 0;
            stale |= b.SizeScale != _sizes[i] || b.InvMass != _masses[i];
            clock += b.ClockRate * b.Mass;
            mass += b.Mass;
        }

        if (stale)
        {
            Measure();
        }

        _clock = clock / mass;
        Moves = awake && !held && _clock > 0;
        if (held)
        {
            foreach (var b in _members)
            {
                b.Velocity = Vec3d.Zero;
                b.AngularVelocity = Vec3d.Zero;
            }
        }

        if (!awake)
        {
            return;
        }

        var p = Vec3d.Zero;
        var v = Vec3d.Zero;
        foreach (var b in _members)
        {
            b.Asleep = false;
            p = p.AddScaled(b.Position, b.Mass / mass);
            v = v.AddScaled(b.Velocity, b.Mass / mass);
        }

        Position = p;
        Velocity = v;
        Rotation = _members[0].Rotation;
        var l = Vec3d.Zero;
        foreach (var b in _members)
        {
            var ii = b.InvInertia;
            var w = b.Rotation.InverseRotate(b.AngularVelocity);
            l += (Vec3d.Cross(b.Position - p, b.Velocity) * b.Mass) + b.Rotation.Rotate(new Vec3d(w.X / ii.X, w.Y / ii.Y, w.Z / ii.Z));
        }

        Spin = InvInertiaTimes(l);
        Place();
        Spread();
    }

    /// <summary>Where every part sits, from the welds and the parts' sizes now, and the whole's mass and inertia.</summary>
    internal void Measure()
    {
        _at[0] = Vec3d.Zero;
        _turn[0] = Quatd.Identity;
        double mass = 0;
        var middle = Vec3d.Zero;
        for (int i = 0; i < _members.Length; i++)
        {
            var b = _members[i];
            if (_weld[i] is Joint j)
            {
                int p = _parent[i];
                var up = _members[p];
                bool first = j.A == up;
                var frameUp = first ? j.FrameA : j.FrameB;
                var frame = first ? j.FrameB : j.FrameA;
                var anchorUp = QMath.Scale(first ? j.AnchorA : j.AnchorB, up.SizeScale);
                var anchor = QMath.Scale(first ? j.AnchorB : j.AnchorA, b.SizeScale);
                _turn[i] = QMath.Normalize(QMath.Mul(QMath.Mul(_turn[p], frameUp), QMath.Conj(frame)));
                _at[i] = _at[p] + _turn[p].Rotate(anchorUp) - _turn[i].Rotate(anchor);
            }

            _sizes[i] = b.SizeScale;
            _masses[i] = b.InvMass;
            mass += b.Mass;
            middle = middle.AddScaled(_at[i], b.Mass);
        }

        middle *= 1 / mass;
        InvMass = 1 / mass;
        double xx = 0, yy = 0, zz = 0, xy = 0, xz = 0, yz = 0;
        for (int i = 0; i < _members.Length; i++)
        {
            var b = _members[i];
            _at[i] -= middle;
            var d = _at[i];
            double m = b.Mass;
            var ii = b.Shape.Inertia(m, b.SizeScale);
            var x = _turn[i].Rotate(Vec3d.Right);
            var y = _turn[i].Rotate(Vec3d.Up);
            var z = _turn[i].Rotate(Vec3d.Forward);
            xx += (ii.X * x.X * x.X) + (ii.Y * y.X * y.X) + (ii.Z * z.X * z.X) + (m * ((d.Y * d.Y) + (d.Z * d.Z)));
            yy += (ii.X * x.Y * x.Y) + (ii.Y * y.Y * y.Y) + (ii.Z * z.Y * z.Y) + (m * ((d.X * d.X) + (d.Z * d.Z)));
            zz += (ii.X * x.Z * x.Z) + (ii.Y * y.Z * y.Z) + (ii.Z * z.Z * z.Z) + (m * ((d.X * d.X) + (d.Y * d.Y)));
            xy += (ii.X * x.X * x.Y) + (ii.Y * y.X * y.Y) + (ii.Z * z.X * z.Y) - (m * d.X * d.Y);
            xz += (ii.X * x.X * x.Z) + (ii.Y * y.X * y.Z) + (ii.Z * z.X * z.Z) - (m * d.X * d.Z);
            yz += (ii.X * x.Y * x.Z) + (ii.Y * y.Y * y.Z) + (ii.Z * z.Y * z.Z) - (m * d.Y * d.Z);
        }

        _i0 = new Vec3d(xx, xy, xz);
        _i1 = new Vec3d(xy, yy, yz);
        _i2 = new Vec3d(xz, yz, zz);
        var c0 = Vec3d.Cross(_i1, _i2);
        double inv = 1 / Vec3d.Dot(_i0, c0);
        _inv0 = c0 * inv;
        _inv1 = Vec3d.Cross(_i2, _i0) * inv;
        _inv2 = Vec3d.Cross(_i0, _i1) * inv;
    }

    /// <summary>Its parts changed size within a tick: lay them out again about the same middle.</summary>
    /// <param name="h">The substep, seconds.</param>
    internal void Regrow(double h)
    {
        foreach (var b in _members)
        {
            b.Slide = Vec3d.Zero;
        }

        for (int i = 0; i < _members.Length; i++)
        {
            if (_members[i].SizeScale != _sizes[i])
            {
                Measure();
                foreach (var b in _members)
                {
                    b.Slide = b.Position;
                }

                Place();
                foreach (var b in _members)
                {
                    b.Slide = (b.Position - b.Slide) * (1 / h);
                }

                return;
            }
        }
    }

    /// <summary>How fast its parts are pushed apart by their own growth this tick, for the contacts.</summary>
    internal void SpreadGrowth()
    {
        double most = 0;
        foreach (var b in _members)
        {
            most = KMath.Max(most, b.Growth / (b.Shape.Radius * b.SizeFrom));
        }

        if (most > 0)
        {
            foreach (var b in _members)
            {
                b.Growth += most * QMath.Len(b.Position - Position);
            }
        }
    }

    internal void Integrate(double h, IField field, bool gyroscopic)
    {
        foreach (var b in _members)
        {
            b.PrevPosition = b.Position;
            b.PrevRotation = b.Rotation;
        }

        if (!Moves)
        {
            return;
        }

        double hb = h * _clock;
        _stepDt = hb;
        _prevPosition = Position;
        _prevRotation = Rotation;
        var f = Vec3d.Zero;
        var t = Vec3d.Zero;
        foreach (var b in _members)
        {
            b.StepDt = hb;
            b.Gravity = field.Gravity(b.Position);
            var on = (b.Gravity * b.Mass) + b.Force;
            f += on;
            t += Vec3d.Cross(b.Position - Position, on) + b.Torque;
        }

        Velocity = Velocity.AddScaled(f, hb * InvMass);
        Spin += InvInertiaTimes(t) * hb;
        if (gyroscopic)
        {
            KeepMomentum(hb);
        }

        Position = Position.AddScaled(Velocity, hb);
        Rotation = Rotation.Step(Spin, hb);
        Place();
        Spread();
    }

    /// <summary>The same implicit step a single body takes (PhysicsWorld.KeepMomentum), with the whole's own inertia.</summary>
    private void KeepMomentum(double h)
    {
        var w = Rotation.InverseRotate(Spin);
        var l = new Vec3d(Vec3d.Dot(_i0, w), Vec3d.Dot(_i1, w), Vec3d.Dot(_i2, w));
        var f = Vec3d.Cross(w, l) * h;

        // J = I + h (skew(w) I − skew(I w)), row by row
        var r0 = _i0 + (((_i2 * w.Y) - (_i1 * w.Z)) * h) + new Vec3d(0, h * l.Z, -h * l.Y);
        var r1 = _i1 + (((_i0 * w.Z) - (_i2 * w.X)) * h) + new Vec3d(-h * l.Z, 0, h * l.X);
        var r2 = _i2 + (((_i1 * w.X) - (_i0 * w.Y)) * h) + new Vec3d(h * l.Y, -h * l.X, 0);
        var c0 = Vec3d.Cross(r1, r2);
        double det = Vec3d.Dot(r0, c0);
        if (KMath.Abs(det) < 1e-300)
        {
            return;
        }

        var d = ((c0 * f.X) + (Vec3d.Cross(r2, r0) * f.Y) + (Vec3d.Cross(r0, r1) * f.Z)) * (1 / det);
        Spin = Rotation.Rotate(w - d);
    }

    /// <summary>The whole's velocity from how far it moved in the substep.</summary>
    internal void Derive()
    {
        if (!Moves)
        {
            return;
        }

        foreach (var b in _members)
        {
            b.PreSolveVelocity = b.Velocity;
            b.PreSolveAngular = b.AngularVelocity;
        }

        Velocity = (Position - _prevPosition) * (1 / _stepDt);
        var dq = QMath.Mul(Rotation, QMath.Conj(_prevRotation));
        double k = (dq.W >= 0 ? 2 : -2) / _stepDt;
        Spin = new Vec3d(dq.X * k, dq.Y * k, dq.Z * k);
        Spread();
    }

    private void Place()
    {
        for (int i = 0; i < _members.Length; i++)
        {
            _members[i].Position = Position + Rotation.Rotate(_at[i]);
            _members[i].Rotation = QMath.Mul(Rotation, _turn[i]);
        }
    }

    private void Spread()
    {
        foreach (var b in _members)
        {
            b.Velocity = Velocity + Vec3d.Cross(Spin, b.Position - Position);
            b.AngularVelocity = Spin;
        }
    }
}
