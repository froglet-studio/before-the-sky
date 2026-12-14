namespace Koto.Service.Fleet;

/// <summary>What the fleet manager should do now: start this many servers, and drain these.</summary>
/// <param name="Start">Servers to start booting.</param>
/// <param name="Drain">Ids of Ready servers to drain, emptiest first.</param>
public sealed record ScalePlan(int Start, IReadOnlyList<string> Drain)
{
    /// <summary>Nothing to do.</summary>
    public static ScalePlan None { get; } = new(0, []);
}

/// <summary>
/// The scaling rule, as one pure function. Keep <c>queued + WarmSeats</c> seats free across Ready and Booting
/// servers: start servers when below it, and drain the emptiest Ready servers when more than
/// <see cref="FleetPolicy.ScaleDownSlackSeats"/> above it. Booting seats count as free, so a slow boot never starts
/// a second wave of machines.
/// </summary>
public static class Autoscaler
{
    /// <summary>Plans one step for one region.</summary>
    public static ScalePlan Plan(IReadOnlyList<GameServer> servers, int queuedPlayers, FleetPolicy policy)
    {
        policy.Validate();
        int seats = policy.SeatsPerServer;
        int live = 0, free = 0;
        foreach (var s in servers)
        {
            if (s.State is ServerState.Booting) { live++; free += s.Seats; }
            else if (s.State is ServerState.Ready) { live++; free += s.FreeSeats; }
            else if (s.State is ServerState.Draining) live++;
        }

        int want = queuedPlayers + policy.WarmSeats;
        if (free < want || live < policy.MinServers)
        {
            int start = Math.Max((want - free + seats - 1) / seats, policy.MinServers - live);
            start = Math.Clamp(start, 0, policy.MaxServers - live);
            return start == 0 ? ScalePlan.None : new ScalePlan(start, []);
        }

        var drain = new List<string>();
        int ready = servers.Count(s => s.State == ServerState.Ready);
        int nonDraining = servers.Count(s => s.State is ServerState.Ready or ServerState.Booting);
        // Emptiest first, then by id, so the plan never depends on list order.
        foreach (var s in servers.Where(s => s.State == ServerState.Ready)
                     .OrderBy(s => s.Players).ThenBy(s => s.Id, StringComparer.Ordinal))
        {
            if (nonDraining - 1 < policy.MinServers || ready - 1 < 1) break;
            if (free - s.FreeSeats < want + policy.ScaleDownSlackSeats) break;
            drain.Add(s.Id);
            free -= s.FreeSeats;
            nonDraining--;
            ready--;
        }
        return drain.Count == 0 ? ScalePlan.None : new ScalePlan(0, drain);
    }
}
