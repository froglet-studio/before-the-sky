using Koto.Service.Matchmaking;

namespace Koto.Service.Tests;

/// <summary>M10 matchmaking bars: ping first, skill widens with waiting, parties stay whole, same input same matches.</summary>
public class MatchmakingBars
{
    private static readonly MatchRules Rules = MatchRules.Default;

    private static Ticket T(string id, double skill, int eu, int us, long at = 0, int players = 1)
    {
        var ping = new Dictionary<string, int> { ["eu"] = eu, ["us"] = us };
        return new Ticket(id, players, skill, ping, at);
    }

    [Fact]
    public void Close_players_match_at_once_in_their_nearest_region()
    {
        var mm = new Matchmaker(Rules);
        foreach (var t in new[] { T("a", 1000, 20, 140), T("b", 1010, 30, 120), T("c", 990, 25, 150), T("d", 1005, 40, 110) }) mm.Add(t);
        var m = Assert.Single(mm.Tick(0));
        Assert.Equal("eu", m.Region);
        Assert.Equal(4, m.Players);
        Assert.Equal(0, mm.Waiting);
    }

    [Fact]
    public void Ping_never_widens_however_long_they_wait()
    {
        var mm = new Matchmaker(Rules);
        // Three in eu, one who can only reach eu at 200 ms.
        foreach (var t in new[] { T("a", 1000, 20, 300), T("b", 1000, 20, 300), T("c", 1000, 20, 300), T("far", 1000, 200, 60) }) mm.Add(t);
        Assert.Empty(mm.Tick(0));
        Assert.Empty(mm.Tick(100_000));
        Assert.Equal(4, mm.Waiting);
    }

    [Fact]
    public void Skill_widens_with_waiting_until_they_match()
    {
        var mm = new Matchmaker(Rules);
        foreach (var t in new[] { T("a", 1000, 20, 200), T("b", 1000, 20, 200), T("c", 1000, 20, 200), T("d", 1150, 20, 200) }) mm.Add(t);
        Assert.Empty(mm.Tick(0)); // gap 150 > ±30
        Assert.Empty(mm.Tick(30)); // ±120
        Assert.Single(mm.Tick(40)); // ±150
    }

    [Fact]
    public void A_newcomer_waits_on_the_slower_of_the_two_windows()
    {
        var mm = new Matchmaker(Rules);
        foreach (var t in new[] { T("a", 1000, 20, 200), T("b", 1000, 20, 200), T("c", 1000, 20, 200) }) mm.Add(t);
        mm.Add(T("late", 1150, 20, 200, at: 100));
        // The first three have waited long enough, but the late ticket's window is still ±30.
        Assert.Empty(mm.Tick(100));
        Assert.Single(mm.Tick(140));
    }

    [Fact]
    public void Parties_stay_whole_and_matches_fill_exactly()
    {
        var mm = new Matchmaker(Rules);
        mm.Add(T("trio", 1000, 20, 200, players: 3));
        mm.Add(T("duo", 1000, 20, 200, at: 1, players: 2));
        Assert.Empty(mm.Tick(5)); // 3 + 2 overflows a match of 4
        mm.Add(T("solo", 1000, 20, 200, at: 2));
        var m = Assert.Single(mm.Tick(5));
        Assert.Equal(["trio", "solo"], m.Tickets.Select(t => t.Id));
        Assert.Equal(1, mm.Waiting);
    }

    [Fact]
    public void Insertion_order_does_not_change_the_matches()
    {
        var rnd = new Random(7); // test data only; the matchmaker itself has no randomness
        var tickets = Enumerable.Range(0, 200).Select(i =>
            T($"p{i:D3}", 800 + rnd.Next(400), 10 + rnd.Next(60), 10 + rnd.Next(120), at: rnd.Next(60), players: 1 + rnd.Next(2))).ToList();
        string Run(IEnumerable<Ticket> order)
        {
            var mm = new Matchmaker(Rules);
            foreach (var t in order) mm.Add(t);
            var all = new List<Match>();
            for (long now = 0; now <= 120; now += 5) all.AddRange(mm.Tick(now));
            Assert.All(all, m => Assert.Equal(4, m.Players));
            Assert.All(all, m => Assert.All(m.Tickets, t => Assert.True(t.PingMs[m.Region] <= Rules.MaxPingMs)));
            return string.Join(";", all.Select(m => m.Region + ":" + string.Join(",", m.Tickets.Select(t => t.Id))));
        }
        Assert.Equal(Run(tickets), Run(tickets.AsEnumerable().Reverse()));
    }

    [Fact]
    public void Unplayable_tickets_are_refused_up_front()
    {
        var mm = new Matchmaker(Rules);
        Assert.Throws<ArgumentException>(() => mm.Add(T("far", 1000, 200, 300)));
        Assert.Throws<ArgumentException>(() => mm.Add(T("big", 1000, 20, 20, players: 5)));
        mm.Add(T("a", 1000, 20, 20));
        Assert.Throws<ArgumentException>(() => mm.Add(T("a", 1000, 20, 20)));
        Assert.True(mm.Cancel("a"));
        Assert.Equal(0, mm.Waiting);
    }
}
