using System.Text.Json;

namespace Jega.Core.Tests;

// Only indicative: floor area / lot area against the plan's max., without BR18's deductions; every missing figure is a
// gap, never a guess.
public class BuildingRightTests
{
    private static BuildingRight Reckon(SiteFacts facts) => BuildingRight.Reckon(facts, SiteSample.Da);

    private static SitePart<IReadOnlyList<SiteBuilding>> With(params SiteBuilding[] buildings) => SitePart<IReadOnlyList<SiteBuilding>>.Ok(buildings);

    // Matriklen's vejareal the whole parcel.
    private static SiteParcel Road(string number, double area) => SiteSample.Parcel(number, area) with { RoadAreaM2 = area };

    // A road parcel beside a house parcel counts in the lot area (BR18 § 454): only a lot all road has no figure.
    [Fact]
    public void A_road_parcel_beside_a_house_parcel_is_reckoned()
    {
        var lot = new SiteLot([SiteSample.Parcel("12a", 800), Road("12b", 200)], 1000, 200, []);
        var r = Reckon(SiteSample.Facts() with { Lot = SitePart<SiteLot>.Ok(lot) });
        Assert.Equal((BuildingRightGap.None, 1000.0, 200.0), (r.Gap, r.LotAreaM2, r.RoadAreaM2));
    }

    // No lokalplan and no zone in Plandata (its zone map has no rural zone): the ramme's 25 % gives no figure.
    [Fact]
    public void A_ramme_in_rural_zone_gives_no_figure()
    {
        var r = Reckon(Planned(FrameOnly(25) with { Zone = null }));
        Assert.Equal((BuildingRightGap.FrameInLandzone, 25.0, null, false), (r.Gap, r.MaxRatio, r.Zone, r.Farm));
        Assert.Equal("kan ikke regnes: sandsynligvis landzone (ingen zone i Plandata.dk), og der er ingen lokalplan; kommuneplanrammens "
            + "maks. 25 % (" + r.Source + ") er ikke en byggeret her – byggeri afgøres som regel ved landzonetilladelse eller anmeldelse "
            + "til kommunen. Tjek med kommunen.", SheetRight.RightLine(r, SiteSample.Da).Text);
    }

    // Rural zone goes before the ramme's own gap (its max. for the area as a whole): no max. said then.
    [Fact]
    public void Rural_zone_goes_before_a_gap_in_the_ramme()
    {
        var r = Reckon(Planned(FrameOnly(25, BuildingRight.BasisAreaAsWhole) with { Zone = null }));
        Assert.Equal((BuildingRightGap.FrameInLandzone, null), (r.Gap, r.Source));
        Assert.Equal("kan ikke regnes: sandsynligvis landzone (ingen zone i Plandata.dk), og der er ingen lokalplan – byggeri afgøres "
            + "som regel ved landzonetilladelse eller anmeldelse til kommunen. Tjek med kommunen.", SheetRight.RightLine(r, SiteSample.Da).Text);
    }

    // A road lot and a protection on the whole lot go before a lokalplan without a plot ratio.
    [Fact]
    public void A_road_lot_or_a_protection_goes_before_a_gap_in_the_plan()
    {
        var noMax = Planned(Local(null, null));
        Assert.Equal(BuildingRightGap.LocalPlanNoMax, Reckon(noMax).Gap);
        var road = new SiteLot([Road("691", 17)], 17, 17, []);
        Assert.Equal(BuildingRightGap.RoadOnly, Reckon(noMax with { Lot = SitePart<SiteLot>.Ok(road) }).Gap);
        var dune = new SiteLot([SiteSample.Parcel("12a", 1000)], 1000, 0, [new SiteProtection(SiteProtectionKind.DuneProtection, SiteExtent.Whole, 1000)]);
        var r = Reckon(noMax with { Lot = SitePart<SiteLot>.Ok(dune) });
        Assert.Equal((BuildingRightGap.ProtectedWhole, null), (r.Gap, r.Source));
        Assert.Equal("kan ikke regnes: klitfredning på hele grunden (Matriklen) – byggeri kræver som regel dispensation. Tjek med kommunen.",
            SheetRight.RightLine(r, SiteSample.Da).Text);
    }

    // A protection in rural zone: the ramme's max. is no right there, so not said beside it.
    [Fact]
    public void A_protection_in_rural_zone_says_no_max()
    {
        var dune = new SiteLot([SiteSample.Parcel("12a", 1000)], 1000, 0, [new SiteProtection(SiteProtectionKind.DuneProtection, SiteExtent.Whole, 1000)]);
        var r = Reckon(Planned(FrameOnly(25) with { Zone = "Landzone" }) with { Lot = SitePart<SiteLot>.Ok(dune) });
        Assert.Equal((BuildingRightGap.ProtectedWhole, null, 0.0), (r.Gap, r.Source, r.MaxRatio));
    }

    // The open land: no lokalplan, no ramme and no zone is rural zone, a farm's notice said too.
    [Fact]
    public void No_plan_at_all_and_no_zone_is_rural_zone()
    {
        var f = Planned(new SitePlanning(null, [], []));
        var r = Reckon(f with { Ownership = f.Ownership with { Agricultural = SitePart<string>.Ok("Landbrugspligt") } });
        Assert.Equal((BuildingRightGap.FrameInLandzone, null, true), (r.Gap, r.Source, r.Farm));
        Assert.Equal("kan ikke regnes: sandsynligvis landzone (ingen zone i Plandata.dk), og der er ingen lokalplan – byggeri afgøres "
            + "som regel ved landzonetilladelse eller anmeldelse til kommunen. Tjek med kommunen. Landbrugsnotering: byggeri, der er "
            + "nødvendigt for driften, kræver som regel kun anmeldelse.", SheetRight.RightLine(r, SiteSample.Da).Text);
    }

    // A zone of its own and no plan: no max., not rural zone.
    [Fact]
    public void No_plan_at_all_in_byzone_has_no_max()
    {
        Assert.Equal(BuildingRightGap.NoMax, Reckon(Planned(new SitePlanning("Byzone", [], []))).Gap);
    }

    // A road lot has no lot area for its road to count in.
    [Fact]
    public void A_road_lot_s_note_does_not_count_the_road_in_the_lot_area()
    {
        var one = SiteRules.LotWarnings(new SiteLot([Road("691", 17)], 17, 17, []), SiteSample.Da);
        Assert.Equal(["Hele jordstykket er registreret som vejareal i Matriklen."], one.Select(o => o.Text));
        var part = SiteRules.LotWarnings(new SiteLot([SiteSample.Parcel("12a", 800), Road("12b", 200)], 1000, 200, []), SiteSample.Da);
        Assert.Contains(part, o => o.Text.Contains("indgår i grundarealet"));
    }

    [Fact]
    public void A_farm_in_rural_zone_is_told_a_notice_will_do()
    {
        var f = Planned(FrameOnly(25) with { Zone = "Landzone" });
        var r = Reckon(f with { Ownership = f.Ownership with { Agricultural = SitePart<string>.Ok("Landbrugspligt") } });
        var text = SheetRight.RightLine(r, SiteSample.Da).Text;
        Assert.StartsWith("kan ikke regnes: landzone, og der er ingen lokalplan", text);
        Assert.EndsWith("Tjek med kommunen. Landbrugsnotering: byggeri, der er nødvendigt for driften, kræver som regel kun anmeldelse.", text);
    }

    // The ramme counts in byzone and sommerhusområde (planloven § 12, stk. 3); a lokalplan counts in every zone.
    [Theory]
    [InlineData("Byzone", true)]
    [InlineData("Sommerhusområde", true)]
    [InlineData(null, false)]
    public void Byzone_sommerhus_or_a_lokalplan_is_reckoned(string? zone, bool frame)
    {
        var planning = frame ? FrameOnly(30) with { Zone = zone } : SiteSample.Planning with { Zone = zone };
        Assert.Equal(BuildingRightGap.None, Reckon(Planned(planning)).Gap);
    }

    // Klitfredning on the whole lot (sommerhusområde, ramme 10 %): the max. said, no m².
    [Fact]
    public void A_protection_on_the_whole_lot_gives_no_figure()
    {
        var lot = new SiteLot([SiteSample.Parcel("12a", 1000)], 1000, 0, [new SiteProtection(SiteProtectionKind.DuneProtection, SiteExtent.Whole, 1000)]);
        var r = Reckon(Planned(FrameOnly(10) with { Zone = "Sommerhusområde" }) with { Lot = SitePart<SiteLot>.Ok(lot) });
        Assert.Equal((BuildingRightGap.ProtectedWhole, SiteProtectionKind.DuneProtection), (r.Gap, r.Protection));
        Assert.Equal("kan ikke regnes: klitfredning på hele grunden (Matriklen) – byggeri kræver som regel dispensation; planens maks. er 10 % ("
            + r.Source + "). Tjek med kommunen.", SheetRight.RightLine(r, SiteSample.Da).Text);
    }

    [Fact]
    public void A_protection_on_part_of_the_lot_is_reckoned()
    {
        var lot = new SiteLot([SiteSample.Parcel("12a", 1000)], 1000, 0, [new SiteProtection(SiteProtectionKind.ProtectedForest, SiteExtent.Part, 300)]);
        Assert.Equal(BuildingRightGap.None, Reckon(SiteSample.Facts() with { Lot = SitePart<SiteLot>.Ok(lot) }).Gap);
    }

    // BBR's grund of three parcels, the address's own 12a: all three count, or 12a alone where the plan says per parcel.
    [Theory]
    [InlineData(BuildingRight.BasisProperty, 3, 1500.0)]
    [InlineData(BuildingRight.BasisPlot, 3, 1500.0)]
    [InlineData(BuildingRight.BasisParcel, 1, 800.0)]
    public void The_lot_area_is_the_grund_s_parcels_or_the_address_s_own_per_parcel(int basis, int parcels, double area)
    {
        var lot = new SiteLot([SiteSample.Parcel("12a", 800), SiteSample.Parcel("12b", 400), SiteSample.Parcel("12c", 300)], 1500, 0, []);
        var r = Reckon(Planned(FrameOnly(30, basis)) with { Lot = SitePart<SiteLot>.Ok(lot) });
        Assert.Equal((parcels, area, false), (r.Parcels, r.LotAreaM2, r.OwnOnly));
    }

    // A public road (7000) beside the house parcel is left out of the lot area and what stands on it; alone it stays.
    [Fact]
    public void A_public_road_among_several_parcels_is_left_out()
    {
        var lot = new SiteLot([SiteSample.Parcel("12a", 800), SiteSample.Parcel("7000b", 300) with { RoadAreaM2 = 50 }], 1100, 50, []);
        var r = Reckon(SiteSample.Facts() with
        {
            Lot = SitePart<SiteLot>.Ok(lot),
            Buildings = With(SiteSample.House, SiteSample.House with { Id = "shed", ParcelId = "id-7000b" }),
        });
        Assert.Equal((1, 800.0, 0.0, 150.0), (r.Parcels, r.LotAreaM2, r.RoadAreaM2, r.FloorAreaM2));
        Assert.Equal(["id-7000b"], BuildingRight.Counted([SiteSample.Parcel("7000b", 300)], [], null).Select(p => p.Id));
    }

    [Theory]
    [InlineData("7000", true)]
    [InlineData("7000a", true)]
    [InlineData("7000ap", true)]
    [InlineData("70001", false)]
    [InlineData("12a", false)]
    [InlineData(null, false)]
    public void A_7000_number_is_a_public_road(string? number, bool road) =>
        Assert.Equal(road, (SiteSample.Parcel("x", 1) with { Number = number }).PublicRoad);

    [Fact]
    public void BBR_s_other_parcels_not_had_is_said()
    {
        var r = Reckon(SiteSample.Facts() with { LotParcels = SitePart<IReadOnlyList<string>>.Failed("x") });
        Assert.True(r.OwnOnly);
    }

    private static SiteFacts Planned(SitePlanning planning) => SiteSample.Facts() with { Planning = SitePart<SitePlanning>.Ok(planning) };

    // No lokalplan: the frame's figure, with its own basis.
    private static SitePlanning FrameOnly(double? ratio, int? basis = null) =>
        new("Byzone", [SiteSample.Planning.Frames[0] with { MaxPlotRatio = ratio, PlotRatioBasis = basis }], []);

    // Lokalplan 051 with its own figure and the delområde B.3 with its, under the frame's 30 %.
    private static SitePlanning Local(double? local, double? subarea, int? localBasis = null, int? subareaBasis = null) => SiteSample.Planning with
    {
        LocalPlans =
        [
            new SiteLocalPlan("051", "Lokalplan 051", null, null, null, [new SiteSubarea("B.3", null, subarea, null, null, subareaBasis)],
                MaxPlotRatio: local, PlotRatioBasis: localBasis, ByUse: []),
        ],
    };

    private static SitePlotRatioByUse ByUse(int? use, double ratio, int? basis = BuildingRight.BasisProperty) => new(use, ratio, basis);

    // The delområde B.3 with plot ratios by use only, under a lokalplan without one.
    private static SitePlanning SubareaByUse(params SitePlotRatioByUse[] byUse) => Local(null, null) with
    {
        LocalPlans = [Local(null, null).LocalPlans[0] with { Subareas = [new SiteSubarea("B.3", null, null, null, null, ByUse: byUse)] }],
    };

    private static PlanPlotRatio PlotRatio(SitePlanning planning, int? use = 120) => SiteRules.PlotRatio(planning, use, SiteSample.Da);

    // ── The plans' order ─────────────────────────────────────────────────────

    [Fact]
    public void The_subarea_s_figure_before_the_local_plan_s()
    {
        var r = Reckon(Planned(Local(30, 40, subareaBasis: BuildingRight.BasisProperty)));
        Assert.Equal((BuildingRightGap.None, 40.0, "lokalplan 051, delområde B.3", BuildingRight.BasisProperty), (r.Gap, r.MaxRatio, r.Source, r.Basis));
        Assert.Equal(140, r.LeftM2, 9);
    }

    // The case that showed the ramme's figure where the lokalplan's holds.
    [Fact]
    public void Without_a_subarea_the_local_plan_s_figure_not_the_frame_s()
    {
        var planning = SiteSample.Planning with
        {
            Frames = [SiteSample.Planning.Frames[0] with { MaxPlotRatio = 40 }],
            LocalPlans = [new SiteLocalPlan("051", null, null, null, null, [], MaxPlotRatio: 30, PlotRatioBasis: BuildingRight.BasisPlot, ByUse: [])],
        };
        var r = Reckon(Planned(planning));
        Assert.Equal((BuildingRightGap.None, 30.0, "lokalplan 051", BuildingRight.BasisPlot, false), (r.Gap, r.MaxRatio, r.Source, r.Basis, r.FromFrame));
    }

    [Fact]
    public void A_subarea_without_a_figure_takes_the_local_plan_s()
    {
        var r = PlotRatio(Local(25, null));
        Assert.Equal((BuildingRightGap.None, 25.0, "lokalplan 051"), (r.Gap, r.Max, r.Source));
    }

    // bebygpctaf is read on the row the figure comes from: a delområde's for its area as a whole can't be reckoned.
    [Fact]
    public void A_subarea_s_figure_for_the_area_as_a_whole_can_t_be_reckoned_per_lot()
    {
        var r = Reckon(Planned(Local(30, 40, subareaBasis: BuildingRight.BasisAreaAsWhole)));
        Assert.Equal((BuildingRightGap.AreaAsWhole, "lokalplan 051, delområde B.3"), (r.Gap, r.Source));
    }

    // Vesthimmerland 55 Løgstør: the lokalplan 50 % of the area as a whole, the delområde 45 % of the parcel.
    [Fact]
    public void The_subarea_first_with_its_own_basis()
    {
        var r = PlotRatio(Local(50, 45, localBasis: BuildingRight.BasisAreaAsWhole, subareaBasis: BuildingRight.BasisParcel));
        Assert.Equal((BuildingRightGap.None, 45.0, BuildingRight.BasisParcel), (r.Gap, r.Max, r.Basis));
    }

    // BR18 § 166 and planloven § 12, stk. 3: under a lokalplan the ramme can't be held against the lot.
    [Fact]
    public void A_local_plan_without_a_figure_is_a_gap_never_the_frame_s()
    {
        var r = Reckon(Planned(Local(null, null)));
        Assert.Equal((BuildingRightGap.LocalPlanNoMax, "lokalplan 051"), (r.Gap, r.Source));
        var line = SheetRight.RightLine(r, SiteSample.Da);
        Assert.Equal("kan ikke regnes: lokalplan 051 har ingen bebyggelsesprocent i Plandata.dk – se lokalplanens pdf", line.Text);
        // No BR18 § 170 figure: read as a right, it would promise what the plan's other rules may take away.
        Assert.Null(line.Note);
    }

    [Fact]
    public void Without_a_local_plan_the_frame_s_figure_said_to_be_the_frame_s()
    {
        var r = Reckon(Planned(FrameOnly(30, BuildingRight.BasisProperty)));
        Assert.Equal((BuildingRightGap.None, 30.0, "kommuneplanramme 1.B.39", true), (r.Gap, r.MaxRatio, r.Source, r.FromFrame));
        var line = SheetRight.RightLine(r, SiteSample.Da);
        Assert.Equal("bebygget ca. 23 % af maks. 30 % → ca. 60 m² etageareal tilbage", line.Text);
        Assert.Equal("ingen lokalplan fundet i Plandata – tallet er kommuneplanrammens, som ikke giver en byggeret; kommunen kan nedlægge "
            + "forbud mod byggeri over den (planloven § 12, stk. 3); algoritmisk beregnet, vejledende, uden BR18-fradrag", line.Note);
    }

    [Fact]
    public void A_frame_for_the_area_as_a_whole_can_t_be_reckoned_per_lot()
    {
        var r = Reckon(Planned(FrameOnly(30, BuildingRight.BasisAreaAsWhole)));
        Assert.Equal((BuildingRightGap.AreaAsWhole, "kommuneplanramme 1.B.39"), (r.Gap, r.Source));
        Assert.Equal("kan ikke regnes: planens maks. (kommuneplanramme 1.B.39) gælder området som helhed, ikke den enkelte grund",
            SheetRight.RightLine(r, SiteSample.Da).Text);
    }

    // Herning 1216, B1: the delområde 0, the lokalplan 40; 0 may be "no building", so it never falls through.
    [Fact]
    public void Max_0_on_the_subarea_is_a_gap_and_hides_the_local_plan_s()
    {
        var r = Reckon(Planned(Local(40, 0)));
        Assert.Equal((BuildingRightGap.MaxZero, "lokalplan 051, delområde B.3"), (r.Gap, r.Source));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_complex_plan_can_t_be_reckoned_even_with_a_frame(bool plan, bool subarea)
    {
        var p = Local(30, null);
        p = p with
        {
            LocalPlans = [p.LocalPlans[0] with { Complex = plan, Subareas = [p.LocalPlans[0].Subareas[0] with { Complex = subarea }] }],
        };
        var r = Reckon(Planned(p));
        Assert.Equal((BuildingRightGap.Complex, "lokalplan 051"), (r.Gap, r.Source));
        Assert.Equal("kan ikke regnes: lokalplan 051 er registreret som kompleks i Plandata.dk – se lokalplanens pdf", SheetRight.RightLine(r, SiteSample.Da).Text);
    }

    [Fact]
    public void One_plot_ratio_by_use_is_the_figure_with_its_use_in_the_source()
    {
        var r = PlotRatio(SubareaByUse(ByUse(1110, 30)), use: 320);
        Assert.Equal((BuildingRightGap.None, 30.0, BuildingRight.BasisProperty, "lokalplan 051, delområde B.3, for åben-lav boligbebyggelse"),
            (r.Gap, r.Max, r.Basis, r.Source));
    }

    // Åben-lav 30 %, tæt-lav 40 % (BR18 § 170, stk. 2, nr. 3 and 2): BBR's use picks one; an office neither.
    [Theory]
    [InlineData(120, BuildingRightGap.None, 30.0)]
    [InlineData(131, BuildingRightGap.None, 40.0)]
    [InlineData(132, BuildingRightGap.None, 40.0)]
    [InlineData(320, BuildingRightGap.ByUse, 0.0)]
    public void Several_plot_ratios_by_use_picked_by_BBR_s_use(int use, BuildingRightGap gap, double max)
    {
        var r = PlotRatio(SubareaByUse(ByUse(1110, 30), ByUse(1120, 40)), use);
        Assert.Equal((gap, max), (r.Gap, r.Max));
    }

    [Fact]
    public void Several_plot_ratios_by_use_without_a_use_to_pick_by_say_them_all()
    {
        var r = Reckon(Planned(SubareaByUse(ByUse(1110, 30), ByUse(1120, 40))) with { Buildings = With() });
        Assert.Equal(BuildingRightGap.ByUse, r.Gap);
        Assert.Equal("kan ikke regnes: lokalplan 051, delområde B.3 har flere bebyggelsesprocenter efter anvendelse (åben-lav boligbebyggelse 30 %, "
            + "tæt-lav boligbebyggelse 40 %), og BBR's anvendelse afgør ikke hvilken", SheetRight.RightLine(r, SiteSample.Da).Text);
    }

    // A set without anvspec applies to every use (Plandata's vejledning, 2.4.1.2).
    [Fact]
    public void A_plot_ratio_without_a_use_is_every_use_s()
    {
        var r = PlotRatio(SubareaByUse(ByUse(1110, 30), ByUse(null, 45)), use: 320);
        Assert.Equal((BuildingRightGap.None, 45.0, "lokalplan 051, delområde B.3"), (r.Gap, r.Max, r.Source));
    }

    [Fact]
    public void The_row_s_bebygpct_before_its_plot_ratios_by_use()
    {
        var p = Local(null, null);
        p = p with { LocalPlans = [p.LocalPlans[0] with { MaxPlotRatio = 35, ByUse = [ByUse(1110, 30), ByUse(1120, 40)] }] };
        Assert.Equal((BuildingRightGap.None, 35.0), (PlotRatio(p).Gap, PlotRatio(p).Max));
    }

    // Newest first, as Plandata's plan hierarchy; one without a figure leaves the next to give it.
    [Fact]
    public void Two_local_plans_the_newest_without_a_figure_the_older_s_holds()
    {
        var p = SiteSample.Planning with
        {
            LocalPlans =
            [
                new SiteLocalPlan("10", null, null, new DateOnly(1990, 1, 1), null, [], MaxPlotRatio: 30, ByUse: []),
                new SiteLocalPlan("20", null, null, new DateOnly(2020, 1, 1), null, [], ByUse: []),
            ],
        };
        Assert.Equal((BuildingRightGap.None, 30.0, "lokalplan 10"), (PlotRatio(p).Gap, PlotRatio(p).Max, PlotRatio(p).Source));
        var none = p with { LocalPlans = [p.LocalPlans[0] with { MaxPlotRatio = null }, p.LocalPlans[1]] };
        Assert.Equal((BuildingRightGap.LocalPlanNoMax, "lokalplan 20/10"), (PlotRatio(none).Gap, PlotRatio(none).Source));
    }

    // Facts stored before the lokalplan's own figures were fetched can't tell "none" from "not asked".
    [Fact]
    public void A_local_plan_stored_without_its_figures_asks_to_fetch_again()
    {
        var p = Local(null, null);
        p = p with { LocalPlans = [p.LocalPlans[0] with { ByUse = null }] };
        var r = Reckon(Planned(p));
        Assert.Equal(BuildingRightGap.PlansStale, r.Gap);
        Assert.Equal("kan ikke regnes: lokalplanens bebyggelsesprocent blev ikke hentet med denne udgave – tryk Hent igen", SheetRight.RightLine(r, SiteSample.Da).Text);
    }

    [Theory]
    [InlineData(120, 1110)]
    [InlineData(122, 1120)]
    [InlineData(140, 1130)]
    [InlineData(510, 6110)]
    [InlineData(321, null)]
    public void BBR_s_use_as_Plandata_s(int bbr, int? plan) => Assert.Equal(plan, SiteRules.PlanUse(bbr));

    // ── The figures ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData(BuildingRight.BasisParcel)]
    [InlineData(BuildingRight.BasisProperty)]
    [InlineData(BuildingRight.BasisPlot)]
    [InlineData(null)]
    public void Per_parcel_property_plot_or_unsaid_is_reckoned(int? basis)
    {
        var r = Reckon(Planned(FrameOnly(30, basis)));
        Assert.Equal((BuildingRightGap.None, 60.0, basis), (r.Gap, r.LeftM2, r.Basis));
    }

    [Fact]
    public void House_and_carport_on_800_m2_under_the_local_plan_s_30_percent()
    {
        var r = Reckon(SiteSample.Facts());
        Assert.Equal(BuildingRightGap.None, r.Gap);
        Assert.Equal((180.0, 0.0, 0.0, 800.0, 30.0), (r.FloorAreaM2, r.AtticM2, r.SecondaryBuiltM2, r.LotAreaM2, r.MaxRatio));
        Assert.Equal("lokalplan 051", r.Source);
        Assert.Equal(22.5, r.Ratio, 9);
        Assert.Equal(240, r.AllowedM2, 9);
        Assert.Equal(60, r.LeftM2, 9);
        Assert.Equal("algoritmisk beregnet, vejledende, uden BR18-fradrag", SheetRight.RightLine(r, SiteSample.Da).Note);
    }

    // byg038 has neither attic nor basement: the attic and the basement's high part (eta020 − eta022) are added once,
    // the low part (eta022) never.
    [Fact]
    public void The_used_attic_and_the_high_basement_count_the_low_basement_doesn_t()
    {
        var r = Reckon(SiteSample.Facts() with
        {
            Buildings = With(SiteSample.House with { AtticM2 = 76, BasementM2 = 90, BasementDeepM2 = 30, BasementUnknownM2 = 0 }),
        });
        Assert.Equal((150.0, 76.0, 60.0, 30.0, 286.0), (r.FloorAreaM2, r.AtticM2, r.BasementM2, r.BasementLowM2, r.TotalM2));
    }

    public static TheoryData<string, double?, double?, double?, double, double, double> Basements => new()
    {
        { "only low", 90, 90, 0, 0, 90, 0 },
        { "only high", 90, 0, 0, 90, 0, 0 },
        { "none", 0, 0, 0, 0, 0, 0 },
        { "eta022 missing: unknown, not counted", 90, 0, 90, 0, 0, 90 },
        { "one row low, one without eta022", 150, 60, 90, 0, 60, 90 },
        { "eta022 above the whole: all low", 90, 90, 0, 0, 90, 0 },
        { "stored before the unknown part: all but eta022 unknown", 90, 30, null, 0, 30, 60 },
        { "stored without the basement: none", null, null, null, 0, 0, 0 },
    };

    [Theory]
    [MemberData(nameof(Basements))]
    public void The_basement_s_high_part_counts_the_unknown_part_not(string what, double? all, double? low, double? unknown, double high,
        double notCounted, double unknownOut)
    {
        var r = Reckon(SiteSample.Facts() with
        {
            Buildings = With(SiteSample.House with { BasementM2 = all, BasementDeepM2 = low, BasementUnknownM2 = unknown }),
        });
        Assert.True(r.Gap == BuildingRightGap.None, what);
        Assert.Equal((high, notCounted, unknownOut, 150 + high, 150 + high + unknownOut),
            (r.BasementM2, r.BasementLowM2, r.BasementUnknownM2, r.TotalM2, r.TotalMaxM2));
    }

    // BR18 § 455 doesn't tell dwellings from business, and byg038 is without the basement on both.
    [Fact]
    public void An_office_s_basement_counts_as_a_house_s()
    {
        var r = Reckon(SiteSample.Facts() with
        {
            Buildings = With(SiteSample.House with { UseCode = 320, BasementM2 = 90, BasementDeepM2 = 30, BasementUnknownM2 = 0 }),
        });
        Assert.Equal((60.0, 30.0), (r.BasementM2, r.BasementLowM2));
    }

    // Skolegade 1, Vejle (T1-2): three basements without eta022. The likeliest figure in the line, 141,9 %; the
    // basement in the note, 194,5 % if it were all high.
    [Fact]
    public void Skolegade_1_s_basement_without_a_height_is_in_the_note_not_the_figure()
    {
        using var doc = JsonDocument.Parse(Fixtures.DataText("skolegade-1-bbr.json"));
        var floors = doc.RootElement.GetProperty("BBR_Etage").EnumerateArray().ToList();
        var all = doc.RootElement.GetProperty("BBR_Bygning").EnumerateArray().Select(PropertyRows.BuildingFromNode);
        var buildings = PropertyRows.StandingBuildings(all, []).Select(b => PropertyRows.WithFloors(b, floors)).ToList();
        // Building 4 is historic (status 10).
        Assert.Equal([(1, 1211.0, 0.0), (2, 963.0, 0.0), (3, 1349.0, 0.0)],
            buildings.Select(b => (b.Number!.Value, b.BasementUnknownM2!.Value, b.BasementDeepM2!.Value)));

        var facts = SiteSample.Facts() with
        {
            Planning = SitePart<SitePlanning>.Ok(FrameOnly(100)),
            Lot = SitePart<SiteLot>.Ok(new SiteLot([SiteSample.Parcel("94e", 6692)], 6692, 0, [])),
            Buildings = With([.. buildings]),
        };
        var r = Reckon(facts);
        Assert.Equal((BuildingRightGap.None, 9495.0, 0.0, 3523.0, 13018.0), (r.Gap, r.TotalM2, r.BasementM2, r.BasementUnknownM2, r.TotalMaxM2));
        Assert.Equal(141.9, Math.Round(r.Ratio, 1));
        Assert.Equal(194.5, Math.Round(r.RatioMax, 1));

        var line = SheetRight.RightLine(r, SiteSample.Da);
        Assert.Equal("bebygget ca. 142 %, over planens maks. 100 % med ca. 2.803 m² etageareal", line.Text);
        Assert.Equal("+ 3.523 m² kælder, som BBR ikke angiver højden af; tæller kun, hvis loftet er over 1,25 m over terræn (så ca. 195 %); "
            + "ingen lokalplan fundet i Plandata – tallet er kommuneplanrammens, som ikke giver en byggeret; kommunen kan nedlægge forbud mod "
            + "byggeri over den (planloven § 12, stk. 3); algoritmisk beregnet, vejledende, uden BR18-fradrag", line.Note);

        var under = SheetRight.RightLines(r, SiteSample.Da).Select(l => $"{l.Label}: {l.Text}").ToList();
        Assert.Contains("Kælder, højde ukendt: 3.523 m², som BBR ikke angiver højden af; tæller kun, hvis loftet er over 1,25 m over terræn "
            + "(BR18 § 455, stk. 3, nr. 1)", under);
        Assert.Contains("Bebyggelsesprocent i dag: 141,9 % (etageareal / grundareal); 194,5 %, hvis kælderen af ukendt højde tæller", under);
        Assert.Contains("Over planens maks.: ca. 2.803 m²; ca. 6.326 m², hvis kælderen af ukendt højde tæller", under);
    }

    // What the plan reckons of, beside which parcels Jega took: never "the address's own" for five parcels added up.
    [Theory]
    [InlineData(BuildingRight.BasisProperty, 5, false, "Planen regner bebyggelsesprocenten for den enkelte ejendom; her er den regnet for de 5 jordstykker, BBR har som én grund (samme ejendom, fælles skel).")]
    [InlineData(BuildingRight.BasisPlot, 1, false, "Planen regner bebyggelsesprocenten for den enkelte grund; her er den regnet for adressens jordstykke – BBR har ikke flere jordstykker på grunden.")]
    [InlineData(BuildingRight.BasisProperty, 1, true, "Planen regner bebyggelsesprocenten for den enkelte ejendom; her er den kun regnet for adressens eget jordstykke, da BBR's øvrige jordstykker på grunden ikke kunne hentes.")]
    [InlineData(null, 3, false, "Planen siger ikke, hvad bebyggelsesprocenten regnes for; her er den regnet for de 3 jordstykker, BBR har som én grund (samme ejendom, fælles skel).")]
    public void The_basis_line_says_which_parcels_were_reckoned(int? basis, int parcels, bool ownOnly, string said)
    {
        var r = Reckon(SiteSample.Facts()) with { Basis = basis, Parcels = parcels, OwnOnly = ownOnly };
        Assert.Contains(said, SheetRight.RightLines(r, SiteSample.Da).Select(l => l.Text));
        Assert.DoesNotContain(SheetRight.RightLines(r, SiteSample.Da), l => l.Note?.Contains("øvrige jordstykker") == true);
    }

    // Per parcel: "the address's own" only where DAR's was what counted; with none of DAR's among them all count.
    [Theory]
    [InlineData("id-12a", "her er den regnet for adressens eget jordstykke.")]
    [InlineData("id-99x", "her er den regnet for de 2 jordstykker, BBR har som én grund (samme ejendom, fælles skel).")]
    public void Per_parcel_says_own_only_when_the_own_was_counted(string dar, string said)
    {
        var lot = new SiteLot([SiteSample.Parcel("12a", 800), SiteSample.Parcel("12b", 400)], 1200, 0, []);
        var r = Reckon(Planned(FrameOnly(30, BuildingRight.BasisParcel)) with
        {
            Lot = SitePart<SiteLot>.Ok(lot),
            Parcels = SitePart<IReadOnlyList<string>>.Ok([dar]),
        });
        Assert.Contains(SheetRight.RightLines(r, SiteSample.Da), l => l.Text.EndsWith(said));
    }

    // A 7000 number taken out of two: not "BBR has no other parcels", which the OBS line would contradict.
    [Fact]
    public void A_road_number_left_out_is_said()
    {
        var lot = new SiteLot([SiteSample.Parcel("12a", 800), SiteSample.Parcel("7000b", 300)], 1100, 0, []);
        var r = Reckon(Planned(FrameOnly(30, BuildingRight.BasisPlot)) with { Lot = SitePart<SiteLot>.Ok(lot) });
        Assert.Contains(SheetRight.RightLines(r, SiteSample.Da),
            l => l.Text.EndsWith("her er den regnet for adressens jordstykke; vejnummeret (7000) er ikke regnet med."));
    }

    // Three parcels, one a 7000 number with road area: the sentence and the OBS line say the same lot area.
    [Fact]
    public void A_road_number_left_out_of_several_agrees_with_the_OBS_line()
    {
        var lot = new SiteLot([SiteSample.Parcel("12a", 800), SiteSample.Parcel("12b", 400) with { RoadAreaM2 = 20 },
            SiteSample.Parcel("7000c", 300) with { RoadAreaM2 = 300 }], 1500, 320, []);
        var r = Reckon(Planned(FrameOnly(30, BuildingRight.BasisPlot)) with { Lot = SitePart<SiteLot>.Ok(lot) });
        Assert.Contains(SheetRight.RightLines(r, SiteSample.Da), l => l.Text.EndsWith(
            "her er den regnet for de 2 jordstykker, BBR har som én grund (samme ejendom, fælles skel). Vejnummeret (7000) er ikke regnet med."));
        Assert.Equal(20, r.RoadAreaM2);
        Assert.Contains(SiteRules.LotWarnings(lot, SiteSample.Da), o => o.Text.StartsWith("20 m² af grunden er vejareal"));
    }

    [Fact]
    public void Several_own_parcels_per_parcel_are_said_in_the_plural()
    {
        var lot = new SiteLot([SiteSample.Parcel("12a", 800), SiteSample.Parcel("12b", 400), SiteSample.Parcel("12c", 300)], 1500, 0, []);
        var r = Reckon(Planned(FrameOnly(30, BuildingRight.BasisParcel)) with
        {
            Lot = SitePart<SiteLot>.Ok(lot),
            Parcels = SitePart<IReadOnlyList<string>>.Ok(["id-12a", "id-12b"]),
        });
        Assert.Contains(SheetRight.RightLines(r, SiteSample.Da), l => l.Text.EndsWith("her er den regnet for adressens egne 2 jordstykker."));
    }

    [Fact]
    public void The_road_and_rural_zone_gaps_and_the_parcels_in_English()
    {
        var en = new System.Globalization.CultureInfo("en");
        Assert.Equal("can't be reckoned: the parcels are registered as road area in Matriklen",
            SheetRight.RightLine(new BuildingRight(BuildingRightGap.RoadOnly, Parcels: 2), en).Text);
        Assert.StartsWith("can't be reckoned: probably rural zone (no zone in Plandata.dk), and there is no local plan",
            SheetRight.RightLine(new BuildingRight(BuildingRightGap.FrameInLandzone, MaxRatio: 25, Source: "x"), en).Text);
        var r = Reckon(SiteSample.Facts()) with { Basis = null, Parcels = 1, RoadLeftOut = true };
        Assert.Contains(SheetRight.RightLines(r, en),
            l => l.Text == "The plan doesn't say what the plot ratio is reckoned for; here it is reckoned for the address's parcel; the road number (7000) isn't counted.");
    }

    [Fact]
    public void Two_road_parcels_are_said_in_the_plural()
    {
        var lot = new SiteLot([Road("12a", 500), Road("12b", 300)], 800, 800, []);
        var r = Reckon(SiteSample.Facts() with { Lot = SitePart<SiteLot>.Ok(lot) });
        Assert.Equal("kan ikke regnes: jordstykkerne er registreret som vejareal i Matriklen", SheetRight.RightLine(r, SiteSample.Da).Text);
    }

    // The address's own parcel of 0 m² while the lot has more: no division by 0.
    [Fact]
    public void An_own_parcel_of_0_m2_is_a_gap()
    {
        var lot = new SiteLot([SiteSample.Parcel("12a", 0), SiteSample.Parcel("12b", 400)], 400, 0, []);
        var r = Reckon(Planned(FrameOnly(30, BuildingRight.BasisParcel)) with { Lot = SitePart<SiteLot>.Ok(lot) });
        Assert.Equal(BuildingRightGap.NoLotArea, r.Gap);
    }

    [Fact]
    public void The_new_gaps_in_English()
    {
        var en = new System.Globalization.CultureInfo("en");
        var lot = new SiteLot([SiteSample.Parcel("12a", 1000)], 1000, 0, [new SiteProtection(SiteProtectionKind.DuneProtection, SiteExtent.Whole, 1000)]);
        var r = Reckon(Planned(FrameOnly(10) with { Zone = "Sommerhusområde" }) with { Lot = SitePart<SiteLot>.Ok(lot) });
        Assert.StartsWith("can't be reckoned: dune protection (klitfredning) on the whole lot (Matriklen)", SheetRight.RightLine(r, en).Text);
        Assert.Equal("can't be reckoned: local plan 051 gives no plot ratio in Plandata.dk – see the local plan's pdf",
            SheetRight.RightLine(new BuildingRight(BuildingRightGap.LocalPlanNoMax, Source: "local plan 051"), en).Text);
    }

    [Fact]
    public void Basement_without_a_height_below_the_max_and_above_it_when_counted()
    {
        var r = Reckon(SiteSample.Facts() with { Buildings = With(SiteSample.House with { BasementM2 = 100, BasementDeepM2 = 0, BasementUnknownM2 = 100 }) });
        var under = SheetRight.RightLines(r, SiteSample.Da).Select(l => $"{l.Label}: {l.Text}").ToList();
        // 240 allowed: 150 m² leaves 90, with the 100 m² basement 10 over.
        Assert.Contains("Tilbage: ca. 90 m²; over planens maks. med ca. 10 m², hvis kælderen af ukendt højde tæller", under);
    }

    [Fact]
    public void A_garage_without_floor_area_counts_its_built_area_a_house_without_one_is_a_gap()
    {
        var r = Reckon(SiteSample.Facts() with { Buildings = With(SiteSample.House, SiteSample.Garage) });
        Assert.Equal((150.0, 22.0, 172.0), (r.FloorAreaM2, r.SecondaryBuiltM2, r.TotalM2));
        Assert.Equal(BuildingRightGap.FloorAreaMissing,
            Reckon(SiteSample.Facts() with { Buildings = With(SiteSample.House with { FloorAreaM2 = 0 }) }).Gap);
        Assert.Equal(BuildingRightGap.FloorAreaMissing,
            Reckon(SiteSample.Facts() with { Buildings = With(SiteSample.House, SiteSample.Garage with { BuiltAreaM2 = null }) }).Gap);
    }

    [Fact]
    public void Built_above_the_max_is_a_negative_left()
    {
        var r = Reckon(SiteSample.Facts() with { Buildings = With(SiteSample.House with { FloorAreaM2 = 300 }) });
        Assert.Equal(37.5, r.Ratio, 9);
        Assert.Equal(-60, r.LeftM2, 9);
    }

    // BBR answered and has no standing building: no gap, all the plan allows left, whatever BBR_Etage did.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_empty_lot_has_all_the_plan_allows_left(bool floorsOk)
    {
        var r = Reckon(SiteSample.Facts() with { Buildings = With(), Floors = floorsOk ? SiteSample.Facts().Floors : SitePart.Failed("x") });
        Assert.Equal((BuildingRightGap.None, true, 0.0, 240.0, 240.0), (r.Gap, r.Empty, r.TotalM2, r.AllowedM2, r.LeftM2));
        Assert.Equal("lokalplan 051", r.Source);
        Assert.False(Reckon(SiteSample.Facts()).Empty);
    }

    public static TheoryData<string, BuildingRightGap> Gaps => new()
    {
        { "no max", BuildingRightGap.NoMax },
        { "plans down", BuildingRightGap.PlansDown },
        { "lot down", BuildingRightGap.LotDown },
        { "parcels down", BuildingRightGap.LotDown },
        { "no parcel", BuildingRightGap.NoLotArea },
        { "two parcels, one without area", BuildingRightGap.NoLotArea },
        { "a road parcel", BuildingRightGap.RoadOnly },
        { "two road parcels", BuildingRightGap.RoadOnly },
        { "buildings down", BuildingRightGap.BuildingsDown },
        { "buildings down, floors down too", BuildingRightGap.BuildingsDown },
        { "floors down", BuildingRightGap.FloorsDown },
        { "attic unknown", BuildingRightGap.FloorsDown },
    };

    [Theory]
    [MemberData(nameof(Gaps))]
    public void A_figure_missing_is_a_gap_never_a_guess(string what, BuildingRightGap gap)
    {
        var f = SiteSample.Facts();
        f = what switch
        {
            "no max" => f with { Planning = SitePart<SitePlanning>.Ok(FrameOnly(null)) },
            "plans down" => f with { Planning = SitePart<SitePlanning>.Failed("x") },
            "lot down" => f with { Lot = SitePart<SiteLot>.Failed("x") },
            "parcels down" => f with { Parcels = SitePart<IReadOnlyList<string>>.Failed("x") },
            "no parcel" => f with { Lot = SitePart<SiteLot>.Ok(new SiteLot([], null, 0, [])) },
            "two parcels, one without area" => f with
            {
                Lot = SitePart<SiteLot>.Ok(new SiteLot([SiteSample.Parcel("12a", 800), SiteSample.Parcel("12b", 0) with { AreaM2 = null }], null, 0, [])),
            },
            "a road parcel" => f with { Lot = SitePart<SiteLot>.Ok(new SiteLot([Road("7000a", 1491)], 1491, 1491, [])) },
            "two road parcels" => f with { Lot = SitePart<SiteLot>.Ok(new SiteLot([Road("7000a", 900), Road("7000b", 600)], 1500, 1500, [])) },
            "buildings down" => f with { Buildings = SitePart<IReadOnlyList<SiteBuilding>>.Failed("x") },
            "buildings down, floors down too" => f with { Buildings = SitePart<IReadOnlyList<SiteBuilding>>.Failed("x"), Floors = SitePart.Failed("x") },
            "floors down" => f with { Floors = SitePart.Failed("x") },
            "attic unknown" => f with { Buildings = With(SiteSample.House with { AtticM2 = null }) },
            _ => throw new ArgumentException(what),
        };
        Assert.Equal(gap, Reckon(f).Gap);
    }
}
