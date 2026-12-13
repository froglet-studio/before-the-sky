using System.Text.Json;
using System.Text.Json.Nodes;

namespace Koto.Editor.Model;

/// <summary>
/// An open project: the <c>.kotoproj</c> file and the folder it sits in. Every path the editor and its tools use is
/// relative to that folder, with forward slashes, such as <c>test-scenes/crate.kprefab</c>.
/// </summary>
public sealed class Project
{
    private Project(string file, JsonObject doc)
    {
        File = Path.GetFullPath(file);
        Root = Path.GetDirectoryName(File)!;
        Doc = doc;
    }

    /// <summary>The <c>.kotoproj</c> file, absolute.</summary>
    public string File { get; }

    /// <summary>The project folder, absolute.</summary>
    public string Root { get; }

    /// <summary>The project file as JSON. Changed only through <c>project.settings.set</c>.</summary>
    public JsonObject Doc { get; private set; }

    /// <summary>The project's name.</summary>
    public string Name => (string?)Doc["name"] ?? Path.GetFileNameWithoutExtension(File);

    /// <summary>The scene the editor opens first, project relative, or null.</summary>
    public string? StartupScene => (string?)Doc["startupScene"];

    /// <summary>The project file's own path, project relative.</summary>
    public string FileRelative => Path.GetFileName(File);

    /// <summary>The folders that hold content, project relative, that exist on disk.</summary>
    public IReadOnlyList<string> ContentRoots
    {
        get
        {
            var roots = new List<string>();
            if (Doc["contentRoots"] is JsonArray a)
            {
                foreach (JsonNode? r in a)
                {
                    string? p = (string?)r?["path"];
                    if (p is not null && Directory.Exists(Full(p)))
                    {
                        roots.Add(p.TrimEnd('/'));
                    }
                }
            }

            return roots.Count > 0 ? roots : ["."];
        }
    }

    /// <summary>Open a project from its <c>.kotoproj</c> file, or from the folder that holds one.</summary>
    /// <param name="path">The file or folder.</param>
    public static Project Open(string path)
    {
        string file = path;
        if (Directory.Exists(path))
        {
            string[] found = Directory.GetFiles(path, "*.kotoproj");
            file = found.Length == 1
                ? found[0]
                : throw new FileNotFoundException(found.Length == 0 ? $"no .kotoproj in {path}" : $"more than one .kotoproj in {path}");
        }

        JsonObject doc = JsonNode.Parse(System.IO.File.ReadAllText(file))?.AsObject() ?? throw new FormatException($"{file} is not a JSON object");
        if ((string?)doc["format"] != "koto.project/0")
        {
            throw new FormatException($"{file}: format is {(string?)doc["format"] ?? "missing"}, want koto.project/0");
        }

        return new Project(file, doc);
    }

    /// <summary>Read the project file again (after <c>project.settings.set</c> or an outside edit).</summary>
    public void Reload() => Doc = JsonNode.Parse(System.IO.File.ReadAllText(File))?.AsObject() ?? Doc;

    /// <summary>The absolute path of a project-relative path.</summary>
    /// <param name="relative">Project relative, forward slashes.</param>
    public string Full(string relative)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relative);
        if (Path.IsPathRooted(relative))
        {
            throw new ArgumentException($"'{relative}' is absolute; paths are relative to the project folder");
        }

        return Path.GetFullPath(Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar)));
    }

    /// <summary>The project-relative path of an absolute path, with forward slashes.</summary>
    /// <param name="full">An absolute path.</param>
    public string Relative(string full) => Path.GetRelativePath(Root, full).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>
    /// Check that a project-relative path stays inside the project folder or one of its content roots (canon sits
    /// beside the project, at <c>../canon</c>), so a tool call cannot write elsewhere on the machine.
    /// </summary>
    /// <param name="relative">The path.</param>
    /// <returns>The absolute path.</returns>
    public string Inside(string relative)
    {
        string full = Full(relative);
        bool ok = full.StartsWith(Root + Path.DirectorySeparatorChar, StringComparison.Ordinal) || full == Root;
        foreach (string r in ContentRoots)
        {
            string rf = Full(r);
            ok |= full.StartsWith(rf + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }

        return ok ? full : throw new ArgumentException($"'{relative}' is outside the project");
    }

    /// <summary>Write JSON the way every Koto text file is written: two-space indent, a newline at the end.</summary>
    /// <param name="node">The JSON.</param>
    public static string Text(JsonNode node) => node.ToJsonString(Pretty) + "\n";

    private static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, IndentSize = 2 };
}
