namespace Koto.Service.Fleet;

/// <summary>
/// How a fleet manager sizes one region's server pool. All times are whole seconds on the caller's clock, so the
/// same inputs always give the same plan.
/// </summary>
/// <param name="SeatsPerServer">Players one server holds.</param>
/// <param name="WarmSeats">Free seats kept ready ahead of demand, so arrivals never wait for a server to boot.</param>
/// <param name="ScaleDownSlackSeats">Extra free seats tolerated before draining, so the pool doesn't flap.</param>
/// <param name="BootSeconds">From "start a machine" to "ready for players".</param>
/// <param name="DrainTimeoutSeconds">How long a draining server waits for its players to leave before it moves them.</param>
/// <param name="MinServers">Servers kept running even when nobody plays.</param>
/// <param name="MaxServers">Hard cap on running and booting servers (the budget).</param>
public sealed record FleetPolicy(
    int SeatsPerServer,
    int WarmSeats,
    int ScaleDownSlackSeats,
    int BootSeconds,
    int DrainTimeoutSeconds,
    int MinServers,
    int MaxServers)
{
    /// <summary>The policy the M10 lesson draws: 64 seats, a warm pool of two servers, a 30-minute drain.</summary>
    public static FleetPolicy Default { get; } = new(
        SeatsPerServer: 64, WarmSeats: 128, ScaleDownSlackSeats: 64, BootSeconds: 120, DrainTimeoutSeconds: 1800,
        MinServers: 1, MaxServers: 200);

    /// <summary>Throws when the policy can't work (no seats, a cap below the floor).</summary>
    public void Validate()
    {
        if (SeatsPerServer < 1) throw new ArgumentException("SeatsPerServer must be at least 1.");
        if (WarmSeats < 0 || ScaleDownSlackSeats < 0 || BootSeconds < 0 || DrainTimeoutSeconds < 0)
            throw new ArgumentException("Seats and times can't be negative.");
        if (MinServers < 0 || MaxServers < MinServers) throw new ArgumentException("Need 0 <= MinServers <= MaxServers.");
    }
}
