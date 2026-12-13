using System.Text.Json;
using System.Text.Json.Serialization;

namespace Koto.NetTest;

/// <summary>
/// One line of a net test log (<c>.knetlog</c>): a JSON object per line, written by the server and by every client
/// while a test runs. <see cref="E"/> names the kind; the other fields are filled for the kinds that use them and
/// left out otherwise. <see cref="T"/> is seconds since the session started on the server's clock (clients use the
/// server time their last snapshot carried), so lines from different machines line up. FORMATS.md lists every kind.
/// </summary>
public sealed class NetEvent
{
    /// <summary>The kind: hello, phase, net, frames, hash, act, shot, hit, join, drop, leave, restart.</summary>
    [JsonPropertyName("e")]
    public string E { get; set; } = "";

    /// <summary>Seconds since the session started, on the server's clock.</summary>
    [JsonPropertyName("t")]
    public double T { get; set; }

    /// <summary>The sim tick, where the line is about one.</summary>
    [JsonPropertyName("tick")]
    public long? Tick { get; set; }

    // hello ---------------------------------------------------------------------------------------------------

    /// <summary>hello: the writer's participant id, as the plan names it ("server", "p1", "bot17").</summary>
    [JsonPropertyName("participant")]
    public string? Participant { get; set; }

    /// <summary>hello: server or client.</summary>
    [JsonPropertyName("role")]
    public string? Role { get; set; }

    /// <summary>hello: Server, KotoEditor or Game.</summary>
    [JsonPropertyName("app")]
    public string? App { get; set; }

    /// <summary>hello: a person plays this client (false for an autopilot bot).</summary>
    [JsonPropertyName("human")]
    public bool? Human { get; set; }

    /// <summary>hello: a stable id for the PC (a hash of its name is enough), to count machines.</summary>
    [JsonPropertyName("machine")]
    public string? Machine { get; set; }

    /// <summary>hello: the operating system, such as windows or linux.</summary>
    [JsonPropertyName("os")]
    public string? Os { get; set; }

    /// <summary>hello: how this client reaches the server: local (same PC, as the host's own player), lan, internet or relay.</summary>
    [JsonPropertyName("link")]
    public string? Link { get; set; }

    /// <summary>hello: the server runs headless with no player of its own.</summary>
    [JsonPropertyName("dedicated")]
    public bool? Dedicated { get; set; }

    /// <summary>hello: the GPU's name.</summary>
    [JsonPropertyName("gpu")]
    public string? Gpu { get; set; }

    /// <summary>hello: the GPU is the minimum spec card (or slower).</summary>
    [JsonPropertyName("minSpecGpu")]
    public bool? MinSpecGpu { get; set; }

    /// <summary>hello: the render size, [width, height].</summary>
    [JsonPropertyName("resolution")]
    public int[]? Resolution { get; set; }

    /// <summary>hello: the build id (the pack's), empty for editor runs.</summary>
    [JsonPropertyName("build")]
    public string? Build { get; set; }

    /// <summary>hello (server): who started the session: mcp (Claude through the editor's tools), editor or cli.</summary>
    [JsonPropertyName("startedBy")]
    public string? StartedBy { get; set; }

    /// <summary>hello (server): the plan file this run follows.</summary>
    [JsonPropertyName("plan")]
    public string? Plan { get; set; }

    /// <summary>hello (client): the latency and loss injected on this client's link, if any.</summary>
    [JsonPropertyName("conditions")]
    public LinkConditions? Conditions { get; set; }

    // phase, net, frames ---------------------------------------------------------------------------------------

    /// <summary>phase: main (the eight-player session) or load (the bot load test).</summary>
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    /// <summary>net: measured round trip.</summary>
    [JsonPropertyName("rttMs")]
    public double? RttMs { get; set; }

    /// <summary>net: measured packet loss over the last second, in percent.</summary>
    [JsonPropertyName("lossPct")]
    public double? LossPct { get; set; }

    /// <summary>net: bytes from the server over the last second, in kbit/s.</summary>
    [JsonPropertyName("downKbps")]
    public double? DownKbps { get; set; }

    /// <summary>net: bytes to the server over the last second, in kbit/s.</summary>
    [JsonPropertyName("upKbps")]
    public double? UpKbps { get; set; }

    /// <summary>net: prediction corrections over the last second.</summary>
    [JsonPropertyName("corrections")]
    public int? Corrections { get; set; }

    /// <summary>
    /// frames: frame times over the last second as a sparse histogram. The key is the frame time in tenths of a
    /// millisecond, rounded down ("166" is 16.6 to 16.7 ms); the value is how many frames fell there.
    /// </summary>
    [JsonPropertyName("hist")]
    public Dictionary<string, int>? Hist { get; set; }

    // hash -------------------------------------------------------------------------------------------------

    /// <summary>hash: what was hashed: a land chunk id ("c3_-2"), "liquid", or "world" for the whole world.</summary>
    [JsonPropertyName("chunk")]
    public string? Chunk { get; set; }

    /// <summary>hash, restart: the hash as hex.</summary>
    [JsonPropertyName("value")]
    public string? Value { get; set; }

    // act --------------------------------------------------------------------------------------------------

    /// <summary>
    /// act: drive, walk, dig, raise, fill (by a player; the server writes these for its AI players, with
    /// <see cref="Who"/>); trench_filled, joint_broke, contraption_broke, clock_probe (by the server).
    /// </summary>
    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    /// <summary>act (contraption_broke): how many joints the contraption had.</summary>
    [JsonPropertyName("joints")]
    public int? Joints { get; set; }

    /// <summary>act (clock_probe): the probed body's clock rate.</summary>
    [JsonPropertyName("rate")]
    public double? Rate { get; set; }

    /// <summary>act (clock_probe): how far the probed body moved.</summary>
    [JsonPropertyName("distance")]
    public double? Distance { get; set; }

    /// <summary>act (clock_probe): how far its rate-1 twin moved in the same time.</summary>
    [JsonPropertyName("refDistance")]
    public double? RefDistance { get; set; }

    // shot, hit, join, drop ----------------------------------------------------------------------------------

    /// <summary>shot (client), hit (server): the shot's id, unique per shooter.</summary>
    [JsonPropertyName("shot")]
    public long? Shot { get; set; }

    /// <summary>shot: the target the shooter aimed at.</summary>
    [JsonPropertyName("target")]
    public string? Target { get; set; }

    /// <summary>shot: on the shooter's screen the shot hit.</summary>
    [JsonPropertyName("lookedHit")]
    public bool? LookedHit { get; set; }

    /// <summary>hit (server): who fired.</summary>
    [JsonPropertyName("shooter")]
    public string? Shooter { get; set; }

    /// <summary>hit (server): the server, after rewinding, counted the hit.</summary>
    [JsonPropertyName("landed")]
    public bool? Landed { get; set; }

    /// <summary>join, drop (lost without saying goodbye), leave (a clean exit), all from the server: which participant.</summary>
    [JsonPropertyName("who")]
    public string? Who { get; set; }

    /// <summary>join (server): an AI player the server owns and runs, with no connection of its own.</summary>
    [JsonPropertyName("ai")]
    public bool? Ai { get; set; }

    /// <summary>join (server): the participant was here before and came back.</summary>
    [JsonPropertyName("rejoin")]
    public bool? Rejoin { get; set; }

    /// <summary>restart (server): down (about to stop) or up (running again).</summary>
    [JsonPropertyName("stage")]
    public string? Stage { get; set; }
}

/// <summary>Latency and loss injected on one link, as the plan asks and as a client reports it.</summary>
public sealed class LinkConditions
{
    /// <summary>Added round trip, in ms.</summary>
    [JsonPropertyName("rttMs")]
    public double RttMs { get; set; }

    /// <summary>Random variation on each packet's delay, in ms.</summary>
    [JsonPropertyName("jitterMs")]
    public double JitterMs { get; set; }

    /// <summary>Share of packets dropped, in percent.</summary>
    [JsonPropertyName("lossPct")]
    public double LossPct { get; set; }
}

/// <summary>Reads and writes net test logs.</summary>
public static class NetLog
{
    /// <summary>The file extension.</summary>
    public const string Extension = ".knetlog";

    /// <summary>The JSON options for log lines: fields left out when empty.</summary>
    public static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    /// <summary>One event as one line (no newline).</summary>
    /// <param name="e">The event.</param>
    public static string Line(NetEvent e) => JsonSerializer.Serialize(e, Options);

    /// <summary>Parse a log's text. Blank lines are skipped; a bad line throws with its number.</summary>
    /// <param name="text">The whole file.</param>
    public static List<NetEvent> Parse(string text)
    {
        var list = new List<NetEvent>();
        int n = 0;
        foreach (string raw in text.Split('\n'))
        {
            n++;
            string line = raw.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            try
            {
                list.Add(JsonSerializer.Deserialize<NetEvent>(line, Options) ?? throw new JsonException("null"));
            }
            catch (JsonException ex)
            {
                throw new FormatException($"line {n}: {ex.Message}", ex);
            }
        }

        return list;
    }
}

/// <summary>
/// Writes one participant's log. Thread-safe; each line is flushed so a crash keeps everything before it. M6's
/// server and clients own one each.
/// </summary>
public sealed class NetLogWriter : IDisposable
{
    private readonly TextWriter _out;
    private readonly Lock _gate = new();

    /// <summary>Write to a text writer (a file, or a StringWriter in bars).</summary>
    /// <param name="output">Where lines go.</param>
    public NetLogWriter(TextWriter output) => _out = output;

    /// <summary>Append one event.</summary>
    /// <param name="e">The event.</param>
    public void Write(NetEvent e)
    {
        string line = NetLog.Line(e);
        lock (_gate)
        {
            _out.Write(line);
            _out.Write('\n');
            _out.Flush();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _out.Dispose();
}
