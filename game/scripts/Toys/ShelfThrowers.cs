using Koto.Math;
using Koto.Physics;
using static BeforeTheSky.Toys.Bench;

namespace BeforeTheSky.Toys;

/// <summary>Things that throw, fire, fling, punch and catch. They throw ahead (+z); the action button lets go.</summary>
public static class ShelfThrowers
{
    private static readonly Vec3d X = Vec3d.Right, Y = Vec3d.Up, Z = Vec3d.Forward;

    /// <summary>A flat base with a seat at the back; everything stands on it.</summary>
    private static (int Base, int Seat) Stand(Bench b, double wide, double deep, double mass, double seatZ)
    {
        int floor = b.Set(b.Box(Stuff.Wood, V(0, 0.08, 0), V(wide, 0.16, deep)), p => p with { Mass = mass, Paint = "#8f6b43", AirCatch = 0 });
        int seat = b.Seat(V(0, 0.33, seatZ));
        b.Weld(floor, seat);
        return (floor, seat);
    }

    private static Blueprint Treb(string name, string blurb, string tip, double lead, double[] holds, double late = 30)
    {
        var b = new Bench(name, "Throw", blurb, tip);
        (int floor, int seat) = Stand(b, 1.6, 4.4, 500, -1.9);
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            int legA = b.Bar(Stuff.Wood, V(x * 0.55, 0.1, -0.9), V(x * 0.4, 3.1, 0), 0.14);
            int legB = b.Bar(Stuff.Wood, V(x * 0.55, 0.1, 0.9), V(x * 0.4, 3.1, 0), 0.14);
            b.Weld(floor, legA, legB);
        }

        var pivot = V(0, 3, 0);
        Vec3d along = V(0, 0.66, 0.75) * (1 / 0.999);
        int arm = b.Set(b.Bar(Stuff.Wood, pivot - (along * 3.3), pivot + (along * 0.95), 0.14), static p => p with { Mass = 26, AirCatch = 0, Paint = "#d9c79a" });
        int weight = b.Set(b.Box(Stuff.Lead, pivot + (along * 1), V(0.5, 0.5, 0.5)), p => p with { Mass = lead, Holds = holds, Paint = "#5f6675", Tag = "weight" });
        b.Weld(arm, weight);
        b.Hinge(floor, arm, pivot, X);
        Vec3d tip2 = pivot - (along * 3.3);
        var stone = V(0, 0.42, 0.1);
        int ball = b.Set(b.Ball(Stuff.Stone, stone, 0.24), static p => p with { Mass = 12, AirCatch = 0.3, Tag = "shot", Paint = "#e8e2d2", Clear = 2 });
        int sling = b.Rope(arm, ball, tip2, stone);
        int latch = b.Rope(floor, arm, V(0, 0.16, tip2.Z), tip2);
        b.Wire(seat, Out.Act, latch, In.Release);
        if (holds[1] > 0)
        {
            b.Wire(seat, Out.Act, weight, In.Strain, 1);
        }

        int level = b.Set(b.Gadget(Role.Level, pivot + (along * 0.4), 0.1), p => p with { Turn = QMath.Mul(b.Print.Parts[arm].Turn, Turn(X, -late)) });
        b.Weld(arm, level);
        int when = b.Relay(V(0.3, 0.24, -1.5), Logic.AtLeast, 0.95);
        b.Weld(floor, when);
        b.Wire(level, Out.Pitch, when, In.Input);
        b.Wire(when, Out.Main, sling, In.Release);
        return b.Done();
    }

    /// <summary>Lead down, stone up.</summary>
    public static Blueprint Trebuchet(double late = 36) => Treb("Trebuchet", "A heavy lead box falls, a long arm whips round, and the sling lets go at the top.", "Action to let it fly.", 420, Holds(), late);

    /// <summary>Lead that is only heavy when it matters.</summary>
    public static Blueprint Cheater(double late = 36) => Treb("Cheater's trebuchet", "The lead weighs next to nothing, until you want it to weigh as much as a truck.", "Action to let it fly. Then find the stone.", 60, Holds(mass: 105), late);

    private static int Barrel(Bench b, int floor, Vec3d from, Vec3d aim, double length, double bore, Stuff stuff, string paint)
    {
        Quatd q = PointZ(aim);
        int first = -1;
        double t = 0.07;
        foreach ((double x, double y, double w, double h) in (ReadOnlySpan<(double, double, double, double)>)[(1, 0, t, 1), (-1, 0, t, 1), (0, 1, 1, t), (0, -1, 1, t)])
        {
            Vec3d at = from + (aim * (length / 2)) + q.Rotate(V(x * ((bore / 2) + (t / 2)), y * ((bore / 2) + (t / 2)), 0));
            int wall = b.Set(b.Box(stuff, at, V(w == t ? t : bore + (2 * t), h == t ? t : bore + (2 * t), length), q), p => p with { Mass = 18, Paint = paint, AirCatch = 0, Clear = 1 });
            b.Weld(floor, wall);
            first = first < 0 ? wall : first;
        }

        int back = b.Set(b.Box(stuff, from - (aim * (t / 2)), V(bore + (2 * t), bore + (2 * t), t), q), p => p with { Mass = 18, Paint = paint, AirCatch = 0, Clear = 1 });
        b.Weld(floor, back);
        return first;
    }

    /// <summary>A squeezed felt block behind a ball in a tube.</summary>
    public static Blueprint PopCannon()
    {
        var b = new Bench("Pop cannon", "Throw", "A tube with a crushed block of felt behind a ball. Let the felt go and there is suddenly no room for the ball.", "Action fires. Let go to squeeze the felt again and drop another ball in the end.");
        (int floor, int seat) = Stand(b, 1.3, 2.6, 260, -1);
        Vec3d aim = Turn(X, -38).Rotate(Z), from = V(0, 0.7, -0.35);
        Barrel(b, floor, from, aim, 2, 0.56, Stuff.Steel, "#c9553d");
        int prop = b.Set(b.Box(Stuff.Wood, V(0, 0.42, -0.3), V(0.5, 0.6, 0.5)), static p => p with { Mass = 20 });
        b.Weld(floor, prop);
        int wad = b.Set(b.Box(Stuff.Felt, from + (aim * 0.22), V(0.44, 0.44, 0.44), PointZ(aim)), static p => p with { Mass = 3, Holds = Holds(space: 125), Strain = -0.7, Paint = "#f0b23e", Clear = 2, Tag = "wad" });
        int back = b.Print.Parts.FindIndex(static p => p.Paint == "#c9553d");
        b.Add(new JoinSpec { Tie = Tie.Weld, A = back, B = wad, At = from });
        b.Set(b.Ball(Stuff.Rubber, from + (aim * 0.62), 0.25), static p => p with { Mass = 4, AirCatch = 0.2, Clear = 3, Tag = "shot", Paint = "#4aa3df" });
        b.Wire(seat, Out.Act, wad, In.Strain, 1.7);
        return b.Done();
    }

    /// <summary>Copper pushing copper.</summary>
    public static Blueprint ChargeGun()
    {
        var b = new Bench("Spark cannon", "Throw", "A copper plug and a copper ball that share a charge, and cannot stand each other.", "Action fires. The longer the tube, the longer the argument.");
        (int floor, int seat) = Stand(b, 1.2, 2.8, 420, -1.1);
        Vec3d aim = Turn(X, -30).Rotate(Z), from = V(0, 0.8, -0.4);
        Barrel(b, floor, from, aim, 2.4, 0.4, Stuff.Glass, "#a8dadc");
        int plug = b.Set(b.Box(Stuff.Copper, from + (aim * 0.12), V(0.34, 0.34, 0.2), PointZ(aim)), static p => p with { Mass = 30, Holds = Holds(charge: 170), Clear = 1 });
        b.Weld(floor, plug);
        int ball = b.Set(b.Ball(Stuff.Copper, from + (aim * 0.42), 0.17), static p => p with { Mass = 3, Holds = Holds(charge: 170), AirCatch = 0.15, Clear = 3, Tag = "shot", Paint = "#f2a65a" });
        b.Wire(seat, Out.Act, plug, In.Strain, 1);
        b.Wire(seat, Out.Act, ball, In.Strain, 1);
        return b.Done();
    }

    /// <summary>Two wheels and a hopper.</summary>
    public static Blueprint Pitcher()
    {
        var b = new Bench("Ball bully", "Throw", "Two fast wheels with a gap a little too small for a ball, and a chute that never runs out.", "It serves by itself. Sit in it to aim, and hold the action button for faster.");
        (int floor, int seat) = Stand(b, 1.4, 2.2, 300, -0.85);
        int table = b.Set(b.Box(Stuff.Steel, V(0, 0.9, 0.1), V(0.5, 1.4, 0.5)), static p => p with { Mass = 30 });
        b.Weld(floor, table);
        Vec3d aim = Turn(X, -18).Rotate(Z), mouth = V(0, 1.95, 0.35);
        Quatd q = PointZ(aim);
        foreach (double s in (ReadOnlySpan<double>)[-1, 1])
        {
            Vec3d at = mouth + (q.Rotate(Y) * (s * 0.4));
            int wheel = b.Set(b.Wheel(Stuff.Rubber, at, 0.32, 0.22), static p => p with { Mass = 14, AirCatch = 0, Paint = "#3b3f4a" });

            // the wheels turn against each other, so both rims go forward in the gap
            int spin = b.Motor(table, wheel, at, X, s * -38, 260);
            b.Wire(seat, Out.Act, spin, In.Speed, s * -40);
        }

        // a trough that rolls each ball down into the gap
        Vec3d back = mouth - (Z * 0.95) + (Y * 0.12);
        int trough = b.Set(b.Bar(Stuff.Wood, back + V(0, -0.02, 0), mouth + V(0, -0.14, -0.22), 0.34, 0.04), static p => p with { Mass = 4, AirCatch = 0 });
        int left = b.Set(b.Bar(Stuff.Wood, back + V(0.17, 0.1, 0), mouth + V(0.17, -0.02, -0.22), 0.04, 0.2), static p => p with { Mass = 2, AirCatch = 0 });
        int right = b.Set(b.Bar(Stuff.Wood, back + V(-0.17, 0.1, 0), mouth + V(-0.17, -0.02, -0.22), 0.04, 0.2), static p => p with { Mass = 2, AirCatch = 0 });
        b.Weld(table, trough, left, right);
        int chute = b.Add(new PartSpec
        {
            Shape = Shape.Box(new Vec3d(0.2, 0.16, 0.2)),
            Stuff = Stuff.Wood,
            Mass = 4,
            At = back + V(0, 0.55, 0.12),
            Role = Role.Chute,
            AirCatch = 0,
            Paint = "#e8b04a",
            Load = new PartSpec { Shape = Shape.Sphere(0.11), Stuff = Stuff.Rubber, Mass = 0.5, At = V(0, -0.3, 0), Paint = "#d8e04a", AirCatch = 0.4, Tag = "ball" },
        });
        int drum = b.Drum(back + V(0.35, 0.3, 0), 1, Beat.Tap);
        b.Weld(table, chute, drum);
        b.Wire(drum, Out.Main, chute, In.Input);
        return b.Done();
    }

    /// <summary>A bent arm and four springs.</summary>
    public static Blueprint Catapult()
    {
        var b = new Bench("Spoon", "Throw", "A big spoon, two springs and a stop. It winds itself back down.", "Action lets go; let go of the button and it winds down for another spoonful. Put anything in the spoon.");
        (int floor, int seat) = Stand(b, 1.5, 3.4, 420, -1.5);
        var pin = V(0, 0.35, 0.3);
        int arm = b.Set(b.Bar(Stuff.Wood, pin, V(0, 0.45, -1.1), 0.16, 0.08), static p => p with { Mass = 10, AirCatch = 0.1, Paint = "#d9c79a" });
        int bowl = b.Set(b.Box(Stuff.Wood, V(0, 0.52, -1.1), V(0.6, 0.05, 0.6)), static p => p with { Mass = 3, AirCatch = 0.1, Paint = "#d9c79a" });
        b.Weld(arm, bowl);
        foreach ((double x, double z, double w, double d) in (ReadOnlySpan<(double, double, double, double)>)[(0.3, 0, 0.04, 0.6), (-0.3, 0, 0.04, 0.6), (0, 0.3, 0.6, 0.04), (0, -0.3, 0.6, 0.04)])
        {
            int rim = b.Set(b.Box(Stuff.Wood, V(x, 0.62, -1.1 + z), V(w, 0.2, d)), static p => p with { Mass = 1, AirCatch = 0.1, Paint = "#d9c79a" });
            b.Weld(arm, rim);
        }

        // about +x the arm would go down behind, so up and over is the other way
        b.Hinge(floor, arm, pin, X, -5, 52);
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            int post = b.Set(b.Box(Stuff.Wood, V(x * 0.6, 0.75, 1.1), V(0.14, 1.2, 0.14)), static p => p with { Mass = 12 });
            b.Weld(floor, post);
            b.Spring(post, arm, V(x * 0.6, 1.3, 1.1), V(0, 0.42, -0.6), 5200, 20, 0.5);
        }

        int winch = b.Add(new JoinSpec { Tie = Tie.Winch, A = floor, B = arm, At = V(0, 0.16, -1), To = V(0, 0.44, -1), Length = 0.3, Speed = -1.4, Force = 14000, Min = 0.3, Max = 3 });
        b.Wire(seat, Out.Act, winch, In.Speed, 60);
        b.Set(b.Ball(Stuff.Stone, V(0, 0.75, -1.1), 0.18), static p => p with { Mass = 6, Clear = 3, AirCatch = 0.2, Tag = "shot", Paint = "#e8e2d2" });
        return b.Done();
    }

    /// <summary>A glove on a piston.</summary>
    public static Blueprint Puncher()
    {
        var b = new Bench("Boxing glove", "Throw", "A glove on a piston. The glove swells as it lands.", "Action punches. Stand something in front of it first.");
        (int floor, int seat) = Stand(b, 1.4, 2.4, 900, -0.9);
        int body = b.Set(b.Box(Stuff.Steel, V(0, 0.85, -0.1), V(0.6, 0.7, 1)), static p => p with { Mass = 120, Paint = "#4a86c5" });
        b.Weld(floor, body);
        int rod = b.Set(b.Box(Stuff.Steel, V(0, 0.9, 0.55), V(0.14, 0.14, 1)), static p => p with { Mass = 8, AirCatch = 0 });
        int glove = b.Set(b.Ball(Stuff.Rubber, V(0, 0.9, 1.15), 0.3), static p => p with { Mass = 14, Holds = Holds(space: 60), Paint = "#d8323c", Tag = "glove", AirCatch = 0 });
        b.Weld(rod, glove);
        int push = b.Piston(body, rod, V(0, 0.9, 0.4), Z, 26000, 16, 0, 1.6);
        b.Wire(seat, Out.Act, push, In.Target, 1.6);
        b.Wire(seat, Out.Act, glove, In.Strain, 1);
        return b.Done();
    }

    /// <summary>A bucket on a burst.</summary>
    public static Blueprint Mortar()
    {
        var b = new Bench("Critter cannon", "Throw", "A popper under a bucket under a critter. The critter has a small sail and forgives you.", "Action. That is the whole manual.");
        (int floor, int seat) = Stand(b, 1.4, 2.6, 700, -1);
        Vec3d aim = Turn(X, -55).Rotate(Z), from = V(0, 0.4, 0);
        Barrel(b, floor, from, aim, 1.5, 0.62, Stuff.Steel, "#6d4aa8");
        int pop = b.Set(b.Gadget(Role.Popper, from + (aim * 0.14), 0.24), static p => p with { Paint = "#e2574c", Clear = 1 });
        b.Weld(floor, pop);
        b.Wire(seat, Out.Act, pop, In.Input);
        int critter = b.Critter(from + (aim * 0.62), "shot");
        int sail = b.Set(b.Box(Stuff.Cloth, from + (aim * 1.05), V(0.5, 0.03, 0.5), QMathTurn(aim)), static p => p with { Mass = 0.4, Holds = Holds(space: 90), Strain = -0.2, Clear = 3, Paint = "#f0b23e" });
        foreach ((double x, double z) in (ReadOnlySpan<(double, double)>)[(1, 1), (1, -1), (-1, 1), (-1, -1)])
        {
            b.Rope(critter, sail, from + (aim * 0.78), from + (aim * 1.05) + QMathTurn(aim).Rotate(V(x * 0.25, 0, z * 0.25)), 0.75);
        }

        // it opens a second and a half later
        int late = b.Relay(V(0.4, 0.3, 0.8), Logic.Later, 1.3);
        int stay = b.Relay(V(0.4, 0.5, 0.8), Logic.Latch);
        b.Weld(floor, late, stay);
        b.Wire(seat, Out.Act, stay, In.Input);
        b.Wire(stay, Out.Main, late, In.Input);
        b.Wire(late, Out.Main, sail, In.Strain, 1.2);
        return b.Done();
    }

    private static Quatd QMathTurn(Vec3d aim)
    {
        // a board whose flat side faces along the aim
        Vec3d c = Vec3d.Cross(Y, aim);
        return QMath.Normalize(new Quatd(c.X, c.Y, c.Z, 1 + Vec3d.Dot(Y, aim)));
    }

    /// <summary>A plank, a stone and a passenger.</summary>
    public static Blueprint Seesaw()
    {
        var b = new Bench("Seesaw of regret", "Throw", "A critter on one end, a stone hung over the other.", "Action drops the stone. The stone gets heavier on the way down.");
        (int floor, int seat) = Stand(b, 1.4, 4, 500, -1.8);
        int prop = b.Set(b.Wheel(Stuff.Wood, V(0, 0.36, 0), 0.2, 0.9), static p => p with { Mass = 30 });
        b.Weld(floor, prop);
        int plank = b.Set(b.Box(Stuff.Wood, V(0, 0.6, 0), V(0.6, 0.08, 3.4), Turn(X, 9)), static p => p with { Mass = 14, Clear = 4, Paint = "#d9c79a", AirCatch = 0.1 });
        b.Hinge(prop, plank, V(0, 0.58, 0), X, -22, 14);

        // it throws from the front end, so the stone is at the back
        b.Critter(V(0, 0.62, 1.4), "shot");
        foreach ((double x, double z, double w, double d) in (ReadOnlySpan<(double, double, double, double)>)[(0.26, 1.4, 0.04, 0.52), (-0.26, 1.4, 0.04, 0.52), (0, 1.66, 0.52, 0.04), (0, 1.14, 0.52, 0.04)])
        {
            Quatd tilt = Turn(X, 9);
            int rim = b.Set(b.Box(Stuff.Wood, V(0, 0.6, 0) + tilt.Rotate(V(x, 0.14, z)), V(w, 0.2, d), tilt), static p => p with { Mass = 0.5, Clear = 4, Paint = "#d9c79a", AirCatch = 0 });
            b.Weld(plank, rim);
        }

        int post = b.Set(b.Box(Stuff.Wood, V(0.62, 1.9, -1.35), V(0.12, 3.6, 0.12)), static p => p with { Mass = 20 });
        int beam = b.Set(b.Box(Stuff.Wood, V(0.25, 3.65, -1.35), V(0.86, 0.12, 0.12)), static p => p with { Mass = 8 });
        b.Weld(floor, post, beam);
        int stone = b.Set(b.Ball(Stuff.Stone, V(0, 3.2, -1.35), 0.27), static p => p with { Mass = 25, Holds = Holds(mass: 95), Clear = 3, Tag = "stone", AirCatch = 0 });
        int rope = b.Rope(beam, stone, V(0, 3.6, -1.35), V(0, 3.45, -1.35));
        b.Wire(seat, Out.Act, rope, In.Release);
        b.Wire(seat, Out.Act, stone, In.Strain, 1);
        return b.Done();
    }

    /// <summary>It looks round, and what it sees it throws a ball at.</summary>
    public static Blueprint Sentry()
    {
        var b = new Bench("Grumpy sentry", "Throw", "An eye, a head that sweeps, and a tube that spits a ball whenever the eye sees something.", "Walk something past it. It has opinions.");
        int floor = b.Set(b.Box(Stuff.Wood, V(0, 0.1, 0), V(1.2, 0.2, 1.2)), static p => p with { Mass = 260, Paint = "#8f6b43" });
        int post = b.Set(b.Box(Stuff.Steel, V(0, 0.6, 0), V(0.3, 0.8, 0.3)), static p => p with { Mass = 40 });
        b.Weld(floor, post);
        int head = b.Set(b.Box(Stuff.Steel, V(0, 1.25, 0), V(0.5, 0.4, 0.7)), static p => p with { Mass = 30, Paint = "#c9553d", AirCatch = 0 });
        int neck = b.Servo(post, head, V(0, 1.02, 0), Y, 300, 2.4);
        int sweep = b.Drum(V(0.4, 0.3, 0.4), 5);
        b.Weld(floor, sweep);
        b.Wire(sweep, Out.Main, neck, In.Target, 1.1);
        int eye = b.Set(b.Gadget(Role.Eye, V(0, 1.55, 0.25), 0.18), static p => p with { Paint = "#f4f2e6" });
        int spit = b.Add(new PartSpec
        {
            Shape = Shape.Box(new Vec3d(0.12, 0.12, 0.25)),
            Stuff = Stuff.Steel,
            Mass = 6,
            At = V(0, 1.25, 0.55),
            Role = Role.Chute,
            AirCatch = 0,
            Paint = "#3b3f4a",
            Load = new PartSpec { Shape = Shape.Sphere(0.1), Stuff = Stuff.Rubber, Mass = 1.2, At = V(0, 0, 0.5), Go = V(0, 1.6, 17), Paint = "#d8e04a", AirCatch = 0.2, Tag = "ball" },
        });
        b.Weld(head, eye, spit);

        // while it sees, a quick drum gets through: both together make two
        int beat = b.Drum(V(-0.4, 0.3, 0.4), 0.22, Beat.Tap);
        int both = b.Relay(V(-0.4, 0.3, -0.4), Logic.AtLeast, 1.5);
        b.Weld(floor, beat, both);
        b.Wire(beat, Out.Main, both, In.Input);
        b.Wire(eye, Out.Main, both, In.Input);
        b.Wire(both, Out.Main, spit, In.Input);
        return b.Done();
    }

    /// <summary>A barrel of fan.</summary>
    public static Blueprint LeafBlower()
    {
        var b = new Bench("Hurricane in a box", "Throw", "One enormous fan on a turntable. Anything flat goes first.", "Action to blow, second button to suck. Steer to turn it.");
        (int floor, int seat) = Stand(b, 1.8, 1.8, 900, -0.7);
        int fan = b.Fan(V(0, 1.15, 0.2), Z, 0.85, 0, 40);
        int yoke = b.Set(b.Wheel(Stuff.Steel, V(0, 0.22, 0.2), 0.5, 0.12, Y), static p => p with { Mass = 40 });
        int turn = b.Motor(floor, yoke, V(0, 0.22, 0.2), Y, 0, 900);
        b.Weld(yoke, fan);
        b.Wire(seat, Out.Steer, turn, In.Speed, -1.5);
        b.Wire(seat, Out.Act, fan, In.Power, 34);
        b.Wire(seat, Out.Act2, fan, In.Power, -30);
        return b.Done();
    }

    /// <summary>A tower crane with a magnet.</summary>
    public static Blueprint MagnetCrane()
    {
        var b = new Bench("Magnet crane", "Throw", "A turning jib, a winch and a copper disc. Copper crates come when it calls.", "Steer turns, stick up and down winds the rope, hold the action button to pull. Swing, then let go.");
        int floor = b.Set(b.Box(Stuff.Stone, V(0, 0.2, 0), V(1.8, 0.4, 1.8)), static p => p with { Mass = 3000 });
        int seat = b.Seat(V(0, 0.55, -0.6));
        int mast = b.Set(b.Box(Stuff.Steel, V(0, 2.4, 0), V(0.3, 4, 0.3)), static p => p with { Mass = 160, Paint = "#f2c230" });
        b.Weld(floor, seat, mast);
        int jib = b.Set(b.Box(Stuff.Steel, V(0, 4.6, 1.5), V(0.24, 0.24, 5.4)), static p => p with { Mass = 90, Paint = "#f2c230", AirCatch = 0 });
        int block = b.Set(b.Box(Stuff.Lead, V(0, 4.4, -1), V(0.6, 0.6, 0.5)), static p => p with { Mass = 160 });
        b.Weld(jib, block);
        int turn = b.Motor(mast, jib, V(0, 4.45, 0), Y, 0, 6000);
        b.Wire(seat, Out.Steer, turn, In.Speed, -1.3);
        int disc = b.Set(b.Wheel(Stuff.Copper, V(0, 2, 4), 0.42, 0.16, Y), static p => p with { Mass = 45, Holds = Holds(charge: 260), Tag = "magnet", AirCatch = 0 });
        int rope = b.Add(new JoinSpec { Tie = Tie.Winch, A = jib, B = disc, At = V(0, 4.5, 4), To = V(0, 2.08, 4), Force = 9000, Min = 0.6, Max = 5 });
        b.Wire(seat, Out.Lift, rope, In.Speed, -1.6);
        b.Wire(seat, Out.Act, disc, In.Strain, 1);
        for (int i = 0; i < 4; i++)
        {
            double a = 0.35 + (i * 0.45);

            // the crates hold the other kind, always a little wound
            b.Set(b.Box(Stuff.Copper, V(4 * KMath.Sin(a), 0.31, 4 * KMath.Cos(a)), V(0.6, 0.6, 0.6)), static p => p with { Mass = 14, Holds = Holds(charge: 260), Strain = -0.5, Clear = 3, Tag = "crate" });
        }

        return b.Done();
    }

    /// <summary>A ball on a chain, and something to hit.</summary>
    public static Blueprint WreckingBall()
    {
        var b = new Bench("Wrecking ball", "Throw", "A ball on a rope, held back by a thread. It can weigh a kilo or a house.", "Action lets go. Hold the second button at the bottom of the swing to make it a house.");
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            b.Bar(Stuff.Wood, V(x * 1.6, 0, -1.4), V(x * 0.2, 5.6, 0), 0.2, 0, true);
            b.Bar(Stuff.Wood, V(x * 1.6, 0, 1.4), V(x * 0.2, 5.6, 0), 0.2, 0, true);
        }

        int top = b.Post(Stuff.Steel, V(0, 5.6, 0), V(0.8, 0.2, 0.2));
        int seat = b.Set(b.Seat(V(2.4, 0.15, -1.5)), static p => p with { Fixed = true });
        Vec3d at = V(0, 5.5, 0) + (Turn(X, 62).Rotate(V(0, -1, 0)) * 4.4);
        int ball = b.Set(b.Ball(Stuff.Steel, at, 0.5), static p => p with { Mass = 120, Holds = Holds(mass: 80), Tag = "shot", AirCatch = 0, Paint = "#3b3f4a" });
        b.Rope(top, ball, V(0, 5.5, 0), at);
        int thread = b.Rope(ball, -1, at, at + V(0, 0.4, -2.2));
        b.Wire(seat, Out.Act, thread, In.Release);
        b.Wire(seat, Out.Act2, ball, In.Strain, 1);
        return b.Done();
    }

    /// <summary>Everything on this shelf.</summary>
    public static IEnumerable<Func<Blueprint>> All =>
        [() => Trebuchet(), () => Cheater(), PopCannon, ChargeGun, Pitcher, Catapult, Puncher, Mortar, Seesaw, Sentry, LeafBlower, MagnetCrane, WreckingBall];
}
