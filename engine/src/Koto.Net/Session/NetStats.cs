namespace Koto.Net.Session;

/// <summary>The server's counters, for the net panel, load-test reports and bars.</summary>
public sealed class ServerStats
{
    /// <summary>Packets dropped because they were malformed, unknown or from a stranger.</summary>
    public long BadPackets { get; internal set; }

    /// <summary>Input packets or requests dropped by a rate limit.</summary>
    public long RateLimited { get; internal set; }

    /// <summary>Edits refused by the game's rules (reach, cost).</summary>
    public long EditsRefused { get; internal set; }

    /// <summary>Land edits applied.</summary>
    public long Edits { get; internal set; }

    /// <summary>Bytes of edit messages queued to clients.</summary>
    public long EditBytes { get; internal set; }

    /// <summary>Chunks sent to fix a mismatch.</summary>
    public long ChunkFixes { get; internal set; }

    /// <summary>Bytes of chunk fixes queued to clients.</summary>
    public long ChunkFixBytes { get; internal set; }

    /// <summary>The longest any relevant, changed entity has waited for an update, in snapshots.</summary>
    public int MaxStarvation { get; internal set; }

    /// <summary>Snapshots sent.</summary>
    public long Snapshots { get; internal set; }

    /// <summary>Lag-compensated shots judged.</summary>
    public long Shots { get; internal set; }

    /// <summary>Clients dropped for silence.</summary>
    public long TimedOut { get; internal set; }
}

/// <summary>A client's counters.</summary>
public sealed class ClientStats
{
    /// <summary>Snapshots applied.</summary>
    public long Snapshots { get; internal set; }

    /// <summary>Snapshots that arrived after a newer one (kept for baselines only).</summary>
    public long StaleSnapshots { get; internal set; }

    /// <summary>Snapshots that referred to a baseline the client no longer had (dropped).</summary>
    public long MissingBaselines { get; internal set; }

    /// <summary>Chunk hashes compared.</summary>
    public long HashChecks { get; internal set; }

    /// <summary>Chunk hashes that differed from the server's.</summary>
    public long ChunkMismatches { get; internal set; }

    /// <summary>Chunks replaced by a fix from the server.</summary>
    public long ChunkFixes { get; internal set; }

    /// <summary>Clock nudges (an extra tick or a skipped one) to keep inputs arriving just in time.</summary>
    public long ClockAdjusts { get; internal set; }

    /// <summary>Packets dropped as malformed.</summary>
    public long BadPackets { get; internal set; }

    /// <summary>Datagram bytes sent (payload, without UDP and IP headers).</summary>
    public long BytesSent { get; internal set; }

    /// <summary>Datagram bytes received from the server.</summary>
    public long BytesReceived { get; internal set; }
}
