using Koto.Service.Fleet;

namespace Koto.Service.Tests;

/// <summary>M10 fleet bars: servers follow demand, nobody queues at peak, and scaling down never kicks a player.</summary>
public class FleetBars
{
    private static readonly FleetPolicy Policy = FleetPolicy.Default;

    private static GameServer Ready(string id, int players)
    {
        var s = new GameServer(id, 0, Policy);
        Assert.True(s.TryFinishBoot(Policy.BootSeconds));
        s.Join(players);
        return s;
    }

    [Fact]
    public void Lifecycle_only_allows_its_legal_moves()
    {
        var s = new GameServer("a", 0, Policy);
        Assert.Throws<InvalidOperationException>(() => s.Join(1)); // booting takes nobody
        Assert.False(s.TryFinishBoot(Policy.BootSeconds - 1));
        Assert.True(s.TryFinishBoot(Policy.BootSeconds));
        s.Join(3);
        s.BeginDrain(200, Policy);
        Assert.Equal(0, s.FreeSeats);
        Assert.Throws<InvalidOperationException>(() => s.Join(1)); // draining takes nobody, ever
        Assert.Throws<InvalidOperationException>(() => s.BeginDrain(201, Policy));
        Assert.Equal(0, s.StepDrain(300));
        s.Leave(3);
        Assert.Equal(0, s.StepDrain(301));
        Assert.Equal(ServerState.Stopped, s.State);
    }

    [Fact]
    public void A_drain_moves_players_only_at_its_deadline()
    {
        var s = Ready("a", 5);
        s.BeginDrain(1000, Policy);
        Assert.Equal(0, s.StepDrain(1000 + Policy.DrainTimeoutSeconds - 1));
        Assert.Equal(ServerState.Draining, s.State);
        Assert.Equal(5, s.StepDrain(1000 + Policy.DrainTimeoutSeconds));
        Assert.Equal(ServerState.Stopped, s.State);
    }

    [Fact]
    public void Scaling_up_keeps_the_warm_seats_free_and_counts_booting_seats()
    {
        // One full server, 10 waiting: want 10 + 128 free seats, so start ceil(138 / 64) = 3.
        var full = Ready("a", 64);
        Assert.Equal(3, Autoscaler.Plan([full], 10, Policy).Start);
        // Those three booting count as free, so the next plan starts nothing more.
        var booting = Enumerable.Range(0, 3).Select(i => new GameServer($"b{i}", 0, Policy)).ToList();
        Assert.Equal(ScalePlan.None, Autoscaler.Plan([full, .. booting], 10, Policy));
    }

    [Fact]
    public void Scaling_down_drains_the_emptiest_first_and_keeps_the_floor()
    {
        var servers = new List<GameServer> { Ready("a", 60), Ready("b", 2), Ready("c", 0), Ready("d", 0), Ready("e", 0) };
        var plan = Autoscaler.Plan(servers, 0, Policy);
        Assert.Equal(0, plan.Start);
        // Free seats 4 + 62 + 64*3 = 258; want 128, slack 64: drain while the rest stays >= 192.
        Assert.Equal(["c"], plan.Drain);
        // A lone empty server is the floor: never drained.
        Assert.Equal(ScalePlan.None, Autoscaler.Plan([Ready("z", 0)], 0, Policy with { WarmSeats = 0, ScaleDownSlackSeats = 0 }));
    }

    [Fact]
    public void The_plan_does_not_depend_on_list_order()
    {
        var a = new List<GameServer> { Ready("a", 1), Ready("b", 0), Ready("c", 0), Ready("d", 0), Ready("e", 0) };
        var b = a.AsEnumerable().Reverse().ToList();
        Assert.Equal(Autoscaler.Plan(a, 0, Policy).Drain, Autoscaler.Plan(b, 0, Policy).Drain);
    }

    [Fact]
    public void The_budget_caps_the_fleet()
    {
        var p = Policy with { MaxServers = 2 };
        Assert.Equal(2, Autoscaler.Plan([], 10_000, p).Start);
    }

    [Fact]
    public void A_day_with_a_warm_pool_has_no_queue_and_kicks_nobody()
    {
        var day = FleetSimulator.Run(Policy, FleetSimulator.EveningDay(peak: 1500), sessionMinutes: 20);
        Assert.Equal(0, day.QueuedPlayerMinutes);
        Assert.Equal(0, day.PlayersMoved);
        // It scales: the evening needs ~24 servers, the morning a handful.
        Assert.InRange(day.PeakServers, 24, 40);
        Assert.True(day.ServerMinutes < day.PeakServers * 1440L * 0.75, $"billed {day.ServerMinutes} server-minutes");
    }

    [Fact]
    public void Without_a_warm_pool_players_queue_while_machines_boot()
    {
        var warm = FleetSimulator.Run(Policy, FleetSimulator.EveningDay(1500), 20);
        var cold = FleetSimulator.Run(Policy with { WarmSeats = 0 }, FleetSimulator.EveningDay(1500), 20);
        Assert.True(cold.QueuedPlayerMinutes > 1000, $"cold queue {cold.QueuedPlayerMinutes}");
        // The warm pool is paid for in idle servers: under a third more machine time on this day.
        Assert.True(warm.ServerMinutes < cold.ServerMinutes * 4 / 3, $"warm {warm.ServerMinutes} vs cold {cold.ServerMinutes}");
    }

    [Fact]
    public void Seating_fullest_first_lets_drains_find_empty_servers()
    {
        // Even a one-minute drain moves nobody, because new players pack onto the fullest servers.
        var hasty = FleetSimulator.Run(Policy with { DrainTimeoutSeconds = 60 }, FleetSimulator.EveningDay(1500), 20);
        Assert.Equal(0, hasty.PlayersMoved);
    }

    [Fact]
    public void With_no_warm_pool_and_no_slack_the_fleet_flaps()
    {
        var steady = FleetSimulator.Run(Policy, FleetSimulator.EveningDay(1500), 20);
        var flappy = FleetSimulator.Run(Policy with { WarmSeats = 0, ScaleDownSlackSeats = 0 }, FleetSimulator.EveningDay(1500), 20);
        Assert.True(flappy.ServersStarted > 10 * steady.ServersStarted, $"{flappy.ServersStarted} vs {steady.ServersStarted} starts");
    }

    [Fact]
    public void A_day_replays_exactly() =>
        Assert.Equal(FleetSimulator.Run(Policy, FleetSimulator.EveningDay(900), 25), FleetSimulator.Run(Policy, FleetSimulator.EveningDay(900), 25));

    [Theory]
    [InlineData(10, 120, true, Health.Healthy)]
    [InlineData(10, 100, true, Health.Degraded)]
    [InlineData(10, 120, false, Health.Unhealthy)]
    [InlineData(16, 120, true, Health.Unhealthy)]
    public void Health_checks_judge_silence_speed_and_saving(long age, double tps, bool storeOk, Health want) =>
        Assert.Equal(want, HealthCheck.Evaluate(new HealthReport(1000, tps, 8, storeOk), 1000 + age));

    [Fact]
    public void No_report_at_all_is_unhealthy() => Assert.Equal(Health.Unhealthy, HealthCheck.Evaluate(null, 0));
}
