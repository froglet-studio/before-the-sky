namespace Koto.Net;

/// <summary>
/// The networking layer (M6): an authoritative server, clients that predict what they control, a server that rewinds
/// for hits, interest management on a 64 m grid, and land that syncs as deterministic edit commands checked by hash.
/// </summary>
public static class NetLayer
{
    /// <summary>The layer name, used by the architecture bars.</summary>
    public const string Layer = "Koto.Net";

    /// <summary>The wire protocol's version. A client and server with different versions refuse each other.</summary>
    public const byte ProtocolVersion = 2;

    /// <summary>The largest datagram Koto sends, in bytes: under every common path MTU.</summary>
    public const int MaxDatagram = 1200;
}
