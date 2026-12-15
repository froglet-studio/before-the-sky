using Koto.Math;

namespace Koto.Physics;

/// <summary>The kinds of joint.</summary>
public enum JointKind
{
    /// <summary>Holds the two anchors together and the two frames aligned: a weld.</summary>
    Fixed,

    /// <summary>Holds the anchors together and lets them turn about the frame's x axis only.</summary>
    Hinge,

    /// <summary>A hinge with a drive that turns it at <see cref="Joint.MotorSpeed"/>, up to <see cref="Joint.MotorTorque"/>.</summary>
    Motor,

    /// <summary>Keeps the frames aligned and lets B slide along A's x axis between the limits.</summary>
    Slider,

    /// <summary>Keeps the anchors no further apart than the rest length; slack when closer.</summary>
    Rope,

    /// <summary>
    /// Keeps the anchors at the rest length, springy by its compliance. Soft and plastic material is a lattice of
    /// these: past the yield strain the rest length moves (a dent stays), past the break strain it snaps.
    /// </summary>
    Link,
}

/// <summary>
/// A joint between two bodies, or between a body and a fixed point in the world. Made and broken while playing.
/// Anchors are in each body's frame at size scale 1 and scale with the body, so a body that grows keeps its joints
/// at the same places on it.
/// </summary>
public sealed class Joint
{
    internal Joint(int id, JointKind kind, Body a, Body? b, Vec3d anchorA, Vec3d anchorB)
    {
        Id = id;
        Kind = kind;
        A = a;
        B = b;
        AnchorA = anchorA;
        AnchorB = anchorB;
    }

    /// <summary>The joint's id in its world.</summary>
    public int Id { get; }

    /// <summary>What kind of joint.</summary>
    public JointKind Kind { get; }

    /// <summary>The first body.</summary>
    public Body A { get; }

    /// <summary>The second body, or null for a fixed point in the world.</summary>
    public Body? B { get; }

    /// <summary>The anchor in A's frame at scale 1.</summary>
    public Vec3d AnchorA { get; set; }

    /// <summary>The anchor in B's frame at scale 1, or the world point when B is null.</summary>
    public Vec3d AnchorB { get; set; }

    /// <summary>The joint frame in A's frame: its x axis is the hinge or slide axis.</summary>
    public Quatd FrameA { get; set; } = Quatd.Identity;

    /// <summary>The joint frame in B's frame (or in the world when B is null).</summary>
    public Quatd FrameB { get; set; } = Quatd.Identity;

    /// <summary>Compliance, m/N (the inverse of stiffness); 0 is perfectly stiff.</summary>
    public double Compliance { get; set; }

    /// <summary>Rest length for ropes and links, metres at scale 1.</summary>
    public double RestLength { get; set; }

    /// <summary>The force it can carry, N; above it, it breaks. +∞ never breaks.</summary>
    public double BreakForce { get; set; } = double.PositiveInfinity;

    /// <summary>The torque it can carry, N·m; above it, it breaks.</summary>
    public double BreakTorque { get; set; } = double.PositiveInfinity;

    /// <summary>
    /// For welds (fixed joints): the force past which it gives for good, N. The weld then carries only this much
    /// and what it could not hold becomes its new rest position, so the parts stay moved when the load comes off.
    /// +∞ never yields: the weld is brittle and holds until <see cref="BreakForce"/>.
    /// </summary>
    public double YieldForce { get; set; } = double.PositiveInfinity;

    /// <summary>For welds: the torque past which it bends for good, N·m. +∞ never yields.</summary>
    public double YieldTorque { get; set; } = double.PositiveInfinity;

    /// <summary>For welds that yield: how far it can slip for good before it parts, metres.</summary>
    public double BreakSlip { get; set; } = double.PositiveInfinity;

    /// <summary>For welds that yield: how far it can bend for good before it parts, radians.</summary>
    public double BreakTurn { get; set; } = double.PositiveInfinity;

    /// <summary>
    /// Whether it is a weld that stands for a section of material (<see cref="Structure.Rate"/> sets it). Rated
    /// welds are solved extra times each step, so a beam holds its shape under loads far above its own weight.
    /// </summary>
    public bool Rated { get; set; }

    /// <summary>How far it has slipped for good so far, metres.</summary>
    public double PlasticSlip { get; internal set; }

    /// <summary>How far it has bent for good so far, radians.</summary>
    public double PlasticTurn { get; internal set; }

    /// <summary>
    /// The force it carries before giving further: the yield force, rising in a line to the break force as the
    /// slip uses up its allowance (it hardens as it is worked).
    /// </summary>
    public double ForceLimit => Hardened(YieldForce, BreakForce, PlasticSlip, BreakSlip);

    /// <summary>The torque it carries before bending further; hardens like <see cref="ForceLimit"/>.</summary>
    public double TorqueLimit => Hardened(YieldTorque, BreakTorque, PlasticTurn, BreakTurn);

    /// <summary>For links: the strain past which the rest length moves for good.</summary>
    public double YieldStrain { get; set; } = double.PositiveInfinity;

    /// <summary>
    /// For links: the strain past which it snaps, measured from its first rest length, so material that keeps
    /// flowing past yield still breaks once it has stretched (or squashed) that far in all.
    /// </summary>
    public double BreakStrain { get; set; } = double.PositiveInfinity;

    /// <summary>For sliders: the lowest offset along the axis, metres.</summary>
    public double SlideMin { get; set; } = double.NegativeInfinity;

    /// <summary>For sliders: the highest offset along the axis, metres.</summary>
    public double SlideMax { get; set; } = double.PositiveInfinity;

    /// <summary>For motors: target turn rate of B relative to A about the axis, rad/s.</summary>
    public double MotorSpeed { get; set; }

    /// <summary>For motors: the most torque the drive gives, N·m.</summary>
    public double MotorTorque { get; set; }

    /// <summary>Whether the two bodies still collide with each other (off by default).</summary>
    public bool CollideConnected { get; set; }

    /// <summary>Whether it has broken (it then does nothing and is removed at the end of the tick).</summary>
    public bool Broken { get; internal set; }

    /// <summary>The largest force it carried in the last tick, N.</summary>
    public double LastForce { get; internal set; }

    /// <summary>The largest torque it carried in the last tick, N·m.</summary>
    public double LastTorque { get; internal set; }

    /// <summary>The current strain of a link or rope: (length − rest) / rest.</summary>
    public double Strain { get; internal set; }

    /// <summary>The rest length it was made with, metres at scale 1.</summary>
    public double FirstRestLength { get; internal set; }

    internal double LambdaPos;
    internal double LambdaAng;
    internal double LambdaLimit;

    // rated welds add up what they carry as vectors, so corrections that go back and forth cancel
    internal Vec3d CarriedPos;
    internal Vec3d CarriedAng;

    /// <summary>World position of anchor A.</summary>
    public Vec3d WorldAnchorA => A.WorldPoint(QMath.Scale(AnchorA, A.SizeScale));

    /// <summary>World position of anchor B.</summary>
    public Vec3d WorldAnchorB => B is null ? AnchorB : B.WorldPoint(QMath.Scale(AnchorB, B.SizeScale));

    /// <summary>The rest length now: links and ropes between particles scale with the bodies' mean size.</summary>
    internal double ScaledRest => RestLength * (B is null ? A.SizeScale : 0.5 * (A.SizeScale + B.SizeScale));

    private static double Hardened(double yield, double breaks, double done, double allowed)
    {
        if (double.IsPositiveInfinity(yield))
        {
            return double.PositiveInfinity;
        }

        if (double.IsPositiveInfinity(breaks) || double.IsPositiveInfinity(allowed) || allowed <= 0 || breaks <= yield)
        {
            return yield;
        }

        double t = done >= allowed ? 1 : done / allowed;
        return yield + ((breaks - yield) * t);
    }
}
