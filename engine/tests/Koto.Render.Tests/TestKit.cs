using System.Text.Json.Nodes;
using Koto.Core.Ecs;
using Koto.Core.Scenes;
using Koto.Gpu;
using Koto.Render.Frame;

namespace Koto.Render.Tests;

/// <summary>Shared by the render bars: the GPU (or a skip), the test scenes, and a way to look at a frame.</summary>
internal static class TestKit
{
    /// <summary>game/ in this repo.</summary>
    public static string Game { get; } = FindGame();

    /// <summary>Open the GPU, or skip the bar (unless KOTO_REQUIRE_GPU=1, as in CI).</summary>
    public static GpuDevice Gpu()
    {
        bool require = Environment.GetEnvironmentVariable("KOTO_REQUIRE_GPU") == "1";
        try
        {
            try
            {
                return GpuDevice.OpenHeadless();
            }
            catch (GpuUnavailableException) when (GpuDevice.LibraryPresent)
            {
                return GpuDevice.OpenHeadless(fallbackAdapter: true);
            }
        }
        catch (GpuUnavailableException e) when (!require)
        {
            Assert.Skip(e.Message);
            throw;
        }
    }

    /// <summary>Resolve a GUID or project path the way the editor's asset database does (ids in files, .meta sidecars).</summary>
    public static string? Locate(string guidOrPath)
    {
        string direct = Path.Combine(Game, guidOrPath);
        if (File.Exists(direct))
        {
            return direct;
        }

        if (!Guid.TryParse(guidOrPath, out Guid g))
        {
            return null;
        }

        foreach (string f in Directory.EnumerateFiles(Path.Combine(Game, "test-scenes"), "*", SearchOption.AllDirectories))
        {
            string text = f.EndsWith(".meta", StringComparison.Ordinal) || f.EndsWith(".kmat", StringComparison.Ordinal) || f.EndsWith(".kscene", StringComparison.Ordinal) ? File.ReadAllText(f) : "";
            if (text.Length > 0 && JsonNode.Parse(text) is JsonObject o && (string?)(o["guid"] ?? o["id"]) is string s && Guid.Parse(s) == g)
            {
                return f.EndsWith(".meta", StringComparison.Ordinal) ? f[..^5] : f;
            }
        }

        return null;
    }

    /// <summary>Load a test scene into a world.</summary>
    public static World LoadScene(string path)
    {
        var world = new World();
        SceneLoader.Load(KotoFiles.ReadScene(File.ReadAllText(Path.Combine(Game, path))), r => KotoFiles.ReadPrefab(File.ReadAllText(Locate(r.Path!)!)), world);
        return world;
    }

    /// <summary>The lit test scene, ready to draw.</summary>
    public static RenderScene Yard(out RenderAssets assets)
    {
        assets = new RenderAssets(Locate);
        return SceneExtract.FromWorld(LoadScene("test-scenes/lit-yard.kscene"), assets);
    }

    /// <summary>Keep a frame for a person to look at, when KOTO_RENDER_OUT names a folder.</summary>
    public static void Keep(string name, byte[] rgba, int w, int h)
    {
        string? dir = Environment.GetEnvironmentVariable("KOTO_RENDER_OUT");
        if (dir is not null)
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, $"{name}-{w}x{h}.rgba"), rgba);
        }
    }

    private static string FindGame()
    {
        for (string? d = AppContext.BaseDirectory; d is not null; d = Path.GetDirectoryName(d))
        {
            if (File.Exists(Path.Combine(d, "game", "BeforeTheSky.kotoproj")))
            {
                return Path.Combine(d, "game");
            }
        }

        throw new DirectoryNotFoundException("game/BeforeTheSky.kotoproj not found above the test binaries");
    }
}
