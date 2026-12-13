using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Koto.Editor.Tools;

/// <summary>
/// A tool call's arguments, read by name with clear errors. Names its schema does not list are refused, so a typo in
/// a tool call fails loudly instead of being ignored.
/// </summary>
public sealed class Args
{
    private readonly string tool;

    /// <summary>Wrap a call's arguments.</summary>
    /// <param name="tool">The tool's name, for messages.</param>
    /// <param name="json">The arguments object.</param>
    /// <param name="schema">The tool's schema, whose properties are the allowed names.</param>
    public Args(string tool, JsonElement json, JsonObject schema)
    {
        this.tool = tool;
        Json = json;
        if (json.ValueKind != JsonValueKind.Object)
        {
            throw new ToolException($"{tool}: arguments must be a JSON object");
        }

        var known = schema["properties"] as JsonObject;
        foreach (JsonProperty p in json.EnumerateObject())
        {
            if (known is null || !known.ContainsKey(p.Name))
            {
                throw new ToolException($"{tool}: unknown argument '{p.Name}' (known: {string.Join(", ", known?.Select(k => k.Key) ?? [])})");
            }
        }

        if (schema["required"] is JsonArray req)
        {
            foreach (JsonNode? r in req)
            {
                if (!json.TryGetProperty((string)r!, out _))
                {
                    throw new ToolException($"{tool}: '{(string)r!}' is required");
                }
            }
        }
    }

    /// <summary>The raw arguments.</summary>
    public JsonElement Json { get; }

    /// <summary>Whether an argument is present (and not null).</summary>
    /// <param name="name">Its name.</param>
    public bool Has(string name) => Json.TryGetProperty(name, out JsonElement v) && v.ValueKind != JsonValueKind.Null;

    /// <summary>A string argument.</summary>
    /// <param name="name">Its name.</param>
    public string Str(string name) => OptStr(name) ?? throw new ToolException($"{tool}: '{name}' is required");

    /// <summary>A string argument, or null.</summary>
    /// <param name="name">Its name.</param>
    public string? OptStr(string name) => Get(name) is JsonElement v
        ? v.ValueKind == JsonValueKind.String ? v.GetString() : throw Bad(name, "a string")
        : null;

    /// <summary>A GUID argument.</summary>
    /// <param name="name">Its name.</param>
    public Guid Id(string name) => OptId(name) ?? throw new ToolException($"{tool}: '{name}' is required");

    /// <summary>A GUID argument, or null.</summary>
    /// <param name="name">Its name.</param>
    public Guid? OptId(string name) => OptStr(name) is string s
        ? Guid.TryParse(s, out Guid g) ? g : throw Bad(name, "a GUID like 8ba06bee-0686-4e72-a019-6a831ec1d3b6")
        : null;

    /// <summary>A number argument, or a fallback.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="fallback">Used when absent.</param>
    public double Num(string name, double fallback) => Get(name) is JsonElement v
        ? v.ValueKind == JsonValueKind.Number ? v.GetDouble() : throw Bad(name, "a number")
        : fallback;

    /// <summary>A whole-number argument, or a fallback.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="fallback">Used when absent.</param>
    public int Int(string name, int fallback) => Get(name) is JsonElement v
        ? v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i) ? i : throw Bad(name, "a whole number")
        : fallback;

    /// <summary>A true/false argument, or a fallback.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="fallback">Used when absent.</param>
    public bool Bool(string name, bool fallback) => Get(name) is JsonElement v
        ? v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : throw Bad(name, "true or false")
        : fallback;

    /// <summary>A [x, y, z] argument, or null.</summary>
    /// <param name="name">Its name.</param>
    public Vector3? Vec3(string name)
    {
        if (Get(name) is not JsonElement v)
        {
            return null;
        }

        if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() != 3 || v.EnumerateArray().Any(static x => x.ValueKind != JsonValueKind.Number))
        {
            throw Bad(name, "[x, y, z]");
        }

        return new Vector3(v[0].GetSingle(), v[1].GetSingle(), v[2].GetSingle());
    }

    /// <summary>Any JSON argument, as a node (null when absent or JSON null).</summary>
    /// <param name="name">Its name.</param>
    public JsonNode? Node(string name) => Get(name) is JsonElement v ? JsonNode.Parse(v.GetRawText()) : null;

    /// <summary>An object argument, or null.</summary>
    /// <param name="name">Its name.</param>
    public JsonObject? Obj(string name) => Get(name) is JsonElement v
        ? v.ValueKind == JsonValueKind.Object ? JsonNode.Parse(v.GetRawText())!.AsObject() : throw Bad(name, "an object")
        : null;

    private JsonElement? Get(string name) => Json.TryGetProperty(name, out JsonElement v) && v.ValueKind != JsonValueKind.Null ? v : null;

    private ToolException Bad(string name, string want) =>
        new($"{tool}: '{name}' must be {want}, got {Json.GetProperty(name).GetRawText().ToString(CultureInfo.InvariantCulture)}");
}

/// <summary>Tiny builders for tool argument schemas.</summary>
public static class S
{
    /// <summary>An object schema.</summary>
    /// <param name="required">Required property names.</param>
    /// <param name="props">Properties: name and schema.</param>
    public static JsonObject Obj(string[] required, params (string Name, JsonObject Schema)[] props)
    {
        var p = new JsonObject();
        foreach ((string n, JsonObject s) in props)
        {
            p[n] = s;
        }

        var o = new JsonObject { ["type"] = "object", ["properties"] = p, ["additionalProperties"] = false };
        if (required.Length > 0)
        {
            o["required"] = new JsonArray([.. required.Select(static r => (JsonNode)r)]);
        }

        return o;
    }

    /// <summary>No arguments.</summary>
    public static JsonObject None => Obj([]);

    /// <summary>A string.</summary>
    /// <param name="d">What it is.</param>
    public static JsonObject Str(string d) => new() { ["type"] = "string", ["description"] = d };

    /// <summary>A GUID string.</summary>
    /// <param name="d">What it is.</param>
    public static JsonObject Id(string d) => new() { ["type"] = "string", ["format"] = "uuid", ["description"] = d };

    /// <summary>A number.</summary>
    /// <param name="d">What it is.</param>
    public static JsonObject Num(string d) => new() { ["type"] = "number", ["description"] = d };

    /// <summary>A whole number.</summary>
    /// <param name="d">What it is.</param>
    public static JsonObject Int(string d) => new() { ["type"] = "integer", ["description"] = d };

    /// <summary>A boolean.</summary>
    /// <param name="d">What it is.</param>
    public static JsonObject Bool(string d) => new() { ["type"] = "boolean", ["description"] = d };

    /// <summary>[x, y, z].</summary>
    /// <param name="d">What it is.</param>
    public static JsonObject Vec3(string d) => new()
    {
        ["type"] = "array",
        ["items"] = new JsonObject { ["type"] = "number" },
        ["minItems"] = 3,
        ["maxItems"] = 3,
        ["description"] = d,
    };

    /// <summary>An object.</summary>
    /// <param name="d">What it is.</param>
    public static JsonObject AnyObj(string d) => new() { ["type"] = "object", ["description"] = d };

    /// <summary>Any JSON value.</summary>
    /// <param name="d">What it is.</param>
    public static JsonObject Any(string d) => new() { ["description"] = d };
}
