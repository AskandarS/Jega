using System.Collections.Concurrent;
using System.Text;
using Jega.Core;

namespace Jega.Core.Tests;

// One failed layer fails the whole part with its reason; Plandata.Fetch tries nothing again, SiteFetcher.Get does.
public class PlandataTests
{
    // Skagens Museum's address point (Data/skagens-museum-surroundings.json).
    private const double X = 595128.91, Y = 6399156.18;

    private static readonly string[] Names = ["zone", "ramme", "lokalplan", "delomraade"];

    private static string Fixture(string name) => Fixtures.DataText($"skagens-museum-plandata-{name}.json");

    // The recorded answer for the layer $url asks for.
    private static byte[] Recorded(string url) =>
        Encoding.UTF8.GetBytes(Fixture(Names[Plandata.Layers.ToList().FindIndex(l => Plandata.What(url) == l.What)]));

    private static string Collection(params string[] properties) =>
        "{\"type\":\"FeatureCollection\",\"features\":[" + string.Join(",", properties.Select(p => "{\"type\":\"Feature\",\"properties\":" + p + "}")) + "]}";

    private static readonly string Empty = Collection();

    [Fact]
    public void Skagens_Museum_parsed()
    {
        var p = Plandata.Parse(Fixture("zone"), Fixture("ramme"), Fixture("lokalplan"), Fixture("delomraade"));

        Assert.Equal("Byzone", p.Zone);
        Assert.Empty(p.Frames);  // no kommuneplanramme at the museum's point
        var plan = Assert.Single(p.LocalPlans);
        Assert.Equal("SKA.C.03.07.01", plan.Number);
        Assert.Equal("Skagens Museum", plan.Name);
        Assert.Equal("Område til offentlige formål", plan.Use);
        Assert.Equal(new DateOnly(2012, 9, 19), plan.Adopted);  // Plandata gives datovedt as the number 20120919
        Assert.Equal("https://dokument.plandata.dk/20_1470766_APPROVED_1349258088755.pdf", plan.Document);
        Assert.Empty(plan.Subareas);
    }

    [Fact]
    public async Task Skagens_Museum_fetched_in_parallel_with_the_four_urls()
    {
        var urls = new ConcurrentBag<string>();
        var part = await Plandata.Fetch((url, ct) => { urls.Add(url); return Task.FromResult(Recorded(url)); }, X, Y, default);

        Assert.True(part.IsOk);
        Assert.Equal("Byzone", part.Value!.Zone);
        Assert.Equal("SKA.C.03.07.01", Assert.Single(part.Value.LocalPlans).Number);
        Assert.Equal(4, urls.Count);
        Assert.Equal(Plandata.Layers.Select(l => l.TypeName).Order(), urls.Select(u => Plandata.Layers.Single(l => Plandata.What(u) == l.What).TypeName).Order());
    }

    [Fact]
    public void Url_asks_the_layer_at_the_point()
    {
        var url = Plandata.Url(Plandata.Frames, 595128.914, 6399156.176);
        Assert.StartsWith("https://geoserver.plandata.dk/geoserver/wfs?service=WFS&version=2.0.0&request=GetFeature&", url);
        Assert.Contains("&typeNames=pdk%3Atheme_pdk_kommuneplanramme_vedtaget_v&", url);
        Assert.Contains("&outputFormat=application%2Fjson&srsName=EPSG%3A25832&count=25&", url);
        Assert.Contains("&CQL_FILTER=" + Uri.EscapeDataString("INTERSECTS(geometri,POINT(595128.91 6399156.18))") + "&", url);
        // The sheet's fields, then the notes on use and extent.
        Assert.EndsWith("&propertyName=" + Uri.EscapeDataString("plannr,plannavn,anvendelsegenerel,bebygpct,bebygpctaf,maxbygnhjd,maxetager,doklink,notanvgen,notbebygom,datovedt"), url);
        Assert.Equal("Plandata plan_frame", Plandata.What(url));
        Assert.Equal("Plandata", Plandata.What("https://example.org/"));
    }

    [Fact]
    public void Fields_read_trimmed_and_never_guessed()
    {
        var p = Plandata.Parse(
            Collection("{\"zonestatus\":\" Landzone \"}", "{\"zonestatus\":\"Byzone\"}"),
            Collection("{\"plannr\":\"1.B.39\",\"plannavn\":\"Boliger\",\"anvendelsegenerel\":\"Boligområde\",\"bebygpct\":30,\"bebygpctaf\":1,"
                + "\"maxbygnhjd\":\"8.5\",\"maxetager\":2,\"doklink\":\"https://example.org/ramme.pdf\"}",
                "{\"plannr\":\"  \",\"bebygpct\":null,\"bebygpctaf\":1.5,\"maxbygnhjd\":\"høj\",\"maxetager\":\"\"}"),
            Collection("{\"plannr\":\"128\",\"plannavn\":\"Temalokalplan for helårsboligformål\",\"datovedt\":\"20230208\",\"doklink\":\"https://example.org/lp128.pdf\"}",
                "{\"plannr\":\"051\",\"plannavn\":\"Lokalplan 051\",\"datovedt\":\"2023-02-08\"}"),
            Collection("{\"delnr\":\"B.3\",\"anvendelsegenerel\":\"Boligområde\",\"bebygpct\":\"25\",\"maxbygnhjd\":5,\"maxetager\":null}"));

        Assert.Equal("Landzone", p.Zone);  // the first zone feature's, trimmed
        Assert.Equal(new SitePlanFrame("1.B.39", "Boliger", "Boligområde", 30, 1, 2, 8.5, "https://example.org/ramme.pdf"), p.Frames[0]);
        // Blank text, null, a non-number and a basis that isn't whole: none, never guessed.
        Assert.Equal(new SitePlanFrame(null, null, null, null, null, null, null, null), p.Frames[1]);

        Assert.Equal(2, p.LocalPlans.Count);
        Assert.Equal(new DateOnly(2023, 2, 8), p.LocalPlans[0].Adopted);
        Assert.Null(p.LocalPlans[1].Adopted);  // not Plandata's yyyymmdd
        Assert.Null(p.LocalPlans[1].Document);
        // Every delområde at the point under every lokalplan there, when they don't say which.
        var sub = new SiteSubarea("B.3", "Boligområde", 25, null, 5);
        Assert.All(p.LocalPlans, lp => Assert.Equal(sub, Assert.Single(lp.Subareas)));
    }

    // datovedt as Plandata may write it: eight digits, as text or a number; anything else, or 0 and 19000101 for none, is none.
    [Theory]
    [InlineData("\"20230208\"", "2023-02-08")]
    [InlineData("20230208", "2023-02-08")]
    [InlineData("\" 20230208\"", null)]
    [InlineData("20230208.0", null)]
    [InlineData("2.0230208e7", null)]
    [InlineData("\"20231308\"", null)]
    [InlineData("0", null)]
    [InlineData("19000101", null)]
    [InlineData("\"\"", null)]
    [InlineData("true", null)]
    [InlineData("null", null)]
    [InlineData("[20230208]", null)]
    [InlineData("{\"d\":20230208}", null)]
    public void The_adoption_date_is_eight_digits_as_text_or_a_number(string json, string? date)
    {
        var p = Plandata.Parse(Empty, Empty, Collection("{\"plannr\":\"1\",\"datovedt\":" + json + "}"), Empty);
        Assert.Equal(date is null ? null : DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture), Assert.Single(p.LocalPlans).Adopted);
    }

    [Fact]
    public void Nothing_at_the_point_is_data()
    {
        var p = Plandata.Parse(Empty, Empty, Empty, Empty);
        Assert.Null(p.Zone);
        Assert.Empty(p.Frames);
        Assert.Empty(p.LocalPlans);
    }

    [Theory]
    [InlineData("<html>Service unavailable</html>")]
    [InlineData("{\"type\":\"FeatureCollection\"}")]
    [InlineData("[]")]
    public void Not_a_feature_collection_is_unreadable_naming_the_layer(string answer)
    {
        var e = Assert.Throws<FetchException>(() => Plandata.Parse(Empty, Empty, answer, Empty));
        Assert.StartsWith("Plandata local_plan: ", e.Message);
    }

    [Theory]
    [InlineData(503, false)]
    [InlineData(429, false)]
    [InlineData(null, true)]
    public async Task Not_tried_again_here_get_does_that_itself(int? status, bool noAnswer)
    {
        // SiteFetcher.Get has already tried three times when it throws: asking again here would make a dead layer hold
        // Load from Address for minutes.
        var calls = new ConcurrentDictionary<string, int>();
        var part = await Plandata.Fetch((url, ct) =>
        {
            calls.AddOrUpdate(Plandata.What(url), 1, (_, c) => c + 1);
            return Plandata.What(url) == "Plandata zone"
                ? throw new FetchException("Plandata zone: down", status, noAnswer)
                : Task.FromResult(Recorded(url));
        }, X, Y, default);

        Assert.Equal(SitePart.Failed("Plandata zone: down"), part.Part);
        Assert.All(calls.Values, n => Assert.Equal(1, n));
    }

    [Fact]
    public async Task Still_failing_fails_the_whole_part_with_the_reason()
    {
        var calls = new ConcurrentDictionary<string, int>();
        var part = await Plandata.Fetch((url, ct) =>
        {
            calls.AddOrUpdate(Plandata.What(url), 1, (_, c) => c + 1);
            return Plandata.What(url) == "Plandata plan_frame"
                ? throw new FetchException("Plandata plan_frame: HTTP 503.", 503)
                : Task.FromResult(Recorded(url));
        }, X, Y, default);

        Assert.Equal(SitePartStatus.Failed, part.Part.Status);
        Assert.Equal("Plandata plan_frame: HTTP 503.", part.Part.Why);
        Assert.Null(part.Value);
        Assert.Equal(1, calls["Plandata plan_frame"]);
    }

    [Theory]
    [InlineData(400)]
    [InlineData(404)]
    [InlineData(403)]
    public async Task An_answer_that_wont_change_is_not_tried_again(int status)
    {
        var calls = new ConcurrentDictionary<string, int>();
        var part = await Plandata.Fetch((url, ct) =>
        {
            calls.AddOrUpdate(Plandata.What(url), 1, (_, c) => c + 1);
            return Plandata.What(url) == "Plandata local_plan_sub"
                ? throw new FetchException($"Plandata local_plan_sub: HTTP {status}.", status)
                : Task.FromResult(Recorded(url));
        }, X, Y, default);

        Assert.Equal(new SitePart(SitePartStatus.Failed, $"Plandata local_plan_sub: HTTP {status}."), part.Part);
        Assert.Equal(1, calls["Plandata local_plan_sub"]);
    }

    [Fact]
    public async Task An_unreadable_answer_fails_the_part_and_is_not_tried_again()
    {
        var calls = new ConcurrentDictionary<string, int>();
        var part = await Plandata.Fetch((url, ct) =>
        {
            calls.AddOrUpdate(Plandata.What(url), 1, (_, c) => c + 1);
            return Task.FromResult(Plandata.What(url) == "Plandata local_plan" ? Encoding.UTF8.GetBytes("<html/>") : Recorded(url));
        }, X, Y, default);

        Assert.Equal(SitePartStatus.Failed, part.Part.Status);
        Assert.StartsWith("Plandata local_plan: ", part.Part.Why);
        Assert.Equal(1, calls["Plandata local_plan"]);
    }

    [Fact]
    public async Task Several_failed_the_first_layers_reason_is_given()
    {
        var part = await Plandata.Fetch((url, ct) => Plandata.What(url) is "Plandata local_plan_sub" or "Plandata zone"
            ? throw new FetchException(Plandata.What(url) + ": HTTP 400.", 400)
            : Task.FromResult(Recorded(url)), X, Y, default);

        Assert.Equal("Plandata zone: HTTP 400.", part.Part.Why);
    }

    [Fact]
    public async Task A_failure_without_a_message_has_no_reason_made_up()
    {
        var part = await Plandata.Fetch((url, ct) => Plandata.What(url) == "Plandata zone"
            ? throw new FetchException("", 400)
            : Task.FromResult(Recorded(url)), X, Y, default);

        Assert.Equal(SitePart.Failed(null), part.Part);
    }

    [Fact]
    public async Task Cancelled_is_cancelled_not_failed()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Plandata.Fetch(async (url, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return Recorded(url);
        }, X, Y, cts.Token));
    }

    // ── Subareas, notes, frames and the extra layers ────────────────────────

    private static readonly string NoFeatures = Empty;

    // The building right's order needs the lokalplan's own figure, each level's bebygpctaf, kompleks and the plot ratios
    // by use; a field the layer doesn't have gives HTTP 400, so they are asked by name.
    [Fact]
    public void Local_plan_and_subarea_ask_their_own_plot_ratio_fields()
    {
        string Fields(Plandata.Layer layer) => Uri.UnescapeDataString(Plandata.Url(layer, 0, 0).Split("&propertyName=")[1]);
        var local = Fields(Plandata.LocalPlans).Split(',');
        var sub = Fields(Plandata.Subareas).Split(',');
        Assert.Subset(local.ToHashSet(), new HashSet<string> { "bebygpct", "bebygpctaf", "kompleks", "anvspec1", "bygpct1", "bygpcth1", "anvspec10", "bygpct10", "bygpcth10" });
        Assert.Subset(sub.ToHashSet(), new HashSet<string> { "bebygpct", "bebygpctaf", "kompleks", "anvspec1", "bygpct1", "bygpcth1", "anvspec10", "bygpct10", "bygpcth10" });
        Assert.Equal(local.Length, local.Distinct().Count());
        Assert.DoesNotContain(local, f => f.StartsWith("bygpctar", StringComparison.Ordinal) || f == "bebygpctar");
    }

    [Fact]
    public void Plot_ratios_of_the_local_plan_and_the_subarea_each_with_its_basis()
    {
        var p = Plandata.Parse(NoFeatures, NoFeatures,
            Collection("{\"planid\":1,\"plannr\":\"55\",\"bebygpct\":50,\"bebygpctaf\":1,\"kompleks\":false,\"anvspec1\":1110,\"bygpct1\":30,\"bygpcth1\":2,"
                + "\"anvspec2\":null,\"bygpct2\":null,\"bygpcth2\":null,\"anvspec3\":null,\"bygpct3\":45,\"bygpcth3\":null}"),
            Collection("{\"lokplan_id\":1,\"delnr\":\"A\",\"bebygpct\":45,\"bebygpctaf\":\"4\",\"kompleks\":true}"));
        var plan = p.LocalPlans.Single();
        Assert.Equal((50.0, (int?)1, false), (plan.MaxPlotRatio!.Value, plan.PlotRatioBasis, plan.Complex));
        // An empty set is none; a set without anvspec applies to every use.
        Assert.Equal([new SitePlotRatioByUse(1110, 30, 2), new SitePlotRatioByUse(null, 45, null)], plan.ByUse!);
        Assert.Equal(new SiteSubarea("A", null, 45, null, null, 4, true), plan.Subareas.Single());
    }

    // Fetched, a lokalplan without plot ratios by use has an empty list: null is kept for facts stored before.
    [Fact]
    public void A_local_plan_without_plot_ratios_by_use_has_none_not_unknown()
    {
        var p = Plandata.Parse(NoFeatures, NoFeatures, Collection("{\"plannr\":\"051\",\"kompleks\":\"true\"}"), NoFeatures);
        Assert.Equal((true, 0), (p.LocalPlans[0].Complex, p.LocalPlans[0].ByUse!.Count));
    }

    [Theory]
    [InlineData(1110, "da-DK", "åben-lav boligbebyggelse")]
    [InlineData(1110, "en-GB", "åben-lav boligbebyggelse (code 1110)")]
    [InlineData(4999, "da-DK", "anvendelse 4999")]
    public void A_specific_use_in_words(int code, string language, string text) =>
        Assert.Equal(text, Plandata.UseText(code, System.Globalization.CultureInfo.GetCultureInfo(language)));

    [Fact]
    public void Subareas_under_their_own_lokalplan_by_planid()
    {
        var p = Plandata.Parse(NoFeatures, NoFeatures,
            Collection("{\"planid\":1,\"plannr\":\"A\"}", "{\"planid\":2,\"plannr\":\"B\"}"),
            Collection("{\"lokplan_id\":2,\"delnr\":\"B.1\"}", "{\"lokplan_id\":1,\"delnr\":\"A.1\"}"));
        Assert.Equal(["A.1"], p.LocalPlans[0].Subareas.Select(s => s.Number));
        Assert.Equal(["B.1"], p.LocalPlans[1].Subareas.Select(s => s.Number));
    }

    [Fact]
    public void Subareas_without_a_known_plan_under_every_plan()
    {
        var p = Plandata.Parse(NoFeatures, NoFeatures,
            Collection("{\"planid\":1,\"plannr\":\"A\"}", "{\"plannr\":\"B\"}"),
            Collection("{\"delnr\":\"X\"}", "{\"lokplan_id\":9,\"delnr\":\"Y\"}"));
        Assert.All(p.LocalPlans, l => Assert.Equal(["X", "Y"], l.Subareas.Select(s => s.Number)));
    }

    [Fact]
    public void Notes_and_preservation_as_free_text_lines_joined()
    {
        var p = Plandata.Parse(NoFeatures,
            Collection("{\"plannr\":\"1.B.39\",\"notbebygom\":\"\\\"Bebyggelsesprocent\\nMaks. 30 %\",\"notanvgen\":\"  \"}"),
            Collection("{\"plannr\":\"128\",\"bevarbest\":\"§ 6.2 \\nBygningen må ikke nedrives.\"}", "{\"plannr\":\"129\",\"bevarbest\":null}"),
            NoFeatures);
        Assert.Equal("Bebyggelsesprocent Maks. 30 %", p.Frames[0].NoteExtent);
        Assert.Null(p.Frames[0].NoteUse);
        Assert.Equal("§ 6.2 Bygningen må ikke nedrives.", p.LocalPlans[0].Preservation);
        Assert.Null(p.LocalPlans[1].Preservation);
    }

    // Fredericia's frame N.8.6 writes HTML in its note: the tags go, "< 50 m" (no tag) stays.
    [Fact]
    public void Html_in_a_note_read_as_text()
    {
        var p = Plandata.Parse(NoFeatures,
            Collection("{\"plannr\":\"N.8.6\",\"notbebygom\":\"Området er udbygget.<br /> Kommunen er indstillet.<BR>Huse &amp; haver < 50 m.<p>Slut</p>\"}"),
            NoFeatures, NoFeatures);
        Assert.Equal("Området er udbygget. Kommunen er indstillet. Huse & haver < 50 m. Slut", p.Frames[0].NoteExtent);
    }

    // A frame in two kommuneplaner; a delområde at 0 (kept as 0, so the frame's figure doesn't stand in for it);
    // "vedtaget 01.01.1900"; "delområde Delområde III".
    [Fact]
    public void Newest_frame_only_zero_kept_1900_is_no_date_and_the_numbers_bare()
    {
        var p = Plandata.Parse(NoFeatures,
            Collection("{\"plannr\":\"3B23\",\"bebygpct\":40,\"datovedt\":\"20210601\"}", "{\"plannr\":\"1.B.1\",\"bebygpct\":30}",
                "{\"plannr\":\"3B23\",\"bebygpct\":45,\"datovedt\":\"20260929\"}"),
            Collection("{\"planid\":1,\"plannr\":\"Lokalplan 65\",\"datovedt\":\"19000101\"}"),
            Collection("{\"lokplan_id\":1,\"delnr\":\"Delområde III\",\"bebygpct\":0,\"maxetager\":0,\"maxbygnhjd\":0}"));
        Assert.Equal([("3B23", 45.0), ("1.B.1", 30.0)], p.Frames.Select(f => (f.Number!, f.MaxPlotRatio!.Value)));
        var plan = p.LocalPlans.Single();
        Assert.Equal("65", plan.Number);
        Assert.Null(plan.Adopted);
        var sub = plan.Subareas.Single();
        Assert.Equal("III", sub.Number);
        Assert.Equal((0.0, 0.0, 0.0), (sub.MaxPlotRatio, sub.MaxStoreys, sub.MaxHeightM));
    }

    [Fact]
    public void Extras_proposals_with_their_date_and_the_guidelines()
    {
        var x = Plandata.ParseExtras(
            Collection("{\"plannr\":\"1017-51\",\"plannavn\":\"Ved Stranden - et grønt område\",\"datoforsl\":20260922,\"doklink\":\"https://dokument.plandata.dk/x.pdf\"}"),
            Collection("{\"bem\":null}"),
            Collection("{\"bem\":\"4.20 Københavns forsyning\"}"));
        Assert.Equal(new SitePlanProposal("1017-51", "Ved Stranden - et grønt område", new DateOnly(2026, 9, 22), "https://dokument.plandata.dk/x.pdf"),
            x.Proposals.Single());
        Assert.Equal([new SiteGuideline(SiteGuidelineKind.Flooding, null), new SiteGuideline(SiteGuidelineKind.CulturalEnvironment, "4.20 Københavns forsyning")],
            x.Guidelines);
    }

    // A figure past a double's range is none, as a text that reads so is, not an infinite plot ratio.
    [Fact]
    public void A_figure_too_large_for_a_number_is_none() =>
        Assert.Null(Plandata.Parse(Empty, Collection("{\"plannr\":\"3B23\",\"bebygpct\":1e400}"), Empty, Empty).Frames.Single().MaxPlotRatio);

    // The sheet writes the kind before the number, as for the lokalplaner: a plannr that says it too loses it.
    [Fact]
    public void A_proposal_s_number_without_its_own_word() =>
        Assert.Equal(["127", "128", "F129"], Plandata.ParseExtras(
            Collection("{\"plannr\":\"Lokalplanforslag 127\"}", "{\"plannr\":\"lokalplan 128\"}", "{\"plannr\":\"F129\"}"), Empty, Empty)
            .Proposals.Select(p => p.Number));

    [Fact]
    public async Task An_extras_layer_down_fails_the_extras_not_the_plans()
    {
        Task<byte[]> Get(string url, CancellationToken ct) => Plandata.What(url) == Plandata.Culture.What
            ? throw new FetchException("Plandata kulturmiljø: HTTP 400", 400)
            : Task.FromResult(Plandata.ExtraLayers.Any(l => Plandata.What(url) == l.What) ? Encoding.UTF8.GetBytes(NoFeatures) : Recorded(url));
        var plans = await Plandata.Fetch(Get, X, Y, default);
        var extras = await Plandata.FetchExtras(Get, X, Y, default);
        Assert.True(plans.IsOk);
        Assert.Equal(SitePart.Failed("Plandata kulturmiljø: HTTP 400"), extras.Part);
    }

    [Theory]
    [InlineData("BoligomrÃ¥de", "Boligområde")]
    [InlineData("SÃ¸borg  Hovedgade", "Søborg Hovedgade")]
    [InlineData("Boligområde", "Boligområde")]
    [InlineData("Ærø – Ã", "Ærø – Ã")]  // not all Latin-1, or not valid UTF-8 after: as it is
    public void Text_read_as_meant(string raw, string expected) => Assert.Equal(expected, Plandata.Clean(raw));

    [Fact]
    public void The_same_guideline_said_once() =>
        Assert.Single(Plandata.ParseExtras(Empty, Collection("{\"bem\":null}", "{\"bem\":null}"), Empty).Guidelines);

    [Fact]
    public void Each_layer_named_by_its_own_type_not_a_longer_one() =>
        Assert.Equal(["Plandata lokalplanforslag", "Plandata local_plan", "Plandata oversvømmelse", "Plandata kulturmiljø"],
            new[] { Plandata.Proposals, Plandata.LocalPlans, Plandata.Flooding, Plandata.Culture }.Select(l => Plandata.What(Plandata.Url(l, X, Y))));

    // Renews the fixtures: Plandata's raw answers into the folder JEGA_PLANDATA_RECORD, to be copied to Data/.
    [LiveFact("JEGA_PLANDATA_RECORD")]
    public async Task Record_Skagens_Museum()
    {
        var dir = Environment.GetEnvironmentVariable("JEGA_PLANDATA_RECORD")!;
        using var http = new HttpClient();
        foreach (var (layer, name) in Plandata.Layers.Zip(Names))
        {
            File.WriteAllBytes(Path.Combine(dir, $"skagens-museum-plandata-{name}.json"), await http.GetByteArrayAsync(Plandata.Url(layer, X, Y)));
        }
    }
}
