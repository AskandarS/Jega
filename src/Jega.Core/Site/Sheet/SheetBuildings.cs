using System.Globalization;
using static Jega.Core.SiteText;

namespace Jega.Core;

// The sheet's Bygninger: each building's heading, areas and details, its warnings, and the building right's figures.
internal static class SheetBuildings
{
    internal static SiteSection Buildings(SiteFacts facts, SiteCodeText codes, CultureInfo c)
    {
        var lines = new List<SiteLine>();
        var title = Get("Site_SectionBuildings", c);
        if (!facts.Buildings.IsOk)
        {
            lines.Add(new("", Fill(c, "Site_BbrDown", Down(facts.Buildings.Part, c)), SiteLineKind.Down));
            return new SiteSection(title, lines);
        }
        var all = facts.Buildings.Value;
        if (all.Count == 0)
        {
            lines.Add(new("", Get("Site_NoBuildings", c)));
        }
        else if (!facts.Floors.IsOk)
        {
            lines.Add(new(Get("Site_LabelFloors", c), Fill(c, "Site_FloorsDown", Down(facts.Floors, c)), SiteLineKind.Down));
        }

        var obsLabel = Get("Site_LabelObs", c);
        foreach (var b in all)
        {
            lines.Add(new("", HeadingWithYears(b, codes, c), SiteLineKind.Heading));
            lines.Add(new("", BuildingAreas(b, c)));
            if (BuildingDetails(b, codes, c) is { } details)
            {
                lines.Add(new("", details));
            }
            if (!string.IsNullOrWhiteSpace(b.Notes))
            {
                lines.Add(new("", Fill(c, "Site_NotesLine", b.Notes.Trim())));
            }
            lines.AddRange(SiteRules.BuildingWarnings(b, codes, c).Select(w => new SiteLine(obsLabel, Capital(w.Text, c), SiteLineKind.Warning)));
            if (b.NegativeFloorsM2 is { } negative && negative > 0)
            {
                lines.Add(new(obsLabel, Fill(c, "Site_NegativeFloors", M2(negative, c)), SiteLineKind.Warning));
            }
        }
        var integrated = SiteRules.IntegratedM2(all);
        if (integrated > 0)
        {
            lines.Add(new(obsLabel, Fill(c, "Site_Integrated", M2(integrated, c)), SiteLineKind.Warning));
        }
        // The figures the overview's line stands on; why it can't be reckoned is said there.
        if (BuildingRight.Reckon(facts, c) is { Gap: BuildingRightGap.None } right)
        {
            lines.AddRange(SheetRight.RightLines(right, c));
        }
        return new SiteSection(title, lines, all.Count.ToString(c));
    }

    internal static string HeadingWithYears(SiteBuilding b, SiteCodeText codes, CultureInfo c)
    {
        // BBR writes 1000 for an unknown year: anything before 1200 is unknown.
        var year = b.YearBuilt switch
        {
            >= 1200 => Fill(c, "Site_Built", b.YearBuilt),
            not null => Get("Site_BuiltUnknown", c),
            null => "",
        };
        if (b.YearExtended is >= 1200)
        {
            year += Fill(c, "Site_Extended", b.YearExtended);
        }
        return SiteRules.BuildingHeading(b, codes, c) + year;
    }

    // "Bebygget 150 m², etageareal 150 m² + udnyttet tagetage 76 m², 1 etage, kælder 60 m², heraf 20 m² med loft under
    // 1,25 m over terræn".
    internal static string BuildingAreas(SiteBuilding b, CultureInfo c) =>
        Fill(c, "Site_Areas", M2(b.BuiltAreaM2, c), FloorArea(b) is { } floor ? M2(floor, c) : Get("Site_NotRegistered", c))
        + (b.AtticM2 is > 0 ? Fill(c, "Site_Attic", M2(b.AtticM2, c)) : "")
        + (b.Storeys is { } storeys and not 0 ? ", " + Storeys(storeys, c) : "")
        + Basement(b, c);

    // The parts as BuildingRight takes them: eta022 low, the rows without it of unknown height.
    private static string Basement(SiteBuilding b, CultureInfo c)
    {
        if (b.BasementM2 is not { } all || all <= 0)
        {
            return "";
        }
        var (_, low, unknown) = BuildingRight.Basement(b);
        if (unknown >= all)
        {
            return Fill(c, "Site_BasementUnknown", M2(all, c));
        }
        if (unknown > 0)
        {
            return low > 0 ? Fill(c, "Site_BasementPart", M2(all, c), M2(low, c)) + Fill(c, "Site_BasementUnknownMore", M2(unknown, c))
                : Fill(c, "Site_BasementUnknownOf", M2(all, c), M2(unknown, c));
        }
        return low <= 0 ? Fill(c, "Site_Basement", M2(all, c))
            : low >= all ? Fill(c, "Site_BasementLow", M2(all, c))
            : Fill(c, "Site_BasementPart", M2(all, c), M2(low, c));
    }

    // BBR writes 0 for a floor area not registered on garages and outbuildings, and no building has 0 m² of floor.
    internal static double? FloorArea(SiteBuilding b) => b.FloorAreaM2 is > 0 ? b.FloorAreaM2 : null;

    internal static string Storeys(double n, CultureInfo c) => Fill(c, n == 1 ? "Site_Storey" : "Site_Storeys", Number(n, c));

    // Fibercement herunder asbest (3) is said in plain words; the warning under it says the rest.
    internal static string? BuildingDetails(SiteBuilding b, SiteCodeText codes, CultureInfo c)
    {
        string Code(string list, int code) => LowerFirst(SiteText.Code(codes, list, code, c), c);
        string Material(string list, int code) => code == 3 ? Get("Site_Fibercement", c) : Code(list, code);
        var details = new List<string>();
        if (b.WallMaterial is { } wall)
        {
            details.Add(Fill(c, "Site_Wall", Material(BbrCodes.Wall, wall)));
        }
        if (b.RoofMaterial is { } roof)
        {
            details.Add(Fill(c, "Site_Roof", Material(BbrCodes.Roof, roof)));
        }
        if (b.Heating is { } heating)
        {
            details.Add(b.HeatingFuel is { } fuel
                ? Fill(c, "Site_HeatingFuel", Code(BbrCodes.Heating, heating), Code(BbrCodes.Fuel, fuel))
                : Fill(c, "Site_Heating", Code(BbrCodes.Heating, heating)));
        }
        // "afløb {0}", but a code text that starts with the word itself ("Afløb til offentligt kloaksystem") alone, so
        // it doesn't read "afløb afløb …".
        string Named(string key, string text) =>
            text.StartsWith(Fill(c, key, "").Trim(), StringComparison.CurrentCultureIgnoreCase) ? text : Fill(c, key, text);
        if (b.Drainage is { } drainage)
        {
            details.Add(Named("Site_Drainage", Code(BbrCodes.Drainage, drainage)));
        }
        if (b.WaterSupply is { } water)
        {
            details.Add(Named("Site_Water", Code(BbrCodes.WaterSupply, water)));
        }
        foreach (var (key, area) in new[]
        {
            ("Site_IntegratedGarage", b.IntegratedGarageM2), ("Site_IntegratedCarport", b.IntegratedCarportM2),
            ("Site_IntegratedShed", b.IntegratedShedM2), ("Site_Covered", b.CoveredAreaM2),
        })
        {
            if (area is { } m2 and not 0)
            {
                details.Add(Fill(c, key, M2(m2, c)));
            }
        }
        if (b.DeviatingFloors is { } deviating and not 0)
        {
            details.Add(Code(BbrCodes.DeviatingFloors, deviating));
        }
        return details.Count == 0 ? null : Capital(string.Join(" · ", details), c);
    }
}
