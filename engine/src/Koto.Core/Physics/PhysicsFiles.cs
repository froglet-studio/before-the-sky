using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Koto.Core.Scenes;
using Koto.Math;
using Koto.Physics;

namespace Koto.Core.Physics;

/// <summary>
/// Reads the physics formats into Koto.Physics objects: <c>.kphys</c> (a material), <c>.gfield</c> (gravity and
/// wind) and <c>.kland</c> (land: size, layers and its edit log). Text in, objects out; the caller reads the file.
/// </summary>
public static class PhysicsFiles
{
    private static JsonObject Parse(string json, string format)
    {
        var o = JsonNode.Parse(json)?.AsObject() ?? throw new FormatException("Empty file.");
        string? f = (string?)o["format"];
        if (f != format)
        {
            throw new FormatException($"Expected format {format}, found {f ?? "none"}.");
        }

        return o;
    }

    private static double Num(JsonNode? n, double fallback) => n is null ? fallback : (double)n;

    private static Vec3d Vec(JsonNode? n, Vec3d fallback) =>
        n is JsonArray a ? new Vec3d((double)a[0]!, (double)a[1]!, (double)a[2]!) : fallback;

    /// <summary>A physics material from a <c>.kphys</c> file's text.</summary>
    /// <param name="json">The file's text.</param>
    public static PhysMaterial ReadMaterial(string json)
    {
        var o = Parse(json, "koto.physmat/0");
        var f = o["friction"] as JsonObject;
        var take = o["take"] as JsonObject;
        return new PhysMaterial(
            (double)o["density"]!,
            Num(o["stiffness"], 0),
            Num(o["yield"], 0),
            Num(o["break"], 0),
            Num(f?["static"], 0.6),
            Num(f?["dynamic"], 0.5),
            Num(o["restitution"], 0),
            Num(o["viscosity"], 0),
            Num(o["fieldResponse"], 0),
            Num(o["give"], 0),
            Num(take?["charge"], 1),
            Num(take?["mass"], 1),
            Num(take?["space"], 1),
            Num(take?["time"], 1),
            Num(o["hold"], 1),
            Num(o["stretch"], 0));
    }

    /// <summary>A gravity and wind field from a <c>.gfield</c> file's text.</summary>
    /// <param name="json">The file's text.</param>
    public static IField ReadField(string json)
    {
        var o = Parse(json, "koto.gfield/0");
        string kind = (string?)o["kind"] ?? "uniform";
        switch (kind)
        {
            case "uniform":
                return new UniformField(Vec(o["gravity"], new Vec3d(0, -9.81, 0)), Vec(o["wind"], Vec3d.Zero));
            case "latitude":
                {
                    var l = o["latitude"]!.AsObject();
                    return new LatitudeField(
                        (double)l["poleZ"]!,
                        (double)l["rimZ"]!,
                        (double)l["poleG"]!,
                        (double)l["rimG"]!,
                        Num(l["poleWind"], 0),
                        Num(l["rimWind"], 0));
                }

            case "grid":
                {
                    var g = o["grid"]!.AsObject();
                    var origin = g["origin"]!.AsArray();
                    int nx = (int)g["nx"]!, nz = (int)g["nz"]!;
                    var gravity = Cells(g["gravity"]!.AsArray(), nx * nz);
                    var wind = g["wind"] is JsonArray w ? Cells(w, nx * nz) : null;
                    return new GridField((double)origin[0]!, (double)origin[1]!, (double)g["cell"]!, nx, nz, gravity, wind)
                    {
                        Smooth = (bool?)g["smooth"] ?? false,
                    };
                }

            default:
                throw new FormatException($"Unknown field kind {kind}.");
        }
    }

    private static Vec3d[] Cells(JsonArray a, int n)
    {
        if (a.Count != n)
        {
            throw new FormatException($"A grid field needs {n} cells, found {a.Count}.");
        }

        return [.. a.Select(c => Vec(c, Vec3d.Zero))];
    }

    /// <summary>Land from a <c>.kland</c> file's text: built from its size and layers, then its edit log replayed.</summary>
    /// <param name="json">The file's text.</param>
    public static Land ReadLand(string json)
    {
        var o = Parse(json, "koto.land/0");
        var size = o["size"]!.AsArray();
        var origin = o["origin"]?.AsArray();
        var layers = (o["layers"]?.AsArray() ?? []).Select(l => ((double)l!["thickness"]!, (byte)(int)l["material"]!)).ToArray();
        var land = new Land(
            (int)size[0]!,
            (int)size[1]!,
            Num(o["cell"], 1),
            origin is null ? 0 : (double)origin[0]!,
            origin is null ? 0 : (double)origin[1]!,
            Num(o["bedrock"], -32),
            layers);
        foreach (var e in o["edits"]?.AsArray() ?? [])
        {
            land.Apply(new LandEdit(
                Enum.Parse<LandOp>((string)e!["op"]!, true),
                Enum.Parse<LandForm>((string?)e["form"] ?? "box", true),
                Vec(e["center"], Vec3d.Zero),
                Vec(e["halfExtents"], new Vec3d(1, 1, 1)),
                (byte)((int?)e["material"] ?? 0)));
        }

        return land;
    }

    /// <summary>
    /// Write land back as a <c>.kland</c> file: the header it was made with and every edit since, so a server can
    /// save a world and load it after a restart with every change in place.
    /// </summary>
    /// <param name="land">The land.</param>
    /// <param name="id">The file's GUID.</param>
    /// <param name="layers">The layers it was made with.</param>
    /// <param name="materials">Material index to its <c>.kphys</c> reference, or null.</param>
    public static string WriteLand(Land land, Guid id, (double Thickness, byte Material)[] layers, IReadOnlyList<AssetRef>? materials = null)
    {
        var o = new JsonObject
        {
            ["format"] = "koto.land/0",
            ["id"] = id.ToString("D", CultureInfo.InvariantCulture),
            ["size"] = new JsonArray(land.Nx, land.Nz),
            ["cell"] = land.Cell,
            ["origin"] = new JsonArray(land.OriginX, land.OriginZ),
            ["bedrock"] = land.Bedrock,
            ["layers"] = new JsonArray([.. layers.Select(l => (JsonNode)new JsonObject { ["thickness"] = l.Thickness, ["material"] = l.Material })]),
        };
        if (materials is { Count: > 0 })
        {
            o["materials"] = new JsonArray([.. materials.Select(m => (JsonNode)Ref(m))]);
        }

        o["edits"] = new JsonArray([.. land.Log.Select(e => (JsonNode)new JsonObject
        {
            ["op"] = e.Op.ToString().ToLowerInvariant(),
            ["form"] = e.Form.ToString().ToLowerInvariant(),
            ["center"] = new JsonArray(e.Center.X, e.Center.Y, e.Center.Z),
            ["halfExtents"] = new JsonArray(e.HalfExtents.X, e.HalfExtents.Y, e.HalfExtents.Z),
            ["material"] = e.Material,
        })]);
        return o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }) + "\n";
    }

    private static JsonObject Ref(AssetRef r)
    {
        var o = new JsonObject { ["guid"] = r.Guid.ToString("D", CultureInfo.InvariantCulture) };
        if (r.Path is not null)
        {
            o["path"] = r.Path;
        }

        return o;
    }
}
