namespace Koto.Editor.Model;

/// <summary>How much a log line matters.</summary>
public enum LogLevel
{
    /// <summary>Detail for people chasing a problem.</summary>
    Debug,

    /// <summary>Something happened.</summary>
    Info,

    /// <summary>Something looks wrong but work goes on.</summary>
    Warning,

    /// <summary>Something failed.</summary>
    Error,
}

/// <summary>One line of the editor's log.</summary>
/// <param name="Sequence">Position since the editor started, from 1.</param>
/// <param name="Time">When, UTC.</param>
/// <param name="Level">How much it matters.</param>
/// <param name="Source">What wrote it: <c>editor</c>, <c>mcp</c>, <c>claude</c>, <c>assets</c>...</param>
/// <param name="Text">The message.</param>
public readonly record struct LogLine(long Sequence, DateTime Time, LogLevel Level, string Source, string Text);

/// <summary>
/// The editor's log: the console panel shows it, <c>log.read</c> returns it to Claude. Keeps the newest lines only.
/// Safe to write from any thread.
/// </summary>
public sealed class EditorLog
{
    private readonly LinkedList<LogLine> lines = new();
    private readonly Lock gate = new();
    private long next = 1;

    /// <summary>Make a log that keeps up to <paramref name="capacity"/> lines.</summary>
    /// <param name="capacity">Lines kept.</param>
    public EditorLog(int capacity = 2000) => Capacity = capacity;

    /// <summary>Lines kept before the oldest are dropped.</summary>
    public int Capacity { get; }

    /// <summary>Also write each line to this (stderr in headless runs), or null.</summary>
    public TextWriter? Echo { get; set; }

    /// <summary>Raised after a line is written, on the writer's thread.</summary>
    public event Action<LogLine>? Written;

    /// <summary>Write a line.</summary>
    /// <param name="level">How much it matters.</param>
    /// <param name="source">What wrote it.</param>
    /// <param name="text">The message.</param>
    public void Write(LogLevel level, string source, string text)
    {
        LogLine line;
        lock (gate)
        {
            line = new LogLine(next++, DateTime.UtcNow, level, source, text);
            lines.AddLast(line);
            while (lines.Count > Capacity)
            {
                lines.RemoveFirst();
            }
        }

        Echo?.WriteLine($"[{line.Level.ToString().ToLowerInvariant()}] {line.Source}: {line.Text}");
        Written?.Invoke(line);
    }

    /// <summary>Write an info line.</summary>
    /// <param name="source">What wrote it.</param>
    /// <param name="text">The message.</param>
    public void Info(string source, string text) => Write(LogLevel.Info, source, text);

    /// <summary>Write a warning.</summary>
    /// <param name="source">What wrote it.</param>
    /// <param name="text">The message.</param>
    public void Warn(string source, string text) => Write(LogLevel.Warning, source, text);

    /// <summary>Write an error.</summary>
    /// <param name="source">What wrote it.</param>
    /// <param name="text">The message.</param>
    public void Error(string source, string text) => Write(LogLevel.Error, source, text);

    /// <summary>The newest lines at or above a level, oldest first.</summary>
    /// <param name="last">How many at most.</param>
    /// <param name="min">The lowest level to include.</param>
    public IReadOnlyList<LogLine> Read(int last = int.MaxValue, LogLevel min = LogLevel.Debug)
    {
        lock (gate)
        {
            var picked = lines.Where(l => l.Level >= min).ToList();
            return picked.Count <= last ? picked : picked[^last..];
        }
    }

    /// <summary>Forget every line.</summary>
    public void Clear()
    {
        lock (gate)
        {
            lines.Clear();
        }
    }
}
