using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Jega.Core.Tests;

public class SiteSheetTests
{
    private static readonly CultureInfo Da = SiteSample.Da;

    private static SiteSheet Sheet(SiteFacts facts, CultureInfo? language = null) => SiteSheetBuilder.Build(facts, SiteSample.Codes, language ?? Da);

    private static SiteSection Section(SiteSheet sheet, string title) => sheet.Sections.Single(s => s.Title == title);

    // "Kort fortalt" as a section, so its lines are found by label like the others'.
    private static SiteSection Overview(SiteFacts facts) => new(Sheet(facts).Overview.Title, Sheet(facts).Overview.Facts);

    private static IReadOnlyList<SiteObs> Obs(SiteFacts facts) => Sheet(facts).Overview.Obs;

    private static SiteSection Plans(SiteFacts facts) => Section(Sheet(facts), "Planer");

    private static SiteSection Property(SiteFacts facts) => Section(Sheet(facts), "Grund og ejendom");

    private static SiteSection Buildings(SiteFacts facts) => Section(Sheet(facts), "Bygninger");

    private static SiteSection RoofsAndTerrain(SiteFacts facts) => Section(Sheet(facts), "Tag og terræn");

    private static SiteLine Line(SiteSection section, string label) => section.Lines.Single(l => l.Label == label);

    private static IReadOnlyList<string> Texts(SiteSection section) => section.Lines.Select(l => l.Text).ToList();

    private static SitePart<IReadOnlyList<SiteBuilding>> With(params SiteBuilding[] buildings) => SitePart<IReadOnlyList<SiteBuilding>>.Ok(buildings);

    // ── The sections ─────────────────────────────────────────────────────────

    [Fact]
    public void Overview_then_the_details_in_their_order()
    {
        var facts = SiteSample.Facts() with
        {
            Cases = SitePart<IReadOnlyList<SiteCase>>.Ok([new SiteCase("S1", 3, null, null, [])]),
            Roofs = SitePart<IReadOnlyList<SiteRoof>>.Ok([new SiteRoof(0, 0, null, 16, 15, null, 10)]),
            Terrain = SitePart<SiteTerrain>.Ok(new SiteTerrain(9, 11, null, null)),
            Archive = new SiteArchive("0791", "Viborg Kommune", "FilArkiv", "https://public.filarkiv.dk/791"),
        };
        var sheet = Sheet(facts);
        Assert.Equal("Resumé", sheet.Overview.Title);
        Assert.Equal(["Planer", "Grund og ejendom", "Bygninger", "Åbne byggesager", "Tag og terræn", "Eksisterende tegninger"],
            sheet.Sections.Select(s => s.Title));
        Assert.Equal(["kommuneplanramme, lokalplan, forslag", "matrikel, BFE, ejerforhold", "2", "1", "vejledende, Danmarks Højdemodel", "byggesagsarkiv"],
            sheet.Sections.Select(s => s.Hint));
        Assert.Equal("Kilder: Adressevælger (Klimadatastyrelsen), Plandata.dk (Plan- og Landdistriktsstyrelsen og kommunerne) og Datafordeleren: Bygnings- og Boligregistret (BBR) og Matriklen (Geodatastyrelsen). Vejledende: tjek i kilderne; planens pdf gælder.", sheet.Credit);
    }

    // ── Resumé ───────────────────────────────────────────────────────────────

    [Fact]
    public void Overview_the_same_lines_for_every_site()
    {
        var o = Overview(SiteSample.Facts());
        Assert.Equal(["Kommune", "Zone", "Lokalplan", "Kommuneplanramme", "Maks. bebyggelse", "Grund", "Bygninger", "Afløb og vand", "Byggeret", "Ejerforhold", "Byggesager"], o.Lines.Select(l => l.Label));
        Assert.Equal("ikke registreret i BBR", Line(o, "Ejerforhold").Text);
        Assert.Equal("Høje Taastrup (0169)", Line(o, "Kommune").Text);
        Assert.Equal("Byzone", Line(o, "Zone").Text);
        Assert.Equal("128 – Temalokalplan for helårsboligformål, vedtaget 08.02.2023\n051 – Lokalplan 051, delområde B.3", Line(o, "Lokalplan").Text);
        Assert.Equal("1.B.39 Boligområde", Line(o, "Kommuneplanramme").Text);
        Assert.Equal("bebyggelsesprocent 30 % (lokalplan 051)", Line(o, "Maks. bebyggelse").Text);
        Assert.Equal("matr. 12a, Taastrup By, Taastrup, 800 m²", Line(o, "Grund").Text);
        Assert.Equal("Fritliggende enfamiliehus, opført 1972, 150 m²\nCarport, opført 2005, 30 m²", Line(o, "Bygninger").Text);
        Assert.Equal("Afløb ikke registreret i BBR · vand ikke registreret i BBR", Line(o, "Afløb og vand").Text);
        Assert.Equal("Ingen åbne", Line(o, "Byggesager").Text);
        Assert.DoesNotContain(o.Lines, l => l.Kind is SiteLineKind.Warning or SiteLineKind.Down);
        Assert.Empty(Obs(SiteSample.Facts()));
    }

    [Fact]
    public void Maximums_on_one_line_the_source_once_or_after_each()
    {
        var noLocalPlan = SiteSample.TallPlanning(null) with { LocalPlans = [] };
        Assert.Equal("bebyggelsesprocent 30 % · højde 8,5 m · 2 etager (kommuneplanramme 1.B.39)",
            Line(Overview(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Ok(noLocalPlan) }), "Maks. bebyggelse").Text);
        Assert.Equal("bebyggelsesprocent 30 % (lokalplan 051) · højde 5 m (lokalplan 051, delområde B.3) · 2 etager (kommuneplanramme 1.B.39)",
            Line(Overview(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Ok(SiteSample.TallPlanning(5)) }), "Maks. bebyggelse").Text);
        Assert.Equal("ikke angivet i Plandata.dk",
            Line(Overview(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Ok(new SitePlanning("Byzone", [], [])) }), "Maks. bebyggelse").Text);
    }

    // The plot ratio in the building right's order: under a lokalplan without one, never the frame's.
    [Fact]
    public void The_maximum_s_plot_ratio_not_the_frame_s_under_a_local_plan_without_one()
    {
        var planning = SiteSample.TallPlanning(null) with
        {
            LocalPlans = [SiteSample.Planning.LocalPlans[0], SiteSample.Planning.LocalPlans[1] with { MaxPlotRatio = null }],
        };
        Assert.Equal("højde 8,5 m · 2 etager (kommuneplanramme 1.B.39)",
            Line(Overview(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Ok(planning) }), "Maks. bebyggelse").Text);
    }

    // ── Byggeret ─────────────────────────────────────────────────────────────

    [Fact]
    public void Building_right_house_and_carport_180_of_800_m2_under_30_percent()
    {
        var line = Line(Overview(SiteSample.Facts()), "Byggeret");
        Assert.Equal("bebygget ca. 23 % af maks. 30 % → ca. 60 m² etageareal tilbage", line.Text);
        Assert.Equal("algoritmisk beregnet, vejledende, uden BR18-fradrag", line.Note);
        var en = Sheet(SiteSample.Facts(), CultureInfo.InvariantCulture).Overview.Facts.Single(l => l.Label == "Building right");
        Assert.Equal("built approx. 23% of max. 30% → approx. 60 m² floor area left", en.Text);
        Assert.Equal("computed by algorithm, indicative, without BR18's deductions", en.Note);
    }

    [Fact]
    public void Building_right_above_the_max_said_neutrally() =>
        Assert.Equal("bebygget ca. 38 %, over planens maks. 30 % med ca. 60 m² etageareal",
            Line(Overview(SiteSample.Facts() with { Buildings = With(SiteSample.House with { FloorAreaM2 = 300 }) }), "Byggeret").Text);

    // Check and Know are both "Info": copied as one group, not the heading twice.
    [Fact]
    public void Check_and_know_are_copied_as_one_info_group()
    {
        var facts = SiteSample.Facts() with { Lot = SitePart<SiteLot>.Ok(new SiteLot([SiteSample.Parcel("12a", 800)], 800, 50, [])) };
        var sheet = Sheet(facts with { Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with { Zone = "Sommerhusområde" }) });
        Assert.Contains(sheet.Overview.Obs, o => o.Level == SiteObsLevel.Check);
        Assert.Contains(sheet.Overview.Obs, o => o.Level == SiteObsLevel.Know);
        var text = SiteSheetText.Plain("Testvej 1", sheet, DateTime.UtcNow, Da).Split(Environment.NewLine);
        Assert.Single(text, l => l == "INFO");
    }

    // The caveat in brackets when copied, as plain text has no grey italic.
    [Fact]
    public void Building_right_s_caveat_copied_in_brackets()
    {
        var text = SiteSheetText.Plain("Testvej 1, 1234 Testby", Sheet(SiteSample.Facts()), new DateTime(2026, 11, 7, 9, 0, 0, DateTimeKind.Utc), Da, details: true)
            .Split(Environment.NewLine);
        Assert.Contains("Byggeret: bebygget ca. 23 % af maks. 30 % → ca. 60 m² etageareal tilbage (algoritmisk beregnet, vejledende, uden BR18-fradrag)", text);
        // The note under Bygninger, a note alone: no brackets.
        Assert.Contains(text, l => l.StartsWith("Algoritmisk beregnet ud fra BBR, Matriklen og Plandata.dk – vejledende. Grundarealet", StringComparison.Ordinal));
    }

    [Fact]
    public void Building_right_says_the_high_basement_as_it_says_the_attic()
    {
        string Right(SiteBuilding house, CultureInfo c) => Sheet(SiteSample.Facts() with { Buildings = With(house) }, c).Overview.Facts
            .Single(l => l.Label is "Byggeret" or "Building right").Text;
        var house = SiteSample.House with { AtticM2 = 30, BasementM2 = 90, BasementDeepM2 = 30, BasementUnknownM2 = 0 };
        Assert.Equal("bebygget ca. 30 % (heraf 30 m² udnyttet tagetage og 60 m² kælder med loft over 1,25 m over terræn) af maks. 30 % → ca. 0 m² etageareal tilbage",
            Right(house, SiteSample.Da));
        Assert.Equal("built approx. 30% (of which 30 m² used attic and 60 m² basement with its ceiling more than 1.25 m above the terrain) of max. 30% → approx. 0 m² floor area left",
            Right(house, CultureInfo.InvariantCulture));
        Assert.Equal("bebygget ca. 26 % (heraf 60 m² kælder med loft over 1,25 m over terræn) af maks. 30 % → ca. 30 m² etageareal tilbage",
            Right(house with { AtticM2 = 0 }, SiteSample.Da));
        // Only the low part: nothing added, the line as without a basement.
        Assert.Equal("bebygget ca. 19 % af maks. 30 % → ca. 90 m² etageareal tilbage",
            Right(house with { AtticM2 = 0, BasementDeepM2 = 90 }, SiteSample.Da));
    }

    // T1-2: the basement without eta022 out of the figure, in the line's note with what it would make.
    [Fact]
    public void Building_right_s_basement_without_a_height_in_the_note()
    {
        var facts = SiteSample.Facts() with { Buildings = With(SiteSample.House with { BasementM2 = 90, BasementDeepM2 = 0, BasementUnknownM2 = 90 }) };
        var line = Line(Overview(facts), "Byggeret");
        Assert.Equal("bebygget ca. 19 % af maks. 30 % → ca. 90 m² etageareal tilbage", line.Text);
        Assert.Equal("+ 90 m² kælder, som BBR ikke angiver højden af; tæller kun, hvis loftet er over 1,25 m over terræn (så ca. 30 %); "
            + "algoritmisk beregnet, vejledende, uden BR18-fradrag", line.Note);
        var en = Sheet(facts, CultureInfo.InvariantCulture).Overview.Facts.Single(l => l.Label == "Building right");
        Assert.StartsWith("+ 90 m² basement BBR gives no height for; counts only if its ceiling is more than 1.25 m above the terrain (then approx. 30%)", en.Note);
        Assert.Contains("Bebygget 150 m², etageareal 150 m², 1 etage, kælder 90 m², som BBR ikke angiver højden af", Texts(Buildings(facts)));
    }

    [Fact]
    public void Building_right_s_basement_under_Bygninger_the_low_part_with_the_rule()
    {
        var b = Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.House with { BasementM2 = 90, BasementDeepM2 = 30, BasementUnknownM2 = 0 }) });
        var at = b.Lines.ToList().FindIndex(l => l.Text == "Byggeret, vejledende (algoritmisk opslag)");
        Assert.Equal([
            "Etageareal: 210 m²: etageareal i BBR 150 m² + udnyttet tagetage 0 m² + kælder med loft over 1,25 m over terræn 60 m²",
            "Kælder, tæller ikke: 30 m² med loft under 1,25 m over terræn (BR18 § 455, stk. 3, nr. 1)",
            "Grundareal: 800 m² (Matriklen)"], b.Lines.Skip(at + 1).Take(3).Select(l => $"{l.Label}: {l.Text}"));
        Assert.Contains("Bebygget 150 m², etageareal 150 m², 1 etage, kælder 90 m², heraf 30 m² med loft under 1,25 m over terræn", Texts(b));
        Assert.DoesNotContain(Buildings(SiteSample.Facts()).Lines, l => l.Label == "Kælder, tæller ikke" || l.Text.Contains("kælder"));
    }

    // One row low, one without eta022: each part said, the unknown on its own line.
    [Fact]
    public void Building_right_s_basement_partly_without_a_height_under_Bygninger()
    {
        var b = Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.House with { BasementM2 = 150, BasementDeepM2 = 60, BasementUnknownM2 = 90 }) });
        Assert.Contains("Bebygget 150 m², etageareal 150 m², 1 etage, kælder 150 m², heraf 60 m² med loft under 1,25 m over terræn og 90 m², "
            + "som BBR ikke angiver højden af", Texts(b));
        Assert.Equal("90 m², som BBR ikke angiver højden af; tæller kun, hvis loftet er over 1,25 m over terræn (BR18 § 455, stk. 3, nr. 1)",
            Line(b, "Kælder, højde ukendt").Text);
        Assert.Equal("18,8 % (etageareal / grundareal); 30 %, hvis kælderen af ukendt højde tæller", Line(b, "Bebyggelsesprocent i dag").Text);
        Assert.Equal("ca. 90 m²; ca. 0 m², hvis kælderen af ukendt højde tæller", Line(b, "Tilbage").Text);
    }

    // BBR answered with no standing building: all the plan allows, its figures under Bygninger; the floors don't matter.
    [Fact]
    public void Building_right_on_an_empty_lot_is_what_the_plan_allows()
    {
        var empty = SiteSample.Facts() with { Buildings = With(), Floors = SitePart.Failed("x") };
        Assert.Equal("ingen bygninger i BBR → ca. 240 m² etageareal efter planens maks. 30 %", Line(Overview(empty), "Byggeret").Text);
        Assert.Equal("no buildings in BBR → approx. 240 m² floor area by the plan's max. 30%",
            Sheet(empty, CultureInfo.InvariantCulture).Overview.Facts.Single(l => l.Label == "Building right").Text);
        var b = Buildings(empty).Lines.ToList();
        var at = b.FindIndex(l => l.Text == "Byggeret, vejledende (algoritmisk opslag)");
        Assert.Equal([
            "Grundareal: 800 m² (Matriklen)",
            "Planens maks.: 30 % (lokalplan 051) → tilladt etageareal ca. 240 m²"], b.Skip(at + 1).Take(2).Select(l => $"{l.Label}: {l.Text}"));
        Assert.StartsWith("Planen siger ikke, hvad bebyggelsesprocenten regnes for", b[at + 3].Text);
        Assert.Equal(SiteLineKind.Note, b[at + 4].Kind);
        Assert.Equal(at + 5, b.Count);
        var text = SiteSheetText.Plain("Testvej 1, 1234 Testby", Sheet(empty), new DateTime(2026, 11, 7, 9, 0, 0, DateTimeKind.Utc), Da);
        Assert.Contains("Byggeret: ingen bygninger i BBR → ca. 240 m² etageareal efter planens maks. 30 % (algoritmisk beregnet, vejledende, uden BR18-fradrag)",
            text.Split(Environment.NewLine));
    }

    // No lokalplan: the frame's figure, said to be the frame's beside the max. and in the line's note.
    [Fact]
    public void Building_right_from_the_frame_says_no_local_plan_was_found()
    {
        var facts = SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with { LocalPlans = [] }) };
        const string frame = "ingen lokalplan fundet i Plandata – tallet er kommuneplanrammens, som ikke giver en byggeret; kommunen kan "
            + "nedlægge forbud mod byggeri over den (planloven § 12, stk. 3)";
        Assert.Equal(frame + "; algoritmisk beregnet, vejledende, uden BR18-fradrag", Line(Overview(facts), "Byggeret").Note);
        var max = Line(Buildings(facts), "Planens maks.");
        Assert.Equal(("30 % (kommuneplanramme 1.B.39) → tilladt etageareal ca. 240 m²", frame), (max.Text, max.Note));
    }

    [Fact]
    public void Building_right_that_can_t_be_reckoned_says_why()
    {
        string Right(SiteFacts f) => Line(Overview(f), "Byggeret").Text;
        Assert.Equal("kan ikke regnes: BBR's bygninger kunne ikke hentes", Right(SiteSample.Facts() with { Buildings = SitePart<IReadOnlyList<SiteBuilding>>.Failed("x") }));
        Assert.Equal("kan ikke regnes: jordstykket er registreret som vejareal i Matriklen", Right(SiteSample.Facts() with
        {
            Lot = SitePart<SiteLot>.Ok(new SiteLot([SiteSample.Parcel("7000a", 1491) with { RoadAreaM2 = 1491 }], 1491, 1491, [])),
        }));
        Assert.Equal("kan ikke regnes: ingen maks. bebyggelsesprocent i Plandata.dk", Right(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with { Frames = [SiteSample.Planning.Frames[0] with { MaxPlotRatio = null }], LocalPlans = [] }),
        }));
        Assert.StartsWith("kan ikke regnes: lokalplan 128/051 har ingen bebyggelsesprocent i Plandata.dk", Right(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with
            {
                LocalPlans = [SiteSample.Planning.LocalPlans[0], SiteSample.Planning.LocalPlans[1] with { MaxPlotRatio = null }],
            }),
        }));
        Assert.Equal("kan ikke regnes: planens maks. bebyggelsesprocent er 0 % (lokalplan 051, delområde B.3)", Right(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with
            {
                LocalPlans = [SiteSample.Planning.LocalPlans[0], SiteSample.Planning.LocalPlans[1] with { Subareas = [new SiteSubarea("B.3", null, 0, null, null)] }],
            }),
        }));
        Assert.Equal("kan ikke regnes: grundarealet mangler i Matriklen", Right(SiteSample.Facts() with
        {
            Lot = SitePart<SiteLot>.Ok(new SiteLot([SiteSample.Parcel("12a", 800), SiteSample.Parcel("12b", 0) with { AreaM2 = null }], null, 0, [])),
        }));
        Assert.Equal("kan ikke regnes: en bygning har intet etageareal i BBR", Right(SiteSample.Facts() with { Buildings = With(SiteSample.House with { FloorAreaM2 = null }) }));
        Assert.Equal("kan ikke regnes: BBR's etager (udnyttet tagetage og kælder) kunne ikke hentes", Right(SiteSample.Facts() with { Floors = SitePart.Failed("x") }));
        Assert.DoesNotContain(Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.House with { FloorAreaM2 = null }) }).Lines,
            l => l.Text.StartsWith("Byggeret"));
    }

    [Fact]
    public void Building_right_without_the_plans_no_line() =>
        Assert.DoesNotContain(Overview(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Failed("x") }).Lines, l => l.Label == "Byggeret");

    [Fact]
    public void Building_right_s_figures_under_Bygninger()
    {
        var b = Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.House with { AtticM2 = 76 }, SiteSample.Garage) });
        var at = b.Lines.ToList().FindIndex(l => l.Text == "Byggeret, vejledende (algoritmisk opslag)");
        Assert.Equal(SiteLineKind.Heading, b.Lines[at].Kind);
        Assert.Equal([
            "Etageareal: 248 m²: etageareal i BBR 150 m² + udnyttet tagetage 76 m² + bebygget areal af garager, carporte og udhuse uden etageareal i BBR 22 m²",
            "Grundareal: 800 m² (Matriklen)",
            "Bebyggelsesprocent i dag: 31 % (etageareal / grundareal)",
            "Planens maks.: 30 % (lokalplan 051) → tilladt etageareal ca. 240 m²",
            ": Planen siger ikke, hvad bebyggelsesprocenten regnes for; her er den regnet for adressens jordstykke – BBR har ikke flere jordstykker på grunden.",
            "Over planens maks.: ca. 8 m²"], b.Lines.Skip(at + 1).Take(6).Select(l => $"{l.Label}: {l.Text}"));
        // All of the note as the line's note part, so the window shows it grey and italic.
        Assert.Equal((SiteLineKind.Note, ""), (b.Lines[at + 7].Kind, b.Lines[at + 7].Text));
        Assert.StartsWith("Algoritmisk beregnet ud fra BBR, Matriklen og Plandata.dk – vejledende. Grundarealet er Matriklens", b.Lines[at + 7].Note);
        // BR18 § 454, stk. 1: the road area counts in the lot area, so the note must not list it among what is left out.
        Assert.Contains("Grundarealet er Matriklens, vejareal medregnet som efter BR18 § 454; uden §§ 454–455's øvrige", b.Lines[at + 7].Note);
    }

    // The road area is part of Matriklen's area and stays in the lot area (BR18 § 454): shown, never subtracted.
    [Fact]
    public void Building_right_s_lot_area_shows_the_road_area_within_it()
    {
        var facts = SiteSample.Facts() with { Lot = SitePart<SiteLot>.Ok(SiteSample.Lot with { RoadAreaM2 = 35 }) };
        var lot = Buildings(facts).Lines.Single(l => l.Label == "Grundareal");
        Assert.Equal("800 m² (Matriklen), heraf vejareal 35 m² – det tæller med (BR18 § 454)", lot.Text);
        Assert.Equal("800 m² (Matriklen), of which road area 35 m² – it counts (BR18 § 454)",
            Section(Sheet(facts, CultureInfo.InvariantCulture), "Buildings").Lines.Single(l => l.Label == "Lot area").Text);
        Assert.Equal(800, BuildingRight.Reckon(facts, SiteSample.Da).LotAreaM2);
    }

    [Fact]
    public void Building_right_s_ratio_to_one_decimal_and_what_is_left_rounded_down()
    {
        var b = Buildings(SiteSample.Facts() with { Lot = SitePart<SiteLot>.Ok(SiteSample.Lot with { AreaM2 = 777 }) });
        Assert.Equal("23,2 % (etageareal / grundareal)", Line(b, "Bebyggelsesprocent i dag").Text);
        Assert.Equal("30 % (lokalplan 051) → tilladt etageareal ca. 233 m²", Line(b, "Planens maks.").Text);
        Assert.Equal("ca. 53 m²", Line(b, "Tilbage").Text);
    }

    [Fact]
    public void One_storey_is_one_etage() =>
        Assert.Equal("1 etage (kommuneplanramme 1.B.39)", Line(Overview(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with
            {
                Frames = [SiteSample.Planning.Frames[0] with { MaxPlotRatio = null, MaxStoreys = 1 }], LocalPlans = [],
            }),
        }), "Maks. bebyggelse").Text);

    [Fact]
    public void Many_buildings_how_many_and_the_largest()
    {
        var many = Enumerable.Range(1, 9).Select(i => SiteSample.Carport with { Id = $"c{i}", Number = i + 1, FloorAreaM2 = 10 + i }).ToList();
        many.Add(SiteSample.House with { Number = 1, FloorAreaM2 = 186, YearBuilt = 1912 });
        Assert.Equal("10 bygninger · største: Fritliggende enfamiliehus (bygning 1), opført 1912, 186 m²",
            Line(Overview(SiteSample.Facts() with { Buildings = SitePart<IReadOnlyList<SiteBuilding>>.Ok(many) }), "Bygninger").Text);
    }

    [Fact]
    public void Overview_floor_area_not_registered_said_so() =>
        Assert.Equal("Garage, etageareal ikke registreret", Line(Overview(SiteSample.Facts() with { Buildings = With(SiteSample.Garage) }), "Bygninger").Text);

    [Fact]
    public void Water_and_drainage_each_kind_once() =>
        Assert.Equal("Offentligt spildevandsanlæg · alment vandforsyningsanlæg", Line(Overview(SiteSample.Facts() with
        {
            Buildings = With(SiteSample.House with { Drainage = 10, WaterSupply = 1 }, SiteSample.Carport with { Drainage = 10 }),
        }), "Afløb og vand").Text);

    [Fact]
    public void Water_of_the_main_building_others_pointed_to() =>
        Assert.Equal("Nedsivning · alment vandforsyningsanlæg (andet på de øvrige bygninger – se Bygninger)", Line(Overview(SiteSample.Facts() with
        {
            Buildings = With(SiteSample.Carport with { Drainage = 10 }, SiteSample.House with { Drainage = 30, WaterSupply = 1 }),
        }), "Afløb og vand").Text);

    [Fact]
    public void Owner_not_reckoned_says_nothing_so_not_registered() =>
        Assert.Equal("ikke registreret i BBR", Line(Overview(SiteSample.Facts() with
        {
            Ownership = SiteSample.Facts().Ownership with { Owners = SitePart<IReadOnlyList<int>>.Ok([99]) },
        }), "Ejerforhold").Text);

    [Fact]
    public void The_same_warning_on_several_buildings_said_once_with_their_numbers()
    {
        var listed = SiteSample.House with { Listed = 8 };
        var obs = Obs(SiteSample.Facts() with
        {
            Buildings = With(listed with { Id = "a", Number = 1 }, listed with { Id = "b", Number = 2 }, listed with { Id = "c", Number = 9 },
                SiteSample.Carport with { Number = 4, RoofMaterial = 3 }),
        });
        Assert.Equal(["Bygningen bevaringsværdig (bygningerne 1, 2, 9).", "Carport (bygning 4): tag af fibercement, som kan indeholde asbest."],
            obs.Select(o => o.Text));
    }

    [Fact]
    public void BFE_on_the_lot_line_and_the_owner_kind()
    {
        var o = Overview(SiteSample.Facts() with
        {
            Ownership = SiteSample.Facts().Ownership with { Bfe = SitePart<IReadOnlyList<string>>.Ok(["1234567"]), Owners = SitePart<IReadOnlyList<int>>.Ok([50, 50]) },
        });
        Assert.Equal("matr. 12a, Taastrup By, Taastrup, 800 m² · BFE-nr. 1234567", Line(o, "Grund").Text);
        Assert.Equal("Den kommune, hvori ejendommen er beliggende", Line(o, "Ejerforhold").Text);
    }

    // A samlet ejendom of row houses can have dozens of parcels: written out, the Grund line runs to hundreds of characters.
    [Fact]
    public void Many_parcels_shortened_in_the_overview_all_under_Grund_og_ejendom()
    {
        SiteFacts With(params string[] numbers) => SiteSample.Facts() with
        {
            Lot = SitePart<SiteLot>.Ok(SiteSample.Lot with { Parcels = [.. numbers.Select(n => SiteSample.Parcel(n, 800))], AreaM2 = 800 * numbers.Length }),
        };
        Assert.Equal("matr. 12a, 12b, 12c, Taastrup By, Taastrup, 2.400 m²", Line(Overview(With("12a", "12b", "12c")), "Grund").Text);
        var many = With("12a", "12b", "12c", "12d");
        Assert.Equal("matr. 12a m.fl. (4 jordstykker), Taastrup By, Taastrup, 3.200 m²", Line(Overview(many), "Grund").Text);
        Assert.Contains(Texts(Property(many)), t => t.Contains("12a, 12b, 12c, 12d"));
    }

    [Fact]
    public void Proposal_in_the_plan_line_after_none_adopted()
    {
        var o = Overview(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with { LocalPlans = [] }),
            PlanExtras = SitePart<SitePlanExtras>.Ok(new SitePlanExtras([new SitePlanProposal("0042", "Solcelleanlæg", null, null)], [])),
        });
        Assert.Equal("lokalplanforslag 0042 Solcelleanlæg", Line(o, "Lokalplan").Text);
    }

    [Fact]
    public void Frame_number_said_once_on_its_own_line()
    {
        var o = Overview(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(new SitePlanning("Byzone", [new SitePlanFrame("07.02.S01", "07.02.S01 Erhverv", null, null, null, null, null, null)], [])),
        });
        Assert.Equal("Ingen lokalplan i Plandata.dk på stedet", Line(o, "Lokalplan").Text);
        Assert.Equal("07.02.S01 Erhverv", Line(o, "Kommuneplanramme").Text);
    }

    [Fact]
    public void No_frame_said_as_none_in_Plandata() =>
        Assert.Equal("Ingen kommuneplanramme i Plandata.dk på stedet", Line(Overview(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with { Frames = [] }),
        }), "Kommuneplanramme").Text);

    [Fact]
    public void Part_down_says_why_and_the_rest_shows()
    {
        var o = Overview(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Failed("Plandata zone: ingen forbindelse (timeout)"),
            Buildings = SitePart<IReadOnlyList<SiteBuilding>>.Failed("Datafordeleren BBR_Bygning: HTTP 503"),
            Cases = SitePart<IReadOnlyList<SiteCase>>.Skipped(SitePart.Failed("Datafordeleren BBR_Bygning: HTTP 503")),
        });
        Assert.Equal(new SiteLine("Planer", "Plandata.dk kunne ikke hentes (Plandata zone: ingen forbindelse (timeout)) – slå op på plandata.dk.", SiteLineKind.Down),
            Line(o, "Planer"));
        Assert.Equal(new SiteLine("Bygninger", "kunne ikke hentes (Datafordeleren BBR_Bygning: HTTP 503) – slå op på bbr.dk.", SiteLineKind.Down),
            Line(o, "Bygninger"));
        Assert.DoesNotContain(o.Lines, l => l.Label is "Zone" or "Byggesager" or "Afløb og vand");
        Assert.Equal("matr. 12a, Taastrup By, Taastrup, 800 m²", Line(o, "Grund").Text);
    }

    [Fact]
    public void No_reason_known_no_empty_brackets() =>
        Assert.Equal("Plandata.dk kunne ikke hentes – slå op på plandata.dk.",
            Line(Overview(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Failed(null) }), "Planer").Text);

    // ── OBS ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Landzone_OBS_needs_a_permit()
    {
        var obs = Obs(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with { Zone = "Landzone" }) }).Single();
        Assert.Equal(SiteObsLevel.Permit, obs.Level);
        Assert.StartsWith("Landzone – ", obs.Text);
        Assert.Equal("Plandata.dk", obs.Source);
    }

    [Fact]
    public void BBR_warnings_with_the_name() =>
        Assert.Contains(new SiteObs(SiteObsLevel.Check, "Dobbelthus (bygning 2): Bygningen bevaringsværdig.", "BBR"),
            Obs(SiteSample.Facts() with { Buildings = With(SiteSample.SemiDetached) }));

    [Fact]
    public void Protection_and_ownership_in_the_OBS()
    {
        var obs = Obs(SiteSample.Facts() with
        {
            Lot = SitePart<SiteLot>.Ok(SiteSample.Lot with { Protections = [new SiteProtection(SiteProtectionKind.DuneProtection, SiteExtent.Whole, 800)] }),
            Ownership = SiteSample.Facts().Ownership with { Agricultural = SitePart<string>.Ok("Landbrug") },
        });
        Assert.Contains(obs, o => o.Level == SiteObsLevel.Permit && o.Text.StartsWith("Klitfredning på hele grunden"));
        Assert.Contains(obs, o => o.Level == SiteObsLevel.Check && o.Text.StartsWith("Landbrugsnotering (Landbrug)"));
    }

    [Fact]
    public void OBS_the_weightiest_first_the_mails_order_within()
    {
        var obs = Obs(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with { Zone = null }),
            PlanExtras = SitePart<SitePlanExtras>.Ok(new SitePlanExtras([new SitePlanProposal("0042", "Solcelleanlæg", null, null)],
                [new SiteGuideline(SiteGuidelineKind.Flooding, null)])),
            Lot = SitePart<SiteLot>.Ok(SiteSample.Lot with { RoadAreaM2 = 35 }),
            Buildings = With(SiteSample.House with { Drainage = 30, Notes = "Kælder ikke godkendt til beboelse." }, SiteSample.SemiDetached),
        });
        // No zone is probably landzone, to check: first among the Check lines, after the proposal.
        Assert.Equal([SiteObsLevel.Permit, SiteObsLevel.Check, SiteObsLevel.Check, SiteObsLevel.Check, SiteObsLevel.Check, SiteObsLevel.Check,
            SiteObsLevel.Know, SiteObsLevel.Know, SiteObsLevel.Know], obs.Select(o => o.Level));
        Assert.StartsWith("Lokalplanforslag 0042", obs[0].Text);
        Assert.StartsWith("Ingen zone i Plandata.dk's zonekort – sandsynligvis landzone", obs[1].Text);
        Assert.StartsWith("Kommuneplanen udpeger området som truet af oversvømmelse", obs[2].Text);
        Assert.StartsWith("Dobbelthus (bygning 2): Bygningen bevaringsværdig", obs[3].Text);
        Assert.StartsWith("Afløb: nedsivning", obs[5].Text);
        Assert.StartsWith("35 m² af grunden er vejareal", obs[6].Text);
        Assert.StartsWith("18 m² indbygget", obs[7].Text);
        Assert.StartsWith("BBR-notat på Fritliggende enfamiliehus", obs[8].Text);
    }

    // ── Links ────────────────────────────────────────────────────────────────

    [Fact]
    public void Links_plan_PDFs_tinglysning_archive_and_the_map()
    {
        var planning = SiteSample.TallPlanning(null);
        planning = planning with
        {
            LocalPlans = [planning.LocalPlans[0] with { Document = "https://example.dk/lp128.pdf" }, planning.LocalPlans[1]],
            Frames = [planning.Frames[0] with { Document = "https://example.dk/ramme.pdf" }],
        };
        var links = Sheet(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(planning),
            PlanExtras = SitePart<SitePlanExtras>.Ok(new SitePlanExtras([new SitePlanProposal("0042", null, null, "https://example.dk/f42.pdf")], [])),
            Ownership = SiteSample.Facts().Ownership with { Bfe = SitePart<IReadOnlyList<string>>.Ok(["1234567"]) },
            Archive = new SiteArchive("0791", "Viborg Kommune", "FilArkiv", "https://public.filarkiv.dk/791"),
        }).Overview.Links;
        Assert.Equal([
            new SiteLink("Lokalplan 128", "https://example.dk/lp128.pdf"),
            new SiteLink("Lokalplanforslag 0042", "https://example.dk/f42.pdf"),
            new SiteLink("Kommuneplanramme 1.B.39", "https://example.dk/ramme.pdf"),
            new SiteLink("Tinglysning (BFE 1234567)", "https://www.tinglysning.dk/"),
            new SiteLink("Viborg Kommunes byggesagsarkiv", "https://public.filarkiv.dk/791"),
            new SiteLink("Kort", "https://www.google.com/maps/search/?api=1&query=Testvej%201%2C%201234%20Testby")], links);
    }

    [Fact]
    public void Plandata_down_only_the_map_link() =>
        Assert.Equal(["Kort"], Sheet(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Failed("x") }).Overview.Links.Select(l => l.Label));

    // ── Planer ───────────────────────────────────────────────────────────────

    [Fact]
    public void Frames_and_local_plans_as_Plandata_has_them() =>
        Assert.Equal([
            "Kommuneplanramme 1.B.39 Boligområde", "Boligformål", "30 %", "2", "8,5 m", "intet link",
            "Lokalplan 128 – Temalokalplan for helårsboligformål, vedtaget 08.02.2023", "ukendt", "ikke angivet i Plandata.dk",
            "Lokalplanens egne bestemmelser står i dokumentet: intet link",
            "051 – Lokalplan 051, vedtagelsesdato ukendt", "ukendt", "30 %",
            "Delområde B.3: ukendt anvendelse; bebyggelsesprocent ikke angivet i Plandata.dk",
            "Lokalplanens egne bestemmelser står i dokumentet: intet link"],
            Texts(Plans(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Ok(SiteSample.TallPlanning(5)) })));

    // The lokalplan's "Maks. bebyggelsesprocent" line (the third line of its block) for the given delområder.
    private static string LocalPlanRatio(double? planRatio, params SiteSubarea[] subareas)
    {
        var plan = SiteSample.Planning.LocalPlans[1] with { MaxPlotRatio = planRatio, Subareas = subareas };
        var texts = Texts(Plans(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.TallPlanning(null) with { LocalPlans = [plan] }),
        })).ToList();
        return texts[texts.FindIndex(t => t.StartsWith("051 – ", StringComparison.Ordinal)) + 2];
    }

    // A lokalplan with no figure of its own, only its delområde's 85 %.
    [Fact]
    public void A_local_plan_without_a_plot_ratio_shows_its_subarea_s() =>
        Assert.Equal("85 % (delområde C)", LocalPlanRatio(null, new SiteSubarea("C", "Blandet bolig og erhverv", 85, null, null)));

    // As Resumé and the building right (SiteRules.PlotRatio): the delområde's figure before the plan's own.
    [Fact]
    public void The_subareas_with_a_figure_before_the_plan_s_own()
    {
        Assert.Equal("85 % (delområde C)",
            LocalPlanRatio(null, new SiteSubarea("C", null, 85, null, null), new SiteSubarea("D", null, null, null, null)));
        Assert.Equal("85 % (delområde C) · 40 % (delområde D)",
            LocalPlanRatio(null, new SiteSubarea("C", null, 85, null, null), new SiteSubarea("D", null, 40, null, null)));
        Assert.Equal("85 % (delområde C)", LocalPlanRatio(30, new SiteSubarea("C", null, 85, null, null)));
        Assert.Equal("30 %", LocalPlanRatio(30, new SiteSubarea("C", null, null, null, null)));
        Assert.Equal("ikke angivet i Plandata.dk", LocalPlanRatio(null, new SiteSubarea("C", null, null, null, null)));
    }

    [Fact]
    public void A_subarea_with_plot_ratios_by_use_counts_as_a_figure() =>
        Assert.EndsWith("(delområde C)",
            LocalPlanRatio(null, new SiteSubarea("C", null, null, null, null, ByUse: [new SitePlotRatioByUse(null, 40, null)])));

    [Fact]
    public void Frame_notes_preservation_proposals_and_guidelines()
    {
        var p = Plans(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with
            {
                Frames = [SiteSample.Planning.Frames[0] with { NoteExtent = "Bebyggelse i gadens skala." }],
                LocalPlans = [SiteSample.Planning.LocalPlans[0] with { Preservation = "§ 6.2 Bygningen må ikke nedrives." }],
            }),
            PlanExtras = SitePart<SitePlanExtras>.Ok(new SitePlanExtras([new SitePlanProposal("0042", "Solcelleanlæg", new DateOnly(2026, 10, 1), null)],
                [new SiteGuideline(SiteGuidelineKind.CulturalEnvironment, "Skagen gamle by")])),
        });
        Assert.Equal("Bebyggelse i gadens skala.", Line(p, "Notat om omfang").Text);
        Assert.Equal("§ 6.2 Bygningen må ikke nedrives.", Line(p, "Om bevaring").Text);
        Assert.Contains(new SiteLine("", "Lokalplanforslag 0042 Solcelleanlæg, offentliggjort 01.10.2026", SiteLineKind.Heading), p.Lines);
        Assert.Contains("Værdifuldt kulturmiljø: Skagen gamle by", Texts(p));
    }

    [Fact]
    public void Extras_down_said_the_plans_still_show()
    {
        var p = Plans(SiteSample.Facts() with { PlanExtras = SitePart<SitePlanExtras>.Failed("Plandata lokalplanforslag: HTTP 500") });
        Assert.Equal(new SiteLine("Forslag og retningslinjer", "kunne ikke hentes (Plandata lokalplanforslag: HTTP 500)", SiteLineKind.Down),
            Line(p, "Forslag og retningslinjer"));
        Assert.Contains("Lokalplan 128 – Temalokalplan for helårsboligformål, vedtaget 08.02.2023", Texts(p));
    }

    [Fact]
    public void Plans_down_the_proposals_still_show()
    {
        var p = Plans(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Failed("Plandata zone: HTTP 503"),
            PlanExtras = SitePart<SitePlanExtras>.Ok(new SitePlanExtras([new SitePlanProposal("0042", "Solcelleanlæg", null, null)], [])),
        });
        Assert.Equal(SiteLineKind.Down, p.Lines[0].Kind);
        Assert.Contains(new SiteLine("", "Lokalplanforslag 0042 Solcelleanlæg", SiteLineKind.Heading), p.Lines);
    }

    [Fact]
    public void Lokalplan_heading_its_number_once_no_dangling_dash() =>
        Assert.Equal(["Lokalplan 128 Temalokalplan, vedtaget 08.02.2023", "Lokalplan 129, vedtagelsesdato ukendt"], Plans(SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with
            {
                LocalPlans = [SiteSample.Planning.LocalPlans[0] with { Name = "128 Temalokalplan" }, new SiteLocalPlan("129", null, null, null, null, [])],
            }),
        }).Lines.Where(l => l.Kind == SiteLineKind.Heading && l.Text.Contains("vedtage")).Select(l => l.Text));

    [Fact]
    public void Extras_down_said_in_the_overview_OBS() =>
        Assert.Contains(Obs(SiteSample.Facts() with { PlanExtras = SitePart<SitePlanExtras>.Failed("x") }),
            o => o.Level == SiteObsLevel.Check && o.Text.StartsWith("Lokalplanforslag, oversvømmelse og kulturmiljø kunne ikke hentes"));

    [Fact]
    public void No_plans_said_so() =>
        Assert.Equal(["Ingen kommuneplanramme i Plandata.dk på stedet", "Ingen lokalplan i Plandata.dk på stedet"],
            Texts(Plans(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Ok(new SitePlanning(null, [], [])) })));

    [Fact]
    public void Plandata_down_one_line() =>
        Assert.Equal(new SiteLine("", "Plandata.dk kunne ikke hentes (x). Slå adressen op på plandata.dk.", SiteLineKind.Down),
            Plans(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Failed("x") }).Lines.Single());

    // A service's error as ServiceHttp gives it: its reason alone in the line's brackets, the line's own advice the only
    // one; the window's message keeps the advice as a sentence of its own.
    [Fact]
    public async Task A_service_error_on_the_sheet_reads_as_one_sentence_with_one_advice()
    {
        var http = new ServiceHttp(new FakeServices(_ => new(System.Net.HttpStatusCode.InternalServerError) { Content = new StringContent("") }),
            (_, _) => Task.CompletedTask);
        var e = await Assert.ThrowsAsync<FetchException>(() => http.Get("https://plandata.test/wfs", "Plandata", default));
        var sheet = Sheet(SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Failed(e.Reason) }, CultureInfo.InvariantCulture);
        Assert.Contains(sheet.Sections.SelectMany(s => s.Lines), l => l.Text ==
            "Plandata.dk couldn't be fetched (Plandata: the service answered with an error, HTTP 500). Look the address up on plandata.dk.");
        Assert.Equal("Plandata: the service answered with an error, HTTP 500. Try Load from Address again in a little while.", e.Message);
    }

    // ── Grund og ejendom ─────────────────────────────────────────────────────

    [Fact]
    public void Cadastre_and_lot_area() =>
        Assert.Equal("12a, Taastrup By, Taastrup · Grundareal: 800 m²", Line(Property(SiteSample.Facts()), "Matrikel").Text);

    [Fact]
    public void Road_area_on_the_cadastre_line() =>
        Assert.Equal("12a, Taastrup By, Taastrup · Grundareal: 800 m², heraf vejareal 35 m²",
            Line(Property(SiteSample.Facts() with { Lot = SitePart<SiteLot>.Ok(SiteSample.Lot with { RoadAreaM2 = 35 }) }), "Matrikel").Text);

    [Fact]
    public void Municipality_by_name_and_code_and_the_zone()
    {
        var p = Property(SiteSample.Facts());
        Assert.Equal("Høje Taastrup (0169)", Line(p, "Kommune").Text);
        Assert.Equal(98, Municipalities.Names.Count);
        Assert.Equal("Frederikshavn", Municipalities.Name("813"));
        Assert.Null(Municipalities.Name("0999"));
        Assert.Equal("Byzone", Line(p, "Zone").Text);
    }

    [Fact]
    public void BFE_with_the_tinglysning_link_and_the_owner()
    {
        var p = Property(SiteSample.Facts() with
        {
            Ownership = SiteSample.Facts().Ownership with { Bfe = SitePart<IReadOnlyList<string>>.Ok(["1234567"]), Owners = SitePart<IReadOnlyList<int>>.Ok([50]) },
        });
        Assert.Equal("1234567 (samlet fast ejendom)", Line(p, "BFE-nr.").Text);
        Assert.Equal("https://www.tinglysning.dk/", Line(p, "BFE-nr.").Links!.Single().Url);
        Assert.Equal("Den kommune, hvori ejendommen er beliggende", Line(p, "Ejerforhold").Text);
    }

    [Fact]
    public void No_parcel_found_says_so() =>
        Assert.Contains("Ingen matrikel fundet for adressen.", Texts(Property(SiteSample.Facts() with { Lot = SitePart<SiteLot>.Ok(SiteSample.Lot with { Parcels = [] }) })));

    [Fact]
    public void DAR_down_the_cadastre_says_why_skipped_carries_the_cause()
    {
        var dar = SitePart.Failed("Datafordeleren DAR_Husnummer: HTTP 0");
        var p = Property(SiteSample.Facts() with
        {
            Parcels = new SitePart<IReadOnlyList<string>>(dar, null),
            Lot = SitePart<SiteLot>.Skipped(dar),
            LotParcels = SitePart<IReadOnlyList<string>>.Skipped(dar),
        });
        Assert.Equal(new SiteLine("Matrikel", "kunne ikke hentes (Datafordeleren DAR_Husnummer: HTTP 0). Slå ejendommen op på bbr.dk.", SiteLineKind.Down),
            Line(p, "Matrikel"));
    }

    [Fact]
    public void Lot_and_ownership_OBS_under_the_property() =>
        Assert.Equal(["Strandbeskyttelse på en del af grunden (48 m² af 800 m²) – tjek, hvor byggeriet skal ligge.", "Kunne ikke tjekkes ved hentningen: ejerlejlighed."],
            Property(SiteSample.Facts() with
            {
                Lot = SitePart<SiteLot>.Ok(SiteSample.Lot with { Protections = [new SiteProtection(SiteProtectionKind.BeachProtection, SiteExtent.Part, 48)] }),
                Ownership = SiteSample.Facts().Ownership with { Condominium = SitePart<bool>.Failed("x") },
            }).Lines.Where(l => l.Kind == SiteLineKind.Warning).Select(l => l.Text));

    [Fact]
    public void Plain_property_ends_with_its_note() =>
        Assert.Equal(SiteLineKind.Note, Property(SiteSample.Facts()).Lines[^1].Kind);

    // ── Bygninger ────────────────────────────────────────────────────────────

    [Fact]
    public void House_with_years()
    {
        var texts = Texts(Buildings(SiteSample.Facts()));
        var at = texts.ToList().IndexOf("Fritliggende enfamiliehus, opført 1972 (om-/tilbygget 1998)");
        Assert.True(at >= 0);
        Assert.Equal("Bebygget 150 m², etageareal 150 m², 1 etage", texts[at + 1]);
        Assert.Contains("Carport, opført 2005", texts);
    }

    [Fact]
    public void Two_storeys_are_etager() =>
        Assert.Contains("Bebygget 150 m², etageareal 150 m², 2 etager", Texts(Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.House with { Storeys = 2 }) })));

    [Fact]
    public void BBR_year_1000_is_shown_as_unknown()
    {
        var texts = Texts(Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.Garage with { YearBuilt = 1000 }) }));
        Assert.Contains("Garage, opførelsesår ukendt", texts);
        Assert.DoesNotContain(texts, t => t.Contains("opført 1000"));
    }

    [Fact]
    public void Floor_area_0_is_not_registered() =>
        Assert.Contains("Bebygget 22 m², etageareal ikke registreret",
            Texts(Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.Garage with { FloorAreaM2 = 0 }) })));

    [Fact]
    public void Floor_area_not_registered() =>
        Assert.Contains("Bebygget 22 m², etageareal ikke registreret", Texts(Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.Garage) })));

    [Fact]
    public void Used_attic_on_the_building_line() =>
        Assert.Contains("Bebygget 150 m², etageareal 150 m² + udnyttet tagetage 76 m², 1 etage",
            Texts(Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.House with { AtticM2 = 76 }) })));

    [Fact]
    public void A_negative_floor_in_BBR_said_under_the_building()
    {
        Assert.Contains(new SiteLine("OBS", "BBR har en etage med negativt areal (−19 m²); den er ikke talt med. Tjek BBR med kommunen.", SiteLineKind.Warning),
            Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.House with { NegativeFloorsM2 = 19 }) }).Lines);
        Assert.DoesNotContain(Buildings(SiteSample.Facts()).Lines, l => l.Text.Contains("negativt"));
    }

    [Fact]
    public void No_buildings_says_so() =>
        Assert.Contains("Ingen bygninger registreret i BBR på grunden.", Texts(Buildings(SiteSample.Facts() with { Buildings = SitePart<IReadOnlyList<SiteBuilding>>.Ok([]) })));

    [Fact]
    public void BBR_down_buildings_say_why_the_cadastre_still_shows()
    {
        var facts = SiteSample.Facts() with { Buildings = SitePart<IReadOnlyList<SiteBuilding>>.Failed("Datafordeleren BBR_Bygning: HTTP 503") };
        Assert.Equal(new SiteLine("", "kunne ikke hentes (Datafordeleren BBR_Bygning: HTTP 503). Slå ejendommen op på bbr.dk.", SiteLineKind.Down),
            Buildings(facts).Lines.Single());
        Assert.Equal("12a, Taastrup By, Taastrup · Grundareal: 800 m²", Line(Property(facts), "Matrikel").Text);
    }

    [Fact]
    public void Floors_down_said() =>
        Assert.Equal(new SiteLine("Etager", "kunne ikke hentes (Datafordeleren BBR_Etage: HTTP 500) – en udnyttet tagetage og en kælder er ikke med.", SiteLineKind.Down),
            Line(Buildings(SiteSample.Facts() with { Floors = SitePart.Failed("Datafordeleren BBR_Etage: HTTP 500") }), "Etager"));

    [Fact]
    public void Building_named_by_number_details_line_and_its_own_OBS_under_it()
    {
        var lines = Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.SemiDetached) }).Lines.ToList();
        var at = lines.FindIndex(l => l.Text == "Bygning 2: Dobbelthus, opført 1825");
        Assert.Equal(SiteLineKind.Heading, lines[at].Kind);
        Assert.Equal("Bebygget 224 m², etageareal 224 m², 1 etage", lines[at + 1].Text);
        Assert.Equal("Ydervæg bindingsværk · tag tegl · varme fjernvarme/blokvarme · indbygget garage 18 m² · overdækket 6 m² · bygningen indeholder hems",
            lines[at + 2].Text);
        Assert.Equal(new SiteLine("OBS", "Bygningen bevaringsværdig.", SiteLineKind.Warning), lines[at + 3]);
        Assert.Equal(new SiteLine("OBS", "Asbestholdigt tagdækningsmateriale (BBR).", SiteLineKind.Warning), lines[at + 4]);
        Assert.Contains(new SiteLine("OBS", "18 m² indbygget garage, carport eller udhus indgår i husets etageareal i BBR.", SiteLineKind.Warning), lines);
    }

    [Fact]
    public void Fibercement_in_plain_words_afløb_and_notes()
    {
        var texts = Texts(Buildings(SiteSample.Facts() with
        {
            Buildings = With(SiteSample.House with { WallMaterial = 3, Drainage = 10, Notes = "Kælder ikke godkendt til beboelse." }),
        }));
        Assert.Contains("Ydervæg fibercement (kan indeholde asbest) · afløb offentligt spildevandsanlæg", texts);
        Assert.Contains("Vand alment vandforsyningsanlæg",
            Texts(Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.House with { WaterSupply = 1 }) })));
        Assert.Contains("BBR-notat: \"Kælder ikke godkendt til beboelse.\"", texts);
    }

    [Fact]
    public void Heating_with_its_fuel() =>
        Assert.Contains("Varme fjernvarme/blokvarme (naturgas)",
            Texts(Buildings(SiteSample.Facts() with { Buildings = With(SiteSample.House with { Heating = 1, HeatingFuel = 2 }) })));

    [Fact]
    public void Plain_house_no_OBS() =>
        Assert.DoesNotContain(Buildings(SiteSample.Facts()).Lines, l => l.Kind == SiteLineKind.Warning);

    // ── Åbne byggesager ──────────────────────────────────────────────────────

    [Fact]
    public void Open_cases_in_their_own_section_and_the_overview()
    {
        var old = SiteSample.House with { Id = "b1", Number = 1, FloorAreaM2 = 117 };
        var facts = SiteSample.Facts() with
        {
            Buildings = With(old),
            Cases = SitePart<IReadOnlyList<SiteCase>>.Ok([new SiteCase("S2026-0001", 3, new DateOnly(2026, 5, 28), null,
                [new SiteCaseChange(old with { Id = "b2", Status = 3, FloorAreaM2 = 103 }, "b1")])]),
        };
        const string line = "S2026-0001 – bygning 1: 117 m² i dag, sagen angiver 103 m² (tilladelse 28.05.2026, ikke påbegyndt)";
        Assert.Equal([line], Texts(Section(Sheet(facts), "Åbne byggesager")));
        Assert.Equal(line, Line(Overview(facts), "Byggesager").Text);
    }

    [Fact]
    public void A_case_without_an_area_says_so_plainly()
    {
        var old = SiteSample.House with { Id = "b1", Number = 1, FloorAreaM2 = 117 };
        var facts = SiteSample.Facts() with
        {
            Buildings = With(old),
            Cases = SitePart<IReadOnlyList<SiteCase>>.Ok([new SiteCase("S1", 3, null, null, [new SiteCaseChange(old with { Id = "b2", FloorAreaM2 = null }, "b1")])]),
        };
        Assert.Equal("S1 – bygning 1: 117 m² i dag, sagen angiver intet areal i BBR (ingen tilladelse endnu)", Texts(Section(Sheet(facts), "Åbne byggesager")).Single());
    }

    [Fact]
    public void No_open_cases_no_section() =>
        Assert.DoesNotContain(Sheet(SiteSample.Facts()).Sections, s => s.Title == "Åbne byggesager");

    // ── Tag og terræn ────────────────────────────────────────────────────────

    [Fact]
    public void Roof_with_OK_tag_and_height_above_the_ground_two_decimals()
    {
        var roofs = RoofsAndTerrain(SiteSample.Facts() with
        {
            Roofs = SitePart<IReadOnlyList<SiteRoof>>.Ok([new SiteRoof(0, 0, "x", 6, 12.5, 11, 10), new SiteRoof(0, 0, SiteSample.House.Id, 16, 15.625, 13.1, 10)]),
        });
        Assert.Equal([
            "Fritliggende enfamiliehus (ca. 16 m² tagflade): OK tag ca. 15,63 m DVR90 (5,63 m over terræn)",
            "Bygning 2 (ca. 6 m² tagflade): OK tag ca. 12,50 m DVR90 (2,50 m over terræn)"], Texts(roofs).Take(2));
        Assert.StartsWith("Målt på højdemodellens overflade i 0,4 m-net", roofs.Lines[^1].Text);
        Assert.DoesNotContain(roofs.Lines, l => l.Text.Contains("tagfod"));
    }

    [Fact]
    public void Roof_without_terrain_no_height_above_it() =>
        Assert.Equal("Bygning 1 (ca. 1.234 m² tagflade): OK tag ca. 15,00 m DVR90",
            RoofsAndTerrain(SiteSample.Facts() with { Roofs = SitePart<IReadOnlyList<SiteRoof>>.Ok([new SiteRoof(0, 0, null, 1234, 15, null, null)]) }).Lines[0].Text);

    [Fact]
    public void Nothing_without_roofs_and_terrain() =>
        Assert.DoesNotContain(Sheet(SiteSample.Facts()).Sections, s => s.Title == "Tag og terræn");

    [Fact]
    public void Roofs_that_couldnt_be_had_say_why() =>
        Assert.Equal(new SiteLine("", "kunne ikke hentes (ingen tage)", SiteLineKind.Down),
            RoofsAndTerrain(SiteSample.Facts() with { Roofs = SitePart<IReadOnlyList<SiteRoof>>.Failed("ingen tage") }).Lines.Single());

    [Fact]
    public void Data_the_project_hasnt_is_a_note_not_a_failure()
    {
        var none = new SitePart(SitePartStatus.Skipped);
        var t = RoofsAndTerrain(SiteSample.Facts() with
        {
            Roofs = new SitePart<IReadOnlyList<SiteRoof>>(none, null),
            Terrain = new SitePart<SiteTerrain>(none, null),
        });
        Assert.All(t.Lines, l => Assert.Equal(SiteLineKind.Note, l.Kind));
        Assert.StartsWith("Projektet har ingen taghøjder", t.Lines[0].Text);
        Assert.StartsWith("Projektet har intet terræn", t.Lines[1].Text);
        Assert.DoesNotContain(t.Lines, l => l.Text.Contains("kunne ikke nås"));
    }

    [Fact]
    public void Terrain_with_the_fall_and_the_word()
    {
        var t = RoofsAndTerrain(SiteSample.Facts() with { Terrain = SitePart<SiteTerrain>.Ok(new SiteTerrain(9, 11, 9.2, 10.6)) });
        Assert.Equal(new SiteLine("Grunden", "9,00–11,00 m DVR90, fald 2,00 m."), t.Lines[0]);
        Assert.Equal(new SiteLine("Ved huset", "9,20–10,60 m, fald 1,40 m: skrånende: niveauer, trapper eller støttemure kan blive nødvendige."), t.Lines[1]);
    }

    [Fact]
    public void Terrain_flat_house() =>
        Assert.Equal("9,89–10,09 m, fald 0,20 m: flad grund.",
            Line(RoofsAndTerrain(SiteSample.Facts() with { Terrain = SitePart<SiteTerrain>.Ok(new SiteTerrain(9.73, 10.21, 9.89, 10.09)) }), "Ved huset").Text);

    // ── Eksisterende tegninger ───────────────────────────────────────────────

    [Fact]
    public void Archive_FilArkiv()
    {
        var a = Section(Sheet(SiteSample.Facts() with { Archive = new SiteArchive("0791", "Viborg Kommune", "FilArkiv", "https://public.filarkiv.dk/791") }),
            "Eksisterende tegninger");
        Assert.Equal(["Viborg Kommunes byggesagsarkiv (FilArkiv): https://public.filarkiv.dk/791 – søg på adressen.",
            "Tegninger og tilladelser fra tidligere byggesager. Kan kræve MitID; linket kan være ændret."], Texts(a));
        Assert.Equal("https://public.filarkiv.dk/791", a.Lines[0].Links!.Single().Url);
    }

    [Fact]
    public void Archive_WebLager_pick_the_municipality() =>
        Assert.Equal("Aalborg Kommunes byggesagsarkiv (WebLager): https://weblager.dk/ – vælg kommunen og søg på adressen.",
            Section(Sheet(SiteSample.Facts() with { Archive = new SiteArchive("0851", "Aalborg Kommune", "WebLager", "https://weblager.dk/") }),
                "Eksisterende tegninger").Lines[0].Text);

    [Fact]
    public void Archive_not_in_the_list_where_to_look() =>
        Assert.StartsWith("Kommunens byggesagsarkiv: se kommunens hjemmeside",
            Section(Sheet(SiteSample.Facts() with { Archive = new SiteArchive("0169", null, null, null) }), "Eksisterende tegninger").Lines[0].Text);

    [Fact]
    public void No_archive_no_section() =>
        Assert.DoesNotContain(Sheet(SiteSample.Facts() with { Archive = null }).Sections, s => s.Title == "Eksisterende tegninger");

    // ── Kopiér ───────────────────────────────────────────────────────────────

    [Fact]
    public void Copied_overview_obs_groups_and_each_link_once()
    {
        var facts = SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with
            {
                Zone = "Landzone",
                LocalPlans = [SiteSample.Planning.LocalPlans[0] with { Document = "https://example.dk/lp128.pdf" }, SiteSample.Planning.LocalPlans[1]],
            }),
            Lot = SitePart<SiteLot>.Ok(SiteSample.Lot with { RoadAreaM2 = 35 }),
        };
        var text = SiteSheetText.Plain("Testvej 1, 1234 Testby", Sheet(facts), new DateTime(2026, 11, 4, 9, 0, 0, DateTimeKind.Utc), Da);
        var lines = text.Split(Environment.NewLine);
        Assert.Equal("Testvej 1, 1234 Testby", lines[0]);
        Assert.Contains("RESUMÉ", lines);
        Assert.Contains("Zone: Landzone", lines);
        Assert.Contains("Byggeret: bebygget ca. 23 % af maks. 30 % → ca. 60 m² etageareal tilbage (algoritmisk beregnet, vejledende, uden BR18-fradrag)", lines);
        Assert.Contains("OBS", lines);
        Assert.Contains("INFO", lines);
        Assert.Contains(lines, l => l.StartsWith("- Landzone – ") && l.EndsWith("(Plandata.dk)"));
        Assert.Single(lines, l => l.Contains("https://example.dk/lp128.pdf"));
        Assert.DoesNotContain(lines, l => l.StartsWith("PLANER"));  // the details stay in the window
        Assert.StartsWith("Hentet 04.11.2026", lines.Last(l => l.Length > 0));
    }

    // Not "Plan: Ingen vedtaget lokalplan på adressen.; Kommuneplanramme …" in the copied text.
    // A plan's own name may still end in a full stop: none before "; ", the last one kept.
    [Fact]
    public void Copied_line_breaks_without_a_full_stop_before_them()
    {
        var facts = SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.Planning with { LocalPlans = [] }),
            PlanExtras = SitePart<SitePlanExtras>.Ok(new SitePlanExtras(
                [new SitePlanProposal("0042", "Solcelleanlæg.", null, null), new SitePlanProposal("0043", "Boliger.", null, null)], [])),
        };
        var plan = SiteSheetText.Plain("Testvej 1", Sheet(facts), DateTime.UtcNow, Da).Split(Environment.NewLine).Single(l => l.StartsWith("Lokalplan: "));
        Assert.Equal("Lokalplan: lokalplanforslag 0042 Solcelleanlæg; lokalplanforslag 0043 Boliger.", plan);
    }

    [Fact]
    public void Copied_with_nothing_to_note_says_so_and_in_english_in_english()
    {
        var text = SiteSheetText.Plain("Testvej 1", Sheet(SiteSample.Facts(), CultureInfo.InvariantCulture), DateTime.UtcNow, CultureInfo.InvariantCulture);
        Assert.Contains("Nothing to note in the registers Jega checks – still read the local plan.", text);
        Assert.Contains("SUMMARY", text);
        Assert.DoesNotContain("Hentet", text);
    }

    // ── The languages ────────────────────────────────────────────────────────

    [Fact]
    public void English_sheet_has_no_Danish_left()
    {
        // Everything at once: every section, warnings, down lines. The data's own names (plans, BBR's code texts from
        // the fake in English) aside, no Danish word of the sheet's own may be left.
        var facts = SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(SiteSample.TallPlanning(5) with
            {
                Zone = "Landzone",
                LocalPlans = [SiteSample.TallPlanning(5).LocalPlans[0] with { Preservation = "x" }, SiteSample.TallPlanning(5).LocalPlans[1]],
            }),
            PlanExtras = SitePart<SitePlanExtras>.Ok(new SitePlanExtras([new SitePlanProposal("0042", null, new DateOnly(2026, 10, 1), null)],
                [new SiteGuideline(SiteGuidelineKind.Flooding, null), new SiteGuideline(SiteGuidelineKind.CulturalEnvironment, null)])),
            Lot = SitePart<SiteLot>.Ok(SiteSample.Lot with
            {
                RoadAreaM2 = 10,
                Parcels = [SiteSample.Parcel("12a", 800) with { Provisional = true }],
                Protections = [new SiteProtection(SiteProtectionKind.BeachProtection, SiteExtent.Part, 48)],
            }),
            Buildings = With(SiteSample.SemiDetached with { Drainage = 30, WaterSupply = 1, Notes = "x" }, SiteSample.Garage with { YearBuilt = 1000, RoofMaterial = 3 },
                SiteSample.Carport),
            Cases = SitePart<IReadOnlyList<SiteCase>>.Ok([new SiteCase(null, 3, new DateOnly(2026, 5, 28), null, [new SiteCaseChange(SiteSample.Carport, null)])]),
            Ejerlav = SitePart<string>.Failed(null),
            Ownership = new SiteOwnership(SitePart<string>.Ok("x"), SitePart<bool>.Ok(true), SitePart<bool>.Failed("x"),
                SitePart<IReadOnlyList<string>>.Ok(["1"]), SitePart<IReadOnlyList<int>>.Ok([50])),
            Floors = SitePart.Failed(null),
            Roofs = SitePart<IReadOnlyList<SiteRoof>>.Ok([new SiteRoof(0, 0, null, 16, 15, null, 10)]),
            Terrain = new SitePart<SiteTerrain>(new SitePart(SitePartStatus.Skipped), null),
            Archive = new SiteArchive("0169", null, null, null),
        };
        var sheet = SiteSheetBuilder.Build(facts, SiteSample.Codes, CultureInfo.InvariantCulture);
        var o = sheet.Overview;
        var all = string.Join("\n", sheet.Sections.SelectMany(s => s.Lines.Select(l => $"{s.Title}|{s.Hint}|{l.Label}|{l.Text}"))
            .Concat(o.Facts.Select(l => $"{o.Title}|{l.Label}|{l.Text}"))
            .Concat(o.Obs.Select(x => $"{x.Text}|{x.Source}"))
            .Concat(o.Links.Select(l => l.Label))
            .Prepend(sheet.Credit));
        var data = new[] { "Temalokalplan for helårsboligformål", "Lokalplan 051", "Boligformål", "Boligområde", "Landzone", "Testby", "Taastrup By", "Høje Taastrup" };
        var own = data.Aggregate(all, (t, d) => t.Replace(d, ""));
        foreach (var word in new[] { "kunne", "ikke", "opført", "etage", "bygning", "Bygning", "grund", "Grund", "vedtaget", "tjek", "Tjek", "matr.", " og ", "ukendt",
            "Kilder", "kode", "Afløb", "afløb", "Kommune", "lokalplan", "Lokalplan", "Projektet", "notat" })
        {
            Assert.DoesNotContain(word, own);
        }
        Assert.Contains("couldn't be fetched", own);
    }

    [Fact]
    public void Every_Site_text_has_its_Danish_with_the_same_placeholders()
    {
        var (en, da) = (Resx("Strings.resx"), Resx("Strings.da.resx"));
        Assert.True(en.Count > 100);
        foreach (var (key, text) in en)
        {
            Assert.True(da.ContainsKey(key), $"{key} has no Danish.");
            Assert.Equal(Placeholders(text), Placeholders(da[key]));
        }
        Assert.Empty(da.Keys.Except(en.Keys));
    }

    // SiteText.Get finds a misspelt key only when the sheet is built, so every "Site_…" Core names must be in the resx.
    [Fact]
    public void Every_Site_key_in_Core_is_in_Strings()
    {
        var en = Resx("Strings.resx");
        var keys = Directory.EnumerateFiles(CoreDir(), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "\"(Site_[^\"\\s]*)\"").Select(m => (File: Path.GetFileName(f), Key: m.Groups[1].Value)))
            .ToList();
        Assert.True(keys.Count > 100);
        Assert.All(keys, k => Assert.True(en.ContainsKey(k.Key), $"{k.File}: {k.Key} is not in Strings.resx."));
    }

    private static string CoreDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "src", "Jega.Core", "Resources", "Strings.resx")))
        {
            dir = dir.Parent;
        }
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "src", "Jega.Core");
    }

    private static Dictionary<string, string> Resx(string name)
    {
        return XDocument.Load(Path.Combine(CoreDir(), "Resources", name)).Root!.Elements("data")
            .Where(d => ((string)d.Attribute("name")!).StartsWith("Site_"))
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!);
    }

    private static IEnumerable<string> Placeholders(string text) =>
        Regex.Matches(text, @"\{(\d+)").Select(m => m.Groups[1].Value).Distinct().Order();
}

// Made up at "Testvej 1, 1234 Testby", never a real home's. Codes fakes only the few BBR codes the tests use.
internal static class SiteSample
{
    public static readonly CultureInfo Da = CultureInfo.GetCultureInfo("da-DK");

    public static string? Codes(string list, int code, CultureInfo language)
    {
        var da = language.TwoLetterISOLanguageName == "da";
        return (list, code) switch
        {
            (BbrCodes.Use, 120) => da ? "Fritliggende enfamiliehus" : "Detached single-family house",
            (BbrCodes.Use, 132) => da ? "Dobbelthus" : "Semi-detached house",
            (BbrCodes.Use, 322) => da ? "Bygning til detailhandel" : "Retail building",
            (BbrCodes.Use, 910) => "Garage",
            (BbrCodes.Use, 920) => "Carport",
            (BbrCodes.Wall, 3) => da ? "Fibercement herunder asbest" : "Fibre cement including asbestos",
            (BbrCodes.Wall, 4) => da ? "Bindingsværk" : "Half-timbering",
            (BbrCodes.Roof, 3) => da ? "Fibercement herunder asbest" : "Fibre cement including asbestos",
            (BbrCodes.Roof, 5) => da ? "Tegl" : "Tiles",
            (BbrCodes.Heating, 1) => da ? "Fjernvarme/blokvarme" : "District heating",
            (BbrCodes.Fuel, 2) => da ? "Naturgas" : "Natural gas",
            (BbrCodes.DeviatingFloors, 11) => da ? "Bygningen indeholder hems" : "The building has a mezzanine",
            (BbrCodes.Listed, 8) => da ? "Bygningen bevaringsværdig" : "Building of conservation value",
            (BbrCodes.Asbestos, 2) => da ? "Asbestholdigt tagdækningsmateriale" : "Roofing containing asbestos",
            (BbrCodes.Drainage, 10) => da ? "Offentligt spildevandsanlæg" : "Public sewer",
            (BbrCodes.Drainage, 30) => da ? "Nedsivning" : "Soakaway",
            (BbrCodes.WaterSupply, 1) => da ? "Alment vandforsyningsanlæg" : "Public water supply",
            (BbrCodes.Owner, 50) => da ? "Den kommune, hvori ejendommen er beliggende" : "The municipality the property lies in",
            _ => null,
        };
    }

    public static readonly SiteBuilding House = new("h1", "p1", null, 6, 120, 1972, 1998, 150, 150, 1, 0, null, null, null, null,
        null, null, null, null, null, null, false, 0, 0, 0);

    public static readonly SiteBuilding Carport = House with { Id = "c1", UseCode = 920, YearBuilt = 2005, YearExtended = null, FloorAreaM2 = 30, BuiltAreaM2 = 30 };

    public static readonly SiteBuilding Garage = House with
    {
        Id = "g1", UseCode = 910, YearBuilt = null, YearExtended = null, FloorAreaM2 = null, BuiltAreaM2 = 22, Storeys = null,
    };

    public static readonly SiteBuilding SemiDetached = House with
    {
        Id = "d1", Number = 2, UseCode = 132, YearBuilt = 1825, YearExtended = null, FloorAreaM2 = 224, BuiltAreaM2 = 224, DeviatingFloors = 11,
        IntegratedGarageM2 = 18, CoveredAreaM2 = 6, WallMaterial = 4, RoofMaterial = 5, Asbestos = 2, Heating = 1, Listed = 8,
    };

    public static SiteParcel Parcel(string number, double area) => new($"id-{number}", number, area, 0, "e1", "sfe1", []);

    public static readonly SiteLot Lot = new([Parcel("12a", 800)], 800, 0, []);

    // The plot ratio on lokalplan 051 (the building right's) and on the frame, which a lokalplan sets aside; the
    // temalokalplan has none.
    public static readonly SitePlanning Planning = new("Byzone",
        [new SitePlanFrame("1.B.39", "Boligområde", "Boligformål", 30, null, null, null, null)],
        [
            new SiteLocalPlan("128", "Temalokalplan for helårsboligformål", null, new DateOnly(2023, 2, 8), null, [], ByUse: []),
            new SiteLocalPlan("051", "Lokalplan 051", null, null, null, [new SiteSubarea("B.3", null, null, null, null)], MaxPlotRatio: 30, ByUse: []),
        ]);

    // $subareaHeight in m.
    public static SitePlanning TallPlanning(double? subareaHeight) => Planning with
    {
        Frames = [Planning.Frames[0] with { MaxHeightM = 8.5, MaxStoreys = 2 }],
        LocalPlans = [Planning.LocalPlans[0], Planning.LocalPlans[1] with { Subareas = [new SiteSubarea("B.3", null, null, null, subareaHeight)] }],
    };

    public static SiteFacts Facts() => new(
        new SiteAddress("Testvej 1, 1234 Testby", 700000, 6200000, "0169"),
        SitePart<string>.Ok("hn1"),
        SitePart<SitePlanning>.Ok(Planning),
        SitePart<SitePlanExtras>.Ok(new SitePlanExtras([], [])),
        SitePart<IReadOnlyList<string>>.Ok(["id-12a"]),
        SitePart<IReadOnlyList<string>>.Ok([]),
        SitePart<SiteLot>.Ok(Lot),
        SitePart<string>.Ok("Taastrup By, Taastrup"),
        SitePart<IReadOnlyList<SiteBuilding>>.Ok([House, Carport]),
        SitePart<IReadOnlyList<SiteCase>>.Ok([]),
        SitePart.Ok,
        SitePart<SiteUnits>.Ok(new SiteUnits(1, 1)),
        new SiteOwnership(SitePart<string>.Ok(""), SitePart<bool>.Ok(false), SitePart<bool>.Ok(false),
            SitePart<IReadOnlyList<string>>.Ok([]), SitePart<IReadOnlyList<int>>.Ok([])),
        SitePart<IReadOnlyList<SiteRoof>>.Ok([]),
        SitePart<SiteTerrain>.Ok(null!),
        null,
        new DateTime(2026, 11, 3, 12, 0, 0, DateTimeKind.Utc));
}
