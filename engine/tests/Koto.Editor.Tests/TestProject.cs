using Koto.Editor.Model;

namespace Koto.Editor.Tests;

/// <summary>
/// A throwaway copy of game/test-scenes as its own project in a temp folder, so bars can save, move and delete files
/// freely. Deleted when disposed.
/// </summary>
public sealed class TestProject : IDisposable
{
    public TestProject()
    {
        Dir = Path.Combine(Path.GetTempPath(), "koto-editor-" + Guid.NewGuid().ToString("N")[..10]);
        string scenes = Path.Combine(Dir, "test-scenes");
        Directory.CreateDirectory(scenes);
        string source = Path.Combine(Root, "game", "test-scenes");
        foreach (string f in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(scenes, Path.GetRelativePath(source, f));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(f, to);
        }

        File.WriteAllText(Path.Combine(Dir, "Test.kotoproj"), """
            {
              "format": "koto.project/0",
              "name": "Editor bars",
              "version": "0.0.1",
              "startupScene": "test-scenes/crates.kscene",
              "contentRoots": [ { "path": "test-scenes" }, { "path": "prefabs" }, { "path": "scenes" } ]
            }
            """);
        Directory.CreateDirectory(Path.Combine(Dir, "prefabs"));
        Directory.CreateDirectory(Path.Combine(Dir, "scenes"));
    }

    public static readonly string Root = FindRoot();

    public string Dir { get; }

    public EditorSession Open() => EditorSession.Open(Dir);

    public string Read(string rel) => File.ReadAllText(Path.Combine(Dir, rel));

    public bool Exists(string rel) => File.Exists(Path.Combine(Dir, rel));

    public void Dispose()
    {
        try
        {
            Directory.Delete(Dir, true);
        }
        catch (IOException)
        {
        }
    }

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Koto.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Koto.slnx not found");
    }
}
