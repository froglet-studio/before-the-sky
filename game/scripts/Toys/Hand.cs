using Koto.Math;
using Koto.Physics;

namespace BeforeTheSky.Toys;

/// <summary>What the player's hands did since the last tick. Buttons that end in Now were pressed this tick.</summary>
public readonly record struct Hands
{
    /// <summary>The left stick, right and up.</summary>
    public (double X, double Y) Move { get; init; }

    /// <summary>The right stick, right and up.</summary>
    public (double X, double Y) Look { get; init; }

    /// <summary>The right trigger.</summary>
    public double Up { get; init; }

    /// <summary>The left trigger.</summary>
    public double Down { get; init; }

    /// <summary>A, held.</summary>
    public bool A { get; init; }

    /// <summary>X, held.</summary>
    public bool X { get; init; }

    /// <summary>A pressed.</summary>
    public bool ANow { get; init; }

    /// <summary>B pressed.</summary>
    public bool BNow { get; init; }

    /// <summary>X pressed.</summary>
    public bool XNow { get; init; }

    /// <summary>Y pressed.</summary>
    public bool YNow { get; init; }

    /// <summary>The left bumper pressed.</summary>
    public bool LbNow { get; init; }

    /// <summary>The right bumper pressed.</summary>
    public bool RbNow { get; init; }

    /// <summary>The d-pad, held: right is +x, up is +y.</summary>
    public (int X, int Y) Pad { get; init; }

    /// <summary>The d-pad, pressed this tick.</summary>
    public (int X, int Y) PadNow { get; init; }

    /// <summary>The left stick clicked.</summary>
    public bool L3Now { get; init; }

    /// <summary>The right stick clicked.</summary>
    public bool R3Now { get; init; }

    /// <summary>Back pressed.</summary>
    public bool BackNow { get; init; }
}

/// <summary>One thing on a shelf.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Blurb">What it is.</param>
/// <param name="Try">What to try.</param>
/// <param name="Make">Its blueprint; null for something the shelf does instead.</param>
/// <param name="Do">What picking it does, when it is not a contraption.</param>
public sealed record Item(string Name, string Blurb, string Try, Func<Blueprint>? Make, Action<Hand>? Do = null);

/// <summary>A shelf.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Items">What stands on it.</param>
public sealed record Shelf(string Name, List<Item> Items);

/// <summary>
/// The player in the toybox: where they float, what they hold, the shelves they take it from, and the seat they sit in.
/// It turns what the hands do into what happens in a <see cref="ToyWorld"/>, and knows nothing of pads or drawing.
/// </summary>
public sealed class Hand
{
    /// <summary>How many things a shelf shows in one column.</summary>
    public const int Rows = 13;

    private const double Dt = 1 / 120.0;

    private static readonly Tie[] Sticking = [Tie.Weld, Tie.Hinge, Tie.Motor, Tie.Spring, Tie.Rope, Tie.Ball, Tie.Servo, Tie.Piston, Tie.Winch];

    private readonly List<List<Piece>> put = [];
    private readonly List<Happening> story = [];
    private double budget;
    private double seatFar = 7;
    private double lookIdle;
    private (int X, int Y) navWas;
    private double navHeld;
    private Quatd grip = Quatd.Identity;
    private Piece? root;
    private int saves;
    private int noteAge;

    /// <summary>A hand in a fresh playground.</summary>
    /// <param name="open">Whether to set out the first few toys.</param>
    public Hand(bool open = true)
    {
        World = Playground.Open();
        Shelves =
        [
            Of("Ride", ShelfRiders.All), Of("Throw", ShelfThrowers.All), Of("Marvel", ShelfMarvels.All), Of("Smash", ShelfParts.Smash),
            Of("Parts", ShelfParts.All), new Shelf("Dares", [.. Dares.All.Select(static d => new Item(d.Name, d.Ask, d.Tip, null, h => h.Take(d)))]), new Shelf("Mine", []), new Shelf("World", [.. Worldly()]),
        ];
        if (open)
        {
            Welcome();
        }
    }

    /// <summary>The toybox.</summary>
    public ToyWorld World { get; private set; }

    /// <summary>The shelves.</summary>
    public IReadOnlyList<Shelf> Shelves { get; }

    /// <summary>Where the player's eye is.</summary>
    public Vec3d Eye { get; set; } = new(0, 3.2, -13);

    /// <summary>Which way they look, radians about up: 0 is down the field.</summary>
    public double Yaw { get; set; }

    /// <summary>How far they look up, radians.</summary>
    public double Tilt { get; set; } = -0.14;

    /// <summary>The way they look (unit).</summary>
    public Vec3d Way => new(KMath.Sin(Yaw) * KMath.Cos(Tilt), KMath.Sin(Tilt), KMath.Cos(Yaw) * KMath.Cos(Tilt));

    /// <summary>What the reticle is on, when the hand is empty or wiring.</summary>
    public (Piece Piece, Vec3d At, double Far)? Aim { get; private set; }

    /// <summary>What is held; empty for nothing.</summary>
    public List<Piece> Held { get; private set; } = [];

    /// <summary>How far away it is held, metres.</summary>
    public double Far { get; private set; } = 6;

    /// <summary>How it would be stuck on.</summary>
    public Tie Sticks { get; private set; } = Tie.Weld;

    /// <summary>What it would be stuck to, and where on each: the held part's point and the other's.</summary>
    public (Piece Mine, Piece? Other, Vec3d From, Vec3d To)? Near { get; private set; }

    /// <summary>The part a wire is being run from.</summary>
    public Piece? Wiring { get; private set; }

    /// <summary>Whether the shelves are open.</summary>
    public bool Browsing { get; private set; }

    /// <summary>Which shelf.</summary>
    public int ShelfAt { get; private set; }

    /// <summary>Which thing on it.</summary>
    public int ItemAt { get; private set; }

    /// <summary>How fast the world runs: 1, a quarter, or 0 for stopped.</summary>
    public double Pace { get; set; } = 1;

    /// <summary>The dare being tried, or null.</summary>
    public Dare? Dare { get; private set; }

    /// <summary>How it is going.</summary>
    public Try? Trying { get; private set; }

    /// <summary>The best score at each dare, by name.</summary>
    public Dictionary<string, double> Best { get; } = [];

    /// <summary>The last thing worth saying.</summary>
    public string Note { get; private set; } = "";

    /// <summary>The newest things that happened, for sparks and sounds; <see cref="Told"/> counts every one there has been.</summary>
    public IReadOnlyList<Happening> Story => story;

    /// <summary>How many things have happened in all: the last of <see cref="Story"/> is number <c>Told - 1</c>.</summary>
    public long Told { get; private set; }

    /// <summary>What the shelf shows of the thing looked at; null for something that is not a contraption.</summary>
    public Blueprint? Preview { get; private set; }

    /// <summary>The thing on the shelf the player looks at.</summary>
    public Item? Looking => Shelves[ShelfAt].Items.ElementAtOrDefault(ItemAt);

    private static Shelf Of(string name, IEnumerable<Func<Blueprint>> all) => new(name, [.. all.Select(static f =>
    {
        Blueprint b = f();
        return new Item(b.Name, b.Blurb, b.Try, f);
    })]);

    private Item[] Worldly()
    {
        static Item G(string name, string blurb, double g) => new(name, blurb, "", null, h =>
        {
            h.World.Dial.G = g;
            h.WakeAll();
            h.Say(name);
        });
        static Item Blow(string name, string blurb, double v) => new(name, blurb, "", null, h =>
        {
            h.World.Dial.Breeze = v;
            h.WakeAll();
            h.Say(name);
        });
        return
        [
            G("Home gravity", "One g. The usual.", 1),
            G("Moon gravity", "A sixth. Everything is a trampoline.", 0.165),
            G("Heavy gravity", "Two and a half g. Everything is tired.", 2.5),
            G("No gravity", "None at all.", 0),
            G("Upside down", "A tenth of a g, upward. Hold on.", -0.1),
            Blow("Still air", "No wind.", 0),
            Blow("Breeze", "Five metres a second from the right.", 5),
            Blow("Gale", "Fourteen metres a second. Sails love it.", 14),
            new("Clear the yard", "Puts everything away.", "", null, static h =>
            {
                h.Empty();
                h.Say("All put away");
            }),
            new("Start again", "The yard as you first found it.", "", null, static h =>
            {
                h.Empty();
                h.Welcome();
            }),
        ];
    }

    /// <summary>The yard as it is first found: something to ride, something to throw with, something to break and something to watch.</summary>
    private void Welcome()
    {
        put.Add(World.Put(ShelfRiders.Buggy(), new Vec3d(3.5, 0.02, -4), 0));
        put.Add(World.Put(ShelfThrowers.Trebuchet(), new Vec3d(-9, 0.01, 4)));
        put.Add(World.Put(ShelfParts.GlassTower(), new Vec3d(3.5, 0.01, 24)));
        put.Add(World.Put(ShelfMarvels.Counter(), new Vec3d(12, 0.01, 6)));
        put.Add(World.Put(ShelfRiders.Drone(), new Vec3d(-3, 0.02, -3), 0));
        Say("Look at a thing. X pokes it, A picks it up, R3 sits in it, Y opens the shelves.");
    }

    /// <summary>Say something at the foot of the screen.</summary>
    /// <param name="note">What.</param>
    public void Say(string note)
    {
        Note = note;
        noteAge = 0;
    }

    private void Empty()
    {
        LetGo();
        Wiring = null;
        Dare = null;
        Trying = null;
        put.Clear();
        World.Clear();
        World.Dial.G = 1;
        World.Dial.Breeze = 0;
    }

    private void WakeAll()
    {
        foreach (Piece p in World.Pieces)
        {
            p.Body.Wake();
        }
    }

    /// <summary>One tick: the hands, then the world at its pace.</summary>
    /// <param name="h">What the hands did.</param>
    public void Tick(Hands h)
    {
        noteAge++;
        if (noteAge == 900)
        {
            Note = "";
        }

        World.Sticks = default;
        if (Browsing)
        {
            Browse(h);
        }
        else if (World.Seat is not null)
        {
            Sit(h);
        }
        else
        {
            Float(h);
            if (Held.Count > 0)
            {
                Hold(h);
            }
            else
            {
                Free(h);
            }
        }

        budget += Pace;
        if (budget < 1)
        {
            return;
        }

        budget -= 1;
        Carry();
        World.Step();
        Tell(World.Happened);
        if (Held.Count > 0 && Held.Exists(static p => !p.Body.Alive))
        {
            Held.RemoveAll(static p => !p.Body.Alive);
            root = Held.Count > 0 ? Held[0] : null;
        }

        if (Dare is Dare d && Trying is Try t)
        {
            t.Seconds += Dt;
            d.Watch(this, t);
            if (t.Done)
            {
                Finish(d, t);
            }
        }
    }

    private void Tell(IReadOnlyCollection<Happening> now)
    {
        story.AddRange(now);
        Told += now.Count;
        if (story.Count > 96)
        {
            story.RemoveRange(0, story.Count - 96);
        }
    }

    // ----- the shelves

    // the d-pad or the stick, once a press and then over and over while it is held
    private (int X, int Y) Nav(Hands h)
    {
        (int X, int Y) now = h.Pad != default ? h.Pad : (h.Move.X > 0.6 ? 1 : h.Move.X < -0.6 ? -1 : 0, h.Move.Y > 0.6 ? 1 : h.Move.Y < -0.6 ? -1 : 0);
        navHeld = now == navWas ? navHeld + Dt : 0;
        bool goes = now != default && (now != navWas || navHeld > 0.35);
        navHeld = navHeld > 0.35 ? 0.25 : navHeld;
        navWas = now;
        return goes ? now : default;
    }

    private void Show() => Preview = Looking?.Make?.Invoke();

    private void Browse(Hands h)
    {
        int n = Shelves[ShelfAt].Items.Count;
        (int X, int Y) nav = Nav(h);
        if (h.LbNow || h.RbNow)
        {
            ShelfAt = (ShelfAt + (h.RbNow ? 1 : Shelves.Count - 1)) % Shelves.Count;
            ItemAt = 0;
            Show();
            return;
        }

        if (nav.Y != 0 && n > 0)
        {
            ItemAt = (ItemAt - nav.Y + n) % n;
            Show();
        }

        if (nav.X != 0 && n > Rows)
        {
            // a long shelf is shown in columns
            int to = ItemAt + (nav.X * Rows);
            ItemAt = to < 0 || to >= n ? nav.X > 0 && ItemAt / Rows < (n - 1) / Rows ? n - 1 : ItemAt : to;
            Show();
        }

        if (h.YNow || h.BNow)
        {
            Browsing = false;
        }
        else if (h.ANow && Looking is Item i)
        {
            Browsing = false;
            if (i.Do is not null)
            {
                i.Do(this);
            }
            else if (i.Make is not null)
            {
                Take(i.Make());
            }
        }
    }

    /// <summary>Take a new contraption into the hand.</summary>
    /// <param name="print">Its blueprint.</param>
    public void Take(Blueprint print)
    {
        LetGo();
        if (World.Pieces.Count + print.Parts.Count > ToyWorld.MostParts)
        {
            Say("The yard is full. Put something away first (World shelf: clear the yard).");
            return;
        }

        Far = KMath.Clamp((print.Reach * 1.7) + 3, 4, 22);
        Vec3d at = Eye + (new Vec3d(KMath.Sin(Yaw), 0, KMath.Cos(Yaw)) * Far);
        at = new Vec3d(at.X, Ground(at.X, at.Z) + 0.02, at.Z);
        List<Piece> made = World.Put(print, at, Yaw);
        Remember(made);
        Grab(made, made[0]);
        Say(print.Try.Length > 0 ? print.Try : print.Blurb);
    }

    private void Remember(List<Piece> made)
    {
        put.Add(made);
        if (put.Count > 40)
        {
            put.RemoveAt(0);
        }
    }

    private double Ground(double x, double z)
    {
        double land = World.W.Land!.Surface(x, z);
        Water w = World.W.Water!;
        return x > w.OriginX && x < w.OriginX + w.Nx && z > w.OriginZ && z < w.OriginZ + w.Nz ? KMath.Max(land, land < Playground.PondLevel ? Playground.PondLevel : land) : land;
    }

    // ----- floating about

    private void Float(Hands h)
    {
        Yaw -= h.Look.X * 2.1 * Dt;
        Tilt = KMath.Clamp(Tilt + (h.Look.Y * 1.5 * Dt), -1.4, 1.3);
        var ahead = new Vec3d(KMath.Sin(Yaw), 0, KMath.Cos(Yaw));
        var left = new Vec3d(ahead.Z, 0, -ahead.X);
        double high = KMath.Max(1, (Eye.Y - Ground(Eye.X, Eye.Z)) / 6);
        double fast = 9 * KMath.Min(high, 4);
        Vec3d go = (ahead * h.Move.Y) + (left * -h.Move.X) + (Vec3d.Up * (h.Up - h.Down) * 0.8);
        Eye += go * (fast * Dt);
        double x = KMath.Clamp(Eye.X, Playground.MinX + 2, Playground.MinX + Playground.Wide - 2);
        double z = KMath.Clamp(Eye.Z, Playground.MinZ + 2, Playground.MinZ + Playground.Long - 2);
        Eye = new Vec3d(x, KMath.Clamp(Eye.Y, Ground(x, z) + 0.6, 90), z);
        if (h.L3Now)
        {
            Slower();
        }

        if (h.YNow && Held.Count == 0)
        {
            Browsing = true;
            navWas = (0, 0);
            Show();
        }
    }

    private void Slower()
    {
        Pace = Pace == 1 ? 0.2 : Pace > 0 ? 0 : 1;
        Say(Pace == 1 ? "Time runs" : Pace > 0 ? "Slow time" : "Time stopped. You can still build.");
    }

    private void Free(Hands h)
    {
        Aim = World.Look(Eye, Way, 60);
        if (Wiring is Piece from)
        {
            if (!from.Body.Alive || h.BNow)
            {
                Wiring = null;
            }
            else if ((h.ANow || h.LbNow) && Aim is { } end)
            {
                Run(from, end.Piece);
                Wiring = null;
            }

            return;
        }

        if (h.BackNow)
        {
            Undo();
            return;
        }

        if (Aim is not { } a)
        {
            return;
        }

        Piece p = a.Piece;
        if ((h.ANow || h.BNow || h.RbNow) && Dare is not null && World.Whole(p).Exists(static q => q.Spec.Tag == Dare.Slippery))
        {
            Say("Too slippery for hands. A contraption has to do it.");
        }
        else if (h.ANow)
        {
            Grab(World.Whole(p), p);
        }
        else if (h.XNow)
        {
            World.Poke(p, Way, a.At);
            Tell(World.Happened);
        }
        else if (h.BNow)
        {
            Pluck(p);
        }
        else if (h.RbNow)
        {
            Keep(p);
        }
        else if (h.LbNow)
        {
            if (Tells(p))
            {
                Wiring = p;
                Say("Now look at what it should work, and press A.");
            }
            else
            {
                Say("Wires start at something that tells: a seat, a button, an eye, a drum, a level, a bell or a switch.");
            }
        }
        else if (h.R3Now)
        {
            if (World.Whole(p).Find(static q => q.Spec.Role == Role.Seat) is Piece seat)
            {
                World.Seat = seat;
                Body sb = seat.Body;
                seatFar = 5;
                foreach (Piece q in World.Whole(seat))
                {
                    seatFar = KMath.Max(seatFar, 3.5 + (1.5 * (QMath.Len(q.Body.Position - sb.Position) + q.Body.BoundRadius)));
                }

                seatFar = KMath.Min(seatFar, 26);
                Vec3d nose = sb.Rotation.Rotate(Vec3d.Forward);
                Yaw = KMath.Atan2(nose.X, nose.Z);
                Tilt = -0.28;
                lookIdle = 1;
                Say("");
            }
            else
            {
                Say("There is no seat on it. Stick one on: Parts, Seat.");
            }
        }
        else if (h.PadNow.Y != 0)
        {
            Fill(p, h.PadNow.Y);
        }
        else if (h.Pad.X != 0)
        {
            if (p.Spec.Holds.AsSpan().ContainsAnyExcept(0.0))
            {
                p.Wound = KMath.Clamp(p.Wound + (h.Pad.X * 1.2 * Dt), -1 - p.Spec.Strain, 1 - p.Spec.Strain);
                p.Body.Wake();
            }
            else if (h.PadNow.X != 0)
            {
                Say("It holds nothing to wind. D-pad up fills it: weight, size, time or charge.");
            }
        }
    }

    /// <summary>Whether a part has a signal to give.</summary>
    /// <param name="p">The part.</param>
    public static bool Tells(Piece p) => p.Spec.Role is Role.Seat or Role.Pad or Role.Eye or Role.Drum or Role.Level or Role.Relay or Role.Bell;

    private void Fill(Piece p, int step)
    {
        Channel?[] order = [null, Channel.Mass, Channel.Space, Channel.Time, Channel.Charge];
        int now = 0;
        for (int i = 1; i < order.Length; i++)
        {
            if (p.Spec.Holds[(int)order[i]!] > 0)
            {
                now = i;
            }
        }

        now = (now + step + order.Length) % order.Length;
        World.Pour(p, order[now], 90);
        if (now > 0 && p.Strain == 0)
        {
            // it must show at once: a thing filled at rest looks like nothing happened
            p.Wound = 0.5;
        }

        Say(now switch
        {
            1 => "Filled with weight. Left and right wind it lighter and heavier.",
            2 => "Filled with size. Left and right shrink it and swell it.",
            3 => "Filled with time. Left and right slow it and hurry it.",
            4 => "Filled with charge. Left and right choose its kind.",
            _ => "Emptied.",
        });
    }

    private void Undo()
    {
        while (put.Count > 0)
        {
            List<Piece> last = put[^1];
            put.RemoveAt(put.Count - 1);
            bool any = false;
            foreach (Piece p in last)
            {
                if (p.Body.Alive)
                {
                    World.Take(p);
                    any = true;
                }
            }

            if (any)
            {
                Say("Took the last thing back");
                return;
            }
        }

        Say("Nothing to take back");
    }

    private void Keep(Piece p)
    {
        saves++;
        string name = p.From.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9').TrimEnd();
        Blueprint print = World.Copy(p, name.Length > 0 ? $"{name} {saves}" : $"Copy {saves}");
        Shelf mine = Shelves.First(static s => s.Name == "Mine");
        mine.Items.Insert(0, new Item(print.Name, $"{print.Parts.Count} parts, kept by you", "", () => print));
        Take(print);
        Say($"Copied, and kept on your own shelf as {print.Name}");
    }

    // ----- holding

    /// <summary>Take hold of something.</summary>
    /// <param name="whole">All of it.</param>
    /// <param name="by">The part it is held by.</param>
    public void Grab(List<Piece> whole, Piece by)
    {
        Held = whole;
        root = by;
        grip = by.Body.Rotation;
        Far = KMath.Clamp(QMath.Len(Middle(whole) - Eye), 2, 30);
        Aim = null;
    }

    /// <summary>Let go of whatever is held.</summary>
    public void LetGo()
    {
        Held = [];
        root = null;
        Near = null;
    }

    private void Pluck(Piece p)
    {
        bool stuck = false;
        for (int i = World.Links.Count - 1; i >= 0; i--)
        {
            Link l = World.Links[i];
            if (l.A == p || l.B == p)
            {
                World.Cut(l);
                stuck = true;
            }
        }

        var alone = new List<Piece>(1);
        alone.Add(p);
        Grab(alone, p);
        Say(stuck ? "Pulled off" : "");
    }

    private static Vec3d Middle(List<Piece> whole)
    {
        Vec3d sum = Vec3d.Zero;
        double m = 0;
        foreach (Piece p in whole)
        {
            double w = p.Body.InvMass > 0 ? p.Body.Mass : 20;
            sum += p.Body.Position * w;
            m += w;
        }

        return sum * (1 / m);
    }

    private double Low(List<Piece> whole)
    {
        double low = double.PositiveInfinity;
        foreach (Piece p in whole)
        {
            Body b = p.Body;
            Vec3d h = b.HalfExtents;
            double r = b.Shape.Kind == ShapeKind.Sphere ? b.BoundRadius
                : (KMath.Abs(b.Rotation.Rotate(Vec3d.Right).Y) * h.X) + (KMath.Abs(b.Rotation.Rotate(Vec3d.Up).Y) * h.Y) + (KMath.Abs(b.Rotation.Rotate(Vec3d.Forward).Y) * h.Z);
            low = KMath.Min(low, b.Position.Y - r - Ground(b.Position.X, b.Position.Z));
        }

        return low;
    }

    private void Hold(Hands h)
    {
        if (h.Pad.X != 0)
        {
            grip = QMath.Normalize(QMath.Mul(Quatd.Yaw(-h.Pad.X * 1.8 * Dt), grip));
        }

        if (h.R3Now)
        {
            // tip it an eighth of a turn, over the side the player sees
            var side = new Vec3d(KMath.Cos(Yaw), 0, -KMath.Sin(Yaw));
            grip = QMath.Normalize(QMath.Mul(QMath.AxisAngle(side, KMath.PI / 4), grip));
        }

        Far = KMath.Clamp(Far + (h.Pad.Y * (3 + Far) * Dt), 1.5, 45);
        if (h.LbNow)
        {
            Sticks = Sticking[(Array.IndexOf(Sticking, Sticks) + 1) % Sticking.Length];
            Say(Tells(Sticks));
        }

        FindNear();
        if (h.ANow)
        {
            LetGo();
        }
        else if (h.XNow)
        {
            if (Near is { } n)
            {
                Stick(n.Mine, n.Other, n.From, n.To);
            }
            else
            {
                Say("Bring it close to something first.");
            }
        }
        else if (h.BNow)
        {
            foreach (Piece p in Held)
            {
                if (p.Body.InvMass > 0)
                {
                    p.Body.Velocity += Way * 16;
                    p.Body.Wake();
                }
            }

            ToyWorld.Rested(Held);
            LetGo();
        }
        else if (h.YNow)
        {
            foreach (Piece p in Held)
            {
                World.Take(p);
            }

            LetGo();
            Say("Put away");
        }
        else if (h.RbNow && root is Piece r)
        {
            // stamp: the one in the hand stays where it is and a copy takes its place
            Blueprint print = World.Copy(r, r.From);
            Vec3d at = Middle(Held) + (new Vec3d(KMath.Cos(Yaw), 0, -KMath.Sin(Yaw)) * -((print.Reach * 1.5) + 0.3));
            if (World.Pieces.Count + print.Parts.Count <= ToyWorld.MostParts)
            {
                List<Piece> made = World.Put(print, new Vec3d(at.X, Ground(at.X, at.Z) + KMath.Max(0.02, Low(Held)), at.Z));
                Remember(made);
                Say("Another one");
            }
        }
    }

    private static string Tells(Tie t) => t switch
    {
        Tie.Weld => "Stick: fast, for good",
        Tie.Hinge => "Hinge: swings and rolls freely",
        Tie.Motor => "Motor: turns by itself, or by the seat if there is one",
        Tie.Spring => "Spring: bounces back",
        Tie.Rope => "Rope: hangs",
        Tie.Ball => "Ball joint: turns any way",
        Tie.Servo => "Servo: turns to an angle and holds it",
        Tie.Piston => "Piston: slides out and back",
        _ => "Winch: a rope that winds itself in",
    };

    // the closest pair of points between what is held and anything else, within a hand's breadth or so
    private void FindNear()
    {
        Near = null;
        double reach = Sticks is Tie.Rope or Tie.Spring or Tie.Winch ? 5 : 0.8, best = reach;
        foreach (Piece mine in Held)
        {
            foreach (Piece other in World.Pieces)
            {
                double gap = QMath.Len(other.Body.Position - mine.Body.Position) - other.Body.BoundRadius - mine.Body.BoundRadius;
                if (gap > best || Held.Contains(other))
                {
                    continue;
                }

                // a few steps of closest point against closest point settle on the pair
                Vec3d a = mine.Body.Position, b = other.Body.Position;
                for (int i = 0; i < 6; i++)
                {
                    b = ToyWorld.Nearest(other, a);
                    a = ToyWorld.Nearest(mine, b);
                }

                double d = QMath.Len(a - b);
                if (d < best)
                {
                    best = d;
                    Near = (mine, other, a, b);
                }
            }
        }

        if (Near is null && Sticks is Tie.Rope or Tie.Spring or Tie.Winch && root is Piece r && r.Body.Position.Y > 0.5)
        {
            return;
        }

        if (Near is null && Low(Held) < 0.12 && Held.Count > 0)
        {
            // nothing near but the ground: the ground will do
            Piece low = Held[0];
            foreach (Piece p in Held)
            {
                if (p.Body.Position.Y - p.Body.BoundRadius < low.Body.Position.Y - low.Body.BoundRadius)
                {
                    low = p;
                }
            }

            Vec3d at = ToyWorld.Nearest(low, low.Body.Position - (Vec3d.Up * 5));
            Near = (low, null, at, at);
        }
    }

    /// <summary>Stick what is held to something, the way chosen, and wire it to the seat if there is one to wire to.</summary>
    private void Stick(Piece mine, Piece? other, Vec3d from, Vec3d to)
    {
        bool far = Sticks is Tie.Rope or Tie.Spring or Tie.Winch;
        Vec3d at = to, end = to;
        if (!far)
        {
            World.Shift(Held, to - from);
        }
        else
        {
            at = from;
        }

        // a wheel turns about its own axle, wherever it was touched
        Vec3d axis = new(KMath.Cos(Yaw), 0, -KMath.Sin(Yaw));
        Piece? wheel = mine.Body.Shape.Kind == ShapeKind.Cylinder ? mine : other?.Body.Shape.Kind == ShapeKind.Cylinder ? other : null;
        if (Sticks is Tie.Hinge or Tie.Motor or Tie.Servo && wheel is not null)
        {
            axis = wheel.Body.Rotation.Rotate(Vec3d.Right);
            Vec3d c = wheel.Body.Position;
            at = c + (axis * Vec3d.Dot(to - c, axis));
            end = at;
        }
        else if (Sticks == Tie.Piston)
        {
            Vec3d d = mine.Body.Position - to;
            axis = QMath.Len(d) > 1e-3 ? d * (1 / QMath.Len(d)) : Vec3d.Up;
        }

        // the wheel, or what was in the hand, is what turns
        Piece a = other ?? mine;
        Piece? b = other is null ? null : mine;
        if (b is not null && wheel is not null && wheel == a)
        {
            (a, b) = (b, a);
            (at, end) = far ? (end, at) : (at, end);
        }

        double heavy = 0;
        foreach (Piece p in World.Whole(mine))
        {
            heavy += p.Body.InvMass > 0 ? p.Body.Mass : 0;
        }

        heavy = KMath.Clamp(heavy, 15, 1500);
        double length = QMath.Len(from - to);
        var spec = new JoinSpec
        {
            Tie = Sticks,
            A = 0,
            B = b is null ? -1 : 1,
            Speed = Sticks switch { Tie.Motor => 9, Tie.Servo => 4, Tie.Piston => 4, Tie.Winch => -0.5, _ => 0 },
            Force = Sticks switch { Tie.Motor => 6 * heavy, Tie.Servo => 12 * heavy, Tie.Piston => 60 * heavy, Tie.Winch => 30 * heavy, _ => 0 },
            Stiffness = 60 * heavy,
            Damping = Sticks == Tie.Spring ? 3 * heavy : 0,
            Length = far ? KMath.Max(0.3, length) : null,
            Min = Sticks == Tie.Piston ? 0 : Sticks == Tie.Winch ? 0.4 : double.NegativeInfinity,
            Max = Sticks == Tie.Piston ? 1.2 : double.PositiveInfinity,
        };

        // ropes and springs go from a's end to b's: a is the other thing, so its end is where the hand aimed
        Link link = far ? World.Tie(spec, a, b, a == mine ? from : to, b is null ? to : b == mine ? from : to, axis) : World.Tie(spec, a, b, at, end, axis);
        World.Joined();
        string did = Seated(link, axis);
        Tell([new Happening("stick", to, 0.7)]);
        LetGo();
        Say(did);
    }

    /// <summary>
    /// A seat knows what to do with an engine: a motor stuck to anything with a seat on it is wired to the stick, forward
    /// and back, with the wheels on each side told apart for steering; a servo steers; a fan is on the action button.
    /// </summary>
    private string Seated(Link link, Vec3d axis)
    {
        List<Piece> whole = World.Whole(link.A);
        Piece? seat = whole.Find(static p => p.Spec.Role == Role.Seat);
        if (seat is null)
        {
            return link.Spec.Tie == Tie.Motor ? "Stuck on. It turns by itself; add a seat to drive it." : "Stuck on";
        }

        Body s = seat.Body;
        Vec3d left = s.Rotation.Rotate(Vec3d.Right);
        int wired = 0;
        foreach (Link l in World.Links)
        {
            if (!whole.Contains(l.A) || World.Wires.Any(w => w.ToLink == l))
            {
                continue;
            }

            Joint j = l.Joint;
            Vec3d about = l == link ? axis : QMath.Mul(j.A.Rotation, j.FrameA).Rotate(Vec3d.Right);
            double way = Vec3d.Dot(about, left);
            if (l.Spec.Tie == Tie.Motor && l.B is Piece wheel && KMath.Abs(way) > 0.5)
            {
                double side = Vec3d.Dot(wheel.Body.Position - s.Position, left);
                l.Spec = l.Spec with { Speed = 0 };
                World.Run(new WireSpec(0, Out.Drive, 0, In.Speed, 14 * KMath.Sign(way)), seat, null, l);
                World.Run(new WireSpec(0, Out.Steer, 0, In.Speed, 7 * KMath.Sign(way) * KMath.Sign(side)), seat, null, l);
                wired++;
            }
            else if (l.Spec.Tie == Tie.Motor)
            {
                l.Spec = l.Spec with { Speed = 0 };
                World.Run(new WireSpec(0, Out.Act, 0, In.Speed, 14), seat, null, l);
                wired++;
            }
            else if (l.Spec.Tie == Tie.Servo)
            {
                World.Run(new WireSpec(0, Out.Steer, 0, In.Target, 0.6), seat, null, l);
                wired++;
            }
            else if (l.Spec.Tie == Tie.Piston)
            {
                World.Run(new WireSpec(0, Out.Act, 0, In.Target, 1.2), seat, null, l);
                wired++;
            }
        }

        foreach (Piece p in whole)
        {
            if (p.Spec.Role is Role.Fan or Role.Popper && !World.Wires.Any(w => w.ToPiece == p))
            {
                bool fan = p.Spec.Role == Role.Fan;
                World.Run(new WireSpec(0, fan ? Out.Act : Out.Act2, 0, fan ? In.Power : In.Input, fan ? KMath.Max(14, p.Spec.Power) : 1), seat, p, null);
                p.Spec = fan ? p.Spec with { Power = 0 } : p.Spec;
                wired++;
            }
        }

        return wired > 0 ? $"Stuck on, and wired to the seat ({wired}). R3 to sit." : "Stuck on";
    }

    /// <summary>Run a wire the way that makes sense for what it goes to; run again, it is taken out.</summary>
    /// <param name="from">The part that tells.</param>
    /// <param name="to">The part, or a part of the join, it should work.</param>
    public void Run(Piece from, Piece to)
    {
        Wire? old = World.Wires.FirstOrDefault(w => w.From == from && (w.ToPiece == to || w.ToLink?.B == to));
        if (old is not null)
        {
            World.Cut(old);
            Say("Wire cut");
            return;
        }

        Link? join = World.Links.FirstOrDefault(l => (l.B == to || l.A == to) && l.Spec.Tie is Tie.Motor or Tie.Servo or Tie.Piston or Tie.Winch);
        Out outs = from.Spec.Role == Role.Seat ? join is null ? Out.Act : join.Spec.Tie == Tie.Servo ? Out.Steer : Out.Drive : Out.Main;
        (In In, double Gain) way = to.Spec.Role switch
        {
            Role.Fan => (In.Power, 14),
            Role.Lamp => (In.Power, 1),
            Role.Drum => (In.Power, 1),
            Role.Relay or Role.Chute or Role.Popper => (In.Input, 1),
            _ => (In.Strain, 1),
        };
        bool part = to.Spec.Role is Role.Fan or Role.Lamp or Role.Drum or Role.Relay or Role.Chute or Role.Popper || (join is null && to.Spec.Holds.AsSpan().ContainsAnyExcept(0.0));
        if (part)
        {
            if (to.Spec.Role is Role.Fan or Role.Lamp)
            {
                // told what to do, it no longer does it by itself
                to.Spec = to.Spec with { Power = 0 };
            }

            World.Run(new WireSpec(0, outs, 0, way.In, way.Gain), from, to, null);
            Say("Wired");
            return;
        }

        if (join is not null)
        {
            (In In, double Gain) j = join.Spec.Tie switch
            {
                Tie.Motor => (In.Speed, 10),
                Tie.Servo => (In.Target, 0.8),
                Tie.Piston => (In.Target, KMath.Clamp(join.Spec.Max, 0.4, 3)),
                _ => (In.Speed, 2),
            };
            join.Spec = join.Spec.Tie is Tie.Motor or Tie.Winch ? join.Spec with { Speed = 0 } : join.Spec;
            World.Run(new WireSpec(0, outs, 0, j.In, j.Gain), from, null, join);
            Say("Wired");
            return;
        }

        if (World.Links.FirstOrDefault(l => l.A == to || l.B == to) is Link any)
        {
            World.Run(new WireSpec(0, outs, 0, In.Release), from, null, any);
            Say("Wired: it lets go when told");
            return;
        }

        Say("There is nothing there for a wire to work. Fill it with something first (d-pad up).");
    }

    /// <summary>Bring what is held toward where the hand is, as one thing, and turn it the way it is held.</summary>
    private void Carry()
    {
        if (Held.Count == 0 || root is null)
        {
            return;
        }

        Vec3d middle = Middle(Held), want = Eye + (Way * Far);

        // it is never pushed into the ground: it slides along it
        double low = Low(Held), lowest = KMath.Min(low, 3);
        double drop = want.Y - middle.Y;
        if (drop < 0 && lowest + drop < 0.03)
        {
            want = new Vec3d(want.X, middle.Y - lowest + 0.03, want.Z);
        }

        if (World.Rooted(Held))
        {
            // something fixed is moved, not pushed; it stands on the ground wherever it goes
            Vec3d step = want - middle;
            double y = -low + 0.0;
            var by = new Vec3d(step.X, 0, step.Z);
            double far = QMath.Len(by), most = 14 * Dt;
            by *= far > most ? most / far : 1;
            World.Shift(Held, new Vec3d(by.X, KMath.Clamp(y, -6 * Dt, 6 * Dt), by.Z));
            return;
        }

        Vec3d go = (want - middle) * 9;
        double speed = QMath.Len(go);
        go *= speed > 18 ? 18 / speed : 1;
        Vec3d momentum = Vec3d.Zero;
        double mass = 0;
        foreach (Piece p in Held)
        {
            momentum += p.Body.Velocity * p.Body.Mass;
            mass += p.Body.Mass;
        }

        Quatd off = QMath.Mul(grip, new Quatd(-root.Body.Rotation.X, -root.Body.Rotation.Y, -root.Body.Rotation.Z, root.Body.Rotation.W));
        double sign = off.W < 0 ? -1 : 1;
        Vec3d turn = (new Vec3d(off.X, off.Y, off.Z) * (2 * sign * 7)) - root.Body.AngularVelocity;
        double most2 = 5, tl = QMath.Len(turn);
        turn *= tl > most2 ? most2 / tl : 1;
        turn *= 0.3;
        Vec3d dv = ((go - (momentum * (1 / mass))) * 0.4) - (World.Dial.Gravity(middle) * Dt);
        foreach (Piece p in Held)
        {
            Body b = p.Body;
            b.Wake();
            b.Velocity += dv + Vec3d.Cross(turn, b.Position - middle);
            b.AngularVelocity += turn;
        }

        ToyWorld.Rested(Held);
    }

    // ----- sitting

    private void Sit(Hands h)
    {
        Piece seat = World.Seat!;
        World.Sticks = new Sticks(
            KMath.Clamp(h.Up - h.Down, -1, 1),
            h.Move.X,
            h.Move.Y,
            h.A ? 1 : 0,
            h.X ? 1 : 0);
        Yaw -= h.Look.X * 2.1 * Dt;
        Tilt = KMath.Clamp(Tilt + (h.Look.Y * 1.5 * Dt), -1.2, 0.6);
        if (h.Up != 0 || h.Down != 0 || h.Move != default || h.A || h.X)
        {
            foreach (Piece p in World.Whole(seat))
            {
                p.Body.Wake();
            }
        }

        if (h.L3Now)
        {
            Slower();
        }

        if (h.BNow || h.R3Now)
        {
            World.Seat = null;
            return;
        }

        // the eye rides behind, and swings round to where it is going when the player leaves the stick alone
        lookIdle = h.Look == default ? lookIdle + Dt : 0;
        Vec3d v = seat.Body.Velocity;
        double fast = KMath.Hypot(v.X, v.Z);
        if (lookIdle > 0.8 && fast > 2.5)
        {
            double off = KMath.Atan2(v.X, v.Z) - Yaw;
            off -= KMath.Floor((off + KMath.PI) / (2 * KMath.PI)) * 2 * KMath.PI;

            // backing up is not turning round
            off = KMath.Abs(off) > 2.4 ? 0 : off;
            Yaw += off * KMath.Min(1, 1.6 * Dt * KMath.Min(1, fast / 8));
        }

        seatFar = KMath.Clamp(seatFar - (h.Pad.Y * 8 * Dt), 3, 40);
        Vec3d want = seat.Body.Position + (Vec3d.Up * (0.6 + (seatFar * 0.1))) - (Way * seatFar);
        want = new Vec3d(want.X, KMath.Max(want.Y, Ground(want.X, want.Z) + 0.6), want.Z);
        Eye += (want - Eye) * KMath.Min(1, 9 * Dt);

        if (h.YNow)
        {
            Upright(seat);
        }
    }

    /// <summary>Set a contraption back on its feet where it is.</summary>
    /// <param name="p">Any part of it.</param>
    public void Upright(Piece p)
    {
        List<Piece> whole = World.Whole(p);
        if (World.Rooted(whole))
        {
            return;
        }

        Vec3d middle = Middle(whole), ahead = p.Body.Rotation.Rotate(Vec3d.Forward);
        double yaw = KMath.Atan2(ahead.X, ahead.Z);
        Quatd was = p.Body.Rotation, turn = QMath.Mul(Quatd.Yaw(yaw), new Quatd(-was.X, -was.Y, -was.Z, was.W));
        foreach (Piece q in whole)
        {
            q.Body.Position = middle + turn.Rotate(q.Body.Position - middle);
            q.Body.Rotation = QMath.Normalize(QMath.Mul(turn, q.Body.Rotation));
            q.Body.Velocity = Vec3d.Zero;
            q.Body.AngularVelocity = Vec3d.Zero;
            q.Body.Wake();
        }

        double low = Low(whole);
        World.Shift(whole, Vec3d.Up * (0.1 - KMath.Min(low, 0.1)));
        ToyWorld.Rested(whole);
        Say("Back on its feet");
    }

    // ----- dares

    /// <summary>Take on a dare: the yard is cleared and set out for it.</summary>
    /// <param name="d">The dare.</param>
    public void Take(Dare d)
    {
        Empty();
        Dare = d;
        Trying = new Try();
        d.Set(this, Trying);
        Say(d.Ask);
    }

    private void Finish(Dare d, Try t)
    {
        bool better = t.Won && (!Best.TryGetValue(d.Name, out double best) || (d.Less ? t.Score < best : t.Score > best));
        if (better)
        {
            Best[d.Name] = t.Score;
        }

        Say(t.Won ? $"{d.Name}: {t.Score:F1} {d.Unit}{(better ? ", your best" : "")}. The yard is yours; take the dare again from the shelf." : $"{d.Name}: not this time.");
        Dare = null;
    }

    /// <summary>Forget a dare, leaving what stands.</summary>
    public void GiveUp() => Dare = null;
}
