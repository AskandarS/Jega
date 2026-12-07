using System.Globalization;

namespace Jega.Core;

/// <summary>Why the building right can't be reckoned; None when it can.</summary>
public enum BuildingRightGap
{
    None,

    /// <summary>Plandata couldn't be had.</summary>
    PlansDown,

    /// <summary>No delområde, lokalplan or ramme gives a max. plot ratio.</summary>
    NoMax,

    /// <summary>The plan that applies gives 0 %: no building at all, or a figure not filled in; only the plan says which.</summary>
    MaxZero,

    /// <summary>The plan's plot ratio is for its area as a whole (bebygpctaf 1), so a figure for one lot says nothing.</summary>
    AreaAsWhole,

    /// <summary>
    /// A lokalplan holds the lot but gives no plot ratio in Plandata: its pdf says it, never the ramme (BR18 § 166,
    /// planloven § 12, stk. 3).
    /// </summary>
    LocalPlanNoMax,

    /// <summary>The plan gives several plot ratios by use, and BBR's use doesn't tell which.</summary>
    ByUse,

    /// <summary>The lokalplan is registered as kompleks: Plandata holds no extent for it.</summary>
    Complex,

    /// <summary>Facts stored before Jega fetched the lokalplan's own plot ratio: fetched again, it can be told.</summary>
    PlansStale,

    /// <summary>The parcels or the cadastre couldn't be had.</summary>
    LotDown,

    /// <summary>No parcel found, a parcel without an area, or a lot of 0 m².</summary>
    NoLotArea,

    /// <summary>
    /// No lokalplan and (probably) rural zone: a ramme there gives no building right, nor a ban on building over it
    /// (planloven § 12, stk. 3 is for byzone and sommerhusområde); a permit or a notice decides (§§ 35, 36, 38).
    /// </summary>
    FrameInLandzone,

    /// <summary>Every parcel is road area in Matriklen (vejareal at least the registered area): a road lot.</summary>
    RoadOnly,

    /// <summary>A protection (klitfredning, strandbeskyttelse, fredskov) on the whole lot: building needs a dispensation.</summary>
    ProtectedWhole,

    /// <summary>BBR's buildings couldn't be had: never a building right, as what stands on the lot is unknown.</summary>
    BuildingsDown,

    /// <summary>BBR_Etage couldn't be had, so the used attic and the basement are unknown.</summary>
    FloorsDown,

    /// <summary>A building has no floor area, nor (for a garage, carport or shed) a built area.</summary>
    FloorAreaMissing,
}

/// <summary>
/// SiteRules.PlotRatio's answer: $Max % (for None, MaxZero, AreaAsWhole) with its own row's bebygpctaf; $FromFrame: the
/// ramme's, as no lokalplan holds the lot; $Detail: the plot ratios by use, for ByUse.
/// </summary>
public sealed record PlanPlotRatio(BuildingRightGap Gap, double Max = 0, int? Basis = null, string? Source = null, bool FromFrame = false,
    string? Detail = null);

/// <summary>
/// The indicative building right: floor area / lot area (BR18 § 455) without BR18's deductions and additions, read only
/// when $Gap is None. What each field holds is in docs\ARCHITECTURE.md ("The building right").
/// </summary>
public sealed record BuildingRight(BuildingRightGap Gap, double FloorAreaM2 = 0, double AtticM2 = 0, double SecondaryBuiltM2 = 0,
    double LotAreaM2 = 0, double MaxRatio = 0, string? Source = null, double BasementM2 = 0, double BasementLowM2 = 0, bool Empty = false,
    int? Basis = null, double RoadAreaM2 = 0, double BasementUnknownM2 = 0, bool FromFrame = false, string? Detail = null,
    int Parcels = 1, bool OwnOnly = false, string? Zone = null, bool Farm = false, SiteProtectionKind? Protection = null,
    bool Own = false, bool RoadLeftOut = false)
{
    /// <summary>Plandata's bebygpctaf (code list Bygberegnaf): the area the plot ratio is reckoned of.</summary>
    public const int BasisAreaAsWhole = 1, BasisProperty = 2, BasisPlot = 3, BasisParcel = 4;

    /// <summary>
    /// byg038 + the used attic (eta021) + the basement's high part + the built area of the secondary buildings without
    /// byg038. $BasementLowM2 (eta022) and $BasementUnknownM2 are left out.
    /// </summary>
    public double TotalM2 => FloorAreaM2 + AtticM2 + BasementM2 + SecondaryBuiltM2;

    /// <summary>TotalM2 with the basement of unknown height, as if all of it were high.</summary>
    public double TotalMaxM2 => TotalM2 + BasementUnknownM2;

    public double Ratio => TotalM2 / LotAreaM2 * 100;

    /// <summary>Ratio of TotalMaxM2.</summary>
    public double RatioMax => TotalMaxM2 / LotAreaM2 * 100;

    /// <summary>LeftM2 if the basement of unknown height counted.</summary>
    public double LeftMaxM2 => AllowedM2 - TotalMaxM2;

    public double AllowedM2 => LotAreaM2 * MaxRatio / 100;

    /// <summary>Negative when built above the plan's max.</summary>
    public double LeftM2 => AllowedM2 - TotalM2;

    /// <summary>
    /// The max. as SiteRules.PlotRatio takes it, as the sheet's "Maks. bebyggelse" does. Every building counts, the
    /// house's built-in garage too; a figure missing is a gap, never a guess.
    /// </summary>
    public static BuildingRight Reckon(SiteFacts facts, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        if (facts.Planning is not { IsOk: true, Value: { } planning })
        {
            return new(BuildingRightGap.PlansDown);
        }
        var use = MainUse(facts);
        var plan = SiteRules.PlotRatio(planning, use, c);
        // What holds for the whole lot (a road, a protection, rural zone) goes before a gap in the plan's own figures:
        // the plan's max. wouldn't decide there anyway. Their max. is said only when the plan gave one.
        var (maxRatio, source) = plan.Gap == BuildingRightGap.None ? (plan.Max, plan.Source) : (0, null);
        // The zone map has no "Landzone" (kept in case it gets one): no zone is rural zone, with or without a ramme. The
        // rare hole in the map in byzone is taken for rural zone too, as the open land without a ramme is the common case.
        var landzone = planning.LocalPlans.Count == 0 && (planning.Zone == "Landzone" || planning.Zone is null);
        var lot = facts.Parcels.IsOk && facts.Lot is { IsOk: true, Value: { } had } ? had : null;
        if (lot is not null && IsRoadOnly(lot))
        {
            return new(BuildingRightGap.RoadOnly, Parcels: lot.Parcels.Count);
        }
        if (lot is { Parcels.Count: > 0, AreaM2: > 0 } && lot.Protections.FirstOrDefault(p => p.Extent == SiteExtent.Whole) is { } protection)
        {
            // In rural zone the ramme's max. is no building right, so not said beside the protection either.
            return landzone
                ? new(BuildingRightGap.ProtectedWhole, Protection: protection.Kind)
                : new(BuildingRightGap.ProtectedWhole, MaxRatio: maxRatio, Source: source, Protection: protection.Kind);
        }
        if (landzone)
        {
            return new(BuildingRightGap.FrameInLandzone, MaxRatio: maxRatio, Source: source, Zone: planning.Zone,
                Farm: facts.Ownership.Agricultural is { IsOk: true, Value.Length: > 0 });
        }
        if (plan.Gap != BuildingRightGap.None)
        {
            return new(plan.Gap, Source: plan.Source, Detail: plan.Detail);
        }
        var (basis, fromFrame) = (plan.Basis, plan.FromFrame);

        if (lot is null)
        {
            return new(BuildingRightGap.LotDown);
        }
        // Matriklen's registered area includes the road area, as § 454 counts it.
        if (lot.Parcels.Count == 0 || lot.AreaM2 is null || lot.AreaM2 <= 0)
        {
            return new(BuildingRightGap.NoLotArea);
        }
        var counted = Counted(lot.Parcels, facts.Parcels.Value!, basis);
        var whole = counted.Count == lot.Parcels.Count;
        var (lotArea, road) = whole ? (lot.AreaM2.Value, lot.RoadAreaM2) : (counted.Sum(p => p.AreaM2!.Value), counted.Sum(p => p.RoadAreaM2 ?? 0));
        if (lotArea <= 0)
        {
            return new(BuildingRightGap.NoLotArea);
        }
        var ownOnly = !facts.LotParcels.IsOk;
        // Said only where the address's own were what counted: Counted takes all when DAR's aren't among them.
        var own = basis == BasisParcel && counted.All(p => facts.Parcels.Value!.Contains(p.Id));
        var roadLeftOut = lot.Parcels.Any(p => p.PublicRoad && !counted.Contains(p));

        if (facts.Buildings is not { IsOk: true, Value: { } all })
        {
            return new(BuildingRightGap.BuildingsDown);
        }
        // Not what stands on a parcel left out; BBR can put a building on a parcel outside the lot, and it stays.
        var left = lot.Parcels.Where(p => !counted.Contains(p)).Select(p => p.Id).ToHashSet();
        var buildings = all.Where(b => b.ParcelId is null || !left.Contains(b.ParcelId)).ToList();
        // BBR answered and has none standing: the floors don't matter then.
        if (buildings.Count == 0)
        {
            return new(BuildingRightGap.None, LotAreaM2: lotArea, MaxRatio: maxRatio, Source: source, Empty: true, Basis: basis,
                RoadAreaM2: road, FromFrame: fromFrame, Parcels: counted.Count, OwnOnly: ownOnly, Own: own, RoadLeftOut: roadLeftOut);
        }
        if (!facts.Floors.IsOk)
        {
            return new(BuildingRightGap.FloorsDown);
        }

        double floor = 0, attic = 0, secondary = 0, basement = 0, basementLow = 0, basementUnknown = 0;
        foreach (var b in buildings)
        {
            // BBR writes 0 for a floor area not registered; a garage, carport or shed without one is taken as one storey.
            if (b.FloorAreaM2 is { } f && f > 0)
            {
                floor += f;
            }
            else if (SiteRules.IsSecondary(b) && b.BuiltAreaM2 is { } built && built > 0)
            {
                secondary += built;
            }
            else
            {
                return new(BuildingRightGap.FloorAreaMissing);
            }
            if (b.AtticM2 is not { } a)
            {
                return new(BuildingRightGap.FloorsDown);
            }
            attic += a;
            var (high, low, unknown) = Basement(b);
            basement += high;
            basementLow += low;
            basementUnknown += unknown;
        }
        return new(BuildingRightGap.None, floor, attic, secondary, lotArea, maxRatio, source, basement, basementLow, Basis: basis,
            RoadAreaM2: road, BasementUnknownM2: basementUnknown, FromFrame: fromFrame, Parcels: counted.Count, OwnOnly: ownOnly, Own: own,
            RoadLeftOut: roadLeftOut);
    }

    /// <summary>Every parcel is road area in Matriklen: a road lot (RoadOnly, and the sheet's note on road area).</summary>
    // Per parcel, not on the sum: a road parcel beside a house parcel would hide in it.
    public static bool IsRoadOnly(SiteLot lot) => lot.Parcels.Count > 0 && lot.Parcels.All(p => p.AreaM2 is > 0 && p.RoadAreaM2 >= p.AreaM2);

    /// <summary>
    /// The parcels of BBR's grund the lot area is of (BR18 § 454); the rule is in docs\ARCHITECTURE.md ("The building right").
    /// </summary>
    public static IReadOnlyList<SiteParcel> Counted(IReadOnlyList<SiteParcel> parcels, IReadOnlyList<string> own, int? basis)
    {
        var kept = parcels.Count > 1 ? parcels.Where(p => !p.PublicRoad).ToList() : [.. parcels];
        if (basis == BasisParcel && kept.Where(p => own.Contains(p.Id)).ToList() is { Count: > 0 } owned)
        {
            kept = owned;
        }
        return kept.Count > 0 ? kept : parcels;
    }

    /// <summary>
    /// m²: above 1.25 m (counts once: byg038 has no basement, BBR's bilag 1), below (eta022, § 455, stk. 3, nr. 1 leaves
    /// it out) and of unknown height (rows without eta022). Facts stored without the last: all but eta022 unknown.
    /// </summary>
    public static (double High, double Low, double Unknown) Basement(SiteBuilding b)
    {
        var all = b.BasementM2 ?? 0;
        var low = Math.Min(all, b.BasementDeepM2 ?? 0);
        var unknown = Math.Min(all - low, b.BasementUnknownM2 ?? all - low);
        return (all - low - unknown, low, unknown);
    }

    /// <summary>byg021 of the main building (not a garage or a shed); null when BBR couldn't be had or has none.</summary>
    public static int? MainUse(SiteFacts facts) =>
        facts.Buildings is { IsOk: true, Value: { } all } ? SiteRules.Largest(all.Where(b => !SiteRules.IsSecondary(b)))?.UseCode : null;
}
