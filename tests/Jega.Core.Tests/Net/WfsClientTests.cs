using System.Xml.Linq;
using Jega.Core.Resources;
using static Jega.Core.Tests.FakeServices;

namespace Jega.Core.Tests;

// Datafordeleren's WFS through the services' URLs, with made-up answers and no network: the parcel under a point, a
// lot by its number, and what a cut answer gives.
public class WfsClientTests
{
    private const string Key = "test-key";

    private static string Ring(int x1, int y1, int x2, int y2) =>
        $"<gml:Polygon srsDimension=\"2\"><gml:exterior><gml:LinearRing><gml:posList>{x1} {y1} {x2} {y1} {x2} {y2} {x1} {y2} {x1} {y1}</gml:posList></gml:LinearRing></gml:exterior></gml:Polygon>";

    private static string Parcel(string id, string number, string ring) =>
        $"<mat:Jordstykke_Gaeldende><mat:id.lokalId>{id}</mat:id.lokalId><mat:matrikelnummer>{number}</mat:matrikelnummer><mat:geometri>{ring}</mat:geometri></mat:Jordstykke_Gaeldende>";

    private static string Collection(params string[] members) =>
        $"""<wfs:FeatureCollection xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:gml="http://www.opengis.net/gml/3.2" xmlns:mat="m" numberMatched="{members.Length}" numberReturned="{members.Length}">"""
        + string.Concat(members.Select(m => $"<wfs:member>{m}</wfs:member>")) + "</wfs:FeatureCollection>";

    // Lots 12a (100-120 × 200-230) and 12b east of it.
    private static readonly string Lots = Collection(Parcel("j-12a", "12a", Ring(100, 200, 120, 230)), Parcel("j-12b", "12b", Ring(120, 200, 140, 230)));

    // A WFS 2.0 answer to several queries in one call: an outer collection with $matched and $returned as given, a
    // collection per query inside it with its own counts.
    private static string Outer(string matched, string returned, params (int Matched, string[] Members)[] queries) =>
        $"""<wfs:FeatureCollection xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:gml="http://www.opengis.net/gml/3.2" xmlns:gdk60="g" numberMatched="{matched}" numberReturned="{returned}">"""
        + string.Concat(queries.Select(q => $"<wfs:member><wfs:FeatureCollection numberMatched=\"{q.Matched}\" numberReturned=\"{q.Members.Length}\">"
            + string.Concat(q.Members.Select(m => $"<wfs:member>{m}</wfs:member>")) + "</wfs:FeatureCollection></wfs:member>"))
        + "</wfs:FeatureCollection>";

    private static string Lake(int x) => $"<gdk60:Soe><gdk60:geometri>{Ring(x, 0, x + 5, 5)}</gdk60:geometri></gdk60:Soe>";

    private static WfsClient Client(string answer, out FakeServices network)
    {
        network = new FakeServices(_ => Ok(answer));
        return new WfsClient(Key, new ServiceHttp(network, (_, _) => Task.CompletedTask));
    }

    [Fact]
    public async Task Water_in_one_call_is_kept_whatever_the_outer_collection_counts()
    {
        // Seven kinds of water, five of them none here: the outer numbers count the empty collections, the inner ones
        // are each whole.
        var answer = Outer("7", "2", (1, [Lake(0)]), (0, []), (0, []), (1, [Lake(10)]), (0, []), (0, []), (0, []));
        var water = await Client(answer, out _).Get("water", (0, 0, 20, 20));

        Assert.Equal([new PointM(0, 0), new PointM(10, 0)], water.Select(f => f.Rings[0][0]));
    }

    [Fact]
    public void Collections_counts_each_query_or_else_the_one_collection()
    {
        Assert.Equal([(1L, 1L), (0L, 0L), (4L, 2L)],
            Gml.Collections(XDocument.Parse(Outer("7", "3", (1, [Lake(0)]), (0, []), (4, [Lake(10), Lake(20)])))));
        Assert.Equal([(2L, 2L)], Gml.Collections(XDocument.Parse(Lots)));
        Assert.Equal([((long?)null, (long?)null)], Gml.Collections(XDocument.Parse(Lots.Replace("\"2\"", "\"unknown\""))));
    }

    [Fact]
    public async Task A_query_cut_short_inside_one_call_is_said()
    {
        var what = Texts.Fill(Strings.Fetch_MapData, "water");
        var answer = Outer("unknown", "unknown", (1, [Lake(0)]), (3, [Lake(10)]), (0, []));
        var e = await Assert.ThrowsAsync<FetchException>(() => Client(answer, out _).Get("water", (0, 0, 20, 20)));

        Assert.Equal($"{Texts.Fill(Strings.Fetch_FeaturesCut, what, 1, 3)}. {FetchAdvice.Changed}", e.Message);
    }

    [Fact]
    public async Task One_query_cut_short_is_said_without_telling_the_user_to_change_the_area()
    {
        var what = Texts.Fill(Strings.Fetch_MapData, "lots");
        var answer = Lots.Replace("numberMatched=\"2\"", "numberMatched=\"30001\"");
        var e = await Assert.ThrowsAsync<FetchException>(() => Client(answer, out _).Get("lots", (0, 0, 20, 20)));

        Assert.Equal(Texts.Fill(Strings.Fetch_FeaturesCut, what, 2, 30001), e.Reason);
        Assert.DoesNotContain("smaller", Strings.ResourceManager.GetString(nameof(Strings.Fetch_FeaturesCut), new("en")));
        Assert.DoesNotContain("mindre", Strings.ResourceManager.GetString(nameof(Strings.Fetch_FeaturesCut), new("da")));
    }

    [Fact]
    public async Task ParcelAt_gives_the_id_of_the_parcel_the_point_lies_on()
    {
        var network = new FakeServices(c => c.Url.Host == "wfs.datafordeler.dk" ? Ok(Lots) : null);
        var fetcher = network.Fetcher(Key);

        Assert.Equal("j-12b", await fetcher.ParcelAt(130, 215));
        Assert.Null(await fetcher.ParcelAt(150, 215));
        Assert.All(network.Sent, c => Assert.Equal(("mat:Jordstykke_Gaeldende", Key), (c.Param("typeNames"), c.Param("apiKey"))));
    }

    [Fact]
    public async Task Lot_without_a_key_asks_nothing()
    {
        var network = new FakeServices(_ => Ok(Lots));
        var e = await Assert.ThrowsAsync<FetchException>(() => network.Fetcher("").Lot(110, 215));
        Assert.Equal(Strings.Fetch_NoKey, e.Message);
        Assert.Empty(network.Sent);
    }

    [Fact]
    public async Task CadastrePoint_asks_Matriklen_for_the_number_in_the_ejerlav_and_gives_a_point_inside()
    {
        var network = new FakeServices(c => c.Url.Host switch
        {
            "graphql.datafordeler.dk" => Graph("MAT_Ejerlav", [new { ejerlavskode = 9999, ejerlavsnavn = "Prøveby By, Prøve" }]),
            "wfs.datafordeler.dk" => Ok(c.Param("FILTER")!.Contains(">12a<") ? Collection(Parcel("j-12a", "12a", Ring(100, 200, 120, 230))) : Collection()),
            _ => null,
        });
        var fetcher = network.Fetcher(Key);
        var (text, x, y) = await fetcher.CadastrePoint(9999, "12a");

        Assert.Equal((CadastreSearch.Text("12a", new CadastreSearch.Ejerlav(9999, "Prøveby By, Prøve")), 110.0, 215.0), (text, x, y));
        var wfs = network.Sent.Single(c => c.Url.Host == "wfs.datafordeler.dk");
        Assert.StartsWith("https://wfs.datafordeler.dk/MATRIKLEN2/MatGaeldendeOgForeloebigWFS/1.0.0/WFS?service=WFS&version=2.0.0&request=GetFeature&", wfs.Url.ToString());
        Assert.Equal(("mat:Jordstykke_Gaeldende", Key, null), (wfs.Param("typeNames"), wfs.Param("apiKey"), wfs.Param("bbox")));
        Assert.Contains("<fes:ValueReference>ejerlavskode</fes:ValueReference><fes:Literal>9999</fes:Literal>", wfs.Param("FILTER"));

        var none = await Assert.ThrowsAsync<FetchException>(() => fetcher.CadastrePoint(9999, "7b"));
        Assert.Equal(Texts.Fill(Strings.Fetch_NoParcel, "7b", "Prøveby By, Prøve"), none.Message);
    }

    // The ejerlav are kept for the session on the network they came from: a test's made-up network never sees another's.
    [Fact]
    public async Task Each_network_keeps_its_own_ejerlav()
    {
        FakeServices Network(string name) => new(c => c.Url.Host switch
        {
            "graphql.datafordeler.dk" => Graph("MAT_Ejerlav", [new { ejerlavskode = 9998, ejerlavsnavn = name }]),
            "wfs.datafordeler.dk" => Ok(Collection(Parcel("j-12a", "12a", Ring(100, 200, 120, 230)))),
            _ => null,
        });

        var first = await Network("Første By").Fetcher(Key).CadastrePoint(9998, "12a");
        var second = await Network("Anden By").Fetcher(Key).CadastrePoint(9998, "12a");

        Assert.Equal(CadastreSearch.Text("12a", new CadastreSearch.Ejerlav(9998, "Første By")), first.Text);
        Assert.Equal(CadastreSearch.Text("12a", new CadastreSearch.Ejerlav(9998, "Anden By")), second.Text);
    }
}
