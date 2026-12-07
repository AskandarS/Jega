using System.Globalization;
using System.Text.Json;
using Jega.Core.Resources;
using static Jega.Core.FetchException;

namespace Jega.Core;

/// <summary>
/// A house number round the lot from Danmarks Adresseregister, UTM32 (m). $BuildingId: the GeoDanmark building's
/// `id.lokalId` (null: none registered); $StreetLine: the register's line for the street's name (empty: none).
/// </summary>
public sealed record HouseNumber(string Number, string Street, double X, double Y, string? BuildingId, List<List<PointM>> StreetLine);

// Danmarks Adresseregister on Datafordeleren's GraphQL: the house numbers round a lot, and the address field's
// fallback (a search by prefix, a chosen address's point).
internal sealed class DarAddresses(Datafordeler registers)
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // The current house numbers (status 3) whose text starts with $prefix, the first Sources.RegisterSearchMax, one page.
    public Task<List<JsonElement>> Search(string prefix, CancellationToken ct) => registers.DarPages("DAR_Husnummer",
        $"where: {{ adgangsadressebetegnelse: {{ startsWith: {JsonSerializer.Serialize(prefix)} }}, status: {{ eq: \"3\" }} }}, {Datafordeler.Now()}",
        Sources.DarSearchFields, Strings.Fetch_AddressSearch, ct, only: Sources.RegisterSearchMax);

    // A house number's text and its address point's position.
    public async Task<(string Text, double X, double Y)> Point(string id, CancellationToken ct)
    {
        var what = Strings.Fetch_AddressLookup;
        var numbers = await registers.DarPages("DAR_Husnummer", $"where: {{ id_lokalId: {{ eq: {JsonSerializer.Serialize(id)} }} }}, {Datafordeler.Now()}",
            Sources.DarHouseNumberFields, what, ct);
        var (text, pointId) = Guard(what, () => numbers is [var n, ..]
            ? (n.GetProperty("adgangsadressebetegnelse").GetString() ?? "", n.GetProperty("adgangspunkt").GetString() ?? "")
            : throw Unreadable(what, "no such house number"));
        var points = await registers.DarPages("DAR_Adressepunkt", $"where: {{ id_lokalId: {{ eq: {JsonSerializer.Serialize(pointId)} }} }}, {Datafordeler.Now()}",
            Sources.DarPointFields, what, ct);
        return Guard(what, () => points is [var p, ..] && WktLines(p.GetProperty("position").GetProperty("wkt").GetString() ?? "") is [[var (x, y), ..], ..]
            ? (text, x, y)
            : throw Unreadable(what, "no address point"));
    }

    // The current house numbers in the box (UTM32, m), with their streets: three queries, one time for all.
    public async Task<List<HouseNumber>> Fetch((double X1, double Y1, double X2, double Y2) box, CancellationToken ct)
    {
        var what = Strings.Fetch_Addresses;
        var at = Datafordeler.Now();
        // 1. The address points in the box; 2. the house numbers on those points; 3. the streets of those numbers, with
        // the name lines. Each page by page.
        var points = await registers.DarPages("DAR_Adressepunkt", $"where: {{ position: {{ within: {{ wkt: \"{Datafordeler.BoxWkt(box)}\", crs: 25832 }} }} }}, {at}",
            Sources.DarPointsInBoxFields, what, ct);
        var numbers = await Datafordeler.In(Ids(points, "id_lokalId", what), list => registers.DarPages("DAR_Husnummer",
            $"where: {{ adgangspunkt: {{ in: {list} }}, status: {{ eq: \"3\" }} }}, {at}", Sources.DarNumbersOnPointsFields, what, ct));
        var streets = await Datafordeler.In(Ids(numbers, "navngivenVej", what), list => registers.DarPages("DAR_NavngivenVej",
            $"where: {{ id_lokalId: {{ in: {list} }} }}, {at}", Sources.DarStreetFields, what, ct));
        return Guard(what, () => Parse(points, numbers, streets));
    }

    // The distinct, non-empty values of one string field of the nodes (an id list for an "in" filter). Not
    // PropertyRows.Distinct: DAR's ids are text, and a node that isn't an object makes the answer unreadable (Guard).
    internal static List<string> Ids(IEnumerable<JsonElement> nodes, string field, string what) => Guard(what, () =>
        nodes.Select(n => n.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null)
            .OfType<string>().Where(v => v.Length > 0).Distinct().ToList());

    // The three answers' nodes → house numbers. A number whose point isn't among the points is left out; one whose
    // street isn't among the streets gets no name.
    public static List<HouseNumber> Parse(IEnumerable<JsonElement> points, IEnumerable<JsonElement> numbers, IEnumerable<JsonElement> streets)
    {
        var at = points.Where(p => p.TryGetProperty("position", out var pos) && pos.ValueKind == JsonValueKind.Object)
            .Select(p => (Id: p.GetProperty("id_lokalId").GetString() ?? "", Lines: WktLines(p.GetProperty("position").GetProperty("wkt").GetString() ?? "")))
            .Where(p => p.Lines is [[_, ..], ..]).GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First().Lines[0][0]);
        var named = streets.Select(s => (Id: s.GetProperty("id_lokalId").GetString() ?? "", Name: s.GetProperty("vejnavn").GetString() ?? "",
                Line: s.TryGetProperty("vejnavnebeliggenhed_vejnavnelinje", out var l) && l.ValueKind == JsonValueKind.Object
                    ? WktLines(l.GetProperty("wkt").GetString() ?? "") : []))
            .GroupBy(s => s.Id).ToDictionary(g => g.Key, g => (g.First().Name, g.First().Line));
        var result = new List<HouseNumber>();
        foreach (var h in numbers)
        {
            if (!h.TryGetProperty("adgangspunkt", out var ap) || ap.GetString() is not { } pointId || !at.TryGetValue(pointId, out var point))
            {
                continue;
            }
            var (name, line) = h.TryGetProperty("navngivenVej", out var v) && v.GetString() is { } streetId && named.TryGetValue(streetId, out var s)
                ? s : ("", new List<List<PointM>>());
            var building = h.TryGetProperty("geoDanmarkBygning", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() : null;
            result.Add(new HouseNumber(h.GetProperty("husnummertekst").GetString() ?? "", name, point.X, point.Y,
                string.IsNullOrEmpty(building) ? null : building, line));
        }
        return result;
    }

    // Parse from three JSON arrays of nodes, as the tests give them.
    public static List<HouseNumber> Parse(string pointNodes, string numberNodes, string streetNodes)
    {
        using var p = JsonDocument.Parse(pointNodes);
        using var n = JsonDocument.Parse(numberNodes);
        using var s = JsonDocument.Parse(streetNodes);
        return Parse(p.RootElement.EnumerateArray().ToList(), n.RootElement.EnumerateArray().ToList(), s.RootElement.EnumerateArray().ToList());
    }

    // The point lists of a WKT POINT, LINESTRING or MULTILINESTRING (UTM32, m): each innermost parenthesis one list.
    public static List<List<PointM>> WktLines(string wkt) =>
        System.Text.RegularExpressions.Regex.Matches(wkt, @"\(([^()]+)\)").Select(m => m.Groups[1].Value.Split(',')
            .Select(p => p.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(c => c.Length >= 2).Select(c => new PointM(double.Parse(c[0], Inv), double.Parse(c[1], Inv))).ToList()).ToList();
}
