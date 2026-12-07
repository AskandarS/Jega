using System.Globalization;
using System.Text.Json;
using Jega.Core.Resources;
using static Jega.Core.Texts;

namespace Jega.Core;

/// <summary>The site plan's surroundings as the model keeps them (StoredBytes.SurroundingsName): a site's address point,
/// reach, layers, roofs and when it was fetched, so the plan can be drawn again without the network.</summary>
public static class SurroundingsJson
{
    private const int Version = 1;

    /// <summary>$site's surroundings; a layer it hasn't is written empty, the lots, buildings and roads too.</summary>
    public static string Write(SiteContext site) => JsonSerializer.Serialize(new
    {
        version = Version,
        x = site.X,
        y = site.Y,
        margin = site.Reach,
        lots = (site.Lots ?? []).Select(Dto),
        buildings = (site.Buildings ?? []).Select(Dto),
        roads = (site.Roads ?? []).Select(Dto),
        water = (site.Water ?? []).Select(Dto),
        fetchedUtc = site.FetchedUtc?.ToString("o", CultureInfo.InvariantCulture),
        roofs = (site.Roofs ?? []).Select(r => new { x = Math.Round(r.X, 3), y = Math.Round(r.Y, 3), ridge = Math.Round(r.Ridge, 3), eave = r.Eave is { } e ? Math.Round(e, 3) : (double?)null }),
        manholes = (site.Manholes ?? []).Select(Dto),
        gullies = (site.Gullies ?? []).Select(Dto),
        addresses = (site.Addresses ?? []).Select(a => new
        {
            number = a.Number, street = a.Street, x = Math.Round(a.X, 3), y = Math.Round(a.Y, 3), building = a.BuildingId,
            line = a.StreetLine.Select(l => l.Select(p => new[] { Math.Round(p.X, 3), Math.Round(p.Y, 3) })),
        }),
        trees = (site.Trees ?? []).Select(Dto),
        treeGroups = (site.TreeGroups ?? []).Select(Dto),
        hedges = (site.Hedges ?? []).Select(Dto),
        writtenBy = Build.Version,
    });

    /// <summary>The site Write kept, its Lot the lot the address point lies on. A layer the file hasn't (kept before
    /// it was) is null. Throws StoredDataException if it isn't one (from another build, or damaged).</summary>
    public static SiteContext Read(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.GetProperty("version").GetInt32() != Version)
            {
                throw new StoredDataException(Strings.Surroundings_OtherVersion);
            }
            List<Feature> Features(string name) => root.GetProperty(name).EnumerateArray().Select(f => new Feature(
                f.GetProperty("rings").EnumerateArray().Select(r => r.EnumerateArray().Select(p => new PointM(p[0].GetDouble(), p[1].GetDouble())).ToList()).ToList(),
                f.GetProperty("props").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString() ?? ""))).ToList();
            // When it was fetched: added within version 1, so missing (kept before) is none.
            DateTime? fetched = root.TryGetProperty("fetchedUtc", out var f) && f.ValueKind == JsonValueKind.String
                && DateTime.TryParse(f.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var at) ? at : null;
            // The roofs: added within version 1 too, so missing (kept before) is none.
            var roofs = root.TryGetProperty("roofs", out var r) ? r.EnumerateArray().Select(o => new RoofLevels(
                o.GetProperty("x").GetDouble(), o.GetProperty("y").GetDouble(), o.GetProperty("ridge").GetDouble(),
                o.GetProperty("eave") is { ValueKind: JsonValueKind.Number } e ? e.GetDouble() : null)).ToList() : null;
            // Optional layers: missing (kept before they were, or not fetched) is none.
            List<Feature>? Kept(string name) => root.TryGetProperty(name, out _) ? Features(name) : null;
            var addresses = root.TryGetProperty("addresses", out var ad) ? ad.EnumerateArray().Select(a => new HouseNumber(
                a.GetProperty("number").GetString() ?? "", a.GetProperty("street").GetString() ?? "",
                a.GetProperty("x").GetDouble(), a.GetProperty("y").GetDouble(),
                a.TryGetProperty("building", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null,
                a.GetProperty("line").EnumerateArray().Select(l => l.EnumerateArray().Select(p => new PointM(p[0].GetDouble(), p[1].GetDouble())).ToList()).ToList())).ToList() : null;
            var (x, y, margin, lots) = (root.GetProperty("x").GetDouble(), root.GetProperty("y").GetDouble(), root.GetProperty("margin").GetDouble(),
                Features("lots"));
            return new SiteContext(x, y, WfsClient.At(lots, x, y)?.Rings[0], fetched)
            {
                Reach = margin, Lots = lots, Buildings = Features("buildings"), Roads = Features("roads"),
                Water = Kept("water"), Roofs = roofs, Manholes = Kept("manholes"), Gullies = Kept("gullies"), Addresses = addresses,
                Trees = Kept("trees"), TreeGroups = Kept("treeGroups"), Hedges = Kept("hedges"),
            };
        }
        // IndexOutOfRange: a point of one number.
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException)
        {
            throw new StoredDataException(Fill(Strings.Surroundings_Unreadable, e.Message));
        }
    }

    private static object Dto(Feature f) => new
    {
        rings = f.Rings.Select(r => r.Select(p => new[] { Math.Round(p.X, 3), Math.Round(p.Y, 3) })),
        props = f.Props,
    };
}
