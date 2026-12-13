namespace Koto.Service.Backend;

/// <summary>A player's save on its way to the backend. Sequence numbers rise per player.</summary>
/// <param name="PlayerId">Whose save.</param>
/// <param name="Sequence">Per-player order; the backend keeps the highest it has seen and ignores older ones.</param>
/// <param name="Payload">The save itself (inventory, position, progress), opaque here.</param>
public sealed record SaveRecord(string PlayerId, long Sequence, string Payload)
{
    /// <summary>Idempotency key: the same save retried has the same key, so the backend applies it once.</summary>
    public string Key => $"{PlayerId}:{Sequence}";
}

/// <summary>What happened to one attempt to send a save.</summary>
public enum PutResult
{
    /// <summary>Stored (or already stored: the backend saw this key or a newer one).</summary>
    Stored,
    /// <summary>The backend said no or could not be reached; nothing was stored.</summary>
    Failed,
    /// <summary>No answer in time: it may or may not have been stored. Retry; the key makes that safe.</summary>
    Unknown,
}

/// <summary>
/// The backend's save endpoint, as the game server sees it. A real one speaks HTTPS to whichever backend is chosen
/// (PlayFab, Unity Cloud Save, our own); that adapter lives in a host, not here.
/// </summary>
public interface ISaveStore
{
    /// <summary>Tries to store one save. Must treat a key it has already stored, or an older sequence, as stored.</summary>
    PutResult Put(SaveRecord record);
}

/// <summary>
/// Keeps playing when the backend is down. Saves go into a queue that holds only the newest save per player (a save
/// is a whole snapshot, so older ones are worth nothing once a newer one exists), sends players oldest-waiting
/// first, and backs off exponentially while the backend fails. The queue is bounded by the number of players, however
/// long the outage. Driven by the caller's clock in whole seconds.
/// </summary>
public sealed class SaveQueue(ISaveStore store, int firstBackoffSeconds = 1, int maxBackoffSeconds = 60)
{
    private readonly Dictionary<string, (SaveRecord Save, long Since)> _pending = new(StringComparer.Ordinal);
    private readonly Dictionary<string, long> _nextSequence = new(StringComparer.Ordinal);
    private int _backoff;
    private long _retryAt;

    /// <summary>Players with a save not yet confirmed.</summary>
    public int Pending => _pending.Count;
    /// <summary>Seconds the queue will wait after the next failure.</summary>
    public int CurrentBackoff => _backoff;
    /// <summary>Saves confirmed stored so far.</summary>
    public long Stored { get; private set; }
    /// <summary>Older saves dropped because a newer one for the same player replaced them.</summary>
    public long Coalesced { get; private set; }

    /// <summary>Queues a player's latest state. Returns the record it will send.</summary>
    public SaveRecord Enqueue(string playerId, string payload, long now)
    {
        long seq = _nextSequence.GetValueOrDefault(playerId) + 1;
        _nextSequence[playerId] = seq;
        var record = new SaveRecord(playerId, seq, payload);
        if (_pending.TryGetValue(playerId, out var old)) { Coalesced++; _pending[playerId] = (record, old.Since); }
        else _pending[playerId] = (record, now);
        return record;
    }

    /// <summary>
    /// Sends up to <paramref name="budget"/> saves if the backoff allows. Stops at the first failure and backs off;
    /// a success resets the backoff. Returns how many were stored.
    /// </summary>
    public int Pump(long now, int budget = 32)
    {
        if (now < _retryAt || _pending.Count == 0) return 0;
        int sent = 0;
        var order = _pending.Values.OrderBy(p => p.Since).ThenBy(p => p.Save.PlayerId, StringComparer.Ordinal)
            .Take(budget).Select(p => p.Save).ToList();
        foreach (var save in order)
        {
            if (store.Put(save) != PutResult.Stored)
            {
                _backoff = _backoff == 0 ? firstBackoffSeconds : Math.Min(maxBackoffSeconds, _backoff * 2);
                _retryAt = now + _backoff;
                return sent;
            }
            // A newer save may have arrived since this one was picked; keep it.
            if (_pending.TryGetValue(save.PlayerId, out var cur) && cur.Save.Sequence == save.Sequence) _pending.Remove(save.PlayerId);
            Stored++;
            sent++;
        }
        _backoff = 0;
        _retryAt = now;
        return sent;
    }
}
