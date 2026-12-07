using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using Jega.Core;
using static Jega.Core.Tests.Fixtures;

namespace Jega.Core.Tests;

// A made-up lot with something on every SiteplanLayers layer, so tidying SiteplanDxf can't move a house number or a
// tree unseen. JEGA_UPDATE_GOLDEN=1 writes the drawings over Data/synthetic-siteplan-all*.dxf instead.
public class SiteplanAllLayersGoldenTests
{
    private static readonly CultureInfo Da = CultureInfo.GetCultureInfo("da-DK");

    private static Feature Building(List<PointM> ring, string id, string? number = null)
    {
        var props = new Dictionary<string, string> { ["id.lokalId"] = id };
        if (number is not null)
        {
            props[BbrBuildingNumbers.Key] = number;
        }
        return new([ring], props);
    }

    private static Feature Point(double x, double y, string? z = null) => new([[new(x, y)]], z is null ? [] : new() { ["z"] = z });

    // Lot 12a (100-120 × 200-230) with the address point 110, 215 on it, a neighbour east of it, the window 90-150 ×
    // 190-240 (1:200). The origin lies apart from the address point, so both NULPUNKT and ADRESSEPUNKT are drawn.
    private static string Draw(double turnDeg = 0)
    {
        var s = Site();
        return SiteplanDxf.Write(s, new(s.Terrain, (90, 190, 150, 240), new("Prøvevej 1, 9999 Prøveby", Da, 2.5,
            RoofLabels: new SiteplanDxf.RoofLabels(10, false, false), Origin: new PointM(104, 206), TurnDeg: turnDeg))).Dxf;
    }

    // The made-up site with something on every layer, reaching 30 m round the lot (SurroundingsJsonTests keeps it).
    internal static SiteContext Site()
    {
        var lots = new List<Feature> { Lot("12a", 600, Rect(100, 200, 120, 230)), Lot("12b", 600, Rect(120, 200, 140, 230)) };
        var (house, shed, neighbour) = (Rect(102, 203, 118, 213), Rect(103, 219, 113, 228), Rect(125, 205, 137, 215));
        var buildings = new List<Feature> { Building(house, "b1", "1"), Building(shed, "b2", "2"), Building(neighbour, "n1") };
        var roads = new List<Feature>
        {
            new([[new(90, 195), new(150, 195)]], new() { ["type"] = "Kørevej" }),
            new([[new(90, 233), new(150, 233)]], new() { ["type"] = "Sti, diverse" }),
        };
        // A plane tilting up to the north-east, 1 m cells round the window.
        var (w, h) = (70, 60);
        var z = new float[w * h];
        for (var j = 0; j < h; j++)
        {
            for (var i = 0; i < w; i++)
            {
                z[j * w + i] = (float)(3.0 + 0.04 * i - 0.025 * j);
            }
        }
        var dtm = new Dtm(85, 245, 1, 1, w, h, z);
        var water = new List<Feature> { new([Rect(142, 232, 148, 238)], []), new([[new(91, 222), new(96, 214), new(97, 204)]], []) };
        var roofs = new List<RoofLevels>
        {
            Roof(house, 14.37, 11.2), Roof(shed, 8.5, null), Roof(neighbour, 12.05, 9.4),
        };
        var street = new List<List<PointM>> { new() { new(90, 193.5), new(150, 193.5) } };
        var addresses = new List<HouseNumber>
        {
            new("1", "Prøvevej", 110, 215, "b1", street),
            new("12", "Prøvevej", 130.5, 210.25, "n1", street),
            new("14", "Prøvevej", 138, 226, null, street),
        };
        var manholes = new List<Feature> { Point(112.5, 196.5, "2.36"), Point(132, 225) };
        var gullies = new List<Feature> { Point(141, 196.5, "2.15") };
        var trees = new List<Feature> { Point(94, 236), Point(145, 220) };
        var treeGroups = new List<Feature> { new([Rect(92, 191, 97, 194)], []) };
        var hedges = new List<Feature> { new([[new(100, 236), new(140, 236)]], []) };
        // Noon UTC: the credit's date is the same from UTC−12 to UTC+11.
        var fetched = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        return new SiteContext(110, 215, lots[0].Rings[0], fetched)
        {
            Reach = 30, Lots = lots, Buildings = buildings, Roads = roads, Water = water, Manholes = manholes, Gullies = gullies,
            Addresses = addresses, Trees = trees, TreeGroups = treeGroups, Hedges = hedges, Terrain = dtm, Roofs = roofs,
        };
    }

    // At the building's middle as Geometry gives it: SiteplanDxf finds a roof's building by that middle.
    private static RoofLevels Roof(List<PointM> ring, double ridge, double? eave) =>
        Geometry.Centre(ring) is var (x, y) ? new(x, y, ridge, eave) : throw new InvalidOperationException();

    [Fact]
    public void Every_layer_drawn_on_a_made_up_lot()
    {
        var dxf = Draw();
        AssertEveryLayerOnThePlan(dxf);
        AssertGolden("synthetic-siteplan-all.dxf", dxf);
    }

    [Fact]
    public void Every_layer_drawn_on_a_made_up_lot_turned_30_degrees()
    {
        // Turned, every feature goes through the turn before it is drawn, the street's name line too.
        var dxf = Draw(30);
        AssertEveryLayerOnThePlan(dxf);
        AssertGolden("synthetic-siteplan-all-turned.dxf", dxf);
    }

    // The comparison itself: a \r from the code fails (it would break the DXF's pairs); a changed point is told by its
    // line and layer. Not with JEGA_UPDATE_GOLDEN=1, which would save the changed drawing.
    [Fact]
    public void A_difference_from_the_golden_file_is_told_by_its_line_and_layer()
    {
        if (Environment.GetEnvironmentVariable("JEGA_UPDATE_GOLDEN") == "1")
        {
            return;
        }
        var dxf = Draw();
        var crlf = Assert.Throws<Xunit.Sdk.FailException>(() => AssertGolden("synthetic-siteplan-all.dxf", dxf.Replace("\n", "\r\n")));
        Assert.Contains("\\r", crlf.Message);
        var lines = dxf.Split('\n');
        var at = Array.IndexOf(lines, "VERTEX");
        lines[at + 4] += "9";
        var fail = Assert.Throws<Xunit.Sdk.FailException>(() => AssertGolden("synthetic-siteplan-all.dxf", string.Join("\n", lines)));
        Assert.Contains($"at line {at + 5} (layer {lines[at + 2]})", fail.Message);
    }

    // Every SiteplanLayers layer has an entity inside the frame (a legend sample doesn't count: the legend's fixed rows
    // are drawn without anything on the plan), but the building numbers, whose key stands outside it and must have its
    // numbers. A layer added to SiteplanLayers fails here until the fixture draws on it.
    private static void AssertEveryLayerOnThePlan(string dxf)
    {
        var inv = CultureInfo.InvariantCulture;
        var points = Regex.Matches(dxf, "\n0\n(VERTEX|TEXT)\n8\n([^\n]+)\n10\n([-0-9.]+)\n20\n([-0-9.]+)\n")
            .Select(m => (Kind: m.Groups[1].Value, Layer: m.Groups[2].Value, X: double.Parse(m.Groups[3].Value, inv), Y: double.Parse(m.Groups[4].Value, inv)))
            .ToList();
        var frame = points.Where(p => p.Layer == SiteplanLayers.Frame && p.Kind == "VERTEX").Take(4).ToList();
        var (x1, x2, y1, y2) = (frame.Min(p => p.X), frame.Max(p => p.X), frame.Min(p => p.Y), frame.Max(p => p.Y));
        var layers = typeof(SiteplanLayers).GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral)
            .Select(f => (string)f.GetRawConstantValue()!).ToList();
        var missing = layers.Where(l => l == SiteplanLayers.BuildingNumbers
                ? !points.Any(p => p.Layer == l && p.Kind == "TEXT")
                : !points.Any(p => p.Layer == l && p.X >= x1 && p.X <= x2 && p.Y >= y1 && p.Y <= y2))
            .ToList();
        Assert.True(missing.Count == 0, $"Nothing drawn on the plan on {string.Join(", ", missing)}: the fixture in Draw must give these layers something.");
    }
}
