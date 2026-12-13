namespace Koto.Service.Fleet;

/// <summary>What a server reports every few seconds.</summary>
/// <param name="At">When the report was made.</param>
/// <param name="TicksPerSecond">Sim ticks it actually ran over the last second (the target is 120).</param>
/// <param name="Players">Players connected.</param>
/// <param name="WorldStoreOk">Whether its last write to the world store landed.</param>
public sealed record HealthReport(long At, double TicksPerSecond, int Players, bool WorldStoreOk);

/// <summary>The fleet manager's verdict on one server.</summary>
public enum Health
{
    /// <summary>Keep it.</summary>
    Healthy,
    /// <summary>Running but behind; take no new players, don't kill yet.</summary>
    Degraded,
    /// <summary>Replace it: silent for too long, or can't save.</summary>
    Unhealthy,
}

/// <summary>
/// The health rule every hosting provider's check calls. A server that can't save is unhealthy at once (players'
/// edits would be lost); a slow server is degraded first, so one bad second doesn't cost a restart.
/// </summary>
public static class HealthCheck
{
    /// <summary>Silence longer than this, in seconds, means the server is gone.</summary>
    public const int HeartbeatTimeoutSeconds = 15;

    /// <summary>Judges the latest report, or the lack of one.</summary>
    public static Health Evaluate(HealthReport? last, long now, int targetTicksPerSecond = 120)
    {
        if (last is null || now - last.At > HeartbeatTimeoutSeconds) return Health.Unhealthy;
        if (!last.WorldStoreOk) return Health.Unhealthy;
        return last.TicksPerSecond < 0.9 * targetTicksPerSecond ? Health.Degraded : Health.Healthy;
    }
}
