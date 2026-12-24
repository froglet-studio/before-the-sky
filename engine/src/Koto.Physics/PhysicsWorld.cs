using Koto.Math;
using Koto.Sim;

namespace Koto.Physics;

/// <summary>Settings for a physics world.</summary>
public sealed record PhysicsSettings
{
    /// <summary>Solver substeps per 120 Hz tick.</summary>
    public int Substeps { get; init; } = PhysicsLayer.DefaultSubsteps;

    /// <summary>Gravity and wind; Earth-like and still by default.</summary>
    public IField Field { get; init; } = UniformField.Earth;

    /// <summary>Passes over the joints and contacts per substep (more settles stacks and contraptions faster).</summary>
    public int Iterations { get; init; } = 4;

    /// <summary>Let still groups of bodies sleep (they wake when anything moving reaches them).</summary>
    public bool Sleep { get; init; } = true;

    /// <summary>
    /// Extra solver sweeps, there and back, over the welds that carry a rated strength, in each iteration. A beam
    /// carries loads many times its own weight, and these sweeps keep it from sagging like a spring under them:
    /// a 1 m steel strip at 95% of its yield load sags 18 mm with none, 5 mm with 2 and 2 mm with 8.
    /// </summary>
    public int WeldSweeps { get; init; } = 2;

    /// <summary>Speed under which a body counts as still, m/s.</summary>
    public double SleepSpeed { get; init; } = 0.05;

    /// <summary>Turn rate under which a body counts as still, rad/s.</summary>
    public double SleepTurn { get; init; } = 0.1;

    /// <summary>Ticks a whole group must stay still before it sleeps (half a second).</summary>
    public int SleepTicks { get; init; } = 60;

    /// <summary>
    /// Spinning bodies keep their angular momentum, so tops stand, wheels steady a bike and thrown planks tumble.
    /// Off by default: worlds that recorded a hash without it keep it.
    /// </summary>
    public bool Gyroscopic { get; init; }

    /// <summary>
    /// Air pushes on every face it meets (<see cref="Air"/>), so a flat panel is a wing, a sail, a kite, a parachute or
    /// a propeller blade by how it moves, and gusts blow. Off by default: only bodies with a drag area feel the air.
    /// </summary>
    public bool PanelAir { get; init; }

    /// <summary>Air holds things up by the volume they push aside, so a thing made big and light enough floats away.</summary>
    public bool AirLift { get; init; }

    /// <summary>
    /// The fastest two things that overlap are pushed apart by the overlap alone, m/s: what closes on contact and what
    /// grows into contact still pushes as hard as it moves. Things built into each other then ease apart instead of
    /// bursting. No limit by default.
    /// </summary>
    public double EscapeSpeed { get; init; } = double.PositiveInfinity;

    /// <summary>
    /// A body that changes size does so evenly over the tick's substeps, so it pushes what it touches at the speed its
    /// faces really move. Off by default: the whole change then lands in the first substep and hits far harder.
    /// </summary>
    public bool EvenGrowth { get; init; }

    /// <summary>
    /// Bodies joined by plain welds (no strength to test) move as one rigid thing instead of being held together by the
    /// solver: stiff however many parts there are and however light, and cheaper. Off by default.
    /// </summary>
    public bool Clumps { get; init; }

    /// <summary>Air density for wind drag, kg/m³.</summary>
    public double AirDensity { get; init; } = 1.2;
}

/// <summary>
/// Koto Physics: one deterministic XPBD world. Rigid bodies and point particles share one solver; joints, contacts
/// and soft links are position constraints solved once per substep (many small substeps, no iterations), after
/// Macklin and Müller's small-steps XPBD and Müller et al.'s rigid-body XPBD. Land, shallow water and splash
/// particles hang off it. Everything happens in a fixed order (bodies by id, joints by id, contacts in the order
/// found), so the same world and inputs give the same <see cref="Hash"/> on every machine.
/// </summary>
public sealed class PhysicsWorld
{
    private readonly List<Body> _bodies = [];
    private readonly List<Joint> _joints = [];
    private readonly List<Contact> _contacts = [];
    private readonly List<int> _order = [];
    private readonly HashSet<long> _noCollide = [];
    private readonly Dictionary<(int A, int B, int F), (Vec3d A, Vec3d B, long Substep)> _anchors = [];
    private readonly List<(int A, int B, int F)> _staleAnchors = [];
    private long _substep;
    private readonly List<LandEdit> _pendingEdits = [];
    private readonly List<Joint> _brokenThisTick = [];
    private readonly List<Joint> _yieldedThisTick = [];
    private readonly List<Joint> _rated = [];
    private readonly Body _world;
    private bool _pairsStale = true;
    private readonly List<Clump> _clumps = [];
    private int _nextJointId;
    private int _nextGroup = 1;

    /// <summary>Make an empty world.</summary>
    /// <param name="settings">Substeps, field, air; defaults when null.</param>
    public PhysicsWorld(PhysicsSettings? settings = null)
    {
        Settings = settings ?? new PhysicsSettings();
        Field = Settings.Field;
        _world = new Body(-1, Shape.Sphere(0), PhysMaterial.Default, 0);
        Effects = new Effects(this);
        Energy = new EnergyLayer(this);
        Air = new Air(this);
    }

    /// <summary>The settings it was made with.</summary>
    public PhysicsSettings Settings { get; }

    /// <summary>Gravity and wind, sampled per body every substep and per water cell every water step.</summary>
    public IField Field
    {
        get => _field;
        set
        {
            _field = value;
            WakeAll();
        }
    }

    private IField _field = UniformField.Earth;

    private int[] _island = [];

    /// <summary>Wake every body.</summary>
    public void WakeAll()
    {
        foreach (var b in _bodies)
        {
            b.Wake();
        }
    }

    /// <summary>The land, if any.</summary>
    public Land? Land { get; private set; }

    /// <summary>Shallow water on the land, if any.</summary>
    public Water? Water { get; private set; }

    /// <summary>Splash and pour particles, if any.</summary>
    public Fluid? Fluid { get; private set; }

    /// <summary>The narrow door for anything that breaks physics on purpose.</summary>
    public Effects Effects { get; }

    /// <summary>The energy-field layer: per-body charge in four channels that leaks, with a ledger.</summary>
    public EnergyLayer Energy { get; }

    /// <summary>The air: panels, lift and gusts.</summary>
    public Air Air { get; }

    /// <summary>Ticks stepped so far.</summary>
    public long Tick { get; private set; }

    /// <summary>The substep length, seconds.</summary>
    public double SubstepDt => SimLayer.Dt / Settings.Substeps;

    /// <summary>Every body ever added, by id (removed ones have <see cref="Body.Alive"/> false).</summary>
    public IReadOnlyList<Body> Bodies => _bodies;

    /// <summary>The joints still in the world, by id.</summary>
    public IReadOnlyList<Joint> Joints => _joints;

    /// <summary>Joints that broke during the last tick, in the order they broke.</summary>
    public IReadOnlyList<Joint> BrokenLastTick => _brokenThisTick;

    /// <summary>The welds that gave for good (bent or slipped) during the last tick.</summary>
    public IReadOnlyList<Joint> YieldedLastTick => _yieldedThisTick;

    /// <summary>Approach speeds below this (m/s) don't bounce, so resting contact stays at rest.</summary>
    public double RestitutionThreshold { get; set; } = 0.5;

    /// <summary>How many contacts the last substep found.</summary>
    public int ContactCount => _contacts.Count;

    /// <summary>
    /// Every pair that pressed on each other in the last substep, with how hard, N: what a pressure pad, a bell or a burr
    /// reads. B is null for the land. A pair touching at several points comes up once for each.
    /// </summary>
    /// <param name="into">Cleared, then filled in the order the contacts were found.</param>
    public void Touches(List<(Body A, Body? B, double Push, Vec3d At)> into)
    {
        into.Clear();
        double inv = 1 / (SubstepDt * SubstepDt);
        foreach (var c in _contacts)
        {
            if (c.LambdaN > 0)
            {
                into.Add((c.A, c.B, c.LambdaN * inv, c.A.WorldPoint(c.LocalA)));
            }
        }
    }

    /// <summary>Attach land (and keep water's ground in step with its edits).</summary>
    /// <param name="land">The land.</param>
    public void SetLand(Land land)
    {
        Land = land;
        land.Changed += (x0, z0, x1, z1) => Water?.RefreshGround(land, x0, z0, x1, z1);
    }

    /// <summary>Add a shallow-water grid over the land.</summary>
    /// <param name="water">The grid.</param>
    public void SetWater(Water water)
    {
        Water = water;
        if (Land is not null)
        {
            water.RefreshGround(Land, 0, 0, Land.Nx - 1, Land.Nz - 1);
        }
    }

    /// <summary>Add a splash-particle system.</summary>
    /// <param name="fluid">The particles.</param>
    public void SetFluid(Fluid fluid) => Fluid = fluid;

    /// <summary>
    /// Add a body. Its mass is the material's density times the shape's volume unless given.
    /// </summary>
    /// <param name="shape">Shape at scale 1.</param>
    /// <param name="position">Centre of mass.</param>
    /// <param name="material">Material; the default when null.</param>
    /// <param name="mass">kg; from density when null; 0 makes it static.</param>
    /// <param name="rotation">Orientation; identity when null.</param>
    public Body AddBody(Shape shape, Vec3d position, PhysMaterial? material = null, double? mass = null, Quatd? rotation = null)
    {
        var m = material ?? PhysMaterial.Default;
        var b = new Body(_bodies.Count, shape, m, mass ?? (m.Density * shape.Volume(1)))
        {
            Position = position,
            Rotation = rotation ?? Quatd.Identity,
        };
        b.PrevPosition = b.Position;
        b.PrevRotation = b.Rotation;
        _bodies.Add(b);
        _order.Add(b.Id);
        return b;
    }

    /// <summary>Add a body that never moves.</summary>
    /// <param name="shape">Shape.</param>
    /// <param name="position">Centre.</param>
    /// <param name="material">Material.</param>
    /// <param name="rotation">Orientation.</param>
    public Body AddStatic(Shape shape, Vec3d position, PhysMaterial? material = null, Quatd? rotation = null) =>
        AddBody(shape, position, material, 0, rotation);

    /// <summary>Take a body out, with every joint on it.</summary>
    /// <param name="b">The body.</param>
    public void RemoveBody(Body b)
    {
        if (!b.Alive)
        {
            return;
        }

        b.Alive = false;
        _joints.RemoveAll(j => j.A == b || j.B == b);
        _order.Remove(b.Id);
        _pairsStale = true;
    }

    /// <summary>A new collision group number: bodies in one group never collide with each other.</summary>
    public int NewGroup() => _nextGroup++;

    /// <summary>Make a joint between a and b (or a fixed world point when b is null).</summary>
    /// <param name="kind">Fixed, hinge, motor, slider, rope or link.</param>
    /// <param name="a">The first body.</param>
    /// <param name="b">The second body, or null.</param>
    /// <param name="anchorA">Anchor in A's frame.</param>
    /// <param name="anchorB">Anchor in B's frame, or the world point.</param>
    public Joint AddJoint(JointKind kind, Body a, Body? b, Vec3d anchorA, Vec3d anchorB)
    {
        a.Wake();
        b?.Wake();
        var j = new Joint(_nextJointId++, kind, a, b, anchorA, anchorB);
        if (kind is JointKind.Rope or JointKind.Link)
        {
            j.RestLength = QMath.Len(j.WorldAnchorB - j.WorldAnchorA);
            j.FirstRestLength = j.RestLength;
        }

        // frames: B's frame starts aligned with A's, so the joint holds the bodies as they are now
        var qa = a.Rotation;
        var qb = b?.Rotation ?? Quatd.Identity;
        j.FrameB = QMath.Mul(QMath.Conj(qb), qa);
        _joints.Add(j);
        _pairsStale = true;
        return j;
    }

    /// <summary>Make a joint between two bodies at one world point, with the joint's axis along a world direction.</summary>
    /// <param name="kind">The kind.</param>
    /// <param name="a">The first body.</param>
    /// <param name="b">The second body, or null for the world.</param>
    /// <param name="point">The shared world point.</param>
    /// <param name="axis">The hinge or slide axis, world frame (unit).</param>
    public Joint Connect(JointKind kind, Body a, Body? b, Vec3d point, Vec3d? axis = null)
    {
        var la = QMath.Scale(a.Rotation.InverseRotate(point - a.Position), 1 / a.SizeScale);
        var lb = b is null ? point : QMath.Scale(b.Rotation.InverseRotate(point - b.Position), 1 / b.SizeScale);
        var j = AddJoint(kind, a, b, la, lb);
        var ax = axis ?? Vec3d.Right;
        var turn = Between(Vec3d.Right, ax);
        j.FrameA = QMath.Mul(QMath.Conj(a.Rotation), turn);
        j.FrameB = b is null ? turn : QMath.Mul(QMath.Conj(b.Rotation), turn);
        return j;
    }

    /// <summary>Take a joint out.</summary>
    /// <param name="j">The joint.</param>
    public void RemoveJoint(Joint j)
    {
        j.A.Wake();
        j.B?.Wake();
        _joints.Remove(j);
        _pairsStale = true;
    }

    /// <summary>Change a body's size: its shape, inertia and joint anchors all scale together.</summary>
    /// <param name="b">The body.</param>
    /// <param name="scale">The new size scale (above 0).</param>
    public void SetSize(Body b, double scale)
    {
        if (!(scale > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(scale), "Size must be above 0.");
        }

        if (scale != b.SizeScale)
        {
            b.Wake();
        }

        b.SizeScale = scale;
        b.UpdateInertia();
    }

    /// <summary>Queue a land edit; it applies at the start of the next tick, so every machine applies it at the same point.</summary>
    /// <param name="e">The edit.</param>
    public void Edit(LandEdit e) => _pendingEdits.Add(e);

    /// <summary>Advance one 120 Hz tick.</summary>
    public void Step()
    {
        _brokenThisTick.Clear();
        _yieldedThisTick.Clear();
        if (Land is not null && _pendingEdits.Count > 0)
        {
            foreach (var e in _pendingEdits)
            {
                Land.Apply(e);
            }

            WakeAll();
        }

        _pendingEdits.Clear();
        if (Settings.EvenGrowth)
        {
            foreach (var b in _bodies)
            {
                b.SizeFrom = b.SizeScale;
            }
        }

        Energy.Step(SimLayer.Dt);
        if (Settings.EvenGrowth)
        {
            foreach (var b in _bodies)
            {
                b.SizeTo = b.SizeScale;
                b.Growth = KMath.Abs(b.SizeTo - b.SizeFrom) * b.Shape.Radius / SimLayer.Dt;
                b.SizeScale = b.SizeFrom;
            }
        }

        if (Water is not null)
        {
            Water.ApplyForces(_bodies, Field, SimLayer.Dt);
        }

        ApplyAir();
        Air.Apply();
        foreach (var b in _bodies)
        {
            if (b.Asleep && (b.Force != Vec3d.Zero || b.Torque != Vec3d.Zero || b.Submerged > 0))
            {
                b.Wake();
            }
        }

        if (_pairsStale)
        {
            if (Settings.Clumps)
            {
                RebuildClumps();
            }

            RebuildPairs();
        }

        foreach (var c in _clumps)
        {
            c.Gather();
            if (Settings.EvenGrowth)
            {
                c.SpreadGrowth();
            }
        }

        foreach (var j in _joints)
        {
            j.LastForce = 0;
            j.LastTorque = 0;
        }

        double h = SubstepDt;
        for (int s = 0; s < Settings.Substeps; s++)
        {
            if (Settings.EvenGrowth)
            {
                double t = (s + 1.0) / Settings.Substeps;
                foreach (var b in _bodies)
                {
                    b.GrowRate = 0;
                    if (b.SizeTo != b.SizeScale)
                    {
                        double was = b.SizeScale;
                        b.SizeScale = s + 1 == Settings.Substeps ? b.SizeTo : b.SizeFrom + ((b.SizeTo - b.SizeFrom) * t);
                        b.GrowRate = (b.SizeScale - was) / (h * b.SizeScale);
                    }
                }

                foreach (var c in _clumps)
                {
                    c.Regrow(h);
                }
            }

            Substep(h);
        }

        UpdateLinks();
        _joints.RemoveAll(j => j.Broken);
        if (_brokenThisTick.Count > 0)
        {
            _pairsStale = true;
            foreach (var j in _brokenThisTick)
            {
                j.A.Wake();
                j.B?.Wake();
            }
        }

        if (Settings.Sleep)
        {
            UpdateSleep();
        }

        Fluid?.Step(SimLayer.Dt, Field, Land, Water);
        if (Water is not null && (Tick + 1) % PhysicsLayer.WaterEveryTicks == 0)
        {
            Water.Step(SimLayer.Dt * PhysicsLayer.WaterEveryTicks, Field);
        }

        foreach (var b in _bodies)
        {
            b.Force = Vec3d.Zero;
            b.Torque = Vec3d.Zero;
            if (b.HoldTicks > 0)
            {
                b.HoldTicks--;
            }
        }

        Effects.Record();
        Tick++;
    }

    /// <summary>
    /// Group bodies that touch or are jointed (union-find over the last substep's contacts and the joints). A group
    /// with anything awake and moving wakes whole; a group that stayed still for <see cref="PhysicsSettings.SleepTicks"/>
    /// falls asleep whole.
    /// </summary>
    private void UpdateSleep()
    {
        int n = _bodies.Count;
        if (_island.Length < n)
        {
            _island = new int[n * 2];
        }

        for (int i = 0; i < n; i++)
        {
            _island[i] = i;
        }

        foreach (var c in _contacts)
        {
            if (c.B is not null && c.B.InvMass > 0)
            {
                Union(c.A.Id, c.B.Id);
            }
        }

        foreach (var j in _joints)
        {
            if (j.B is not null && j.B.InvMass > 0 && j.A.InvMass > 0)
            {
                Union(j.A.Id, j.B.Id);
            }
        }

        // per group: is anything awake and moving, and the least still count
        var moving = new bool[n];
        var least = new int[n];
        Array.Fill(least, int.MaxValue);
        double v2 = Settings.SleepSpeed * Settings.SleepSpeed, w2 = Settings.SleepTurn * Settings.SleepTurn;
        foreach (var b in _bodies)
        {
            if (!b.Alive || b.InvMass == 0)
            {
                continue;
            }

            bool still = b.Asleep || (QMath.Len2(b.Velocity) < v2 && QMath.Len2(b.AngularVelocity) < w2 && b.HoldTicks == 0 && b.Submerged == 0 && b.Force == Vec3d.Zero);
            b.StillTicks = still ? b.StillTicks + 1 : 0;
            int r = Find(b.Id);
            moving[r] |= !still;
            least[r] = System.Math.Min(least[r], b.StillTicks);
        }

        foreach (var b in _bodies)
        {
            if (!b.Alive || b.InvMass == 0)
            {
                continue;
            }

            int r = Find(b.Id);
            if (moving[r])
            {
                if (b.Asleep)
                {
                    b.Wake();
                }
            }
            else if (!b.Asleep && least[r] >= Settings.SleepTicks)
            {
                b.Asleep = true;
                b.Velocity = Vec3d.Zero;
                b.AngularVelocity = Vec3d.Zero;
            }
        }
    }

    private int Find(int i)
    {
        while (_island[i] != i)
        {
            _island[i] = _island[_island[i]];
            i = _island[i];
        }

        return i;
    }

    private void Union(int a, int b)
    {
        int ra = Find(a), rb = Find(b);
        if (ra != rb)
        {
            // the lower id is the root, so groups come out the same whatever the order
            if (ra < rb)
            {
                _island[rb] = ra;
            }
            else
            {
                _island[ra] = rb;
            }
        }
    }

    private void ApplyAir()
    {
        foreach (var b in _bodies)
        {
            if (!b.Alive || b.DragArea <= 0 || b.InvMass == 0)
            {
                continue;
            }

            var rel = Field.Wind(b.Position) - b.Velocity;
            double speed = QMath.Len(rel);
            b.Force = b.Force.AddScaled(rel, 0.5 * Settings.AirDensity * b.DragArea * speed);
        }
    }

    private void Substep(double h)
    {
        // 0. where each firm drive should have got to by the end of this substep
        foreach (var j in _joints)
        {
            if (!j.Firm || j.Broken || !(j.MotorTorque > 0) || j.Kind is not (JointKind.Motor or JointKind.Slider))
            {
                continue;
            }

            bool turns = j.Kind == JointKind.Motor;
            double at = turns ? j.Angle : j.Offset;
            double want = j.Servo ? KMath.Clamp((turns ? Turn(j.Target - at) : j.Target - at) * j.ServoGain, -j.MotorSpeed, j.MotorSpeed) : j.MotorSpeed;
            j.DriveTo = at + (want * h * j.A.ClockRate);
            j.LambdaDrive = 0;
        }

        // 1. integrate: each body runs on its own clock
        foreach (var c in _clumps)
        {
            c.Integrate(h, Field, Settings.Gyroscopic);
        }

        foreach (var b in _bodies)
        {
            if (b.Clump is not null)
            {
                continue;
            }

            b.PrevPosition = b.Position;
            b.PrevRotation = b.Rotation;
            if (!b.Moves)
            {
                if (b.HoldTicks > 0)
                {
                    b.Velocity = Vec3d.Zero;
                    b.AngularVelocity = Vec3d.Zero;
                }

                continue;
            }

            double hb = h * b.ClockRate;
            b.StepDt = hb;
            var g = Field.Gravity(b.Position);
            b.Gravity = g;
            b.Velocity = b.Velocity.AddScaled(g, hb).AddScaled(b.Force, hb * b.InvMass);
            b.Position = b.Position.AddScaled(b.Velocity, hb);
            if (!b.LockRotation)
            {
                if (b.Torque != Vec3d.Zero)
                {
                    b.AngularVelocity += b.InvInertiaTimes(b.Torque) * hb;
                }

                if (Settings.Gyroscopic)
                {
                    KeepMomentum(b, hb);
                }

                b.Rotation = b.Rotation.Step(b.AngularVelocity, hb);
            }
        }

        foreach (var j in _joints)
        {
            if (j.ReelSpeed != 0 && j.Kind == JointKind.Rope && !(j.ReelSpeed < 0 && j.LastForce > j.ReelForce))
            {
                j.RestLength = KMath.Clamp(j.RestLength + (j.ReelSpeed * h), j.ReelMin, j.ReelMax);
                j.A.Wake();
                j.B?.Wake();
            }
        }

        // 2. find contacts on the predicted positions
        FindContacts(h);

        // 3. solve: joints and contact normals together, a few passes, then static friction once
        double inv = 1 / (h * h);
        _rated.Clear();
        foreach (var j in _joints)
        {
            j.LambdaPos = 0;
            j.LambdaAng = 0;
            j.LambdaLimit = 0;
            j.CarriedPos = Vec3d.Zero;
            j.CarriedAng = Vec3d.Zero;
            if (j.Rated && !j.Broken)
            {
                _rated.Add(j);
            }
        }

        for (int it = 0; it < Settings.Iterations; it++)
        {
            foreach (var j in _joints)
            {
                if (!j.Broken && !j.Fused)
                {
                    SolveJoint(j, inv);
                }
            }

            for (int sweep = 0; sweep < Settings.WeldSweeps && _rated.Count > 0; sweep++)
            {
                for (int i = _rated.Count - 1; i >= 0; i--)
                {
                    SolveJoint(_rated[i], inv);
                }

                for (int i = 0; i < _rated.Count; i++)
                {
                    SolveJoint(_rated[i], inv);
                }
            }

            SolveNormals();
        }

        SolveStaticFriction();
        foreach (var j in _joints)
        {
            if (j.Broken)
            {
                continue;
            }

            double force = KMath.Abs(j.LambdaPos + j.LambdaLimit) * inv;
            double torque = KMath.Abs(j.LambdaAng) * inv;
            j.LastForce = KMath.Max(j.LastForce, force);
            j.LastTorque = KMath.Max(j.LastTorque, torque);
            if (j.Rated && j.Kind == JointKind.Fixed && Flow(j, force, torque))
            {
                if (j.PlasticSlip > j.BreakSlip || j.PlasticTurn > j.BreakTurn)
                {
                    Break(j);
                }

                continue;
            }

            if (force > j.BreakForce || torque > j.BreakTorque)
            {
                Break(j);
            }
        }

        // 4. velocities from positions
        foreach (var c in _clumps)
        {
            c.Derive();
        }

        foreach (var b in _bodies)
        {
            if (!b.Moves || b.Clump is not null)
            {
                continue;
            }

            double hb = b.StepDt;
            b.PreSolveVelocity = b.Velocity;
            b.PreSolveAngular = b.AngularVelocity;
            b.Velocity = (b.Position - b.PrevPosition) * (1 / hb);
            if (!b.LockRotation)
            {
                var dq = QMath.Mul(b.Rotation, QMath.Conj(b.PrevRotation));
                double k = (dq.W >= 0 ? 2 : -2) / hb;
                b.AngularVelocity = new Vec3d(dq.X * k, dq.Y * k, dq.Z * k);
            }
        }

        // 5. velocity solve: friction, restitution, motors
        SolveVelocities(h);
    }

    /// <summary>Find what is stuck fast to what: every set of moving bodies joined by plain welds is one clump.</summary>
    private void RebuildClumps()
    {
        _clumps.Clear();
        foreach (var b in _bodies)
        {
            b.Clump = null;
        }

        var welds = new Dictionary<Body, List<Joint>>();
        void On(Body b, Joint j)
        {
            if (!welds.TryGetValue(b, out var list))
            {
                welds[b] = list = [];
            }

            list.Add(j);
        }

        foreach (var j in _joints)
        {
            j.Fused = j.Kind == JointKind.Fixed && !j.Broken && !j.Rated && j.B is not null && j.A.InvMass > 0 && j.B.InvMass > 0
                && !j.A.LockRotation && !j.B.LockRotation && j.Compliance == 0
                && double.IsPositiveInfinity(j.BreakForce) && double.IsPositiveInfinity(j.BreakTorque);
            if (j.Fused)
            {
                On(j.A, j);
                On(j.B!, j);
            }
        }

        foreach (var root in _bodies)
        {
            if (root.Clump is not null || !welds.ContainsKey(root))
            {
                continue;
            }

            var members = new List<Body> { root };
            var parents = new List<int> { -1 };
            var by = new List<Joint?> { null };
            var seen = new HashSet<Body> { root };
            for (int i = 0; i < members.Count; i++)
            {
                foreach (var j in welds[members[i]])
                {
                    var other = j.A == members[i] ? j.B! : j.A;
                    if (seen.Add(other))
                    {
                        members.Add(other);
                        parents.Add(i);
                        by.Add(j);
                    }
                }
            }

            _clumps.Add(new Clump(members, parents, by));
        }
    }

    private void RebuildPairs()
    {
        _noCollide.Clear();
        foreach (var j in _joints)
        {
            if (!j.CollideConnected && j.B is not null)
            {
                _noCollide.Add(PairKey(j.A.Id, j.B.Id));
            }
        }

        _pairsStale = false;
    }

    private static long PairKey(int a, int b) => a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;

    private void FindContacts(double h)
    {
        _contacts.Clear();

        // land first: a stack is solved from the ground up
        if (Land is not null)
        {
            foreach (var b in _bodies)
            {
                if (b.Moves)
                {
                    Collide.BodyLand(b, Land, _contacts);
                }
            }
        }


        // sweep and prune on x: insertion sort keeps the nearly sorted order cheap and the result fixed (ties by id)
        for (int i = 1; i < _order.Count; i++)
        {
            int cur = _order[i];
            double key = MinX(_bodies[cur]);
            int k = i - 1;
            while (k >= 0 && (MinX(_bodies[_order[k]]) > key || (MinX(_bodies[_order[k]]) == key && _order[k] > cur)))
            {
                _order[k + 1] = _order[k];
                k--;
            }

            _order[k + 1] = cur;
        }

        for (int i = 0; i < _order.Count; i++)
        {
            var a = _bodies[_order[i]];
            double maxX = a.Position.X + a.BoundRadius + Margin(a, h);
            for (int k = i + 1; k < _order.Count; k++)
            {
                var b = _bodies[_order[k]];
                if (MinX(b) > maxX)
                {
                    break;
                }

                if (!a.Moves && !b.Moves)
                {
                    continue;
                }

                if (a.Group > 0 && a.Group == b.Group)
                {
                    continue;
                }

                double reach = a.BoundRadius + b.BoundRadius + Margin(a, h) + Margin(b, h);
                if (QMath.Len2(a.Position - b.Position) > reach * reach)
                {
                    continue;
                }

                if (_noCollide.Contains(PairKey(a.Id, b.Id)))
                {
                    continue;
                }

                // something moving reaches a sleeping body: it wakes now, not after this tick
                WakeIfHit(a, b);
                WakeIfHit(b, a);

                // lower id first, so the pair is the same whichever way the sweep met it
                if (a.Id < b.Id)
                {
                    Collide.Pair(a, b, _contacts);
                }
                else
                {
                    Collide.Pair(b, a, _contacts);
                }
            }
        }

        // the normal speed before this substep's solve, for restitution; and where static friction holds each
        // contact: a contact seen in the last few substeps keeps the anchors it had, a new one starts where it is
        _substep++;
        for (int i = 0; i < _contacts.Count; i++)
        {
            var c = _contacts[i];
            var pa = c.A.WorldPoint(c.LocalA);
            var vb = c.B is null ? Vec3d.Zero : c.B.SurfaceVelocity(pa);
            c.PreNormalVelocity = Vec3d.Dot(c.A.SurfaceVelocity(pa) - vb, c.Normal);
            if (_anchors.TryGetValue((c.A.Id, c.B?.Id ?? -1, c.Feature), out var held) && _substep - held.Substep <= AnchorMemory)
            {
                c.AnchorA = held.A;
                c.AnchorB = held.B;
            }
            else
            {
                c.AnchorA = c.LocalA;
                c.AnchorB = c.LocalB;
            }

            _contacts[i] = c;
        }
    }

    private void WakeIfHit(Body sleeper, Body other)
    {
        double v = Settings.SleepSpeed;
        if (sleeper.Asleep && other.Moves && QMath.Len2(other.Velocity) > v * v)
        {
            sleeper.Wake();
        }
    }

    private static double MinX(Body b) => b.Position.X - b.BoundRadius;

    private static double Margin(Body b, double h) => 0.005 + (QMath.Len(b.Velocity) * h * b.ClockRate);

    // ---- the constraint kernels ----

    /// <summary>Move a and b so that a's point pa moves along d (and b's the other way), as far as |d|.</summary>
    private static double SolvePositional(Body a, Body? b, Vec3d pa, Vec3d pb, Vec3d d, double alpha, ref double lambda)
    {
        double c = QMath.Len(d);
        if (c < 1e-14)
        {
            return 0;
        }

        var n = d * (1 / c);
        var ra = pa - a.Position;
        var rb = b is null ? Vec3d.Zero : pb - b.Position;
        double w = a.GeneralInvMass(ra, n) + (b?.GeneralInvMass(rb, n) ?? 0);
        if (w + alpha <= 0)
        {
            return 0;
        }

        double dl = (c - (alpha * lambda)) / (w + alpha);
        lambda += dl;
        var p = n * dl;
        a.ApplyPositional(p, ra);
        b?.ApplyPositional(QMath.Neg(p), rb);
        return dl;
    }

    /// <summary>Turn a by the rotation vector e (and b the other way), as far as |e|.</summary>
    private static double SolveAngular(Body a, Body? b, Vec3d e, double alpha, ref double lambda)
    {
        double c = QMath.Len(e);
        if (c < 1e-14)
        {
            return 0;
        }

        var n = e * (1 / c);
        double w = a.AngularInvMass(n) + (b?.AngularInvMass(n) ?? 0);
        if (w + alpha <= 0)
        {
            return 0;
        }

        double dl = (c - (alpha * lambda)) / (w + alpha);
        lambda += dl;
        a.ApplyAngular(n * dl);
        b?.ApplyAngular(n * -dl);
        return dl;
    }

    /// <summary>
    /// How far along unit n a rated weld may add to what it already carries: all of dl, or as much as brings the
    /// total to its limit.
    /// </summary>
    private static double WithinLimit(Vec3d carried, Vec3d n, double dl, double most)
    {
        if (dl <= 0 || double.IsPositiveInfinity(most))
        {
            return dl;
        }

        var total = carried.AddScaled(n, dl);
        if (QMath.Len2(total) <= most * most)
        {
            return dl;
        }

        // |carried + n·s| = most
        double along = Vec3d.Dot(carried, n);
        double disc = (along * along) - (QMath.Len2(carried) - (most * most));
        if (disc <= 0)
        {
            return 0;
        }

        double s = KMath.Sqrt(disc) - along;
        return s <= 0 ? 0 : s < dl ? s : dl;
    }

    /// <summary>A rated weld: hold the angle and the point, carrying no more than its limits.</summary>
    private static void SolveWeld(Joint j, double inv, double alpha)
    {
        var a = j.A;
        var b = j.B;
        var qa = QMath.Mul(a.Rotation, j.FrameA);
        var qb = b is null ? j.FrameB : QMath.Mul(b.Rotation, j.FrameB);
        var dq = QMath.Mul(qb, QMath.Conj(qa));
        double k = dq.W >= 0 ? 2 : -2;
        var e = new Vec3d(dq.X * k, dq.Y * k, dq.Z * k);
        double c = QMath.Len(e);
        if (c >= 1e-14)
        {
            var n = e * (1 / c);
            double w = a.AngularInvMass(n) + (b?.AngularInvMass(n) ?? 0);
            if (w + alpha > 0)
            {
                double dl = (c - (alpha * Vec3d.Dot(j.CarriedAng, n))) / (w + alpha);
                dl = WithinLimit(j.CarriedAng, n, dl, j.TorqueLimit / inv);
                j.CarriedAng = j.CarriedAng.AddScaled(n, dl);
                a.ApplyAngular(n * dl);
                b?.ApplyAngular(n * -dl);
            }
        }

        var pa = j.WorldAnchorA;
        var pb = j.WorldAnchorB;
        var d = pb - pa;
        c = QMath.Len(d);
        if (c >= 1e-14)
        {
            var n = d * (1 / c);
            var ra = pa - a.Position;
            var rb = b is null ? Vec3d.Zero : pb - b.Position;
            double w = a.GeneralInvMass(ra, n) + (b?.GeneralInvMass(rb, n) ?? 0);
            if (w + alpha > 0)
            {
                double dl = (c - (alpha * Vec3d.Dot(j.CarriedPos, n))) / (w + alpha);
                dl = WithinLimit(j.CarriedPos, n, dl, j.ForceLimit / inv);
                j.CarriedPos = j.CarriedPos.AddScaled(n, dl);
                var p = n * dl;
                a.ApplyPositional(p, ra);
                b?.ApplyPositional(QMath.Neg(p), rb);
            }
        }

        j.LambdaAng = QMath.Len(j.CarriedAng);
        j.LambdaPos = QMath.Len(j.CarriedPos);
    }

    private void SolveJoint(Joint j, double inv)
    {
        var a = j.A;
        var b = j.B;
        double alpha = j.Compliance * inv;
        if (j.Rated && j.Kind == JointKind.Fixed)
        {
            SolveWeld(j, inv, alpha);
            return;
        }

        var qa = QMath.Mul(a.Rotation, j.FrameA);
        var qb = b is null ? j.FrameB : QMath.Mul(b.Rotation, j.FrameB);

        // orientation first
        switch (j.Kind)
        {
            case JointKind.Fixed:
            case JointKind.Slider:
                {
                    var dq = QMath.Mul(qb, QMath.Conj(qa));
                    double k = dq.W >= 0 ? 2 : -2;
                    SolveAngular(a, b, new Vec3d(dq.X * k, dq.Y * k, dq.Z * k), alpha, ref j.LambdaAng);
                    break;
                }

            case JointKind.Hinge:
            case JointKind.Motor:
                {
                    var axA = qa.Rotate(Vec3d.Right);
                    var axB = qb.Rotate(Vec3d.Right);
                    SolveAngular(a, b, Vec3d.Cross(axA, axB), alpha, ref j.LambdaAng);
                    if (j.Firm && j.Kind == JointKind.Motor && j.MotorTorque > 0)
                    {
                        var axis = QMath.Mul(a.Rotation, j.FrameA).Rotate(Vec3d.Right);
                        double w = a.AngularInvMass(axis) + (b?.AngularInvMass(axis) ?? 0);
                        if (w > 0)
                        {
                            double most = j.MotorTorque / inv, was = j.LambdaDrive;
                            j.LambdaDrive = KMath.Clamp(was + (Turn(j.DriveTo - j.Angle) / w), -most, most);
                            a.ApplyAngular(axis * (was - j.LambdaDrive));
                            b?.ApplyAngular(axis * (j.LambdaDrive - was));
                        }
                    }

                    if (!double.IsNegativeInfinity(j.MinAngle) || !double.IsPositiveInfinity(j.MaxAngle))
                    {
                        double at = j.Angle, over = at < j.MinAngle ? at - j.MinAngle : at > j.MaxAngle ? at - j.MaxAngle : 0;
                        if (over != 0)
                        {
                            SolveAngular(a, b, QMath.Mul(a.Rotation, j.FrameA).Rotate(Vec3d.Right) * over, 0, ref j.LambdaLimit);
                            j.LambdaLimit = 0;
                        }
                    }

                    break;
                }
        }

        var pa = j.WorldAnchorA;
        var pb = j.WorldAnchorB;
        var d = pb - pa;
        switch (j.Kind)
        {
            case JointKind.Fixed:
            case JointKind.Hinge:
            case JointKind.Motor:
                SolvePositional(a, b, pa, pb, d, alpha, ref j.LambdaPos);
                break;
            case JointKind.Slider:
                {
                    var axis = QMath.Mul(a.Rotation, j.FrameA).Rotate(Vec3d.Right);
                    double along = Vec3d.Dot(d, axis);
                    SolvePositional(a, b, pa, pb, d - (axis * along), alpha, ref j.LambdaPos);
                    if (j.Firm && j.MotorTorque > 0)
                    {
                        pa = j.WorldAnchorA;
                        pb = j.WorldAnchorB;
                        along = Vec3d.Dot(pb - pa, axis);
                        var ra = pb - a.Position;
                        var rb = b is null ? Vec3d.Zero : pb - b.Position;
                        double w = a.GeneralInvMass(ra, axis) + (b?.GeneralInvMass(rb, axis) ?? 0);
                        if (w > 0)
                        {
                            double most = j.MotorTorque / inv, was = j.LambdaDrive;
                            j.LambdaDrive = KMath.Clamp(was + ((j.DriveTo - along) / w), -most, most);
                            a.ApplyPositional(axis * (was - j.LambdaDrive), ra);
                            b?.ApplyPositional(axis * (j.LambdaDrive - was), rb);
                            along = Vec3d.Dot(j.WorldAnchorB - j.WorldAnchorA, axis);
                        }
                    }

                    if (along < j.SlideMin || along > j.SlideMax)
                    {
                        pa = j.WorldAnchorA;
                        pb = j.WorldAnchorB;
                        along = Vec3d.Dot(pb - pa, axis);
                        double lim = along < j.SlideMin ? j.SlideMin : j.SlideMax;
                        SolvePositional(a, b, pa, pb, axis * (along - lim), 0, ref j.LambdaLimit);
                    }

                    break;
                }

            case JointKind.Rope:
                {
                    double len = QMath.Len(d), rest = j.ScaledRest;
                    j.Strain = rest > 0 ? (len - rest) / rest : 0;
                    if (len > rest)
                    {
                        SolvePositional(a, b, pa, pb, d * ((len - rest) / len), alpha, ref j.LambdaPos);
                    }

                    break;
                }

            case JointKind.Link:
                {
                    double len = QMath.Len(d), rest = j.ScaledRest;
                    if (len > 1e-12)
                    {
                        SolvePositional(a, b, pa, pb, d * ((len - rest) / len), alpha, ref j.LambdaPos);
                    }

                    break;
                }
        }

    }

    /// <summary>
    /// A weld that carried its limit this substep keeps what it could not hold: its rest position and angle move to
    /// where the bodies are, so the bend or slip stays when the load comes off. Returns whether it can yield at all.
    /// </summary>
    private bool Flow(Joint j, double force, double torque)
    {
        double forceLimit = j.ForceLimit, torqueLimit = j.TorqueLimit;
        if (double.IsPositiveInfinity(forceLimit) && double.IsPositiveInfinity(torqueLimit))
        {
            return false;
        }

        var a = j.A;
        var b = j.B;
        bool moved = false;
        if (torque >= torqueLimit * (1 - 1e-9))
        {
            var qa = QMath.Mul(a.Rotation, j.FrameA);
            var qb = b is null ? j.FrameB : QMath.Mul(b.Rotation, j.FrameB);
            var dq = QMath.Mul(qb, QMath.Conj(qa));
            double turn = 2 * KMath.Sqrt((dq.X * dq.X) + (dq.Y * dq.Y) + (dq.Z * dq.Z));
            if (turn > 1e-12)
            {
                j.FrameB = QMath.Normalize(b is null ? qa : QMath.Mul(QMath.Conj(b.Rotation), qa));
                j.PlasticTurn += turn;
                moved = true;
            }
        }

        if (force >= forceLimit * (1 - 1e-9))
        {
            var pa = j.WorldAnchorA;
            double slip = QMath.Len(j.WorldAnchorB - pa);
            if (slip > 1e-12)
            {
                j.AnchorB = b is null
                    ? pa
                    : QMath.Scale(b.Rotation.InverseRotate(pa - b.Position), 1 / b.SizeScale);
                j.PlasticSlip += slip;
                moved = true;
            }
        }

        if (moved && !_yieldedThisTick.Contains(j))
        {
            _yieldedThisTick.Add(j);
        }

        return true;
    }

    private void Break(Joint j)
    {
        if (j.Broken)
        {
            return;
        }

        j.Broken = true;
        _brokenThisTick.Add(j);
    }

    /// <summary>Soft links: past yield the rest length moves for good, past break they snap.</summary>
    private void UpdateLinks()
    {
        foreach (var j in _joints)
        {
            if (j.Kind != JointKind.Link || j.Broken)
            {
                continue;
            }

            double len = QMath.Len(j.WorldAnchorB - j.WorldAnchorA);
            double scale = j.B is null ? j.A.SizeScale : 0.5 * (j.A.SizeScale + j.B.SizeScale);
            double rest = j.RestLength * scale;
            double strain = rest > 0 ? (len - rest) / rest : 0;
            double first = j.FirstRestLength * scale;
            double total = first > 0 ? KMath.Abs((len - first) / first) : 0;
            j.Strain = strain;
            double mag = KMath.Abs(strain);
            if (total > j.BreakStrain)
            {
                Break(j);
            }
            else if (mag > j.YieldStrain)
            {
                double target = len / (1 + (strain > 0 ? j.YieldStrain : -j.YieldStrain));
                j.RestLength = target / scale;
            }
        }
    }

    private void SolveNormals()
    {
        double free = Settings.EscapeSpeed;
        bool limited = !double.IsPositiveInfinity(free);
        double h = SubstepDt;
        for (int i = 0; i < _contacts.Count; i++)
        {
            var c = _contacts[i];
            var pa = c.A.WorldPoint(c.LocalA);
            var pb = c.B is null ? c.LocalB : c.B.WorldPoint(c.LocalB);
            double depth = Vec3d.Dot(pb - pa, c.Normal);
            if (depth > 0)
            {
                if (limited)
                {
                    // what this contact may move in one substep: what closed on it, what grew into it, and a little more
                    double closing = KMath.Max(0, -c.PreNormalVelocity) * KMath.Max(c.A.ClockRate, c.B?.ClockRate ?? 1);
                    depth = KMath.Min(depth, ((closing + free + c.A.Growth + (c.B?.Growth ?? 0)) * h) - c.Moved);
                    if (depth <= 0)
                    {
                        continue;
                    }

                    c.Moved += depth;
                }

                SolvePositional(c.A, c.B, pa, pb, c.Normal * depth, 0, ref c.LambdaN);
                _contacts[i] = c;
            }
        }
    }

    /// <summary>Substeps a contact's friction anchors are remembered after it was last seen (two ticks).</summary>
    private int AnchorMemory => 2 * Settings.Substeps;

    /// <summary>
    /// Static friction: pull each contact's anchor on A back over its anchor on B, sideways, while the pull stays
    /// within μs·λn. The anchors stay put while the contact holds, so tiny slips can't add up to a creep; when the
    /// pull would be too strong the contact is sliding, its anchors move to where it is now, and dynamic friction
    /// takes over at the velocity step.
    /// </summary>
    private void SolveStaticFriction()
    {
        for (int i = 0; i < _contacts.Count; i++)
        {
            var c = _contacts[i];
            var a = c.A;
            var b = c.B;
            if (c.LambdaN > 0)
            {
                var n = c.Normal;
                var pa = a.WorldPoint(c.AnchorA);
                var pb = b is null ? c.AnchorB : b.WorldPoint(c.AnchorB);
                var d = pa - pb;
                var dt = d - (n * Vec3d.Dot(d, n));
                double slip = QMath.Len(dt);
                if (slip > 1e-14)
                {
                    double mu = 0.5 * (a.Material.StaticFriction + (b?.Material.StaticFriction ?? a.Material.StaticFriction));
                    var tn = dt * (1 / slip);
                    double w = a.GeneralInvMass(pa - a.Position, tn) + (b?.GeneralInvMass(pb - b.Position, tn) ?? 0);
                    if (w > 0 && c.LambdaT + (slip / w) < mu * c.LambdaN)
                    {
                        SolvePositional(a, b, pa, pb, QMath.Neg(dt), 0, ref c.LambdaT);
                    }
                    else
                    {
                        c.AnchorA = c.LocalA;
                        c.AnchorB = c.LocalB;
                    }
                }
            }

            _anchors[(a.Id, b?.Id ?? -1, c.Feature)] = (c.AnchorA, c.AnchorB, _substep);
            _contacts[i] = c;
        }

        // forget anchors not seen for a while
        if (_substep % 64 == 0)
        {
            _staleAnchors.Clear();
            foreach (var (k, v) in _anchors)
            {
                if (_substep - v.Substep > AnchorMemory)
                {
                    _staleAnchors.Add(k);
                }
            }

            foreach (var k in _staleAnchors)
            {
                _anchors.Remove(k);
            }
        }
    }

    private void SolveVelocities(double h)
    {
        for (int i = 0; i < _contacts.Count; i++)
        {
            var c = _contacts[i];
            if (c.LambdaN <= 0)
            {
                continue;
            }

            var a = c.A;
            var b = c.B;
            var n = c.Normal;
            var pa = a.WorldPoint(c.LocalA);
            var ra = pa - a.Position;
            var rb = b is null ? Vec3d.Zero : pa - b.Position;
            var v = a.SurfaceVelocity(pa) - (b is null ? Vec3d.Zero : b.SurfaceVelocity(pa));
            double vn = Vec3d.Dot(v, n);
            var vt = v - (n * vn);
            double vtl = QMath.Len(vt);
            var dv = Vec3d.Zero;

            // dynamic friction, at most enough to stop the slide
            if (vtl > 1e-12)
            {
                double mu = 0.5 * (a.Material.DynamicFriction + (b?.Material.DynamicFriction ?? a.Material.DynamicFriction));
                dv = vt * (-KMath.Min(mu * c.LambdaN / h, vtl) / vtl);
            }

            // restitution: bounce back a share of the approach speed, none for resting contact
            double e = 0.5 * (a.Material.Restitution + (b?.Material.Restitution ?? a.Material.Restitution));
            if (KMath.Abs(c.PreNormalVelocity) <= RestitutionThreshold)
            {
                e = 0;
            }

            dv = dv.AddScaled(n, -vn + KMath.Max(-e * c.PreNormalVelocity, 0));
            double l = QMath.Len(dv);
            if (l < 1e-14)
            {
                continue;
            }

            var u = dv * (1 / l);
            double w = a.GeneralInvMass(ra, u) + (b?.GeneralInvMass(rb, u) ?? 0);
            if (w <= 0)
            {
                continue;
            }

            var imp = u * (l / w);
            a.ApplyImpulse(imp, ra);
            b?.ApplyImpulse(QMath.Neg(imp), rb);
        }

        foreach (var j in _joints)
        {
            if (!j.Broken && j.Damping > 0)
            {
                Damp(j, h);
            }

            if (j.Firm)
            {
                continue;
            }

            if (j.Kind == JointKind.Slider && !j.Broken && j.MotorTorque > 0)
            {
                Push(j, h);
                continue;
            }

            if (j.Kind != JointKind.Motor || j.Broken)
            {
                continue;
            }

            var axis = QMath.Mul(j.A.Rotation, j.FrameA).Rotate(Vec3d.Right);
            double rel = Vec3d.Dot((j.B?.AngularVelocity ?? Vec3d.Zero) - j.A.AngularVelocity, axis);
            double w = j.A.AngularInvMass(axis) + (j.B?.AngularInvMass(axis) ?? 0);
            if (w <= 0)
            {
                continue;
            }

            double want = j.Servo ? KMath.Clamp(Turn(j.Target - j.Angle) * j.ServoGain, -j.MotorSpeed, j.MotorSpeed) : j.MotorSpeed;
            double imp = KMath.Clamp((want - rel) / w, -j.MotorTorque * h, j.MotorTorque * h);
            j.A.ApplyAngularImpulse(axis * -imp);
            j.B?.ApplyAngularImpulse(axis * imp);
        }
    }

    private static double Turn(double a) => a > KMath.PI ? a - (2 * KMath.PI) : a < -KMath.PI ? a + (2 * KMath.PI) : a;

    /// <summary>A slider's drive: push B along the axis at the speed asked for, with no more than its force.</summary>
    private static void Push(Joint j, double h)
    {
        var axis = QMath.Mul(j.A.Rotation, j.FrameA).Rotate(Vec3d.Right);
        var pa = j.WorldAnchorA;
        var pb = j.WorldAnchorB;
        double rel = Vec3d.Dot((j.B?.PointVelocity(pb) ?? Vec3d.Zero) - j.A.PointVelocity(pb), axis);
        double w = j.A.GeneralInvMass(pb - j.A.Position, axis) + (j.B?.GeneralInvMass(pb - j.B.Position, axis) ?? 0);
        if (w <= 0)
        {
            return;
        }

        double want = j.Servo ? KMath.Clamp((j.Target - Vec3d.Dot(pb - pa, axis)) * j.ServoGain, -j.MotorSpeed, j.MotorSpeed) : j.MotorSpeed;
        var imp = axis * KMath.Clamp((want - rel) / w, -j.MotorTorque * h, j.MotorTorque * h);
        j.A.ApplyImpulse(QMath.Neg(imp), pb - j.A.Position);
        j.B?.ApplyImpulse(imp, pb - j.B.Position);
    }

    /// <summary>A joint's damping: implicit, so however strong it is it can only slow the joint, never turn it round.</summary>
    private static void Damp(Joint j, double h)
    {
        if (j.Kind is JointKind.Hinge or JointKind.Motor)
        {
            var axis = QMath.Mul(j.A.Rotation, j.FrameA).Rotate(Vec3d.Right);
            double rel = Vec3d.Dot((j.B?.AngularVelocity ?? Vec3d.Zero) - j.A.AngularVelocity, axis);
            double w = j.A.AngularInvMass(axis) + (j.B?.AngularInvMass(axis) ?? 0);
            var turn = axis * (rel * j.Damping * h / (1 + (j.Damping * h * w)));
            j.A.ApplyAngularImpulse(turn);
            j.B?.ApplyAngularImpulse(QMath.Neg(turn));
            return;
        }

        var pa = j.WorldAnchorA;
        var pb = j.WorldAnchorB;
        var d = pb - pa;
        double len = QMath.Len(d);
        Vec3d n;
        if (j.Kind == JointKind.Slider)
        {
            n = QMath.Mul(j.A.Rotation, j.FrameA).Rotate(Vec3d.Right);
        }
        else
        {
            if (len < 1e-9 || (j.Kind == JointKind.Rope && len < j.ScaledRest))
            {
                return;
            }

            n = d * (1 / len);
        }

        double v = Vec3d.Dot((j.B?.PointVelocity(pb) ?? Vec3d.Zero) - j.A.PointVelocity(pa), n);
        double wl = j.A.GeneralInvMass(pa - j.A.Position, n) + (j.B?.GeneralInvMass(pb - j.B.Position, n) ?? 0);
        var p = n * (v * j.Damping * h / (1 + (j.Damping * h * wl)));
        j.A.ApplyImpulse(p, pa - j.A.Position);
        j.B?.ApplyImpulse(QMath.Neg(p), pb - j.B.Position);
    }

    /// <summary>
    /// Keep a spinning body's angular momentum through the turn it is about to make: one implicit Newton step on Euler's
    /// equations in the body's frame, which never adds energy.
    /// </summary>
    private static void KeepMomentum(Body b, double h)
    {
        var ii = b.InvInertia;
        if (ii.X <= 0 || ii.Y <= 0 || ii.Z <= 0 || (ii.X == ii.Y && ii.Y == ii.Z))
        {
            return;
        }

        double ix = 1 / ii.X, iy = 1 / ii.Y, iz = 1 / ii.Z;
        var w = b.Rotation.InverseRotate(b.AngularVelocity);
        var l = new Vec3d(ix * w.X, iy * w.Y, iz * w.Z);
        var f = Vec3d.Cross(w, l) * h;

        // J = I + h (skew(w) I − skew(I w)), row by row
        var r0 = new Vec3d(ix, h * ((-w.Z * iy) + l.Z), h * ((w.Y * iz) - l.Y));
        var r1 = new Vec3d(h * ((w.Z * ix) - l.Z), iy, h * ((-w.X * iz) + l.X));
        var r2 = new Vec3d(h * ((-w.Y * ix) + l.Y), h * ((w.X * iy) - l.X), iz);
        var c0 = Vec3d.Cross(r1, r2);
        double det = Vec3d.Dot(r0, c0);
        if (KMath.Abs(det) < 1e-300)
        {
            return;
        }

        var c1 = Vec3d.Cross(r2, r0);
        var c2 = Vec3d.Cross(r0, r1);
        var d = ((c0 * f.X) + (c1 * f.Y) + (c2 * f.Z)) * (1 / det);
        b.AngularVelocity = b.Rotation.Rotate(w - d);
    }

    /// <summary>The shortest rotation taking unit u to unit v.</summary>
    internal static Quatd Between(Vec3d u, Vec3d v)
    {
        double d = Vec3d.Dot(u, v);
        if (d > 0.999999999)
        {
            return Quatd.Identity;
        }

        if (d < -0.999999999)
        {
            var o = KMath.Abs(u.X) < 0.9 ? Vec3d.Cross(u, Vec3d.Right) : Vec3d.Cross(u, Vec3d.Up);
            o = o.Normalized;
            return new Quatd(o.X, o.Y, o.Z, 0);
        }

        var c = Vec3d.Cross(u, v);
        return QMath.Normalize(new Quatd(c.X, c.Y, c.Z, 1 + d));
    }

    /// <summary>Sum of every body's kinetic energy, J.</summary>
    public double KineticEnergy()
    {
        double e = 0;
        foreach (var b in _bodies)
        {
            if (b.Alive)
            {
                e += b.KineticEnergy;
            }
        }

        return e;
    }

    /// <summary>Potential energy in a uniform gravity g, J (−m g·x summed).</summary>
    /// <param name="g">The gravity.</param>
    public double PotentialEnergy(Vec3d g)
    {
        double e = 0;
        foreach (var b in _bodies)
        {
            if (b.Alive && b.InvMass > 0)
            {
                e -= Vec3d.Dot(g, b.Position) / b.InvMass;
            }
        }

        return e;
    }

    /// <summary>
    /// The world's state hash: every live body's state, every joint, the land's chunk hashes, the water and the
    /// particles, folded in id order. Equal on two machines means the worlds are equal.
    /// </summary>
    public ulong Hash()
    {
        var h = new StateHasher();
        h.Add(Tick);
        foreach (var b in _bodies)
        {
            if (!b.Alive)
            {
                continue;
            }

            h.Add((long)b.Id);
            h.Add(b.Position.X);
            h.Add(b.Position.Y);
            h.Add(b.Position.Z);
            h.Add(b.Rotation.X);
            h.Add(b.Rotation.Y);
            h.Add(b.Rotation.Z);
            h.Add(b.Rotation.W);
            h.Add(b.Velocity.X);
            h.Add(b.Velocity.Y);
            h.Add(b.Velocity.Z);
            h.Add(b.AngularVelocity.X);
            h.Add(b.AngularVelocity.Y);
            h.Add(b.AngularVelocity.Z);
            h.Add(b.ClockRate);
            h.Add(b.SizeScale);
            h.Add(b.InvMass);
            h.Add(b.Asleep);
        }

        foreach (var j in _joints)
        {
            h.Add((long)j.Id);
            h.Add(j.RestLength);

            // only welds that have given add to the hash, so worlds without them keep their recorded hashes
            if (j.PlasticSlip != 0 || j.PlasticTurn != 0)
            {
                h.Add(j.PlasticSlip);
                h.Add(j.PlasticTurn);
            }
        }

        if (Land is not null)
        {
            h.Add(Land.Hash());
        }

        if (Water is not null)
        {
            h.Add(Water.Hash());
        }

        if (Fluid is not null)
        {
            h.Add(Fluid.Hash());
        }

        h.Add(Energy.Hash());
        return h.Value;
    }
}
