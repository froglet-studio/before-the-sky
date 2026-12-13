namespace Koto.Net.Session;

/// <summary>The first byte of every Koto datagram's type field.</summary>
internal enum PacketType : byte
{
    ConnectRequest = 1,
    Challenge = 2,
    ChallengeResponse = 3,
    Accept = 4,
    Deny = 5,
    Data = 6,
    Disconnect = 7,
}

/// <summary>The first byte of an unreliable payload.</summary>
internal enum UnreliableKind : byte
{
    None = 0,
    Snapshot = 1,
    Inputs = 2,
}

/// <summary>The first byte of a reliable message.</summary>
internal enum ReliableKind : byte
{
    Welcome = 1,
    Edit = 2,
    HashCheck = 3,
    ChunkData = 4,
    SyncDone = 5,
    EditRequest = 20,
    ChunkMismatch = 21,
}

/// <summary>Why a server refused a client.</summary>
public enum DenyReason : byte
{
    /// <summary>The server has <see cref="NetConfig.MaxClients"/> already.</summary>
    Full = 1,

    /// <summary>The client speaks another protocol version.</summary>
    Version = 2,
}
