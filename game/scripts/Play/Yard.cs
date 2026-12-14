using System.Text.Json.Nodes;
using Koto.Core.Ecs;
using Koto.Math;
using Koto.Physics;
using Koto.Runtime;
using Koto.Runtime.Input;

namespace BeforeTheSky.Play;

/// <summary>What a thing in the yard is made of, for how it looks and what it weighs.</summary>
public enum YardStuff
{
    /// <summary>Stone: heavy, takes every channel in full.</summary>
    Stone,

    /// <summary>Timber: light and brittle.</summary>
    Wood,

    /// <summary>Steel: yields before it breaks, so it bends and stays bent.</summary>
    Steel,

    /// <summary>Glass: holds, then snaps.</summary>
    Glass,

    /// <summary>Felt: soft, takes size in full.</summary>
    Felt,

    /// <summary>Copper: takes charge in full.</summary>
    Copper,

    /// <summary>A lamp's head.</summary>
    Lamp,

    /// <summary>A post or a stand: fixed, part of the yard.</summary>
    Post,
}

/// <summary>A lamp: a clamped stone that holds one channel, with a line the player aims.</summary>
public sealed class YardLamp
{
    /// <summary>Its head, the body the line comes out of.</summary>
    public required Body Head { get; init; }

    /// <summary>Its line.</summary>
    public required FieldLine Line { get; init; }

    /// <summary>The channel it holds.</summary>
    public required Channel Holds { get; init; }

    /// <summary>What the player calls it.</summary>
    public required string Name { get; init; }

    /// <summary>How far its clamp is turned: −1 squeezed, 0 at rest, +1 stretched.</summary>
    public double Strain { get; set; }

    /// <summary>Which way it points, radians about the vertical: 0 is away from the player.</summary>
    public double Yaw { get; set; }

    /// <summary>How far it tips up, radians.</summary>
    public double Pitch { get; set; }

    /// <summary>The way its line points in the world (unit).</summary>
    public Vec3d Aim => Head.Rotation.Rotate(Line.Axis);
}

/// <summary>
/// A yard being played: the physics world, its lamps and set pieces, and which lamp the player holds.
/// </summary>
public sealed class YardSession
{
    /// <summary>The physics world.</summary>
    public required PhysicsWorld W { get; init; }

    /// <summary>The lamps, left to right.</summary>
    public List<YardLamp> Lamps { get; } = [];

    /// <summary>What each body is made of, by body id.</summary>
    public Dictionary<int, YardStuff> Stuff { get; } = [];

    /// <summary>The lamp the player holds.</summary>
    public int Selected { get; set; }

    /// <summary>The steel shelf: its first weld is the one to its post.</summary>
    public Beam? SteelShelf { get; set; }

    /// <summary>The glass shelf.</summary>
    public Beam? GlassShelf { get; set; }

    /// <summary>The boulder in front of the mass lamp.</summary>
    public Body? Boulder { get; set; }

    /// <summary>The felt block in front of the space lamp.</summary>
    public Body? Block { get; set; }

    /// <summary>The bob that swings in front of the time lamp.</summary>
    public Body? Bob { get; set; }

    /// <summary>The copper crate on the charged plate.</summary>
    public Body? Floater { get; set; }

    /// <summary>The charged floor plate.</summary>
    public Body? Plate { get; set; }

    /// <summary>Bodies that get no label: the segments of the shelves.</summary>
    public HashSet<int> Quiet { get; } = [];

    /// <summary>Crates dropped so far.</summary>
    public int Drops { get; set; }

    /// <summary>Yards built in this session (the first is 1).</summary>
    public int Builds { get; set; } = 1;

    /// <summary>The last thing that happened, for the HUD.</summary>
    public string Note { get; set; } = "";

    /// <summary>The lamp held now.</summary>
    public YardLamp Held => Lamps[Selected];
}

/// <summary>
/// The contraptions yard on an entity: a small world of set pieces for the energy-field layer and material strength,
/// with four lamps the player aims. In a scene: <c>"Yard": { "seed": 1 }</c>.
/// </summary>
/// <param name="Seed">Kept for the scene's record; the yard has no chance in it.</param>
/// <param name="Live">The running session, made on the first tick.</param>
public readonly record struct Yard(int Seed, YardSession? Live)
{
    /// <summary>From a scene's JSON.</summary>
    /// <param name="o">The JSON.</param>
    public static Yard Read(JsonObject o) => new((int)Json.Num(o["seed"], 1), null);

    /// <summary>To JSON: the seed, and while playing a summary with the world's hash (so the state hash follows it).</summary>
    /// <param name="y">The component.</param>
    public static JsonObject Write(Yard y)
    {
        var o = new JsonObject { ["seed"] = y.Seed };
        if (y.Live is YardSession s)
        {
            var lamps = new JsonArray();
            foreach (YardLamp l in s.Lamps)
            {
                lamps.Add((JsonNode)new JsonObject
                {
                    ["strain"] = System.Math.Round(l.Strain, 4),
                    ["yaw"] = System.Math.Round(l.Yaw, 4),
                    ["on"] = l.Line.Power > 0,
                    ["confined"] = l.Line.Confined,
                });
            }

            o["run"] = new JsonObject
            {
                ["build"] = s.Builds,
                ["tick"] = s.W.Tick,
                ["hash"] = s.W.Hash().ToString("x16", System.Globalization.CultureInfo.InvariantCulture),
                ["selected"] = s.Selected,
                ["drops"] = s.Drops,
                ["lamps"] = lamps,
            };
        }

        return o;
    }
}

/// <summary>
/// Plays the yard: builds it on the first tick, turns the player's input into what a hand can do to a lamp (pick it,
/// turn it, tighten or ease its clamp, open or shut its line, narrow it), and steps the physics.
/// </summary>
public sealed class YardSystem : ISystem
{
    /// <summary>How fast a clamp turns, in strain per second.</summary>
    public const double ClampRate = 1.2;

    /// <summary>How fast a lamp turns, radians per second.</summary>
    public const double TurnRate = 1.1;

    /// <summary>
    /// What each lamp holds, in units. Tuned for play: at this much an open line across the yard changes a thing by
    /// about a half, and a confined one by more than ten times.
    /// </summary>
    public const double LampHolds = 120;

    /// <summary>The shove a hand gives whatever the held lamp's line is on, newton seconds.</summary>
    public const double Shove = 150;

    // plain materials: numbers only, no setting names
    private static readonly PhysMaterial StoneMat = new(2600, StaticFriction: 0.7, DynamicFriction: 0.6, FieldResponse: 1);
    private static readonly PhysMaterial WoodMat = new(600, Break: 4e7, StaticFriction: 0.6, DynamicFriction: 0.5, FieldResponse: 1, TakeMass: 0.5, TakeSpace: 0.6);
    private static readonly PhysMaterial SteelMat = new(7850, Yield: 2.5e8, Break: 4e8, FieldResponse: 1, TakeSpace: 0.3, Stretch: 0.2);
    private static readonly PhysMaterial GlassMat = new(2500, Break: 5e7, FieldResponse: 1, TakeMass: 0.5, TakeSpace: 0.2, Hold: 0.1);
    private static readonly PhysMaterial FeltMat = new(300, StaticFriction: 0.8, DynamicFriction: 0.7, FieldResponse: 1, TakeMass: 0.3, Hold: 2);
    private static readonly PhysMaterial CopperMat = new(8900, FieldResponse: 1, TakeSpace: 0.4);
    private static readonly PhysMaterial PostMat = new(2600);

    /// <inheritdoc/>
    public void Tick(World world, in TickContext tick)
    {
        InputState input = tick.Input;
        double dt = tick.Dt;
        world.Query((Entity _, ref Yard y) =>
        {
            YardSession s = y.Live ?? Build(1);
            if (input.Pressed("restart"))
            {
                s = Build(s.Builds + 1);
            }

            y = y with { Live = s };
            Hand(s, input, dt);
            s.W.Step();
            Watch(s);
        });
    }

    /// <summary>What the player's hand does this tick.</summary>
    /// <param name="s">The session.</param>
    /// <param name="input">The tick's input.</param>
    /// <param name="dt">Seconds.</param>
    public static void Hand(YardSession s, InputState input, double dt)
    {
        if (input.Pressed("time"))
        {
            s.Selected = (s.Selected + 1) % s.Lamps.Count;
        }

        if (input.Pressed("space"))
        {
            s.Selected = (s.Selected + s.Lamps.Count - 1) % s.Lamps.Count;
        }

        YardLamp lamp = s.Held;
        double turn = Dead(input.Axis("steer"), 0.15);
        if (turn == 0)
        {
            turn = System.Math.Sign(input.Axis("steer_keys"));
        }

        lamp.Yaw = System.Math.Clamp(lamp.Yaw + (turn * TurnRate * dt), -1.4, 1.4);
        lamp.Pitch = System.Math.Clamp(lamp.Pitch + (Dead(input.Axis("pitch"), 0.2) * TurnRate * dt), -0.5, 0.9);
        lamp.Head.Rotation = Turned(lamp.Yaw, lamp.Pitch);

        // the clamp: the triggers (or W and S) stretch and squeeze; B lets it spring back to rest
        double wind = input.Axis("drive") - input.Axis("brake");
        if (input.Pressed("fold"))
        {
            lamp.Strain = 0;
        }
        else if (wind != 0)
        {
            lamp.Strain = System.Math.Clamp(lamp.Strain + (wind * ClampRate * dt), -1, 1);
        }

        s.W.Energy.Clamp(lamp.Head, lamp.Strain);

        if (input.Pressed("hop"))
        {
            lamp.Line.Power = lamp.Line.Power > 0 ? 0 : 1;
            s.Note = $"{lamp.Name}: line {(lamp.Line.Power > 0 ? "open" : "shut")}";
        }

        if (input.Pressed("boost"))
        {
            lamp.Line.Confined = !lamp.Line.Confined;
            s.Note = $"{lamp.Name}: {(lamp.Line.Confined ? "narrowed to a channel" : "opened to a cone")}";
        }

        if (input.Pressed("arc"))
        {
            // a shove along the line on whatever it reaches: the same push every time, so a lighter thing goes further
            Vec3d along = lamp.Aim;
            var flat = new Vec3d(along.X, 0, along.Z);
            double len = QMath.Len(flat);
            int n = 0;
            foreach (Body b in s.W.Bodies)
            {
                if (b.InvMass > 0 && len > 1e-6 && s.W.Energy.Covers(lamp.Line, b, out _))
                {
                    b.Force += flat * (Shove / dt / len);
                    n++;
                }
            }

            s.Note = n > 0 ? $"shoved {n} thing{(n == 1 ? "" : "s")} with {Shove:F0} N s" : "nothing along the lamp to shove";
        }

        if (input.Pressed("upheaval"))
        {
            Drop(s, s.SteelShelf, s.Drops % 2 == 0 ? YardStuff.Wood : YardStuff.Steel);
        }

        if (input.Pressed("overdrive"))
        {
            Drop(s, s.GlassShelf, s.Drops % 2 == 0 ? YardStuff.Wood : YardStuff.Steel);
        }
    }

    /// <summary>Set a crate down on the end of a shelf.</summary>
    /// <param name="s">The session.</param>
    /// <param name="shelf">The shelf.</param>
    /// <param name="stuff">Wood (about 5 kg) or steel (about 63 kg).</param>
    public static Body? Drop(YardSession s, Beam? shelf, YardStuff stuff)
    {
        if (shelf is null)
        {
            return null;
        }

        Body end = shelf.Segments[^1];
        var at = new Vec3d(end.Position.X, end.Position.Y + 0.25 + (0.25 * (s.Drops % 3)), end.Position.Z);
        Body crate = Add(s, Shape.Box(new Vec3d(0.1, 0.1, 0.1)), at, stuff);
        s.Drops++;
        s.Note = $"a {(stuff == YardStuff.Steel ? "steel" : "wooden")} crate of {crate.Mass:F0} kg set on the shelf";
        return crate;
    }

    /// <summary>A fresh yard.</summary>
    /// <param name="builds">Which build this is, from 1.</param>
    public static YardSession Build(int builds)
    {
        var w = new PhysicsWorld(new PhysicsSettings { Sleep = false });
        w.SetLand(new Land(64, 64, 1, -32, -32, -20, (18, 1), (2, 2)));
        var s = new YardSession { W = w, Builds = builds, Note = "pick a lamp, wind its clamp, open its line" };

        // four lamps in a row nearest the player, each facing a set piece
        Lamp(s, "Weight lamp", Channel.Mass, -6);
        Lamp(s, "Size lamp", Channel.Space, -2);
        Lamp(s, "Clock lamp", Channel.Time, 2);
        Lamp(s, "Charge lamp", Channel.Charge, 6);

        // weight: a boulder too heavy to shove far
        s.Boulder = Add(s, Shape.Sphere(0.45), new Vec3d(-6, 0.45, 0), YardStuff.Stone, 500);

        // size: a felt block between two glass posts, and an iron and a wooden crate beside it
        s.Block = Add(s, Shape.Box(new Vec3d(0.25, 0.25, 0.25)), new Vec3d(-2, 0.25, 0), YardStuff.Felt);
        foreach (double side in (ReadOnlySpan<double>)[-1, 1])
        {
            Body post = Add(s, Shape.Box(new Vec3d(0.04, 0.4, 0.15)), new Vec3d(-2 + (side * 0.3), 0.4, 0), YardStuff.Glass);
            Structure.Weld(w, post, null, new Vec3d(-2 + (side * 0.3), 0, 0), 0.3, 0.02, 0.1);
        }

        Add(s, Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(-3.2, 0.2, -1), YardStuff.Steel);
        Add(s, Shape.Box(new Vec3d(0.2, 0.2, 0.2)), new Vec3d(-0.8, 0.2, -1), YardStuff.Wood);

        // clock: a bob on a rope, swinging across the lamp's line
        Fixed(s, Shape.Box(new Vec3d(0.06, 2.1, 0.06)), new Vec3d(2, 2.1, -0.6));
        Fixed(s, Shape.Box(new Vec3d(0.06, 0.06, 0.36)), new Vec3d(2, 4.2, -0.3));
        s.Bob = Add(s, Shape.Sphere(0.2), new Vec3d(3.3, 1.9, 0), YardStuff.Stone);
        w.AddJoint(JointKind.Rope, s.Bob, null, Vec3d.Zero, new Vec3d(2, 4.2, 0));

        // charge: a charged floor plate with a copper crate resting on it
        s.Plate = Fixed(s, Shape.Box(new Vec3d(0.5, 0.05, 0.5)), new Vec3d(6, 0.05, 0), YardStuff.Copper, CopperMat);
        w.Energy.Infuse(w.Energy.AddSource(60), s.Plate, Channel.Charge, 60);
        w.Energy.Clamp(s.Plate, 1);
        s.Floater = Add(s, Shape.Box(new Vec3d(0.15, 0.15, 0.15)), new Vec3d(6, 0.26, 0), YardStuff.Copper, 20);
        s.Floater.DragArea = 40;

        // like charges give no rest to the side, so the crate rides a rod: it can only rise and fall, as far as the rod's top
        Joint rod = w.Connect(JointKind.Slider, s.Floater, null, s.Floater.Position, Vec3d.Up);
        rod.SlideMin = -2.5;
        rod.SlideMax = 0.05;

        // strength: a steel shelf and a glass shelf on a post at the back of the yard
        Fixed(s, Shape.Box(new Vec3d(0.1, 1.1, 0.3)), new Vec3d(0, 1.1, -5));
        s.SteelShelf = Shelf(s, new Vec3d(0.1, 2, -5), 1, YardStuff.Steel);
        s.GlassShelf = Shelf(s, new Vec3d(-0.1, 2, -5), -1, YardStuff.Glass);
        return s;
    }

    private static void Lamp(YardSession s, string name, Channel holds, double x)
    {
        Fixed(s, Shape.Box(new Vec3d(0.06, 0.5, 0.06)), new Vec3d(x, 0.5, 6));
        Body head = s.W.AddStatic(Shape.Box(new Vec3d(0.18, 0.18, 0.18)), new Vec3d(x, 1.2, 6), StoneMat);
        s.Stuff[head.Id] = YardStuff.Lamp;
        double[] amounts = new double[4];
        amounts[(int)holds] = LampHolds;
        s.W.Energy.Infuse(s.W.Energy.AddSource(amounts), head, holds, LampHolds);
        FieldLine line = s.W.Energy.Aim(head, new Vec3d(0, 0, -1));
        line.Power = 0;
        s.Lamps.Add(new YardLamp { Head = head, Line = line, Holds = holds, Name = name });
    }

    private static Beam Shelf(YardSession s, Vec3d from, double way, YardStuff stuff)
    {
        PhysMaterial m = Mat(stuff);
        Beam b = Structure.Beam(s.W, from, from + new Vec3d(way * 1.2, 0, 0), 0.4, 0.005, 4, m);
        foreach (Body seg in b.Segments)
        {
            s.Stuff[seg.Id] = stuff;
            s.Quiet.Add(seg.Id);
        }

        Joint root = Structure.Weld(s.W, b.Segments[0], null, from, 0.4, 0.005, 0.3);
        return b with { Welds = [root, .. b.Welds] };
    }

    private static Body Add(YardSession s, Shape shape, Vec3d at, YardStuff stuff, double? mass = null)
    {
        Body b = s.W.AddBody(shape, at, Mat(stuff), mass);
        s.Stuff[b.Id] = stuff;
        return b;
    }

    private static Body Fixed(YardSession s, Shape shape, Vec3d at, YardStuff stuff = YardStuff.Post, PhysMaterial? material = null)
    {
        Body b = s.W.AddStatic(shape, at, material ?? PostMat);
        s.Stuff[b.Id] = stuff;
        return b;
    }

    private static PhysMaterial Mat(YardStuff stuff) => stuff switch
    {
        YardStuff.Wood => WoodMat,
        YardStuff.Steel => SteelMat,
        YardStuff.Glass => GlassMat,
        YardStuff.Felt => FeltMat,
        YardStuff.Copper => CopperMat,
        YardStuff.Post => PostMat,
        _ => StoneMat,
    };

    /// <summary>Note what broke or gave this tick, for the HUD.</summary>
    private static void Watch(YardSession s)
    {
        if (s.W.BrokenLastTick.Count > 0)
        {
            Joint j = s.W.BrokenLastTick[0];
            s.Note = j.PlasticTurn > 0 ? "bent too far: it broke" : "it snapped";
        }
        else if (s.W.YieldedLastTick.Count > 0 && s.SteelShelf is Beam shelf && shelf.Bend > 0.02)
        {
            s.Note = $"the steel shelf is bent {shelf.Bend * 180 / System.Math.PI:F0} degrees, for good";
        }
    }

    private static Quatd Turned(double yaw, double pitch)
    {
        // yaw about the vertical, then tip up about the lamp's own side axis; at rest the line points along −z
        double cy = KMath.Cos(yaw / 2), sy = KMath.Sin(yaw / 2), cp = KMath.Cos(pitch / 2), sp = KMath.Sin(pitch / 2);
        var qy = new Quatd(0, -sy, 0, cy);
        var qp = new Quatd(sp, 0, 0, cp);
        return QMath.Mul(qy, qp);
    }

    private static double Dead(double v, double zone) => System.Math.Abs(v) > zone ? v : 0;
}
