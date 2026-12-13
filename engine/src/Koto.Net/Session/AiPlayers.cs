using Koto.Net.Prediction;
using Koto.Net.Replication;

namespace Koto.Net.Session;

/// <summary>What an AI player sees on a tick: itself and everything the server replicates.</summary>
/// <param name="Tick">The tick being run.</param>
/// <param name="Self">The AI's own entity (default before it exists).</param>
/// <param name="World">Every replicated entity, as of the end of the last tick.</param>
public sealed record AiView(uint Tick, EntityState Self, IReadOnlyList<ReplicatedEntity> World);

/// <summary>
/// An AI player the host owns. It has no connection: the server asks it for an input each tick and runs that input
/// through the same game code as a person's, so its character is replicated to everyone like any other player.
/// </summary>
public interface IAiPilot
{
    /// <summary>This tick's input.</summary>
    /// <param name="view">What the AI sees.</param>
    PlayerInput Think(AiView view);
}

/// <summary>Why a player left the session.</summary>
public enum LeaveReason
{
    /// <summary>The client said goodbye.</summary>
    Left,

    /// <summary>The client went silent past the timeout (a drop).</summary>
    TimedOut,

    /// <summary>The host removed it (an AI seat closed or turned over to a person).</summary>
    Removed,
}
