namespace Koto.NetTest;

/// <summary>Everything one participant logged, across every process it ran as (a rejoin may be a new process).</summary>
public sealed class ParticipantLog
{
    /// <summary>The participant id.</summary>
    public required string Id { get; init; }

    /// <summary>Its hello lines, first first.</summary>
    public List<NetEvent> Hellos { get; } = [];

    /// <summary>All its lines, ordered by time (stable for equal times).</summary>
    public List<NetEvent> Events { get; } = [];

    /// <summary>Its first hello.</summary>
    public NetEvent Hello => Hellos[0];

    /// <summary>Its lines of one kind.</summary>
    /// <param name="kind">The kind (<see cref="NetEvent.E"/>).</param>
    public IEnumerable<NetEvent> Of(string kind) => Events.Where(e => e.E == kind);
}

/// <summary>
/// One test run: the server's log and every client's, read from a folder of <c>.knetlog</c> files. The server's
/// <c>phase</c> lines split it into the main session and the load test.
/// </summary>
public sealed class NetRun
{
    /// <summary>The server.</summary>
    public required ParticipantLog Server { get; init; }

    /// <summary>Every client, by participant id, in id order.</summary>
    public required SortedDictionary<string, ParticipantLog> Clients { get; init; }

    /// <summary>When the main session started.</summary>
    public double MainStart { get; private init; }

    /// <summary>When the main session ended (the load test's start, or the last line).</summary>
    public double MainEnd { get; private init; }

    /// <summary>When the load test started, if it did.</summary>
    public double? LoadStart { get; private init; }

    /// <summary>The run's last line.</summary>
    public double End { get; private init; }

    /// <summary>Clients that joined during the main session.</summary>
    public IEnumerable<ParticipantLog> MainClients => Clients.Values.Where(c => c.Hello.T < MainEnd);

    /// <summary>The AI players the server ran in the main session, by id.</summary>
    public IEnumerable<string> MainAi => Server.Of("join").Where(e => e.Ai == true && e.Who is not null && e.T < MainEnd)
        .Select(e => e.Who!).Distinct().Order(StringComparer.Ordinal);

    /// <summary>Clients that joined during the load test.</summary>
    public IEnumerable<ParticipantLog> LoadClients => Clients.Values.Where(c => c.Hello.T >= MainEnd && LoadStart is not null);

    /// <summary>Read every <c>.knetlog</c> in a folder (not its subfolders).</summary>
    /// <param name="folder">The run folder.</param>
    public static NetRun Load(string folder) =>
        FromLogs(Directory.GetFiles(folder, "*" + NetLog.Extension)
            .Order(StringComparer.Ordinal)
            .Select(f => (Path.GetFileName(f), File.ReadAllText(f))));

    /// <summary>Build a run from log texts.</summary>
    /// <param name="logs">Each file's name (for errors) and text.</param>
    public static NetRun FromLogs(IEnumerable<(string Name, string Text)> logs)
    {
        var byId = new SortedDictionary<string, ParticipantLog>(StringComparer.Ordinal);
        foreach ((string name, string text) in logs)
        {
            List<NetEvent> events = NetLog.Parse(text);
            if (events.Count == 0)
            {
                continue;
            }

            NetEvent hello = events[0];
            if (hello.E != "hello" || string.IsNullOrEmpty(hello.Participant))
            {
                throw new FormatException($"{name}: the first line must be a hello with a participant");
            }

            if (!byId.TryGetValue(hello.Participant, out ParticipantLog? log))
            {
                log = new ParticipantLog { Id = hello.Participant };
                byId.Add(log.Id, log);
            }

            log.Hellos.AddRange(events.Where(e => e.E == "hello"));
            log.Events.AddRange(events);
        }

        foreach (ParticipantLog log in byId.Values)
        {
            Sort(log.Hellos);
            Sort(log.Events);
        }

        ParticipantLog[] servers = [.. byId.Values.Where(l => l.Hello.Role == "server")];
        if (servers.Length != 1)
        {
            throw new FormatException($"a run needs exactly one server log, found {servers.Length}");
        }

        ParticipantLog server = servers[0];
        byId.Remove(server.Id);
        double end = byId.Values.Append(server).SelectMany(l => l.Events).Select(e => e.T).DefaultIfEmpty(0).Max();
        double mainStart = server.Of("phase").FirstOrDefault(e => e.Name == "main")?.T ?? server.Hello.T;
        double? loadStart = server.Of("phase").FirstOrDefault(e => e.Name == "load")?.T;
        return new NetRun
        {
            Server = server,
            Clients = byId,
            MainStart = mainStart,
            MainEnd = loadStart ?? end,
            LoadStart = loadStart,
            End = end,
        };
    }

    private static void Sort(List<NetEvent> list)
    {
        NetEvent[] sorted = [.. list.Select((e, i) => (e, i)).OrderBy(p => p.e.T).ThenBy(p => p.i).Select(p => p.e)];
        list.Clear();
        list.AddRange(sorted);
    }
}
