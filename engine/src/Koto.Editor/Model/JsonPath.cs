using System.Globalization;
using System.Text.Json.Nodes;

namespace Koto.Editor.Model;

/// <summary>Dot-separated paths into JSON (array items by number), as overrides and tools use them: <c>position.1</c>.</summary>
public static class JsonPath
{
    /// <summary>The value at a path, or null when any step is missing.</summary>
    /// <param name="root">Where to start.</param>
    /// <param name="path">The path; empty means the root.</param>
    public static JsonNode? Get(JsonNode? root, string path)
    {
        if (path.Length == 0)
        {
            return root;
        }

        JsonNode? node = root;
        foreach (string key in path.Split('.'))
        {
            node = node switch
            {
                JsonObject o => o[key],
                JsonArray a when Index(key) is int i && i < a.Count => a[i],
                _ => null,
            };
            if (node is null)
            {
                return null;
            }
        }

        return node;
    }

    /// <summary>Set the value at a path, making objects along the way.</summary>
    /// <param name="root">Where to start.</param>
    /// <param name="path">The path, not empty.</param>
    /// <param name="value">The value (cloned).</param>
    public static void Set(JsonObject root, string path, JsonNode? value)
    {
        string[] parts = Split(path);
        JsonNode node = root;
        for (int i = 0; i < parts.Length; i++)
        {
            bool last = i == parts.Length - 1;
            string key = parts[i];
            switch (node)
            {
                case JsonArray a when Index(key) is int at:
                    if (at >= a.Count)
                    {
                        throw new ArgumentException($"path {path}: index {at} is past the end ({a.Count} items)");
                    }

                    if (last)
                    {
                        a[at] = value?.DeepClone();
                    }
                    else
                    {
                        node = a[at] ?? throw new ArgumentException($"path {path}: {key} is null");
                    }

                    break;
                case JsonObject o:
                    if (last)
                    {
                        o[key] = value?.DeepClone();
                    }
                    else
                    {
                        node = o[key] ??= new JsonObject();
                    }

                    break;
                default:
                    throw new ArgumentException($"path {path}: '{key}' is not inside an object or array");
            }
        }
    }

    /// <summary>Remove the value at a path. Returns false when it was not there.</summary>
    /// <param name="root">Where to start.</param>
    /// <param name="path">The path, not empty.</param>
    public static bool Remove(JsonObject root, string path)
    {
        string[] parts = Split(path);
        JsonNode? parent = Get(root, string.Join('.', parts[..^1]));
        return parent is JsonObject o && o.Remove(parts[^1]);
    }

    /// <summary>Whether <paramref name="path"/> is <paramref name="prefix"/> or lies under it.</summary>
    /// <param name="path">A path.</param>
    /// <param name="prefix">Another.</param>
    public static bool Under(string path, string prefix) =>
        path == prefix || path.StartsWith(prefix + ".", StringComparison.Ordinal);

    private static string[] Split(string path)
    {
        if (string.IsNullOrEmpty(path) || path.Split('.').Any(string.IsNullOrEmpty))
        {
            throw new ArgumentException($"'{path}' is not a field path (use names and numbers joined by dots, like position.1)");
        }

        return path.Split('.');
    }

    private static int? Index(string key) =>
        int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out int i) ? i : null;
}
