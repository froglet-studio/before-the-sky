namespace Koto.Service.Fleet;

/// <summary>What one simulated day cost and how players fared.</summary>
/// <param name="QueuedPlayerMinutes">Minutes players spent waiting for a seat, summed.</param>
/// <param name="IdleServerMinutes">Minutes Ready servers spent with nobody on them, summed.</param>
/// <param name="ServerMinutes">Minutes any machine ran (booting, ready or draining): the bill.</param>
/// <param name="PlayersMoved">Players a drain had to move off mid-session. A good policy keeps this at zero.</param>
/// <param name="PeakServers">Most machines running at once.</param>
/// <param name="ServersStarted">Machines started over the day.</param>
public sealed record FleetDay(
    long QueuedPlayerMinutes, long IdleServerMinutes, long ServerMinutes, long PlayersMoved, int PeakServers, int ServersStarted);

/// <summary>
/// Plays a day of one region, a minute at a time, with <see cref="Autoscaler"/> deciding. Arrivals follow a
/// concurrency curve; every session lasts the same time. Deterministic: no randomness, no wall clock. This is the
/// spike the M10 lesson's "a day of players" widget draws, and the bar that keeps the scaling rule honest.
/// </summary>
public static class FleetSimulator
{
    /// <summary>Runs <paramref name="minutes"/> minutes. <paramref name="concurrency"/> gives the players wanted online at each minute.</summary>
    public static FleetDay Run(FleetPolicy policy, Func<int, double> concurrency, int sessionMinutes, int minutes = 1440)
    {
        policy.Validate();
        if (sessionMinutes < 1) throw new ArgumentException("Sessions last at least a minute.");
        var servers = new List<GameServer>();
        var leaves = new Dictionary<string, Queue<long>>(); // per server: minute each seated player leaves, in order
        var queue = new Queue<long>(); // arrival minute of each waiting player
        double owed = 0;
        int started = 0, peak = 0;
        long queuedMinutes = 0, idle = 0, billed = 0, moved = 0;

        // The day starts from yesterday's fleet: what the plan wants for the first minute's players, already booted.
        owed = Math.Max(0, concurrency(0));
        int warmStart = Autoscaler.Plan([], (int)owed, policy).Start;
        owed = 0;
        for (int i = 0; i < warmStart; i++)
        {
            var s = new GameServer($"srv-{started++:D5}", -policy.BootSeconds, policy);
            s.TryFinishBoot(0);
            servers.Add(s);
            leaves[s.Id] = new Queue<long>();
        }

        for (int m = 0; m < minutes; m++)
        {
            long now = m * 60L;
            // Sessions end, boots finish, drains progress.
            foreach (var s in servers)
            {
                var q = leaves[s.Id];
                int gone = 0;
                while (q.Count > 0 && q.Peek() <= m) { q.Dequeue(); gone++; }
                if (gone > 0) s.Leave(gone);
                s.TryFinishBoot(now);
                int forced = s.StepDrain(now);
                if (forced > 0) { moved += forced; for (int i = 0; i < forced; i++) queue.Enqueue(m); q.Clear(); }
            }
            servers.RemoveAll(s => s.State == ServerState.Stopped);

            // Arrivals: enough to hold the curve with fixed-length sessions (Little's law).
            owed += Math.Max(0, concurrency(m)) / sessionMinutes;
            int arrive = (int)owed;
            owed -= arrive;
            for (int i = 0; i < arrive; i++) queue.Enqueue(m);

            // Seat waiting players, fullest server first so emptier ones can drain.
            foreach (var s in servers.Where(s => s.State == ServerState.Ready)
                         .OrderByDescending(s => s.Players).ThenBy(s => s.Id, StringComparer.Ordinal))
            {
                int n = Math.Min(s.FreeSeats, queue.Count);
                if (n == 0) continue;
                s.Join(n);
                for (int i = 0; i < n; i++) { queue.Dequeue(); leaves[s.Id].Enqueue(m + sessionMinutes); }
            }

            // Plan and act.
            var plan = Autoscaler.Plan(servers, queue.Count, policy);
            for (int i = 0; i < plan.Start; i++)
            {
                var s = new GameServer($"srv-{started++:D5}", now, policy);
                s.TryFinishBoot(now);
                servers.Add(s);
                leaves[s.Id] = new Queue<long>();
            }
            foreach (var id in plan.Drain) servers.First(s => s.Id == id).BeginDrain(now, policy);

            queuedMinutes += queue.Count;
            billed += servers.Count;
            idle += servers.Count(s => s.State == ServerState.Ready && s.Players == 0);
            peak = Math.Max(peak, servers.Count);
        }
        return new FleetDay(queuedMinutes, idle, billed, moved, peak, started);
    }

    /// <summary>
    /// A day shaped like the M10 lesson's: quiet mornings, a lunch bump and a long evening peak.
    /// <paramref name="peak"/> is the evening's concurrent players.
    /// </summary>
    public static Func<int, double> EveningDay(double peak) => minute =>
    {
        double h = minute / 60.0;
        double evening = Math.Exp(-Math.Pow((h - 20.5) / 2.2, 2));
        double lunch = 0.35 * Math.Exp(-Math.Pow((h - 12.5) / 1.2, 2));
        return peak * (0.08 + 0.92 * Math.Max(evening, lunch));
    };
}
