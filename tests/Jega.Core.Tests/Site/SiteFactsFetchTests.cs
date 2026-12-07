using System.Text;
using System.Text.Json;
using Jega.Core;

namespace Jega.Core.Tests;

// Plandata and Datafordeleren are fetched side by side, each failing on its own and never the fetch.
public class SiteFactsFetchTests
{
    // Skagens Museum's address point (Data/skagens-museum-surroundings.json).
    private static readonly SiteAddress Skagen = new("Brøndumsvej 4, 9990 Skagen", 595128.91, 6399156.18, null);

    private static readonly string[] Names = ["zone", "ramme", "lokalplan", "delomraade"];

    // Plandata's recorded answer for the layer $url asks for (as PlandataTests); the extras' layers have nothing at the
    // museum: an empty collection.
    private static Task<byte[]> Recorded(string url, CancellationToken ct)
    {
        var at = Plandata.Layers.ToList().FindIndex(l => Plandata.What(url) == l.What);
        return Task.FromResult(Encoding.UTF8.GetBytes(at < 0 ? "{\"type\":\"FeatureCollection\",\"features\":[]}"
            : Fixtures.DataText($"skagens-museum-plandata-{Names[at]}.json")));
    }

    // Plandata answering in a shape its reader has never seen: not a FetchException.
    private static Task<byte[]> Broken(string url, CancellationToken ct) => throw new InvalidOperationException("no features here");

    // Datafordeleren without a key: every query a FetchException, as SiteFetcher.Graph throws it.
    private static Task<JsonElement> NoKey(string service, string query, string what, CancellationToken ct) => throw new FetchException("Ingen nøgle");

    // Datafordeleren's reader falling over: not a FetchException, so Property can't say it on a part itself.
    private static Task<JsonElement> Fault(string service, string query, string what, CancellationToken ct) => throw new InvalidOperationException("shape not seen before");

    // SiteSample's facts as Load from Address would have fetched them.
    private static FetchedFacts Sample()
    {
        var f = SiteSample.Facts();
        return new FetchedFacts(f.Planning, f.PlanExtras, new PropertyFacts(f.HouseNumber, f.Parcels, f.LotParcels, f.Lot, f.Ejerlav, f.Buildings, f.Cases,
            f.Floors, f.Units, f.Ownership), f.FetchedUtc);
    }

    // ── Each source on its own ──────────────────────────────────────────────

    [Fact]
    public async Task Plandata_is_ok_while_datafordeleren_is_down()
    {
        var log = new List<string>();
        var heard = new List<string>();
        FetchedFacts facts;
        using (Log.Capture(heard.Add))
        {
            facts = await SiteFactsFetch.Fetch(Recorded, NoKey, Skagen, log.Add);
        }
        Assert.True(facts.Planning.IsOk);
        Assert.NotNull(facts.Planning.Value);
        // The extras on their own part: nothing at the museum.
        Assert.True(facts.PlanExtras.IsOk);
        Assert.Empty(facts.PlanExtras.Value!.Proposals);
        Assert.Empty(facts.PlanExtras.Value.Guidelines);
        Assert.Equal(SitePartStatus.Failed, facts.Property.HouseNumber.Part.Status);
        Assert.Equal("Ingen nøgle", facts.Property.HouseNumber.Part.Why);
        // The parts that need the house number say the same reason, not a new one.
        Assert.False(facts.Property.Lot.IsOk);
        Assert.Equal("Ingen nøgle", facts.Property.Lot.Part.Why);
        Assert.Equal(DateTimeKind.Utc, facts.FetchedUtc.Kind);
        // A service that is down: the part that hit it says so once in the log, as a warning; the parts skipped for it
        // don't, and the notes hear nothing.
        Assert.Empty(log);
        var missing = Assert.Single(heard);
        Assert.Matches(@"^time=\S+Z level=warn msg=""part missing"" part=.+ why=""Ingen nøgle"" noAnswer=false$", missing);
    }

    [Fact]
    public async Task A_fault_in_datafordeleren_is_jega_s_on_its_parts_logged_with_its_stack_and_leaves_plandata()
    {
        // Not a FetchException: a fault in Jega, not the service's, said as such on the part it hit and logged once with
        // its stack trace; the parts that need it are skipped with the same reason.
        var heard = new List<string>();
        FetchedFacts facts;
        using (Log.Capture(heard.Add))
        {
            facts = await SiteFactsFetch.Fetch(Recorded, Fault, Skagen);
        }
        Assert.True(facts.Planning.IsOk);
        Assert.Equal(SitePartStatus.Failed, facts.Property.HouseNumber.Part.Status);
        Assert.Equal(Texts.Fill(Resources.Strings.Fetch_JegaFault, Datafordeler.What("DAR_Husnummer")), facts.Property.HouseNumber.Part.Why);
        Assert.DoesNotContain(Texts.Fill(Resources.Strings.Fetch_Unreadable, "").TrimStart(':', ' '), facts.Property.HouseNumber.Part.Why);
        Assert.Equal(SitePartStatus.Skipped, facts.Property.Lot.Part.Status);
        Assert.Equal(facts.Property.HouseNumber.Part.Why, facts.Property.Lot.Part.Why);
        var fault = Assert.Single(heard);
        Assert.Matches(@"^time=\S+Z level=error msg=fault where=""site facts: .*"" type=System.InvalidOperationException why=""shape not seen before"" stack=""\s*at ", fault);
    }

    [Fact]
    public async Task A_fault_in_plandata_is_jega_s_fails_the_plans_and_leaves_the_property()
    {
        // Plandata handles only FetchExceptions itself: this one reaches SiteFactsFetch's guard, which fails the part as
        // a fault in Jega, logs it with its stack trace, and the property parts are as they were.
        var heard = new List<string>();
        FetchedFacts facts;
        using (Log.Capture(heard.Add))
        {
            facts = await SiteFactsFetch.Fetch(Broken, NoKey, Skagen);
        }
        Assert.Equal(SitePartStatus.Failed, facts.Planning.Part.Status);
        Assert.Equal(Texts.Fill(Resources.Strings.Fetch_JegaFault, "Plandata"), facts.Planning.Part.Why);
        Assert.Null(facts.Planning.Value);
        Assert.Equal("Ingen nøgle", facts.Property.HouseNumber.Part.Why);
        Assert.Equal(SitePartStatus.Failed, facts.PlanExtras.Part.Status);
        // The plans and the extras each fail on their own, each logged once with its stack; the property's key once.
        var faults = heard.Where(l => l.Contains("msg=fault")).ToList();
        Assert.Equal(2, faults.Count);
        Assert.All(faults, l => Assert.Contains("type=System.InvalidOperationException why=\"no features here\" stack=", l));
        Assert.Single(heard, l => l.Contains("msg=\"part missing\""));
    }

    [Fact]
    public async Task A_plandata_layer_the_service_fails_is_said_on_the_part_and_logged_once()
    {
        var heard = new List<string>();
        FetchedFacts facts;
        using (Log.Capture(heard.Add))
        {
            facts = await SiteFactsFetch.Fetch((url, _) => Plandata.What(url) == Plandata.Layers[0].What
                ? throw new FetchException("Plandata zone: HTTP 503", 503, what: Plandata.Layers[0].What) : Recorded(url, default), NoKey, Skagen);
        }
        Assert.Equal("Plandata zone: HTTP 503", facts.Planning.Part.Why);
        Assert.Single(heard, l => l.Contains("msg=\"part missing\"") && l.Contains("status=503"));
    }

    [Fact]
    public async Task Cancelled_is_thrown_not_failed()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SiteFactsFetch.Fetch(Recorded, NoKey, Skagen, null, cts.Token));
    }

    // ── Kept in the model ───────────────────────────────────────────────────

    [Fact]
    public void Kept_as_json_and_read_back_the_same()
    {
        var sample = Sample();
        var json = sample.ToJson();
        Assert.Contains("\"version\":2", json);
        Assert.Contains("\"writtenBy\":\"" + Build.Version + "\"", json);
        Assert.DoesNotContain("isOk", json);
        var back = FetchedFacts.Parse(json);
        Assert.NotNull(back);
        Assert.Equal(json, back.ToJson());
        Assert.Equal(sample.FetchedUtc, back.FetchedUtc);
        Assert.Equal(DateTimeKind.Utc, back.FetchedUtc.Kind);
        Assert.Equal(sample.Planning.Value!.Frames.Count, back.Planning.Value!.Frames.Count);
        Assert.Equal(sample.Property.Buildings.Value!.Count, back.Property.Buildings.Value!.Count);
        Assert.Equal(sample.Property.Buildings.Value![0], back.Property.Buildings.Value![0]);
        Assert.Equal(sample.Property.Lot.Value!.AreaM2, back.Property.Lot.Value!.AreaM2);
        Assert.Equal(sample.Property.Ownership.Condominium, back.Property.Ownership.Condominium);
    }

    [Fact]
    public void The_new_parts_kept_too()
    {
        var f = SiteSample.Facts();
        var sample = Sample() with
        {
            PlanExtras = SitePart<SitePlanExtras>.Ok(new SitePlanExtras([new SitePlanProposal("0042", "Solcelleanlæg", new DateOnly(2026, 10, 1), null)],
                [new SiteGuideline(SiteGuidelineKind.Flooding, "Kyst")])),
            Property = Sample().Property with
            {
                Buildings = SitePart<IReadOnlyList<SiteBuilding>>.Ok([SiteSample.House with { Drainage = 30, WaterSupply = 1, Notes = "x" }]),
                Ownership = f.Ownership with { Bfe = SitePart<IReadOnlyList<string>>.Ok(["1234567"]), Owners = SitePart<IReadOnlyList<int>>.Ok([50]) },
            },
        };
        var back = FetchedFacts.Parse(sample.ToJson())!;
        Assert.Equal(sample.PlanExtras.Value!.Proposals, back.PlanExtras.Value!.Proposals);
        Assert.Equal(sample.PlanExtras.Value.Guidelines, back.PlanExtras.Value.Guidelines);
        Assert.Equal(sample.Property.Buildings.Value![0], back.Property.Buildings.Value![0]);
        Assert.Equal(["1234567"], back.Property.Ownership.Bfe.Value!);
        Assert.Equal([50], back.Property.Ownership.Owners.Value!);
    }

    // Facts stored without the basement and the negative floors still give a building right: the basement unknown
    // counts none, never an error.
    [Fact]
    public void Stored_without_the_basement_still_reckons()
    {
        var sample = Sample() with
        {
            Property = Sample().Property with { Buildings = SitePart<IReadOnlyList<SiteBuilding>>.Ok([SiteSample.House with { AtticM2 = 30, BasementM2 = 90, BasementDeepM2 = 30 }]) },
        };
        var json = sample.ToJson();
        var old = json.Replace(",\"basementM2\":90", "").Replace(",\"basementDeepM2\":30", "").Replace(",\"negativeFloorsM2\":null", "")
            .Replace(",\"basementUnknownM2\":null", "");
        Assert.NotEqual(json, old);
        Assert.DoesNotContain("basement", old);
        Assert.DoesNotContain("negativeFloors", old);
        var back = FetchedFacts.Parse(old)!;
        var house = back.Property.Buildings.Value!.Single();
        Assert.Equal(((double?)null, (double?)null, (double?)null), (house.BasementM2, house.BasementDeepM2, house.NegativeFloorsM2));
        var r = BuildingRight.Reckon(SiteFactsFetch.Facts(back, Skagen, null), SiteSample.Da);
        Assert.Equal((BuildingRightGap.None, 180.0, 0.0), (r.Gap, r.TotalM2, r.BasementM2));
    }

    // Facts stored before the lokalplan's and the delområde's own plot ratio fields still read: none of them known, and
    // the building right asks to fetch again rather than call the plan one without a figure.
    [Fact]
    public void Stored_without_the_plans_own_plot_ratio_still_reads()
    {
        var json = Sample().ToJson();
        var old = System.Text.RegularExpressions.Regex.Replace(json, ",\"maxPlotRatio\":[^,]*,\"plotRatioBasis\":null,\"complex\":false,\"byUse\":\\[\\]", "");
        old = old.Replace(",\"plotRatioBasis\":null,\"complex\":false,\"byUse\":null", "");
        Assert.DoesNotContain("complex", old);
        Assert.DoesNotContain("byUse", old);
        var back = FetchedFacts.Parse(old)!;
        var plan = back.Planning.Value!.LocalPlans[1];
        Assert.Equal(((double?)null, (int?)null, false, (IReadOnlyList<SitePlotRatioByUse>?)null), (plan.MaxPlotRatio, plan.PlotRatioBasis, plan.Complex, plan.ByUse));
        Assert.Equal(new SiteSubarea("B.3", null, null, null, null), plan.Subareas.Single());
        Assert.Equal(BuildingRightGap.PlansStale, BuildingRight.Reckon(SiteFactsFetch.Facts(back, Skagen, null), SiteSample.Da).Gap);
    }

    [Fact]
    public void Plans_own_plot_ratios_kept_and_read_back()
    {
        var p = SiteSample.Planning;
        var planning = p with
        {
            LocalPlans = [p.LocalPlans[1] with
            {
                PlotRatioBasis = 2, Complex = true, ByUse = [new SitePlotRatioByUse(1110, 30, 2), new SitePlotRatioByUse(null, 40, null)],
                Subareas = [new SiteSubarea("B.3", null, 25, null, null, 4, true, [new SitePlotRatioByUse(1120, 40, 3)])],
            }],
        };
        var back = FetchedFacts.Parse((Sample() with { Planning = SitePart<SitePlanning>.Ok(planning) }).ToJson())!.Planning.Value!.LocalPlans.Single();
        Assert.Equal((30.0, (int?)2, true), (back.MaxPlotRatio!.Value, back.PlotRatioBasis, back.Complex));
        Assert.Equal(planning.LocalPlans[0].ByUse!, back.ByUse!);
        var sub = back.Subareas.Single();
        Assert.Equal(((int?)4, true), (sub.PlotRatioBasis, sub.Complex));
        Assert.Equal(planning.LocalPlans[0].Subareas[0].ByUse!, sub.ByUse!);
    }

    [Fact]
    public void A_failed_part_keeps_its_why_and_no_value()
    {
        var sample = Sample() with { Planning = SitePart<SitePlanning>.Failed("Plandata zone: HTTP 503") };
        var back = FetchedFacts.Parse(sample.ToJson())!;
        Assert.Equal(SitePartStatus.Failed, back.Planning.Part.Status);
        Assert.Equal("Plandata zone: HTTP 503", back.Planning.Part.Why);
        Assert.Null(back.Planning.Value);
        Assert.False(back.Planning.IsOk);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"version\":3,\"planning\":{},\"planExtras\":{},\"property\":{}}")]
    [InlineData("{\"version\":2}")]
    // The right version with the parts missing: null, never a sheet that trips on them.
    [InlineData("{\"version\":2,\"planning\":{},\"planExtras\":{},\"property\":{}}")]
    [InlineData("{\"version\":2,\"planning\":{\"part\":{\"status\":\"Ok\"}},\"planExtras\":{\"part\":{\"status\":\"Ok\"}},\"property\":{\"buildings\":null}}")]
    // Version 1's layout, without the plan extras: fetched again, not half read.
    [InlineData("{\"version\":1,\"planning\":{\"part\":{\"status\":\"Ok\"}},\"property\":{}}")]
    public void What_cant_be_read_is_null_never_an_error(string? json) => Assert.Null(FetchedFacts.Parse(json));

    // ── The sheet's facts ───────────────────────────────────────────────────

    [Fact]
    public void Facts_put_together_with_the_models_own_parts()
    {
        var sample = Sample();
        var address = new SiteAddress("Testvej 1, 1234 Testby", 700000, 6200000, "0791");
        var facts = SiteFactsFetch.Facts(sample, address, null);
        Assert.Same(address, facts.Address);
        Assert.Equal(sample.Planning, facts.Planning);
        Assert.Same(sample.Property.Buildings, facts.Buildings);
        Assert.Same(sample.Property.Ownership, facts.Ownership);
        // Nothing kept in the model: those sections are left out, not failed.
        Assert.Equal(SitePartStatus.Skipped, facts.Roofs.Part.Status);
        Assert.Equal(SitePartStatus.Skipped, facts.Terrain.Part.Status);
        Assert.Equal("Viborg Kommune", facts.Archive!.Name);
        Assert.Equal(sample.FetchedUtc, facts.FetchedUtc);
    }

    [Fact]
    public void Without_a_municipality_there_is_no_archive()
    {
        var facts = SiteFactsFetch.Facts(Sample(), new SiteAddress("Testvej 1, 1234 Testby", 700000, 6200000, null), null);
        Assert.Null(facts.Archive);
    }
}
