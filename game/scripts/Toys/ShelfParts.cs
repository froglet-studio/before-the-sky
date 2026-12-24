using Koto.Math;
using Koto.Physics;
using static BeforeTheSky.Toys.Bench;

namespace BeforeTheSky.Toys;

/// <summary>Single parts to build with, and things that ask to be knocked down.</summary>
public static class ShelfParts
{
    private static readonly Vec3d X = Vec3d.Right, Y = Vec3d.Up, Z = Vec3d.Forward;

    private static Func<Blueprint> One(string name, string blurb, PartSpec part, string tip = "") => () =>
    {
        var b = new Bench(name, "Parts", blurb, tip);
        b.Add(part);
        return b.Print;
    };

    private static PartSpec Box(Stuff s, double x, double y, double z, double? mass = null) =>
        new() { Shape = Shape.Box(new Vec3d(x / 2, y / 2, z / 2)), Stuff = s, Mass = mass, At = V(0, y / 2, 0) };

    private static PartSpec Round(Stuff s, double r, double wide, double? mass = null) =>
        new() { Shape = Shape.Cylinder(r, wide / 2), Stuff = s, Mass = mass, At = V(0, r, 0) };

    private static PartSpec Small(Role role, string paint, double size = 0.2) =>
        new() { Shape = Shape.Box(new Vec3d(size / 2, size / 2, size / 2)), Stuff = Stuff.Wood, Mass = 2, Role = role, At = V(0, size / 2, 0), Paint = paint, AirCatch = 0 };

    private static PartSpec Lamp(double[] holds, string paint) => new()
    {
        Shape = Shape.Box(new Vec3d(0.14, 0.14, 0.2)),
        Stuff = Stuff.Lead,
        Mass = 12,
        At = V(0, 0.14, 0),
        Role = Role.Lamp,
        Holds = holds,
        Strain = 1,
        Power = 1,
        Paint = paint,
        AirCatch = 0,
    };

    /// <summary>A wheel on its own motor, driven by a wire or by nothing at all.</summary>
    public static Blueprint MotorWheel()
    {
        var b = new Bench("Motor wheel", "Parts", "A wheel on a motor on a block. It turns all the time; stick the block to something.", "Wire a seat to the block to drive it.");
        int block = b.Set(b.Box(Stuff.Steel, V(0, 0.35, 0), V(0.2, 0.2, 0.2)), static p => p with { Mass = 8 });
        int wheel = b.Set(b.Wheel(Stuff.Rubber, V(0.24, 0.35, 0), 0.35, 0.18), static p => p with { Mass = 8, AirCatch = 0.2 });
        b.Motor(block, wheel, V(0.24, 0.35, 0), X, 7, 260);
        return b.Print;
    }

    /// <summary>A block that slides in and out of another.</summary>
    public static Blueprint PistonPair()
    {
        var b = new Bench("Piston", "Parts", "A rod that slides out of a sleeve and back, on a drum.", "Cut the drum's wire and put a pad on it instead.");
        int sleeve = b.Set(b.Box(Stuff.Steel, V(0, 0.15, 0), V(0.3, 0.3, 0.7)), static p => p with { Mass = 25 });
        int rod = b.Set(b.Box(Stuff.Steel, V(0, 0.15, 0.3), V(0.16, 0.16, 0.8)), static p => p with { Mass = 6 });
        int drum = b.Drum(V(0, 0.38, -0.2), 1.6);
        b.Weld(sleeve, drum);
        int push = b.Piston(sleeve, rod, V(0, 0.15, 0.3), Z, 6000, 4, 0, 0.8);
        b.Wire(drum, Out.Main, push, In.Target, 0.8);
        return b.Done();
    }

    /// <summary>The single parts.</summary>
    public static IEnumerable<Func<Blueprint>> All =>
    [
        One("Plank", "A light board. Flat things catch the air.", Box(Stuff.Wood, 0.5, 0.06, 2.4) with { Paint = "#d9c79a" }),
        One("Beam", "A long timber.", Box(Stuff.Wood, 0.16, 0.16, 3) with { Paint = "#a9783f" }),
        One("Steel bar", "Heavy for its size.", Box(Stuff.Steel, 0.1, 0.1, 2)),
        One("Crate", "A wooden box.", Box(Stuff.Wood, 0.6, 0.6, 0.6, 30)),
        One("Stone block", "Heavy. Good at staying put.", Box(Stuff.Stone, 0.8, 0.5, 0.8)),
        One("Glass pane", "It breaks. That is the point of it.", Box(Stuff.Glass, 1.2, 1.2, 0.05) with { Role = Role.Fragile, Paint = "#bfe6ea" }),
        One("Sail", "Cloth on a frame. Give it wind.", Box(Stuff.Cloth, 1.6, 0.03, 1.6) with { Paint = "#f4f2e6" }),
        One("Ice block", "Slides.", Box(Stuff.Ice, 0.7, 0.4, 0.7) with { Paint = "#cfe8ff" }),
        One("Wheel", "Stick it on with a hinge to roll, or a motor to drive.", Round(Stuff.Rubber, 0.35, 0.18, 10) with { Paint = "#3b3f4a" }),
        One("Tractor wheel", "The same, more so.", Round(Stuff.Rubber, 1.1, 0.3, 50) with { Paint = "#3b3f4a" }),
        One("Log", "Rolls one way and not the other.", Round(Stuff.Wood, 0.25, 2, 60) with { Paint = "#a9783f" }),
        MotorWheel,
        PistonPair,
        One("Rubber ball", "Bounces.", new PartSpec { Shape = Shape.Sphere(0.25), Stuff = Stuff.Rubber, Mass = 3, At = V(0, 0.25, 0), Paint = "#e2574c", Bounce = 0.85 }),
        One("Stone ball", "Does not.", new PartSpec { Shape = Shape.Sphere(0.35), Stuff = Stuff.Stone, At = V(0, 0.35, 0), Paint = "#9a948a" }),
        One("Balloon", "Felt that holds size, wound out until it floats. Hang things from it.", new PartSpec { Shape = Shape.Sphere(0.4), Stuff = Stuff.Felt, Mass = 2.4, At = V(0, 1.6, 0), Holds = Holds(space: 110), Strain = 0.85, Paint = "#e2574c", AirCatch = 0.6 }, "Squeeze its clamp and it sinks."),
        One("Swelling block", "Felt that holds size, at rest. Wind it.", Box(Stuff.Felt, 0.5, 0.5, 0.5, 6) with { Holds = Holds(space: 90), Paint = "#5fd68a" }, "Wind it out, or run a wire to it from a drum."),
        One("Heavy heart", "Lead that holds weight, at rest. Wind it.", Box(Stuff.Lead, 0.3, 0.3, 0.3, 20) with { Holds = Holds(mass: 90), Paint = "#f2b441" }, "Wound right out it pulls things in."),
        One("Hurry stone", "Glass that holds time, at rest. Wind it.", Box(Stuff.Glass, 0.3, 0.3, 0.3, 6) with { Holds = Holds(time: 90), Paint = "#b58cff" }, "Stuck to a drum it hurries the drum too."),
        One("Spark block", "Copper that holds charge, at rest. Like kinds push, unlike kinds pull.", Box(Stuff.Copper, 0.3, 0.3, 0.3, 15) with { Holds = Holds(charge: 120), Paint = "#4fb8ff" }, "You will want two."),
        One("Fan", "Blows one way and is pushed the other.", new PartSpec { Shape = Shape.Cylinder(0.45, 0.08), Stuff = Stuff.Wood, Mass = 5, At = V(0, 0.08, 0), Turn = PointX(Vec3d.Up), Role = Role.Fan, Power = 14, Paint = "#7bc96f", AirCatch = 0.2 }, "Fourteen metres a second lifts about its own weight."),
        One("Weight lamp", "A line that makes things heavy, or light when squeezed.", Lamp(Holds(mass: 70), "#f2b441")),
        One("Size lamp", "A line that makes things grow, or shrink when squeezed.", Lamp(Holds(space: 90), "#5fd68a")),
        One("Clock lamp", "A line that hurries things, or slows them when squeezed.", Lamp(Holds(time: 120), "#b58cff")),
        One("Mirror", "Turns a line aside.", Box(Stuff.Glass, 0.8, 0.8, 0.06, 10) with { Role = Role.Mirror, Paint = "#e8f4ff" }),
        One("Seat", "Sit in it: your sticks and buttons come out of its wires.", Small(Role.Seat, "#e8b04a", 0.3)),
        One("Button", "A pad: on while something presses it.", Box(Stuff.Steel, 0.6, 0.1, 0.6, 12) with { Role = Role.Pad, Paint = "#d84a5a" }),
        One("Eye", "On while it sees something.", Small(Role.Eye, "#f4f2e6")),
        One("Drum", "Goes round and round, forever, up and down.", Small(Role.Drum, "#d86a4a") with { Period = 1.2 }),
        One("Switch", "Changes over each time it is told.", Small(Role.Relay, "#5a7fd8") with { Logic = Logic.Toggle }),
        One("Not", "On when it is not told.", Small(Role.Relay, "#8a5fbf") with { Logic = Logic.Not }),
        One("Wait", "Passes it on, a second late.", Small(Role.Relay, "#4aa3a0") with { Logic = Logic.Later, Period = 1 }),
        One("Keel", "Holds whatever it is stuck to upright.", Small(Role.Keel, "#7fd8c8") with { Power = 900 }, "The secret of every walking machine."),
        One("Popper", "Bursts when it is told to, or hit.", Small(Role.Popper, "#e2574c", 0.24)),
        One("Burr", "Sticks to the first thing it touches, for good.", new PartSpec { Shape = Shape.Sphere(0.12), Stuff = Stuff.Wood, Mass = 1.5, At = V(0, 0.4, 0), Role = Role.Burr, Paint = "#f2e05a" }),
        One("Bell", "Rings. Wires hear it.", new PartSpec { Shape = Shape.Cylinder(0.25, 0.25), Turn = PointX(Vec3d.Up), Stuff = Stuff.Steel, Mass = 10, At = V(0, 0.25, 0), Role = Role.Bell, Paint = "#f2c230" }),
        One("Critter", "A passenger. Hops when it is bored.", new PartSpec { Shape = Shape.Sphere(0.2), Stuff = Stuff.Rubber, Mass = 5, At = V(0, 0.2, 0), Role = Role.Critter, Paint = "#f7c9d4", AirCatch = 0.6 }),
    ];

    /// <summary>Panes on panes.</summary>
    public static Blueprint GlassTower()
    {
        var b = new Bench("Glass tower", "Smash", "Six floors of glass, held up by glass.", "You know what to do.");
        double y = 0;
        for (int f = 0; f < 6; f++)
        {
            foreach ((double x, double z) in (ReadOnlySpan<(double, double)>)[(1, 1), (1, -1), (-1, 1), (-1, -1)])
            {
                b.Set(b.Box(Stuff.Glass, V(x * 0.55, y + 0.4, z * 0.55), V(0.14, 0.8, 0.14)), static p => p with { Role = Role.Fragile, Paint = "#a8dadc" });
            }

            b.Set(b.Box(Stuff.Glass, V(0, y + 0.83, 0), V(1.5, 0.06, 1.5)), static p => p with { Role = Role.Fragile, Paint = "#cfeef0", Tag = "floor" });
            y += 0.86;
        }

        return b.Print;
    }

    /// <summary>Crates in a heap.</summary>
    public static Blueprint CrateWall()
    {
        var b = new Bench("Crate wall", "Smash", "Twenty-one crates, not stuck to each other.", "Drive through it.");
        for (int row = 0; row < 6; row++)
        {
            for (int i = 0; i < 6 - row; i++)
            {
                int n = row + i;
                b.Set(b.Box(Stuff.Wood, V((i - ((5 - row) / 2.0)) * 0.62, 0.3 + (row * 0.6), 0), V(0.6, 0.6, 0.6)), p => p with { Mass = 12, Paint = n % 2 == 0 ? "#c9964f" : "#b07f3c" });
            }
        }

        return b.Print;
    }

    /// <summary>Ten pins.</summary>
    public static Blueprint Skittles()
    {
        var b = new Bench("Skittles", "Smash", "Ten pins. The ball is your business.", "A heavy ball in a trebuchet counts.");
        for (int row = 0; row < 4; row++)
        {
            for (int i = 0; i <= row; i++)
            {
                b.Set(b.Wheel(Stuff.Wood, V((i - (row / 2.0)) * 0.7, 0.45, row * 0.62), 0.13, 0.9, Y), static p => p with { Mass = 3, Paint = "#f4f2e6", Tag = "pin" });
            }
        }

        return b.Print;
    }

    /// <summary>One popper makes many.</summary>
    public static Blueprint PopperField()
    {
        var b = new Bench("Popper patch", "Smash", "Twenty poppers, close enough to set each other off, and some critters who were told it was safe.", "Poke one.");
        for (int i = 0; i < 20; i++)
        {
            double x = ((i % 5) - 2) * 0.85, z = ((i / 5) - 1.5) * 0.85;
            string paint = i % 2 == 0 ? "#e2574c" : "#f0843e";
            b.Set(b.Gadget(Role.Popper, V(x, 0.12, z), 0.24), p => p with { Paint = paint });
        }

        for (int i = 0; i < 6; i++)
        {
            b.Set(b.Critter(V((i - 2.5) * 0.8, 0.2, 2.2)), static p => p with { Clear = 0 });
        }

        return b.Print;
    }

    /// <summary>Weighty, balanced, doomed.</summary>
    public static Blueprint StoneArch()
    {
        var b = new Bench("Stone ring", "Smash", "Five doorways of stone, standing by their own weight.", "It has stood for thousands of years.");
        for (int i = 0; i < 5; i++)
        {
            Quatd q = Turn(Y, i * 72);
            foreach (double s in (ReadOnlySpan<double>)[-1, 1])
            {
                b.Box(Stuff.Stone, q.Rotate(V(s * 0.75, 1, 3)), V(0.5, 2, 0.4), q);
            }

            b.Box(Stuff.Stone, q.Rotate(V(0, 2.18, 3)), V(2.3, 0.36, 0.46), q);
        }

        return b.Print;
    }

    /// <summary>The things to smash.</summary>
    public static IEnumerable<Func<Blueprint>> Smash => [GlassTower, CrateWall, Skittles, PopperField, StoneArch];
}
