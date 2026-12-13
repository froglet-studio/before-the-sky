using Koto.Sim;

namespace Koto.Net;

/// <summary>
/// The rates and limits a server and its clients agree on. The defaults are the spec's targets: a 120 Hz sim,
/// inputs at 60 Hz, snapshots at 30 Hz inside 256 kbit/s per client (512 at peak), a 64 m interest grid, 250 ms of
/// lag compensation.
/// </summary>
public sealed record NetConfig
{
    /// <summary>Server ticks a second (the sim's rate).</summary>
    public int TickHz { get; init; } = SimLayer.TickHz;

    /// <summary>A snapshot goes to each client every this many ticks (4 at 120 Hz is 30 a second).</summary>
    public int SnapshotEveryTicks { get; init; } = 4;

    /// <summary>A client sends inputs every this many ticks (2 at 120 Hz is 60 a second).</summary>
    public int InputEveryTicks { get; init; } = 2;

    /// <summary>Each input packet repeats this many of the newest inputs, so a lost packet costs nothing.</summary>
    public int InputRedundancy { get; init; } = 12;

    /// <summary>Typical bandwidth per client, bits a second. Snapshots are packed to fit it.</summary>
    public int BudgetBitsPerSecond { get; init; } = 256_000;

    /// <summary>The most a client may receive in any second, bits, reliable catch-up included.</summary>
    public int PeakBitsPerSecond { get; init; } = 512_000;

    /// <summary>Interest grid cell, metres.</summary>
    public double CellSize { get; init; } = 64;

    /// <summary>How far a client hears about things, metres.</summary>
    public double RelevanceRadius { get; init; } = 256;

    /// <summary>Clients draw other things this many ticks in the past, between two snapshots (100 ms).</summary>
    public int InterpolationTicks { get; init; } = 12;

    /// <summary>The furthest the server rewinds for a hit, ticks (30 at 120 Hz is 250 ms).</summary>
    public int LagCompTicks { get; init; } = 30;

    /// <summary>How far a client's claimed view time may sit from the server's own estimate, ticks.</summary>
    public int LagCompToleranceTicks { get; init; } = 10;

    /// <summary>A peer silent this long is dropped, seconds.</summary>
    public double TimeoutSeconds { get; init; } = 5;

    /// <summary>Input packets a client may send a second; more are dropped and counted.</summary>
    public int MaxInputPacketsPerSecond { get; init; } = 90;

    /// <summary>Land edits a client may ask for a second; more are refused and counted.</summary>
    public int MaxEditsPerSecond { get; init; } = 5;

    /// <summary>Each client gets chunk hashes to check every this many ticks (once a second).</summary>
    public int HashCheckEveryTicks { get; init; } = 120;

    /// <summary>Most clients a server takes.</summary>
    public int MaxClients { get; init; } = 128;
}
