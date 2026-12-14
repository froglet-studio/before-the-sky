namespace Koto.Service.Matchmaking;

/// <summary>
/// One party asking for a match. A party is matched whole or not at all.
/// </summary>
/// <param name="Id">Unique id; ties between tickets of the same age break on it (ordinal).</param>
/// <param name="Players">Party size.</param>
/// <param name="Skill">The party's rating.</param>
/// <param name="PingMs">Measured round trip to each region, by region id. A region not listed is unreachable.</param>
/// <param name="EnqueuedAt">When the ticket joined, in seconds.</param>
public sealed record Ticket(string Id, int Players, double Skill, IReadOnlyDictionary<string, int> PingMs, long EnqueuedAt);

/// <summary>A formed match: a region and the tickets in it, oldest first.</summary>
public sealed record Match(string Region, IReadOnlyList<Ticket> Tickets)
{
    /// <summary>Players in the match.</summary>
    public int Players => Tickets.Sum(t => t.Players);
}

/// <summary>
/// How strict the matchmaker is. Ping is a hard cap that never widens; skill starts narrow and widens with waiting.
/// </summary>
/// <param name="MatchSize">Players in a match, exactly.</param>
/// <param name="SkillRange">Skill difference allowed at once.</param>
/// <param name="SkillWidenPerSecond">How much the allowed difference grows per second waited.</param>
/// <param name="MaxSkillRange">The widest it ever gets.</param>
/// <param name="MaxPingMs">No player is ever placed in a region above this.</param>
public sealed record MatchRules(int MatchSize, double SkillRange, double SkillWidenPerSecond, double MaxSkillRange, int MaxPingMs)
{
    /// <summary>The M10 lesson's defaults: groups of four, ±30 widening to ±300 over a minute and a half, 80 ms.</summary>
    public static MatchRules Default { get; } = new(4, 30, 3, 300, 80);

    /// <summary>Allowed skill difference for a ticket that has waited until <paramref name="now"/>.</summary>
    public double SkillWindow(Ticket t, long now) =>
        Math.Min(MaxSkillRange, SkillRange + SkillWidenPerSecond * Math.Max(0, now - t.EnqueuedAt));
}
