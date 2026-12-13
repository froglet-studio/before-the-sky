using System.Diagnostics;
using System.Globalization;
using System.Net;
using Koto.Net.Relay;
using Koto.Net.Transport;

// KotoRelay [--port 47810] [--max-rooms 512] [--seconds 0]
// Passes datagrams between each host and the players in its room. Prints a status line every minute.
int port = 47810, maxRooms = 512;
double seconds = 0;
for (int i = 0; i < args.Length; i++)
{
    string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"{args[i]} needs a value");
    switch (args[i])
    {
        case "--port": port = int.Parse(Next(), CultureInfo.InvariantCulture); break;
        case "--max-rooms": maxRooms = int.Parse(Next(), CultureInfo.InvariantCulture); break;
        case "--seconds": seconds = double.Parse(Next(), CultureInfo.InvariantCulture); break;
        case "--help" or "-h":
            Console.WriteLine("KotoRelay [--port 47810] [--max-rooms 512] [--seconds 0 (forever)]");
            return 0;
        default:
            Console.Error.WriteLine($"unknown option {args[i]} (try --help)");
            return 2;
    }
}

using var socket = new UdpTransport(new IPEndPoint(IPAddress.Any, port));
var relay = new RelayServer(socket, new RelayConfig { MaxRooms = maxRooms });
Console.WriteLine($"KotoRelay on udp {socket.Bound}");
var clock = Stopwatch.StartNew();
double nextStatus = 60;
while (seconds <= 0 || clock.Elapsed.TotalSeconds < seconds)
{
    double now = clock.Elapsed.TotalSeconds;
    relay.Update(now);
    if (now >= nextStatus)
    {
        nextStatus += 60;
        Console.WriteLine($"{DateTime.UtcNow:u} rooms {relay.Rooms}, forwarded {relay.Forwarded}, dropped {relay.Dropped}");
    }

    Thread.Sleep(1);
}

return 0;
