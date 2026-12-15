namespace BeforeTheSky.Labs;

/// <summary>
/// One ability in a vessel's kit: its id (which function runs it), its name and line of text, and its numbers. Every
/// ability reads only the numbers it needs; the rest stay 0.
/// </summary>
public sealed class AbilityDef
{
    /// <summary>Which function runs it: causeway, kicker, bore, scoop, clamp, surge, lance, bolt, walls, pillar, sinkhole, blink, rewind, pivot, overload or harpoon.</summary>
    public required string Id { get; init; }

    /// <summary>What the player calls it (a plain working label, not canon).</summary>
    public required string Name { get; init; }

    /// <summary>One line on what it does.</summary>
    public required string Text { get; init; }

    /// <summary>Metres ahead it begins.</summary>
    public double Start { get; init; }

    /// <summary>Metres long.</summary>
    public double Len { get; init; }

    /// <summary>Metres of climb at its start.</summary>
    public double Ramp { get; init; }

    /// <summary>Metres it rises.</summary>
    public double Rise { get; init; }

    /// <summary>Half-width, metres.</summary>
    public double Half { get; init; }

    /// <summary>Side slope, metres down per metre out.</summary>
    public double Shoulder { get; init; }

    /// <summary>Seconds it lasts, or takes to lay in.</summary>
    public double Dur { get; init; }

    /// <summary>Grip multiplier.</summary>
    public double Grip { get; init; }

    /// <summary>Pull multiplier.</summary>
    public double Pull { get; init; }

    /// <summary>g pressed along the ground's normal.</summary>
    public double Pin { get; init; }

    /// <summary>Metres deep.</summary>
    public double Depth { get; init; }

    /// <summary>Metres of reach.</summary>
    public double Range { get; init; }

    /// <summary>Degrees either side of ahead.</summary>
    public double Cone { get; init; }

    /// <summary>Damage.</summary>
    public double Dmg { get; init; }

    /// <summary>m/s of shove.</summary>
    public double Shove { get; init; }

    /// <summary>Metres ahead of the vessel.</summary>
    public double Ahead { get; init; }

    /// <summary>Radius, metres.</summary>
    public double R { get; init; }

    /// <summary>Height, metres.</summary>
    public double H { get; init; }

    /// <summary>The vessel's own steps per world step.</summary>
    public double Rate { get; init; }

    /// <summary>Metres a bolt leaps on.</summary>
    public double Chain { get; init; }

    /// <summary>Damage of the leap.</summary>
    public double ChainDmg { get; init; }

    /// <summary>Seconds between laying stretches.</summary>
    public double Every { get; init; }

    /// <summary>Metres out from the centre line.</summary>
    public double Off { get; init; }

    /// <summary>Seconds back.</summary>
    public double Back { get; init; }

    /// <summary>Degrees of turn.</summary>
    public double Angle { get; init; }

    /// <summary>Metres folded ahead.</summary>
    public double Dist { get; init; }

    /// <summary>Damage a second.</summary>
    public double Dps { get; init; }
}

/// <summary>A vessel: a body from the prototype (exact craft physics) and its four abilities, one per element.</summary>
/// <param name="Id">hauler, racer, strider or runner.</param>
/// <param name="Name">A plain working label.</param>
/// <param name="Text">One line on how it plays.</param>
/// <param name="Body">The prototype's craft it drives on (see <see cref="Sim.CraftSpec.Of"/>).</param>
/// <param name="Hull">Its hull colour, hex.</param>
/// <param name="Trim">Its trim colour, hex.</param>
/// <param name="Glow">Its glow colour, hex.</param>
/// <param name="Kit">Its abilities by element: C, M, S, T.</param>
public sealed record VesselDef(string Id, string Name, string Text, string Body, string Hull, string Trim, string Glow, IReadOnlyDictionary<char, AbilityDef> Kit);

/// <summary>What happens when a cast pours one element onto ground holding another.</summary>
/// <param name="Name">The reaction's name.</param>
/// <param name="Text">One line on it.</param>
/// <param name="ConvertTo">The element the held one turns into, one unit for one; none when it does not convert.</param>
/// <param name="Spend">The element spent at once (the blast uses it up); none when nothing is spent.</param>
/// <param name="BurstR">A blast's radius, metres (0 for none).</param>
/// <param name="BurstDmg">A blast's damage.</param>
/// <param name="BurstShove">A blast's shove, m/s (negative drags in).</param>
/// <param name="LensDmg">Damage to every rig over thinned space (0 for none).</param>
/// <param name="LensPad">Metres round a rig that count as over thinned space.</param>
/// <param name="Hold">Whether it holds the field (Time).</param>
public sealed record ReactionDef(string Name, string Text, char ConvertTo = ' ', char Spend = ' ', double BurstR = 0, double BurstDmg = 0, double BurstShove = 0, double LensDmg = 0, double LensPad = 0, bool Hold = false);

/// <summary>
/// The vessel kits lab's data, ported from the browser lab (labs/vessel-kits/src/kits.js) unchanged. PROVISIONAL
/// (VISION 9.3): every rate, cost and size is a first guess, kept here so tuning is a pass over one file.
/// A vessel is Terminal technology: its body drives on the prototype's exact craft physics and its four abilities are
/// aphysical and paid for in crystals. Mass adds to the land, Time manoeuvres, Space subtracts, Charge attacks.
/// Names here are plain working labels, not canon.
/// </summary>
public static class KitRules
{
    /// <summary>The elements in Cosmic Shore's HUD order.</summary>
    public static readonly char[] Order = ['C', 'M', 'S', 'T'];

    /// <summary>The element's name.</summary>
    /// <param name="el">C, M, S or T.</param>
    public static string ElementName(char el) => el switch
    {
        'C' => "Charge",
        'M' => "Mass",
        'S' => "Space",
        _ => "Time",
    };

    /// <summary>The element's colour, hex.</summary>
    /// <param name="el">C, M, S or T.</param>
    public static string ElementHex(char el) => el switch
    {
        'C' => "#f2c14e",
        'M' => "#e0533d",
        'S' => "#5ec8d8",
        _ => "#b07cf0",
    };

    /// <summary>Crystals a cast spends.</summary>
    public const int Cost = 1;

    /// <summary>The most of each element a vessel holds.</summary>
    public const int Tank = 3;

    /// <summary>What each tank starts with.</summary>
    public const int TankStart = 3;

    /// <summary>Crystal spires of each element on the land.</summary>
    public const int Spires = 3;

    /// <summary>Metres: drive this close to a spire to take its crystal.</summary>
    public const double Reach = 5.5;

    /// <summary>Seconds before a taken spire grows a new crystal.</summary>
    public const double Regrow = 12;

    /// <summary>Metres from the start where spires grow, nearest and furthest.</summary>
    public const double SpreadNear = 30, SpreadFar = 140;

    /// <summary>Seconds between two casts of the same slot.</summary>
    public const double Gap = 0.35;

    /// <summary>How far the magic may dig below and raise above the land as it began, metres.</summary>
    public const double Dig = 14, Raise = 10;

    /// <summary>The most of one element a cell holds.</summary>
    public const double Cap = 1.5;

    /// <summary>Below this a cell's field is gone.</summary>
    public const double Floor = 0.05;

    /// <summary>A cell needs this much of an element for a cast of another to react with it.</summary>
    public const double React = 0.25;

    /// <summary>Seconds between fades.</summary>
    public const double FadeTick = 0.1;

    /// <summary>Seconds for each element's field to fade to 1/e.</summary>
    /// <param name="el">C, M, S or T.</param>
    public static double Life(char el) => el switch
    {
        'C' => 10,
        'M' => 25,
        'S' => 14,
        _ => 12,
    };

    /// <summary>Charged ground: damage a second to rigs on it, at strength 1.</summary>
    public const double ChargeDps = 3;

    /// <summary>Energized heavy matter: share of a rig's speed it takes, at strength 1.</summary>
    public const double MassSlow = 0.6;

    /// <summary>Thinned space: share of the vessel's weight it takes away, at strength 1.</summary>
    public const double SpaceLift = 0.65;

    /// <summary>Slowed time: share of a rig's speed it takes, at strength 1.</summary>
    public const double TimeSlow = 0.7;

    /// <summary>Slowed time: how much slower other fields there fade, at strength 1.</summary>
    public const double TimeHold = 0.9;

    /// <summary>Mass and Space together throw a vessel up: each needs this much.</summary>
    public const double SpringNeed = 0.3;

    /// <summary>The spring's kick, m/s.</summary>
    public const double SpringKick = 11;

    /// <summary>Seconds before the spring can throw again.</summary>
    public const double SpringGap = 1;

    /// <summary>The practice rigs: how many, their health, seconds to come back, the ring they circle, their speeds.</summary>
    public const int RigCount = 8;

    /// <summary>A rig's health.</summary>
    public const double RigHp = 10;

    /// <summary>Seconds before a downed rig comes back.</summary>
    public const double RigRespawn = 8;

    /// <summary>The ring rigs circle, metres from the start.</summary>
    public const double RingNear = 35, RingFar = 110;

    /// <summary>Rig speeds, m/s.</summary>
    public const double RigSlow = 4, RigFast = 9;

    /// <summary>
    /// Pour one element onto ground holding another: "C&gt;M" reads "Charge poured onto Mass". Live rock and Hollow
    /// convert one unit for one (Garrett, 13 Dec 2026: effects convert, the Ledger still balances), as the labs' shared
    /// table (labs/shared/etherion.js) says.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, ReactionDef> Reactions = new Dictionary<string, ReactionDef>
    {
        ["C>M"] = new("Live rock", "Charge turns Mass-laid matter into charged matter", ConvertTo: 'C'),
        ["S>M"] = new("Hollow", "Space hollows Mass-laid matter: room where weight was", ConvertTo: 'S'),
        ["M>C"] = new("Grounding", "Mass grounds charged ground in one blast", Spend: 'C', BurstR: 14, BurstDmg: 6, BurstShove: 10),
        ["S>C"] = new("Spark rift", "Space rips charged ground open: a blast that drags rigs in", Spend: 'C', BurstR: 20, BurstDmg: 5, BurstShove: -14),
        ["C>S"] = new("Arc lens", "Charge poured into thinned space leaps to every rig over it", LensDmg: 4, LensPad: 4),
        ["T>C"] = new("Held storm", "Time holds charged ground: it shocks far longer", Hold: true),
        ["T>M"] = new("Held stone", "Time holds Mass-laid matter: it stays energized", Hold: true),
        ["T>S"] = new("Held hollow", "Time holds thinned space: the float lasts", Hold: true),
    };

    /// <summary>The four vessels, in the order A swaps through them.</summary>
    public static readonly VesselDef[] Vessels =
    [
        new("hauler", "Hauler", "Heavy and slow. Builds roads, cuts roads, grips anything.", "hauler", "#4a5263", "#e0533d", "#5ec8d8", new Dictionary<char, AbilityDef>
        {
            ['M'] = new() { Id = "causeway", Name = "Causeway", Text = "Lays a raised road ahead: a ramp up, then level. Fills dips and water.", Start = 2, Len = 28, Ramp = 9, Rise = 2.4, Half = 2.6, Shoulder = 1.0, Dur = 0.5 },
            ['T'] = new() { Id = "clamp", Name = "Clamp", Text = "For 3 s the wheels lock to the land: triple grip, more pull, pinned down. Climb walls.", Dur = 3, Grip = 3, Pull = 1.5, Pin = 1.2 },
            ['S'] = new() { Id = "bore", Name = "Bore", Text = "Cuts everything ahead down to the level you stand on: a road through any hill.", Start = 1.5, Len = 30, Half = 3.5, Depth = 0.4, Shoulder = 1.2, Dur = 0.6 },
            ['C'] = new() { Id = "lance", Name = "Lance", Text = "A cone of lightning ahead: 6 to every rig within 28 m, and a hard shove.", Range = 28, Cone = 35, Dmg = 6, Shove = 12 },
        }),
        new("racer", "Racer", "Light, quick and hovering: skims water. Kicks up jumps, scoops the land away, runs on its own fast clock.", "skimmer", "#dfe5ef", "#5ec8d8", "#b07cf0", new Dictionary<char, AbilityDef>
        {
            ['M'] = new() { Id = "kicker", Name = "Kicker", Text = "Throws up a short, steep jump just ahead.", Ahead = 6, R = 3.6, H = 3.4, Len = 10, Dur = 0.3 },
            ['T'] = new() { Id = "surge", Name = "Surge", Text = "For 1.6 s the Racer runs on its own clock, twice as fast as the world.", Dur = 1.6, Rate = 2 },
            ['S'] = new() { Id = "scoop", Name = "Scoop", Text = "Takes a round bite out of the land ahead: anything above your level within 9 m is gone.", Ahead = 14, R = 9, Depth = 3, Dur = 0.35 },
            ['C'] = new() { Id = "bolt", Name = "Bolt", Text = "A bolt to the nearest rig ahead within 60 m (5), which leaps on to one more within 20 m (3).", Range = 60, Cone = 75, Dmg = 5, Chain = 20, ChainDmg = 3 },
        }),
        new("strider", "Strider", "Tall springs and big wheels: soaks up anything, paddles water. Walls itself in, rewinds its mistakes.", "strider", "#3b2f4e", "#f2c14e", "#e0533d", new Dictionary<char, AbilityDef>
        {
            ['M'] = new() { Id = "walls", Name = "Walls", Text = "For 2.5 s, berms rise on both sides of your track as you drive: a half-pipe of your own.", Dur = 2.5, Every = 0.1, Off = 4.2, Half = 1.4, Rise = 2.6, Len = 4 },
            ['T'] = new() { Id = "rewind", Name = "Rewind", Text = "Back to where you were 3 s ago, moving as you were then.", Back = 3 },
            ['S'] = new() { Id = "sinkhole", Name = "Sinkhole", Text = "Opens a pit under the nearest rig ahead within 50 m (or 20 m ahead): it is stuck in it.", Range = 50, Cone = 60, Ahead = 20, R = 6, Depth = 5, Dur = 0.4 },
            ['C'] = new() { Id = "overload", Name = "Overload", Text = "A pulse all round you: 5 to every rig within 16 m, thrown outward. Leaves the ground charged.", R = 16, Dmg = 5, Shove = 14 },
        }),
        new("runner", "Runner", "A light buggy that never takes the long way: pillars up, pivots on a dime, blinks through hills.", "buggy", "#16303a", "#5ec8d8", "#f2c14e", new Dictionary<char, AbilityDef>
        {
            ['M'] = new() { Id = "pillar", Name = "Pillar", Text = "A column of rock shoots up under you and pops you into the air. The tower stays.", R = 3, Rise = 4.5, Dur = 0.4 },
            ['T'] = new() { Id = "pivot", Name = "Pivot", Text = "Turn 90° the way you steer (180° with the stick centred), keeping every bit of speed.", Angle = 90 },
            ['S'] = new() { Id = "blink", Name = "Blink", Text = "Fold 25 m ahead through anything. The space you leave is taken out of the land.", Dist = 25, R = 4.5, Depth = 2.5, Dur = 0.2 },
            ['C'] = new() { Id = "harpoon", Name = "Harpoon", Text = "Spears the nearest rig ahead within 40 m (3) and drags it to you for 3 s, shocking it (1.5 a second).", Range = 40, Cone = 45, Dmg = 3, Dps = 1.5, Dur = 3, Pull = 9 },
        }),
    ];

    /// <summary>A vessel by id (the Hauler for an unknown id).</summary>
    /// <param name="id">hauler, racer, strider or runner.</param>
    public static VesselDef Vessel(string? id) => Array.Find(Vessels, v => v.Id == id) ?? Vessels[0];
}
