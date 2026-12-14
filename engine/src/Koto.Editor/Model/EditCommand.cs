using System.Text.Json.Nodes;
using Koto.Commands;
using Koto.Core.Scenes;

namespace Koto.Editor.Model;

/// <summary>What an edit can touch: the open scene's document, and files in the project (prefabs, assets, settings).</summary>
public sealed class EditContext
{
    private readonly EditorSession editor;
    private readonly Dictionary<string, byte[]?> before;

    internal EditContext(EditorSession editor, Dictionary<string, byte[]?> before)
    {
        this.editor = editor;
        this.before = before;
    }

    /// <summary>The editor.</summary>
    public EditorSession Editor => editor;

    /// <summary>The open scene.</summary>
    public SceneDocument Scene => editor.Scene;

    /// <summary>The scene document.</summary>
    public SceneDoc Doc => editor.Scene.Doc;

    /// <summary>Write a project file (remembering what was there, for undo).</summary>
    /// <param name="path">Project relative.</param>
    /// <param name="text">The new text.</param>
    public void WriteFile(string path, string text) => WriteBytes(path, System.Text.Encoding.UTF8.GetBytes(text));

    /// <summary>Write a project file's bytes (remembering what was there, for undo).</summary>
    /// <param name="path">Project relative.</param>
    /// <param name="bytes">The new bytes.</param>
    public void WriteBytes(string path, byte[] bytes)
    {
        string full = Remember(path);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        File.WriteAllBytes(full, bytes);
    }

    /// <summary>Delete a project file (remembering it, for undo).</summary>
    /// <param name="path">Project relative.</param>
    public void DeleteFile(string path)
    {
        string full = Remember(path);
        if (File.Exists(full))
        {
            File.Delete(full);
        }
    }

    /// <summary>Read a project file's text, or null.</summary>
    /// <param name="path">Project relative.</param>
    public string? ReadFile(string path)
    {
        string full = editor.Project.Inside(path);
        return File.Exists(full) ? File.ReadAllText(full) : null;
    }

    private string Remember(string path)
    {
        path = path.Replace('\\', '/');
        string full = editor.Project.Inside(path);
        if (!before.ContainsKey(path))
        {
            before[path] = File.Exists(full) ? File.ReadAllBytes(full) : null;
        }

        return full;
    }
}

/// <summary>
/// An undoable edit to the open scene and any project files. The first <see cref="Do"/> runs the change and records
/// the scene's text and every touched file before and after; undo and redo put those back exactly. If the change or
/// the reload after it throws, everything is put back before the exception goes on. Snapshots keep undo exact while
/// scenes are small; per-field diffs can replace them when scenes grow.
/// </summary>
public sealed class EditCommand : ICommand, ICommandResult
{
    private readonly EditorSession editor;
    private readonly Func<EditContext, JsonNode?> change;
    private string? sceneBefore, sceneAfter;
    private Dictionary<string, byte[]?>? filesBefore, filesAfter;

    /// <summary>Make an edit.</summary>
    /// <param name="editor">The editor it changes.</param>
    /// <param name="name">The tool name.</param>
    /// <param name="description">The line for people.</param>
    /// <param name="change">The change; returns the tool's result, or null.</param>
    public EditCommand(EditorSession editor, string name, string description, Func<EditContext, JsonNode?> change)
    {
        this.editor = editor;
        Name = name;
        Description = description;
        this.change = change;
    }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public string Description { get; }

    /// <inheritdoc/>
    public JsonNode? Result { get; private set; }

    /// <summary>The project files this edit touched, project relative.</summary>
    public IReadOnlyCollection<string> Files => filesBefore?.Keys ?? (IReadOnlyCollection<string>)[];

    /// <inheritdoc/>
    public void Do()
    {
        if (sceneAfter is not null)
        {
            Restore(sceneAfter, filesAfter!);
            return;
        }

        string scene = editor.Scene.Text;
        var files = new Dictionary<string, byte[]?>(StringComparer.Ordinal);
        try
        {
            Result = change(new EditContext(editor, files));
            editor.AfterFilesChanged(files.Keys);
            editor.Scene.Rebuild();
        }
        catch
        {
            Restore(scene, files);
            throw;
        }

        sceneBefore = scene;
        filesBefore = files;
        sceneAfter = editor.Scene.Text;
        filesAfter = files.ToDictionary(f => f.Key, f =>
        {
            string full = editor.Project.Full(f.Key);
            return File.Exists(full) ? File.ReadAllBytes(full) : null;
        }, StringComparer.Ordinal);
    }

    /// <inheritdoc/>
    public void Undo() => Restore(sceneBefore!, filesBefore!);

    private void Restore(string scene, Dictionary<string, byte[]?> files)
    {
        foreach ((string path, byte[]? bytes) in files)
        {
            string full = editor.Project.Full(path);
            if (bytes is null)
            {
                if (File.Exists(full))
                {
                    File.Delete(full);
                }
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(full)!);
                File.WriteAllBytes(full, bytes);
            }
        }

        editor.AfterFilesChanged(files.Keys);
        editor.Scene.Doc = KotoFiles.ReadScene(scene);
        editor.Scene.Rebuild();
    }
}
