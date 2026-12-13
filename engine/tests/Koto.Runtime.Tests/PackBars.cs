using System.Text;
using System.Text.Json.Nodes;
using Koto.Core.Ecs;
using Koto.Core.Scenes;

namespace Koto.Runtime.Tests;

/// <summary>Bars for data.kpak: round trips, deduplication, damage detection, and loading a scene with prefabs from a pack.</summary>
public class PackBars
{
    private static byte[] Pack(Action<PackWriter> add, JsonObject? info = null)
    {
        var w = new PackWriter();
        add(w);
        using var s = new MemoryStream();
        w.Write(s, info ?? new JsonObject { ["project"] = "bars" });
        return s.ToArray();
    }

    [Fact]
    public void EntriesRoundTripAndIdenticalBytesAreStoredOnce()
    {
        byte[] same = Encoding.UTF8.GetBytes("{\"a\":1}");
        var w = new PackWriter();
        w.Add("a.kmat", Guid.NewGuid(), "material", same);
        w.Add("copy/a.kmat", Guid.NewGuid(), "material", [.. same]);
        w.Add("b.bin", Guid.Empty, "file", [1, 2, 3]);
        Assert.Equal(2, w.BlobCount);
        using var s = new MemoryStream();
        w.Write(s, new JsonObject { ["project"] = "bars", ["startupScene"] = "x.kscene" });
        using var r = new PackReader(new MemoryStream(s.ToArray()));
        Assert.Equal(3, r.Entries.Count);
        Assert.Equal(same, r.Read(r.Find("copy/a.kmat")!));
        Assert.Equal([1, 2, 3], r.Read(r.Find("b.bin")!));
        Assert.Equal("x.kscene", r.StartupScene);
        Assert.Equal(PackLayout.Format, (string?)r.Manifest["format"]);
    }

    [Fact]
    public void DamagedOrForeignFilesAreRefused()
    {
        byte[] good = Pack(w => w.Add("a.txt", Guid.Empty, "file", Encoding.UTF8.GetBytes("hello pack")));
        byte[] flipped = [.. good];
        using (var clean = new PackReader(new MemoryStream(good)))
        {
            long at = (long)clean.Manifest["blobs"]!.AsObject().First().Value![0]!;
            flipped[at + 2] ^= 0xFF; // inside the blob
        }

        using (var r = new PackReader(new MemoryStream(flipped)))
        {
            Assert.Throws<InvalidDataException>(() => r.Read(r.Find("a.txt")!));
        }

        byte[] foreign = [.. good];
        foreign[0] = (byte)'X';
        Assert.Throws<FormatException>(() => new PackReader(new MemoryStream(foreign)));
        Assert.Throws<FormatException>(() => new PackReader(new MemoryStream(good[..^10])));
    }

    [Fact]
    public void ASceneAndItsPrefabsLoadFromAPackAsFromFiles()
    {
        string dir = Path.Combine(TestScenes.Root, "game", "test-scenes");
        byte[] pack = Pack(w =>
        {
            foreach (string f in Directory.GetFiles(dir).Order(StringComparer.Ordinal))
            {
                string text = File.ReadAllText(f);
                Guid id = JsonNode.Parse(text)!["id"] is JsonNode n ? Guid.Parse((string)n!) : Guid.Empty;
                w.Add("test-scenes/" + Path.GetFileName(f), id, Path.GetExtension(f).TrimStart('.'), Encoding.UTF8.GetBytes(text));
            }
        });
        using var r = new PackReader(new MemoryStream(pack));
        var fromPack = new World();
        SceneLoader.Load(r.Scene("test-scenes/stacks.kscene"), r.Prefab, fromPack);

        // by each file's own id (another prefab's text can mention this GUID as a nested reference)
        PrefabDoc FromDisk(AssetRef a) => Directory.GetFiles(dir, "*.kprefab").Select(static f => KotoFiles.ReadPrefab(File.ReadAllText(f))).First(p => p.Id == a.Guid);
        var fromFiles = new World();
        SceneLoader.Load(KotoFiles.ReadScene(File.ReadAllText(Path.Combine(dir, "stacks.kscene"))), FromDisk, fromFiles);
        Assert.Equal(Koto.Core.WorldHash.Of(fromFiles), Koto.Core.WorldHash.Of(fromPack));
        Assert.True(fromPack.Count > 3);
    }
}
