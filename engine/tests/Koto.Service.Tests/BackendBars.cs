using Koto.Service.Backend;

namespace Koto.Service.Tests;

/// <summary>M10 backend bars: an outage loses no saves, never regresses one, and the queue stays bounded.</summary>
public class BackendBars
{
    /// <summary>A backend that keeps the newest sequence per player and can be down or slow to answer.</summary>
    private sealed class FakeStore : ISaveStore
    {
        public readonly Dictionary<string, SaveRecord> Saved = new(StringComparer.Ordinal);
        public bool Down;
        public bool StoreButTimeOut;
        public int Calls;

        public PutResult Put(SaveRecord r)
        {
            Calls++;
            if (Down) return PutResult.Failed;
            if (!Saved.TryGetValue(r.PlayerId, out var cur) || cur.Sequence < r.Sequence) Saved[r.PlayerId] = r;
            return StoreButTimeOut ? PutResult.Unknown : PutResult.Stored;
        }
    }

    [Fact]
    public void An_outage_loses_nothing_and_the_newest_save_wins()
    {
        var store = new FakeStore { Down = true };
        var q = new SaveQueue(store);
        for (long t = 0; t < 600; t++)
        {
            q.Enqueue($"p{t % 50}", $"state@{t}", t); // 50 players saving every 50 s for 10 minutes
            q.Pump(t);
        }
        Assert.Equal(50, q.Pending); // bounded by players, not by outage length
        Assert.Empty(store.Saved);
        store.Down = false;
        for (long t = 600; t < 700 && q.Pending > 0; t++) q.Pump(t);
        Assert.Equal(0, q.Pending);
        Assert.Equal(50, store.Saved.Count);
        Assert.Equal("state@599", store.Saved["p49"].Payload);
        Assert.Equal("state@550", store.Saved["p0"].Payload);
    }

    [Fact]
    public void Backoff_doubles_to_its_cap_and_resets_on_success()
    {
        var store = new FakeStore { Down = true };
        var q = new SaveQueue(store, firstBackoffSeconds: 1, maxBackoffSeconds: 8);
        q.Enqueue("p", "x", 0);
        var seen = new List<int>();
        for (long t = 0; t < 40; t++) if (q.Pump(t) == 0 && (seen.Count == 0 || seen[^1] != q.CurrentBackoff)) seen.Add(q.CurrentBackoff);
        Assert.Equal([1, 2, 4, 8], seen);
        Assert.True(store.Calls < 10, $"{store.Calls} calls in 40 s"); // it didn't hammer a dead backend
        store.Down = false;
        for (long t = 40; t < 60 && q.Pending > 0; t++) q.Pump(t);
        Assert.Equal(0, q.CurrentBackoff);
    }

    [Fact]
    public void A_timed_out_save_is_retried_safely_and_never_rolls_back()
    {
        var store = new FakeStore { StoreButTimeOut = true };
        var q = new SaveQueue(store);
        q.Enqueue("p", "old", 0);
        q.Pump(0); // stored, but the answer was lost
        Assert.Equal(1, q.Pending);
        q.Enqueue("p", "new", 1);
        store.StoreButTimeOut = false;
        for (long t = 1; t < 10 && q.Pending > 0; t++) q.Pump(t);
        Assert.Equal("new", store.Saved["p"].Payload);
        Assert.Equal(1, q.Coalesced);
    }

    [Fact]
    public void Retrying_the_same_key_is_a_no_op_at_the_backend()
    {
        var store = new FakeStore();
        var r2 = new SaveRecord("p", 2, "two");
        store.Put(r2);
        store.Put(new SaveRecord("p", 1, "one")); // a late, older retry
        store.Put(r2);
        Assert.Equal("two", store.Saved["p"].Payload);
        Assert.Equal("p:2", r2.Key);
    }
}
