using Koto.Net.Wire;

namespace Koto.Net.Relay;

/// <summary>What a relay datagram is. Every relay datagram starts with the magic "KR", then one of these.</summary>
internal enum RelayKind : byte
{
    Host = 1,
    Hosted = 2,
    Join = 3,
    Joined = 4,
    NoRoom = 5,
    ToHost = 6,
    FromPeer = 7,
    ToPeer = 8,
    FromHost = 9,
    KeepAlive = 10,
    Closed = 11,
    Full = 12,
}

/// <summary>Room codes: what the host reads out to friends. Six letters and digits, none that look alike.</summary>
public static class RoomCode
{
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>The largest room number a code can hold (32^6 - 1).</summary>
    public const uint Max = (1u << 30) - 1;

    /// <summary>A room number as its code.</summary>
    /// <param name="room">The room number, at most <see cref="Max"/>.</param>
    public static string Format(uint room)
    {
        Span<char> c = stackalloc char[6];
        for (int i = 5; i >= 0; i--)
        {
            c[i] = Alphabet[(int)(room & 31)];
            room >>= 5;
        }

        return new string(c);
    }

    /// <summary>Read a code as typed: any case, spaces and dashes ignored. Letters that look like digits (I, O) and 0 and 1 are refused.</summary>
    /// <param name="code">The code.</param>
    /// <param name="room">The room number.</param>
    public static bool TryParse(string code, out uint room)
    {
        room = 0;
        int n = 0;
        foreach (char ch in code.ToUpperInvariant())
        {
            if (ch is ' ' or '-')
            {
                continue;
            }

            int v = Alphabet.IndexOf(ch, StringComparison.Ordinal);
            if (v < 0 || ++n > 6)
            {
                return false;
            }

            room = (room << 5) | (uint)v;
        }

        return n == 6;
    }
}

internal static class RelayWire
{
    public const ushort Magic = 0x524B; // "KR"

    public static void Header(ByteWriter w, RelayKind kind)
    {
        w.U16(Magic);
        w.U8((byte)kind);
    }

    public static bool TryHeader(ref ByteReader r, out RelayKind kind)
    {
        kind = 0;
        if (r.Remaining < 3 || r.U16() != Magic)
        {
            return false;
        }

        kind = (RelayKind)r.U8();
        return true;
    }
}
