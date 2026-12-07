using System.Text.Json;
using Jega.Core.Resources;
using static Jega.Core.Tests.FakeServices;
using static Jega.Core.Texts;

namespace Jega.Core.Tests;

// The exact GraphQL SiteFetcher sends to Datafordeleren (text, paging, "in" lists in parts), so moving it elsewhere
// can be shown to send the same. No network: the answers are made up here.
public class DatafordelerQueryTests
{
    private const string Key = "test-key";
    private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

    private static string Ids(IEnumerable<string> ids) => "[" + string.Join(",", ids.Select(i => $"\"{i}\"")) + "]";

    // Each call a POST of {"query": …} to the register's URL with the key; returns the queries, normalised.
    private static List<string> Queries(FakeServices network, string service)
    {
        Assert.All(network.Sent, c =>
        {
            Assert.Equal(HttpMethod.Post, c.Method);
            Assert.Equal($"https://graphql.datafordeler.dk/{service}?apiKey={Key}", c.Url.ToString());
            using var body = JsonDocument.Parse(c.Body!);
            Assert.Equal(["query"], body.RootElement.EnumerateObject().Select(p => p.Name));
        });
        return [.. network.Sent.Select(c => Normal(c.Query!))];
    }

    // Now is asked once per lookup: both times in every query, and every query of it, the same.
    private static void OneTime(FakeServices network) =>
        Assert.Single(network.Sent.SelectMany(c => Times(c.Query!)).Distinct());

    [Fact]
    public async Task RegisterPoint_asks_the_house_number_then_its_address_point()
    {
        var network = new FakeServices(c => c.Connection switch
        {
            "DAR_Husnummer" => Graph("DAR_Husnummer", [new { adgangsadressebetegnelse = "Prøvevej 1, 9999 Prøveby", adgangspunkt = "ap-1" }]),
            "DAR_Adressepunkt" => Graph("DAR_Adressepunkt", [new { position = new { wkt = "POINT(110.5 215.25)" } }]),
            _ => null,
        });
        var point = await network.Fetcher(Key).Hub.Addresses.RegisterPoint("h-1", default);
        Assert.Equal(("Prøvevej 1, 9999 Prøveby", 110.5, 215.25), point);
        Assert.Equal(
        [
            Normal("""
                { DAR_Husnummer(where: { id_lokalId: { eq: "h-1" } }, virkningstid: "NOW", registreringstid: "NOW", first: 1000)
                  { pageInfo { hasNextPage endCursor } nodes { adgangsadressebetegnelse adgangspunkt } } }
                """),
            Normal("""
                { DAR_Adressepunkt(where: { id_lokalId: { eq: "ap-1" } }, virkningstid: "NOW", registreringstid: "NOW", first: 1000)
                  { pageInfo { hasNextPage endCursor } nodes { position { wkt } } } }
                """),
        ], Queries(network, Sources.Dar));
        Assert.All(network.Sent, c => Assert.Single(Times(c.Query!).Distinct()));
    }

    [Fact]
    public async Task SearchRegister_asks_100_per_prefix_and_never_a_second_page()
    {
        const string text = "Prøvevej 1";
        const string id = "00000000-0000-0000-0000-000000000001";
        var network = new FakeServices(c => Graph("DAR_Husnummer",
            [new { id_lokalId = id, husnummertekst = "1", adgangsadressebetegnelse = "Prøvevej 1, 9999 Prøveby" }], next: "more"));
        var found = await network.Fetcher(Key).Hub.Addresses.SearchRegister(text, default);
        Assert.Equal([new AddressSearch.Suggestion("Prøvevej 1, 9999 Prøveby", id)], found);
        // The prefix as JSON writes it: the service gets "ø" as ø.
        var prefixes = AddressSearch.Register(text).Prefixes;
        Assert.NotEmpty(prefixes);
        Assert.Equal(prefixes.Select(p => Normal($$"""
            { DAR_Husnummer(where: { adgangsadressebetegnelse: { startsWith: "{{p.Replace("ø", "\\u00F8")}}" }, status: { eq: "3" } },
              virkningstid: "NOW", registreringstid: "NOW", first: 100)
              { pageInfo { hasNextPage endCursor } nodes { id_lokalId husnummertekst adgangsadressebetegnelse } } }
            """)), Queries(network, Sources.Dar));
    }

    // 150 address points over two pages, so the house numbers and the streets each go in two "in" lists (100 + 50).
    [Fact]
    public async Task Addresses_pages_the_points_and_asks_numbers_and_streets_100_at_a_time()
    {
        var points = Enumerable.Range(0, 150).Select(i => $"p{i:000}").ToList();
        var streets = Enumerable.Range(0, 150).Select(i => $"v{i:000}").ToList();
        static object Point(string p) => new { id_lokalId = p, position = new { wkt = string.Create(Inv, $"POINT({100 + int.Parse(p[1..]) * 0.1:0.0} 210)") } };
        var network = new FakeServices(c =>
        {
            var query = c.Query!;
            var asked = System.Text.RegularExpressions.Regex.Match(query, @"in: (\[[^\]]*\])") is { Success: true } m
                ? JsonSerializer.Deserialize<List<string>>(m.Groups[1].Value)! : [];
            return c.Connection switch
            {
                "DAR_Adressepunkt" when !query.Contains("after:") => Graph("DAR_Adressepunkt", points.Take(100).Select(Point), next: "c1"),
                "DAR_Adressepunkt" => Graph("DAR_Adressepunkt", points.Skip(100).Select(Point)),
                "DAR_Husnummer" => Graph("DAR_Husnummer", asked.Select(p => (object)new
                {
                    husnummertekst = int.Parse(p[1..]).ToString(), adgangspunkt = p, navngivenVej = "v" + p[1..],
                    geoDanmarkBygning = p == "p007" ? "b-7" : "",
                })),
                "DAR_NavngivenVej" => Graph("DAR_NavngivenVej", asked.Select(v => (object)new
                {
                    id_lokalId = v, vejnavn = $"Prøvevej {v[1..]}", vejnavnebeliggenhed_vejnavnelinje = new { wkt = "LINESTRING(90 205, 150 205)" },
                })),
                _ => null,
            };
        });
        var numbers = await network.Fetcher(Key).Addresses((100, 200, 120.504, 230.126));

        const string pointQuery = """
            { DAR_Adressepunkt(where: { position: { within: { wkt: "POLYGON((100.00 200.00, 120.50 200.00, 120.50 230.13, 100.00 230.13, 100.00 200.00))", crs: 25832 } } },
              virkningstid: "NOW", registreringstid: "NOW", first: 1000AFTER) { pageInfo { hasNextPage endCursor } nodes { id_lokalId position { wkt } } } }
            """;
        string Numbers(IEnumerable<string> ids) => $$"""
            { DAR_Husnummer(where: { adgangspunkt: { in: {{Ids(ids)}} }, status: { eq: "3" } }, virkningstid: "NOW", registreringstid: "NOW", first: 1000)
              { pageInfo { hasNextPage endCursor } nodes { husnummertekst adgangspunkt navngivenVej geoDanmarkBygning } } }
            """;
        string Streets(IEnumerable<string> ids) => $$"""
            { DAR_NavngivenVej(where: { id_lokalId: { in: {{Ids(ids)}} } }, virkningstid: "NOW", registreringstid: "NOW", first: 1000)
              { pageInfo { hasNextPage endCursor } nodes { id_lokalId vejnavn vejnavnebeliggenhed_vejnavnelinje { wkt } } } }
            """;
        Assert.Equal(new[]
        {
            pointQuery.Replace("AFTER", ""), pointQuery.Replace("AFTER", ", after: \"c1\""),
            Numbers(points.Take(100)), Numbers(points.Skip(100)), Streets(streets.Take(100)), Streets(streets.Skip(100)),
        }.Select(Normal), Queries(network, Sources.Dar));
        OneTime(network);

        Assert.Equal(150, numbers.Count);
        var seven = Assert.Single(numbers, n => n.Number == "7");
        Assert.Equal(("Prøvevej 007", 100.7, 210.0, "b-7"), (seven.Street, seven.X, seven.Y, seven.BuildingId));
        Assert.Equal([new PointM(90, 205), new PointM(150, 205)], Assert.Single(seven.StreetLine));
        Assert.Null(numbers.Single(n => n.Number == "8").BuildingId);
    }

    [Theory]
    [InlineData(null, "hasNextPage without endCursor")]
    [InlineData("c1", "the paging doesn't advance")]
    public async Task A_page_that_does_not_move_on_is_a_fetch_error(string? cursor, string why)
    {
        // A first page (no cursor) that says there is more, then the same cursor again and again.
        var network = new FakeServices(c => Ok(JsonSerializer.Serialize(new
        {
            data = new { DAR_Adressepunkt = new { pageInfo = new { hasNextPage = true, endCursor = cursor }, nodes = Array.Empty<object>() } },
        })));
        var e = await Assert.ThrowsAsync<FetchException>(() => network.Fetcher(Key).Addresses((100, 200, 120, 230)));
        Assert.Equal(why, e.Detail);
        Assert.Equal(cursor is null ? 1 : 2, network.Sent.Count);
    }

    // An HTML page where JSON was asked names the service; a FetchException made while reading passes as it is.
    [Fact]
    public async Task An_answer_that_is_not_json_is_unreadable_and_names_the_service()
    {
        var network = new FakeServices(_ => Ok("<html>busy</html>"));
        var e = await Assert.ThrowsAsync<FetchException>(() => network.Fetcher(Key).Addresses((100, 200, 120, 230)));
        AssertUnreadable(Strings.Fetch_Addresses, e.Reason);
    }

    [Fact]
    public async Task A_fetch_error_made_while_reading_is_not_wrapped_again()
    {
        var network = new FakeServices(_ => Graph("DAR_Husnummer", []));
        var e = await Assert.ThrowsAsync<FetchException>(() => network.Fetcher(Key).Hub.Addresses.RegisterPoint("h-1", default));
        Assert.Equal(Fill(Strings.Fetch_Unreadable, Strings.Fetch_AddressLookup, "no such house number"), e.Reason);
    }

    // The ejerlav list is the session's (a static cache), so its loading is called directly, past the cache.
    [Fact]
    public async Task LoadEjerlav_pages_Matriklen_1000_at_a_time()
    {
        var network = new FakeServices(c => c.Query!.Contains("after: \"e1\"")
            ? Graph("MAT_Ejerlav", [new { ejerlavskode = 9999, ejerlavsnavn = "Prøveby By, Prøve" }])
            : Graph("MAT_Ejerlav", [new { ejerlavskode = 1001, ejerlavsnavn = " Prøvemark " }, new { ejerlavskode = 1002, ejerlavsnavn = "Testrup" }], next: "e1"));
        var ejerlav = await network.Fetcher(Key).Hub.Cadastre.LoadEjerlav();
        Assert.Equal(
            [new CadastreSearch.Ejerlav(1001, "Prøvemark"), new CadastreSearch.Ejerlav(1002, "Testrup"), new CadastreSearch.Ejerlav(9999, "Prøveby By, Prøve")],
            ejerlav);
        const string query = """
            { MAT_Ejerlav(first: 1000AFTER, virkningstid: "NOW", registreringstid: "NOW") { pageInfo { hasNextPage endCursor } nodes { ejerlavskode ejerlavsnavn } } }
            """;
        Assert.Equal(new[] { query.Replace("AFTER", ""), query.Replace("AFTER", ", after: \"e1\"") }.Select(Normal),
            Queries(network, Sources.Mat));
        Assert.All(network.Sent, c => Assert.Single(Times(c.Query!).Distinct()));
    }

    // A page that says there is more but gives no cursor would end the list early, and the search miss ejerlav.
    [Fact]
    public async Task LoadEjerlav_more_without_a_cursor_is_unreadable()
    {
        var network = new FakeServices(_ => Ok("""
            { "data": { "MAT_Ejerlav": { "pageInfo": { "hasNextPage": true, "endCursor": null },
              "nodes": [{ "ejerlavskode": 1001, "ejerlavsnavn": "Prøvemark" }] } } }
            """));
        var e = await Assert.ThrowsAsync<FetchException>(() => network.Fetcher(Key).Hub.Cadastre.LoadEjerlav());
        Assert.Equal(Fill(Strings.Fetch_Unreadable, Strings.Fetch_Ejerlav, "hasNextPage without endCursor"), e.Reason);
        Assert.Single(network.Sent);
    }

    // 101 own buildings, the ids in capitals: two "in" lists (100 + 1), in small letters, one page each.
    [Fact]
    public async Task BuildingNumbers_asks_BBR_100_ids_at_a_time()
    {
        var uuids = Enumerable.Range(0, 101).Select(i => $"AB{i:000}").ToList();
        var buildings = uuids.Select((u, i) => new Feature(
            [[new(100 + i * 0.1, 200), new(100.05 + i * 0.1, 200), new(100.05 + i * 0.1, 201), new(100 + i * 0.1, 201), new(100 + i * 0.1, 200)]],
            new() { ["BBRUUID"] = u })).ToList();
        var asked = new List<(string Service, string Query, string What)>();
        Task<JsonElement> Graph(string service, string query, string what, CancellationToken ct)
        {
            asked.Add((service, query, what));
            var ids = JsonSerializer.Deserialize<List<string>>(System.Text.RegularExpressions.Regex.Match(query, @"in: (\[[^\]]*\])").Groups[1].Value)!;
            using var doc = JsonDocument.Parse(JsonSerializer.Serialize(new
            {
                BBR_Bygning = new { nodes = ids.Select(id => new { id_lokalId = id, byg007Bygningsnummer = int.Parse(id[2..]) + 1 }) },
            }));
            return Task.FromResult(doc.RootElement.Clone());
        }
        var numbered = await BbrBuildingNumbers.Fetch(Graph, buildings, [[new(99, 199), new(120, 199), new(120, 202), new(99, 202), new(99, 199)]]);
        Assert.Equal(Enumerable.Range(1, 101).Select(n => n.ToString()), numbered.Select(b => b.Props[BbrBuildingNumbers.Key]));
        string Query(IEnumerable<string> ids) => Normal($$"""
            { BBR_Bygning(first: 100, virkningstid: "NOW", registreringstid: "NOW", where: { id_lokalId: { in: {{Ids(ids)}} } })
              { nodes { id_lokalId byg007Bygningsnummer } } }
            """);
        var small = uuids.Select(u => u.ToLowerInvariant()).ToList();
        Assert.Equal([Query(small.Take(100)), Query(small.Skip(100))], asked.Select(a => Normal(a.Query)));
        Assert.All(asked, a => Assert.Equal((Sources.Bbr, "Datafordeleren BBR_Bygning"), (a.Service, a.What)));
        Assert.All(asked, a => Assert.Single(Times(a.Query).Distinct()));
    }
}
