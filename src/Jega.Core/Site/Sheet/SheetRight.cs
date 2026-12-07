using System.Globalization;
using static Jega.Core.SiteText;

namespace Jega.Core;

// The building right (BuildingRight) as the sheet writes it: the overview's line and the figures under Bygninger.
internal static class SheetRight
{
    // "bebygget ca. 23 % af maks. 30 % → ca. 60 m² etageareal tilbage", the caveat as its note; or why it can't be
    // reckoned, without one.
    internal static SiteLine RightLine(BuildingRight r, CultureInfo c)
    {
        var label = Get("Site_LabelRight", c);
        if (r.Gap != BuildingRightGap.None)
        {
            return new(label, Fill(c, "Site_RightNone", r.Gap switch
            {
                BuildingRightGap.LocalPlanNoMax => Fill(c, "Site_RightLocalPlanNoMax", r.Source),
                BuildingRightGap.PlansDown => Get("Site_RightPlansDown", c),
                BuildingRightGap.NoMax => Get("Site_RightNoMax", c),
                BuildingRightGap.MaxZero => Fill(c, "Site_RightMaxZero", r.Source),
                BuildingRightGap.AreaAsWhole => Fill(c, "Site_RightAreaAsWhole", r.Source),
                BuildingRightGap.ByUse => Fill(c, "Site_RightByUse", r.Source, r.Detail),
                BuildingRightGap.Complex => Fill(c, "Site_RightComplex", r.Source),
                BuildingRightGap.PlansStale => Get("Site_RightPlansStale", c),
                BuildingRightGap.LotDown => Get("Site_RightLotDown", c),
                BuildingRightGap.NoLotArea => Get("Site_RightNoLotArea", c),
                BuildingRightGap.RoadOnly => Get(r.Parcels > 1 ? "Site_RightRoadOnlySeveral" : "Site_RightRoadOnly", c),
                // Without a Source the plan gave no max. of its own (BuildingRight.Reckon), so none is said.
                BuildingRightGap.ProtectedWhole => Fill(c, r.Source is null ? "Site_RightProtectedWholeNoMax" : "Site_RightProtectedWhole",
                    LowerFirst(SiteRules.ProtectionName(r.Protection!.Value, c), c), Percent(r.MaxRatio, c), r.Source),
                BuildingRightGap.FrameInLandzone => Fill(c, r.Source is null ? "Site_RightFrameLandzoneNoMax" : "Site_RightFrameLandzone",
                    Get(r.Zone is null ? "Site_RightZoneProbablyLand" : "Site_RightZoneLand", c), Percent(r.MaxRatio, c), r.Source)
                    + (r.Farm ? " " + Get("Site_RightFrameLandzoneFarm", c) : ""),
                BuildingRightGap.BuildingsDown => Get("Site_RightBuildingsDown", c),
                BuildingRightGap.FloorsDown => Get("Site_RightFloorsDown", c),
                _ => Get("Site_RightFloorAreaMissing", c),
            }));
        }
        if (r.Empty)
        {
            return new(label, Fill(c, "Site_RightEmpty", M2(FloorM2(r.AllowedM2), c), Percent(r.MaxRatio, c)), Note: Caveat(r, c));
        }
        // The attic and the high basement said outright: they count in the floor area, and a reader of BBR's floor area
        // alone wouldn't see them.
        var now = Percent(Math.Round(r.Ratio, MidpointRounding.AwayFromZero), c) + (r.AtticM2 > 0, r.BasementM2 > 0) switch
        {
            (true, true) => Fill(c, "Site_RightAtticBasement", M2(r.AtticM2, c), M2(r.BasementM2, c)),
            (true, false) => Fill(c, "Site_RightAttic", M2(r.AtticM2, c)),
            (false, true) => Fill(c, "Site_RightBasement", M2(r.BasementM2, c)),
            _ => "",
        };
        var text = r.LeftM2 >= 0
            ? Fill(c, "Site_Right", now, Percent(r.MaxRatio, c), M2(FloorM2(r.LeftM2), c))
            : Fill(c, "Site_RightOver", now, Percent(r.MaxRatio, c), M2(CeilingM2(-r.LeftM2), c));
        // The likeliest figure in the line, the basement BBR gives no height for in the note.
        var unknown = r.BasementUnknownM2 > 0
            ? Fill(c, "Site_RightBasementUnknown", M2(r.BasementUnknownM2, c), Percent(Math.Round(r.RatioMax, MidpointRounding.AwayFromZero), c)) + "; "
            : "";
        return new(label, text, Note: unknown + Caveat(r, c));
    }

    // Without a lokalplan the max. is the ramme's, which binds no one directly: said with the caveat.
    private static string Caveat(BuildingRight r, CultureInfo c) =>
        (r.FromFrame ? Get("Site_RightNoLocalPlan", c) + "; " : "") + Get("Site_RightCaveat", c);

    internal static IEnumerable<SiteLine> RightLines(BuildingRight r, CultureInfo c)
    {
        SiteLine heading = new("", Get("Site_RightHeading", c), SiteLineKind.Heading);
        SiteLine lot = new(Get("Site_LabelRightLot", c), r.RoadAreaM2 > 0
            ? Fill(c, "Site_RightLotRoad", M2(r.LotAreaM2, c), M2(r.RoadAreaM2, c))
            : Fill(c, "Site_RightLot", M2(r.LotAreaM2, c)));
        SiteLine max = new(Get("Site_LabelRightMax", c), Fill(c, "Site_RightMax", Percent(r.MaxRatio, c), r.Source, M2(FloorM2(r.AllowedM2), c)),
            Note: r.FromFrame ? Get("Site_RightNoLocalPlan", c) : null);
        // All of it as a note, so the window shows it grey and italic like the line's caveat.
        SiteLine note = new("", "", SiteLineKind.Note, Note: Get("Site_RightNote", c));
        // What the plan reckons the plot ratio of, and which parcels Jega took (BuildingRight.Counted): said beside the max.
        var counted = r.OwnOnly ? Get("Site_RightCountedOwnOnly", c)
            : r.Own ? (r.Parcels > 1 ? Fill(c, "Site_RightCountedOwnSeveral", r.Parcels) : Get("Site_RightCountedOwn", c))
            : r.Parcels > 1 ? Fill(c, "Site_RightCountedSeveral", r.Parcels) + (r.RoadLeftOut ? " " + Get("Site_RightRoadNotCounted", c) : "")
            : r.RoadLeftOut ? Get("Site_RightCountedOneRoadOut", c)
            : Get("Site_RightCountedOne", c);
        SiteLine[] basis = [new("", Fill(c, r.Basis switch
        {
            BuildingRight.BasisProperty => "Site_RightBasisProperty",
            BuildingRight.BasisPlot => "Site_RightBasisPlot",
            BuildingRight.BasisParcel => "Site_RightBasisParcel",
            _ => "Site_RightBasisNone",
        }, counted), SiteLineKind.Note)];
        if (r.Empty)
        {
            return [heading, lot, max, .. basis, note];
        }
        var floor = Fill(c, "Site_RightFloor", M2(r.TotalM2, c), M2(r.FloorAreaM2, c), M2(r.AtticM2, c))
            + (r.BasementM2 > 0 ? Fill(c, "Site_RightFloorBasement", M2(r.BasementM2, c)) : "")
            + (r.SecondaryBuiltM2 > 0 ? Fill(c, "Site_RightSecondary", M2(r.SecondaryBuiltM2, c)) : "");
        var hasUnknown = r.BasementUnknownM2 > 0;
        string Left(double m2) => M2(m2 >= 0 ? FloorM2(m2) : CeilingM2(-m2), c);
        var leftText = !hasUnknown ? Fill(c, "Site_RightApprox", Left(r.LeftM2))
            : Fill(c, r.LeftM2 >= 0 && r.LeftMaxM2 < 0 ? "Site_RightLeftUnknownOver" : "Site_RightLeftUnknown", Left(r.LeftM2), Left(r.LeftMaxM2));
        var left = new SiteLine(Get(r.LeftM2 >= 0 ? "Site_LabelRightLeft" : "Site_LabelRightOver", c), leftText);
        IEnumerable<SiteLine> low = r.BasementLowM2 > 0
            ? [new(Get("Site_LabelRightBasementLow", c), Fill(c, "Site_RightBasementLow", M2(r.BasementLowM2, c)))]
            : [];
        IEnumerable<SiteLine> unknown = hasUnknown
            ? [new(Get("Site_LabelRightBasementUnknown", c), Fill(c, "Site_RightBasementUnknownLine", M2(r.BasementUnknownM2, c)))]
            : [];
        var ratio = Percent(Math.Round(r.Ratio, 1, MidpointRounding.AwayFromZero), c);
        var now = hasUnknown
            ? Fill(c, "Site_RightNowUnknown", ratio, Percent(Math.Round(r.RatioMax, 1, MidpointRounding.AwayFromZero), c))
            : Fill(c, "Site_RightNow", ratio);
        return
        [
            heading,
            new(Get("Site_LabelRightFloor", c), floor),
            .. low,
            .. unknown,
            lot,
            new(Get("Site_LabelRightNow", c), now),
            max,
            .. basis,
            left,
            note,
        ];
    }

    // Whole m², what is left rounded down and what is over rounded up, so neither reads larger than it is; the
    // tolerance keeps 240 − 180 from flooring to 59.
    private static double FloorM2(double m2) => Math.Floor(m2 + 1e-6);

    private static double CeilingM2(double m2) => Math.Ceiling(m2 - 1e-6);
}
