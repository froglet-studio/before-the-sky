using Koto.Math;
using Koto.Physics;
using static BeforeTheSky.Toys.Bench;

namespace BeforeTheSky.Toys;

/// <summary>Machines that run by themselves, chain reactions, and machines that should not work and do.</summary>
public static class ShelfMarvels
{
    private static readonly Vec3d X = Vec3d.Right, Y = Vec3d.Up, Z = Vec3d.Forward;

    private static readonly string[] Rainbow = ["#e2574c", "#f0843e", "#f2c230", "#7bc96f", "#4aa3df", "#5b6ee1", "#8a5fbf", "#d864a8"];

    /// <summary>The overbalanced wheel, made honest by a beam.</summary>
    public static Blueprint ImpossibleWheel()
    {
        var b = new Bench("Impossible wheel", "Marvel", "The oldest perpetual motion machine there is. It works, because two lamps make one side heavy and the other side light.", "Stand in a lamp's way. Hang a rope off the axle.");
        var hub = V(0, 2.2, 0);
        int post = b.Post(Stuff.Wood, V(0, 1.1, -0.45), V(0.3, 2.4, 0.2));
        int wheel = b.Set(b.Wheel(Stuff.Wood, hub, 0.3, 0.2, Z), static p => p with { Mass = 12, Tag = "wheel", Paint = "#d9c79a" });
        for (int i = 0; i < 8; i++)
        {
            Vec3d d = Turn(Z, i * 45).Rotate(Y);
            int spoke = b.Set(b.Bar(Stuff.Wood, hub + (d * 0.25), hub + (d * 1.5), 0.08), static p => p with { Mass = 1.5, AirCatch = 0.3 });
            string paint = Rainbow[i];
            int bob = b.Set(b.Ball(Stuff.Lead, hub + (d * 1.6), 0.2), p => p with { Mass = 4, AirCatch = 0.5, Paint = paint });
            b.Weld(wheel, spoke, bob);
        }

        b.Hinge(post, wheel, hub, Z, damping: 0.8);
        b.Set(b.Lamp(V(1.35, 0.2, 0), Y, Holds(mass: 45), 1), static p => p with { Paint = "#5b4a8c" });
        b.Set(b.Lamp(V(-1.35, 0.2, 0), Y, Holds(mass: 45), -1), static p => p with { Paint = "#cfe8ff" });
        return b.Done();
    }

    /// <summary>Balls blown up a chimney, rolling down by themselves.</summary>
    public static Blueprint MarbleRun()
    {
        var b = new Bench("Marble mountain", "Marvel", "A fan blows marbles up a chimney. Zigzag gutters bring them down. Forever.", "Drop anything round and light into the top gutter.");
        const double Wide = 0.36;

        // three gutters, each tipped the other way from the last, over a tray that leads back to the chimney
        Gutter(b, V(2.3, 3.62, 0), V(-1.3, 3.3, 0), Wide, Rainbow[0]);
        Gutter(b, V(-1.75, 2.8, 0), V(1.45, 2.5, 0), Wide, Rainbow[1]);
        Gutter(b, V(1.95, 2, 0), V(-1.3, 1.7, 0), Wide, Rainbow[2]);
        Gutter(b, V(-1.75, 1.15, 0), V(2.36, 0.36, 0), Wide, Rainbow[4]);

        // stops at the turns
        b.Post(Stuff.Wood, V(-1.8, 3.2, 0), V(0.05, 0.9, 0.44));
        b.Post(Stuff.Wood, V(2, 2.5, 0), V(0.05, 1, 0.44));
        b.Post(Stuff.Wood, V(-1.8, 1.55, 0), V(0.05, 0.9, 0.44));
        b.Post(Stuff.Wood, V(-1.95, 1.75, 0), V(0.14, 3.5, 0.14));
        foreach (double z in (ReadOnlySpan<double>)[-0.24, 0.24])
        {
            foreach ((double x, double y) in (ReadOnlySpan<(double, double)>)[(-1.58, 3.2), (1.75, 2.45), (-1.58, 1.6)])
            {
                b.Set(b.Post(Stuff.Glass, V(x, y, z), V(0.5, 1, 0.04)), static p => p with { Paint = "#a8dadc" });
            }
        }

        // the chimney: glass on three sides, open to the tray at the foot and to the top gutter at the head
        const double X0 = 2.62;
        foreach (double z in (ReadOnlySpan<double>)[-1, 1])
        {
            b.Set(b.Post(Stuff.Glass, V(X0, 2.2, z * 0.23), V(0.56, 4.2, 0.04)), static p => p with { Paint = "#a8dadc" });
        }

        b.Set(b.Post(Stuff.Glass, V(X0 + 0.27, 2.2, 0), V(0.04, 4.2, 0.5)), static p => p with { Paint = "#a8dadc" });
        b.Set(b.Post(Stuff.Glass, V(X0 - 0.27, 2.15, 0), V(0.04, 2.6, 0.5)), static p => p with { Paint = "#a8dadc" });
        b.Post(Stuff.Wood, V(X0 + 0.02, 4.32, 0), V(0.8, 0.05, 0.5), Turn(Z, -38));
        b.Set(b.Fan(V(X0, 0.12, 0), Y, 0.3, 19, 4, true), static p => p with { Tag = "blower", Tight = true });
        for (int i = 0; i < 9; i++)
        {
            string paint = Rainbow[i % 8];
            int n = i;
            b.Set(b.Ball(Stuff.Wood, V(1.9 - (i * 0.34), 3.76 - (i * 0.03), 0), 0.12), p => p with { Mass = 0.18, Clear = 100 + n, Paint = paint, Tag = n == 0 ? "marble" : null });
        }

        return b.Done();
    }

    private static void Gutter(Bench b, Vec3d from, Vec3d to, double wide, string paint)
    {
        int floor = b.Set(b.Bar(Stuff.Wood, from, to, wide, 0.05, true), p => p with { Paint = paint });
        Quatd q = b.Print.Parts[floor].Turn;
        foreach (double s in (ReadOnlySpan<double>)[-1, 1])
        {
            Vec3d off = q.Rotate(V(s * wide / 2, 0.1, 0));
            b.Set(b.Bar(Stuff.Wood, from + off, to + off, 0.04, 0.22, true), p => p with { Paint = paint });
        }
    }

    /// <summary>Twelve bobs on strings of one length, each with its own clock.</summary>
    public static Blueprint PendulumWave()
    {
        var b = new Bench("Twelve o'clocks", "Marvel", "Twelve pendulums exactly alike, except that each lives at its own speed. They drift apart into waves, and every so often they agree again.", "Watch it from the end.");
        const double High = 3.4;
        int beam = b.Post(Stuff.Wood, V(0, High, 0), V(0.16, 0.16, 5.2));
        b.Post(Stuff.Wood, V(0, High / 2, -2.6), V(0.16, High, 0.16));
        b.Post(Stuff.Wood, V(0, High / 2, 2.6), V(0.16, High, 0.16));
        for (int i = 0; i < 12; i++)
        {
            double z = -2.2 + (i * 0.4), strain = Ln(1 + (i / 24.0)) / (0.012 * 60);
            Vec3d at = V(0, High, z) + (Turn(Z, 32).Rotate(V(0, -2.3, 0)));
            string paint = Rainbow[i % 8];
            int bob = b.Set(b.Ball(Stuff.Glass, at, 0.16), p => p with { Mass = 8, Holds = Holds(time: 60), Strain = strain, AirCatch = 0, Paint = paint, Tag = $"bob{i}" });
            b.Rope(beam, bob, V(0, High, z), at);
        }

        return b.Done();
    }

    // near 1 a few terms are plenty, and every machine gets the same bits
    private static double Ln(double x)
    {
        double y = (x - 1) / (x + 1), y2 = y * y;
        return 2 * y * (1 + (y2 / 3) + (y2 * y2 / 5) + (y2 * y2 * y2 / 7));
    }

    /// <summary>Steel balls in a row.</summary>
    public static Blueprint Cradle()
    {
        var b = new Bench("Newton's grudge", "Marvel", "Five steel balls on strings. The middle one can be as heavy as a car.", "Hold the action button and see who wins.");
        const double High = 2.6;
        int beam = b.Post(Stuff.Wood, V(0, High, 0), V(0.5, 0.14, 5.4));
        b.Post(Stuff.Wood, V(0, High / 2, -2.7), V(0.5, High + 0.14, 0.14));
        b.Post(Stuff.Wood, V(0, High / 2, 2.7), V(0.5, High + 0.14, 0.14));
        int seat = b.Set(b.Seat(V(1, 0.15, 0)), static p => p with { Fixed = true });
        for (int i = 0; i < 5; i++)
        {
            double z = (i - 2) * 0.412;
            Vec3d at = V(0, High, z) + (Turn(X, i == 0 ? 50 : 0).Rotate(V(0, -1.9, 0)));
            int n = i;
            int ball = b.Set(b.Ball(Stuff.Steel, at, 0.2), p => p with { Mass = 10, Bounce = 1, AirCatch = 0, Clear = 10 + n, Tag = $"ball{n}", Holds = n == 2 ? Holds(mass: 110) : Holds(), Paint = n == 2 ? "#5b4a8c" : "#d8dde2" });
            b.Rope(beam, ball, V(0.22, High, z), at);
            b.Rope(beam, ball, V(-0.22, High, z), at);
            if (i == 2)
            {
                b.Wire(seat, Out.Act, ball, In.Strain, 1);
            }
        }

        return b.Done();
    }

    /// <summary>Felt that pops.</summary>
    public static Blueprint Popcorn()
    {
        var b = new Bench("Popcorn", "Marvel", "A pan of tiny felt kernels. Every beat of the drum they are ten times the size.", "It pops by itself. Drop something in.");
        int pan = b.Post(Stuff.Steel, V(0, 0.5, 0), V(1.7, 0.08, 1.7));
        for (int i = 0; i < 4; i++)
        {
            Quatd q = Turn(Y, i * 90);
            b.Post(Stuff.Steel, V(0, 0.68, 0) + q.Rotate(V(0, 0, 0.9)), V(1.84, 0.4, 0.06), q);
            b.Set(b.Post(Stuff.Glass, V(0, 1.9, 0) + q.Rotate(V(0, 0, 0.9)), V(1.84, 2.04, 0.05), q), static p => p with { Paint = "#a8dadc" });
        }

        b.Post(Stuff.Stone, V(0, 0.23, 0), V(0.7, 0.46, 0.7));
        int drum = b.Set(b.Drum(V(1.3, 0.12, 0), 1.6, Beat.Tap), static p => p with { Fixed = true });
        _ = pan;
        for (int i = 0; i < 25; i++)
        {
            int n = i;
            int kernel = b.Set(b.Ball(Stuff.Felt, V(((i % 5) - 2) * 0.3, 0.65, ((i / 5) - 2) * 0.3), 0.13), p => p with { Mass = 0.35, Holds = Holds(space: 90), Strain = -0.75, AirCatch = 0.5, Paint = n % 3 == 0 ? "#fff3c4" : "#f7e08a", Clear = 100 + n, Tag = n == 12 ? "kernel" : null });
            b.Wire(drum, Out.Main, kernel, In.Strain, 1.3, ((i * 7) % 25) / 25.0 * 0.9);
        }

        return b.Done();
    }

    /// <summary>A ball held up by nothing but a draught.</summary>
    public static Blueprint Juggler()
    {
        var b = new Bench("Draught juggler", "Marvel", "Three fans, one ball each. A ball in a jet stays in a jet. Nobody told it to.", "Push a ball out. Tilt a fan.");
        for (int i = 0; i < 3; i++)
        {
            double x = (i - 1) * 1.7;
            b.Fan(V(x, 0.25, 0), Y, 0.5, 15 + (i * 2), 4, true);
            string paint = Rainbow[i * 2];
            int n = i;
            b.Set(b.Ball(Stuff.Rubber, V(x, 1.6 + (i * 0.8), 0), 0.24), p => p with { Mass = 0.5, AirCatch = 1.6, Paint = paint, Clear = 10 + n, Tag = $"ball{n}" });
        }

        return b.Done();
    }

    /// <summary>A sun that really pulls.</summary>
    public static Blueprint Orrery()
    {
        var b = new Bench("Pocket sun", "Marvel", "A stone wound so heavy that things fall round it. Four moons, no strings.", "Throw something past it and watch the path bend. Throw it slower and you have made a moon.");
        b.Set(b.Ball(Stuff.Stone, V(0, 3, 0), 0.5), static p => p with { Fixed = true, Paint = "#f2c230", Tag = "sun", Holds = Holds(mass: 14), Strain = 1 });

        // what the sun has gained over its own weight is what pulls
        double gained = 2400 * (4.0 / 3 * KMath.PI * 0.125) * (KMath.Exp(0.03 * 14) - 1), pull = ToyWorld.WellPull * gained;
        for (int i = 0; i < 4; i++)
        {
            double r = 1.6 + (i * 0.75);
            string paint = Rainbow[(i * 2) + 1];
            int n = i;
            double size = 0.12 + (i * 0.03), round = KMath.Sqrt(pull * r / ((r * r) + (ToyWorld.WellSoftening * ToyWorld.WellSoftening)));
            Quatd where = Turn(Y, i * 100);

            // each weighs just what the air it pushes aside does, so only the sun is left to pull it
            b.Set(b.Ball(Stuff.Felt, V(0, 3, 0) + where.Rotate(V(r, 0, 0)), size), p => p with { Mass = 1.2 * 4 / 3 * KMath.PI * size * size * size, AirCatch = 0, Paint = paint, Tag = $"moon{n}", Go = where.Rotate(V(0, 0, round)) });
        }

        return b.Done();
    }

    /// <summary>Each one knocks over one half as big again.</summary>
    public static Blueprint GrowingDominoes()
    {
        var b = new Bench("Domino problem", "Chain", "The first domino is as tall as a hand. Each is a third bigger than the one before. The last one is a door, and it rings the bell.", "Action flicks the first. Or flick it yourself.");
        double z = -2.6, h = 0.26;
        int first = -1;
        for (int i = 0; i < 10; i++)
        {
            double tall = h, thick = h * 0.11, wide = h * 0.52;
            string paint = Rainbow[i % 8];
            int n = i;
            int d = b.Set(b.Box(Stuff.Wood, V(0, tall / 2, z), V(wide, tall, thick)), p => p with { AirCatch = 0.2, Paint = paint, Clear = 10 + n, Tag = n == 9 ? "last" : null });
            first = first < 0 ? d : first;
            z += h * 0.72;
            h *= 1.3;
        }

        double lastTall = h / 1.3, hang = z - (lastTall * 0.72) + (lastTall * 0.6);
        int bell = b.Bell(V(0, lastTall * 0.62, hang), 0.3);
        b.Rope(bell, -1, V(0, (lastTall * 0.62) + 0.3, hang), V(0, (lastTall * 0.62) + 1.4, hang));
        int seat = b.Set(b.Seat(V(0.8, 0.15, -2.8)), static p => p with { Fixed = true });
        int flick = b.Set(b.Box(Stuff.Wood, V(0, 0.2, -2.76), V(0.05, 0.05, 0.16)), static p => p with { Mass = 0.5, AirCatch = 0, Clear = 9 });
        int rail = b.Set(b.Post(Stuff.Wood, V(0, 0.13, -3), V(0.12, 0.26, 0.12)), static p => p with { Clear = 9 });
        int push = b.Piston(rail, flick, V(0, 0.2, -2.9), Z, 60, 1.2, 0, 0.22);
        b.Wire(seat, Out.Act, push, In.Target, 0.22);
        return b.Done();
    }

    /// <summary>A breakfast's worth of cause and effect.</summary>
    public static Blueprint GrandChain()
    {
        var b = new Bench("Long way round", "Chain", "A ball, a ramp, dominoes, a pad, a fan, a cart, a popper, a seesaw, a critter, a bell. All to ring the bell.", "Action lets the ball go. Do not help.");
        int seat = b.Set(b.Seat(V(-1.6, 0.15, -6)), static p => p with { Fixed = true });

        // 1. a ball down a ramp
        Gutter(b, V(0, 2, -7.2), V(0, 0.35, -4.4), 0.42, "#4aa3df");
        int ball = b.Set(b.Ball(Stuff.Stone, V(0, 2.2, -7), 0.17), static p => p with { Mass = 8, Clear = 20, AirCatch = 0, Paint = "#e8e2d2" });
        int hold = b.Rope(ball, -1, V(0, 2.2, -7), V(0, 2.5, -7.6));
        b.Wire(seat, Out.Act, hold, In.Release);

        // 2. into dominoes that go round a corner
        for (int i = 0; i < 11; i++)
        {
            double t = i / 10.0, a = t * KMath.PI / 2;
            string paint = Rainbow[i % 8];
            int n = i;
            b.Set(b.Box(Stuff.Wood, V(2.6 - (2.6 * KMath.Cos(a)), 0.36, -3.8 + (2.6 * KMath.Sin(a))), V(0.34, 0.72, 0.1), Turn(Y, t * 90)), p => p with { Mass = 3, Clear = 30 + n, Paint = paint });
        }

        // 3. the last falls on a pad, which starts a fan behind a sail cart
        int pad = b.Set(b.Pad(V(3.35, 0.03, -1.2), V(0.5, 0.06, 0.8)), static p => p with { Tag = "pad" });
        int stay = b.Set(b.Relay(V(3.35, 0.1, -2), Logic.Latch), static p => p with { Fixed = true });
        b.Wire(pad, Out.Main, stay, In.Input);
        int fan = b.Fan(V(4.6, 0.75, -2), Z, 0.6, 0, 4, true);
        b.Wire(stay, Out.Main, fan, In.Power, 17);
        int from = b.Print.Parts.Count;
        int deck = b.Set(b.Box(Stuff.Wood, V(4.6, 0.3, -0.6), V(0.5, 0.08, 0.9)), static p => p with { Mass = 6, Paint = "#7bc96f", Tag = "cart" });
        int mast = b.Set(b.Box(Stuff.Cloth, V(4.6, 0.9, -0.6), V(1, 1, 0.04)), static p => p with { Mass = 1, Paint = "#f4f2e6" });
        b.Weld(deck, mast);
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            foreach (double z in (ReadOnlySpan<double>)[-0.32, 0.32])
            {
                int w = b.Set(b.Wheel(Stuff.Rubber, V(4.6 + (x * 0.32), 0.16, -0.6 + z), 0.16, 0.06), static p => p with { Mass = 1, AirCatch = 0 });
                b.Hinge(deck, w, V(4.6 + (x * 0.32), 0.16, -0.6 + z), X);
            }
        }

        b.Clear(from, 50);

        // 4. the cart bumps a pad on a post, which pops a popper under the end of a seesaw
        int bump = b.Set(b.Pad(V(4.6, 0.35, 3.4), V(0.6, 0.6, 0.1)), static p => p with { Tag = "bump" });
        var at = V(4.6, 0, 5.6);
        int prop = b.Post(Stuff.Wood, at + V(0, 0.2, 0), V(0.7, 0.4, 0.2));
        int plank = b.Set(b.Box(Stuff.Wood, at + V(0, 0.48, 0), V(0.5, 0.07, 2.8), Turn(X, 8)), static p => p with { Mass = 8, Clear = 60, AirCatch = 0.2, Paint = "#d9c79a" });
        b.Hinge(prop, plank, at + V(0, 0.46, 0), X, -20, 12);
        int pop = b.Set(b.Gadget(Role.Popper, at + V(0, 2.6, -1.2), 0.22), static p => p with { Fixed = true, Paint = "#e2574c", Clear = 61 });
        b.Wire(bump, Out.Main, pop, In.Input);
        b.Set(b.Box(Stuff.Stone, at + V(0, 2.2, -1.2), V(0.4, 0.4, 0.4)), static p => p with { Mass = 40, Clear = 62, Tag = "block" });
        int thread = b.Rope(b.Print.Parts.Count - 1, pop, at + V(0, 2.4, -1.2), at + V(0, 2.55, -1.2));
        b.Wire(bump, Out.Main, thread, In.Release);
        b.Critter(at + V(0, 0.55, 1.15), "critter");
        b.Weld(plank, b.Set(b.Box(Stuff.Wood, at + V(0, 0.42, 1.38), V(0.5, 0.16, 0.05), Turn(X, 8)), static p => p with { Mass = 0.3, Clear = 60 }));

        // 5. and the critter rings the bell
        int bell = b.Bell(at + V(0, 3.1, 0.75), 0.5);
        b.Rope(bell, -1, at + V(0, 3.6, 0.75), at + V(0, 4.4, 0.75));
        return b.Done();
    }

    /// <summary>A wind wheel, an eccentric and a hammer.</summary>
    public static Blueprint WindHammer()
    {
        var b = new Bench("Wind-up blacksmith", "Marvel", "A windmill lifts a hammer and drops it on a bell. The hammer is only heavy on its way down.", "Put something other than the bell under it.");
        int tower = b.Post(Stuff.Wood, V(0, 1.3, 0), V(0.5, 2.6, 0.5));
        var hub = V(0, 2.4, 0.5);
        int shaft = b.Set(b.Wheel(Stuff.Wood, hub, 0.14, 0.4, Z), static p => p with { Mass = 12, Tag = "mill" });
        b.Hinge(tower, shaft, hub, Z);
        for (int i = 0; i < 4; i++)
        {
            Quatd q = Turn(Z, i * 90);
            int blade = b.Set(b.Box(Stuff.Cloth, hub + q.Rotate(V(0, 1.05, 0.1)), V(0.6, 1.7, 0.04), QMath.Mul(q, Turn(Y, 28))), static p => p with { Mass = 1.5, Paint = "#f4f2e6" });
            b.Weld(shaft, blade);
        }

        b.Fan(V(0, 2.4, 3.6), V(0, 0, -1), 1.3, 11, 4, true);
        int beat = b.Set(b.Drum(V(2.9, 0.12, 0.6), 1.4, Beat.Swing), static p => p with { Fixed = true });
        var pin = V(2.3, 1.1, -0.6);
        int stand = b.Post(Stuff.Wood, pin + V(0, -0.5, -0.1), V(0.2, 1.1, 0.2));
        int arm = b.Set(b.Bar(Stuff.Wood, pin, pin + V(0, 0, 1.5), 0.1), static p => p with { Mass = 4, AirCatch = 0 });
        int head = b.Set(b.Box(Stuff.Steel, pin + V(0, -0.05, 1.5), V(0.3, 0.5, 0.3)), static p => p with { Mass = 8, Holds = Holds(mass: 60), Tag = "hammer", AirCatch = 0 });
        b.Weld(arm, head);
        int lift = b.Servo(stand, arm, pin, X, 260, 5);
        b.Wire(beat, Out.Main, lift, In.Target, -0.5);
        b.Wire(beat, Out.Main, head, In.Strain, -1);
        int bell = b.Set(b.Bell(pin + V(0, -0.75, 1.5), 0.3), static p => p with { Fixed = true });
        _ = bell;
        return b.Done();
    }

    /// <summary>Boxes that breathe.</summary>
    public static Blueprint BreathingTower()
    {
        var b = new Bench("Sleeping giant", "Marvel", "Seven felt cushions that breathe in turn, with a critter asleep on top.", "Try to stand something on it.");
        int drum = b.Set(b.Drum(V(1.4, 0.12, 0), 3.2), static p => p with { Fixed = true });
        int below = -1;
        double y = 0;
        for (int i = 0; i < 7; i++)
        {
            double w = 1.5 - (i * 0.14), h = 0.42;
            string paint = Rainbow[i];
            int pad = b.Set(b.Box(Stuff.Felt, V(0, y + (h / 2), 0), V(w, h, w)), p => p with { Mass = 14 - i, Holds = Holds(space: 40), Paint = paint, AirCatch = 0.2 });
            b.Wire(drum, Out.Main, pad, In.Strain, 0.75, -i / 7.0);
            b.Add(new JoinSpec { Tie = Tie.Weld, A = pad, B = below, At = V(0, y, 0) });
            below = pad;
            y += h;
        }

        for (int i = 0; i < 4; i++)
        {
            Quatd q = Turn(Y, i * 90);
            int rail = b.Set(b.Box(Stuff.Wood, V(0, y + 0.08, 0) + q.Rotate(V(0, 0, 0.3)), V(0.66, 0.16, 0.06), q), static p => p with { Mass = 0.5, AirCatch = 0, Paint = "#f4f2e6" });
            b.Weld(below, rail);
        }

        b.Weld(below, b.Critter(V(0, y + 0.2, 0), "critter"));
        return b.Done();
    }

    /// <summary>A bouncy floor that knows you are on it.</summary>
    public static Blueprint Bouncer()
    {
        var b = new Bench("Critter trampoline", "Marvel", "Nine felt cushions that swell when they are sat on. Critters do not learn.", "Drop anything on it.");
        for (int i = 0; i < 9; i++)
        {
            double x = ((i % 3) - 1) * 0.95, z = ((i / 3) - 1) * 0.95;
            int n = i;
            int pad = b.Set(b.Box(Stuff.Felt, V(x, 0.2, z), V(0.9, 0.36, 0.9)), p => p with { Role = Role.Pad, Holds = Holds(space: 60), Mass = 30, Paint = Rainbow[n % 8], Clear = 2, AirCatch = 0 });
            b.Add(new JoinSpec { Tie = Tie.Weld, A = pad, B = -1, At = V(x, 0.02, z) });
            b.Wire(pad, Out.Main, pad, In.Strain, 0.8);
        }

        for (int i = 0; i < 4; i++)
        {
            int n = i;
            Quatd q = Turn(Y, i * 90);
            b.Set(b.Post(Stuff.Glass, q.Rotate(V(0, 1.7, 1.75)), V(3.6, 3.4, 0.06), q), static p => p with { Paint = "#a8dadc", Clear = 2 });
            b.Set(b.Critter(V((i - 1.5) * 0.7, 1.4 + (i * 0.4), ((i % 2) - 0.5) * 0.8), $"critter{n}"), p => p with { Clear = 10 + n });
        }

        return b.Done();
    }

    /// <summary>Tops that will not lie down.</summary>
    public static Blueprint TopFight()
    {
        var b = new Bench("Top trumps", "Marvel", "Four spinning tops in a bowl. Each pushes the others with a charge. Last one standing wins.", "Bet on a colour. Copy it to play again.");
        b.Post(Stuff.Ice, V(0, 0.15, 0), V(3.4, 0.1, 3.4));
        for (int i = 0; i < 8; i++)
        {
            Quatd q = Turn(Y, i * 45);
            b.Post(Stuff.Wood, q.Rotate(V(0, 0.5, 1.95)), V(1.75, 0.06, 1.3), QMath.Mul(q, Turn(X, -36)));
        }

        for (int i = 0; i < 4; i++)
        {
            Vec3d at = Turn(Y, (i * 90) + 45).Rotate(V(0, 0.52, 0.95));
            string paint = Rainbow[i * 2];
            int n = i;
            Vec3d spin = Y * (i % 2 == 0 ? 62 - (i * 2) : -58 + (i * 2));
            int disc = b.Set(b.Wheel(Stuff.Copper, at, 0.34, 0.12, Y), p => p with { Mass = 8, Paint = paint, Clear = 10 + n, Tag = $"top{n}", Spin = spin, AirCatch = 0, Holds = Holds(charge: 14), Strain = 1 });
            int tip = b.Set(b.Ball(Stuff.Ice, at + V(0, -0.2, 0), 0.1), p => p with { Mass = 1, Paint = paint, Clear = 10 + n, Spin = spin, AirCatch = 0 });
            int knob = b.Set(b.Wheel(Stuff.Wood, at + V(0, 0.16, 0), 0.06, 0.24, Y), p => p with { Mass = 0.4, Paint = paint, Clear = 10 + n, Spin = spin, AirCatch = 0 });
            b.Weld(disc, tip, knob);
        }

        return b.Done();
    }

    /// <summary>A kite with a tail.</summary>
    public static Blueprint Kite()
    {
        var b = new Bench("Kite", "Marvel", "A board on a string and a big fan. Really, that is all a kite is.", "Wind the string in and out from the seat: stick up lets it out.");
        int peg = b.Post(Stuff.Stone, V(0, 0.2, 0), V(0.5, 0.4, 0.5));
        int seat = b.Set(b.Seat(V(0.7, 0.15, 0)), static p => p with { Fixed = true });
        b.Fan(V(0, 1.7, -4), Turn(X, -16).Rotate(Z), 2.6, 20, 4, true);
        Quatd tilt = Turn(X, -62);
        var at = V(0, 2.2, 2.4);
        int sail = b.Set(b.Box(Stuff.Cloth, at, V(1.4, 1.7, 0.03), tilt), static p => p with { Mass = 0.8, Paint = "#e2574c", Tag = "kite" });
        int spar = b.Set(b.Box(Stuff.Wood, at, V(0.05, 1.9, 0.05), tilt), static p => p with { Mass = 0.3, AirCatch = 0, Paint = "#f2c230" });
        int keel = b.Set(b.Keel(at, 30), static p => p with { Mass = 0.15 });
        b.Weld(sail, spar, keel);
        Vec3d pull = at + tilt.Rotate(V(0, 0.25, -0.7));
        int bridle = b.Set(b.Ball(Stuff.Wood, pull, 0.05), static p => p with { Mass = 0.1, AirCatch = 0 });
        b.Rope(bridle, sail, pull, at + tilt.Rotate(V(0, 0.75, 0)));
        b.Rope(bridle, sail, pull, at + tilt.Rotate(V(0.55, -0.3, 0)));
        b.Rope(bridle, sail, pull, at + tilt.Rotate(V(-0.55, -0.3, 0)));
        int line = b.Add(new JoinSpec { Tie = Tie.Winch, A = peg, B = bridle, At = V(0, 0.4, 0), To = pull, Min = 1.5, Max = 4.6, Force = 3000 });
        b.Wire(seat, Out.Lift, line, In.Speed, 0.6);
        int before = sail;
        Vec3d end = at + tilt.Rotate(V(0, -0.85, 0));
        for (int i = 0; i < 4; i++)
        {
            Vec3d next = end + (tilt.Rotate(V(0, -1, 0)) * 0.4);
            string paint = Rainbow[i + 2];
            int bow = b.Set(b.Box(Stuff.Cloth, next, V(0.28, 0.12, 0.03)), p => p with { Mass = 0.12, Paint = paint });
            b.Rope(before, bow, end, next);
            before = bow;
            end = next;
        }

        return b.Done();
    }

    /// <summary>A ride for four.</summary>
    public static Blueprint Carousel()
    {
        var b = new Bench("Flying chairs", "Marvel", "Six chairs on ropes round a turning pole, with critters in them. The faster it goes the wider it flies.", "Hold the action button. Keep holding it.");
        int foot = b.Post(Stuff.Stone, V(0, 0.2, 0), V(1.4, 0.4, 1.4));
        int seat = b.Set(b.Seat(V(0, 0.15, -1.2)), static p => p with { Fixed = true });
        int pole = b.Set(b.Wheel(Stuff.Wood, V(0, 2.4, 0), 0.16, 4, Y), static p => p with { Mass = 80, Paint = "#e2574c" });
        int top = b.Set(b.Wheel(Stuff.Wood, V(0, 4.4, 0), 1.5, 0.12, Y), static p => p with { Mass = 40, Paint = "#f2c230", AirCatch = 0 });
        b.Weld(pole, top);
        int turn = b.Motor(foot, pole, V(0, 0.4, 0), Y, 1, 3000);
        b.Wire(seat, Out.Act, turn, In.Speed, 1.5);
        for (int i = 0; i < 6; i++)
        {
            Vec3d hang = Turn(Y, i * 60).Rotate(V(0, 4.4, 1.4)), at = hang + V(0, -2.9, 0);
            string paint = Rainbow[i];
            int n = i;
            int chair = b.Set(b.Box(Stuff.Wood, at, V(0.5, 0.06, 0.5)), p => p with { Mass = 4, Paint = paint, Tag = $"chair{n}", AirCatch = 0.2 });
            int back = b.Set(b.Box(Stuff.Wood, at + V(0, 0.25, -0.24), V(0.5, 0.44, 0.05)), p => p with { Mass = 1, Paint = paint, AirCatch = 0.2 });
            int critter = b.Set(b.Critter(at + V(0, 0.24, 0)), static p => p with { Clear = 1 });
            b.Weld(chair, back, critter);
            foreach (double x in (ReadOnlySpan<double>)[-1, 1])
            {
                b.Rope(top, chair, hang + V(x * 0.2, 0, 0), at + V(x * 0.23, 0.03, 0.05));
            }
        }

        return b.Done();
    }

    /// <summary>Everything that enters slows down.</summary>
    public static Blueprint BulletTime()
    {
        var b = new Bench("Treacle gate", "Marvel", "A gun fires balls through a wide beam. Inside it time runs at a tenth. Outside it does not.", "Walk round one while it hangs there. Put your own things in the beam.");
        int chute = b.Add(new PartSpec
        {
            Shape = Shape.Box(new Vec3d(0.16, 0.16, 0.4)),
            Stuff = Stuff.Steel,
            Fixed = true,
            At = V(0, 1.2, -5),
            Role = Role.Chute,
            Paint = "#3b3f4a",
            Load = new PartSpec { Shape = Shape.Sphere(0.13), Stuff = Stuff.Glass, Mass = 1, At = V(0, 0, 0.6), Go = V(0, 2.4, 19), Paint = "#f0843e", AirCatch = 0, Tag = "ball" },
        });
        b.Post(Stuff.Wood, V(0, 0.5, -5), V(0.3, 1, 0.5));
        int drum = b.Set(b.Drum(V(0.5, 0.12, -5), 0.8, Beat.Tap), static p => p with { Fixed = true });
        b.Wire(drum, Out.Main, chute, In.Input);
        foreach (double z in (ReadOnlySpan<double>)[-0.8, 0, 0.8])
        {
            b.Post(Stuff.Wood, V(2.6, 0.55, z), V(0.24, 1.1, 0.24));
            b.Set(b.Lamp(V(2.6, 1.35, z), V(-1, 0.05, 0), Holds(time: 200), -1, true, false), static p => p with { Paint = "#4aa3df" });
        }

        return b.Done();
    }

    /// <summary>Three spinning mirrors and one lamp.</summary>
    public static Blueprint Disco()
    {
        var b = new Bench("Disco", "Marvel", "One lamp that lends size, one spinning mirror box, and a dance floor of felt. Whoever the beam finds, swells.", "Put a friend on the floor. Put a second lamp on the ball.");
        b.Post(Stuff.Wood, V(0, 1.7, -3.4), V(0.24, 3.4, 0.24));
        b.Set(b.Lamp(V(0, 3.6, -3.4), V(0, -1.55, 3.4), Holds(space: 110), 1), static p => p with { Paint = "#d864a8" });
        int post = b.Post(Stuff.Steel, V(0, 3.4, 0), V(0.1, 1, 0.1));
        b.Post(Stuff.Steel, V(0, 3.95, 0), V(0.1, 0.1, 3));
        b.Post(Stuff.Steel, V(0, 2, 1.5), V(0.14, 4, 0.14));
        int ball = b.Set(b.Box(Stuff.Glass, V(0, 2, 0), V(0.8, 1, 0.8)), static p => p with { Mass = 20, Role = Role.Mirror, Paint = "#e8f4ff", AirCatch = 0, Tag = "mirror" });
        b.Motor(post, ball, V(0, 2.9, 0), Y, 0.6, 200);
        for (int i = 0; i < 12; i++)
        {
            Vec3d at = Turn(Y, 85 + (i * 17)).Rotate(V(0, 0.25, 3.3 + ((i % 3) * 0.4)));
            string paint = Rainbow[i % 8];
            int n = i;
            b.Set(b.Box(Stuff.Felt, at, V(0.45, 0.45, 0.45)), p => p with { Mass = 3, Paint = paint, Clear = 10 + n, Tag = n == 0 ? "dancer" : null });
        }

        return b.Done();
    }

    /// <summary>Counting with pads and flags.</summary>
    public static Blueprint Counter()
    {
        var b = new Bench("Counting house", "Marvel", "Sixteen states, four flags. Each press of the pad counts one more, in twos.", "Bounce something on the pad, or press the action button. Then wire the flags to something worse.");
        b.Post(Stuff.Wood, V(0, 0.5, 0), V(4, 1, 0.3));
        int seat = b.Set(b.Seat(V(-1.6, 0.15, -1)), static p => p with { Fixed = true });
        int pad = b.Pad(V(0, 0.05, -1.2), V(0.9, 0.1, 0.9));
        int press = b.Set(b.Relay(V(1.7, 0.1, -0.9), Logic.Sum), static p => p with { Fixed = true });
        b.Wire(pad, Out.Main, press, In.Input);
        b.Wire(seat, Out.Act, press, In.Input);
        int before = press;
        bool carry = false;
        for (int i = 0; i < 4; i++)
        {
            double x = 1.5 - i;
            int bit = b.Set(b.Relay(V(x, 1.1, 0), Logic.Toggle), static p => p with { Fixed = true });
            if (carry)
            {
                // a bit flips when the one below it goes back to nothing
                int not = b.Set(b.Relay(V(x + 0.5, 1.1, 0), Logic.Not), static p => p with { Fixed = true });
                b.Wire(before, Out.Main, not, In.Input);
                b.Wire(not, Out.Main, bit, In.Input);
            }
            else
            {
                b.Wire(before, Out.Main, bit, In.Input);
            }

            carry = true;
            before = bit;
            string paint = Rainbow[i * 2];
            int stand = b.Post(Stuff.Wood, V(x, 1.4, 0.1), V(0.1, 1, 0.1));
            int n = i;
            int flag = b.Set(b.Box(Stuff.Wood, V(x - 0.36, 1.85, 0.1), V(0.64, 0.4, 0.05)), p => p with { Mass = 1, Paint = paint, AirCatch = 0, Tag = $"flag{n}" });
            int lift = b.Servo(stand, flag, V(x, 1.85, 0.1), Z, 60, 7, 80);
            b.Wire(bit, Out.Main, lift, In.Target, -1.4);
        }

        return b.Done();
    }

    /// <summary>A big wheel with a queue.</summary>
    public static Blueprint BigWheel()
    {
        var b = new Bench("Big wheel", "Marvel", "Eight gondolas, eight critters, one motor.", "Hold the action button. It is not meant to go that fast.");
        var hub = V(0, 3.6, 0);
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            b.Bar(Stuff.Steel, V(x * 0.75, 0, -1.4), V(x * 0.75, 3.6, 0), 0.14, 0, true);
            b.Bar(Stuff.Steel, V(x * 0.75, 0, 1.4), V(x * 0.75, 3.6, 0), 0.14, 0, true);
        }

        int axle = b.Post(Stuff.Steel, hub, V(1.6, 0.14, 0.14));
        int seat = b.Set(b.Seat(V(1.4, 0.15, 0)), static p => p with { Fixed = true });
        int wheel = b.Set(b.Wheel(Stuff.Steel, hub, 0.3, 0.9), static p => p with { Mass = 60, Paint = "#d8dde2", Tag = "wheel" });
        int turn = b.Motor(axle, wheel, hub, X, 0.45, 6000);
        b.Wire(seat, Out.Act, turn, In.Speed, 3);
        for (int i = 0; i < 8; i++)
        {
            Vec3d d = Turn(X, i * 45).Rotate(Y), e = Turn(X, (i + 1) * 45).Rotate(Y);
            foreach (double x in (ReadOnlySpan<double>)[-1, 1])
            {
                int spoke = b.Set(b.Bar(Stuff.Steel, hub + (d * 0.25) + V(x * 0.42, 0, 0), hub + (d * 2.8) + V(x * 0.42, 0, 0), 0.06), static p => p with { Mass = 3, AirCatch = 0 });
                int rim = b.Set(b.Bar(Stuff.Steel, hub + (d * 2.8) + V(x * 0.42, 0, 0), hub + (e * 2.8) + V(x * 0.42, 0, 0), 0.06), static p => p with { Mass = 3, AirCatch = 0 });
                b.Weld(wheel, spoke, rim);
            }

            Vec3d hang = hub + (d * 2.8);
            string paint = Rainbow[i];
            int tub = b.Set(b.Box(Stuff.Wood, hang + V(0, -0.5, 0), V(0.6, 0.3, 0.6)), p => p with { Mass = 8, Paint = paint, AirCatch = 0.2 });
            int stem = b.Set(b.Box(Stuff.Wood, hang + V(0, -0.2, 0), V(0.05, 0.5, 0.05)), static p => p with { Mass = 0.5, AirCatch = 0 });
            int critter = b.Set(b.Critter(hang + V(0, -0.2, 0.05)), static p => p with { Clear = 1 });
            b.Weld(tub, stem, critter);
            b.Hinge(wheel, tub, hang, X, damping: 1.5);
        }

        return b.Done();
    }

    /// <summary>A little dog that follows its eyes.</summary>
    public static Blueprint GuardDog()
    {
        var b = new Bench("Guard dog", "Marvel", "Two eyes, two wheels, crossed wires. It chases whatever it sees. There is no brain in it, look.", "Walk something past its nose. Swap the wires and it is a coward.");
        int body = b.Set(b.Box(Stuff.Wood, V(0, 0.42, 0), V(0.5, 0.36, 0.9)), static p => p with { Mass = 24, Paint = "#a9783f", Tag = "dog" });
        int head = b.Set(b.Box(Stuff.Wood, V(0, 0.72, 0.5), V(0.36, 0.32, 0.36)), static p => p with { Mass = 4, Paint = "#a9783f" });
        int tail = b.Set(b.Box(Stuff.Wood, V(0, 0.75, -0.55), V(0.07, 0.4, 0.07), Turn(X, -30)), static p => p with { Mass = 0.6, Paint = "#6b4a2a" });
        int nose = b.Set(b.Ball(Stuff.Wood, V(0, 0.7, 0.71), 0.06), static p => p with { Mass = 0.2, Paint = "#22262e" });
        int ball = b.Set(b.Ball(Stuff.Ice, V(0, 0.14, -0.35), 0.14), static p => p with { Mass = 2, AirCatch = 0 });
        b.Weld(body, head, nose, ball);
        int wag = b.Servo(body, tail, V(0, 0.58, -0.45), Z, 30, 14);
        int drum = b.Set(b.Drum(V(0, 0.65, -0.1), 0.35), static p => p with { Mass = 0.5 });
        b.Weld(body, drum);
        b.Wire(drum, Out.Main, wag, In.Target, 0.7);
        int[] eyes = [0, 0], wheels = [0, 0];
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            int eye = b.Set(b.Gadget(Role.Eye, V(x * 0.12, 0.8, 0.69), 0.09), p => p with { Mass = 0.2, Paint = "#f4f2e6", Turn = Turn(Y, x * 17) });
            b.Weld(head, eye);
            int wheel = b.Set(b.Wheel(Stuff.Rubber, V(x * 0.34, 0.24, 0.2), 0.24, 0.12), static p => p with { Mass = 4, AirCatch = 0 });
            int motor = b.Motor(body, wheel, V(x * 0.34, 0.24, 0.2), X, x * 1.2, 60);
            wheels[x > 0 ? 0 : 1] = motor;
            eyes[x > 0 ? 0 : 1] = eye;
        }

        // the left eye drives the right wheel, and the right the left; with nothing in sight it turns on the spot to look
        b.Wire(eyes[0], Out.Main, wheels[1], In.Speed, 17);
        b.Wire(eyes[1], Out.Main, wheels[0], In.Speed, 17);
        return b.Done();
    }

    /// <summary>Everything on this shelf.</summary>
    public static IEnumerable<Func<Blueprint>> All =>
        [ImpossibleWheel, MarbleRun, PendulumWave, Orrery, GrandChain, GrowingDominoes, Popcorn, Juggler, BulletTime, Disco, Cradle, TopFight, Bouncer, BreathingTower, WindHammer, Kite, Carousel, BigWheel, Counter, GuardDog];
}
