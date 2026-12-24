using Koto.Math;
using Koto.Physics;
using static BeforeTheSky.Toys.Bench;

namespace BeforeTheSky.Toys;

/// <summary>Things to sit in: they roll, crawl, hop, float and fly. Each has a seat; the sticks work it.</summary>
public static class ShelfRiders
{
    private static readonly Vec3d X = Vec3d.Right, Y = Vec3d.Up, Z = Vec3d.Forward;

    /// <summary>
    /// A sprung four-wheeler: hubs that slide up and down on springs, front ones that steer, a motor on every wheel.
    /// Returns its frame and seat.
    /// </summary>
    /// <param name="b">The bench.</param>
    /// <param name="holds">What every part holds, or null for nothing.</param>
    /// <param name="torque">Each wheel's torque.</param>
    /// <param name="parts">Every part added, when asked for.</param>
    public static (int Frame, int Seat) Car(Bench b, double[]? holds = null, double torque = 170, List<int>? parts = null)
    {
        int first = b.Print.Parts.Count;
        int frame = b.Set(b.Box(Stuff.Wood, V(0, 0.62, 0), V(0.9, 0.16, 2.1)), static p => p with { Mass = 130, Paint = "#c9553d" });
        int seat = b.Seat(V(0, 0.86, -0.25));
        int nose = b.Set(b.Box(Stuff.Wood, V(0, 0.8, 0.75), V(0.7, 0.2, 0.5)), static p => p with { Mass = 8, Paint = "#c9553d" });
        int back = b.Set(b.Box(Stuff.Wood, V(0, 1.1, -0.52), V(0.6, 0.5, 0.08), Turn(X, -12)), static p => p with { Mass = 4 });
        int level = b.Gadget(Role.Level, V(0, 0.8, 0.35), 0.1);
        b.Weld(frame, seat, nose, back, level);
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            foreach (double z in (ReadOnlySpan<double>)[-0.85, 0.85])
            {
                var hubAt = V(x * 0.52, 0.42, z);
                int strut = b.Set(b.Box(Stuff.Wood, hubAt, V(0.1, 0.3, 0.1)), static p => p with { Mass = 7, AirCatch = 0 });
                b.Slide(frame, strut, hubAt, Y, -0.16, 0.2);
                b.Spring(frame, strut, hubAt + V(0, 0.55, 0), hubAt + V(0, 0.1, 0), 13000, 1100, 0.49);
                int hub = strut;
                if (z > 0)
                {
                    hub = b.Set(b.Box(Stuff.Wood, hubAt + V(x * 0.1, 0, 0), V(0.08, 0.14, 0.14)), static p => p with { Mass = 5, AirCatch = 0 });
                    int steer = b.Servo(strut, hub, hubAt + V(x * 0.1, 0, 0), Y, 600, 5);
                    b.Wire(seat, Out.Steer, steer, In.Target, -0.5);
                    b.Wire(level, Out.YawRate, steer, In.Target, -0.12);
                }

                int wheel = b.Set(b.Wheel(Stuff.Rubber, V(x * 0.76, 0.42, z), 0.42, 0.22), static p => p with { Mass = 11, AirCatch = 0.2 });
                int motor = b.Motor(hub, wheel, V(x * 0.76, 0.42, z), X, 0, torque);
                b.Wire(seat, Out.Drive, motor, In.Speed, 34);
            }
        }

        b.Clear(first);
        for (int i = first; i < b.Print.Parts.Count; i++)
        {
            parts?.Add(i);
            if (holds is not null)
            {
                b.Set(i, p => p with { Holds = holds });
            }
        }

        return (frame, seat);
    }

    /// <summary>The plain one.</summary>
    public static Blueprint Buggy()
    {
        var b = new Bench("Buggy", "Ride", "Four sprung wheels and a seat.", "Drive it off something.");
        Car(b);
        return b.Done();
    }

    /// <summary>Every part swells and shrinks together.</summary>
    public static Blueprint PocketBuggy()
    {
        var b = new Bench("Pocket buggy", "Ride", "Every part holds size, all on one clamp: toy car to monster truck.", "Push the stick up to grow, down to shrink. It keeps its weight, so small is mighty.");
        var parts = new List<int>();
        (_, int seat) = Car(b, Holds(space: 85), 260, parts);
        int ease = b.Relay(V(0, 0.8, 0.15), Logic.Ease, 0.5);
        b.Weld(0, ease);
        b.Wire(seat, Out.Lift, ease, In.Input);
        b.Set(ease, static p => p with { Clear = 1, Holds = Holds(space: 85) });
        parts.Add(ease);
        foreach (int p in parts)
        {
            b.Wire(ease, Out.Main, p, In.Strain, 1);
        }

        return b.Done();
    }

    /// <summary>Every part's clock runs fast.</summary>
    public static Blueprint QuickBuggy()
    {
        var b = new Bench("Hurry buggy", "Ride", "Every part holds time. Wound up, the whole car lives three times as fast as you.", "Hold the action button to hurry. The second button makes it dawdle.");
        var parts = new List<int>();
        (_, int seat) = Car(b, Holds(time: 95), 170, parts);
        foreach (int p in parts)
        {
            b.Wire(seat, Out.Act, p, In.Strain, 1);
            b.Wire(seat, Out.Act2, p, In.Strain, -1);
        }

        return b.Done();
    }

    /// <summary>A buggy with a flail.</summary>
    public static Blueprint Spinner()
    {
        var b = new Bench("Lawnmower of doom", "Ride", "A buggy with a steel bar on a very strong motor.", "Hold the action button until it howls, then go and find a glass tower.");
        (int frame, int seat) = Car(b, null, 220);
        int mast = b.Set(b.Box(Stuff.Steel, V(0, 0.75, 1.25), V(0.2, 0.2, 0.5)), static p => p with { Mass = 12 });
        b.Weld(frame, mast);
        int bar = b.Set(b.Box(Stuff.Steel, V(0, 0.62, 1.7), V(1.9, 0.09, 0.14)), static p => p with { Mass = 34, AirCatch = 0.1, Paint = "#d8dde2" });
        int spin = b.Motor(mast, bar, V(0, 0.62, 1.7), Y, 0, 260);
        b.Wire(seat, Out.Act, spin, In.Speed, 38);
        int tail = b.Set(b.Box(Stuff.Lead, V(0, 0.72, -1), V(0.5, 0.14, 0.2)), static p => p with { Mass = 45 });
        b.Weld(frame, tail);
        return b.Done();
    }

    /// <summary>A buggy with a gravity well on a boom.</summary>
    public static Blueprint Gobbler()
    {
        var b = new Bench("Gobbler", "Ride", "A stone on the bonnet grows so heavy that loose things fall toward it.", "Drive through a mess holding the action button. Let go and it drops the lot.");
        (int frame, int seat) = Car(b, null, 260);
        int stone = b.Set(b.Ball(Stuff.Stone, V(0, 1.15, 0.45), 0.3), static p => p with { Mass = 4, Holds = Holds(mass: 150), Paint = "#5b4a8c", Tag = "well" });
        b.Weld(frame, stone);
        b.Wire(seat, Out.Act, stone, In.Strain, 1);
        return b.Done();
    }

    /// <summary>Two wheels taller than a man and a heavy seat slung between them.</summary>
    public static Blueprint BigWheels()
    {
        var b = new Bench("Big wheels", "Ride", "Two enormous wheels with the seat hung between them like a pendulum.", "Floor it and you swing up behind. It climbs nearly anything.");
        int pod = b.Set(b.Box(Stuff.Steel, V(0, 0.85, 0), V(0.9, 0.35, 0.9)), static p => p with { Mass = 260 });
        int seat = b.Seat(V(0, 1.2, 0));
        b.Weld(pod, seat);
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            int wheel = b.Set(b.Wheel(Stuff.Rubber, V(x * 0.85, 1.6, 0), 1.6, 0.3), static p => p with { Mass = 60, AirCatch = 0.1 });
            int axle = b.Set(b.Box(Stuff.Steel, V(x * 0.55, 1.2, 0), V(0.08, 0.9, 0.08)), static p => p with { Mass = 6 });
            b.Weld(pod, axle);
            int motor = b.Motor(axle, wheel, V(x * 0.85, 1.6, 0), X, 0, 480);
            b.Wire(seat, Out.Drive, motor, In.Speed, 9);

            // +x is its left: turning right drives the left wheel on and the right one back
            b.Wire(seat, Out.Steer, motor, In.Speed, x * 3.5);
        }

        return b.Done();
    }

    /// <summary>Six legs that go round like wheels, three and three.</summary>
    public static Blueprint Scuttler()
    {
        var b = new Bench("Scuttler", "Ride", "Six legs that go right round, three at a time, like a beetle in a hurry.", "Take it over rubble. Rubble is its favourite.");
        int shell = b.Set(b.Box(Stuff.Wood, V(0, 0.72, 0), V(0.8, 0.22, 2.2)), static p => p with { Mass = 90, Paint = "#3f7d5a" });
        int seat = b.Seat(V(0, 0.98, 0));
        int head = b.Set(b.Box(Stuff.Wood, V(0, 0.8, 1.25), V(0.5, 0.3, 0.35)), static p => p with { Mass = 6, Paint = "#3f7d5a" });
        b.Weld(shell, seat, head);
        b.Weld(shell, b.Keel(V(0, 0.9, 0.5), 900));
        int k = 0;
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            for (int i = -1; i <= 1; i++, k++)
            {
                var hip = V(x * (i == 0 ? 0.78 : 0.56), 0.7, i * 0.9);

                // each leg is two bars across the hip, so something is always coming down
                double lean = k % 2 == 0 ? 0 : 90;
                Quatd turn = Turn(X, lean);
                int leg = b.Set(b.Box(Stuff.Steel, hip, V(0.09, 1.3, 0.09), turn), static p => p with { Mass = 9, AirCatch = 0.2 });
                foreach (double end in (ReadOnlySpan<double>)[-1, 1])
                {
                    int foot = b.Set(b.Ball(Stuff.Rubber, hip + (turn.Rotate(Y) * (end * 0.62)), 0.11), static p => p with { Mass = 2 });
                    b.Weld(leg, foot);
                }

                int motor = b.Motor(shell, leg, hip, X, 0, 1200);
                b.Wire(seat, Out.Drive, motor, In.Speed, 10);
                b.Wire(seat, Out.Steer, motor, In.Speed, x * 5);
            }
        }

        return b.Done();
    }

    /// <summary>A walking machine on Theo Jansen's linkage.</summary>
    public static Blueprint Strandwalker()
    {
        var b = new Bench("Beach walker", "Ride", "Theo Jansen's eleven-bar legs, eight of them, on two cranks.", "Drive it slowly and look at its feet.");
        const double S = 0.0155;
        double high = 1.47;
        int frame = b.Set(b.Box(Stuff.Wood, V(0, high, 0), V(0.7, 0.1, 1.3)), static p => p with { Mass = 60, Paint = "#d9c79a" });
        int seat = b.Seat(V(0, high + 0.24, 0));
        b.Weld(frame, seat);
        foreach (double side in (ReadOnlySpan<double>)[-1, 1])
        {
            double cx = side * 0.55;
            int crank = b.Set(b.Wheel(Stuff.Steel, V(cx, high, 0), 0.28, 0.06), static p => p with { Mass = 8 });
            int motor = b.Motor(frame, crank, V(cx, high, 0), X, 0, 900);
            b.Wire(seat, Out.Drive, motor, In.Speed, 5);
            b.Wire(seat, Out.Steer, motor, In.Speed, side * 3);
            for (int pair = 0; pair < 2; pair++)
            {
                foreach (double way in (ReadOnlySpan<double>)[-1, 1])
                {
                    double turn = pair * KMath.PI;
                    JansenLeg(b, frame, crank, V(cx + (side * (0.1 + (pair * 0.22) + (way > 0 ? 0.1 : 0))), high, 0), way, turn, S);
                }
            }
        }

        return b.Done();
    }

    /// <summary>One of Jansen's legs. Points are in his numbers, the leg reaching toward −x of his drawing.</summary>
    private static void JansenLeg(Bench b, int frame, int crank, Vec3d hub, double way, double turn, double s)
    {
        // his drawing's x runs along ±z here
        Vec3d At((double X, double Y) p) => hub + V(0, p.Y * s, -way * p.X * s);
        (double X, double Y) pin = (15 * KMath.Cos(turn), 15 * KMath.Sin(turn));
        (double X, double Y) hip = (-38, -7.8);
        (double X, double Y) top = Meet(hip, 41.5, pin, 50, true);
        (double X, double Y) knee = Meet(hip, 39.3, pin, 61.9, false);
        (double X, double Y) far = Meet(hip, 40.1, top, 55.8, true);
        (double X, double Y) ankle = Meet(far, 39.4, knee, 36.7, false);
        (double X, double Y) foot = Meet(ankle, 65.7, knee, 49, false);
        int Rod((double X, double Y) p, (double X, double Y) q, double mass) =>
            b.Set(b.Bar(Stuff.Wood, At(p), At(q), 0.045), x => x with { Mass = mass, AirCatch = 0, Paint = "#efe3c2" });
        int j = Rod(pin, top, 1.2), k = Rod(pin, knee, 1.2), c = Rod(hip, knee, 1.2), f = Rod(far, ankle, 1.2);
        int upper = Rod(hip, top, 1), upper2 = Rod(hip, far, 1), upper3 = Rod(top, far, 1);
        b.Weld(upper, upper2, upper3);
        int lower = Rod(ankle, foot, 1.5), lower2 = Rod(knee, foot, 1), lower3 = Rod(knee, ankle, 1);
        int toe = b.Set(b.Ball(Stuff.Rubber, At(foot), 0.07), static p => p with { Mass = 1 });
        b.Weld(lower, lower2, lower3, toe);
        b.Hinge(crank, j, At(pin), Vec3d.Right);
        b.Hinge(crank, k, At(pin), Vec3d.Right);
        b.Hinge(frame, upper, At(hip), Vec3d.Right);
        b.Hinge(frame, c, At(hip), Vec3d.Right);
        b.Hinge(upper, j, At(top), Vec3d.Right);
        b.Hinge(upper, f, At(far), Vec3d.Right);
        b.Hinge(lower, f, At(ankle), Vec3d.Right);
        b.Hinge(lower, c, At(knee), Vec3d.Right);
        b.Hinge(lower, k, At(knee), Vec3d.Right);
    }

    /// <summary>Where two circles meet: the point to the left of the way from p to q, or to the right.</summary>
    private static (double X, double Y) Meet((double X, double Y) p, double rp, (double X, double Y) q, double rq, bool left)
    {
        double dx = q.X - p.X, dy = q.Y - p.Y, d = KMath.Hypot(dx, dy);
        double a = ((rp * rp) - (rq * rq) + (d * d)) / (2 * d);
        double h = KMath.Sqrt(KMath.Max(0, (rp * rp) - (a * a))) * (left ? 1 : -1);
        return (p.X + (((a * dx) - (h * dy)) / d), p.Y + (((a * dy) + (h * dx)) / d));
    }

    /// <summary>A box that sits on a crushed felt foot and lets it go.</summary>
    public static Blueprint Frog()
    {
        var b = new Bench("Frog", "Ride", "A box sitting on a felt foot squeezed to a quarter of its size. Let the clamp go and the foot is suddenly big.", "Tap the action button. Lean with the stick before you leap.");
        int body = b.Set(b.Box(Stuff.Wood, V(0, 0.78, 0), V(0.9, 0.3, 1.1)), static p => p with { Mass = 45, Paint = "#4f9a35" });
        int seat = b.Seat(V(0, 1.08, -0.1));
        int eyeL = b.Set(b.Ball(Stuff.Wood, V(0.25, 1.02, 0.45), 0.13), static p => p with { Mass = 1, Paint = "#f4f2e6" });
        int eyeR = b.Set(b.Ball(Stuff.Wood, V(-0.25, 1.02, 0.45), 0.13), static p => p with { Mass = 1, Paint = "#f4f2e6" });
        b.Weld(body, seat, eyeL, eyeR);
        foreach (double z in (ReadOnlySpan<double>)[-1, 1])
        {
            int foot = b.Set(b.Box(Stuff.Felt, V(0, 0.32, z * 0.42), V(1.5, 0.62, 0.8)), static p => p with { Mass = 7, Holds = Holds(space: 100), Strain = -0.9, Paint = "#6fbf4a" });
            b.Add(new JoinSpec { Tie = Tie.Weld, A = body, B = foot, At = V(0, 0.63, z * 0.42) });
            b.Wire(seat, Out.Act, foot, In.Strain, 0.95);
            b.Wire(seat, Out.Drive, foot, In.Strain, z * -0.25);
        }

        // a heavy wheel inside turns it in the air: spin one way, the frog goes the other
        int yaw = b.Set(b.Wheel(Stuff.Lead, V(0, 0.98, 0.1), 0.2, 0.06, Y), static p => p with { Mass = 30, AirCatch = 0 });
        int m2 = b.Motor(body, yaw, V(0, 0.98, 0.1), Y, 0, 120);
        b.Wire(seat, Out.Steer, m2, In.Speed, 45);
        int level = b.Gadget(Role.Level, V(0.3, 0.98, -0.3));
        b.Weld(body, level);
        b.Wire(level, Out.YawRate, m2, In.Speed, 25);
        int keel = b.Keel(V(0, 0.98, -0.35), 1400);
        b.Weld(body, keel);
        return b.Done();
    }

    /// <summary>Heavy and light by turns, long and short by turns.</summary>
    public static Blueprint Inchworm()
    {
        var b = new Bench("Inchworm", "Ride", "Two ends that take turns being heavy, and a middle that swells and shrinks. Nothing on it pushes the ground.", "Just let it go. Put things in its way.");
        int tail = b.Set(b.Box(Stuff.Wood, V(0, 0.2, -0.75), V(0.7, 0.4, 0.4)), static p => p with { Mass = 30, Holds = Holds(mass: 60), Paint = "#7ac25a" });
        int head = b.Set(b.Box(Stuff.Wood, V(0, 0.2, 0.75), V(0.7, 0.4, 0.4)), static p => p with { Mass = 30, Holds = Holds(mass: 60), Paint = "#7ac25a", Tag = "head" });
        int belly = b.Set(b.Box(Stuff.Felt, V(0, 0.42, 0), V(0.45, 0.28, 1.1)), static p => p with { Mass = 5, Holds = Holds(space: 50), Paint = "#b9e06a", AirCatch = 0.2 });
        int eyes = b.Set(b.Ball(Stuff.Wood, V(0, 0.5, 0.9), 0.14), static p => p with { Mass = 1, Paint = "#f4f2e6" });
        b.Weld(head, eyes);
        b.Add(new JoinSpec { Tie = Tie.Weld, A = belly, B = head, At = V(0, 0.36, 0.55) });
        b.Add(new JoinSpec { Tie = Tie.Weld, A = belly, B = tail, At = V(0, 0.36, -0.55) });
        int drum = b.Drum(V(0, 0.48, -0.75), 0.9);
        b.Weld(tail, drum);
        b.Wire(drum, Out.Main, belly, In.Strain, 1);
        b.Wire(drum, Out.Main, tail, In.Strain, 1, 0.25);
        b.Wire(drum, Out.Main, head, In.Strain, -1, 0.25);
        return b.Done();
    }

    /// <summary>A chain of little carts with a wave running down it.</summary>
    public static Blueprint Caterpillar()
    {
        var b = new Bench("Conga snake", "Ride", "Nine little carts whose wheels only roll. Servos bend it left and right in a wave, and that is all the engine it has.", "Drive to wriggle on or back, steer to curl.");
        const int N = 9;
        int seat = -1;
        int before = -1;
        for (int i = 0; i < N; i++)
        {
            double z = (4 - i) * 0.62;
            string paint = i % 2 == 0 ? "#e07b39" : "#f0c04a";
            int seg = b.Set(b.Box(Stuff.Wood, V(0, 0.3, z), V(0.5, 0.26, 0.5)), p => p with { Mass = 12, Paint = paint });
            foreach (double x in (ReadOnlySpan<double>)[-1, 1])
            {
                int wheel = b.Set(b.Wheel(Stuff.Rubber, V(x * 0.36, 0.18, z), 0.18, 0.1), static p => p with { Mass = 3, AirCatch = 0 });
                b.Hinge(seg, wheel, V(x * 0.36, 0.18, z), X);
            }

            if (i == 0)
            {
                seat = b.Set(b.Seat(V(0, 0.58, z)), static p => p with { Mass = 3 });
                int eyeL = b.Set(b.Ball(Stuff.Wood, V(0.15, 0.46, z + 0.24), 0.09), static p => p with { Mass = 0.5, Paint = "#f4f2e6" });
                int eyeR = b.Set(b.Ball(Stuff.Wood, V(-0.15, 0.46, z + 0.24), 0.09), static p => p with { Mass = 0.5, Paint = "#f4f2e6" });
                b.Weld(seg, seat, eyeL, eyeR);
            }
            else
            {
                int bend = b.Servo(before, seg, V(0, 0.3, z + 0.31), Y, 900, 8);
                int drum = b.Set(b.Drum(V(0, 0.48, z), 1.1), static p => p with { Mass = 0.5 });
                b.Weld(seg, drum);
                b.Wire(seat, Out.Drive, drum, In.Power);
                b.Wire(seat, Out.Steer, bend, In.Target, 0.14);
                b.Wire(drum, Out.Main, bend, In.Target, 0.42, -i / 8.0);
            }

            before = seg;
        }

        return b.Done();
    }

    /// <summary>A basket under four swelling bags.</summary>
    public static Blueprint CloudBasket()
    {
        var b = new Bench("Cloud basket", "Ride", "Four felt bags swollen until the air they push aside weighs more than they do.", "Stick up to swell and rise, down to sink. Drive and steer with the fans.");
        int basket = b.Set(b.Box(Stuff.Wood, V(0, 0.3, 0), V(1.1, 0.12, 1.4)), static p => p with { Mass = 30, Tag = "basket" });
        int seat = b.Seat(V(0, 0.52, 0.1));
        b.Weld(basket, seat);
        foreach ((double x, double z, double w, double d) in (ReadOnlySpan<(double, double, double, double)>)[(0.52, 0, 0.06, 1.4), (-0.52, 0, 0.06, 1.4), (0, 0.67, 1, 0.06), (0, -0.67, 1, 0.06)])
        {
            int wall = b.Set(b.Box(Stuff.Wood, V(x, 0.6, z), V(w, 0.5, d)), static p => p with { Mass = 4, AirCatch = 0.3 });
            b.Weld(basket, wall);
        }

        string[] paints = ["#e2574c", "#f0b23e", "#4aa3df", "#7bc96f"];
        for (int i = 0; i < 4; i++)
        {
            double x = i % 2 == 0 ? 1 : -1, z = i < 2 ? 1 : -1;
            var at = V(x * 1.35, 4.4, z * 1.35);
            int bag = b.Set(b.Ball(Stuff.Felt, at, 0.5), p => p with { Mass = 3, Holds = Holds(space: 110), Strain = 0.72, Paint = paints[i], AirCatch = 0.6 });
            b.Rope(basket, bag, V(x * 0.52, 0.85, z * 0.67), at + V(0, -0.5, 0));
            b.Wire(seat, Out.Lift, bag, In.Strain, 0.16);
        }

        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            int fan = b.Fan(V(x * 0.75, 0.6, -0.7), V(0, 0, -1), 0.3, 0, 3);
            b.Weld(basket, fan);
            b.Wire(seat, Out.Drive, fan, In.Power, 14);
            b.Wire(seat, Out.Steer, fan, In.Power, x * 7);
        }

        return b.Done();
    }

    /// <summary>An aeroplane made of planks and one fan.</summary>
    public static Blueprint PlankPlane()
    {
        var b = new Bench("Plank plane", "Ride", "Boards fly if you push them hard enough. The tail boards are on servos.", "Hold the action button, wait for speed, then ease the stick back.");
        int hull = b.Set(b.Box(Stuff.Wood, V(0, 0.7, -0.6), V(0.3, 0.3, 4)), static p => p with { Mass = 18, Paint = "#4a86c5", Tag = "hull" });
        int seat = b.Set(b.Seat(V(0, 0.98, 0.17)), static p => p with { Mass = 6 });
        int wing = b.Set(b.Box(Stuff.Cloth, V(0, 0.95, 0.35), V(6.4, 0.05, 1.05), Turn(X, -5)), static p => p with { Mass = 12, Paint = "#f2e8d0" });
        int nose = b.Set(b.Box(Stuff.Lead, V(0, 0.7, 1.55), V(0.24, 0.24, 0.2)), static p => p with { Mass = 14 });
        int fan = b.Fan(V(0, 0.75, 1.75), V(0, 0, -1), 0.55, 0, 4);
        int fin = b.Set(b.Box(Stuff.Cloth, V(0, 1.15, -2.3), V(0.04, 0.7, 0.5)), static p => p with { Mass = 1, Paint = "#4a86c5" });
        b.Weld(hull, seat, wing, nose, fan, fin);
        b.Wire(seat, Out.Act, fan, In.Power, 30);

        // the wings' ends turn a little up and down against each other, to roll it
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            int flap = b.Set(b.Box(Stuff.Cloth, V(x * 2.4, 0.9, -0.4), V(1.4, 0.04, 0.35)), static p => p with { Mass = 1, Paint = "#e2574c" });
            int s = b.Servo(wing, flap, V(x * 2.4, 0.9, -0.2), X, 160, 6);
            b.Wire(seat, Out.Steer, s, In.Target, -x * 0.35);
        }

        int tail = b.Set(b.Box(Stuff.Cloth, V(0, 0.85, -2.5), V(2.1, 0.04, 0.55)), static p => p with { Mass = 1.5, Paint = "#e2574c" });
        int up = b.Servo(hull, tail, V(0, 0.85, -2.3), X, 220, 6, 7);
        b.Wire(seat, Out.Lift, up, In.Target, 0.3);
        int level = b.Gadget(Role.Level, V(0, 0.9, -0.5), 0.1);
        b.Weld(hull, level);
        b.Wire(level, Out.PitchRate, up, In.Target, 0.2);
        b.Wire(level, Out.Pitch, up, In.Target, 0.35);
        int rudder = b.Set(b.Box(Stuff.Cloth, V(0, 1.15, -2.75), V(0.04, 0.7, 0.35)), static p => p with { Mass = 0.7, Paint = "#e2574c" });
        int yaw = b.Servo(fin, rudder, V(0, 1.15, -2.56), Y, 80, 6);
        b.Wire(seat, Out.Steer, yaw, In.Target, 0.35);
        foreach ((double x, double z) in (ReadOnlySpan<(double, double)>)[(0.6, 0.75), (-0.6, 0.75), (0, -1.9)])
        {
            double r = z > 0 ? 0.26 : 0.15;
            int leg = b.Set(b.Box(Stuff.Steel, V(x * 0.6, z > 0 ? 0.42 : 0.32, z), V(0.35, 0.05, 0.05)), static p => p with { Mass = 1.5, AirCatch = 0 });
            b.Weld(hull, leg);
            int wheel = b.Set(b.Wheel(Stuff.Rubber, V(x, r, z), r, 0.12), static p => p with { Mass = 2, AirCatch = 0.2 });
            b.Hinge(leg, wheel, V(x, r, z), X);
        }

        return b.Done();
    }

    /// <summary>Four fans, a level and some wires.</summary>
    public static Blueprint Drone()
    {
        var b = new Bench("Bumblebee", "Ride", "Four fans blowing down and a level that tells each one what to do about falling over.", "Stick up to climb. Drive and steer lean it. The buttons turn it.");
        int body = b.Set(b.Box(Stuff.Wood, V(0, 0.5, 0), V(0.8, 0.3, 1.1)), static p => p with { Mass = 40, Paint = "#f2c230" });
        int seat = b.Seat(V(0, 0.8, 0));
        int level = b.Gadget(Role.Level, V(0, 0.72, -0.4));
        b.Weld(body, seat, level);
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            foreach (double z in (ReadOnlySpan<double>)[-1, 1])
            {
                int arm = b.Set(b.Bar(Stuff.Steel, V(x * 0.3, 0.6, z * 0.4), V(x * 0.95, 0.7, z * 0.95), 0.07), static p => p with { Mass = 2, AirCatch = 0 });

                // each pair of opposite fans leans a little round the middle, so the pairs can turn it
                double twist = x * z * 0.14;
                int fan = b.Fan(V(x * 0.95, 0.76, z * 0.95), V(-z * twist, -1, x * twist), 0.42, 15.6, 3);
                b.Weld(body, arm, fan);
                b.Wire(seat, Out.Lift, fan, In.Power, 5);
                b.Wire(level, Out.Rise, fan, In.Power, -1.4);
                b.Wire(level, Out.Pitch, fan, In.Power, z * 9);
                b.Wire(level, Out.PitchRate, fan, In.Power, z * 3.2);
                b.Wire(level, Out.Roll, fan, In.Power, x * 9);
                b.Wire(level, Out.RollRate, fan, In.Power, x * 3.2);
                b.Wire(level, Out.YawRate, fan, In.Power, x * z * -1.5);
                b.Wire(seat, Out.Drive, fan, In.Power, z * -3.4);
                b.Wire(seat, Out.Steer, fan, In.Power, x * 3.4);
                b.Wire(seat, Out.Act, fan, In.Power, x * z * 2.5);
                b.Wire(seat, Out.Act2, fan, In.Power, x * z * -2.5);
            }
        }

        return b.Done();
    }

    /// <summary>Wings that are big going down and small going up.</summary>
    public static Blueprint Flapper()
    {
        var b = new Bench("Flapper", "Ride", "Wings that swell on the way down and shrink on the way up, so the air only ever loses.", "Hold the action button to flap. Drive and steer throw the weight about.");
        int body = b.Set(b.Box(Stuff.Wood, V(0, 0.55, 0), V(0.45, 0.45, 1.3)), static p => p with { Mass = 8, Paint = "#8a5fbf", Tag = "body" });
        int keel = b.Set(b.Box(Stuff.Lead, V(0, 0.18, 0), V(0.2, 0.16, 0.5)), static p => p with { Mass = 5 });
        int seat = b.Set(b.Seat(V(0, 0.92, -0.2)), static p => p with { Mass = 2 });
        int beak = b.Set(b.Box(Stuff.Wood, V(0, 0.7, 0.85), V(0.16, 0.14, 0.4)), static p => p with { Mass = 1, Paint = "#f2a03d" });
        int tail = b.Set(b.Box(Stuff.Cloth, V(0, 0.7, -1.1), V(1.1, 0.03, 0.9)), static p => p with { Mass = 1.2, Paint = "#b48fe0" });
        b.Weld(body, keel, seat, beak);
        int up = b.Servo(body, tail, V(0, 0.7, -0.68), X, 200, 8);
        b.Wire(seat, Out.Drive, up, In.Target, -0.3);
        int drum = b.Drum(V(0, 0.85, 0.5), 0.42);
        int[] wings = [0, 0];
        b.Weld(body, drum);
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            int wing = b.Set(b.Box(Stuff.Cloth, V(x * 1.25, 0.78, 0.05), V(2, 0.03, 1), Turn(X, 9)), static p => p with { Mass = 1.6, Holds = Holds(space: 80), Paint = "#d9c2f5" });
            int hinge = b.Servo(body, wing, V(x * 0.24, 0.78, 0.05), Z, 900, 14, x * 12);

            // turning +z lifts the +x wing
            b.Wire(drum, Out.Main, hinge, In.Target, x * 0.62);
            b.Wire(drum, Out.Main, wing, In.Strain, -0.65, 0.25);
            b.Wire(seat, Out.Steer, wing, In.Strain, x * 0.3);
            wings[x > 0 ? 0 : 1] = wing;
        }

        b.Wire(seat, Out.Act, drum, In.Power);

        b.Weld(body, b.Keel(V(0, 0.4, 0.4), 60));

        // the wing on the low side is a little bigger
        int level = b.Gadget(Role.Level, V(0, 0.85, 0.2), 0.1);
        b.Weld(body, level);
        b.Wire(level, Out.Pitch, up, In.Target, 0.9);
        b.Wire(level, Out.PitchRate, up, In.Target, 0.3);
        b.Wire(level, Out.Roll, wings[0], In.Strain, 1.2);
        b.Wire(level, Out.RollRate, wings[0], In.Strain, 0.3);
        b.Wire(level, Out.Roll, wings[1], In.Strain, -1.2);
        b.Wire(level, Out.RollRate, wings[1], In.Strain, -0.3);
        return b.Done();
    }

    /// <summary>A flat boat with two paddle wheels.</summary>
    public static Blueprint PaddleBoat()
    {
        var b = new Bench("Paddle boat", "Ride", "A raft, two wheels of boards, and the pond.", "Put it on the water. Steer by turning the wheels against each other.");
        int raft = b.Set(b.Box(Stuff.Wood, V(0, 0.3, 0), V(1.7, 0.4, 3.2)), static p => p with { Mass = 520, Paint = "#a9783f", Tag = "raft" });
        int seat = b.Seat(V(0, 0.7, -0.6));
        int funnel = b.Set(b.Wheel(Stuff.Steel, V(0, 1, 0.5), 0.18, 1, Y), static p => p with { Mass = 10, Paint = "#c9553d" });
        b.Weld(raft, seat, funnel);
        foreach (double x in (ReadOnlySpan<double>)[-1, 1])
        {
            var hub = V(x * 1.2, 0.62, -0.1);
            int post = b.Set(b.Box(Stuff.Wood, V(x * 0.9, 0.56, -0.1), V(0.12, 0.3, 0.2)), static p => p with { Mass = 5 });
            b.Weld(raft, post);
            int drum = b.Set(b.Wheel(Stuff.Wood, hub, 0.2, 0.4), static p => p with { Mass = 10, AirCatch = 0 });
            for (int i = 0; i < 8; i++)
            {
                Quatd q = Turn(X, i * 45);
                int board = b.Set(b.Box(Stuff.Wood, hub + q.Rotate(V(0, 0.45, 0)), V(0.5, 0.42, 0.04), q), static p => p with { Mass = 2, Paint = "#e8d9b8" });
                b.Weld(drum, board);
            }

            int motor = b.Motor(post, drum, hub, X, 0, 1400);
            b.Wire(seat, Out.Drive, motor, In.Speed, 9);
            b.Wire(seat, Out.Steer, motor, In.Speed, x * 6);
        }

        b.Clear();

        return b.Done();
    }

    /// <summary>A hook, a rope and a winch on a buggy.</summary>
    public static Blueprint GrappleCart()
    {
        var b = new Bench("Grapple cart", "Ride", "A burr on a rope, thrown by the charge it shares with the gun. It sticks to the first thing it meets.", "Action fires the burr. The second button winds you in.");
        (int frame, int seat) = Car(b, null, 200);
        int gun = b.Set(b.Box(Stuff.Copper, V(0, 1.05, 0.95), V(0.2, 0.2, 0.3), Turn(X, -32)), static p => p with { Mass = 14, Holds = Holds(charge: 100) });
        b.Weld(frame, gun);
        Vec3d aim = Turn(X, -32).Rotate(Z);
        int burr = b.Add(new PartSpec
        {
            Shape = Shape.Sphere(0.1),
            Stuff = Stuff.Copper,
            Mass = 1.5,
            At = V(0, 1.05, 0.95) + (aim * 0.32),
            Role = Role.Burr,
            Holds = Holds(charge: 100),
            AirCatch = 0,
            Paint = "#f2e05a",
            Tag = "burr",
        });
        int hold = b.Add(new JoinSpec { Tie = Tie.Weld, A = gun, B = burr, At = V(0, 1.05, 0.95) + (aim * 0.32) });
        int winch = b.Add(new JoinSpec { Tie = Tie.Winch, A = frame, B = burr, At = V(0, 0.55, 1), To = V(0, 1.05, 0.95) + (aim * 0.32), Length = 24, Min = 1.2, Max = 24, Force = 9000 });

        // both are charged the moment the button goes, then the gun lets go
        int late = b.Relay(V(0.2, 0.8, 0.3), Logic.Later, 0.06);
        b.Weld(frame, late);
        b.Wire(seat, Out.Act, gun, In.Strain, 1);
        b.Wire(seat, Out.Act, burr, In.Strain, 1);
        b.Wire(seat, Out.Act, late, In.Input);
        b.Wire(late, Out.Main, hold, In.Release);
        b.Wire(seat, Out.Act2, winch, In.Speed, -7);
        return b.Done();
    }

    /// <summary>A pole with fins and far too much fan.</summary>
    public static Blueprint Rocket()
    {
        var b = new Bench("Broomstick", "Ride", "A pole, three fins and far too much fan. What goes up has a parachute.", "Hold the action button. Let go of the action button. Press the second button.");
        int pole = b.Set(b.Wheel(Stuff.Wood, V(0, 1.7, 0), 0.16, 2.4, Y), static p => p with { Mass = 22, Paint = "#f4f2e6", Tag = "pole" });
        int tip = b.Set(b.Ball(Stuff.Lead, V(0, 2.95, 0), 0.17), static p => p with { Mass = 16, Paint = "#e2574c" });
        int seat = b.Set(b.Seat(V(0, 2.2, 0.3)), static p => p with { Mass = 3 });
        int fan = b.Fan(V(0, 0.42, 0), V(0, -1, 0), 0.34, 0, 4);
        b.Weld(pole, tip, seat, fan);
        for (int i = 0; i < 3; i++)
        {
            Quatd q = Turn(Y, i * 120);
            int fin = b.Set(b.Box(Stuff.Cloth, V(0, 0.55, 0) + q.Rotate(V(0, 0, 0.5)), V(0.04, 0.7, 0.7), q), static p => p with { Mass = 0.8, Paint = "#e2574c" });
            b.Weld(pole, fin);
        }

        b.Wire(seat, Out.Act, fan, In.Power, 50);

        // the parachute is one small cloth that swells to four times its size
        int chute = b.Set(b.Box(Stuff.Cloth, V(0, 3.35, 0), V(1, 0.03, 1)), static p => p with { Mass = 1, Holds = Holds(space: 110), Strain = -0.8, Paint = "#f0b23e" });
        foreach ((double x, double z) in (ReadOnlySpan<(double, double)>)[(1, 1), (1, -1), (-1, 1), (-1, -1)])
        {
            b.Rope(tip, chute, V(x * 0.1, 3.05, z * 0.1), V(x * 0.5, 3.35, z * 0.5), 3);
        }

        b.Wire(seat, Out.Act2, chute, In.Strain, 1.8);
        return b.Done();
    }

    /// <summary>Everything on this shelf.</summary>
    public static IEnumerable<Func<Blueprint>> All =>
        [Buggy, PocketBuggy, QuickBuggy, BigWheels, Scuttler, Strandwalker, Frog, Inchworm, Caterpillar, Spinner, Gobbler, GrappleCart, PlankPlane, Drone, Flapper, CloudBasket, Rocket, PaddleBoat];
}
