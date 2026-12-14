using System.Text.Json;
using System.Text.Json.Serialization;

namespace Koto.NetTest;

/// <summary>
/// A multiplayer test plan (<c>.knettest</c>): who takes part, on which machines and links, and the numbers each
/// criterion must reach. The judge reads a run against it; the rehearsal writes a run from it. Every threshold is
/// data, so a plan can be tightened without touching code.
/// </summary>
public sealed class TestPlan
{
    /// <summary>The format and version.</summary>
    [JsonPropertyName("format")]
    public string Format { get; set; } = "koto.nettest/0";

    /// <summary>A name for reports.</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    /// <summary>The scene the session plays, by GUID with a path hint.</summary>
    [JsonPropertyName("scene")]
    public AssetLink? Scene { get; set; }

    /// <summary>The server's requirements.</summary>
    [JsonPropertyName("server")]
    public ServerSpec Server { get; set; } = new();

    /// <summary>Every client of the main session.</summary>
    [JsonPropertyName("participants")]
    public List<PlannedParticipant> Participants { get; set; } = [];

    /// <summary>Who must be in the main session.</summary>
    [JsonPropertyName("roster")]
    public RosterRule Roster { get; set; } = new();

    /// <summary>What everyone must do in the world.</summary>
    [JsonPropertyName("gameplay")]
    public GameplayRule Gameplay { get; set; } = new();

    /// <summary>Hits under latency and loss.</summary>
    [JsonPropertyName("lagComp")]
    public LagCompRule LagComp { get; set; } = new();

    /// <summary>The long session with no desync.</summary>
    [JsonPropertyName("soak")]
    public SoakRule Soak { get; set; } = new();

    /// <summary>Frame rate on every client.</summary>
    [JsonPropertyName("frames")]
    public FrameRule Frames { get; set; } = new();

    /// <summary>Server restart and rejoin.</summary>
    [JsonPropertyName("recovery")]
    public RecoveryRule Recovery { get; set; } = new();

    /// <summary>The bot load test after the main session.</summary>
    [JsonPropertyName("load")]
    public LoadRule Load { get; set; } = new();

    /// <summary>Claude's part.</summary>
    [JsonPropertyName("claude")]
    public ClaudeRule Claude { get; set; } = new();

    /// <summary>Read a plan's text.</summary>
    /// <param name="json">The .knettest file.</param>
    public static TestPlan Read(string json)
    {
        var plan = JsonSerializer.Deserialize<TestPlan>(json, ReadOptions) ?? throw new FormatException("empty plan");
        if (plan.Format != "koto.nettest/0")
        {
            throw new FormatException($"unknown plan format '{plan.Format}'");
        }

        return plan;
    }

    private static readonly JsonSerializerOptions ReadOptions = new() { ReadCommentHandling = JsonCommentHandling.Skip };
}

/// <summary>An asset by GUID, with a path hint.</summary>
public sealed class AssetLink
{
    /// <summary>The GUID.</summary>
    [JsonPropertyName("guid")]
    public string Guid { get; set; } = "";

    /// <summary>The path hint.</summary>
    [JsonPropertyName("path")]
    public string? Path { get; set; }
}

/// <summary>What the server must be.</summary>
public sealed class ServerSpec
{
    /// <summary>
    /// host: one player's game (editor or Game.exe) runs the session and the others join it, through a relay when
    /// needed (Koto's model, as in Cosmic Shore). dedicated: a headless server with no player of its own.
    /// </summary>
    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "host";

    /// <summary>host mode: the participant whose game hosts.</summary>
    [JsonPropertyName("host")]
    public string? Host { get; set; }

    /// <summary>dedicated mode: the server's operating system.</summary>
    [JsonPropertyName("os")]
    public string Os { get; set; } = "linux";

    /// <summary>dedicated mode: headless, with no player of its own.</summary>
    [JsonPropertyName("dedicated")]
    public bool Dedicated { get; set; } = true;

    /// <summary>The plan wants a player-hosted session.</summary>
    [JsonIgnore]
    public bool IsHost => Mode == "host";
}

/// <summary>One planned client.</summary>
public sealed class PlannedParticipant
{
    /// <summary>The participant id the logs use.</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    /// <summary>KotoEditor or Game for a connected client; AI for a player the server owns and runs.</summary>
    [JsonPropertyName("app")]
    public string App { get; set; } = "Game";

    /// <summary>A person plays it; otherwise <see cref="Bot"/> drives it (on the server for an AI player).</summary>
    [JsonPropertyName("human")]
    public bool Human { get; set; }

    /// <summary>The PC, by a label the run sheet uses (A, B, C...).</summary>
    [JsonPropertyName("machine")]
    public string Machine { get; set; } = "";

    /// <summary>local (the host's own player), lan, internet, or relay (over the internet through a relay).</summary>
    [JsonPropertyName("link")]
    public string Link { get; set; } = "lan";

    /// <summary>The bot script, for a bot.</summary>
    [JsonPropertyName("bot")]
    public string? Bot { get; set; }

    /// <summary>Latency and loss to inject on this client's link.</summary>
    [JsonPropertyName("conditions")]
    public LinkConditions? Conditions { get; set; }
}

/// <summary>Criterion 1: who is in the session.</summary>
public sealed class RosterRule
{
    /// <summary>Players in the main session: connected clients plus the server's AI players.</summary>
    [JsonPropertyName("players")]
    public int Players { get; set; } = 8;

    /// <summary>Of them, in KotoEditor play mode.</summary>
    [JsonPropertyName("editorClients")]
    public int EditorClients { get; set; } = 2;

    /// <summary>Of them, on a Game.exe the editor built.</summary>
    [JsonPropertyName("gameClients")]
    public int GameClients { get; set; } = 6;

    /// <summary>At least this many are people.</summary>
    [JsonPropertyName("minHumans")]
    public int MinHumans { get; set; } = 4;

    /// <summary>Client PCs, at least.</summary>
    [JsonPropertyName("minMachines")]
    public int MinMachines { get; set; } = 3;

    /// <summary>Client PCs that reach the host over the internet (directly or through a relay), at least.</summary>
    [JsonPropertyName("minInternetMachines")]
    public int MinInternetMachines { get; set; } = 2;

    /// <summary>Editors on one PC, at most.</summary>
    [JsonPropertyName("maxEditorsPerMachine")]
    public int MaxEditorsPerMachine { get; set; } = 1;

    /// <summary>Clients of any kind on one PC, at most (an editor and its copies).</summary>
    [JsonPropertyName("maxClientsPerMachine")]
    public int MaxClientsPerMachine { get; set; } = 4;
}

/// <summary>Criterion 2: the world is used.</summary>
public sealed class GameplayRule
{
    /// <summary>Every player does each of these.</summary>
    [JsonPropertyName("everyPlayer")]
    public List<string> EveryPlayer { get; set; } = ["dig", "raise"];

    /// <summary>Every player does at least one of these.</summary>
    [JsonPropertyName("everyPlayerAnyOf")]
    public List<string> EveryPlayerAnyOf { get; set; } = ["drive", "walk"];

    /// <summary>The server reports a trench filled with liquid.</summary>
    [JsonPropertyName("trenchFilled")]
    public bool TrenchFilled { get; set; } = true;

    /// <summary>A contraption with at least this many joints breaks.</summary>
    [JsonPropertyName("contraptionJoints")]
    public int ContraptionJoints { get; set; } = 3;

    /// <summary>The slow body's clock rate.</summary>
    [JsonPropertyName("slowClockRate")]
    public double SlowClockRate { get; set; } = 0.4;

    /// <summary>How far its distance ratio may stray from its rate, as a share of the rate.</summary>
    [JsonPropertyName("clockTolerance")]
    public double ClockTolerance { get; set; } = 0.02;
}

/// <summary>Criterion 3: hits under latency and loss.</summary>
public sealed class LagCompRule
{
    /// <summary>Clients that play with conditions injected.</summary>
    [JsonPropertyName("clients")]
    public int Clients { get; set; } = 2;

    /// <summary>Their measured round trip, at least (median).</summary>
    [JsonPropertyName("minRttMs")]
    public double MinRttMs { get; set; } = 120;

    /// <summary>Their measured loss, at least (mean).</summary>
    [JsonPropertyName("minLossPct")]
    public double MinLossPct { get; set; } = 2;

    /// <summary>Shots that looked like hits, at least, per client.</summary>
    [JsonPropertyName("minShotsEach")]
    public int MinShotsEach { get; set; } = 20;

    /// <summary>Share of looked-like hits the server must count.</summary>
    [JsonPropertyName("minLandedShare")]
    public double MinLandedShare { get; set; } = 0.95;
}

/// <summary>Criterion 4: no desync.</summary>
public sealed class SoakRule
{
    /// <summary>Minutes the session must run with every player in it.</summary>
    [JsonPropertyName("minutes")]
    public double Minutes { get; set; } = 30;

    /// <summary>No client gets more corrections than this in any one second.</summary>
    [JsonPropertyName("maxCorrectionsPerSecond")]
    public int MaxCorrectionsPerSecond { get; set; } = 1;

    /// <summary>Each client reports a hash at least this often, in seconds.</summary>
    [JsonPropertyName("maxHashGapSeconds")]
    public double MaxHashGapSeconds { get; set; } = 60;
}

/// <summary>Criterion 5: frame rate.</summary>
public sealed class FrameRule
{
    /// <summary>95th percentile frame time, at most.</summary>
    [JsonPropertyName("p95Ms")]
    public double P95Ms { get; set; } = 16.7;

    /// <summary>The render size every client must run at.</summary>
    [JsonPropertyName("resolution")]
    public int[] Resolution { get; set; } = [1920, 1080];

    /// <summary>Every client runs on the minimum spec GPU.</summary>
    [JsonPropertyName("minSpecGpu")]
    public bool MinSpecGpu { get; set; } = true;

    /// <summary>Check only clients a person plays; bots run without drawing.</summary>
    [JsonPropertyName("peopleOnly")]
    public bool PeopleOnly { get; set; } = true;
}

/// <summary>Criterion 6: restart and rejoin.</summary>
public sealed class RecoveryRule
{
    /// <summary>The server restarts mid-session and comes back with the same world.</summary>
    [JsonPropertyName("serverRestart")]
    public bool ServerRestart { get; set; } = true;

    /// <summary>A dropped client is back within this many seconds.</summary>
    [JsonPropertyName("rejoinSeconds")]
    public double RejoinSeconds { get; set; } = 10;
}

/// <summary>Criterion 7: the bot load test.</summary>
public sealed class LoadRule
{
    /// <summary>Bot clients connected at once.</summary>
    [JsonPropertyName("bots")]
    public int Bots { get; set; } = 64;

    /// <summary>Seconds the load must hold.</summary>
    [JsonPropertyName("seconds")]
    public double Seconds { get; set; } = 300;

    /// <summary>Mean download per client, at most.</summary>
    [JsonPropertyName("avgDownKbps")]
    public double AvgDownKbps { get; set; } = 256;

    /// <summary>Download per client in any second, at most.</summary>
    [JsonPropertyName("peakDownKbps")]
    public double PeakDownKbps { get; set; } = 512;

    /// <summary>The bot script every load bot runs.</summary>
    [JsonPropertyName("bot")]
    public string? Bot { get; set; }
}

/// <summary>Criterion 8: Claude runs it.</summary>
public sealed class ClaudeRule
{
    /// <summary>Who must have started the session.</summary>
    [JsonPropertyName("startedBy")]
    public string StartedBy { get; set; } = "mcp";
}
