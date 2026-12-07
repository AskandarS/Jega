using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jega.Core.Resources;
using static Jega.Core.Tests.FakeServices;
using static Jega.Core.Tests.Fixtures;

namespace Jega.Core.Tests;

// SiteFetcher.Fetch and FetchFacts whole, through the services' URLs, with made-up or recorded answers and no network:
// what is asked, and what comes back (the CSV, the layers, the drawing). JEGA_UPDATE_GOLDEN=1 writes the golden files
// in Data/ over instead.
public class SiteFetchOfflineTests
{
    private const string Key = "test-key";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Lot 12a (100-120 × 200-230) with the address point 110, 215 on it, Prøvevej 1, 9999 Prøveby.
    private const double X = 110, Y = 215;

    // The plan as Load from Address draws it by default, in the language spoken.
    private static SiteplanDxf.Look Look => new("Prøvevej 1, 9999 Prøveby", Language.Current);

    // The terrain a plane rising to the north-east; the surface the terrain, plus a building's height inside it.
    private static double Terrain(double x, double y) => 3 + 0.02 * (x - 100) + 0.01 * (y - 200);

    private static readonly (double X1, double Y1, double X2, double Y2, double Height)[] Raised =
    [
        (102, 203, 118, 213, 6), (103, 219, 113, 228, 3), (125, 205, 137, 215, 8),
    ];

    private static double Surface(double x, double y) =>
        Terrain(x, y) + Raised.Where(b => x > b.X1 && x < b.X2 && y > b.Y1 && y < b.Y2).Select(b => b.Height).FirstOrDefault();

    private static string Ring(double x1, double y1, double x2, double y2) =>
        string.Create(Inv, $"<gml:Polygon srsDimension=\"2\"><gml:exterior><gml:LinearRing><gml:posList>{x1} {y1} {x2} {y1} {x2} {y2} {x1} {y2} {x1} {y1}</gml:posList></gml:LinearRing></gml:exterior></gml:Polygon>");

    private static string Line(params double[] xy) =>
        $"<gml:LineString srsDimension=\"2\"><gml:posList>{string.Join(" ", xy.Select(v => v.ToString(Inv)))}</gml:posList></gml:LineString>";

    private static string Point(string xyz, int dim = 2) => $"<gml:Point srsDimension=\"{dim}\"><gml:pos>{xyz}</gml:pos></gml:Point>";

    private static string Collection(params string[] members) =>
        $"""<wfs:FeatureCollection xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:gml="http://www.opengis.net/gml/3.2" xmlns:mat="m" xmlns:gdk60="g" numberMatched="{members.Length}" numberReturned="{members.Length}">"""
        + string.Concat(members.Select(m => $"<wfs:member>{m}</wfs:member>")) + "</wfs:FeatureCollection>";

    private static string Feature(string type, string geometry, params (string Name, string Value)[] props) =>
        $"<{type}>" + string.Concat(props.Select(p => $"<gdk60:{p.Name}>{p.Value}</gdk60:{p.Name}>")) + $"<gdk60:geometri>{geometry}</gdk60:geometri></{type}>";

    // GeoDanmark's and Matriklen's answer per typeNames; water two queries in one call, a collection for each.
    private static readonly Dictionary<string, string> Wfs = new()
    {
        ["mat:Jordstykke_Gaeldende"] = Collection(
            Feature("mat:Jordstykke_Gaeldende", Ring(100, 200, 120, 230), ("matrikelnummer", "12a"), ("registreretAreal", "600"), ("id.lokalId", "j-12a")),
            Feature("mat:Jordstykke_Gaeldende", Ring(120, 200, 140, 230), ("matrikelnummer", "12b"), ("registreretAreal", "600"), ("id.lokalId", "j-12b"))),
        ["gdk60:Bygning"] = Collection(
            Feature("gdk60:Bygning", Ring(102, 203, 118, 213), ("id.lokalId", "b1"), ("BBRUUID", "AAAA0001-0000-0000-0000-000000000001")),
            Feature("gdk60:Bygning", Ring(103, 219, 113, 228), ("id.lokalId", "b2"), ("BBRUUID", "aaaa0002-0000-0000-0000-000000000002")),
            Feature("gdk60:Bygning", Ring(125, 205, 137, 215), ("id.lokalId", "n1"), ("BBRUUID", "cccc0003-0000-0000-0000-000000000003"))),
        ["gdk60:Vejkant"] = Collection(Feature("gdk60:Vejkant", Line(90, 195, 150, 195), ("vejkanttype", "Kørebanekant"))),
        ["(gdk60:Soe)(gdk60:Bassin)(gdk60:Vandloebsmidte)(gdk60:Vandloebskant)(gdk60:Afvandingsgroeft)(gdk60:Vaadomraade)(gdk60:Kyst)"] = Collection(
            Collection(Feature("gdk60:Soe", Ring(142, 232, 148, 238))),
            Collection(Feature("gdk60:Vandloebsmidte", Line(91, 222, 96, 214, 97, 204)))),
        ["gdk60:Broenddaeksel"] = Collection(Feature("gdk60:Broenddaeksel", Point("112.5 196.5 2.36", 3))),
        ["gdk60:Nedloebsrist"] = Collection(Feature("gdk60:Nedloebsrist", Point("141 196.5 2.15", 3))),
        ["gdk60:Trae"] = Collection(Feature("gdk60:Trae", Point("94 236")), Feature("gdk60:Trae", Point("145 220"))),
        ["(gdk60:Traegruppe)(gdk60:Skov)"] = Collection(Feature("gdk60:Traegruppe", Ring(92, 191, 97, 194))),
        ["gdk60:Hegn"] = Collection(Feature("gdk60:Hegn", Line(100, 236, 140, 236))),
    };

    // The height model's answer for the box and size asked, cell by cell from the north-west.
    private static byte[] Heights(FakeServices.Call c)
    {
        var box = c.Param("bbox")!.Split(',').Select(v => double.Parse(v, Inv)).ToArray();
        var (w, h) = (int.Parse(c.Param("width")!, Inv), int.Parse(c.Param("height")!, Inv));
        Func<double, double, double> z = c.Param("coverage") == "dhm_overflade" ? Surface : Terrain;
        var cells = new float[w * h];
        for (var j = 0; j < h; j++)
        {
            for (var i = 0; i < w; i++)
            {
                cells[j * w + i] = (float)z(box[0] + (i + 0.5) * 0.4, box[3] - (j + 0.5) * 0.4);
            }
        }
        return SiteFetcherTests.Tiff(w, h, box[0], box[3], cells);
    }

    // Danmarks Adresseregister: two house numbers on Prøvevej; BBR: the numbers of the lot's two buildings.
    private static HttpResponseMessage? GraphQl(FakeServices.Call c) => c.Connection switch
    {
        "DAR_Adressepunkt" => Graph("DAR_Adressepunkt",
            [new { id_lokalId = "ap-1", position = new { wkt = "POINT(110 215)" } }, new { id_lokalId = "ap-12", position = new { wkt = "POINT(128 210.25)" } }]),
        "DAR_Husnummer" => Graph("DAR_Husnummer",
        [
            new { husnummertekst = "1", adgangspunkt = "ap-1", navngivenVej = "v-1", geoDanmarkBygning = "b1" },
            new { husnummertekst = "12", adgangspunkt = "ap-12", navngivenVej = "v-1", geoDanmarkBygning = "n1" },
        ]),
        "DAR_NavngivenVej" => Graph("DAR_NavngivenVej",
            [new { id_lokalId = "v-1", vejnavn = "Prøvevej", vejnavnebeliggenhed_vejnavnelinje = new { wkt = "LINESTRING(90 193.5, 150 193.5)" } }]),
        "BBR_Bygning" => Ok(JsonSerializer.Serialize(new
        {
            data = new
            {
                BBR_Bygning = new
                {
                    nodes = new[]
                    {
                        new { id_lokalId = "aaaa0001-0000-0000-0000-000000000001", byg007Bygningsnummer = 1 },
                        new { id_lokalId = "aaaa0002-0000-0000-0000-000000000002", byg007Bygningsnummer = 2 },
                    },
                },
            },
        })),
        _ => null,
    };

    private static HttpResponseMessage? Answer(FakeServices.Call c) => c.Url.Host switch
    {
        "wfs.datafordeler.dk" => Wfs.TryGetValue(c.Param("typeNames")!, out var gml) ? Ok(gml) : null,
        "wcs.datafordeler.dk" => Ok(Heights(c)),
        "graphql.datafordeler.dk" => GraphQl(c),
        _ => null,
    };

    // Progress<T> reports on the thread pool, later: these are heard as they are said.
    private sealed class Heard : IProgress<string>
    {
        public readonly List<string> Steps = [];

        public void Report(string value) => Steps.Add(value);
    }

    [Fact]
    public async Task Fetch_from_made_up_answers_gives_the_terrain_the_layers_and_the_drawing()
    {
        var network = new FakeServices(Answer);
        var heard = new Heard();
        var before = DateTime.UtcNow.AddSeconds(-1);
        var site = await network.Fetcher(Key).Fetch(X, Y, Look, progress: heard);

        Assert.Equal([Strings.Fetch_StepLot, Strings.Fetch_StepSurroundings, Strings.Fetch_StepSiteplan], heard.Steps);
        Assert.Empty(site.Context.MissingLayers());
        Assert.Empty(site.SkippedLayers);

        // What was asked: the lot at the address point, every layer over the surroundings' window, the terrain and the
        // surface on the same cells, the addresses and the lot's buildings' numbers.
        Assert.Equal(Calls, network.Sent.Where(c => c.Method == HttpMethod.Get).Select(c => c.Url.ToString()).Order(StringComparer.Ordinal));
        Assert.Equal(["BBR_Bygning", "DAR_Adressepunkt", "DAR_Husnummer", "DAR_NavngivenVej"],
            network.Sent.Where(c => c.Method == HttpMethod.Post).Select(c => c.Connection!).Order(StringComparer.Ordinal));

        // The terrain: the lot plus 5 m, out to the model's own 0.4 m cells (94.8-125.2 × 194.8-235.2), mm from the
        // address point, rows from the south.
        var csv = site.Csv.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(76 * 101, csv.Length);
        Assert.Equal("-15000.0,-20000.0,2850.0", csv[0]);
        Assert.Equal("15000.0,20000.0,3850.0", csv[^1]);
        Assert.All(csv, line =>
        {
            var v = line.Split(',').Select(s => double.Parse(s, Inv)).ToArray();
            Assert.Equal(Terrain(X + v[0] / 1000, Y + v[1] / 1000) * 1000, v[2], 0.1);
        });

        // The house's highest ground at its north-east corner; the lot from Matriklen, mm from the address point, unclosed.
        Assert.Equal(3490, site.HouseGroundMm);
        Assert.Equal([new PointMm(-10000, -15000), new PointMm(10000, -15000), new PointMm(10000, 15000), new PointMm(-10000, 15000)], site.LotMm);

        // Every layer as fetched, the lot's buildings with their BBR numbers, the roofs of the two on the lot.
        var kept = SurroundingsJson.Read(site.SurroundingsJson);
        Assert.InRange(kept.FetchedUtc!.Value, before, DateTime.UtcNow);
        Assert.Equal((2, 3, 1, 2, 1, 1, 2, 2, 1, 1), (kept.Lots!.Count, kept.Buildings!.Count, kept.Roads!.Count, kept.Water!.Count,
            kept.Manholes!.Count, kept.Gullies!.Count, kept.Addresses!.Count, kept.Trees!.Count, kept.TreeGroups!.Count, kept.Hedges!.Count));
        Assert.Equal(["1", "2", null], kept.Buildings.Select(b => b.Props.GetValueOrDefault(BbrBuildingNumbers.Key)));
        Assert.Equal(2, kept.Roofs!.Count);
        AssertGolden("synthetic-fetch-surroundings.json", Regex.Replace(Regex.Replace(site.SurroundingsJson,
            "\"fetchedUtc\":\"[^\"]*\"", "\"fetchedUtc\":\"FETCHED\""), "\"writtenBy\":\"[^\"]*\"", "\"writtenBy\":\"JEGA\""));

        // The context buildings from the same calls: all three, the two on the lot its own.
        var context = Context.Parse(site.ContextJson!);
        Assert.Equal([true, true, false], context.Select(b => b.Own));
        Assert.Equal(["AAAA0001-0000-0000-0000-000000000001", "aaaa0002-0000-0000-0000-000000000002", "cccc0003-0000-0000-0000-000000000003"],
            context.Select(b => b.Bbr));
        Assert.Equal(ContextHeights, context.Select(b => (Math.Round(b.Base), Math.Round(b.Top))));

        // The drawing, its date of fetching aside.
        AssertGolden("synthetic-fetch-siteplan.dxf", Regex.Replace(site.Dxf, @"fetched \d\d\.\d\d\.\d{4}", "fetched DATE"));
    }

    [Fact]
    public async Task Fetch_without_the_surface_the_roads_or_the_addresses_goes_on_without_them()
    {
        var network = new FakeServices(c => c.Param("coverage") == "dhm_overflade" || c.Param("typeNames") == "gdk60:Vejkant"
            || c.Connection is { } q && q.StartsWith("DAR_", StringComparison.Ordinal) ? null : Answer(c));
        var site = await network.Fetcher(Key).Fetch(X, Y, Look);

        Assert.Equal([MissingLayer.Surface, MissingLayer.Roads, MissingLayer.Addresses], site.Context.MissingLayers().Select(m => m.Layer));
        // Without the surface no roofs and no context; the terrain, the house's ground and the numbers as always.
        Assert.Null(site.ContextJson);
        var kept = SurroundingsJson.Read(site.SurroundingsJson);
        Assert.Empty(kept.Roofs!);
        Assert.Empty(kept.Roads!);
        Assert.Empty(kept.Addresses!);
        Assert.Equal(3490, site.HouseGroundMm);
        Assert.Equal(["1", "2", null], kept.Buildings!.Select(b => b.Props.GetValueOrDefault(BbrBuildingNumbers.Key)));
    }

    // What the receipt after Load from Address says beside a layer left out: the reason the hub kept for it.
    [Fact]
    public async Task Fetch_gives_the_reason_for_each_part_left_out()
    {
        var network = new FakeServices(c => c.Param("coverage") == "dhm_overflade" || c.Param("typeNames") == "gdk60:Vejkant" ? null : Answer(c));
        var site = await network.Fetcher(Key).Fetch(X, Y, Look);

        var roads = $"{Texts.Fill(Strings.Fetch_Http, Texts.Fill(Strings.Fetch_MapData, "roads"), 404)}. {FetchAdvice.Changed}";
        var missing = site.Context.MissingLayers().ToDictionary(m => m.Layer, m => m.Why);
        Assert.Equal([MissingLayer.Surface, MissingLayer.Roads], missing.Keys);
        Assert.Equal(roads, missing[MissingLayer.Roads]);
        Assert.Equal(site.Context.Missing["surface"], missing[MissingLayer.Surface]);
        Assert.NotNull(missing[MissingLayer.Surface]);
    }

    [Fact]
    public async Task Fetch_and_FetchContext_without_a_key_ask_nothing()
    {
        var network = new FakeServices(Answer);
        var fetcher = network.Fetcher("");

        var e = await Assert.ThrowsAsync<FetchException>(() => fetcher.Fetch(X, Y, Look));
        Assert.Equal(Strings.Fetch_NoKey, e.Message);
        e = await Assert.ThrowsAsync<FetchException>(() => fetcher.FetchContext(X, Y, [new(-10000, -15000), new(10000, -15000), new(10000, 15000)]));
        Assert.Equal(Strings.Fetch_NoKey, e.Message);
        Assert.Empty(network.Sent);
    }

    // The GETs Fetch makes, in order of their URL: the height model over the lot plus 40 m (250 × 275 cells), the
    // layers over the lot plus 50 m, the lot over 2 m round the address point.
    private static readonly string[] Calls =
    [
        DhmUrl("dhm_overflade"), DhmUrl("dhm_terraen"),
        WfsUrl(GeoDanmark, "%28gdk60%3ASoe%29%28gdk60%3ABassin%29%28gdk60%3AVandloebsmidte%29%28gdk60%3AVandloebskant%29%28gdk60%3AAfvandingsgroeft%29%28gdk60%3AVaadomraade%29%28gdk60%3AKyst%29"),
        WfsUrl(GeoDanmark, "%28gdk60%3ATraegruppe%29%28gdk60%3ASkov%29"),
        WfsUrl(GeoDanmark, "gdk60%3ABroenddaeksel"), WfsUrl(GeoDanmark, "gdk60%3ABygning"), WfsUrl(GeoDanmark, "gdk60%3AHegn"),
        WfsUrl(GeoDanmark, "gdk60%3ANedloebsrist"), WfsUrl(GeoDanmark, "gdk60%3ATrae"), WfsUrl(GeoDanmark, "gdk60%3AVejkant"),
        WfsUrl(Matriklen, "mat%3AJordstykke_Gaeldende", "108.00%2C213.00%2C112.00%2C217.00"),
        WfsUrl(Matriklen, "mat%3AJordstykke_Gaeldende"),
    ];

    private const string GeoDanmark = "GEODANMARKVEKTOR/GeoDanmark60_NOHIST_GML3";
    private const string Matriklen = "MATRIKLEN2/MatGaeldendeOgForeloebigWFS";

    private static string WfsUrl(string service, string typeNames, string bbox = "50.00%2C150.00%2C170.00%2C280.00") =>
        $"https://wfs.datafordeler.dk/{service}/1.0.0/WFS?service=WFS&version=2.0.0&request=GetFeature&typeNames={typeNames}"
        + $"&bbox={bbox}%2Curn%3Aogc%3Adef%3Acrs%3AEPSG%3A%3A25832&apiKey={Key}";

    private static string DhmUrl(string coverage) =>
        $"https://wcs.datafordeler.dk/DHMNEDBOER/dhm_wcs/1.0.0/WCS?service=WCS&version=1.0.0&request=GetCoverage&coverage={coverage}"
        + $"&crs=EPSG:25832&bbox=60.00,160.00,160.00,270.00&width=250&height=275&format=GTiff&apiKey={Key}";

    // Each context building's ground (the lowest terrain at its corners) and top (the surface's 90th percentile), mm DVR90.
    private static readonly (double, double)[] ContextHeights = [(3070, 9406), (3250, 6474), (3550, 11814)];

    internal static readonly SiteAddress Skagen = new("Brøndumsvej 4, 9990 Skagen", 595128.91, 6399156.18, null);

    // Plandata and the registers as they answered for Skagens Museum (Data/skagens-museum-*.json).
    internal static FakeServices SkagensMuseum()
    {
        var data = Path.Combine(AppContext.BaseDirectory, "Data");
        var registers = Directory.GetFiles(data, "skagens-museum-*.json")
            .Where(f => Regex.IsMatch(Path.GetFileName(f), "^skagens-museum-(dar|bbr|mat)-"))
            .ToDictionary(f => Path.GetFileNameWithoutExtension(f)["skagens-museum-".Length..],
                f => new Queue<string>(JsonDocument.Parse(File.ReadAllText(f)).RootElement.EnumerateArray().Select(a => a.GetRawText())));
        string[] plans = ["zone", "ramme", "lokalplan", "delomraade"];
        return new FakeServices(c =>
        {
            if (c.Method == HttpMethod.Get)
            {
                var at = Plandata.Layers.ToList().FindIndex(l => Plandata.What(c.Url.ToString()) == l.What);
                return Ok(at < 0 ? "{\"type\":\"FeatureCollection\",\"features\":[]}" : DataText($"skagens-museum-plandata-{plans[at]}.json"));
            }
            var entity = c.Connection!;
            lock (registers)
            {
                return Ok("{\"data\":" + registers[entity.Split('_')[0].ToLowerInvariant() + "-" + entity[(entity.IndexOf('_') + 1)..].ToLowerInvariant()].Dequeue() + "}");
            }
        });
    }

    [Fact]
    public async Task FetchFacts_from_Skagens_Museum_s_recorded_answers()
    {
        var network = SkagensMuseum();
        var log = new List<string>();
        var facts = await network.Fetcher(Key).FetchFacts(Skagen, log.Add);

        Assert.Empty(log);
        Assert.True(facts.Planning.IsOk, facts.Planning.Part.Why);
        Assert.True(facts.PlanExtras.IsOk, facts.PlanExtras.Part.Why);
        var property = facts.Property;
        Assert.True(property.HouseNumber.IsOk, property.HouseNumber.Part.Why);
        Assert.Equal("0a3f509b-83b4-32b8-e044-0003ba298018", property.HouseNumber.Value);
        Assert.Equal(("225", 5858.0, "Skagen Bygrunde"), (property.Lot.Value!.Parcels[0].Number, property.Lot.Value.AreaM2, property.Ejerlav.Value));
        Assert.Equal([1, 2, 3, 5, 7, 9], property.Buildings.Value!.Select(b => b.Number ?? 0));
        // Plandata open and without a key; the registers with it, each on its own URL.
        Assert.All(network.Sent.Where(c => c.Method == HttpMethod.Get), c => Assert.DoesNotContain("apiKey", c.Url.Query));
        Assert.All(network.Sent.Where(c => c.Method == HttpMethod.Post), c =>
            Assert.Matches(@"^https://graphql\.datafordeler\.dk/(DAR/v3|BBR/v3|MAT/v2)\?apiKey=test-key$", c.Url.ToString()));
        Assert.Equal(Plandata.Layers.Count + Plandata.ExtraLayers.Count, network.Sent.Count(c => c.Method == HttpMethod.Get));
    }

    // Plandata's recorded answer gives the museum's lokalplan no plot ratio, so no max.: the line says so, never a
    // ramme's. With a made-up 30 % on the lokalplan the registers' figures are reckoned: the six standing buildings'
    // byg038 and the used attic over matr. 225.
    [Fact]
    public async Task Building_right_of_Skagens_Museum_from_its_recorded_answers()
    {
        var fetched = await SkagensMuseum().Fetcher(Key).FetchFacts(Skagen);
        var facts = SiteFactsFetch.Facts(fetched, Skagen, null);
        var da = CultureInfo.GetCultureInfo("da-DK");
        Assert.StartsWith("kan ikke regnes: lokalplan SKA.C.03.07.01 har ingen bebyggelsesprocent i Plandata.dk – se lokalplanens pdf",
            SiteSheetBuilder.Build(facts, (_, _, _) => null, da).Overview.Facts.Single(l => l.Label == "Byggeret").Text);

        var plans = facts.Planning.Value!;
        var framed = facts with
        {
            Planning = SitePart<SitePlanning>.Ok(plans with { LocalPlans = [plans.LocalPlans.Single() with { MaxPlotRatio = 30 }] }),
        };
        var r = BuildingRight.Reckon(framed, da);
        // Buildings 1, 2, 3, 5, 7: 911 + 166 + 30 + 1411 + 80 m²; building 9, an udhus without byg038, its 21 m² built
        // area; attic 414 + 12 on building 1 and 20 on building 7, whose −19 m² row counts 0.
        Assert.Equal((BuildingRightGap.None, 2598.0, 446.0, 21.0, 5858.0), (r.Gap, r.FloorAreaM2, r.AtticM2, r.SecondaryBuiltM2, r.LotAreaM2));
        // The basements of 167 and 573 m² are low all through (eta022 = eta020): none of them counts.
        Assert.Equal((0.0, 740.0), (r.BasementM2, r.BasementLowM2));
        var sheet = SiteSheetBuilder.Build(framed, (_, _, _) => null, da);
        Assert.Equal("bebygget ca. 52 % (heraf 446 m² udnyttet tagetage), over planens maks. 30 % med ca. 1.308 m² etageareal",
            sheet.Overview.Facts.Single(l => l.Label == "Byggeret").Text);
        var buildings = sheet.Sections.Single(s => s.Title == "Bygninger").Lines;
        Assert.Contains(buildings, l => l.Label == "Kælder, tæller ikke" && l.Text == "740 m² med loft under 1,25 m over terræn (BR18 § 455, stk. 3, nr. 1)");
        Assert.Contains(buildings, l => l.Text.EndsWith(", kælder 573 m² med loft under 1,25 m over terræn"));
        Assert.Contains(buildings, l => l.Text == "BBR har en etage med negativt areal (−19 m²); den er ikke talt med. Tjek BBR med kommunen.");
    }

    // The height model over Fetch's box (60-160 × 160-270, 250 × 275 cells), as the fake's answer gives it.
    private static Dtm Grid(Func<double, double, double> z)
    {
        var cells = new float[250 * 275];
        for (var j = 0; j < 275; j++)
        {
            for (var i = 0; i < 250; i++)
            {
                cells[j * 250 + i] = (float)z(60 + (i + 0.5) * 0.4, 270 - (j + 0.5) * 0.4);
            }
        }
        return new Dtm(60, 270, 0.4, 0.4, 250, 275, cells);
    }

    // What Fetch fetches from the made-up answers, put together here instead: drawn, it is Fetch's drawing to the byte.
    [Fact]
    public void The_site_plan_is_drawn_from_a_site_put_together_without_the_network()
    {
        List<Feature> Layer(string type) => Gml.Read(Wfs[type]);
        var lots = Layer("mat:Jordstykke_Gaeldende");
        var lot = lots[0].Rings[0];
        var (dtm, dsm) = (Grid(Terrain), Grid(Surface));
        var buildings = Layer("gdk60:Bygning").Select((b, i) => i < 2 ? b with { Props = new(b.Props) { [BbrBuildingNumbers.Key] = $"{i + 1}" } } : b).ToList();
        var lotRings = lots[0].Rings;
        List<List<PointM>> street = [[new(90, 193.5), new(150, 193.5)]];
        var site = new SiteContext(X, Y, lot, DateTime.UtcNow)
        {
            Reach = 50, HeightBox = (60, 160, 160, 270), Lots = lots, Buildings = buildings, Roads = Layer("gdk60:Vejkant"),
            Water = Gml.Read(Wfs.Single(w => w.Key.StartsWith("(gdk60:Soe)", StringComparison.Ordinal)).Value),
            Manholes = Layer("gdk60:Broenddaeksel"), Gullies = Layer("gdk60:Nedloebsrist"),
            Addresses = [new("1", "Prøvevej", 110, 215, "b1", street), new("12", "Prøvevej", 128, 210.25, "n1", street)],
            Trees = Layer("gdk60:Trae"), TreeGroups = Layer("(gdk60:Traegruppe)(gdk60:Skov)"), Hedges = Layer("gdk60:Hegn"),
            Terrain = dtm, Surface = dsm, Roofs = BuildingHeights.Roofs(buildings, lotRings, dtm, dsm),
        };

        var made = SiteFetcher.Make(site, Config.Current.Siteplan.MarginM, Look);

        Assert.Equal(76 * 101, made.Csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
        Assert.Equal(3490, made.HouseGroundMm);
        Assert.Equal([true, true, false], Context.Parse(made.ContextJson!).Select(b => b.Own));
        AssertGolden("synthetic-fetch-surroundings.json", Regex.Replace(Regex.Replace(made.SurroundingsJson,
            "\"fetchedUtc\":\"[^\"]*\"", "\"fetchedUtc\":\"FETCHED\""), "\"writtenBy\":\"[^\"]*\"", "\"writtenBy\":\"JEGA\""));
        AssertGolden("synthetic-fetch-siteplan.dxf", Regex.Replace(made.Dxf, @"fetched \d\d\.\d\d\.\d{4}", "fetched DATE"));
    }

    // A layer as text to compare: each ring's points and the props, in order.
    private static string Shape(List<Feature>? features) => features is null ? "none" : string.Join("\n", features.Select(f =>
        string.Join(" | ", f.Rings.Select(r => string.Join(" ", r.Select(p => string.Create(Inv, $"{p.X:0.###},{p.Y:0.###}")))))
        + " " + string.Join(",", f.Props.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}={p.Value}"))));

    // Get, what the model keeps of it (Make, the facts' JSON), and that read back: the same lot, layers, buildings with
    // their numbers, roofs, terrain (the CSV's part) and facts.
    [Fact]
    public async Task A_site_read_back_from_what_is_kept_is_the_site_fetched()
    {
        var got = await new FakeServices(Answer).Fetcher(Key).Hub.Get(new SiteRequest(X, Y, SiteParts.Layers | SiteParts.Addresses
            | SiteParts.Terrain | SiteParts.Surface | SiteParts.BuildingNumbers));
        var kept = SiteFetcher.Make(got, Config.Current.Siteplan.MarginM, Look);
        var facts = await SkagensMuseum().Fetcher(Key).FetchFacts(Skagen);

        var read = SiteContext.FromStored(X, Y, Stored(kept.SurroundingsJson, kept.Csv, kept.ContextJson, facts.ToJson()));

        Assert.Empty(read.Missing);
        Assert.Equal((got.X, got.Y, got.Reach, got.FetchedUtc), (read.X, read.Y, read.Reach, read.FetchedUtc));
        Assert.Equal(got.Lot, read.Lot);
        Assert.Equal(["1", "2", null], read.Buildings!.Select(b => b.Props.GetValueOrDefault(BbrBuildingNumbers.Key)));
        Assert.All(new (List<Feature>?, List<Feature>?)[]
        {
            (got.Lots, read.Lots), (got.Buildings, read.Buildings), (got.Roads, read.Roads), (got.Water, read.Water),
            (got.Manholes, read.Manholes), (got.Gullies, read.Gullies), (got.Trees, read.Trees), (got.TreeGroups, read.TreeGroups),
            (got.Hedges, read.Hedges),
        }, p => Assert.Equal(Shape(p.Item1), Shape(p.Item2)));
        static string Number(HouseNumber a) => string.Create(Inv, $"{a.Number} {a.Street} {a.X},{a.Y} {a.BuildingId} {a.StreetLine.Sum(l => l.Count)}");
        Assert.Equal(got.Addresses!.Select(Number), read.Addresses!.Select(Number));
        Assert.Equal(got.Roofs, read.Roofs);

        var (minX, minY, maxX, maxY) = Geometry.Bounds(got.Lot!);
        var cut = got.Terrain!.Crop(HeightCells.Snap(minX, minY, maxX, maxY, Config.Current.Fetch.TerrainMarginM, got.Cell));
        var terrain = read.Terrain!;
        Assert.Equal((cut.W, cut.H, cut.Dx), (terrain.W, terrain.H, terrain.Dx));
        Assert.Equal(cut.X0, terrain.X0, 6);
        Assert.Equal(cut.Y0, terrain.Y0, 6);
        Assert.All(Enumerable.Range(0, cut.Z.Length), i => Assert.Equal(cut.Z[i], terrain.Z[i], 4));

        Assert.Equal([true, true, false], read.ContextBuildings!.Select(b => b.Own));
        Assert.Equal(facts.ToJson(), read.Facts!.ToJson());
    }

    // What isn't kept, or can't be read, is null with why; the rest is read all the same (Skagens Museum as kept).
    [Fact]
    public void A_site_read_back_without_some_of_it_says_why()
    {
        var surroundings = SurroundingsJson.Read(DataText("skagens-museum-surroundings.json"));
        var (x, y) = (surroundings.X, surroundings.Y);

        var read = SiteContext.FromStored(x, y, Stored(DataText("skagens-museum-surroundings.json"), null, "not a context", "{}"));
        Assert.Equal(surroundings.Lot, read.Lot);
        Assert.Equal(Shape(surroundings.Buildings), Shape(read.Buildings));
        Assert.Equal((null, null, null), (read.Terrain, read.ContextBuildings, read.Facts));
        Assert.Equal([("context", Strings.Context_NotJson), ("facts", SiteContext.NotKept), ("terrain", SiteContext.NotKept)],
            read.Missing.OrderBy(m => m.Key, StringComparer.Ordinal).Select(m => (m.Key, m.Value)));

        var csv = DataText("skagens-museum-terrain.csv");
        read = SiteContext.FromStored(x, y, Stored(null, csv, DataText("skagens-museum-context.json"), null));
        var grid = TerrainGrid.Parse(csv);
        Assert.Equal((null, null), (read.Lot, read.Buildings));
        Assert.Equal((grid.Nx, grid.Ny, grid.Step / 1000), (read.Terrain!.W, read.Terrain.H, read.Cell));
        Assert.Equal(Context.Parse(DataText("skagens-museum-context.json")).Count, read.ContextBuildings!.Count);
        Assert.Equal(SiteContext.NotKept, read.Missing["surroundings"]);
        Assert.Equal(["facts", "surroundings"], read.Missing.Keys.Order(StringComparer.Ordinal));

        // Bytes that can't be read say so, as text that can't be.
        read = SiteContext.FromStored(x, y, new StoredSite(null, new([1, 2, 3]), new([1, 2, 3]), new([1, 2, 3])));
        Assert.Equal((Strings.Grid_Damaged, Strings.Stored_Damaged, Strings.Stored_Damaged), (read.Missing["terrain"], read.Missing["context"], read.Missing["facts"]));
    }

    [Fact]
    public async Task A_part_that_fails_is_left_out_with_its_reason_said_once_in_the_log()
    {
        var network = new FakeServices(c => c.Param("typeNames") == "gdk60:Vejkant" ? null : Answer(c));
        var log = new List<string>();
        SiteContext site;
        using (Log.Capture(log.Add))
        {
            site = await network.Fetcher(Key).Hub.Get(new SiteRequest(X, Y, SiteParts.Layers | SiteParts.Terrain));
        }

        Assert.Null(site.Roads);
        Assert.NotNull(site.Buildings);
        var (part, why) = Assert.Single(site.Missing);
        var what = Texts.Fill(Strings.Fetch_MapData, "roads");
        Assert.Equal(("roads", $"{Texts.Fill(Strings.Fetch_Http, what, 404)}. {FetchAdvice.Changed}"), (part, why));
        var line = Assert.Single(log, l => l.Contains("msg=\"part missing\"", StringComparison.Ordinal));
        Assert.EndsWith($" part=roads why=\"{why}\" what=\"{what}\" status=404 noAnswer=false", line);
        Assert.Matches("^time=\\S+Z level=warn msg=\"part missing\" ", line);
    }

    // The whole fetch as one step beside the calls' own lines: how long, how many parts were asked and how many are missing.
    [Fact]
    public async Task The_fetch_is_logged_as_one_step_with_the_parts_asked_and_missing()
    {
        var network = new FakeServices(c => c.Param("typeNames") == "gdk60:Vejkant" ? null : Answer(c));
        var log = new List<string>();
        using (Log.Capture(log.Add))
        {
            await network.Fetcher(Key).Hub.Get(new SiteRequest(X, Y, SiteParts.Layers | SiteParts.Terrain));
        }

        Assert.Matches("^time=\\S+Z level=info msg=step step=fetch ms=\\d+ what=site parts=2 missing=1$", Assert.Single(log, l => l.Contains("step=fetch", StringComparison.Ordinal)));
    }

    // A required part that fails: the step says so, and Get still throws it.
    [Fact]
    public async Task A_fetch_that_fails_is_a_failed_step()
    {
        var network = new FakeServices(c => c.Url.Host == "wcs.datafordeler.dk" ? null : Answer(c));
        var log = new List<string>();
        using (Log.Capture(log.Add))
        {
            await Assert.ThrowsAsync<FetchException>(() => network.Fetcher(Key).Hub.Get(new SiteRequest(X, Y, SiteParts.Layers | SiteParts.Terrain)));
        }

        Assert.Matches("level=warn msg=step step=fetch ms=\\d+ what=site parts=2 failed=true type=FetchException ", Assert.Single(log, l => l.Contains("step=fetch", StringComparison.Ordinal)));
    }

    // "Test key": a service that refuses is said on its line and once in the log, where it is swallowed.
    [Fact]
    public async Task Test_key_logs_a_service_that_refuses()
    {
        var network = new FakeServices(c => c.Url.Host == "wfs.datafordeler.dk" ? new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden) : Answer(c));
        var log = new List<string>();
        List<(string Service, string? Problem, string? Via)> answers;
        using (Log.Capture(log.Add))
        {
            answers = await network.Fetcher(Key).Test();
        }
        Assert.NotNull(answers.Single(a => a.Service == Strings.Fetch_TestMapData).Problem);
        // One line for each service that failed (the fake answers no address search either).
        Assert.Equal(answers.Count(a => a.Problem is not null), log.Count(l => l.Contains("where=\"Test key\"", StringComparison.Ordinal)));
    }

    // BBR slower than the numbers' wait, or down: the plan goes on without them, with the reason, said once.
    [Fact]
    public async Task Building_numbers_that_fail_are_left_out_with_their_reason()
    {
        var network = new FakeServices(c => c.Connection == "BBR_Bygning" ? new HttpResponseMessage(System.Net.HttpStatusCode.Forbidden) : Answer(c));
        var log = new List<string>();
        SiteContext site;
        using (Log.Capture(log.Add))
        {
            site = await network.Fetcher(Key).Hub.Get(new SiteRequest(X, Y, SiteParts.Layers | SiteParts.Terrain | SiteParts.BuildingNumbers));
        }

        Assert.All(site.Buildings!, b => Assert.False(b.Props.ContainsKey(BbrBuildingNumbers.Key)));
        Assert.Equal($"{Texts.Fill(Strings.Fetch_KeyRefused, Datafordeler.What("BBR_Bygning"), 403)}. {FetchAdvice.Key}", site.Missing["buildingNumbers"]);
        Assert.Matches("part=buildingNumbers .* status=403", Assert.Single(log, l => l.Contains("msg=\"part missing\"", StringComparison.Ordinal)));
    }

    // The numbers need only the lots and the buildings: they are asked while the height model is still coming.
    [Fact]
    public async Task The_building_numbers_are_asked_without_waiting_for_the_height_model()
    {
        var asked = new ManualResetEventSlim();
        var numbersFirst = false;
        var network = new FakeServices(c =>
        {
            if (c.Connection == "BBR_Bygning")
            {
                asked.Set();
            }
            else if (c.Url.Host == "wcs.datafordeler.dk")
            {
                numbersFirst |= asked.Wait(TimeSpan.FromSeconds(5));
            }
            return Answer(c);
        });
        var site = await network.Fetcher(Key).Hub.Get(new SiteRequest(X, Y, SiteParts.Layers | SiteParts.Terrain | SiteParts.BuildingNumbers));

        Assert.True(numbersFirst);
        Assert.Equal(["1", "2", null], site.Buildings!.Select(b => b.Props.GetValueOrDefault(BbrBuildingNumbers.Key)));
    }

    // Every entry point's calls reach the one network the fetcher was given, with its key: a part or a lookup on a
    // client of its own (on ServiceHttp.Shared, or another key) would be missing here, or without the key.
    [Fact]
    public async Task Every_part_and_lookup_goes_through_the_network_and_key_the_fetcher_was_given()
    {
        // Adressevælger failing with a status that keeps the search with it (429), not the register.
        var network = new FakeServices(c => c.Url.Host == "adressevaelger.dk" ? new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests) : Answer(c));
        var fetcher = network.Fetcher(Key);
        async Task<List<string>> Asked(Func<Task> call)
        {
            var before = network.Sent.Count;
            try
            {
                await call();
            }
            catch (FetchException)
            {
                // Only where the calls went counts here, not what came back.
            }
            return [.. network.Sent.Skip(before).Select(c => c.Connection ?? c.Param("typeNames") ?? c.Param("coverage") ?? c.Url.Host)
                .Distinct().Order(StringComparer.Ordinal)];
        }

        Assert.Equal([.. Wfs.Keys.Concat(["BBR_Bygning", "DAR_Adressepunkt", "DAR_Husnummer", "DAR_NavngivenVej", "dhm_overflade", "dhm_terraen"])
            .Order(StringComparer.Ordinal)], await Asked(() => fetcher.Fetch(X, Y, Look)));
        Assert.Equal(["dhm_overflade", "dhm_terraen", "gdk60:Bygning"],
            await Asked(() => fetcher.FetchContext(X, Y, [new(-10000, -15000), new(10000, -15000), new(10000, 15000), new(-10000, 15000)])));
        Assert.Equal(["mat:Jordstykke_Gaeldende"], await Asked(() => fetcher.ParcelAt(X, Y)));
        Assert.Equal(["DAR_Adressepunkt", "DAR_Husnummer", "DAR_NavngivenVej"], await Asked(() => fetcher.Addresses((100, 200, 120, 230))));
        Assert.Equal(["BBR_Bygning"], await Asked(() => fetcher.Graph(Sources.Bbr, "{ BBR_Bygning(first: 1) { nodes { id_lokalId } } }", "BBR")));
        Assert.Equal(["adressevaelger.dk"], await Asked(() => fetcher.SearchAddress("Prøvevej 1")));
        var before = network.Sent.Count;
        await fetcher.FetchFacts(new SiteAddress("Prøvevej 1, 9999 Prøveby", X, Y, null));
        var facts = network.Sent.Skip(before).ToList();
        Assert.Equal(Plandata.Layers.Count + Plandata.ExtraLayers.Count, facts.Count(c => c.Url.Host == "geoserver.plandata.dk"));
        Assert.Contains(facts, c => c.Url.Host == "graphql.datafordeler.dk");

        Assert.All(network.Sent.Where(c => c.Url.Host.EndsWith("datafordeler.dk", StringComparison.Ordinal)),
            c => Assert.Contains($"apiKey={Key}", c.Url.Query));
    }

    // The first layer's call cancels: every part stops with it, none is left out as if it had failed, and the building
    // numbers, which wait for the lots and the buildings, never start.
    [Fact]
    public async Task Cancelling_stops_every_part()
    {
        using var cancel = new CancellationTokenSource();
        var network = new FakeServices(c =>
        {
            if (c.Param("typeNames") == "mat:Jordstykke_Gaeldende" && c.Param("bbox")!.StartsWith("50.00", StringComparison.Ordinal))
            {
                cancel.Cancel();
            }
            cancel.Token.ThrowIfCancellationRequested();
            return Answer(c);
        });
        var request = new SiteRequest(X, Y, SiteParts.Layers | SiteParts.Addresses | SiteParts.Terrain | SiteParts.Surface | SiteParts.BuildingNumbers);

        var log = new List<string>();
        using (Log.Capture(log.Add))
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => network.Fetcher(Key).Hub.Get(request, cancel.Token));
        }
        Assert.DoesNotContain(network.Sent, c => c.Connection == "BBR_Bygning");
        Assert.DoesNotContain(log, l => l.Contains("part missing", StringComparison.Ordinal));
    }

    // Until the call is cancelled; then $cancelled hears it.
    private static async Task<HttpResponseMessage?> Never(TaskCompletionSource cancelled, CancellationToken ct)
    {
        try
        {
            await Task.Delay(Timeout.Infinite, ct);
            return null;
        }
        catch (OperationCanceledException)
        {
            cancelled.TrySetResult();
            throw;
        }
    }

    // The terrain refused at once, the roads never answering: Get stops the roads and throws the terrain's failure,
    // without waiting for them, and nothing is left out as if it had failed.
    [Fact]
    public async Task A_required_part_that_fails_stops_the_others_and_is_what_is_thrown()
    {
        var roadsStopped = new TaskCompletionSource();
        var network = new FakeServices((c, ct) => c.Url.Host == "wcs.datafordeler.dk" ? Task.FromResult<HttpResponseMessage?>(new(System.Net.HttpStatusCode.Forbidden))
            : c.Param("typeNames") == "gdk60:Vejkant" ? Never(roadsStopped, ct)
            : Task.FromResult(Answer(c)));
        var log = new List<string>();
        Task<SiteContext> get;
        using (Log.Capture(log.Add))
        {
            get = network.Fetcher(Key).Hub.Get(new SiteRequest(X, Y, SiteParts.Layers | SiteParts.Terrain | SiteParts.BuildingNumbers));
            Assert.Same(get, await Task.WhenAny(get, Task.Delay(TimeSpan.FromSeconds(10))));
        }

        var e = await Assert.ThrowsAsync<FetchException>(() => get);
        Assert.Equal(403, e.Status);
        Assert.True(roadsStopped.Task.IsCompleted);
        Assert.DoesNotContain(log, l => l.Contains("part missing", StringComparison.Ordinal));
    }

    // BBR not answering within the numbers' wait: the plan goes on without them, its reason the wait, not a cancel.
    [Fact]
    public async Task Building_numbers_slower_than_their_wait_are_left_out_and_the_rest_goes_on()
    {
        var numbersStopped = new TaskCompletionSource();
        var network = new FakeServices((c, ct) => c.Connection == "BBR_Bygning" ? Never(numbersStopped, ct) : Task.FromResult(Answer(c)));
        var fetcher = network.Fetcher(Key);
        var wait = TimeSpan.FromMilliseconds(200);
        fetcher.Hub.BuildingNumbersTimeout = wait;
        var log = new List<string>();
        SiteContext site;
        using (Log.Capture(log.Add))
        {
            site = await fetcher.Hub.Get(new SiteRequest(X, Y, SiteParts.Layers | SiteParts.Terrain | SiteParts.BuildingNumbers));
        }

        Assert.True(numbersStopped.Task.IsCompleted);
        Assert.Equal(3, site.Buildings!.Count);
        Assert.All(site.Buildings, b => Assert.False(b.Props.ContainsKey(BbrBuildingNumbers.Key)));
        var what = Datafordeler.What("BBR_Bygning");
        Assert.Equal($"{Texts.Fill(Strings.Fetch_NoAnswer, what)}. {FetchAdvice.Again}", Assert.Single(site.Missing).Value);
        Assert.Matches("part=buildingNumbers .*detail=\"not within 0.2 s\"",
            Assert.Single(log, l => l.Contains("msg=\"part missing\"", StringComparison.Ordinal)));
    }

    // The lot that can't be had stops the facts asked beside it.
    [Fact]
    public async Task The_lot_that_fails_stops_the_facts_and_is_what_is_thrown()
    {
        var factsStopped = new TaskCompletionSource();
        var network = new FakeServices((c, ct) => c.Url.Host == "wfs.datafordeler.dk" ? Task.FromResult<HttpResponseMessage?>(new(System.Net.HttpStatusCode.Forbidden))
            : Never(factsStopped, ct));
        var address = new SiteAddress("Prøvevej 1, 9999 Prøveby", X, Y, null);
        var get = network.Fetcher(Key).Hub.Get(new SiteRequest(X, Y, SiteParts.Facts | SiteParts.Terrain) { Address = address });

        Assert.Same(get, await Task.WhenAny(get, Task.Delay(TimeSpan.FromSeconds(10))));
        Assert.Equal(403, (await Assert.ThrowsAsync<FetchException>(() => get)).Status);
        Assert.Same(factsStopped.Task, await Task.WhenAny(factsStopped.Task, Task.Delay(TimeSpan.FromSeconds(10))));
    }
}
