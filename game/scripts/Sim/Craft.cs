using Koto.Math;
using static Koto.Math.KMath;

namespace BeforeTheSky.Sim;

/// <summary>A craft's measures. The physics is the same for every vehicle; only these differ.</summary>
public sealed class CraftSpec
{
    /// <summary>The vehicle's key: buggy, hauler, skimmer, strider or glider.</summary>
    public string Kind = "buggy";

    /// <summary>Mass, kg.</summary>
    public double Mass = 1200;

    /// <summary>Moments of inertia about the body's x (pitch), y (yaw) and z (roll), kg m².</summary>
    public Vec3d Inertia = new(1900, 2400, 700);

    /// <summary>Chassis half-extents, metres.</summary>
    public Vec3d Half = new(1.0, 0.45, 2.0);

    /// <summary>Wheel mounts: x, y, z, and 1 for a front (steering) wheel.</summary>
    public double[][] Wheels =
    [
        [0.95, -0.25, 1.35, 1],
        [-0.95, -0.25, 1.35, 1],
        [0.95, -0.25, -1.35, 0],
        [-0.95, -0.25, -1.35, 0],
    ];

    /// <summary>Suspension length at no load, metres.</summary>
    public double Rest = 0.55;

    /// <summary>Wheel radius, metres.</summary>
    public double Radius = 0.42;

    /// <summary>Spring, N/m a wheel.</summary>
    public double K = 35000;

    /// <summary>Damper, N s/m a wheel.</summary>
    public double C = 4200;

    /// <summary>Tyre grip.</summary>
    public double Mu = 1.15;

    /// <summary>Rear grip under the handbrake.</summary>
    public double MuSlide = 0.55;

    /// <summary>m/s of slip for most of the sideways grip.</summary>
    public double Slip = 0.9;

    /// <summary>Tyre forces act this share of the way up toward the centre of mass.</summary>
    public double RollArm = 0.6;

    /// <summary>Engine power, W.</summary>
    public double Power = 110000;

    /// <summary>The most the engine pushes, N.</summary>
    public double Force = 9600;

    /// <summary>Brakes, N.</summary>
    public double Brake = 13000;

    /// <summary>The rear wheels' share of the drive.</summary>
    public double RearShare = 0.6;

    /// <summary>Top speed backwards, m/s.</summary>
    public double Reverse = 12;

    /// <summary>Drag, N per (m/s)².</summary>
    public double Cd = 1.6;

    /// <summary>Rolling resistance.</summary>
    public double Crr = 0.015;

    /// <summary>Steering lock, radians.</summary>
    public double Steer = 0.55;

    /// <summary>Steering lock at top speed, radians.</summary>
    public double SteerFast = 0.16;

    /// <summary>The most torque air control gives about the up axis, N m.</summary>
    public double AirYaw = 32000;

    /// <summary>The most torque air control gives about the side axis, N m.</summary>
    public double AirPitch = 24000;

    /// <summary>The spin rate the stick asks for in the air, rad/s.</summary>
    public double AirRate = 7.5;

    /// <summary>Power multiplier while boosting.</summary>
    public double BoostPower = 1.9;

    /// <summary>Force multiplier while boosting.</summary>
    public double BoostForce = 1.5;

    /// <summary>Thrusters push off water as off land.</summary>
    public bool Hover;

    /// <summary>Ram multiplier; 0 means the default, 1.</summary>
    public double Ram;

    /// <summary>Hop speed, m/s; 0 means the default, 8.6.</summary>
    public double Hop;

    /// <summary>Paddling multiplier afloat; 0 means the default, 1.</summary>
    public double Paddle;

    /// <summary>The vehicle keys, in the prototype's order.</summary>
    public static readonly string[] Keys = ["buggy", "hauler", "skimmer", "strider", "glider"];

    /// <summary>The spec for a vehicle key (the buggy for an unknown key).</summary>
    /// <param name="kind">buggy, hauler, skimmer, strider or glider.</param>
    public static CraftSpec Of(string? kind) => kind switch
    {
        "hauler" => new CraftSpec
        {
            Kind = "hauler",
            Mass = 2600,
            Inertia = new(5200, 6400, 2000),
            Half = new(1.25, 0.6, 2.5),
            Wheels = [[1.2, -0.3, 1.7, 1], [-1.2, -0.3, 1.7, 1], [1.2, -0.3, -1.7, 0], [-1.2, -0.3, -1.7, 0]],
            Rest = 0.6,
            Radius = 0.58,
            K = 80000,
            C = 10000,
            Mu = 1.25,
            Power = 158000,
            Force = 23000,
            Brake = 30000,
            Cd = 2.4,
            Steer = 0.48,
            SteerFast = 0.14,
            Ram = 1.35,
            Hop = 7.2,
            AirYaw = 60000,
            AirPitch = 46000,
        },
        "skimmer" => new CraftSpec
        {
            Kind = "skimmer",
            Mass = 760,
            Inertia = new(1000, 1300, 380),
            Half = new(0.8, 0.32, 1.9),
            Wheels = [[0.8, -0.2, 1.3, 1], [-0.8, -0.2, 1.3, 1], [0.8, -0.2, -1.3, 0], [-0.8, -0.2, -1.3, 0]],
            Rest = 0.75,
            Radius = 0.3,
            K = 21000,
            C = 2600,
            Mu = 0.95,
            MuSlide = 0.45,
            Slip = 1.7,
            Power = 118000,
            Force = 7600,
            Brake = 8500,
            Cd = 1.05,
            Steer = 0.5,
            SteerFast = 0.2,
            Hover = true,
            Ram = 0.7,
            Hop = 9,
            AirYaw = 20000,
            AirPitch = 16000,
        },
        "strider" => new CraftSpec
        {
            Kind = "strider",
            Mass = 1500,
            Inertia = new(2600, 3100, 1100),
            Half = new(1.05, 0.5, 2.1),
            Wheels = [[1.3, -0.35, 1.45, 1], [-1.3, -0.35, 1.45, 1], [1.3, -0.35, -1.45, 0], [-1.3, -0.35, -1.45, 0]],
            Rest = 0.95,
            Radius = 0.82,
            K = 30000,
            C = 3300,
            Mu = 1.2,
            Power = 145000,
            Force = 12500,
            Brake = 16000,
            Cd = 1.8,
            Steer = 0.5,
            Paddle = 2.2,
            Hop = 10,
            AirYaw = 40000,
            AirPitch = 32000,
        },
        "glider" => new CraftSpec
        {
            Kind = "glider",
            Mass = 950,
            Inertia = new(1500, 1900, 600),
            Power = 98000,
            Force = 7800,
            Ram = 0.85,
            Hop = 9.2,
            AirYaw = 26000,
            AirPitch = 22000,
        },
        _ => new CraftSpec(),
    };
}

/// <summary>One wheel's state.</summary>
public sealed class Wheel
{
    /// <summary>Spring compression, metres.</summary>
    public double Comp;

    /// <summary>Touching the ground.</summary>
    public bool Contact;

    /// <summary>Spin, radians (for the view).</summary>
    public double Spin;

    /// <summary>Where static friction holds the tyre, or null.</summary>
    public Vec3d? Anchor;

    /// <summary>Spring load, N.</summary>
    public double Load;

    /// <summary>Sideways slip speed, m/s.</summary>
    public double Slip;

    /// <summary>A copy.</summary>
    public Wheel Clone() => (Wheel)MemberwiseClone();
}

/// <summary>What the driver asks of the craft this step.</summary>
public sealed class CraftInput
{
    /// <summary>-1 to 1.</summary>
    public double Throttle;

    /// <summary>-1 to 1; positive steers right.</summary>
    public double Steer;

    /// <summary>-1 to 1, in the air.</summary>
    public double Pitch;

    /// <summary>The handbrake is held.</summary>
    public bool Handbrake;

    /// <summary>The boost button is held (a boost itself is started by the mission).</summary>
    public bool Boost;
}

/// <summary>
/// The craft: a rigid body on four sprung wheels driven over the land. Port of the prototype's
/// <c>src/sim/craft.js</c>, operation for operation, so it moves exactly as the prototype moves.
/// </summary>
public sealed class Craft
{
    /// <summary>The craft's measures.</summary>
    public CraftSpec Spec = new();

    /// <summary>Position of the centre of mass, metres.</summary>
    public Vec3d P;

    /// <summary>Velocity, m/s.</summary>
    public Vec3d V;

    /// <summary>Orientation.</summary>
    public Quatd Q = Quatd.Identity;

    /// <summary>Angular velocity, world frame, rad/s.</summary>
    public Vec3d W;

    /// <summary>The front wheels' steer angle, radians.</summary>
    public double SteerAngle;

    /// <summary>The wheels.</summary>
    public Wheel[] Wheels = [];

    /// <summary>Seconds of boost left.</summary>
    public double Boost;

    /// <summary>Seconds since any wheel touched.</summary>
    public double Air;

    /// <summary>The impact speed of the last landing, cleared by the reader.</summary>
    public double Landed;

    /// <summary>Afloat.</summary>
    public bool InWater;

    /// <summary>On its roof or side.</summary>
    public bool Flipped;

    /// <summary>Seconds of glide left (the glider's wings).</summary>
    public double Glide;

    /// <summary>A glide has been used on this jump.</summary>
    public bool Glided;

    /// <summary>Gravity, m/s².</summary>
    public const double G = 9.81;

    /// <summary>Gravity where the craft is now, m/s² (<see cref="G"/> unless a field sets it before each step).</summary>
    public double Gravity = G;

    /// <summary>A craft at rest.</summary>
    /// <param name="spec">Its measures.</param>
    /// <param name="pos">Where.</param>
    /// <param name="yaw">Facing, radians (0 faces +z).</param>
    public static Craft Make(CraftSpec spec, Vec3d pos, double yaw)
    {
        var c = new Craft { Spec = spec, P = pos, Q = Quatd.Yaw(yaw), Wheels = new Wheel[spec.Wheels.Length] };
        for (int i = 0; i < c.Wheels.Length; i++)
        {
            c.Wheels[i] = new Wheel();
        }

        return c;
    }

    private static double Or(double v, double d) => v != 0 && !double.IsNaN(v) ? v : d;

    /// <summary>A deep copy (its measures shared): a client keeps one for each tick it predicts, to replay from.</summary>
    public Craft Clone()
    {
        var c = (Craft)MemberwiseClone();
        c.Wheels = new Wheel[Wheels.Length];
        for (int i = 0; i < Wheels.Length; i++)
        {
            c.Wheels[i] = Wheels[i].Clone();
        }

        return c;
    }

    /// <summary>The craft's ram multiplier.</summary>
    public double RamFactor => Or(Spec.Ram, 1);

    /// <summary>The world velocity of a point of the body.</summary>
    /// <param name="r">The point, relative to the centre of mass.</param>
    public Vec3d PointVel(Vec3d r) => V + Vec3d.Cross(W, r);

    /// <summary>Where the ray from o along d meets the surface, as a distance, or null within max.</summary>
    /// <param name="land">The land.</param>
    /// <param name="o">The ray's origin.</param>
    /// <param name="d">The ray's direction.</param>
    /// <param name="max">The longest distance.</param>
    /// <param name="hover">Water is a surface too.</param>
    public static double? RayLand(IGround land, Vec3d o, Vec3d d, double max, bool hover)
    {
        if (F(0) < 0)
        {
            return 0;
        }

        if (F(max) > 0)
        {
            return null;
        }

        double a = 0;
        double b = max;
        for (int i = 0; i < 18; i++)
        {
            double m = (a + b) / 2;
            if (F(m) > 0)
            {
                a = m;
            }
            else
            {
                b = m;
            }
        }

        return (a + b) / 2;

        double F(double t)
        {
            double x = o.X + (d.X * t);
            double z = o.Z + (d.Z * t);
            double h = land.H(x, z);
            if (hover)
            {
                h = Max(h, land.Water);
            }

            return o.Y + (d.Y * t) - h;
        }
    }

    /// <summary>Advance the craft one step. Returns how many wheels touch.</summary>
    /// <param name="land">The land.</param>
    /// <param name="input">The driver's input.</param>
    /// <param name="dt">The step, seconds.</param>
    public int Step(IGround land, CraftInput input, double dt)
    {
        CraftSpec s = Spec;
        Vec3d up = Q.Rotate(Vec3d.Up);
        Vec3d fwd = Q.Rotate(Vec3d.Forward);
        Vec3d F = new(0, -Gravity * s.Mass, 0);
        Vec3d T = Vec3d.Zero;
        double speed = Vec3d.Dot(V, fwd);
        double thr = Clamp(input.Throttle, -1, 1);
        double lockAng = s.Steer + ((s.SteerFast - s.Steer) * Clamp(Abs(speed) / 40, 0, 1));
        double want = -Clamp(input.Steer, -1, 1) * lockAng;
        SteerAngle += Clamp(want - SteerAngle, -3 * dt, 3 * dt);
        if (input.Boost && Boost <= 0)
        {
            Boost = 0;
        }

        bool boosting = Boost > 0;
        if (boosting)
        {
            Boost = Max(0, Boost - dt);
        }

        double drive = 0;
        double brake = 0;
        if (thr > 0)
        {
            if (speed < -0.5)
            {
                brake = s.Brake * thr;
            }
            else
            {
                drive = Min(s.Force * (boosting ? s.BoostForce : 1), s.Power * (boosting ? s.BoostPower : 1) / Max(Abs(speed), 1)) * thr;
            }
        }
        else if (thr < 0)
        {
            if (speed > 0.5)
            {
                brake = s.Brake * -thr;
            }
            else if (speed > -s.Reverse)
            {
                drive = -s.Force * 0.6 * -thr;
            }
        }

        if (thr == 0 && !input.Handbrake)
        {
            brake = Abs(speed) < 3 ? s.Brake : s.Brake * 0.1;
        }

        bool held = thr == 0 || input.Handbrake;
        int touching = 0;

        for (int i = 0; i < s.Wheels.Length; i++)
        {
            double[] wd = s.Wheels[i];
            Wheel wh = Wheels[i];
            Vec3d r = Q.Rotate(new Vec3d(wd[0], wd[1], wd[2]));
            Vec3d mount = P + r;
            Vec3d down = up * -1;
            double max = s.Rest + s.Radius;
            double? hit = RayLand(land, mount, down, max, s.Hover);
            if (hit is null)
            {
                wh.Contact = false;
                wh.Comp = 0;
                wh.Anchor = null;
                wh.Load = 0;
                wh.Spin *= 0.995;
                continue;
            }

            double t = hit.Value;
            touching++;
            wh.Contact = true;
            double comp = max - t;
            Vec3d cp = mount + (down * t);
            Vec3d rc = cp - P;
            Vec3d vp = PointVel(rc);
            double compRate = -Vec3d.Dot(vp, up);
            double load = Max(0, (s.K * comp) + (s.C * compRate));
            wh.Comp = comp;
            wh.Load = load;
            Push(ref F, ref T, up * load, rc);

            Vec3d n = s.Hover && land.H(cp.X, cp.Z) < land.Water ? Vec3d.Up : land.Normal(cp.X, cp.Z);
            double st = wd[3] != 0 ? SteerAngle : 0;
            Vec3d head = Q.Rotate(new Vec3d(Sin(st), 0, Cos(st)));
            Vec3d tf = head - (n * Vec3d.Dot(head, n));
            tf = tf.Normalized;
            Vec3d ts = Vec3d.Cross(n, tf);
            double vLong = Vec3d.Dot(vp, tf);
            double vLat = Vec3d.Dot(vp, ts);
            wh.Spin += vLong / s.Radius * dt;
            bool rear = wd[3] == 0;
            double mu = rear && input.Handbrake ? s.MuSlide : s.Mu;
            double cap = mu * load;
            double fl;
            double fs;
            bool still = Hypot(vLong, vLat) < 0.6;
            if (held && still && !(rear && input.Handbrake && Abs(speed) > 2))
            {
                wh.Anchor ??= cp;
                Vec3d d = cp - wh.Anchor.Value;
                const double kA = 40000;
                const double cA = 6000;
                fl = (-kA * Vec3d.Dot(d, tf)) - (cA * vLong);
                fs = (-kA * Vec3d.Dot(d, ts)) - (cA * vLat);
                double m = Hypot(fl, fs);
                if (m > cap)
                {
                    fl *= cap / m;
                    fs *= cap / m;
                    wh.Anchor = cp;
                }
            }
            else
            {
                wh.Anchor = null;
                fs = -cap * Tanh(vLat / s.Slip);
                double share = rear ? s.RearShare / 2 : (1 - s.RearShare) / 2;
                fl = drive * share;
                if (brake != 0)
                {
                    fl -= Sign(vLong) * Min(brake / 4, cap) * Tanh(Abs(vLong) / 0.5);
                }

                if (rear && input.Handbrake)
                {
                    fl -= Sign(vLong) * Min(s.Brake / 4, cap * 0.6) * Tanh(Abs(vLong) / 0.5);
                }

                fl -= s.Crr * load * Tanh(vLong / 0.5);
                double m = Hypot(fl, fs);
                if (m > cap)
                {
                    fl *= cap / m;
                    fs *= cap / m;
                }
            }

            wh.Slip = Abs(vLat);
            Vec3d ra = rc + (up * (-Vec3d.Dot(rc, up) * s.RollArm));
            Push(ref F, ref T, (tf * fl) + (ts * fs), ra);
        }

        // the chassis's corners: pushed out of the land, with a scraping friction
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sy = -1; sy <= 1; sy += 2)
            {
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vec3d rc = Q.Rotate(new Vec3d(sx * s.Half.X, sy * s.Half.Y, sz * s.Half.Z));
                    Vec3d pt = P + rc;
                    double gh = land.H(pt.X, pt.Z);
                    double pen = gh - pt.Y;
                    if (pen <= 0)
                    {
                        continue;
                    }

                    Vec3d n = land.Normal(pt.X, pt.Z);
                    Vec3d vp = PointVel(rc);
                    double vn = Vec3d.Dot(vp, n);
                    double fn = Max(0, (220000 * pen) - (9000 * vn));
                    Vec3d vt = vp - (n * vn);
                    double vtl = vt.Length;
                    Vec3d ft = vtl > 1e-6 ? vt * (-0.6 * fn * Tanh(vtl / 0.5) / vtl) : Vec3d.Zero;
                    Push(ref F, ref T, (n * fn) + ft, rc);
                }
            }
        }

        // air and water
        double sp = V.Length;
        F = F.AddScaled(V, -s.Cd * sp);
        double depth = land.Water + (s.Hover ? -0.4 : 0.3) - P.Y;
        InWater = depth > 0;
        if (depth > 0)
        {
            F = F with { Y = F.Y + (Min(depth / 0.5, 2.5) * s.Mass * Gravity) };
            F = F.AddScaled(V, -1800);
            T = T.AddScaled(W, -2500);
            Vec3d flat = new Vec3d(fwd.X, 0, fwd.Z).Normalized;
            F = F.AddScaled(flat, thr * s.Mass * 3.2 * Or(s.Paddle, 1) * (boosting ? 1.6 : 1));
            double sg = Sign(speed != 0 && !double.IsNaN(speed) ? speed : 1);
            T = T with { Y = T.Y + (-Clamp(input.Steer, -1, 1) * 5200 * sg * Min(1, (Abs(speed) / 3) + 0.3)) };
            T = T.AddScaled(Vec3d.Cross(up, Vec3d.Up), 9000);
        }

        if (touching == 0)
        {
            T = T.AddScaled(W, -300);
        }

        // air control: a reaction wheel drives the spin toward the rate the stick asks for
        if (touching == 0 && !InWater && Air > 0.1)
        {
            Vec3d right = Q.Rotate(Vec3d.Right);
            Vec3d wb0 = Q.InverseRotate(W);
            double wantYaw = -Clamp(input.Steer, -1, 1) * s.AirRate;
            double wantPitch = Clamp(input.Pitch, -1, 1) * s.AirRate;
            double ty = Clamp((wantYaw - wb0.Y) * s.Inertia.Y * 6, -s.AirYaw, s.AirYaw);
            double tp = input.Pitch != 0
                ? Clamp((wantPitch - wb0.X) * s.Inertia.X * 6, -s.AirPitch, s.AirPitch)
                : 0;
            T = T.AddScaled(up, input.Steer != 0 ? ty : 0);
            T = T.AddScaled(right, tp);
        }

        // integrate: velocity first, position by the mean velocity, rotation by the new angular velocity
        Vec3d v0 = V;
        V = V.AddScaled(F, dt / s.Mass);
        P += (v0 + V) * (0.5 * dt);
        Vec3d Tb = Q.InverseRotate(T);
        Vec3d wb = Q.InverseRotate(W);
        Vec3d I = s.Inertia;
        Vec3d Iw = new(I.X * wb.X, I.Y * wb.Y, I.Z * wb.Z);
        Vec3d gyro = Vec3d.Cross(wb, Iw);
        Vec3d dw = new((Tb.X - gyro.X) / I.X, (Tb.Y - gyro.Y) / I.Y, (Tb.Z - gyro.Z) / I.Z);
        W = Q.Rotate(wb + (dw * dt));
        Q = Q.Step(W, dt);

        if (touching != 0)
        {
            if (Air > 0.35)
            {
                Landed = Max(Landed, -v0.Y);
            }

            Air = 0;
        }
        else if (!InWater)
        {
            Air += dt;
        }
        else
        {
            Air = 0;
        }

        Flipped = up.Y < 0.2;
        return touching;
    }

    private static void Push(ref Vec3d F, ref Vec3d T, Vec3d f, Vec3d r)
    {
        F = F.AddScaled(f, 1);
        T = T.AddScaled(Vec3d.Cross(r, f), 1);
    }

    /// <summary>Put a flipped craft back on its wheels, a little above the land, facing the way it faced.</summary>
    /// <param name="land">The land.</param>
    public void Right(IGround land)
    {
        Vec3d f = Q.Rotate(Vec3d.Forward);
        double yaw = Atan2(f.X, f.Z);
        Q = Quatd.Yaw(yaw);
        W = Vec3d.Zero;
        V *= 0.2;
        P = P with { Y = land.H(P.X, P.Z) + 1.6 };
    }

    /// <summary>Kinetic, potential and spring energy, joules (for the bars).</summary>
    public double Energy()
    {
        CraftSpec s = Spec;
        Vec3d wb = Q.InverseRotate(W);
        Vec3d I = s.Inertia;
        double ke = (0.5 * s.Mass * Vec3d.Dot(V, V)) +
            (0.5 * ((I.X * (wb.X * wb.X)) + (I.Y * (wb.Y * wb.Y)) + (I.Z * (wb.Z * wb.Z))));
        double pe = s.Mass * G * P.Y;
        double se = 0;
        foreach (Wheel w in Wheels)
        {
            se += 0.5 * s.K * w.Comp * w.Comp;
        }

        return ke + pe + se;
    }

    /// <summary>The heading, radians (0 faces +z).</summary>
    public double YawOf()
    {
        Vec3d f = Q.Rotate(Vec3d.Forward);
        return Atan2(f.X, f.Z);
    }
}
