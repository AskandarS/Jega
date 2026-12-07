using System.Globalization;

namespace Jega.Core.Tests;

public class SiteRulesTests
{
    private static readonly CultureInfo Da = SiteSample.Da;

    // ── Which max applies ────────────────────────────────────────────────────

    private static SitePlanning Plans(double? subareaRatio) => new("Byzone",
        [new SitePlanFrame("1.B.39", "Boligområde", null, 30, null, null, null, null)],
        [new SiteLocalPlan("1-21", "Lokalplan 1-21", null, null, null, [new SiteSubarea("U1", null, subareaRatio, null, null)])]);

    [Fact]
    public void Frame_when_the_subarea_has_none() =>
        Assert.Equal((30.0, "kommuneplanramme 1.B.39"), SiteRules.ApplicablePlanValue(Plans(null), s => s.MaxPlotRatio, f => f.MaxPlotRatio, Da));

    [Fact]
    public void Subarea_wins_over_the_frame() =>
        Assert.Equal((25.0, "lokalplan 1-21, delområde U1"), SiteRules.ApplicablePlanValue(Plans(25), s => s.MaxPlotRatio, f => f.MaxPlotRatio, Da));

    [Fact]
    public void No_plans_no_max() =>
        Assert.Equal(((double?)null, (string?)null),
            SiteRules.ApplicablePlanValue(new SitePlanning(null, [], []), s => s.MaxPlotRatio, f => f.MaxPlotRatio, Da));

    // Height and storeys: SiteSheetTests.Maximums_on_one_line_the_source_once_or_after_each (MaxLine).

    // ── Lokalplaner in the overview ──────────────────────────────────────────

    [Fact]
    public void Plans_listed_with_subarea_and_adopted_date() =>
        Assert.Equal("128 – Temalokalplan for helårsboligformål, vedtaget 08.02.2023\n051 – Lokalplan 051, delområde B.3",
            SiteRules.LocalPlansLine(SiteSample.Planning.LocalPlans, Da));

    [Fact]
    public void No_plan_says_so() =>
        Assert.Equal("Ingen lokalplan i Plandata.dk på stedet", SiteRules.LocalPlansLine([], Da));

    // ── Zone ──────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("Landzone", "Landzone – byggeri kræver som regel landzonetilladelse.")]
    [InlineData("Sommerhusområde", "Sommerhusområde – særlige regler for størrelse og bebyggelsesprocent.")]
    [InlineData("Byzone", null)]
    // No zone at the point: Plandata's zone map has only byzone and sommerhusområde, and the rest is landzone
    // (planloven § 34); but a gap in the map looks the same, so it is said as probable.
    [InlineData(null, "Ingen zone i Plandata.dk's zonekort – sandsynligvis landzone, hvor byggeri som regel kræver landzonetilladelse. Tjek zonen hos kommunen.")]
    public void Zone_warns_for_landzone_and_summer_houses(string? zone, string? expected) =>
        Assert.Equal(expected == null ? Array.Empty<string>() : [expected],
            Texts(SiteRules.ZoneWarnings(SitePart<SitePlanning>.Ok(SiteSample.Planning with { Zone = zone }), Da)));

    [Fact]
    public void Landzone_needs_a_permit_no_zone_and_summer_houses_are_to_check()
    {
        Assert.Equal(SiteObsLevel.Permit, SiteRules.ZoneWarnings(SitePart<SitePlanning>.Ok(SiteSample.Planning with { Zone = "Landzone" }), Da).Single().Level);
        Assert.Equal(SiteObsLevel.Check, SiteRules.ZoneWarnings(SitePart<SitePlanning>.Ok(SiteSample.Planning with { Zone = null }), Da).Single().Level);
        Assert.Equal(SiteObsLevel.Check, SiteRules.ZoneWarnings(SitePart<SitePlanning>.Ok(SiteSample.Planning with { Zone = "Sommerhusområde" }), Da).Single().Level);
    }

    private static IReadOnlyList<string> Texts(IEnumerable<SiteObs> obs) => obs.Select(o => o.Text).ToList();

    [Theory]
    [InlineData("Byzone", "Byzone")]
    [InlineData(null, "Ingen zone i Plandata.dk – sandsynligvis landzone")]
    public void Zone_as_Plandata_has_it_and_none_is_probably_landzone(string? zone, string expected) =>
        Assert.Equal(expected, SiteRules.ZoneText(SiteSample.Planning with { Zone = zone }, Da));

    [Fact]
    public void Zone_not_warned_when_Plandata_is_down() =>
        Assert.Empty(SiteRules.ZoneWarnings(SitePart<SitePlanning>.Failed("x"), Da));

    // ── The parts' notes ──────────────────────────────────────────────────────

    [Fact]
    public void Lot_parcels_down_only_the_own_parcel_counts() =>
        Assert.Equal(["Grundens øvrige jordstykker kunne ikke hentes (x) – grundareal og byggeret gælder kun adressens eget jordstykke."],
            Texts(SiteRules.PartNotes(SiteSample.Facts() with { LotParcels = SitePart<IReadOnlyList<string>>.Failed("x") }, Da)));

    [Fact]
    public void DAR_down_BBR_up_only_the_house_number_buildings() =>
        Assert.Equal(["Jordstykket kunne ikke hentes (x) – kun bygninger registreret på husnummeret er med."],
            Texts(SiteRules.PartNotes(SiteSample.Facts() with
            {
                Parcels = SitePart<IReadOnlyList<string>>.Failed("x"),
                Lot = SitePart<SiteLot>.Skipped(SitePart.Failed("x")),
                LotParcels = SitePart<IReadOnlyList<string>>.Skipped(SitePart.Failed("x")),
                Ejerlav = SitePart<string>.Ok(""),
            }, Da)));

    [Fact]
    public void Cases_down_said_with_the_risk() =>
        Assert.Equal(["Byggesager kunne ikke hentes (x) – en bygning under ombygning kan være talt med to gange (nu og efter sagen)."],
            Texts(SiteRules.PartNotes(SiteSample.Facts() with { Cases = SitePart<IReadOnlyList<SiteCase>>.Failed("x") }, Da)));

    [Fact]
    public void Ejerlav_down_said() =>
        Assert.Equal(["Ejerlavets navn kunne ikke hentes."], Texts(SiteRules.PartNotes(SiteSample.Facts() with { Ejerlav = SitePart<string>.Failed(null) }, Da)));

    [Fact]
    public void All_parts_ok_no_notes() => Assert.Empty(SiteRules.PartNotes(SiteSample.Facts(), Da));

    // ── The lot ───────────────────────────────────────────────────────────────

    private static readonly SiteLot SmallLot = new([SiteSample.Parcel("318u", 208)], 208, 0,
        [new SiteProtection(SiteProtectionKind.BeachProtection, SiteExtent.Part, 48), new SiteProtection(SiteProtectionKind.ProtectedForest, SiteExtent.Whole, 208)]);

    [Fact]
    public void Partial_and_whole_protection_worded() =>
        Assert.Equal([
            "Strandbeskyttelse på en del af grunden (48 m² af 208 m²) – tjek, hvor byggeriet skal ligge.",
            "Fredskov på hele grunden – byggeri kræver som regel dispensation."], Texts(SiteRules.LotWarnings(SmallLot, Da)));

    [Fact]
    public void Whole_protection_needs_a_permit_part_is_to_check() =>
        Assert.Equal([SiteObsLevel.Check, SiteObsLevel.Permit], SiteRules.LotWarnings(SmallLot, Da).Select(o => o.Level));

    [Fact]
    public void Road_area_warned() =>
        Assert.Equal(["35 m² af grunden er vejareal – det indgår i grundarealet ved bebyggelsesprocenten (BR18 § 454)."],
            Texts(SiteRules.LotWarnings(SmallLot with { RoadAreaM2 = 35, Protections = [] }, Da)));

    [Fact]
    public void Several_parcels_454_said() =>
        Assert.Equal(["Grunden består af 2 jordstykker, som er lagt sammen – de tæller kun samlet, hvis de er én samlet fast ejendom, grænser op til hinanden og ligger i samme zone (BR18 § 454)."],
            Texts(SiteRules.LotWarnings(SmallLot with { Parcels = [SiteSample.Parcel("5a", 500), SiteSample.Parcel("5b", 300)], Protections = [] }, Da)));

    [Fact]
    public void A_public_road_among_several_parcels_to_check() =>
        Assert.Equal("Matr. 7000b er et vejnummer (7000) – sandsynligvis offentlig vej; det er ikke regnet med i grundarealet. Tjek.",
            Texts(SiteRules.LotWarnings(SmallLot with { Parcels = [SiteSample.Parcel("5a", 500), SiteSample.Parcel("7000b", 300)], Protections = [] }, Da))[1]);

    [Fact]
    public void Provisional_parcel_to_check() =>
        Assert.Equal(new SiteObs(SiteObsLevel.Check, "Jordstykke 7c er foreløbigt i Matriklen – en udstykning eller arealoverførsel er i gang; areal og skel kan ændre sig.", "Matriklen"),
            SiteRules.LotWarnings(SmallLot with { Parcels = [SiteSample.Parcel("7c", 500) with { Provisional = true }], Protections = [] }, Da).Single());

    [Fact]
    public void No_protection_no_road_one_parcel_no_warnings()
    {
        Assert.Empty(SiteRules.LotWarnings(SmallLot with { Protections = [] }, Da));
        Assert.Empty(SiteRules.LotWarnings(null, Da));
    }

    // ── Ownership ─────────────────────────────────────────────────────────────

    private static SiteOwnership Own(string? agricultural, bool? condominium, bool? foreign) => new(
        agricultural == null ? SitePart<string>.Failed("x") : SitePart<string>.Ok(agricultural),
        condominium is { } c ? SitePart<bool>.Ok(c) : SitePart<bool>.Skipped(SitePart.Failed("x")),
        foreign is { } f ? SitePart<bool>.Ok(f) : SitePart<bool>.Failed("x"),
        SitePart<IReadOnlyList<string>>.Ok([]), SitePart<IReadOnlyList<int>>.Ok([]));

    [Fact]
    public void Plain_property_no_ownership_warnings() => Assert.Empty(SiteRules.OwnershipWarnings(Own("", false, false), Da));

    [Fact]
    public void All_three_found() => Assert.Equal(3, SiteRules.OwnershipWarnings(Own("Landbrug", true, true), Da).Count);

    [Fact]
    public void Condominium_worded() =>
        Assert.Equal(["Ejendommen er opdelt i ejerlejligheder – ejerforeningen skal som regel give samtykke."],
            Texts(SiteRules.OwnershipWarnings(Own("", true, false), Da)));

    [Fact]
    public void Agricultural_worded() =>
        Assert.Equal(["Landbrugsnotering (Landbrug) – særlige regler for byggeri på landbrugsejendomme."],
            Texts(SiteRules.OwnershipWarnings(Own("Landbrug", false, false), Da)));

    [Fact]
    public void Unknown_is_said_never_taken_as_no() =>
        Assert.Equal(["Kunne ikke tjekkes ved hentningen: fremmed grund, landbrugsnotering."], Texts(SiteRules.OwnershipWarnings(Own(null, false, null), Da)));

    // ── The buildings' own ────────────────────────────────────────────────────

    [Fact]
    public void No_asbestos_and_no_listing_no_warning() =>
        Assert.Empty(SiteRules.BuildingsWarnings([SiteSample.House with { Asbestos = 5 }], SiteSample.Codes, Da));

    [Fact]
    public void Fibercement_that_may_contain_asbestos_warned() =>
        Assert.Equal(["Fritliggende enfamiliehus (bygning 1): tag af fibercement, som kan indeholde asbest."],
            Texts(SiteRules.BuildingsWarnings([SiteSample.House with { Number = 1, RoofMaterial = 3, WallMaterial = 1 }], SiteSample.Codes, Da)));

    [Fact]
    public void Fibercement_on_both_said_once() =>
        Assert.Equal(["tag og ydervæg af fibercement, som kan indeholde asbest."],
            Texts(SiteRules.BuildingWarnings(SiteSample.House with { RoofMaterial = 3, WallMaterial = 3 }, SiteSample.Codes, Da)));

    [Fact]
    public void Fibercement_not_when_BBR_says_there_is_no_asbestos() =>
        Assert.Empty(SiteRules.BuildingWarnings(SiteSample.House with { Asbestos = 5, RoofMaterial = 3 }, SiteSample.Codes, Da));

    [Fact]
    public void FBB_reference_without_a_listing_code_warned() =>
        Assert.Equal(["BBR henviser til en registrering af bevaringsværdi (FBB). Tjek den i FBB før skitsen."],
            Texts(SiteRules.BuildingWarnings(SiteSample.House with { ConservationRef = true }, SiteSample.Codes, Da)));

    [Fact]
    public void Listing_and_asbestos_by_their_codes() =>
        Assert.Equal(["Bygningen bevaringsværdig.", "Asbestholdigt tagdækningsmateriale (BBR)."],
            Texts(SiteRules.BuildingWarnings(SiteSample.SemiDetached, SiteSample.Codes, Da)));

    [Fact]
    public void A_code_not_in_the_list_is_said_as_a_code() =>
        Assert.Equal(["kode 99."], Texts(SiteRules.BuildingWarnings(SiteSample.House with { Listed = 99 }, SiteSample.Codes, Da)));

    [Theory]
    [InlineData(1, SiteObsLevel.Permit)]
    [InlineData(6, SiteObsLevel.Permit)]
    [InlineData(8, SiteObsLevel.Check)]
    [InlineData(3, SiteObsLevel.Check)]
    public void Fredet_needs_a_permit_bevaringsvaerdig_is_to_check(int code, SiteObsLevel level) =>
        Assert.Equal(level, SiteRules.BuildingWarnings(SiteSample.House with { Listed = code }, SiteSample.Codes, Da).Single().Level);

    // ── Plans, afløb, notes (F) ──────────────────────────────────────────────

    private static readonly SitePlanExtras Proposal = new([new SitePlanProposal("0042", "0042 Solcelleanlæg ved Testby", new DateOnly(2026, 10, 1), null)], []);

    private static readonly DateOnly Today = new(2026, 11, 4);

    [Fact]
    public void Proposal_needs_a_permit_named_once_with_its_date() =>
        Assert.Equal(new SiteObs(SiteObsLevel.Permit,
            "Lokalplanforslag 0042 Solcelleanlæg ved Testby, offentliggjort 01.10.2026, på stedet – mens forslaget gælder, må der ikke bygges noget, der foregriber det (planlovens § 17). Læs forslaget.", "Plandata.dk"),
            SiteRules.PlanWarnings(SitePart<SitePlanning>.Ok(SiteSample.Planning), SitePart<SitePlanExtras>.Ok(Proposal), Today, Da).Single());

    [Fact]
    public void Proposal_without_a_date_still_a_permit() =>
        Assert.StartsWith("Lokalplanforslag 0042 på stedet", SiteRules.PlanWarnings(SitePart<SitePlanning>.Ok(SiteSample.Planning),
            SitePart<SitePlanExtras>.Ok(new SitePlanExtras([new SitePlanProposal("0042", null, null, null)], [])), Today, Da).Single().Text);

    [Fact]
    public void Proposal_over_a_year_old_is_to_check_not_a_ban()
    {
        var old = new SitePlanExtras([new SitePlanProposal("0042", null, new DateOnly(2025, 9, 1), null)], []);
        var obs = SiteRules.PlanWarnings(SitePart<SitePlanning>.Ok(SiteSample.Planning), SitePart<SitePlanExtras>.Ok(old), Today, Da).Single();
        Assert.Equal(SiteObsLevel.Check, obs.Level);
        Assert.StartsWith("Lokalplanforslag 0042, offentliggjort 01.09.2025, ligger stadig i Plandata.dk", obs.Text);
    }

    [Fact]
    public void Extras_down_said_never_taken_as_none()
    {
        var obs = SiteRules.PlanWarnings(SitePart<SitePlanning>.Ok(SiteSample.Planning), SitePart<SitePlanExtras>.Failed("Plandata lokalplanforslag: HTTP 500"), Today, Da).Single();
        Assert.Equal(SiteObsLevel.Check, obs.Level);
        Assert.Equal("Lokalplanforslag, oversvømmelse og kulturmiljø kunne ikke hentes (Plandata lokalplanforslag: HTTP 500) – slå dem op på plandata.dk før skitsen.", obs.Text);
    }

    [Fact]
    public void Preservation_flooding_culture_are_to_check()
    {
        var planning = SiteSample.Planning with { LocalPlans = [SiteSample.Planning.LocalPlans[0] with { Preservation = "§ 6.2 Bygningen må ikke nedrives." }] };
        var extras = new SitePlanExtras([], [new SiteGuideline(SiteGuidelineKind.Flooding, "Kyst"), new SiteGuideline(SiteGuidelineKind.Flooding, "Å"),
            new SiteGuideline(SiteGuidelineKind.CulturalEnvironment, null)]);
        var w = SiteRules.PlanWarnings(SitePart<SitePlanning>.Ok(planning), SitePart<SitePlanExtras>.Ok(extras), Today, Da);
        Assert.All(w, o => Assert.Equal(SiteObsLevel.Check, o.Level));
        Assert.Equal(3, w.Count);
        Assert.Equal("Lokalplan 128, feltet om bevaring: \"§ 6.2 Bygningen må ikke nedrives.\" – læs planen før ændringer af facade eller tag og før nedrivning.", w[0].Text);
    }

    [Fact]
    public void Preservation_text_quoted_as_it_is_even_when_it_says_none() =>
        Assert.Contains("\"Der er ingen bestemmelser\"", SiteRules.PlanWarnings(
            SitePart<SitePlanning>.Ok(SiteSample.Planning with { LocalPlans = [SiteSample.Planning.LocalPlans[0] with { Preservation = "Der er ingen bestemmelser" }] }),
            SitePart<SitePlanExtras>.Ok(new SitePlanExtras([], [])), Today, Da).Single().Text);

    [Fact]
    public void Long_text_cut_at_a_word()
    {
        var text = string.Join(" ", Enumerable.Repeat("bevaringsværdig", 20));
        var cut = SiteRules.Shorten(text, SiteRules.PreservationChars);
        Assert.True(cut.Length <= SiteRules.PreservationChars);
        Assert.EndsWith("bevaringsværdig…", cut);
        Assert.Equal("kort", SiteRules.Shorten("kort", 10));
    }

    [Fact]
    public void Plans_down_no_preservation_warning_extras_down_said_once() =>
        Assert.Single(SiteRules.PlanWarnings(SitePart<SitePlanning>.Failed("x"), SitePart<SitePlanExtras>.Failed("x"), Today, Da));

    [Fact]
    public void Abbreviations_keep_their_capitals_when_run_on()
    {
        string? Codes(string list, int code, CultureInfo _) => code == 101 ? "SOP: Minirenseanlæg med direkte udledning" : "Nedsivning";
        Assert.StartsWith("Afløb: SOP: Minirenseanlæg med direkte udledning, ikke", SiteRules.DrainageWarnings([SiteSample.House with { Drainage = 101 }], Codes, Da).Single().Text);
        Assert.StartsWith("Afløb: nedsivning, ikke", SiteRules.DrainageWarnings([SiteSample.House with { Drainage = 30 }], Codes, Da).Single().Text);
    }

    [Fact]
    public void A_secondary_buildings_drainage_gives_no_warning() =>
        Assert.Empty(SiteRules.DrainageWarnings([SiteSample.House with { Drainage = 10 }, SiteSample.Carport with { Drainage = 90 }], SiteSample.Codes, Da));

    [Theory]
    [InlineData("1.B.39", "1.B.39 Boligområde", "1.B.39 Boligområde")]
    [InlineData("1.B.39", "Boligområde", "1.B.39 Boligområde")]
    [InlineData("1.B.39", null, "1.B.39")]
    [InlineData(null, "Boligområde", "Boligområde")]
    public void Plan_number_said_once(string? number, string? name, string expected) => Assert.Equal(expected, SiteRules.PlanName(number, name));

    [Fact]
    public void Drainage_not_public_to_check_public_none()
    {
        var w = SiteRules.DrainageWarnings([SiteSample.House with { Drainage = 30 }, SiteSample.Carport with { Drainage = 30 }, SiteSample.Garage with { Drainage = 10 }], SiteSample.Codes, Da);
        Assert.Equal(SiteObsLevel.Check, w.Single().Level);
        Assert.StartsWith("Afløb: nedsivning, ikke offentlig kloak", w.Single().Text);
    }

    [Fact]
    public void Several_kinds_of_drainage_one_line()
    {
        var w = SiteRules.DrainageWarnings([SiteSample.House with { Drainage = 30 }, SiteSample.SemiDetached with { Drainage = 20 }],
            (list, code, _) => code == 30 ? "Nedsivning" : "Samletank", Da);
        Assert.StartsWith("Afløb: nedsivning; samletank, ikke offentlig kloak", w.Single().Text);
    }

    [Fact]
    public void Large_areas_with_thousands_grouped() =>
        Assert.Equal("Fredskov på en del af grunden (5.600 m² af 241.809 m²) – tjek, hvor byggeriet skal ligge.",
            SiteRules.LotWarnings(new SiteLot([SiteSample.Parcel("1a", 241809)], 241809, 0, [new SiteProtection(SiteProtectionKind.ProtectedForest, SiteExtent.Part, 5600)]), Da)
                .Single().Text);

    [Fact]
    public void BBR_notes_good_to_know_as_written() =>
        Assert.Equal(new SiteObs(SiteObsLevel.Know, "BBR-notat på Fritliggende enfamiliehus: \"Kælder ikke godkendt til beboelse.\"", "BBR"),
            SiteRules.NoteWarnings([SiteSample.House with { Notes = " Kælder ikke godkendt til beboelse. " }, SiteSample.Carport], SiteSample.Codes, Da).Single());

    // ── Names ─────────────────────────────────────────────────────────────────

    [Fact]
    public void Building_under_construction_named_so() =>
        Assert.Equal("Fritliggende enfamiliehus (bygning 3) – under opførelse",
            SiteRules.BuildingName(SiteSample.House with { Number = 3, Status = 3 }, SiteSample.Codes, Da));

    [Fact]
    public void Unknown_use_code_shown_as_a_code() =>
        Assert.Equal("anvendelseskode 998", SiteRules.BuildingName(SiteSample.House with { UseCode = 998 }, SiteSample.Codes, Da));

    [Fact]
    public void No_use_code_unknown_use() =>
        Assert.Equal("ukendt anvendelse", SiteRules.BuildingName(SiteSample.House with { UseCode = null }, SiteSample.Codes, Da));

    [Fact]
    public void Use_code_from_the_list() =>
        Assert.Equal("Bygning 4: Bygning til detailhandel", SiteRules.BuildingHeading(SiteSample.House with { UseCode = 322, Number = 4 }, SiteSample.Codes, Da));

    // ── Integrated ───────────────────────────────────────────────────────────

    [Fact]
    public void Integrated_counts_only_outside_9xx() =>
        Assert.Equal(30, SiteRules.IntegratedM2([SiteSample.House with { IntegratedGarageM2 = 18, IntegratedCarportM2 = 12 },
            SiteSample.Carport with { IntegratedShedM2 = 5 }]));

    // ── Cases ────────────────────────────────────────────────────────────────

    private static readonly SiteBuilding Old = SiteSample.House with { Id = "b1", Number = 1, FloorAreaM2 = 117 };
    private static readonly SiteBuilding Future = SiteSample.House with { Id = "b2", Number = 1, Status = 3, FloorAreaM2 = 103 };

    [Fact]
    public void Case_worded_with_the_Danish_date() =>
        Assert.Equal(["S2026-0001 – bygning 1: 117 m² i dag, sagen angiver 103 m² (tilladelse 28.05.2026, ikke påbegyndt)"],
            SiteRules.CaseLines([new SiteCase("S2026-0001", 3, new DateOnly(2026, 5, 28), null, [new SiteCaseChange(Future, "b1")])], [Old], SiteSample.Codes, Da));

    [Fact]
    public void Demolition_new_building_and_started() =>
        Assert.Equal([
            "S2026-1 – bygning 1 nedrives (påbegyndt 02.03.2026)",
            "Byggesag – ny bygning: carport (bygning 3), 30 m² (ingen tilladelse endnu)",
            // Neither area known, as BBR can have it: only that it changes.
            "S2026-3 – en bygning ændres, intet areal i BBR (ingen tilladelse endnu)"],
            SiteRules.CaseLines([
                new SiteCase("S2026-1", 6, new DateOnly(2026, 1, 5), new DateOnly(2026, 3, 2), [new SiteCaseChange(Future, "b1")]),
                new SiteCase(null, 3, null, null, [new SiteCaseChange(SiteSample.Carport with { Number = 3, Status = 3 }, null)]),
                new SiteCase("S2026-3", 3, null, null, [new SiteCaseChange(null, "gone")])], [Old], SiteSample.Codes, Da));

    // BBR can give a case a negative floor area, and one case can cover several buildings (as DTU's does).
    [Fact]
    public void Negative_area_marked_and_one_case_on_several_buildings_one_line() =>
        Assert.Equal(["S2026-9 – bygning 1: 117 m² i dag, sagen angiver -392 m² (negativt i BBR); bygning 2: intet areal i BBR i dag, sagen angiver 40 m² (ingen tilladelse endnu)"],
            SiteRules.CaseLines([
                new SiteCase("S2026-9", 3, null, null, [new SiteCaseChange(Future with { FloorAreaM2 = -392 }, "b1")]),
                new SiteCase("S2026-9", 3, null, null, [new SiteCaseChange(Future with { Id = "b4", Number = 2, FloorAreaM2 = 40 }, "b3")])],
                [Old, SiteSample.House with { Id = "b3", Number = 2, FloorAreaM2 = null }], SiteSample.Codes, Da));

    // One number with a demolition and an extension: two lines, each its own word; an empty number is none.
    [Fact]
    public void One_number_of_two_kinds_two_lines_and_an_empty_number_none() =>
        Assert.Equal([
            "S1 – bygning 1 nedrives (ingen tilladelse endnu)",
            "S1 – bygning 2: intet areal i BBR i dag, sagen angiver 40 m² (ingen tilladelse endnu)",
            "Byggesag – ny bygning: carport (bygning 3), 30 m² (ingen tilladelse endnu)",
            "Byggesag – ny bygning: carport (bygning 4), 30 m² (ingen tilladelse endnu)"],
            SiteRules.CaseLines([
                new SiteCase("S1", 6, null, null, [new SiteCaseChange(Future, "b1")]),
                new SiteCase("S1", 3, null, null, [new SiteCaseChange(Future with { Id = "b4", Number = 2, FloorAreaM2 = 40 }, "b3")]),
                new SiteCase("", 3, null, null, [new SiteCaseChange(SiteSample.Carport with { Number = 3, Status = 3 }, null)]),
                new SiteCase("", 3, null, null, [new SiteCaseChange(SiteSample.Carport with { Number = 4, Status = 3 }, null)])],
                [Old, SiteSample.House with { Id = "b3", Number = 2, FloorAreaM2 = null }], SiteSample.Codes, Da));

    [Theory]
    [InlineData("F127", "Lokalplanforslag F127 Boliger ved åen", "F127 Boliger ved åen")]
    [InlineData("051", "Lokalplan 051", "051 Lokalplan 051")]
    [InlineData("128", "128 Temalokalplan", "128 Temalokalplan")]
    [InlineData("3B23", "Kommuneplanramme 3B23 Centerområde", "3B23 Centerområde")]
    public void Plan_name_says_its_kind_and_number_once(string number, string name, string expected) =>
        Assert.Equal(expected, SiteRules.PlanName(number, name));

    [Theory]
    [InlineData("Delområde III", "delområde", "III")]
    [InlineData("delområde 2", "delområde", "2")]
    [InlineData("Lokalplan 65", "lokalplan", "65")]
    [InlineData("Delområde", "delområde", "Delområde")]
    [InlineData("B.3", "delområde", "B.3")]
    public void Number_without_its_own_word(string number, string word, string expected) =>
        Assert.Equal(expected, Plandata.Bare(number, word));

    // Vand and afløb from the grund (BBR_Grund), live at Skagens Museum: none on the buildings, 1 and 10 on the grund.
    [Fact]
    public void Water_and_drainage_from_the_grund_only_where_the_building_has_none()
    {
        var none = SiteSample.House with { WaterSupply = null, Drainage = null };
        Assert.Equal((1, 10), (PropertyRows.WithGroundWater(none, 1, 10).WaterSupply, PropertyRows.WithGroundWater(none, 1, 10).Drainage));
        // The building's own wins; "registreret på bygninger" (7, 75) on the building is none; on the grund it says nothing.
        var own = SiteSample.House with { WaterSupply = 3, Drainage = 30 };
        Assert.Equal((3, 30), (PropertyRows.WithGroundWater(own, 1, 10).WaterSupply, PropertyRows.WithGroundWater(own, 1, 10).Drainage));
        var onBuildings = SiteSample.House with { WaterSupply = 7, Drainage = 75 };
        Assert.Equal((1, 10), (PropertyRows.WithGroundWater(onBuildings, 1, 10).WaterSupply, PropertyRows.WithGroundWater(onBuildings, 1, 10).Drainage));
        Assert.Equal((null, null), (PropertyRows.WithGroundWater(none, 7, 75).WaterSupply, PropertyRows.WithGroundWater(none, 7, 75).Drainage));
    }

    // ── Terrain ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0.2, "flad grund")]
    [InlineData(0.3, "let skrånende")]
    [InlineData(0.99, "let skrånende")]
    [InlineData(1.4, "skrånende: niveauer, trapper eller støttemure kan blive nødvendige")]
    public void Terrain_word(double fall, string expected) => Assert.Equal(expected, SiteRules.TerrainWord(fall, Da));
}
