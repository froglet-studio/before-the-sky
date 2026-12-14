using System.Text.Json;
using Json.Schema;

namespace Koto.Formats.Tests;

/// <summary>
/// Bars for Koto's text formats: every schema in engine/schemas loads, every file in game/ with a Koto extension
/// validates against its schema, and every file in invalid/ is rejected (so the schemas really check something).
/// </summary>
public class SchemaBars
{
    /// <summary>File extension to schema file name.</summary>
    private static readonly Dictionary<string, string> SchemaFor = new(StringComparer.OrdinalIgnoreCase)
    {
        [".kotoproj"] = "kotoproj.schema.json",
        [".kscene"] = "kscene.schema.json",
        [".kprefab"] = "kprefab.schema.json",
        [".kmat"] = "kmat.schema.json",
        [".kphys"] = "kphys.schema.json",
        [".gfield"] = "gfield.schema.json",
        [".kland"] = "kland.schema.json",
    };

    private static readonly string Root = FindRoot();
    private static readonly Lazy<Dictionary<string, JsonSchema>> Schemas = new(LoadSchemas);

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Koto.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("Koto.slnx not found above the test output folder.");
    }

    private static Dictionary<string, JsonSchema> LoadSchemas()
    {
        var options = new BuildOptions { SchemaRegistry = new SchemaRegistry() };
        var dir = Path.Combine(Root, "engine", "schemas");

        // common first: the others $ref it.
        JsonSchema.FromFile(Path.Combine(dir, "common.schema.json"), options);
        return SchemaFor.Values.ToDictionary(n => n, n => JsonSchema.FromFile(Path.Combine(dir, n), options));
    }

    private static EvaluationResults Validate(string path)
    {
        var schema = Schemas.Value[SchemaFor[Path.GetExtension(path)]];
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        return schema.Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
    }

    private static string Errors(EvaluationResults r) =>
        string.Join("\n", (r.Details ?? [])
            .Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Select(e => $"  {d.InstanceLocation}: {e.Value}")));

    private static string[] GameFileList() =>
        [.. Directory.EnumerateFiles(Path.Combine(Root, "game"), "*", SearchOption.AllDirectories)
            .Where(f => SchemaFor.ContainsKey(Path.GetExtension(f)))
            .Select(f => Path.GetRelativePath(Root, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)];

    public static TheoryData<string> GameFiles() => new(GameFileList());

    public static TheoryData<string> InvalidFiles()
    {
        var data = new TheoryData<string>();
        foreach (var f in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "invalid")).Order(StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(f));
        }

        return data;
    }

    [Fact]
    public void Every_schema_loads()
    {
        Assert.Equal(SchemaFor.Count, Schemas.Value.Count);
    }

    [Fact]
    public void Game_has_test_scenes_to_check()
    {
        var files = GameFileList();
        Assert.Contains("game/BeforeTheSky.kotoproj", files);
        Assert.Contains(files, f => f.EndsWith(".kscene", StringComparison.Ordinal));
        Assert.Contains(files, f => f.EndsWith(".kprefab", StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(GameFiles))]
    public void Game_file_validates(string file)
    {
        var r = Validate(Path.Combine(Root, file));
        Assert.True(r.IsValid, $"{file} breaks its schema:\n{Errors(r)}");
    }

    [Theory]
    [MemberData(nameof(InvalidFiles))]
    public void Invalid_file_is_rejected(string file)
    {
        var r = Validate(Path.Combine(AppContext.BaseDirectory, "invalid", file));
        Assert.False(r.IsValid, $"invalid/{file} should break its schema but passed.");
    }

    [Fact]
    public void Ids_in_game_files_are_unique()
    {
        var seen = new Dictionary<string, string>();
        foreach (var file in GameFileList())
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root, file)));
            if (doc.RootElement.TryGetProperty("id", out var id))
            {
                var key = id.GetString()!;
                Assert.False(seen.TryGetValue(key, out var other), $"{file} reuses the id of {other}");
                seen[key] = file;
            }
        }
    }
}
