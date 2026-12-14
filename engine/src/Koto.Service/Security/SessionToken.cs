using System.Security.Cryptography;
using System.Text;

namespace Koto.Service.Security;

/// <summary>What a session token vouches for.</summary>
/// <param name="PlayerId">The signed-in player.</param>
/// <param name="Region">The region server it admits them to.</param>
/// <param name="ExpiresAt">Unix seconds after which it is refused.</param>
public sealed record SessionClaims(string PlayerId, string Region, long ExpiresAt);

/// <summary>Why a token was refused, or <see cref="Ok"/>.</summary>
public enum TokenCheck
{
    /// <summary>Valid.</summary>
    Ok,
    /// <summary>Not in the token format.</summary>
    Malformed,
    /// <summary>The signature doesn't match: forged or tampered with.</summary>
    BadSignature,
    /// <summary>Past its expiry.</summary>
    Expired,
    /// <summary>Valid, but for another region's server.</summary>
    WrongRegion,
}

/// <summary>
/// The backend signs a short-lived token when a player signs in; a game server checks it on connect with no call
/// back to the backend, so players can still join a running server while the backend is down. HMAC-SHA256 over a
/// small text payload, compared in constant time. The key is the backend's and servers' shared secret, from the
/// host's secret store; it never ships in a client.
/// </summary>
public static class SessionToken
{
    /// <summary>Signs claims into a token: <c>payload.signature</c>, both base64url.</summary>
    public static string Issue(SessionClaims claims, ReadOnlySpan<byte> key)
    {
        if (claims.PlayerId.Contains('|') || claims.Region.Contains('|')) throw new ArgumentException("Ids can't contain '|'.");
        if (key.Length < 32) throw new ArgumentException("Use a key of at least 32 bytes.");
        byte[] payload = Encoding.UTF8.GetBytes($"v1|{claims.PlayerId}|{claims.Region}|{claims.ExpiresAt}");
        return $"{B64(payload)}.{B64(HMACSHA256.HashData(key, payload))}";
    }

    /// <summary>Checks a token for a server in <paramref name="region"/> at <paramref name="now"/>.</summary>
    public static TokenCheck Verify(string token, ReadOnlySpan<byte> key, string region, long now, out SessionClaims? claims)
    {
        claims = null;
        int dot = token.IndexOf('.');
        if (dot <= 0 || dot != token.LastIndexOf('.')) return TokenCheck.Malformed;
        byte[]? payload = FromB64(token[..dot]), sig = FromB64(token[(dot + 1)..]);
        if (payload is null || sig is null) return TokenCheck.Malformed;
        if (!CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key, payload), sig)) return TokenCheck.BadSignature;
        string[] parts = Encoding.UTF8.GetString(payload).Split('|');
        if (parts.Length != 4 || parts[0] != "v1" || !long.TryParse(parts[3], out long exp)) return TokenCheck.Malformed;
        claims = new SessionClaims(parts[1], parts[2], exp);
        if (now >= exp) return TokenCheck.Expired;
        return parts[2] == region ? TokenCheck.Ok : TokenCheck.WrongRegion;
    }

    private static string B64(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[]? FromB64(string s)
    {
        string t = s.Replace('-', '+').Replace('_', '/');
        t += (t.Length % 4) switch { 2 => "==", 3 => "=", _ => "" };
        try { return Convert.FromBase64String(t); }
        catch (FormatException) { return null; }
    }
}
