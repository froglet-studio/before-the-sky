using BeforeTheSky.Play;
using BeforeTheSky.Toys;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Math;
using Koto.Physics;
using Koto.Runtime;
using Koto.Runtime.Input;

namespace BeforeTheSky.Tests;

/// <summary>
/// The toybox (game/scenes/toybox.kscene): every contraption on the shelves does what its card says when a player does the
/// obvious thing to it, the hand can build a car out of loose parts, and the dares can be won.
/// </summary>
public class ToyBars
{
    private static readonly Dictionary<string, Func<Blueprint>> Shelf = ShelfRiders.All.Concat(ShelfThrowers.All).Concat(ShelfMarvels.All).Concat(ShelfParts.Smash).Concat(ShelfParts.All)
        .ToDictionary(static f => f().Name, static f => f);

    /// <summary>Every contraption, by name.</summary>
    public static IEnumerable<TheoryDataRow<string>> Every => Shelf.Keys.Select(static k => new TheoryDataRow<string>(k));

    // what a player does with it: the sticks over time, how long, and how far it must get along the ground or up
    private static readonly Dictionary<string, (Func<double, Sticks> Do, double Seconds, double Far, double High)> Rides = new()
    {
        ["Buggy"] = (static _ => new Sticks(1), 4, 25, 0),
        ["Pocket buggy"] = (static t => new Sticks(1, 0, t < 2 ? 1 : 0), 5, 20, 0),
        ["Hurry buggy"] = (static _ => new Sticks(1, Act: 1), 4, 40, 0),
        ["Big wheels"] = (static _ => new Sticks(0.7), 5, 12, 0),
        ["Scuttler"] = (static _ => new Sticks(1), 5, 5, 0),
        ["Beach walker"] = (static t => new Sticks(t < 1 ? 0 : 0.7), 8, 4, 0),
        ["Frog"] = (static t => new Sticks(t % 3 is > 1.2 and < 1.7 ? 0.6 : 0, Act: t % 3 is > 1.5 and < 1.9 ? 1 : 0), 9, 3, 1),
        ["Inchworm"] = (static _ => default, 12, 1, 0),
        ["Conga snake"] = (static _ => new Sticks(1), 8, 8, 0),
        ["Lawnmower of doom"] = (static _ => new Sticks(0.6, Act: 1), 4, 8, 0),
        ["Gobbler"] = (static _ => new Sticks(0.6), 4, 8, 0),
        ["Grapple cart"] = (static _ => new Sticks(1), 4, 15, 0),
        ["Plank plane"] = (static t => new Sticks(Act: 1, Lift: t is > 4 and < 5 ? 0.4 : 0.05), 9, 40, 3),
        ["Bumblebee"] = (static t => new Sticks(Lift: t is > 1 and < 3 ? 1 : 0, Drive: t > 4 ? 1 : 0), 7, 5, 4),
        ["Flapper"] = (static t => new Sticks(Act: t > 1 ? 1 : 0), 8, 0, 5),
        ["Cloud basket"] = (static _ => new Sticks(Lift: 1), 8, 0, 6),
        ["Broomstick"] = (static t => new Sticks(Act: t < 3 ? 1 : 0, Act2: t > 4 ? 1 : 0), 7, 0, 20),
        ["Paddle boat"] = (static _ => new Sticks(1), 8, 4, 0),
    };

    /// <summary>The rides, by name.</summary>
    public static IEnumerable<TheoryDataRow<string>> Riding => Rides.Keys.Select(static k => new TheoryDataRow<string>(k));

    [Fact]
    public void ThereAreLotsOfThem()
    {
        Assert.Equal(ShelfRiders.All.Count(), Rides.Count);
        Assert.True(ShelfRiders.All.Count() + ShelfThrowers.All.Count() + ShelfMarvels.All.Count() >= 50);
        Assert.True(Shelf.Count >= 90, $"{Shelf.Count} things on the shelves");
    }

    [Theory]
    [MemberData(nameof(Every))]
    public void EveryThingOnTheShelvesStandsWhereItIsPutAndStaysWhole(string name)
    {
        (ToyWorld w, List<Piece> made) = Put(name);
        int joins = w.Links.Count;
        w.Run(1);
        foreach (Piece p in w.Pieces)
        {
            Vec3d at = p.Body.Position;
            Assert.True(double.IsFinite(at.X + at.Y + at.Z), $"{name} blew up");
            Assert.True(KMath.Hypot(at.X - Spot(name).X, at.Z) < 60, $"a part of {name} is {KMath.Hypot(at.X, at.Z):F0} m away after a second");
        }

        // nobody has touched it: nothing may have snapped
        Assert.True(w.Links.Count >= joins, $"{name} lost {joins - w.Links.Count} joins on its own");
        Assert.True(made.Count(static p => p.Body.Alive) == made.Count, $"{name} lost parts on its own");
    }

    [Theory]
    [MemberData(nameof(Riding))]
    public void EveryRideRides(string name)
    {
        (Func<double, Sticks> act, double seconds, double far, double high) = Rides[name];
        (ToyWorld w, List<Piece> made) = Put(name);
        Piece body = made.Find(static p => p.Spec.Role == Role.Seat) ?? made[0];
        w.Seat = body.Spec.Role == Role.Seat ? body : null;
        Vec3d from = body.Body.Position;
        double furthest = 0, highest = 0;
        for (int i = 0; i < seconds * 120; i++)
        {
            w.Sticks = act(i / 120.0);
            w.Step();
            Vec3d d = body.Body.Position - from;
            furthest = KMath.Max(furthest, KMath.Hypot(d.X, d.Z));
            highest = KMath.Max(highest, d.Y);
        }

        Assert.True(furthest >= far, $"{name} went {furthest:F1} m, wanted {far} m");
        Assert.True(highest >= high, $"{name} rose {highest:F1} m, wanted {high} m");
    }

    [Theory]
    [InlineData("Trebuchet", "shot", 35)]
    [InlineData("Cheater's trebuchet", "shot", 45)]
    [InlineData("Pop cannon", "shot", 25)]
    [InlineData("Spark cannon", "shot", 25)]
    [InlineData("Spoon", "shot", 40)]
    [InlineData("Critter cannon", "shot", 6)]
    public void EveryThrowerThrowsWhenItsButtonIsPressed(string name, string tag, double far)
    {
        (ToyWorld w, List<Piece> made) = Put(name);
        w.Seat = made.Find(static p => p.Spec.Role == Role.Seat);
        Piece shot = made.Find(p => p.Spec.Tag == tag)!;
        w.Run(1);
        Vec3d from = shot.Body.Position;
        double furthest = 0;
        for (int i = 0; i < 840; i++)
        {
            w.Sticks = new Sticks(Act: i < 200 ? 1 : 0);
            w.Step();
            furthest = KMath.Max(furthest, shot.Body.Position.Z - from.Z);
        }

        Assert.True(furthest > far, $"{name} threw {furthest:F0} m, wanted {far} m");
    }

    [Theory]
    [InlineData("Long way round", 12)]
    [InlineData("Domino problem", 16)]
    [InlineData("Wind-up blacksmith", 6)]
    public void TheOnesThatEndInABellRingIt(string name, double within)
    {
        (ToyWorld w, List<Piece> made) = Put(name);
        w.Seat = made.Find(static p => p.Spec.Role == Role.Seat);
        Piece bell = made.Find(static p => p.Spec.Role == Role.Bell)!;
        w.Run(0.5);
        Assert.Equal(0, name == "Wind-up blacksmith" ? 0 : bell.Count);
        w.Sticks = new Sticks(Act: 1);
        w.Run(within);
        Assert.True(bell.Count > 0, $"{name} never rang its bell");
    }

    [Fact]
    public void TheImpossibleWheelTurnsByItselfAndKeepsTurning()
    {
        (ToyWorld w, List<Piece> _) = Put("Impossible wheel");
        w.Run(10);
        double early = Fastest(w);
        w.Run(20);
        Assert.True(early > 0.3 && Fastest(w) > 0.3, $"it turns at {early:F2} then {Fastest(w):F2} rad/s");
    }

    [Fact]
    public void TheMarblesKeepGoingUpTheChimney()
    {
        (ToyWorld w, List<Piece> made) = Put("Marble mountain");
        List<Piece> marbles = made.FindAll(static p => p.Spec.Clear >= 100);
        var low = new HashSet<Piece>();
        var trips = new int[3];
        for (int i = 0; i < 90 * 120; i++)
        {
            w.Step();
            foreach (Piece m in marbles)
            {
                if (m.Body.Position.Y < 1)
                {
                    low.Add(m);
                }
                else if (m.Body.Position.Y > 3.2 && low.Remove(m))
                {
                    trips[i / (30 * 120)]++;
                }
            }
        }

        // it says forever, so the last half minute counts as much as the first
        Assert.True(trips.Min() >= 9, $"trips up the chimney in each half minute: {string.Join(", ", trips)}");
    }

    [Fact]
    public void TheKiteStaysUp()
    {
        (ToyWorld w, List<Piece> made) = Put("Kite");
        Piece kite = made.Find(static p => p.Spec.Tag == "kite")!;
        w.Run(12);
        Assert.True(kite.Body.Position.Y > 1.5, $"the kite is at {kite.Body.Position.Y:F1} m");
    }

    [Fact]
    public void CrittersNeverLeaveTheTrampoline()
    {
        (ToyWorld w, List<Piece> made) = Put("Critter trampoline");
        w.Run(10);
        List<Piece> critters = made.FindAll(static p => p.Spec.Role == Role.Critter);
        Assert.All(critters, static c => Assert.True(KMath.Abs(c.Body.Position.X) < 1.9 && KMath.Abs(c.Body.Position.Z) < 1.9));
        Assert.Contains(critters, static c => c.WorstKnock > 2);
    }

    [Fact]
    public void ACopyDoesWhatTheFirstOneDid()
    {
        (ToyWorld w, List<Piece> made) = Put("Buggy");
        w.Run(1);
        Blueprint print = w.Copy(made[0], "copy");
        Assert.Equal(made.Count, print.Parts.Count);
        Assert.Equal(w.Links.Count, print.Joins.Count);
        Assert.Equal(w.Wires.Count, print.Wires.Count);
        List<Piece> second = w.Put(print, new Vec3d(-8, 0.02, 0));
        w.Seat = second.Find(static p => p.Spec.Role == Role.Seat);
        w.Sticks = new Sticks(1);
        w.Run(3);
        Assert.True(w.Seat!.Body.Position.Z > 12, $"the copy drove {w.Seat.Body.Position.Z:F1} m");
        Assert.True(made[0].Body.Position.Z < 3, "and the first one stayed where it was");
    }

    [Fact]
    public void TheSamePlayGivesTheSameWorld()
    {
        static ulong Play()
        {
            (ToyWorld w, List<Piece> made) = Put("Popper patch");
            w.Run(0.5);
            w.Poke(made[0], Vec3d.Forward, made[0].Body.Position);
            w.Run(3);
            return w.W.Hash();
        }

        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void OnePopperSetsOffThePatch()
    {
        (ToyWorld w, List<Piece> made) = Put("Popper patch");
        w.Run(0.5);
        w.Poke(made[0], Vec3d.Forward, made[0].Body.Position);
        w.Run(4);
        int gone = made.Count(static p => p.Spec.Role == Role.Popper && !p.Body.Alive);
        Assert.True(gone > 5, $"{gone} poppers went off");
    }

    [Fact]
    public void AHandCanBuildACarOutOfLoosePartsAndDriveIt()
    {
        var h = new Hand(false);
        Blueprint Part(string name) => Shelf[name]();
        List<Piece> plank = h.World.Put(Part("Plank"), new Vec3d(0, 0.6, 0));
        plank[0].Spec = plank[0].Spec with { AirCatch = 0 };
        plank[0].Body.AirCatch = 0;

        // the seat first, so that each wheel is wired as it goes on; the yard is stopped while it is built, as a player would
        h.Pace = 0;
        void On(string part, Vec3d at, Tie how)
        {
            List<Piece> made = h.World.Put(Part(part), at);
            h.Grab(made, made[0]);
            while (h.Sticks != how)
            {
                h.Tick(new Hands { LbNow = true });
            }

            h.Tick(default);
            Assert.NotNull(h.Near);
            h.Tick(new Hands { XNow = true });
            Assert.Empty(h.Held);
        }

        On("Seat", new Vec3d(0, 0.68, 0), Tie.Weld);
        foreach (double z in (ReadOnlySpan<double>)[-0.9, 0.9])
        {
            foreach (double x in (ReadOnlySpan<double>)[-0.4, 0.4])
            {
                On("Wheel", new Vec3d(x, 0.28, z), Tie.Motor);
            }
        }

        Assert.Equal(5, h.World.Links.Count);
        Assert.Equal(8, h.World.Wires.Count);
        h.Pace = 1;
        h.World.Seat = h.World.Pieces.First(static p => p.Spec.Role == Role.Seat);
        for (int i = 0; i < 480; i++)
        {
            h.Tick(new Hands { Up = 1 });
        }

        Assert.True(h.World.Seat!.Body.Position.Z > 10, $"it drove {h.World.Seat.Body.Position.Z:F1} m");
    }

    [Fact]
    public void AnythingCanBePickedUpCarriedAndPutDownWhole()
    {
        foreach (string name in (ReadOnlySpan<string>)["Buggy", "Trebuchet", "Glass tower", "Beach walker"])
        {
            var h = new Hand(false);
            List<Piece> made = h.World.Put(Shelf[name](), new Vec3d(0, 0.02, 0));
            int joins = h.World.Links.Count;
            h.Eye = new Vec3d(0, 4, -12);
            h.Tilt = -0.2;
            h.Grab(made, made[0]);
            Vec3d from = made[0].Body.Position;
            for (int i = 0; i < 240; i++)
            {
                h.Tick(new Hands { Look = (0.35, 0) });
            }

            Assert.True(QMath.Len(made[0].Body.Position - from) > 3, $"{name} moved {QMath.Len(made[0].Body.Position - from):F1} m");
            h.Tick(new Hands { ANow = true });
            for (int i = 0; i < 120; i++)
            {
                h.Tick(default);
            }

            Assert.Equal(joins, h.World.Links.Count);
        }
    }

    [Fact]
    public void ACritterCannonDeliversTheMail()
    {
        var h = new Hand(false);
        Dare d = Dares.All.First(static d => d.Name == "Critter mail");
        h.Take(d);
        Piece critter = h.Trying!.Things[0];

        // the hand cannot hold it, but what throws it is the player's business: here, a shove
        critter.Body.Velocity = new Vec3d(0, 14, 16);
        for (int i = 0; i < 2400 && h.Dare is not null; i++)
        {
            h.Tick(default);
        }

        Assert.Null(h.Dare);
        Assert.True(h.Best["Critter mail"] > 20, $"it went {h.Best["Critter mail"]:F1} m");
    }

    [Fact]
    public void EveryDareCanBeSetOutAndIsNotWonByWaiting()
    {
        foreach (Dare d in Dares.All)
        {
            var h = new Hand(false);
            h.Take(d);
            for (int i = 0; i < 360; i++)
            {
                h.Tick(default);
            }

            Assert.True(h.Dare == d && !h.Trying!.Done, $"{d.Name} ended by itself");
        }
    }

    [Fact]
    public void TheSceneOpensPlaysAndReplays()
    {
        static string Play()
        {
            string text = File.ReadAllText(Path.Combine(Root(), "game", "scenes", "toybox.kscene"));
            SceneDoc doc = KotoFiles.ReadScene(text);
            var world = new World();
            SceneLoader.Load(doc, static r => throw new FileNotFoundException(r.Path), world);
            var rt = new GameRuntime(world, doc.Seed, new GameModule());
            string[][] presses = [["toy_y"], ["toy_a"], [], ["toy_a"], ["toy_x"], []];
            foreach (string[] p in presses)
            {
                var values = new SortedDictionary<string, float>(StringComparer.Ordinal);
                foreach (string a in p)
                {
                    values[a] = 1;
                }

                rt.Input = new InputState(values, new SortedSet<string>(p, StringComparer.Ordinal));
                rt.Step();
                rt.Input = InputState.None;
                for (int i = 0; i < 60; i++)
                {
                    rt.Step();
                }
            }

            return rt.Hash();
        }

        Assert.Equal(Play(), Play());
    }

    [Fact]
    public void EveryButtonTheToyboxReadsIsBound()
    {
        InputMap map = InputMap.FromProject(File.ReadAllText(Path.Combine(Root(), "game", "BeforeTheSky.kotoproj")));
        foreach (string a in (ReadOnlySpan<string>)["move_x", "move_y", "look_x", "look_y", "up", "down", "a", "b", "x", "y", "lb", "rb", "pad_x", "pad_y", "l3", "r3", "back"])
        {
            Assert.True(map.Actions.TryGetValue("toy_" + a, out string[]? to) && to.Any(static b => b.Contains("pad/", StringComparison.Ordinal)) && to.Any(static b => b.Contains("key/", StringComparison.Ordinal)), $"toy_{a} needs a pad control and a key");
        }
    }

    private static double Fastest(ToyWorld w) => w.Pieces.Where(static p => p.Body.InvMass > 0).Max(static p => QMath.Len(p.Body.AngularVelocity));

    private static Vec3d Spot(string name) => name == "Paddle boat" ? new Vec3d(Playground.PondX, 0.2, Playground.PondZ) : new Vec3d(0, 0.01, 0);

    private static (ToyWorld World, List<Piece> Made) Put(string name)
    {
        ToyWorld w = Playground.Open();
        return (w, w.Put(Shelf[name](), Spot(name)));
    }

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Koto.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Koto.slnx not found");
    }
}
