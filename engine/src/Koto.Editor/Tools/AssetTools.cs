using System.Text.Json;
using System.Text.Json.Nodes;
using Json.Schema;
using Koto.Core.Scenes;
using Koto.Editor.Model;

namespace Koto.Editor.Tools;

public static partial class EditorTools
{
    private static readonly Dictionary<string, string> SchemaFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        [".kotoproj"] = "kotoproj",
        [".kscene"] = "kscene",
        [".kprefab"] = "kprefab",
        [".kmat"] = "kmat",
        [".kphys"] = "kphys",
    };

    private static void ProjectTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Add("project.info", "The project: name, folder, content roots, startup scene, asset counts, and the open scene.", S.None, ToolKind.Query, _ =>
        {
            var counts = new JsonObject();
            foreach (var g in ed.Assets.All.GroupBy(static a => a.Kind).OrderBy(static g => g.Key))
            {
                counts[g.Key.ToString().ToLowerInvariant()] = g.Count();
            }

            return new ToolOutput(new JsonObject
            {
                ["name"] = ed.Project.Name,
                ["file"] = ed.Project.FileRelative,
                ["folder"] = ed.Project.Root,
                ["contentRoots"] = new JsonArray([.. ed.Project.ContentRoots.Select(static r => (JsonNode)r)]),
                ["startupScene"] = ed.Project.StartupScene,
                ["assets"] = counts,
                ["openScene"] = SceneSummary(ed),
                ["tools"] = ed.Tools.All.Count,
            });
        });
        t.Add("project.search", "Find assets by part of their path (case-insensitive), optionally of one kind.",
            S.Obj([], ("query", S.Str("Part of the path; empty lists everything")), ("kind", S.Str("scene, prefab, material, physics, data or imported"))),
            ToolKind.Query, a =>
            {
                string q = a.OptStr("query") ?? "";
                string? kind = a.OptStr("kind");
                return new ToolOutput(new JsonArray([.. ed.Assets.All
                    .Where(x => x.Path.Contains(q, StringComparison.OrdinalIgnoreCase) && (kind is null || x.Kind.ToString().Equals(kind, StringComparison.OrdinalIgnoreCase)))
                    .Select(x => (JsonNode)new JsonObject { ["path"] = x.Path, ["id"] = G(x.Id), ["kind"] = x.Kind.ToString().ToLowerInvariant() })]));
            });
        t.Add("project.settings.get", "Read the project file (.kotoproj), whole or one field by dot path.",
            S.Obj([], ("field", S.Str("Dot path, like sim.tickHz"))), ToolKind.Query, a =>
                new ToolOutput(a.OptStr("field") is string f ? JsonPath.Get(ed.Project.Doc, f)?.DeepClone() : ed.Project.Doc.DeepClone()));
        t.Command("project.settings.set", "Set a field of the project file (.kotoproj) by dot path; value null removes it.",
            S.Obj(["field"], ("field", S.Str("Dot path, like startupScene")), ("value", S.Any("The new value"))), a =>
            {
                string field = a.Str("field");
                if (field is "format")
                {
                    throw new ToolException("the project's format is fixed");
                }

                JsonNode? value = a.Node("value");
                return ($"Set project {field}", c =>
                {
                    JsonObject doc = JsonNode.Parse(c.ReadFile(ed.Project.FileRelative)!)!.AsObject();
                    if (value is null)
                    {
                        JsonPath.Remove(doc, field);
                    }
                    else
                    {
                        JsonPath.Set(doc, field, value);
                    }

                    c.WriteFile(ed.Project.FileRelative, Project.Text(doc));
                    return null;
                }
                );
            });
    }

    private static void AssetTools(EditorSession ed)
    {
        ToolRegistry t = ed.Tools;
        t.Command("asset.import", "Copy a file into the project. Imported sources (PNG, glTF, WAV...) get a .meta sidecar with a new GUID; Koto text files get a new id.",
            S.Obj(["source", "path"], ("source", S.Str("The file to copy: absolute, or project relative")), ("path", S.Str("Where it goes, project relative"))), a =>
            {
                string source = a.Str("source");
                string full = Path.IsPathRooted(source) ? source : ed.Project.Full(source);
                if (!File.Exists(full))
                {
                    throw new ToolException($"no file at {source}");
                }

                string path = a.Str("path");
                return ($"Import {path}", c =>
                {
                    if (c.ReadFile(path) is not null)
                    {
                        throw new InvalidOperationException($"{path} already exists");
                    }

                    Guid id = Guid.CreateVersion7();
                    if (AssetDatabase.TextKinds.ContainsKey(Path.GetExtension(path)))
                    {
                        JsonObject doc = JsonNode.Parse(File.ReadAllText(full))!.AsObject();
                        doc["id"] = G(id);
                        c.WriteFile(path, Project.Text(doc));
                    }
                    else
                    {
                        c.WriteBytes(path, File.ReadAllBytes(full));
                        c.WriteFile(AssetDatabase.MetaOf(path), Project.Text(new JsonObject
                        {
                            ["guid"] = G(id),
                            ["importer"] = Path.GetExtension(path).TrimStart('.').ToLowerInvariant(),
                        }));
                    }

                    return new JsonObject { ["path"] = path, ["id"] = G(id) };
                }
                );
            });
        t.Command("asset.move", "Move or rename an asset (and its .meta). References keep working by GUID; their path hints are updated.",
            S.Obj(["from", "to"], ("from", S.Str("The asset, by path or GUID")), ("to", S.Str("Its new path, project relative"))), a =>
            {
                AssetEntry asset = ed.Assets.Resolve(a.Str("from"));
                string to = a.Str("to").Replace('\\', '/');
                return ($"Move {asset.Path} to {to}", c => Move(c, asset, to));
            });
        t.Command("asset.rename", "Rename an asset in its folder (same as asset.move with a new file name).",
            S.Obj(["asset", "name"], ("asset", S.Str("The asset, by path or GUID")), ("name", S.Str("The new file name, with its extension"))), a =>
            {
                AssetEntry asset = ed.Assets.Resolve(a.Str("asset"));
                string name = a.Str("name");
                if (name.Contains('/') || name.Contains('\\'))
                {
                    throw new ToolException("asset.rename: name is a file name; use asset.move to change folders");
                }

                int slash = asset.Path.LastIndexOf('/');
                string to = slash < 0 ? name : asset.Path[..(slash + 1)] + name;
                return ($"Rename {asset.Path} to {name}", c => Move(c, asset, to));
            });
        t.Command("asset.set", "Set a field in a Koto text asset (.kmat, .kphys, .kprefab...) by dot path: parameter editing for assets.",
            S.Obj(["asset", "field"], ("asset", S.Str("The asset, by path or GUID")), ("field", S.Str("Dot path, like parameters.roughness")), ("value", S.Any("The new value; null removes the field"))), a =>
            {
                AssetEntry asset = ed.Assets.Resolve(a.Str("asset"));
                string field = a.Str("field");
                if (asset.Kind is AssetKind.Imported or AssetKind.Scene)
                {
                    throw new ToolException(asset.Kind == AssetKind.Scene ? "edit scenes by opening them" : $"{asset.Path} is an imported file; edit its source");
                }

                if (field is "id" or "format")
                {
                    throw new ToolException($"an asset's {field} is fixed");
                }

                JsonNode? value = a.Node("value");
                return ($"Set {Path.GetFileName(asset.Path)} {field}", c =>
                {
                    JsonObject doc = JsonNode.Parse(c.ReadFile(asset.Path)!)!.AsObject();
                    if (value is null)
                    {
                        JsonPath.Remove(doc, field);
                    }
                    else
                    {
                        JsonPath.Set(doc, field, value);
                    }

                    c.WriteFile(asset.Path, asset.Kind == AssetKind.Prefab ? KotoFiles.Write(KotoFiles.ReadPrefab(doc.ToJsonString())) : Project.Text(doc));
                    return null;
                }
                );
            });
        t.Add("asset.get", "Read a Koto text asset (or an imported file's .meta) as JSON.",
            S.Obj(["asset"], ("asset", S.Str("The asset, by path or GUID"))), ToolKind.Query, a =>
            {
                AssetEntry asset = ed.Assets.Resolve(a.Str("asset"));
                string file = asset.Kind == AssetKind.Imported ? AssetDatabase.MetaOf(asset.Path) : asset.Path;
                return new ToolOutput(new JsonObject
                {
                    ["path"] = asset.Path,
                    ["id"] = G(asset.Id),
                    ["kind"] = asset.Kind.ToString().ToLowerInvariant(),
                    ["content"] = JsonNode.Parse(File.ReadAllText(ed.Project.Full(file))),
                });
            });
        t.Add("asset.refs", "Which project files (and the open scene) refer to an asset.",
            S.Obj(["asset"], ("asset", S.Str("The asset, by path or GUID"))), ToolKind.Query, a =>
            {
                AssetEntry asset = ed.Assets.Resolve(a.Str("asset"));
                var found = new JsonArray();
                foreach (AssetEntry other in ed.Assets.All.Where(static x => x.Kind != AssetKind.Imported))
                {
                    if (RefsIn(JsonNode.Parse(File.ReadAllText(ed.Project.Full(other.Path)))).Contains(asset.Id))
                    {
                        found.Add(other.Path);
                    }
                }

                bool open = RefsIn(JsonNode.Parse(ed.Scene.Text)).Contains(asset.Id);
                return new ToolOutput(new JsonObject { ["asset"] = asset.Path, ["referencedBy"] = found, ["openScene"] = open });
            });
        t.Add("asset.validate", "Check Koto text files against their JSON Schemas, that every reference resolves, and that prefabs and scenes load.",
            S.Obj([], ("asset", S.Str("One asset by path or GUID (default: every asset and the project file)"))), ToolKind.Query, a =>
            {
                List<string> paths = a.OptStr("asset") is string one
                    ? [ed.Assets.Resolve(one).Path]
                    : [ed.Project.FileRelative, .. ed.Assets.All.Where(static x => x.Kind != AssetKind.Imported).Select(static x => x.Path)];
                var problems = new JsonArray();
                foreach (string p in paths)
                {
                    foreach (string e in Validate(ed, p))
                    {
                        problems.Add(new JsonObject { ["path"] = p, ["problem"] = e });
                    }
                }

                return new ToolOutput(new JsonObject { ["checked"] = paths.Count, ["ok"] = problems.Count == 0, ["problems"] = problems });
            });
    }

    private static JsonNode? Move(EditContext c, AssetEntry asset, string to)
    {
        if (Path.GetExtension(to) != Path.GetExtension(asset.Path))
        {
            throw new ArgumentException($"'{to}' changes the extension of {asset.Path}");
        }

        if (c.ReadFile(to) is not null)
        {
            throw new InvalidOperationException($"{to} already exists");
        }

        string full = c.Editor.Project.Inside(asset.Path);
        c.WriteBytes(to, File.ReadAllBytes(full));
        c.DeleteFile(asset.Path);
        if (asset.Kind == AssetKind.Imported)
        {
            c.WriteFile(AssetDatabase.MetaOf(to), c.ReadFile(AssetDatabase.MetaOf(asset.Path))!);
            c.DeleteFile(AssetDatabase.MetaOf(asset.Path));
        }

        int hints = 0;
        foreach (AssetEntry other in c.Editor.Assets.All.Where(x => x.Kind != AssetKind.Imported && x.Path != asset.Path))
        {
            JsonNode doc = JsonNode.Parse(c.ReadFile(other.Path)!)!;
            int n = Rehint(doc, asset.Id, to);
            if (n > 0)
            {
                c.WriteFile(other.Path, other.Kind switch
                {
                    AssetKind.Scene => KotoFiles.Write(KotoFiles.ReadScene(doc.ToJsonString())),
                    AssetKind.Prefab => KotoFiles.Write(KotoFiles.ReadPrefab(doc.ToJsonString())),
                    _ => Project.Text(doc),
                });
                hints += n;
            }
        }

        foreach (PrefabInstanceDef i in c.Doc.PrefabInstances.Where(i => i.Prefab.Guid == asset.Id))
        {
            i.Prefab = i.Prefab with { Path = to };
            hints++;
        }

        if (c.Scene.Path == asset.Path)
        {
            c.Scene.Path = to;
        }

        if (c.Editor.SelectedAsset == asset.Path)
        {
            c.Editor.SelectedAsset = to;
        }

        return new JsonObject { ["path"] = to, ["id"] = G(asset.Id), ["hintsUpdated"] = hints };
    }

    /// <summary>Update the path hint of every reference to an asset in a JSON tree; returns how many changed.</summary>
    private static int Rehint(JsonNode? n, Guid id, string path)
    {
        int count = 0;
        switch (n)
        {
            case JsonObject o:
                if (o["guid"] is JsonValue g && g.TryGetValue(out string? gs) && Guid.TryParse(gs, out Guid gid) && gid == id && o.ContainsKey("path"))
                {
                    o["path"] = path;
                    count++;
                }

                foreach ((string _, JsonNode? v) in o.ToList())
                {
                    count += Rehint(v, id, path);
                }

                break;
            case JsonArray arr:
                foreach (JsonNode? v in arr)
                {
                    count += Rehint(v, id, path);
                }

                break;
        }

        return count;
    }

    /// <summary>Every asset GUID a JSON tree refers to (objects with a <c>guid</c> field).</summary>
    private static HashSet<Guid> RefsIn(JsonNode? n)
    {
        var found = new HashSet<Guid>();
        void Walk(JsonNode? x)
        {
            switch (x)
            {
                case JsonObject o:
                    if (o["guid"] is JsonValue g && g.TryGetValue(out string? s) && Guid.TryParse(s, out Guid id))
                    {
                        found.Add(id);
                    }

                    foreach ((string _, JsonNode? v) in o)
                    {
                        Walk(v);
                    }

                    break;
                case JsonArray a:
                    foreach (JsonNode? v in a)
                    {
                        Walk(v);
                    }

                    break;
            }
        }

        Walk(n);
        return found;
    }

    private static readonly Lock SchemaGate = new();
    private static (string Dir, Dictionary<string, JsonSchema> Schemas)? schemaCache;

    private static Dictionary<string, JsonSchema>? Schemas(EditorSession ed)
    {
        lock (SchemaGate)
        {
            string? dir = null;
            for (DirectoryInfo? d = new(ed.Project.Root); d is not null && dir is null; d = d.Parent)
            {
                string s = Path.Combine(d.FullName, "engine", "schemas");
                dir = File.Exists(Path.Combine(s, "common.schema.json")) ? s : null;
            }

            if (dir is null)
            {
                return null;
            }

            if (schemaCache is { } hit && hit.Dir == dir)
            {
                return hit.Schemas;
            }

            var options = new BuildOptions { SchemaRegistry = new SchemaRegistry() };
            JsonSchema.FromFile(Path.Combine(dir, "common.schema.json"), options);
            var all = SchemaFiles.Values.Distinct().ToDictionary(n => n, n => JsonSchema.FromFile(Path.Combine(dir, n + ".schema.json"), options));
            schemaCache = (dir, all);
            return all;
        }
    }

    private static IEnumerable<string> Validate(EditorSession ed, string path)
    {
        string text;
        JsonNode? doc;
        try
        {
            text = File.ReadAllText(ed.Project.Full(path));
            doc = JsonNode.Parse(text);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return [e.Message];
        }

        var problems = new List<string>();
        if (SchemaFiles.TryGetValue(Path.GetExtension(path), out string? kind) && Schemas(ed) is { } schemas)
        {
            using JsonDocument jd = JsonDocument.Parse(text);
            EvaluationResults r = schemas[kind].Evaluate(jd.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
            if (!r.IsValid)
            {
                problems.AddRange((r.Details ?? []).Where(static d => d.Errors is { Count: > 0 }).SelectMany(static d => d.Errors!.Select(e => $"{d.InstanceLocation}: {e.Value}")));
            }
        }

        foreach (Guid id in RefsIn(doc))
        {
            if (ed.Assets.Find(id) is null)
            {
                problems.Add($"refers to {KotoFiles.Text(id)}, which is not in the project");
            }
        }

        if (problems.Count == 0)
        {
            try
            {
                if (path.EndsWith(".kprefab", StringComparison.Ordinal))
                {
                    SceneLoader.Flatten(KotoFiles.ReadPrefab(text), ed.Assets.Prefab);
                }
                else if (path.EndsWith(".kscene", StringComparison.Ordinal))
                {
                    SceneLoader.Load(KotoFiles.ReadScene(text), ed.Assets.Prefab, new Koto.Core.Ecs.World());
                }
            }
            catch (Exception e) when (e is FormatException or FileNotFoundException or KeyNotFoundException)
            {
                problems.Add($"does not load: {e.Message}");
            }
        }

        return problems;
    }
}
