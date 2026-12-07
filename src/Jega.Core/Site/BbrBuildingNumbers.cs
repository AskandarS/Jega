using System.Globalization;
using System.Text.Json;
using static Jega.Core.FetchException;

namespace Jega.Core;

/// <summary>BBR's building numbers (byg007) on GeoDanmark's buildings, so the plan numbers them as Grunden does.</summary>
public static class BbrBuildingNumbers
{
    /// <summary>The key on a building's Props that holds its BBR number (byg007), put there by Fetch.</summary>
    public const string Key = "jega.bygningsnummer";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// $buildings with the BBR number on those on the lot, looked up in BBR_Bygning by GeoDanmark's BBRUUID (the BBR
    /// building's id); one without either gets none. A FetchException when BBR can't be had.
    /// </summary>
    public static async Task<List<Feature>> Fetch(GraphQuery graph, List<Feature> buildings, List<List<PointM>> lotRings, CancellationToken ct = default)
    {
        var own = buildings.Where(b => b.Rings.Count > 0 && b.BbrUuid is not null && Geometry.OnLot(b.Rings[0], lotRings)).ToHashSet();
        if (own.Count == 0)
        {
            return buildings;
        }
        var at = Datafordeler.Now();
        var what = Datafordeler.What("BBR_Bygning");
        // In BBR's small letters: GeoDanmark often writes the id in capitals, and BBR's "in" tells them apart, so a
        // capital id finds nothing. One page a part: a part is at most Sources.InListMax ids, each one building.
        var found = await Datafordeler.In(own.Select(b => b.BbrUuid!.ToLowerInvariant()).Distinct(), async list =>
        {
            var data = await graph(Sources.Bbr, $"{{ BBR_Bygning(first: {Sources.InListMax}, {at}, " +
                $"where: {{ id_lokalId: {{ in: {list} }} }}) {{ nodes {{ {Sources.BbrBuildingNumberFields} }} }} }}", what, ct);
            return Guard(what, () =>
            {
                var part = new List<(string Id, string Number)>();
                foreach (var n in data.GetProperty("BBR_Bygning").GetProperty("nodes").EnumerateArray())
                {
                    if (n.GetProperty("id_lokalId").GetString() is { Length: > 0 } id
                        && n.GetProperty("byg007Bygningsnummer") is { ValueKind: JsonValueKind.Number } number)
                    {
                        part.Add((id, number.GetInt32().ToString(Inv)));
                    }
                }
                return part;
            });
        });
        var numbers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, number) in found)
        {
            numbers[id] = number;
        }
        return buildings.Select(b => own.Contains(b) && numbers.TryGetValue(b.BbrUuid!, out var nr)
            ? b with { Props = new Dictionary<string, string>(b.Props) { [Key] = nr } }
            : b).ToList();
    }
}
