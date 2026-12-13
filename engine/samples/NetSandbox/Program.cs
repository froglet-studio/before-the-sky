using System.Globalization;
using System.Text.Json;
using Koto.Net.Transport;
using Koto.Samples.NetSandbox;

// KotoNetSandbox: a bot load test on the in-memory network (or real UDP on loopback with --udp). Prints a JSON report.
//   --bots N --seconds S --rtt MS --jitter MS --loss PCT --chunks N --edit-every TICKS --fire-every TICKS
//   --gust-every TICKS --drones N --seed N --store DIR --udp --out report.json
var opt = new TestBedOptions();
bool udp = false;
string? outPath = null;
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
        case "--help" or "-h":
            Console.WriteLine("KotoNetSandbox [--bots 64] [--seconds 60] [--rtt 120] [--jitter 10] [--loss 2] [--chunks 16] [--edit-every 600] [--fire-every 0] [--gust-every 0] [--drones 0] [--seed 1] [--store dir] [--udp] [--out report.json]");
            return 0;
        default:
            Console.Error.WriteLine($"unknown option {args[i]} (try --help)");
            return 2;
    }
}

// Each bot's link carries the whole path (the server's own link is perfect).
opt = opt with { Link = new LinkConditions(rtt, jitter, loss) };
var report = udp ? TestBed.RunUdp(opt) : TestBed.RunLoadTest(opt);
string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
Console.WriteLine(json);
if (outPath is not null)
{
    File.WriteAllText(outPath, json);
}

return 0;
