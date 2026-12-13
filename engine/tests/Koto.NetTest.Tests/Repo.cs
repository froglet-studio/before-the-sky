using System.Text.Json;
using Json.Schema;

namespace Koto.NetTest.Tests;

/// <summary>Paths in the repo and its schemas, for the bars.</summary>
internal static class Repo
{
    public static readonly string Root = FindRoot();

    public static string Game(string relative) => Path.Combine(Root, "game", relative);

    public static string Text(string relative) => File.ReadAllText(Game(relative));

    private static readonly Lazy<Dictionary<string, JsonSchema>> Schemas = new(() =>
    {
        var options = new BuildOptions { SchemaRegistry = new SchemaRegistry() };
        string dir = Path.Combine(Root, "engine", "schemas");
        JsonSchema.FromFile(Path.Combine(dir, "common.schema.json"), options);
        var map = new Dictionary<string, JsonSchema>();
        foreach (string n in new[] { "knettest", "kbot", "knetlog" })
        {
            map[n] = JsonSchema.FromFile(Path.Combine(dir, n + ".schema.json"), options);
        }

        return map;
    });

    /// <summary>Validate JSON text against one of the net test schemas; returns the errors, empty when valid.</summary>
    public static string Errors(string schema, string json)
    {
        using var doc = JsonDocument.Parse(json);
        EvaluationResults r = Schemas.Value[schema].Evaluate(doc.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });
        return r.IsValid ? "" : string.Join("\n", (r.Details ?? [])
            .Where(d => d.Errors is { Count: > 0 })
            .SelectMany(d => d.Errors!.Select(e => $"  {d.InstanceLocation}: {e.Value}")));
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
