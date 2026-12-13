namespace BeforeTheSky.Sim;

// The prototype's tables (src/sim/world.js), by what each thing does. Display names and text are not here: they
// are the setting's, and live with the canon (see CLAUDE.md). Code refers to things by these mechanical ids.

/// <summary>The kinds of foe, named by how they fight. The order is fixed: zone kinds share these numbers.</summary>
public enum FoeType
{
    /// <summary>Runs in and lunges into its mark.</summary>
    Melee,

    /// <summary>Keeps its range and shells the road ahead; its mark leaves a crater.</summary>
    Ranged,

    /// <summary>Slow and heavy; its mark follows it and heaves the ground.</summary>
    Heavy,

    /// <summary>Does not move; breeds foes every few beats.</summary>
    Nest,

    /// <summary>Marks a lane through the craft and charges down it.</summary>
    Charger,

    /// <summary>A fast armoured car that circles at range.</summary>
    Rig,

    /// <summary>A slow heavy car with an armoured front.</summary>
    HeavyRig,

    /// <summary>Travels under the ground and surfaces in its mark.</summary>
    Burrow,

    /// <summary>Marks far down the road ahead.</summary>
    Lead,

    /// <summary>Armoured: guns barely scratch it.</summary>
    Armoured,

    /// <summary>A boss that stomps and furrows, kept to its ground.</summary>
    BossStomp,

    /// <summary>A boss that flies, cages the craft in marks and dives.</summary>
    BossFlyer,

    /// <summary>A boss that strikes the road behind and rises under the craft.</summary>
    BossSerpent,

    /// <summary>A boss that drives: broadsides and long charges.</summary>
    BossRig,
}

/// <summary>What a mark is. The first fourteen are the foe types' own marks.</summary>
public enum ZoneKind
{
    /// <summary>A melee foe's mark.</summary>
    Melee,

    /// <summary>A ranged foe's mark.</summary>
    Ranged,

    /// <summary>A heavy foe's mark.</summary>
    Heavy,

    /// <summary>Unused (a nest makes no mark).</summary>
    Nest,

    /// <summary>A charger's mark.</summary>
    Charger,

    /// <summary>A rig's mark.</summary>
    Rig,

    /// <summary>A heavy rig's mark.</summary>
    HeavyRig,

    /// <summary>The burrowing foe's mark.</summary>
    Burrow,

    /// <summary>A lead foe's mark.</summary>
    Lead,

    /// <summary>An armoured foe's mark.</summary>
    Armoured,

    /// <summary>The stomping boss's plain mark.</summary>
    BossStomp,

    /// <summary>The flying boss's plain mark.</summary>
    BossFlyer,

    /// <summary>The serpent boss's plain mark.</summary>
    BossSerpent,

    /// <summary>The rig boss's plain mark.</summary>
    BossRig,

    /// <summary>One mark of a lane a foe charges down.</summary>
    Lance,

    /// <summary>One mark of a wall across the road.</summary>
    Broadside,

    /// <summary>Where the flyer dives.</summary>
    Dive,

    /// <summary>One mark of a ring about the craft.</summary>
    Cage,

    /// <summary>Where the serpent rises.</summary>
    Rise,

    /// <summary>A mark on the road behind.</summary>
    Wake,

    /// <summary>One mark of a furrow.</summary>
    Furrow,

    /// <summary>A storm's bolt.</summary>
    Bolt,

    /// <summary>One mark of a quake's fault line.</summary>
    Fault,
}

/// <summary>A foe type's measures.</summary>
public sealed class FoeDef
{
    /// <summary>Hit points.</summary>
    public double Hp;

    /// <summary>Top speed, m/s.</summary>
    public double Speed;

    /// <summary>Body radius, metres.</summary>
    public double R;

    /// <summary>How near the craft (or convoy) must be for it to mark, metres.</summary>
    public double Reach;

    /// <summary>Its mark's radius, metres.</summary>
    public double Zone;

    /// <summary>Its mark's damage.</summary>
    public double Dmg;

    /// <summary>The range it keeps, metres (0: none).</summary>
    public double Keep;

    /// <summary>It drives like a car.</summary>
    public bool Car;

    /// <summary>Turn-rate multiplier for a car (0: 1).</summary>
    public double Turn;

    /// <summary>Damage share from guns and rams at its front (0: none).</summary>
    public double Front;

    /// <summary>A heavy body.</summary>
    public bool Heavy;

    /// <summary>How far from home it follows, metres (0: anywhere).</summary>
    public double Leash;

    /// <summary>A boss.</summary>
    public bool Boss;

    /// <summary>It flies at this height, metres (0: it walks).</summary>
    public double Fly;

    /// <summary>Seconds of the craft's velocity its mark leads by (0: the default).</summary>
    public double LeadT;

    /// <summary>Damage share from guns (0: full).</summary>
    public double Armour;

    /// <summary>Score for felling it.</summary>
    public double Points;

    /// <summary>Shards it carries.</summary>
    public double Shards;
}

/// <summary>A mission tier's measures.</summary>
public sealed class TierDef
{
    /// <summary>Goals to place.</summary>
    public int Posts;

    /// <summary>Beats before nightfall.</summary>
    public int Clock;

    /// <summary>Guards at each goal.</summary>
    public int Guards;

    /// <summary>Nests between the goals.</summary>
    public int Nests;

    /// <summary>Roaming rigs.</summary>
    public int Rigs;

    /// <summary>The most foes alive before nests stop breeding.</summary>
    public int Cap;

    /// <summary>A nest breeds every this many beats.</summary>
    public int Every;

    /// <summary>The foe types this tier fields, in order.</summary>
    public FoeType[] Kinds = [];

    /// <summary>A copy, to override for one placement.</summary>
    public TierDef Copy() => (TierDef)MemberwiseClone();
}

/// <summary>A gun's measures.</summary>
public sealed class GunDef
{
    /// <summary>Seconds between shots.</summary>
    public double Every;

    /// <summary>Damage a hit.</summary>
    public double Dmg;

    /// <summary>Range, metres.</summary>
    public double Range;

    /// <summary>Half-angle of its cone, radians.</summary>
    public double Cone;

    /// <summary>Heat a shot.</summary>
    public double Heat;

    /// <summary>bolt, scatter, lance, mortar or seeker.</summary>
    public string Kind = "bolt";

    /// <summary>Splash damage to those beside the target (0: none).</summary>
    public double Splash;

    /// <summary>Splash or burst radius, metres.</summary>
    public double SplashR;

    /// <summary>A mortar shell's flight time, seconds.</summary>
    public double Flight;

    /// <summary>How long a shell's burst tosses foes, seconds (0: none).</summary>
    public double Toss;
}

/// <summary>A vehicle's move on the hop button.</summary>
public sealed class MoveDef
{
    /// <summary>In the air it slams straight down.</summary>
    public bool Air;

    /// <summary>Hop multiplier (0: 1).</summary>
    public double Hop;

    /// <summary>Dash speed (0: no dash).</summary>
    public double Dash;

    /// <summary>Glide seconds (0: no glide).</summary>
    public double Glide;
}

/// <summary>The four pilots, by their element.</summary>
public enum Pilot
{
    /// <summary>Charge (C): hull 22, the buggy.</summary>
    Charge,

    /// <summary>Mass (M): hull 30, the hauler.</summary>
    Mass,

    /// <summary>Space (S): hull 23, the skimmer.</summary>
    Space,

    /// <summary>Time (T): hull 28, the strider.</summary>
    Time,
}

/// <summary>How a mission ended.</summary>
public enum EndReason
{
    /// <summary>Still going.</summary>
    None,

    /// <summary>Every goal done.</summary>
    Won,

    /// <summary>Night fell first.</summary>
    Night,

    /// <summary>The hull ran out.</summary>
    Wrecked,

    /// <summary>The craft sank or fell off the world.</summary>
    Sank,

    /// <summary>The convoy was destroyed.</summary>
    ConvoyLost,

    /// <summary>A rival crossed the last gate first.</summary>
    RivalWon,
}

/// <summary>The tables.</summary>
public static class Defs
{
    /// <summary>Seconds in a beat.</summary>
    public const double Beat = 6;

    /// <summary>Share of the beat at which marks stop moving.</summary>
    public const double Plant = 0.65;

    /// <summary>Sim steps a second.</summary>
    public const int Hz = 120;

    /// <summary>A post lights within this many metres.</summary>
    public const double PostR = 13;

    /// <summary>The plain d20's faces.</summary>
    public static readonly char[] Plain = "AAAAAAAAAAAAAAAMCSTO".ToCharArray();

    /// <summary>The elements, in order.</summary>
    public static readonly char[] Els = ['M', 'C', 'S', 'T'];

    /// <summary>The Omni d12: two of every symbol.</summary>
    public static readonly char[] OmniDie = ['M', 'M', 'C', 'C', 'S', 'S', 'T', 'T', 'O', 'O', 'A', 'A'];

    /// <summary>An element d8: four of its own, one of each other, and Omni.</summary>
    /// <param name="el">The element.</param>
    public static char[] ElDie(char el)
    {
        var d = new List<char> { el, el, el, el };
        foreach (char e in Els)
        {
            if (e != el)
            {
                d.Add(e);
            }
        }

        d.Add('O');
        return [.. d];
    }

    /// <summary>The tiers, 1 to 3.</summary>
    public static readonly TierDef[] Tiers =
    [
        new TierDef(),
        new TierDef { Posts = 4, Clock = 26, Guards = 1, Nests = 2, Cap = 6, Every = 3, Kinds = [FoeType.Melee, FoeType.Melee, FoeType.Ranged, FoeType.Lead] },
        new TierDef
        {
            Posts = 5, Clock = 24, Guards = 2, Nests = 3, Rigs = 1, Cap = 11, Every = 2,
            Kinds = [FoeType.Melee, FoeType.Ranged, FoeType.Lead, FoeType.Heavy, FoeType.Armoured, FoeType.Charger],
        },
        new TierDef
        {
            Posts = 6, Clock = 21, Guards = 3, Nests = 4, Rigs = 2, Cap = 16, Every = 2,
            Kinds = [FoeType.Melee, FoeType.Lead, FoeType.Ranged, FoeType.Burrow, FoeType.Heavy, FoeType.Armoured, FoeType.Charger],
        },
    ];

    /// <summary>The foe types' measures, indexed by <see cref="FoeType"/>.</summary>
    public static readonly FoeDef[] Foes =
    [
        new FoeDef { Hp = 6, Speed = 15, R = 1.4, Reach = 26, Zone = 5, Dmg = 3, Points = 100, Shards = 1 },
        new FoeDef { Hp = 6, Speed = 11, R = 1.3, Reach = 70, Zone = 7, Dmg = 4, Keep = 42, Points = 150, Shards = 1 },
        new FoeDef { Hp = 16, Speed = 8, R = 2.4, Reach = 30, Zone = 12, Dmg = 5, Points = 300, Shards = 3 },
        new FoeDef { Hp = 18, Speed = 0, R = 3.2, Reach = 0, Zone = 0, Dmg = 0, Points = 500, Shards = 3 },
        new FoeDef { Hp = 6, Speed = 9, R = 1.3, Reach = 60, Zone = 3.5, Dmg = 4, Points = 160, Shards = 1 },
        new FoeDef { Hp = 16, Speed = 25, R = 2.0, Reach = 80, Zone = 4, Dmg = 4, Car = true, Keep = 30, Points = 450, Shards = 0 },
        new FoeDef { Hp = 34, Speed = 17, R = 2.8, Reach = 55, Zone = 6, Dmg = 6, Car = true, Keep = 16, Turn = 0.55, Front = 0.35, Points = 800, Shards = 0 },
        new FoeDef { Hp = 8, Speed = 13, R = 1.4, Reach = 40, Zone = 5, Dmg = 4, Points = 200, Shards = 2 },
        new FoeDef { Hp = 4, Speed = 18, R = 1.1, Reach = 45, Zone = 4.5, Dmg = 3, LeadT = 2.0, Points = 120, Shards = 1 },
        new FoeDef { Hp = 14, Speed = 7, R = 2.0, Reach = 28, Zone = 7, Dmg = 4, Armour = 0.35, Points = 350, Shards = 3 },
        new FoeDef { Hp = 95, Speed = 6.5, R = 6, Reach = 95, Zone = 13, Dmg = 5, Heavy = true, Leash = 45, Boss = true, Points = 3000 },
        new FoeDef { Hp = 100, Speed = 11, R = 4, Reach = 110, Zone = 4.5, Dmg = 4, Leash = 55, Boss = true, Keep = 26, Fly = 6, Points = 3000 },
        new FoeDef { Hp = 100, Speed = 14, R = 3, Reach = 120, Zone = 4, Dmg = 4, Leash = 70, Boss = true, Keep = 20, Points = 3000 },
        new FoeDef { Hp = 95, Speed = 19, R = 4.5, Reach = 110, Zone = 4.5, Dmg = 5, Boss = true, Car = true, Keep = 26, Turn = 0.6, Heavy = true, Points = 3000 },
    ];

    /// <summary>The bosses in the order a seed picks them (the prototype's order).</summary>
    public static readonly FoeType[] Bosses = [FoeType.BossFlyer, FoeType.BossStomp, FoeType.BossSerpent, FoeType.BossRig];

    /// <summary>The elite affixes, in order.</summary>
    public static readonly string[] Affixes = ["swift", "mending", "splitting", "warded"];

    /// <summary>Each vehicle's own gun.</summary>
    public static GunDef Gun(string vehicle) => vehicle switch
    {
        "hauler" => new GunDef { Every = 0.95, Dmg = 3, Splash = 1.2, SplashR = 6, Range = 40, Cone = 0.6, Heat = 0.2, Kind = "scatter" },
        "skimmer" => new GunDef { Every = 0.28, Dmg = 1.5, Range = 80, Cone = 0.2, Heat = 0.08, Kind = "lance" },
        "strider" => new GunDef { Every = 0.95, Dmg = 4.5, SplashR = 6, Range = 70, Cone = 0.75, Heat = 0.22, Kind = "mortar", Flight = 0.7 },
        "glider" => new GunDef { Every = 0.42, Dmg = 0.8, Range = 55, Cone = 1.1, Heat = 0.09, Kind = "seeker" },
        _ => new GunDef { Every = 0.16, Dmg = 1, Range = 48, Cone = 0.42, Heat = 0.075, Kind = "bolt" },
    };

    /// <summary>The weapon crates' borrowed guns, in the order they come round.</summary>
    public static readonly string[] RelicRing = ["rail", "swarm", "quake"];

    /// <summary>A borrowed gun.</summary>
    public static GunDef Relic(string kind) => kind switch
    {
        "rail" => new GunDef { Every = 0.45, Dmg = 2.5, Range = 95, Cone = 0.3, Heat = 0, Kind = "lance" },
        "swarm" => new GunDef { Every = 0.12, Dmg = 0.7, Range = 60, Cone = 1.3, Heat = 0, Kind = "seeker" },
        _ => new GunDef { Every = 0.7, Dmg = 4.5, SplashR = 8, Range = 80, Cone = 0.9, Heat = 0, Kind = "mortar", Flight = 0.7, Toss = 0.7 },
    };

    /// <summary>Each vehicle's move.</summary>
    public static MoveDef Move(string vehicle) => vehicle switch
    {
        "hauler" => new MoveDef { Air = true, Hop = 0.8 },
        "skimmer" => new MoveDef { Dash = 15 },
        "strider" => new MoveDef { Hop = 1.45 },
        "glider" => new MoveDef { Glide = 2.6 },
        _ => new MoveDef(),
    };

    /// <summary>The pilots in the prototype's order.</summary>
    public static readonly Pilot[] Pilots = [Pilot.Charge, Pilot.Mass, Pilot.Space, Pilot.Time];

    /// <summary>A pilot's element.</summary>
    public static char El(Pilot p) => p switch
    {
        Pilot.Charge => 'C',
        Pilot.Mass => 'M',
        Pilot.Space => 'S',
        _ => 'T',
    };

    /// <summary>A pilot's hull.</summary>
    public static double Hull(Pilot p) => p switch
    {
        Pilot.Charge => 22,
        Pilot.Mass => 30,
        Pilot.Space => 23,
        _ => 28,
    };

    /// <summary>A pilot's own vehicle.</summary>
    public static string Vehicle(Pilot p) => p switch
    {
        Pilot.Charge => "buggy",
        Pilot.Mass => "hauler",
        Pilot.Space => "skimmer",
        _ => "strider",
    };

    /// <summary>The mission kinds.</summary>
    public static readonly string[] Kinds = ["posts", "hunt", "salvage", "convoy", "survive", "rally", "boss"];
}
