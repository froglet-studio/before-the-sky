using Koto.Net.Land;
using Koto.Net.Session;
using Koto.Net.Transport;
using Koto.NetPlay.Sandbox;
using Koto.Samples.NetSandbox;

namespace Koto.Net.Tests;

/// <summary>The world store keeps every edit across a server restart, and dropped clients rejoin within 10 seconds.</summary>
public sealed class PersistenceBars : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "koto-net-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, true);
        }
    }

    [Fact]
    public void A_restarted_server_comes_back_with_every_edit_and_clients_rejoin_within_10_seconds()
    {
        using var bed = new TestBed(new TestBedOptions { Bots = 4, Link = new LinkConditions(120, 10, 2), EditEveryTicks = 120, StoreDirectory = _dir });
        bed.Run(20);
        foreach (var c in bed.Clients)
        {
            c.Bot.EditEveryTicks = 0;
        }

        bed.Run(2);
        long edits = bed.Server.EditSeq;
        Assert.True(edits > 40);
        var before = bed.ServerLand.Chunks.ToDictionary(k => k, bed.ServerLand.Hash);

        bed.RestartServer();
        Assert.Equal(edits, bed.Server.EditSeq);
        Assert.All(bed.ServerLand.Chunks, k => Assert.Equal(before[k], bed.ServerLand.Hash(k)));

        bed.Run(10);
        Assert.All(bed.Clients, c => Assert.Equal(ClientPhase.Ready, c.Session.Phase));
        Assert.All(bed.Clients, c => Assert.True(c.Session.JoinSeconds < 10, $"rejoin took {c.Session.JoinSeconds} s"));
        Assert.Equal(0, bed.DesyncedChunks());
    }

    [Fact]
    public void A_torn_last_log_record_is_dropped_and_the_rest_replays()
    {
        var land = new SandboxLand(4);
        var dirty = new HashSet<ChunkKey>();
        using (var store = new WorldStore(_dir, snapshotEvery: 3))
        {
            store.Restore(land, dirty);
            for (int i = 1; i <= 5; i++)
            {
                var e = new EditCommand(1, 10_000 * i, 0, 20_000, 3000, 500);
                land.Apply(e);
                var touched = new List<ChunkKey>();
                land.Affected(e, touched);
                dirty.UnionWith(touched);
                store.Append(i, e);
                if (store.SinceSnapshot >= store.SnapshotEvery)
                {
                    store.Snapshot(land, dirty, i);
                }
            }
        }

        File.AppendAllBytes(Path.Combine(_dir, "edits.log"), [6, 1, 0x80]);
        var again = new SandboxLand(4);
        using var reopened = new WorldStore(_dir);
        long seq = reopened.Restore(again, []);
        Assert.Equal(5, seq);
        Assert.All(land.Chunks, k => Assert.Equal(land.Hash(k), again.Hash(k)));
    }
}
