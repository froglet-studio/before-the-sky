namespace Koto.Editor.Model;

/// <summary>
/// Runs work on the editor's main thread. The window's frame loop (or the headless loop) calls <see cref="Pump"/>;
/// the MCP server and the Claude panel's reader threads call <see cref="InvokeAsync{T}"/>. Before any thread pumps,
/// work runs at once on the caller's thread under a lock, which is what tests and tools that drive the editor
/// directly want.
/// </summary>
public sealed class Dispatcher
{
    private readonly Queue<Action> queue = new();
    private readonly Lock gate = new();
    private readonly Lock inline = new();
    private int ownerThread;

    /// <summary>Whether a thread pumps this dispatcher (work is queued) or not (work runs at once).</summary>
    public bool Pumped => Volatile.Read(ref ownerThread) != 0;

    /// <summary>Whether the caller is the pumping thread.</summary>
    public bool OnMainThread => Volatile.Read(ref ownerThread) == Environment.CurrentManagedThreadId;

    /// <summary>Make the calling thread the main thread: from now on work waits for its <see cref="Pump"/>.</summary>
    public void TakeOwnership() => Volatile.Write(ref ownerThread, Environment.CurrentManagedThreadId);

    /// <summary>Run work on the main thread and hand back its result.</summary>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="work">The work.</param>
    public Task<T> InvokeAsync<T>(Func<T> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        if (!Pumped || OnMainThread)
        {
            lock (inline)
            {
                try
                {
                    return Task.FromResult(work());
                }
                catch (Exception e)
                {
                    return Task.FromException<T>(e);
                }
            }
        }

        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            queue.Enqueue(() =>
            {
                try
                {
                    done.SetResult(work());
                }
                catch (Exception e)
                {
                    done.SetException(e);
                }
            });
        }

        return done.Task;
    }

    /// <summary>Queue work for the main thread without waiting.</summary>
    /// <param name="work">The work.</param>
    public void Post(Action work) => _ = InvokeAsync(() =>
    {
        work();
        return 0;
    });

    /// <summary>Run everything queued so far. Call from the main thread, once a frame.</summary>
    /// <returns>How many items ran.</returns>
    public int Pump()
    {
        int ran = 0;
        while (true)
        {
            Action? next;
            lock (gate)
            {
                if (!queue.TryDequeue(out next))
                {
                    return ran;
                }
            }

            lock (inline)
            {
                next();
            }

            ran++;
        }
    }
}
