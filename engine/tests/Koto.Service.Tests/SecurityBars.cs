using System.Text;
using Koto.Service.Security;

namespace Koto.Service.Tests;

/// <summary>M10 security bars: tokens can't be forged, reused late or carried to another region; floods are capped.</summary>
public class SecurityBars
{
    private static readonly byte[] Key = Encoding.UTF8.GetBytes("test-key-not-a-secret-0123456789abcdef");

    [Fact]
    public void A_fresh_token_admits_its_player_to_its_region()
    {
        string tok = SessionToken.Issue(new SessionClaims("player-7", "eu-1", 2000), Key);
        Assert.Equal(TokenCheck.Ok, SessionToken.Verify(tok, Key, "eu-1", 1000, out var c));
        Assert.Equal(new SessionClaims("player-7", "eu-1", 2000), c);
    }

    [Fact]
    public void Tampered_expired_misdirected_or_garbled_tokens_are_refused()
    {
        string tok = SessionToken.Issue(new SessionClaims("player-7", "eu-1", 2000), Key);
        string forged = SessionToken.Issue(new SessionClaims("player-7", "eu-1", 9_999_999), Key);
        string spliced = forged[..forged.IndexOf('.')] + tok[tok.IndexOf('.')..]; // longer expiry, old signature
        Assert.Equal(TokenCheck.BadSignature, SessionToken.Verify(spliced, Key, "eu-1", 1000, out _));
        byte[] other = Encoding.UTF8.GetBytes("another-key-not-a-secret-0123456789ab");
        Assert.Equal(TokenCheck.BadSignature, SessionToken.Verify(tok, other, "eu-1", 1000, out _));
        Assert.Equal(TokenCheck.Expired, SessionToken.Verify(tok, Key, "eu-1", 2000, out _));
        Assert.Equal(TokenCheck.WrongRegion, SessionToken.Verify(tok, Key, "us-1", 1000, out _));
        Assert.Equal(TokenCheck.Malformed, SessionToken.Verify("nonsense", Key, "eu-1", 1000, out _));
        Assert.Equal(TokenCheck.Malformed, SessionToken.Verify("a.b.c", Key, "eu-1", 1000, out _));
        Assert.Equal(TokenCheck.Malformed, SessionToken.Verify("!!.??", Key, "eu-1", 1000, out _));
    }

    [Fact]
    public void Short_keys_are_refused() =>
        Assert.Throws<ArgumentException>(() => SessionToken.Issue(new SessionClaims("p", "r", 1), new byte[16]));

    [Fact]
    public void A_bucket_allows_its_burst_then_its_rate_exactly()
    {
        var b = new TokenBucket(capacity: 30, refillPerSecond: 10);
        int ok = 0;
        for (int i = 0; i < 100; i++) if (b.TryTake(0)) ok++;
        Assert.Equal(30, ok);
        // A flood at one message a tick for ten seconds gets exactly 10 a second through.
        ok = 0;
        for (long tick = 1; tick <= 1200; tick++) if (b.TryTake(tick)) ok++;
        Assert.Equal(100, ok);
        Assert.Equal(70 + 1100, b.Refused);
    }
}
