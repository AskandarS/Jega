using System.Globalization;
using System.Text.RegularExpressions;
using Jega.Core;
using static Jega.Core.Tests.Fixtures;

namespace Jega.Core.Tests;

// The miniature by the scale bar with the own buildings' BBR numbers, on made-up lots (no network).
public class SiteplanNumberKeyTests
{
    private static readonly CultureInfo Da = CultureInfo.GetCultureInfo("da-DK");
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static Feature Lot(double x2, double y2) => Fixtures.Lot("1a", x2 * y2, Rect(0, 0, x2, y2));

    private static Feature Building(List<PointM> ring, string number) => new([ring], new() { [BbrBuildingNumbers.Key] = number });

    // The lot (0, 0) to ($x2, $y2) with the address point at ($px, $py) on it, drawn with $margin m round it.
    private static string Draw(double x2, double y2, List<Feature> buildings, double px, double py, double margin) =>
        SiteplanDxf.Write(new SiteContext(px, py, null, null) { Lots = [Lot(x2, y2)], Buildings = buildings, Roads = [] },
            new(null, (-margin, -margin, x2 + margin, y2 + margin), new("Prøvevej 1", Da))).Dxf;

    private static List<string> KeyNumbers(string dxf) =>
        [.. Regex.Matches(dxf, "0\nTEXT\n8\nBYGNINGSNR\n10\n[-0-9.]+\n20\n[-0-9.]+\n30\n0.0\n40\n[0-9.]+\n1\n([0-9]+)\n").Select(m => m.Groups[1].Value).Order()];

    [Fact]
    public void A_farm_s_buildings_on_a_large_lot_are_shown_close_up()
    {
        // Seven buildings within 80 m on a 1000 × 600 m lot: the whole lot in 60 mm makes them a millimetre; the
        // miniature shows them, not the fields, and every number fits.
        var buildings = new List<Feature>
        {
            Building(Rect(400, 300, 420, 310), "1"), Building(Rect(430, 300, 460, 315), "2"), Building(Rect(400, 260, 440, 280), "3"),
            Building(Rect(465, 260, 477, 268), "4"), Building(Rect(450, 285, 475, 297), "5"), Building(Rect(400, 320, 415, 330), "6"),
            Building(Rect(430, 322, 440, 328), "7"),
        };
        var dxf = Draw(1000, 600, buildings, 300, 300, 20);
        Assert.Equal(["1", "2", "3", "4", "5", "6", "7"], KeyNumbers(dxf));
        Assert.DoesNotContain("for sm\\U+00E5 til nummeret", dxf);
        Assert.Contains("\n1\nBYGNINGSNUMRE (BBR)\n", dxf);
    }

    [Fact]
    public void A_housing_estate_s_300_buildings_get_the_note_alone()
    {
        // 300 numbered houses of 8 × 8 m: not half of their numbers have room even at 0.8 mm, so no miniature; the note
        // says how many and where.
        var buildings = new List<Feature>();
        for (var i = 0; i < 20; i++)
        {
            for (var j = 0; j < 15; j++)
            {
                buildings.Add(Building(Rect(10 + 18 * i, 10 + 18 * j, 18 + 18 * i, 18 + 18 * j), $"{i * 15 + j + 1}"));
            }
        }
        var dxf = Draw(400, 300, buildings, 5, 5, 10);
        Assert.DoesNotContain("\n8\nBYGNINGSNR\n", dxf);
        Assert.DoesNotContain("BYGNINGSNUMRE (BBR)", dxf);
        Assert.Contains("300 bygninger med BBR-nummer; se BBR.", dxf);
        Assert.DoesNotContain("vist i miniaturen", dxf);
    }

    [Fact]
    public void A_terrace_estate_s_120_houses_get_a_miniature()
    {
        // 120 terraced houses of 8 × 12 m in ten rows: how many there are doesn't decide, only whether half the numbers
        // have room; here all of them have.
        var buildings = new List<Feature>();
        for (var row = 0; row < 10; row++)
        {
            for (var i = 0; i < 12; i++)
            {
                buildings.Add(Building(Rect(5 + 8 * i, 5 + 18 * row, 13 + 8 * i, 17 + 18 * row), $"{row * 12 + i + 1}"));
            }
        }
        var dxf = Draw(106, 190, buildings, 2, 2, 10);
        Assert.Contains("\n1\nBYGNINGSNUMRE (BBR)\n", dxf);
        Assert.Equal(120, KeyNumbers(dxf).Count);
        Assert.DoesNotContain("120 bygninger med BBR-nummer; se BBR.", dxf);
    }

    [Fact]
    public void Houses_6_m_wide_get_their_numbers_at_0_8_mm()
    {
        // 144 terraced houses of 6 × 12 m in twelve rows: at 1:1000 their numbers have room at 0.8 mm, not at 1.0 mm.
        var buildings = new List<Feature>();
        for (var row = 0; row < 12; row++)
        {
            for (var i = 0; i < 12; i++)
            {
                buildings.Add(Building(Rect(5 + 6 * i, 5 + 18 * row, 11 + 6 * i, 17 + 18 * row), $"{row * 12 + i + 1}"));
            }
        }
        var dxf = Draw(82, 226, buildings, 2, 2, 10);
        Assert.Contains("\n1\nBYGNINGSNUMRE (BBR)\n", dxf);
        var heights = Regex.Matches(dxf, "0\nTEXT\n8\nBYGNINGSNR\n10\n[-0-9.]+\n20\n[-0-9.]+\n30\n0.0\n40\n([0-9.]+)\n1\n[0-9]+\n")
            .Select(m => double.Parse(m.Groups[1].Value, Inv)).ToList();
        Assert.Equal(144, heights.Count);
        Assert.Contains("LESTOK 1:1000 ", dxf);
        Assert.All(heights, h => Assert.Equal(0.8, h / 1000, 6));
    }

    [Fact]
    public void A_hundred_numbers_with_no_room_for_half_get_the_note_alone()
    {
        // 100 sheds of 1 × 1 m, 50 m apart: many numbers, and still none has room, so no miniature.
        var buildings = new List<Feature>();
        for (var i = 0; i < 10; i++)
        {
            for (var j = 0; j < 10; j++)
            {
                buildings.Add(Building(Rect(20 + 50 * i, 20 + 50 * j, 21 + 50 * i, 21 + 50 * j), $"{i * 10 + j + 1}"));
            }
        }
        var dxf = Draw(500, 500, buildings, 5, 5, 10);
        Assert.DoesNotContain("\n8\nBYGNINGSNR\n", dxf);
        Assert.Contains("100 bygninger med BBR-nummer; se BBR.", dxf);
    }

    [Fact]
    public void Buildings_too_small_for_half_their_numbers_get_the_note_alone()
    {
        // 25 sheds of 1 × 1 m, 100 m apart: even close up, none has room for its number.
        var buildings = new List<Feature>();
        for (var i = 0; i < 5; i++)
        {
            for (var j = 0; j < 5; j++)
            {
                buildings.Add(Building(Rect(50 + 100 * i, 50 + 100 * j, 51 + 100 * i, 51 + 100 * j), $"{i * 5 + j + 1}"));
            }
        }
        var dxf = Draw(500, 500, buildings, 25, 25, 10);
        Assert.DoesNotContain("\n8\nBYGNINGSNR\n", dxf);
        Assert.Contains("25 bygninger med BBR-nummer; se BBR.", dxf);
    }

    [Fact]
    public void On_a_wide_lot_the_miniature_stays_inside_its_box()
    {
        // 200 × 20 m with a narrow building at each end: too low for its number at 60 mm wide, so the miniature grows,
        // but never past 64 mm (its box is 70 mm, 3 mm inside it on each side).
        var buildings = new List<Feature> { Building(Rect(1, 8, 9, 11.8), "1"), Building(Rect(191, 8, 199, 11.8), "2") };
        var dxf = Draw(200, 20, buildings, 100, 4, 10);
        Assert.Equal(["1", "2"], KeyNumbers(dxf));
        var scale = int.Parse(Regex.Match(dxf, "LESTOK 1:([0-9]+) ").Groups[1].Value, Inv);
        var xs = Regex.Matches(dxf, "0\nVERTEX\n8\nBYGNINGSNR\n10\n([-0-9.]+)\n").Select(m => double.Parse(m.Groups[1].Value, Inv)).ToList();
        Assert.NotEmpty(xs);
        var widthMm = (xs.Max() - xs.Min()) / scale;
        Assert.True(widthMm <= 64 + 1e-6, $"The miniature is {widthMm:0.0} mm wide.");
    }
}
