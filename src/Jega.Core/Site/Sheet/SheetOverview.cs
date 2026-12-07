using System.Globalization;
using static Jega.Core.SiteText;

namespace Jega.Core;

// The sheet's front: one line per fact, the OBS and the links.
internal static class SheetOverview
{
    internal static SiteOverview Overview(SiteFacts facts, SiteCodeText codes, CultureInfo c)
    {
        var lines = new List<SiteLine> { new(Get("Site_LabelMunicipality", c), Municipality(facts, c)) };

        if (!facts.Planning.IsOk)
        {
            lines.Add(new(Get("Site_LabelPlans", c), Fill(c, "Site_PlansDownOverview", Down(facts.Planning.Part, c)), SiteLineKind.Down));
        }
        else
        {
            var p = facts.Planning.Value;
            lines.Add(new(Get("Site_LabelZone", c), SiteRules.ZoneText(p, c)));
            // Lokalplan and kommuneplan each on their own line, so "Plan" can't be read as the one or the other.
            lines.Add(new(Get("Site_LabelPlan", c), SheetPlans.PlanLine(p, facts.PlanExtras, c)));
            lines.Add(new(Get("Site_LabelFrame", c), SheetPlans.FrameLine(p, c)));
            lines.Add(new(Get("Site_LabelMax", c), SheetPlans.MaxLine(p, BuildingRight.MainUse(facts), c)));
        }

        // The lot: the first part it needs that couldn't be had, else the cadastre, or none found; the BFE number with it.
        var lotLabel = Get("Site_LabelLot", c);
        if (SiteSheetBuilder.LotDown(facts) is { } lotDown)
        {
            lines.Add(new(lotLabel, Fill(c, "Site_BbrDownOverview", Down(lotDown, c)), SiteLineKind.Down));
        }
        else if (SiteSheetBuilder.Lot(facts) is { } lot)
        {
            var ejerlav = SiteSheetBuilder.Ejerlav(facts);
            var text = ejerlav == null
                ? Fill(c, "Site_LotOverviewNoEjerlav", OverviewNumbers(lot, c), M2(lot.AreaM2, c))
                : Fill(c, "Site_LotOverview", OverviewNumbers(lot, c), ejerlav, M2(lot.AreaM2, c));
            if (SiteSheetBuilder.Bfe(facts) is { Count: > 0 } bfe)
            {
                text += " · " + Fill(c, "Site_Bfe", string.Join(", ", bfe));
            }
            lines.Add(new(lotLabel, text));
        }
        else
        {
            lines.Add(new(lotLabel, Get("Site_NoLotOverview", c)));
        }

        var buildingsLabel = Get("Site_LabelBuildings", c);
        if (!facts.Buildings.IsOk)
        {
            lines.Add(new(buildingsLabel, Fill(c, "Site_BbrDownOverview", Down(facts.Buildings.Part, c)), SiteLineKind.Down));
        }
        else
        {
            var all = facts.Buildings.Value;
            lines.Add(new(buildingsLabel, all.Count == 0 ? Get("Site_NoBuildingsOverview", c) : BuildingsLine(all, codes, c)));
            if (all.Count > 0)
            {
                lines.Add(new(Get("Site_LabelWater", c), WaterLine(all, codes, c)));
            }
        }

        // With the plans only: when they are down, their line says it, and there is no max. to reckon against.
        if (facts.Planning.IsOk)
        {
            lines.Add(SheetRight.RightLine(BuildingRight.Reckon(facts, c), c));
        }

        // Always there, as the other seven: a kind, "ikke registreret i BBR", or why it couldn't be had.
        lines.Add(facts.Ownership.Owners is { IsOk: false } ownersDown
            ? new(Get("Site_LabelOwner", c), Fill(c, "Site_BbrDownOverview", Down(ownersDown.Part, c)), SiteLineKind.Down)
            : new(Get("Site_LabelOwner", c), OwnerLine(facts, codes, c)));

        // The cases need the buildings: when those are down, their line says it for both.
        var casesLabel = Get("Site_LabelCases", c);
        if (facts.Buildings.IsOk)
        {
            lines.Add(facts.Cases is { IsOk: true, Value: { } open }
                ? new(casesLabel, open.Count == 0 ? Get("Site_NoOpenCases", c) : CasesOverview(SiteRules.CaseLines(open, SiteSheetBuilder.Buildings(facts), codes, c), c))
                : new(casesLabel, Fill(c, "Site_BbrDownOverview", Down(facts.Cases.Part, c)), SiteLineKind.Down));
        }

        return new SiteOverview(Get("Site_SectionOverview", c), lines, Obs(facts, codes, c), SiteSheetBuilder.Links(facts, c));
    }

    // The weightiest group first, and within each the mails' order.
    internal static IReadOnlyList<SiteObs> Obs(SiteFacts facts, SiteCodeText codes, CultureInfo c)
    {
        var buildings = SiteSheetBuilder.Buildings(facts);
        var all = new List<SiteObs>();
        all.AddRange(SiteRules.ZoneWarnings(facts.Planning, c));
        all.AddRange(SiteRules.PlanWarnings(facts.Planning, facts.PlanExtras, DateOnly.FromDateTime(facts.FetchedUtc), c));
        all.AddRange(SiteRules.PartNotes(facts, c));
        all.AddRange(SiteRules.LotWarnings(SiteSheetBuilder.Lot(facts), c));
        all.AddRange(SiteRules.OwnershipWarnings(facts.Ownership, c));
        all.AddRange(SiteRules.BuildingsWarnings(buildings, codes, c));
        all.AddRange(SiteRules.DrainageWarnings(buildings, codes, c));
        var integrated = SiteRules.IntegratedM2(buildings);
        if (integrated > 0)
        {
            all.Add(new(SiteObsLevel.Know, Fill(c, "Site_Integrated", M2(integrated, c)), Get("Site_SrcBbr", c)));
        }
        all.AddRange(SiteRules.NoteWarnings(buildings, codes, c));
        // OrderBy is stable: within a group the order above.
        return [.. all.OrderBy(o => o.Level)];
    }

    // "Vejle (0630)": the name from the fixed list, the code as DAR gives it.
    internal static string Municipality(SiteFacts facts, CultureInfo c) =>
        facts.Address.MunicipalityCode is not { Length: > 0 } code ? Get("Site_Unknown", c)
            : Municipalities.Name(code) is { } name ? $"{name} ({code})" : code;

    private static string BuildingsLine(IReadOnlyList<SiteBuilding> all, SiteCodeText codes, CultureInfo c)
    {
        string One(SiteBuilding b) =>
            Capital(SiteRules.BuildingName(b, codes, c), c)
            + (b.YearBuilt is >= 1200 ? Fill(c, "Site_Built", b.YearBuilt) : "")
            + ", " + (SheetBuildings.FloorArea(b) is { } floor ? M2(floor, c) : Get("Site_FloorAreaNotRegistered", c));
        if (all.Count <= SiteSheetBuilder.OverviewBuildings)
        {
            return string.Join("\n", all.Select(One));
        }
        return Fill(c, "Site_BuildingsCount", all.Count, One(SiteRules.Largest(all)!));
    }

    // Both from one building, the largest that has either, so the two belong together; other kinds on other buildings
    // are pointed to under Bygninger, where each says its own.
    private static string WaterLine(IReadOnlyList<SiteBuilding> all, SiteCodeText codes, CultureInfo c)
    {
        var main = SiteRules.Largest(all.Where(b => b.Drainage is not null || b.WaterSupply is not null));
        var drainage = main?.Drainage is { } d ? Code(codes, BbrCodes.Drainage, d, c) : Get("Site_DrainageNone", c);
        var water = main?.WaterSupply is { } w ? Code(codes, BbrCodes.WaterSupply, w, c) : Get("Site_WaterNone", c);
        var others = all.Select(b => b.Drainage).OfType<int>().Distinct().Count() > 1 || all.Select(b => b.WaterSupply).OfType<int>().Distinct().Count() > 1;
        return Capital(drainage, c) + " · " + LowerFirst(water, c) + (others ? Get("Site_WaterOthers", c) : "");
    }

    // BBR's "Ikke beregnet": an owner kind that says nothing, left out.
    private const int OwnerNotReckoned = 99;

    internal static string OwnerLine(SiteFacts facts, SiteCodeText codes, CultureInfo c) =>
        facts.Ownership.Owners is { IsOk: true, Value: { } all } && all.Where(o => o != OwnerNotReckoned).Distinct().ToList() is { Count: > 0 } owners
            ? Capital(string.Join(", ", owners.Select(o => Code(codes, BbrCodes.Owner, o, c))), c)
            : Get("Site_OwnerNone", c);

    // On the overview's Byggesager line, so many cases don't make one unreadable line; all are under Åbne byggesager.
    internal const int OverviewCasesMax = 3;

    private static string CasesOverview(IReadOnlyList<string> lines, CultureInfo c) =>
        lines.Count <= OverviewCasesMax ? string.Join("\n", lines)
            : string.Join("\n", lines.Take(OverviewCasesMax).Append(Fill(c, "Site_CasesMore", lines.Count - OverviewCasesMax)));

    // On the overview's Grund line; more is "5r m.fl. (36 jordstykker)", all are under Grund og ejendom.
    internal const int OverviewParcelsMax = 3;

    private static string OverviewNumbers(SiteLot lot, CultureInfo c) =>
        lot.Parcels.Count <= OverviewParcelsMax ? SiteSheetBuilder.Numbers(lot, c)
            : Fill(c, "Site_ParcelsMore", lot.Parcels[0].Number ?? Get("Site_Unknown", c), lot.Parcels.Count);
}
