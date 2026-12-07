using Jega.Core;

namespace Jega.Core.Tests;

public class SiteFetcherTests
{
    // The drawing in Danish, as a project's default; in English in its own test.
    private static readonly System.Globalization.CultureInfo Da = System.Globalization.CultureInfo.GetCultureInfo("da-DK");

    private const string Gml = """
        <wfs:FeatureCollection xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:gml="http://www.opengis.net/gml/3.2" xmlns:mat="m">
          <wfs:member><mat:Jordstykke_Gaeldende>
            <mat:matrikelnummer>12a</mat:matrikelnummer>
            <mat:geometri><gml:Polygon srsDimension="2"><gml:exterior><gml:LinearRing>
              <gml:posList>100 200 120 200 120 230 100 230 100 200</gml:posList>
            </gml:LinearRing></gml:exterior></gml:Polygon></mat:geometri>
          </mat:Jordstykke_Gaeldende></wfs:member>
          <wfs:member><mat:Jordstykke_Gaeldende>
            <mat:matrikelnummer>12b</mat:matrikelnummer>
            <mat:geometri><gml:Polygon srsDimension="3"><gml:exterior><gml:LinearRing>
              <gml:posList>120 200 0 140 200 0 140 230 0 120 230 0 120 200 0</gml:posList>
            </gml:LinearRing></gml:exterior></gml:Polygon></mat:geometri>
          </mat:Jordstykke_Gaeldende></wfs:member>
        </wfs:FeatureCollection>
        """;

    [Fact]
    public void Gml_gives_rings_and_properties_in_2d()
    {
        var lots = Core.Gml.Read(Gml);
        Assert.Equal(2, lots.Count);
        Assert.Equal("12a", lots[0].Props["matrikelnummer"]);
        Assert.Equal(5, lots[0].Rings[0].Count);
        Assert.Equal(new PointM(140, 200), lots[1].Rings[0][1]);  // the 3D one read in steps of three
    }

    // A minimal GeoTIFF as the WCS answers: little-endian, one strip, float32, pixel size and tie point.
    [Fact]
    public void A_short_tiff_is_a_plain_fetch_error()
    {
        // 3 × 2 by its tags, 4 values in its strip: refused here, not an index error later in Elevation.
        Assert.Throws<FetchException>(() => GeoTiff.Read(Tiff(3, 2, 100, 200.8, [10, 11, 12, 13])));
    }

    // $transform: the corner and cell size as one ModelTransformation (34264, a 4 × 4 matrix by rows) instead of the
    // pixel size and the tie point; null = the latter.
    internal static byte[] Tiff(int w, int h, double x0, double y0, float[] z, double[]? transform = null)
    {
        var tags = new List<(ushort Tag, ushort Type, int Count, byte[] Data)>
        {
            (256, 4, 1, BitConverter.GetBytes(w)), (257, 4, 1, BitConverter.GetBytes(h)), (258, 3, 1, BitConverter.GetBytes((int)32)),
            (259, 3, 1, BitConverter.GetBytes((int)1)), (273, 4, 1, []), (279, 4, 1, BitConverter.GetBytes(z.Length * 4)),
            (339, 3, 1, BitConverter.GetBytes((int)3)),
        };
        tags.AddRange(transform is null
            ?
            [
                (33550, 12, 3, [.. BitConverter.GetBytes(0.4), .. BitConverter.GetBytes(0.4), .. BitConverter.GetBytes(0.0)]),
                (33922, 12, 6, [.. new[] { 0.0, 0.0, 0.0, x0, y0, 0.0 }.SelectMany(BitConverter.GetBytes)]),
            ]
            : [(34264, 12, 16, [.. transform.SelectMany(BitConverter.GetBytes)])]);
        var ifdSize = 2 + tags.Count * 12 + 4;
        var extra = new List<byte>();
        var dataAt = 8 + ifdSize;
        var extraOffsets = new Dictionary<ushort, int>();
        foreach (var t in tags.Where(t => t.Data.Length > 4))
        {
            extraOffsets[t.Tag] = dataAt + extra.Count;
            extra.AddRange(t.Data);
        }
        var pixels = dataAt + extra.Count;
        var file = new List<byte> { (byte)'I', (byte)'I', 42, 0 };
        file.AddRange(BitConverter.GetBytes(8));
        file.AddRange(BitConverter.GetBytes((ushort)tags.Count));
        foreach (var t in tags)
        {
            file.AddRange(BitConverter.GetBytes(t.Tag));
            file.AddRange(BitConverter.GetBytes(t.Type));
            file.AddRange(BitConverter.GetBytes(t.Count));
            file.AddRange(t.Tag == 273 ? BitConverter.GetBytes(pixels) : extraOffsets.TryGetValue(t.Tag, out var o) ? BitConverter.GetBytes(o) : t.Data.Take(4).ToArray());
        }
        file.AddRange(BitConverter.GetBytes(0));
        file.AddRange(extra);
        file.AddRange(z.SelectMany(BitConverter.GetBytes));
        return [.. file];
    }

    [Fact]
    public void Tiff_and_csv_give_a_grid_core_reads()
    {
        // 3 × 2 cells from (100, 200.8) top left: rows from the top, so the CSV starts with the bottom row.
        var dtm = GeoTiff.Read(Tiff(3, 2, 100, 200.8, [10, 11, 12, 13, 14, 15]));
        Assert.Equal((3, 2, 0.4), (dtm.W, dtm.H, dtm.Dx));

        var csv = dtm.TerrainCsv(100, 200);
        Assert.StartsWith("200.0,200.0,13000.0\n600.0,200.0,14000.0\n", csv);
        var grid = TerrainGrid.Parse(csv);
        Assert.Equal(6, grid.Count);
        Assert.Equal(10000, grid.ElevationAt(200, 600), 3);
    }

    [Fact]
    public void A_hole_in_the_terrain_fails()
    {
        var dtm = GeoTiff.Read(Tiff(2, 2, 0, 0.8, [10, -9999, 12, 13]));
        Assert.Throws<FetchException>(() => dtm.TerrainCsv(0, 0));
    }

    // A made-up site at the address point 110, 215 (UTM32, m): $lots, $buildings and $roads, nothing else.
    private static SiteContext At(List<Feature> lots, List<Feature>? buildings = null, List<Feature>? roads = null) =>
        new(110, 215, null, null) { Lots = lots, Buildings = buildings ?? [], Roads = roads ?? [] };

    // $site drawn in the window 90-150 × 190-240 (or $box), in Danish unless $look says otherwise; no terrain.
    private static string Draw(SiteContext site, SiteplanDxf.Look? look = null, (double, double, double, double)? box = null) =>
        SiteplanDxf.Write(site, new(null, box ?? (90, 190, 150, 240), look ?? new("Prøvevej 1", Da))).Dxf;

    [Fact]
    public void Dxf_has_the_lot_on_its_layer_in_mm_from_the_address_point()
    {
        var lots = Core.Gml.Read(Gml);
        var dxf = Draw(At(lots));
        Assert.StartsWith("0\nSECTION\n2\nHEADER\n", dxf);
        Assert.EndsWith("0\nEOF\n", dxf);
        // The own lot (the point inside 12a) on GRUND, its corner 10 m west and 15 m south of the point.
        Assert.Contains("0\nVERTEX\n8\nGRUND\n10\n-10000.000\n20\n-15000.000", dxf);
        Assert.Contains("0\nPOLYLINE\n8\nSKEL\n", dxf);
        Assert.Contains("0\nPOLYLINE\n8\nAFSTAND_SKEL\n", dxf);                  // the setback line, dashed
        Assert.Contains("2\nAFSTAND_SKEL\n70\n0\n62\n6\n6\nDASHED", dxf);
        Assert.Contains("0\nTEXT\n8\nSKELMAAL\n", dxf);                           // the lot's lengths
        Assert.Contains("\n1\n12b\n", dxf);                                       // the neighbour's parcel number
        Assert.Contains("Pr\\U+00F8vevej", dxf);  // R12: æøå escaped
        Assert.Contains(" m\\U+00B2)", dxf);       // the lot's area in m², and no mangled "Â²" from a wrong encoding
        Assert.DoesNotContain("\\U+00C2", dxf);
        foreach (var table in new[] { "VPORT", "LTYPE", "LAYER", "STYLE", "VIEW", "UCS", "APPID" })
        {
            Assert.Contains($"0\nTABLE\n2\n{table}\n", dxf);
        }
        Assert.Contains("\n1\nSituationsplan: Pr\\U+00F8vevej 1\n", dxf);  // the title, in Danish
        Assert.Contains("\n1\nSkelm\\U+00E5l (m)\n", dxf);                  // real æøå, no "Skelmaal"
    }

    [Fact]
    public void Left_out_layers_are_not_drawn_nor_in_the_legend()
    {
        // The boundary lengths and the neighbours' boundaries left out: not drawn, no legend row, no empty layer in the
        // table. The lot, the frame and the texts asked to go too, but are drawn: the drawing can't do without them.
        var lots = Core.Gml.Read(Gml);
        var dxf = Draw(At(lots), new("Prøvevej 1", Da, HiddenLayers: ["SKELMAAL", "SKEL", "GRUND", "RAMME", "TEKST"]));
        Assert.DoesNotContain("\n8\nSKELMAAL\n", dxf);
        Assert.DoesNotContain("\n8\nSKEL\n", dxf);
        Assert.DoesNotContain("\n2\nSKELMAAL\n", dxf);                           // nor in the layer table
        Assert.DoesNotContain("\n1\nSkelm\\U+00E5l (m)\n", dxf);                  // nor in the legend
        Assert.DoesNotContain("\n1\nMatrikelskel, nabogrunde\n", dxf);
        Assert.Contains("0\nPOLYLINE\n8\nGRUND\n", dxf);
        Assert.Contains("0\nPOLYLINE\n8\nRAMME\n", dxf);
        Assert.Contains("\n1\n12b\n", dxf);                                       // the neighbour's number, on TEKST
        Assert.Contains("\n1\nMatrikelskel, grunden\n", dxf);
        Assert.Contains("0\nPOLYLINE\n8\nAFSTAND_SKEL\n", dxf);                  // the rest as above
    }

    [Fact]
    public void Paths_edges_are_on_their_own_layer()
    {
        // GeoDanmark's Vejkant by its type: a path's edge on STI, a road's (and a cycle track along it) on VEJKANT, and
        // the legend's row for paths only when there is one on the plan.
        var lots = Core.Gml.Read(Gml);
        static Feature Edge(string type, double y) => new([[new(95, y), new(145, y)]], new() { ["type"] = type });
        var dxf = Draw(At(lots, roads: [Edge("Kørevej", 195), Edge("Sti, diverse", 230), Edge("Hovedsti", 232), Edge("Cykelsti langs vej", 197)]));
        Assert.Contains("0\nPOLYLINE\n8\nVEJKANT\n", dxf);
        Assert.Contains("0\nPOLYLINE\n8\nSTI\n", dxf);
        Assert.Contains("2\nSTI\n70\n0\n62\n94\n", dxf);                         // its colour in the layer table
        Assert.Contains("\n1\nStikant\n", dxf);
        // 4 edges + the legend's sample each: 3 on VEJKANT, 3 on STI.
        Assert.Equal(3, dxf.Split("0\nPOLYLINE\n8\nVEJKANT\n").Length - 1);
        Assert.Equal(3, dxf.Split("0\nPOLYLINE\n8\nSTI\n").Length - 1);

        var roads = Draw(At(lots, roads: [Edge("Kørevej", 195)]));
        Assert.DoesNotContain("\n8\nSTI\n", roads);
        Assert.DoesNotContain("\n1\nStikant\n", roads);
        Assert.Contains("\n1\nVejkant\n", roads);
    }

    // GeoDanmark's manhole covers and gullies: points (gml:pos) with a level.
    private const string PointsGml = """
        <wfs:FeatureCollection xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:gml="http://www.opengis.net/gml/3.2" xmlns:gdk60="g">
          <wfs:member><gdk60:Broenddaeksel gml:id="gdk60.1">
            <gdk60:status>Anlagt</gdk60:status>
            <gdk60:geometri><gml:Point srsDimension="3"><gml:pos>112.5 196.25 2.36</gml:pos></gml:Point></gdk60:geometri>
          </gdk60:Broenddaeksel></wfs:member>
          <wfs:member><gdk60:Broenddaeksel gml:id="gdk60.2">
            <gdk60:geometri><gml:Point srsDimension="3"><gml:pos>500 500 -99</gml:pos></gml:Point></gdk60:geometri>
          </gdk60:Broenddaeksel></wfs:member>
        </wfs:FeatureCollection>
        """;

    [Fact]
    public void A_point_is_a_ring_of_one_with_its_level_as_a_property()
    {
        var covers = Core.Gml.Read(PointsGml);
        Assert.Equal(2, covers.Count);
        Assert.Equal([new PointM(112.5, 196.25)], covers[0].Rings[0]);
        Assert.Equal("2.36", covers[0].Props["z"]);
        Assert.Equal("Anlagt", covers[0].Props["status"]);
        Assert.Equal("-99", covers[1].Props["z"]);
    }

    [Fact]
    public void Covers_and_gullies_are_drawn_with_their_level_and_in_the_legend()
    {
        // A cover in the window with its level (2,36 beside a circle on BROENDE), one outside it (not drawn), and a
        // gully (a square on RISTE); the legend's two rows and the note under the drawing; without any, no rows.
        var lots = Core.Gml.Read(Gml);
        var covers = Core.Gml.Read(PointsGml);
        var gully = new Feature([[new(130, 236)]], new() { ["z"] = "2.15" });
        var dxf = Draw(At(lots) with { Manholes = covers, Gullies = [gully] });
        Assert.Contains("0\nPOLYLINE\n8\nBROENDE\n", dxf);
        Assert.Contains("0\nTEXT\n8\nBROENDE\n", dxf);
        Assert.Contains("\n1\n2,36\n", dxf);
        Assert.Contains("0\nPOLYLINE\n8\nRISTE\n", dxf);
        Assert.Contains("\n1\n2,15\n", dxf);
        Assert.Contains("\n1\nBr\\U+00F8ndd\\U+00E6ksel, d\\U+00E6kselkote (m DVR90)\n", dxf);
        Assert.Contains("\n1\nNedl\\U+00F8bsrist, kote (m DVR90)\n", dxf);
        Assert.Contains("Br\\U+00F8ndd\\U+00E6ksler og riste: GeoDanmark", dxf);
        // The cover in the window: its circle (12 vertices) and the legend's sample; the one at (500, 500) not drawn.
        Assert.Equal(2, dxf.Split("0\nPOLYLINE\n8\nBROENDE\n").Length - 1);

        var none = Draw(At(lots));
        Assert.DoesNotContain("\n8\nBROENDE\n", none);
        Assert.DoesNotContain("Nedl\\U+00F8bsrist, kote", none);
        Assert.DoesNotContain("GeoDanmark, set fra luften", none);

        var hidden = Draw(At(lots) with { Manholes = covers, Gullies = [gully] }, new("Prøvevej 1", Da, HiddenLayers: ["BROENDE"]));
        Assert.DoesNotContain("\n8\nBROENDE\n", hidden);
        Assert.DoesNotContain("\n2\nBROENDE\n", hidden);
        Assert.Contains("0\nPOLYLINE\n8\nRISTE\n", hidden);
    }

    // Danmarks Adresseregister's three GraphQL answers (the nodes), cut to what Jega reads: two address points, two
    // numbers on Prøvevej (the second without a building) and a third on a point that isn't there (left out), one street
    // with its name line.
    private const string PointNodes = """
        [{"id_lokalId":"p1","position":{"wkt":"POINT (130.5 210.25)"}}, {"id_lokalId":"p2","position":{"wkt":"POINT (138 226)"}}]
        """;
    private const string NumberNodes = """
        [{"husnummertekst":"12","adgangspunkt":"p1","navngivenVej":"v1","geoDanmarkBygning":"1095215721"},
         {"husnummertekst":"14","adgangspunkt":"p2","navngivenVej":"v1","geoDanmarkBygning":null},
         {"husnummertekst":"16","adgangspunkt":"p9","navngivenVej":"v1","geoDanmarkBygning":null}]
        """;
    private const string StreetNodes = """
        [{"id_lokalId":"v1","vejnavn":"Prøvevej","vejnavnebeliggenhed_vejnavnelinje":{"wkt":"MULTILINESTRING ((95 194.5, 145 194.5), (145 194.5, 150 198))"}}]
        """;

    private static List<HouseNumber> Numbers() => DarAddresses.Parse(PointNodes, NumberNodes, StreetNodes);

    [Fact]
    public void Dar_s_house_numbers_are_read_with_street_building_and_name_line()
    {
        var numbers = Numbers();
        Assert.Equal(2, numbers.Count);
        Assert.Equal(("12", "Prøvevej", 130.5, 210.25, "1095215721"), (numbers[0].Number, numbers[0].Street, numbers[0].X, numbers[0].Y, numbers[0].BuildingId));
        Assert.Equal(2, numbers[0].StreetLine.Count);
        Assert.Equal([new PointM(95, 194.5), new PointM(145, 194.5)], numbers[0].StreetLine[0]);
        Assert.Null(numbers[1].BuildingId);
        Assert.Equal([[new PointM(530, 6170.5)]], DarAddresses.WktLines("POINT(530 6170.5)"));
        // A street that isn't among the streets: the number keeps its point, without a name.
        var unnamed = DarAddresses.Parse(PointNodes, NumberNodes, "[]");
        Assert.Equal(("", 0), (unnamed[0].Street, unnamed[0].StreetLine.Count));
    }

    [Fact]
    public void House_numbers_stand_in_their_building_and_street_names_along_their_line()
    {
        // 12 in the neighbour's building (GeoDanmark id 1095215721), 14 at its point (no building), the street's name
        // along its line south of the lot; the legend's rows and the note; left out when hidden.
        var lots = Core.Gml.Read(Gml);
        var house = new Feature([[new(125, 205), new(137, 205), new(137, 215), new(125, 215), new(125, 205)]], new() { ["id.lokalId"] = "1095215721" });
        var numbers = Numbers();
        var dxf = Draw(At(lots, [house]) with { Addresses = numbers });
        Assert.Contains("0\nTEXT\n8\nHUSNUMRE\n", dxf);
        Assert.Contains("\n1\n12\n", dxf);
        Assert.Contains("\n1\n14\n", dxf);
        Assert.Contains("0\nTEXT\n8\nVEJNAVNE\n", dxf);
        Assert.Contains("\n1\nPr\\U+00F8vevej\n", dxf);
        Assert.Contains("\n1\nHusnummer\n", dxf);
        Assert.Contains("\n1\nVejnavn\n", dxf);
        Assert.Contains("Vejnavne og husnumre: Danmarks Adresseregister", dxf);
        // The number in the building: its text's middle inside the building's box (mm from the address point).
        var inHouse = System.Text.RegularExpressions.Regex.Match(dxf, "0\nTEXT\n8\nHUSNUMRE\n10\n(-?[0-9.]+)\n20\n(-?[0-9.]+)\n30\n0.0\n40\n[0-9.]+\n1\n12\n");
        Assert.True(inHouse.Success);
        var (tx, ty) = (double.Parse(inHouse.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), double.Parse(inHouse.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.InRange(tx, 15000, 27000);
        Assert.InRange(ty, -10000, 0);

        var hidden = Draw(At(lots, [house]) with { Addresses = numbers }, new("Prøvevej 1", Da, HiddenLayers: ["HUSNUMRE", "VEJNAVNE"]));
        Assert.DoesNotContain("\n8\nHUSNUMRE\n", hidden);
        Assert.DoesNotContain("\n8\nVEJNAVNE\n", hidden);
        Assert.DoesNotContain("Danmarks Adresseregister. Husnummeret", hidden);
    }

    [Fact]
    public void Without_the_house_numbers_the_note_and_legend_speak_of_the_street_names_alone()
    {
        // The house numbers are left out by default (ProjectOptions): no row for them, and the note doesn't say where
        // they stand.
        var lots = Core.Gml.Read(Gml);
        var house = new Feature([[new(125, 205), new(137, 205), new(137, 215), new(125, 215), new(125, 205)]], new() { ["id.lokalId"] = "1095215721" });
        var dxf = Draw(At(lots, [house]) with { Addresses = Numbers() }, new("Prøvevej 1", Da, HiddenLayers: ["HUSNUMRE"]));
        Assert.DoesNotContain("\n8\nHUSNUMRE\n", dxf);
        Assert.DoesNotContain("\n1\nHusnummer\n", dxf);
        Assert.Contains("\n1\nVejnavn\n", dxf);
        Assert.Contains("Vejnavne: Danmarks Adresseregister.", dxf);
        Assert.DoesNotContain("husnumre", dxf);
    }

    // The note names what is on the plan: both, the house numbers alone, the street names alone, or neither.
    [Theory]
    [InlineData("da-DK", "", "Vejnavne og husnumre: Danmarks Adresseregister")]
    [InlineData("da-DK", "VEJNAVNE", "Husnumre: Danmarks Adresseregister")]
    [InlineData("da-DK", "HUSNUMRE", "Vejnavne: Danmarks Adresseregister")]
    [InlineData("da-DK", "HUSNUMRE,VEJNAVNE", null)]
    [InlineData("en-GB", "", "Street names and house numbers: Danmarks Adresseregister")]
    [InlineData("en-GB", "VEJNAVNE", "House numbers: Danmarks Adresseregister")]
    [InlineData("en-GB", "HUSNUMRE", "Street names: Danmarks Adresseregister")]
    [InlineData("en-GB", "HUSNUMRE,VEJNAVNE", null)]
    public void The_address_note_names_only_what_is_on_the_plan(string language, string hidden, string? note)
    {
        string[] notes =
        [
            "Vejnavne og husnumre: Danmarks", "Husnumre: Danmarks", "Vejnavne: Danmarks",
            "Street names and house numbers: Danmarks", "House numbers: Danmarks", "Street names: Danmarks",
        ];
        var lots = Core.Gml.Read(Gml);
        var house = new Feature([[new(125, 205), new(137, 205), new(137, 215), new(125, 215), new(125, 205)]], new() { ["id.lokalId"] = "1095215721" });
        var dxf = Draw(At(lots, [house]) with { Addresses = Numbers() },
            new("Prøvevej 1", System.Globalization.CultureInfo.GetCultureInfo(language), HiddenLayers: hidden.Split(',', StringSplitOptions.RemoveEmptyEntries)));
        Assert.Equal(note is null ? Array.Empty<string>() : notes.Where(n => note.StartsWith(n, StringComparison.Ordinal)).ToArray(), notes.Where(dxf.Contains).ToArray());
    }

    // ── The own buildings' BBR numbers ───────────────────────────────────────

    // Lot 12a is 100-120 × 200-230 (Gml), the address point 110, 215 on it.
    private static Feature Building(double x1, double y1, double x2, double y2, string? uuid = null, string? number = null)
    {
        var props = new Dictionary<string, string>();
        if (uuid is not null)
        {
            props["BBRUUID"] = uuid;
        }
        if (number is not null)
        {
            props[BbrBuildingNumbers.Key] = number;
        }
        return new([[new(x1, y1), new(x2, y1), new(x2, y2), new(x1, y2), new(x1, y1)]], props);
    }

    [Fact]
    public void Own_buildings_get_their_BBR_number_in_the_key_neighbours_none()
    {
        // 1 and a shed of 1 × 1 m (2) on the lot, one on the lot with no number (no BBRUUID in GeoDanmark), the
        // neighbour's with a number all the same (as if fetched): the bare "1" and "2" in the key by the scale bar,
        // right of the frame, on BYGNINGSNR; none on the plan, the neighbour's nowhere; the key's heading and the note.
        var lots = Core.Gml.Read(Gml);
        var buildings = new List<Feature>
        {
            Building(102, 203, 118, 213, number: "1"), Building(104, 220, 116, 228), Building(125, 205, 137, 215, number: "4"),
            Building(101, 228, 102, 229, number: "2"),
        };
        static List<(double X, double Y, string Text)> Numbers(string dxf) =>
            [.. System.Text.RegularExpressions.Regex.Matches(dxf, "0\nTEXT\n8\nBYGNINGSNR\n10\n(-?[0-9.]+)\n20\n(-?[0-9.]+)\n30\n0.0\n40\n[0-9.]+\n1\n([^\n]+)\n")
                .Select(m => (double.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture),
                    double.Parse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture), m.Groups[3].Value))
                .OrderBy(t => t.Item3)];
        var dxf = Draw(At(lots, buildings));
        var numbers = Numbers(dxf);
        Assert.Equal(["1", "2"], numbers.Select(t => t.Text));
        // The window is 90-150 m: the frame ends 40 000 mm right of the address point, the key is right of it.
        Assert.All(numbers, t => Assert.True(t.X > 40000, $"{t.Text} at {t.X} is on the plan"));
        // As the plan lies: the shed (101.5, 228.5 m) up and left of 1 (110, 208 m).
        Assert.True(numbers[1].X < numbers[0].X && numbers[1].Y > numbers[0].Y);
        Assert.Contains("\n1\nBYGNINGSNUMRE (BBR)\n", dxf);
        Assert.Contains("Bygningsnumre: BBR", dxf);
        // BBR in the credit (wrapped over lines, so one word of it), only with numbers drawn.
        Assert.Contains("Boligregistret", dxf);

        var hidden = Draw(At(lots, buildings), new("Prøvevej 1", Da, HiddenLayers: ["BYGNINGSNR"]));
        Assert.DoesNotContain("\n8\nBYGNINGSNR\n", hidden);
        Assert.DoesNotContain("Bygningsnumre: BBR", hidden);
        // One numbered building can't be mistaken: no key, no note. Nor for surroundings kept before the numbers.
        foreach (var few in new List<Feature>[] { [Building(102, 203, 118, 213, number: "1"), Building(104, 220, 116, 228)], [Building(102, 203, 118, 213)] })
        {
            var one = Draw(At(lots, few));
            Assert.DoesNotContain("\n8\nBYGNINGSNR\n", one);
            Assert.DoesNotContain("BYGNINGSNUMRE", one);
            Assert.DoesNotContain("Boligregistret", one);
            Assert.DoesNotContain("Bygningsnumre: BBR", one);
        }
    }

    // A lot full of small terraced houses (as many as a miniature takes): every number placed is inside the key and
    // apart from the others, and those with no room are counted under it, never drawn on top of each other.
    [Fact]
    public void Many_small_buildings_numbered_apart_the_rest_counted()
    {
        var lots = Core.Gml.Read(Gml);
        var buildings = new List<Feature>();
        for (var i = 0; i < 6; i++)
        {
            for (var j = 0; j < 5; j++)
            {
                buildings.Add(Building(101 + i * 1.5, 201 + j * 3, 102.2 + i * 1.5, 203.5 + j * 3, number: $"{i * 5 + j + 1}"));
            }
        }
        var dxf = Draw(At(lots, buildings));
        var inv =System.Globalization.CultureInfo.InvariantCulture;
        var texts = System.Text.RegularExpressions.Regex.Matches(dxf, "0\nTEXT\n8\nBYGNINGSNR\n10\n(-?[0-9.]+)\n20\n(-?[0-9.]+)\n30\n0.0\n40\n([0-9.]+)\n1\n([^\n]+)\n")
            .Select(m => (X: double.Parse(m.Groups[1].Value, inv), Y: double.Parse(m.Groups[2].Value, inv), H: double.Parse(m.Groups[3].Value, inv), Text: m.Groups[4].Value))
            .ToList();
        var numbers = texts.Where(t => t.Text.All(char.IsDigit)).ToList();
        Assert.NotEmpty(numbers);
        Assert.All(numbers, t => Assert.True(t.X > 40000));
        // No two numbers' middles closer than one text height: apart, not piled up.
        Assert.All(numbers, a => Assert.DoesNotContain(numbers, b => !ReferenceEquals(a.Text, b.Text) && a.Text != b.Text
            && Math.Abs(a.X - b.X) < a.H * 0.5 && Math.Abs(a.Y - b.Y) < a.H * 0.5));
        var missing = 30 - numbers.Count;
        if (missing > 0)
        {
            Assert.Contains(texts, t => t.Text == $"{missing} bygning(er) for små til nummeret her; se BBR.");
        }
    }

    [Fact]
    public async Task Building_numbers_from_BBR_by_GeoDanmark_s_BBRUUID_on_the_lot_only()
    {
        // On the lot: two with a BBRUUID (BBR has a number for one), one without; the neighbour's is never asked for.
        var lot = Core.Gml.Read(Gml)[0].Rings;
        var buildings = new List<Feature>
        {
            Building(102, 203, 118, 213, uuid: "AAAA-1"), Building(104, 220, 110, 228, uuid: "bbbb-2"), Building(112, 220, 116, 228),
            Building(125, 205, 137, 215, uuid: "cccc-3"),
        };
        var asked = new List<string>();
        Task<System.Text.Json.JsonElement> Graph(string service, string query, string what, CancellationToken ct)
        {
            asked.Add(query);
            Assert.Equal(Sources.Bbr, service);
            // BBR writes the id in lower case; GeoDanmark's may differ in case.
            using var doc = System.Text.Json.JsonDocument.Parse("""
                { "BBR_Bygning": { "nodes": [ { "id_lokalId": "aaaa-1", "byg007Bygningsnummer": 3 }, { "id_lokalId": "bbbb-2", "byg007Bygningsnummer": null } ] } }
                """);
            return Task.FromResult(doc.RootElement.Clone());
        }
        var numbered = await BbrBuildingNumbers.Fetch(Graph, buildings, lot);
        Assert.Equal(["3", null, null, null], numbered.Select(b => b.Props.GetValueOrDefault(BbrBuildingNumbers.Key)));
        var query = Assert.Single(asked);
        // Asked in BBR's small letters, whatever GeoDanmark writes.
        Assert.Contains("\"aaaa-1\"", query);
        Assert.DoesNotContain("AAAA", query);
        Assert.Contains("\"bbbb-2\"", query);
        Assert.DoesNotContain("cccc-3", query);
        // The GeoDanmark fields stay, and the input isn't changed.
        Assert.Equal("AAAA-1", numbered[0].Props["BBRUUID"]);
        Assert.False(buildings[0].Props.ContainsKey(BbrBuildingNumbers.Key));
        // Nothing on the lot to ask about: no call at all.
        asked.Clear();
        Assert.Same(buildings, await BbrBuildingNumbers.Fetch(Graph, buildings, [[new(0, 0), new(1, 0), new(1, 1), new(0, 0)]]));
        Assert.Empty(asked);
        // An answer that can't be read is a FetchException (Fetch then goes on without the numbers), not a crash.
        static Task<System.Text.Json.JsonElement> Odd(string service, string query, string what, CancellationToken ct)
        {
            using var doc = System.Text.Json.JsonDocument.Parse("""{ "BBR_Bygning": { } }""");
            return Task.FromResult(doc.RootElement.Clone());
        }
        await Assert.ThrowsAsync<FetchException>(() => BbrBuildingNumbers.Fetch(Odd, buildings, lot));
    }

    [Fact]
    public void Trees_and_hedges_are_drawn_and_texts_keep_clear_of_symbols()
    {
        // A tree (a circle with a dot on TRAEER), a tree group's outline, a hedge line on HEGN; the legend's group and
        // rows and the note. A house number whose point is on a manhole cover moves off it: texts keep clear of symbols.
        var lots = Core.Gml.Read(Gml);
        var tree = new Feature([[new(100, 235)]], []);
        var grove = new Feature([[new(92, 192), new(98, 192), new(98, 198), new(92, 198), new(92, 192)]], []);
        var hedge = new Feature([[new(120, 236), new(140, 236)]], []);
        var dxf = Draw(At(lots) with { Trees = [tree], TreeGroups = [grove], Hedges = [hedge] });
        Assert.Contains("0\nPOLYLINE\n8\nTRAEER\n", dxf);
        Assert.Contains("0\nPOLYLINE\n8\nHEGN\n", dxf);
        Assert.Contains("\n1\nBEPLANTNING\n", dxf);
        Assert.Contains("\n1\nTr\\U+00E6; tr\\U+00E6gruppe og skov som omrids\n", dxf);
        Assert.Contains("\n1\nHegn\n", dxf);
        Assert.Contains("Tr\\U+00E6er og hegn: GeoDanmark", dxf);

        var cover = new Feature([[new(138, 226)]], new() { ["z"] = "2.36" });
        var numbers = Numbers();  // "14" has its point at (138, 226), on the cover
        var moved = Draw(At(lots) with { Manholes = [cover], Addresses = numbers });
        var at = System.Text.RegularExpressions.Regex.Match(moved, "0\nTEXT\n8\nHUSNUMRE\n10\n(-?[0-9.]+)\n20\n(-?[0-9.]+)\n30\n0.0\n40\n[0-9.]+\n1\n14\n");
        Assert.True(at.Success);
        Assert.NotEqual("11000.000", at.Groups[2].Value);  // not at y = 226 - 215 = 11 m: moved up or down, off the cover
    }

    // A level under 5 mm from 0, a cover's or the terrain's at the lot's corners, is 0,00 on the drawing, never -0,00.
    [Fact]
    public void A_level_just_under_0_is_written_0_00()
    {
        var lots = Core.Gml.Read(Gml);
        var (w, h) = (200, 200);
        var terrain = new Dtm(80, 250, 0.4, 0.4, w, h, Enumerable.Repeat(-0.003f, w * h).ToArray());
        var site = At(lots) with { Manholes = [new Feature([[new(138, 226)]], new() { ["z"] = "-0.004" })] };
        var dxf = SiteplanDxf.Write(site, new(terrain, (90, 190, 150, 240), new("Prøvevej 1", Da))).Dxf;
        Assert.Contains("\n8\nBROENDE\n", dxf);
        Assert.Contains("\n8\nKOTER\n", dxf);
        Assert.True(System.Text.RegularExpressions.Regex.Count(dxf, "\n1\n0,00\n") >= 2, "the cover's and the corners' levels");
        Assert.DoesNotContain("\n1\n-0,00\n", dxf);
    }

    [Fact]
    public void A_layer_whose_drawing_fails_is_left_out_and_reported()
    {
        // A cover without properties makes its step throw: the plan comes without BROENDE and says so; the rest as above.
        // The failure that cost the layer is in the log with its stack trace.
        var lots = Core.Gml.Read(Gml);
        var broken = new Feature([[new(130, 230)]], null!);
        var heard = new List<string>();
        string dxf;
        IReadOnlyList<string> skipped;
        using (Log.Capture(heard.Add))
        {
            (dxf, skipped) = SiteplanDxf.Write(At(lots) with { Manholes = [broken], Gullies = [new Feature([[new(131, 231)]], new() { ["z"] = "2.1" })] },
                new(null, (90, 190, 150, 240), new("Prøvevej 1", Da)));
        }
        Assert.Equal(["BROENDE"], skipped);
        Assert.NotEmpty(heard);
        Assert.All(heard, l => Assert.Matches(@"^time=\S+Z level=error msg=fault where=""layer skipped: BROENDE"" type=\S+ .* stack=""\s*at ", l));
        Assert.DoesNotContain("\n8\nBROENDE\n", dxf);
        Assert.Contains("0\nPOLYLINE\n8\nRISTE\n", dxf);
        Assert.Contains("0\nPOLYLINE\n8\nGRUND\n", dxf);
        Assert.Empty(SiteplanDxf.Write(At(lots), new(null, (90, 190, 150, 240), new("Prøvevej 1", Da))).SkippedLayers);
    }

    [Fact]
    public void The_drawing_is_in_the_language_it_is_given()
    {
        // The same drawing in English: its texts, and numbers with a decimal point; the layers' names the same.
        var lots = Core.Gml.Read(Gml);
        var en = Draw(At(lots), new("Prøvevej 1", System.Globalization.CultureInfo.GetCultureInfo("en-GB")));
        Assert.Contains("\n1\nSite plan: Pr\\U+00F8vevej 1\n", en);
        Assert.Contains("\n1\nLEGEND\n", en);
        Assert.Contains("\n1\n21.99\n", en);                                   // the boundary lengths' sample
        Assert.Contains("The drawing's 0,0 = the address point", en);
        Assert.Contains("0\nTEXT\n8\nSKELMAAL\n", en);
        Assert.DoesNotContain("SIGNATURFORKLARING", en);
        // In Danish, a decimal comma.
        Assert.Contains("\n1\n21,99\n", Draw(At(lots)));
    }

    [Fact]
    public void Without_an_origin_the_drawing_s_0_0_is_the_address_point()
    {
        // The lot's corner (100, 200) drawn from the address point, and the legend and notes say which point 0,0 is.
        var lots = Core.Gml.Read(Gml);
        var atAddress = Draw(At(lots));
        Assert.Contains("0\nVERTEX\n8\nGRUND\n10\n-10000.000\n20\n-15000.000", atAddress);
        Assert.Contains("\n1\nTegningens 0,0 (adressepunktet)\n", atAddress);
        Assert.Contains("Tegningens 0,0 = adressepunktet (adressens officielle punkt i adresseregistret): E ", atAddress);
    }

    [Fact]
    public void The_legend_follows_the_frame()
    {
        // The scale follows the frame: 60 × 50 m fits A3 at 1:200 (76 × 50 m), so 10 mm on paper is 2 m; 80 m wide
        // it doesn't, so 1:500 and 5 m. The legend starts that far right of the frame and moves with it.
        var lots = Core.Gml.Read(Gml);
        foreach (var (right, gap) in new[] { (150.0, 2.0), (170.0, 5.0) })
        {
            var dxf = Draw(At(lots), box: (90, 190, right, 240));
            var x = ((right + gap - 110) * 1000).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
            Assert.Contains($"0\nTEXT\n8\nTEKST\n10\n{x}\n", dxf);
            Assert.Contains("\n1\nSIGNATURFORKLARING\n", dxf);
        }
    }

    [Fact]
    public void A_label_lands_inside_a_bent_road_parcel()
    {
        // An L-shaped strip 4 m wide round a corner: its vertex average falls in the bend, outside the strip.
        List<PointM> road = [new(0, 0), new(30, 0), new(30, 4), new(4, 4), new(4, 30), new(0, 30), new(0, 0)];
        Assert.False(Geometry.Inside(road, Geometry.Centre(road)));
        Assert.True(Geometry.Inside(road, Geometry.LabelPoint(road)));
        // An ordinary lot keeps its middle.
        List<PointM> lot = [new(0, 0), new(20, 0), new(20, 30), new(0, 30), new(0, 0)];
        Assert.Equal(Geometry.Centre(lot), Geometry.LabelPoint(lot));
    }

    [Fact]
    public void The_lot_centre_is_its_centre_of_area_or_inside_it()
    {
        // A rectangle with an extra vertex on one side: the centre of area, not the vertex average.
        List<PointM> lot = [new(0, 0), new(10, 0), new(20, 0), new(20, 30), new(0, 30), new(0, 0)];
        var (cx, cy) = Geometry.LotCentre(lot);
        Assert.Equal((10.0, 15.0), (Math.Round(cx, 6), Math.Round(cy, 6)));
        // Open or clockwise, the same.
        List<PointM> open = [new(0, 30), new(20, 30), new(20, 0), new(0, 0)];
        Assert.Equal((10.0, 15.0), Geometry.LotCentre(open) is var (ox, oy) ? (Math.Round(ox, 6), Math.Round(oy, 6)) : default);
        // An L whose centre of area falls in the bend, outside it: a point inside instead.
        List<PointM> bent = [new(0, 0), new(30, 0), new(30, 4), new(4, 4), new(4, 30), new(0, 30), new(0, 0)];
        Assert.True(Geometry.Inside(bent, Geometry.LotCentre(bent)));
    }

    [Fact]
    public void A_neighbour_s_boundary_leaves_out_what_it_shares_with_the_lot()
    {
        // The lot 0..20 × 0..30 with its south-east corner cut; the neighbour east of it shares x = 20 from y = 10 to 30,
        // and the corner (20, 10), as Matriklen's parcels do. Its other edges stay, as one open line.
        List<PointM> lot = [new(0, 0), new(15, 0), new(20, 10), new(20, 30), new(0, 30), new(0, 0)];
        List<PointM> east = [new(20, 5), new(40, 5), new(40, 30), new(20, 30), new(20, 10), new(20, 5)];
        var parts = Geometry.Unshared(east, [lot], 0.01);
        Assert.NotNull(parts);
        Assert.Equal([new PointM(20, 10), new PointM(20, 5), new PointM(40, 5), new PointM(40, 30), new PointM(20, 30)], Assert.Single(parts));
        // A neighbour that only touches at a corner, or not at all: null, so it stays one closed ring.
        List<PointM> corner = [new(20, 30), new(40, 30), new(40, 50), new(20, 50), new(20, 30)];
        Assert.Null(Geometry.Unshared(corner, [lot], 0.01));
        // A parcel the lot's boundary wholly runs along (a hole in it, or the same ring): nothing drawn as a neighbour.
        Assert.Empty(Geometry.Unshared(lot, [lot], 0.01)!);
    }

    [Fact]
    public void A_parcel_inside_another_is_a_hole_in_it()
    {
        // One parcel inside another: the outer parcel's GML has the inner one as a hole. A 20 × 30 m
        // lot with a 4 × 5 m hole: 580 m², not 600, and a point in the hole is on the inner parcel, not the outer.
        List<PointM> outline = [new(0, 0), new(20, 0), new(20, 30), new(0, 30), new(0, 0)];
        List<PointM> hole = [new(8, 10), new(8, 15), new(12, 15), new(12, 10), new(8, 10)];
        var outer = new Feature([outline, hole], new() { ["matrikelnummer"] = "1a", ["registreretAreal"] = "580" });
        var inner = new Feature([hole], new() { ["matrikelnummer"] = "1b" });
        Assert.Equal(580, Geometry.Area(outer.Rings), 6);
        Assert.Equal(20, Geometry.Area(inner.Rings), 6);
        Assert.False(Geometry.Inside(outer.Rings, 10, 12));
        Assert.True(Geometry.Inside(outer.Rings, 2, 2));
        var s = At([outer, inner]) with { X = 10, Y = 12 };
        Assert.Equal(hole, s.OwnLot!.Rings[0]);
        Assert.Equal(outline, (s with { X = 2, Y = 2 }).OwnLot!.Rings[0]);
        // The note names the parcel left out; without one inside, it says nothing of it.
        var dxf = Draw(s with { X = 2, Y = 2 }, box: (-10, -10, 30, 40));
        Assert.Contains("(+0,0 %);", dxf);
        Assert.Contains("medregnet", dxf);
        var alone = Draw(At([outer with { Rings = [outline] }]) with { X = 2, Y = 2 }, box: (-10, -10, 30, 40));
        Assert.DoesNotContain("medregnet", alone);
    }

    [Fact]
    public void Lines_are_cut_to_the_window()
    {
        var pieces = Geometry.ClipLine([new PointM(-10, 5), new PointM(20, 5)], (0, 0, 10, 10));
        Assert.Single(pieces);
        Assert.Equal([new PointM(0, 5), new PointM(10, 5)], pieces[0]);
        Assert.Empty(Geometry.ClipRing([new PointM(20, 20), new PointM(30, 20), new PointM(30, 30)], (0, 0, 10, 10)));
    }
}
