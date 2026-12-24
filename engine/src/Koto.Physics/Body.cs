using Koto.Math;

namespace Koto.Physics;

/// <summary>
/// One body in the solver: a rigid body with a shape, or (with <see cref="LockRotation"/>) a point particle that
/// soft material and ropes are built from. Bodies are owned by a <see cref="PhysicsWorld"/> and named by their
/// <see cref="Id"/>, which is their place in its list and never reused.
/// </summary>
public sealed class Body
{
    internal Body(int id, Shape shape, PhysMaterial material, double mass)
    {
        Id = id;
        Shape = shape;
        Material = material;
        BaseMass = mass;
        SetMass(mass);
    }

    /// <summary>The body's id in its world.</summary>
    public int Id { get; }

    /// <summary>The collision shape at size scale 1.</summary>
    public Shape Shape { get; }

    /// <summary>The material: friction, bounce, strength.</summary>
    public PhysMaterial Material { get; set; }

    /// <summary>Centre of mass, metres.</summary>
    public Vec3d Position { get; set; }

    /// <summary>Orientation.</summary>
    public Quatd Rotation { get; set; } = Quatd.Identity;

    /// <summary>Linear velocity, m/s.</summary>
    public Vec3d Velocity { get; set; }

    /// <summary>Angular velocity, rad/s, world frame.</summary>
    public Vec3d AngularVelocity { get; set; }

    /// <summary>The mass it was made with, kg (0 for a static body).</summary>
    public double BaseMass { get; }

    /// <summary>1 / mass, or 0 for a static or held body.</summary>
    public double InvMass { get; private set; }

    /// <summary>The inverse inertia's diagonal in the body frame.</summary>
    public Vec3d InvInertia { get; private set; }

    /// <summary>Whether it never moves (land pieces, fixed props).</summary>
    public bool IsStatic => BaseMass == 0;

    /// <summary>A point particle: never turns, collides as a sphere.</summary>
    public bool LockRotation { get; set; }

    /// <summary>
    /// The body's clock rate: it takes this share of each substep's time, so at 0.4 it moves and ages at 0.4× its
    /// neighbours. 0 freezes it in place (it then acts as a fixed body for others).
    /// </summary>
    public double ClockRate { get; set; } = 1;

    /// <summary>
    /// The strain the energy-field layer reads on it, −1 (squeezed) to +1 (stretched). What it holds shows only as far
    /// as it is strained: more when stretched, less when squeezed, not at all at rest.
    /// </summary>
    public double Strain { get; internal set; }

    /// <summary>
    /// Its bend, −1 to +1: one face stretched and the other squeezed by this much, on top of <see cref="Strain"/>.
    /// A bend is what gives a body two unlike faces.
    /// </summary>
    public double Bend { get; internal set; }

    /// <summary>Its wash: −1 (sealed, keeps what it holds) through 0 to +1 (open, lets it out).</summary>
    public double Door { get; set; }

    /// <summary>Its net charge, coulombs, as the energy-field layer's charge channel shows it.</summary>
    public double Charge { get; internal set; }

    /// <summary>Its size scale. Change it with <see cref="PhysicsWorld.SetSize"/> so joints and inertia follow.</summary>
    public double SizeScale { get; internal set; } = 1;

    internal double SizeFrom = 1;
    internal double SizeTo = 1;

    /// <summary>How fast its surface grows or shrinks this tick, m/s, when growth is even.</summary>
    internal double Growth;

    /// <summary>Its growth as a share of its size a second, and how fast a growing clump slides it along, m/s, this substep.</summary>
    internal double GrowRate;

    internal Vec3d Slide;

    /// <summary>The velocity of its surface at a world point: the body's motion and its own growth.</summary>
    internal Vec3d SurfaceVelocity(Vec3d world) =>
        GrowRate == 0 && Slide == Vec3d.Zero ? PointVelocity(world) : PointVelocity(world) + Slide + ((world - Position) * GrowRate);

    /// <summary>Bodies with the same group above 0 never collide with each other (a soft lattice, one vessel).</summary>
    public int Group { get; set; }

    /// <summary>Drag area times drag coefficient, m²; 0 feels no wind or air.</summary>
    public double DragArea { get; set; }

    /// <summary>Whether it is still in the world.</summary>
    public bool Alive { get; internal set; } = true;

    /// <summary>A force applied for the next tick only (cleared after), N.</summary>
    public Vec3d Force { get; set; }

    /// <summary>A torque applied for the next tick only (cleared after), N·m, world frame.</summary>
    public Vec3d Torque { get; set; }

    /// <summary>
    /// How much of the air's push it feels when the world has panel air (<see cref="PhysicsSettings.PanelAir"/>):
    /// 1 is a plain solid, 0 lets the air through.
    /// </summary>
    public double AirCatch { get; set; } = 1;

    /// <summary>Ticks left in a hold effect; a held body is still and immovable.</summary>
    public int HoldTicks { get; internal set; }

    /// <summary>Last substep's gravity at the body, m/s² (for reports and the energy bar).</summary>
    public Vec3d Gravity { get; internal set; }

    /// <summary>The fraction of its volume under water after the last water step (0 to 1).</summary>
    public double Submerged { get; internal set; }

    internal Vec3d PrevPosition;
    internal Quatd PrevRotation = Quatd.Identity;
    internal Vec3d PreSolveVelocity;
    internal Vec3d PreSolveAngular;
    internal double StepDt;

    /// <summary>The rigid clump it is stuck into, or null.</summary>
    internal Clump? Clump;

    /// <summary>The mass now, kg (+∞ when static).</summary>
    public double Mass => InvMass == 0 ? double.PositiveInfinity : 1 / InvMass;

    /// <summary>The shape's bounding radius at the current size.</summary>
    public double BoundRadius => Shape.Radius * SizeScale;

    /// <summary>The shape's half extents at the current size.</summary>
    public Vec3d HalfExtents => QMath.Scale(Shape.HalfExtents, SizeScale);

    /// <summary>
    /// Whether it is asleep: it and everything touching or jointed to it stayed still long enough, so the solver
    /// leaves it alone until something moving reaches it, a force or effect acts on it, or the land under it changes.
    /// </summary>
    public bool Asleep { get; internal set; }

    internal int StillTicks;

    /// <summary>Wake it (and start its stillness count again).</summary>
    public void Wake()
    {
        Asleep = false;
        StillTicks = 0;
    }

    /// <summary>Whether the solver moves it this substep.</summary>
    internal bool Moves => InvMass > 0 && ClockRate > 0 && HoldTicks == 0 && Alive && !Asleep;

    /// <summary>Inverse mass as the solver sees it this substep: 0 for frozen, held or static bodies.</summary>
    internal double W => Moves ? InvMass : 0;

    /// <summary>Change the mass (the energy layer's mass response does this); inertia follows.</summary>
    /// <param name="mass">kg; a static body stays static.</param>
    public void SetMass(double mass)
    {
        if (BaseMass == 0)
        {
            mass = 0;
        }

        InvMass = mass > 0 ? 1 / mass : 0;
        UpdateInertia();
    }

    internal void UpdateInertia()
    {
        if (InvMass == 0)
        {
            InvInertia = Vec3d.Zero;
            return;
        }

        var i = Shape.Inertia(1 / InvMass, SizeScale);
        InvInertia = new Vec3d(1 / i.X, 1 / i.Y, 1 / i.Z);
    }

    /// <summary>The world point of a body-frame point.</summary>
    /// <param name="local">Body frame, metres.</param>
    public Vec3d WorldPoint(Vec3d local) => Position + Rotation.Rotate(local);

    /// <summary>The velocity of a world point fixed to the body.</summary>
    /// <param name="world">The point.</param>
    public Vec3d PointVelocity(Vec3d world) => Velocity + Vec3d.Cross(AngularVelocity, world - Position);

    /// <summary>Kinetic energy, J (linear plus angular).</summary>
    public double KineticEnergy
    {
        get
        {
            if (InvMass == 0)
            {
                return 0;
            }

            double lin = 0.5 / InvMass * QMath.Len2(Velocity);
            if (LockRotation)
            {
                return lin;
            }

            var w = Rotation.InverseRotate(AngularVelocity);
            var i = Shape.Inertia(1 / InvMass, SizeScale);
            return lin + (0.5 * ((i.X * w.X * w.X) + (i.Y * w.Y * w.Y) + (i.Z * w.Z * w.Z)));
        }
    }

    /// <summary>The generalised inverse mass for a push along unit n at world offset r from the centre.</summary>
    internal double GeneralInvMass(Vec3d r, Vec3d n)
    {
        if (Clump is not null)
        {
            return Clump.GeneralInvMass(r + Position - Clump.Position, n);
        }

        double w = W;
        if (w == 0)
        {
            return 0;
        }

        if (LockRotation)
        {
            return w;
        }

        var rn = Rotation.InverseRotate(Vec3d.Cross(r, n));
        var ii = InvInertia;
        return w + (rn.X * rn.X * ii.X) + (rn.Y * rn.Y * ii.Y) + (rn.Z * rn.Z * ii.Z);
    }

    /// <summary>The generalised inverse mass for a turn about unit axis n.</summary>
    internal double AngularInvMass(Vec3d n)
    {
        if (Clump is not null)
        {
            return Clump.AngularInvMass(n);
        }

        if (W == 0 || LockRotation)
        {
            return 0;
        }

        var a = Rotation.InverseRotate(n);
        var ii = InvInertia;
        return (a.X * a.X * ii.X) + (a.Y * a.Y * ii.Y) + (a.Z * a.Z * ii.Z);
    }

    /// <summary>The turn rate an angular impulse gives it on its own, rad/s (world frame).</summary>
    /// <param name="impulse">N·m·s.</param>
    public Vec3d InvInertiaWorld(Vec3d impulse) => InvInertiaTimes(impulse);

    /// <summary>World inverse inertia times v.</summary>
    internal Vec3d InvInertiaTimes(Vec3d v)
    {
        var a = Rotation.InverseRotate(v);
        var ii = InvInertia;
        return Rotation.Rotate(new Vec3d(a.X * ii.X, a.Y * ii.Y, a.Z * ii.Z));
    }

    /// <summary>Apply a positional impulse p at world offset r (sign: +1 or -1).</summary>
    internal void ApplyPositional(Vec3d p, Vec3d r)
    {
        if (Clump is not null)
        {
            Clump.ApplyPositional(p, r + Position - Clump.Position);
            return;
        }

        double w = W;
        if (w == 0)
        {
            return;
        }

        Position = Position.AddScaled(p, w);
        if (!LockRotation)
        {
            Rotation = QMath.AddRotation(Rotation, InvInertiaTimes(Vec3d.Cross(r, p)));
        }
    }

    /// <summary>Apply an angular positional impulse (a rotation vector times λ).</summary>
    internal void ApplyAngular(Vec3d p)
    {
        if (Clump is not null)
        {
            Clump.ApplyAngular(p);
            return;
        }

        if (W == 0 || LockRotation)
        {
            return;
        }

        Rotation = QMath.AddRotation(Rotation, InvInertiaTimes(p));
    }

    /// <summary>Apply an angular velocity-level impulse (N·m·s, world frame).</summary>
    internal void ApplyAngularImpulse(Vec3d j)
    {
        if (Clump is not null)
        {
            Clump.ApplyAngularImpulse(j);
            return;
        }

        if (W == 0 || LockRotation)
        {
            return;
        }

        AngularVelocity += InvInertiaTimes(j);
    }

    /// <summary>Apply a velocity-level impulse j at world offset r.</summary>
    internal void ApplyImpulse(Vec3d j, Vec3d r)
    {
        if (Clump is not null)
        {
            Clump.ApplyImpulse(j, r + Position - Clump.Position);
            return;
        }

        double w = W;
        if (w == 0)
        {
            return;
        }

        Velocity = Velocity.AddScaled(j, w);
        if (!LockRotation)
        {
            AngularVelocity += InvInertiaTimes(Vec3d.Cross(r, j));
        }
    }
}
