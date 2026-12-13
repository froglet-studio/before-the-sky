using System.Globalization;
using System.Text.Json;
using Koto.Net.Transport;
using Koto.NetPlay;
using Koto.Samples.NetSandbox;

// KotoNetSandbox: a bot load test on the in-memory network (or real UDP on loopback with --udp). Prints a JSON report.
//   --bots N --seconds S --rtt MS --jitter MS --loss PCT --chunks N --edit-every TICKS --fire-every TICKS
//   --gust-every TICKS --drones N --seed N --store DIR --udp --out report.json
// Over real sockets:
//   --relay-serve PORT                          run a relay
//   --host [--relay HOST:PORT] [--port N] [--people N] [--ai N] [--bot file.kbot] [--logs DIR]   host headless
//   --load HOST:PORT | RELAY:PORT/CODE --bots N  open every bot connection from this one process
var opt = new TestBedOptions();
bool udp = false, host = false;
string? outPath = null, relayAt = null, load = null, logs = null, aiBot = null;
int relayServe = 0, port = 0, people = 8, ai = 0;
double rtt = 120, jitter = 10, loss = 2;
for (int i = 0; i < args.Length; i++)
{
    string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
    double Num() => double.Parse(Next(), CultureInfo.InvariantCulture);
    switch (args[i])
    {
        case "--bots": opt = opt with { Bots = (int)Num() }; break;
        case "--seconds": opt = opt with { Seconds = Num() }; break;
        case "--rtt": rtt = Num(); break;
        case "--jitter": jitter = Num(); break;
        case "--loss": loss = Num(); break;
        case "--chunks": opt = opt with { Chunks = (int)Num() }; break;
        case "--edit-every": opt = opt with { EditEveryTicks = (int)Num() }; break;
        case "--fire-every": opt = opt with { FireEveryTicks = (int)Num() }; break;
        case "--gust-every": opt = opt with { GustEveryTicks = (int)Num() }; break;
        case "--drones": opt = opt with { Drones = (int)Num() }; break;
        case "--seed": opt = opt with { Seed = (uint)Num() }; break;
        case "--store": opt = opt with { StoreDirectory = Next() }; break;
        case "--udp": udp = true; break;
        case "--out": outPath = Next(); break;
        case "--relay-serve": relayServe = (int)Num(); break;
        case "--host": host = true; break;
        case "--relay": relayAt = Next(); break;
        case "--port": port = (int)Num(); break;
        case "--people": people = (int)Num(); break;
        case "--ai": ai = (int)Num(); break;
        case "--bot": aiBot = Next(); break;
        case "--logs": logs = Next(); break;
        case "--load": load = Next(); break;
        case "--help" or "-h":
            Console.WriteLine("KotoNetSandbox [--bots 64] [--seconds 60] [--rtt 120] [--jitter 10] [--loss 2] [--chunks 16] [--edit-every 600] [--fire-every 0] [--gust-every 0] [--drones 0] [--seed 1] [--store dir] [--udp] [--out report.json] | --relay-serve PORT | --host [--relay HOST:PORT] [--port N] [--people 8] [--ai 0] [--bot file.kbot] [--logs DIR] | --load HOST:PORT[/CODE]");
            return 0;
        default:
            Console.Error.WriteLine($"unknown option {args[i]} (try --help)");
            return 2;
    }
}

if (relayServe > 0)
{
    return LiveModes.Relay(relayServe, opt.Seconds);
}

if (host)
{
    return LiveModes.Host(relayAt, port, HostSettings.With(people, ai, aiBot), logs, opt.Seconds, opt.Chunks);
}

// Each bot's link carries the whole path (the server's own link is perfect).
opt = opt with { Link = new LinkConditions(rtt, jitter, loss) };
var report = load is not null ? LiveModes.Load(load, opt.Bots, opt.Seconds, opt.Chunks) : udp ? TestBed.RunUdp(opt) : TestBed.RunLoadTest(opt);
string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
Console.WriteLine(json);
if (outPath is not null)
{
    File.WriteAllText(outPath, json);
}

return 0;
