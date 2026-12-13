namespace Koto.Service.Matchmaking;

/// <summary>
/// Groups waiting tickets into matches, ping first, then skill. Each <see cref="Tick"/> takes the oldest unmatched
/// ticket as the anchor, tries its regions from lowest ping, and fills the match with the oldest compatible tickets:
/// every member under <see cref="MatchRules.MaxPingMs"/> in that region, and each pair's skill gap inside both
/// tickets' windows. Deterministic: the result depends only on the tickets and the time, never on the order they
/// were added in.
/// </summary>
public sealed class Matchmaker(MatchRules rules)
{
    private readonly SortedSet<Ticket> _waiting = new(Comparer<Ticket>.Create(static (a, b) =>
    {
        int c = a.EnqueuedAt.CompareTo(b.EnqueuedAt);
        return c != 0 ? c : string.CompareOrdinal(a.Id, b.Id);
    }));
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);

    /// <summary>The rules in use.</summary>
    public MatchRules Rules { get; } = rules;
    /// <summary>Tickets still waiting.</summary>
    public int Waiting => _waiting.Count;

    /// <summary>Adds a ticket. A party bigger than a match, or with no reachable region, is refused up front.</summary>
    public void Add(Ticket ticket)
    {
        if (ticket.Players < 1 || ticket.Players > Rules.MatchSize)
            throw new ArgumentException($"A party of {ticket.Players} can't fit a match of {Rules.MatchSize}.");
        if (!ticket.PingMs.Values.Any(p => p <= Rules.MaxPingMs))
            throw new ArgumentException($"{ticket.Id} has no region under {Rules.MaxPingMs} ms.");
        if (!_ids.Add(ticket.Id)) throw new ArgumentException($"{ticket.Id} is already waiting.");
        _waiting.Add(ticket);
    }

    /// <summary>Withdraws a ticket (the party gave up). Returns whether it was waiting.</summary>
    public bool Cancel(string id)
    {
        if (!_ids.Remove(id)) return false;
        _waiting.RemoveWhere(t => t.Id == id);
        return true;
    }

    /// <summary>Forms every match possible at <paramref name="now"/> and removes their tickets.</summary>
    public IReadOnlyList<Match> Tick(long now)
    {
        var matches = new List<Match>();
        var used = new HashSet<string>(StringComparer.Ordinal);
        var order = _waiting.ToList();
        foreach (var anchor in order)
        {
            if (used.Contains(anchor.Id)) continue;
            var match = TryBuild(anchor, order, used, now);
            if (match is null) continue;
            matches.Add(match);
            foreach (var t in match.Tickets) used.Add(t.Id);
        }
        foreach (var id in used) Cancel(id);
        return matches;
    }

    private Match? TryBuild(Ticket anchor, List<Ticket> order, HashSet<string> used, long now)
    {
        var regions = anchor.PingMs.Where(kv => kv.Value <= Rules.MaxPingMs)
            .OrderBy(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key);
        foreach (var region in regions)
        {
            var picked = new List<Ticket> { anchor };
            int players = anchor.Players;
            foreach (var t in order)
            {
                if (players == Rules.MatchSize) break;
                if (t == anchor || used.Contains(t.Id) || players + t.Players > Rules.MatchSize) continue;
                if (!t.PingMs.TryGetValue(region, out int ping) || ping > Rules.MaxPingMs) continue;
                if (!picked.All(p => SkillFits(p, t, now))) continue;
                picked.Add(t);
                players += t.Players;
            }
            if (players == Rules.MatchSize) return new Match(region, picked);
        }
        return null;
    }

    private bool SkillFits(Ticket a, Ticket b, long now)
    {
        double gap = Math.Abs(a.Skill - b.Skill);
        return gap <= Rules.SkillWindow(a, now) && gap <= Rules.SkillWindow(b, now);
    }
}
