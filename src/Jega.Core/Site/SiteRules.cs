using System.Globalization;

namespace Jega.Core;

/// <summary>
/// The sheet's rules as plain functions of the facts. A value the data lacks
/// is said so, never guessed. $language null is Language.Current.
/// </summary>
public static class SiteRules
{
    /// <summary>
    /// None when Plandata couldn't be had. No zone is probably landzone, but only to check, not a permit:
    /// a gap in the zone map looks the same.
    /// </summary>
    public static IReadOnlyList<SiteObs> ZoneWarnings(SitePart<SitePlanning> planning, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        if (!planning.IsOk || planning.Value is null)
        {
            return Array.Empty<SiteObs>();
        }
        var src = SiteText.Get("Site_SrcPlandata", c);
        return planning.Value.Zone switch
        {
            "Landzone" => new[] { new SiteObs(SiteObsLevel.Permit, SiteText.Get("Site_ObsLandzone", c), src) },
            null => new[] { new SiteObs(SiteObsLevel.Check, SiteText.Get("Site_ObsLandzoneProbable", c), src) },
            "Sommerhusområde" => new[] { new SiteObs(SiteObsLevel.Check, SiteText.Get("Site_ObsSummerhouse", c), src) },
            _ => Array.Empty<SiteObs>(),
        };
    }

    /// <summary>
    /// A lokalplan proposal (planloven § 17), preservation rules (bevarbest), flooding and cultural environments.
    /// </summary>
    public static IReadOnlyList<SiteObs> PlanWarnings(SitePart<SitePlanning> planning, SitePart<SitePlanExtras> extras, DateOnly today,
        CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        var src = SiteText.Get("Site_SrcPlandata", c);
        var w = new List<SiteObs>();
        if (extras is { IsOk: true, Value: { } x })
        {
            foreach (var p in x.Proposals)
            {
                var name = PlanName(p.Number, p.Name);
                w.Add(p.Proposed switch
                {
                    // § 17's ban lasts a year at most from when the proposal was published: an older one still in
                    // Plandata is to check (adopted or dropped?), not a ban.
                    { } d when d.AddYears(ProposalBanYears) < today => new(SiteObsLevel.Check, SiteText.Fill(c, "Site_ObsProposalOld", name, d), src),
                    { } d => new(SiteObsLevel.Permit, SiteText.Fill(c, "Site_ObsProposalDated", name, d), src),
                    null => new(SiteObsLevel.Permit, SiteText.Fill(c, "Site_ObsProposal", name), src),
                });
            }
        }
        else if (!extras.IsOk)
        {
            // Not checked is never "none": the heaviest OBS (§ 17) may be the one missing.
            w.Add(new(SiteObsLevel.Check, SiteText.Fill(c, "Site_ObsExtrasDown", SiteText.Down(extras.Part, c)), src));
        }
        if (planning is { IsOk: true, Value: { } pl })
        {
            // bevarbest is free text, which may even say there are none: quoted as it is, never read as a yes.
            foreach (var l in pl.LocalPlans.Where(l => !string.IsNullOrEmpty(l.Preservation)))
            {
                w.Add(new(SiteObsLevel.Check, SiteText.Fill(c, "Site_ObsPreservation", l.Number, Shorten(l.Preservation!, PreservationChars)), src));
            }
        }
        if (extras is { IsOk: true, Value: { } g })
        {
            foreach (var kind in g.Guidelines.Select(x => x.Kind).Distinct())
            {
                w.Add(new(SiteObsLevel.Check, SiteText.Get(kind == SiteGuidelineKind.Flooding ? "Site_ObsFlooding" : "Site_ObsCulture", c), src));
            }
        }
        return w;
    }

    /// <summary>How long a lokalplan proposal bans building against it at most (planloven § 17, stk. 1).</summary>
    public const int ProposalBanYears = 1;

    /// <summary>How much of a lokalplan's bevarbest the OBS line quotes; all of it is under Planer.</summary>
    public const int PreservationChars = 140;

    /// <summary>Cut at a word, "…" after it when cut.</summary>
    public static string Shorten(string text, int max)
    {
        if (text.Length <= max)
        {
            return text;
        }
        var cut = text.LastIndexOf(' ', max - 1);
        return text[..(cut > max / 2 ? cut : max - 1)].TrimEnd(' ', ',', '.', ';', ':') + "…";
    }

    /// <summary>
    /// "0042 Solcelleanlæg ved …" ($between " "), "128 – Temalokalplan" (" – "): the number once even when the name
    /// starts with it, and no dangling separator when either is missing.
    /// </summary>
    public static string PlanName(string? number, string? name, string between = " ")
    {
        var n = number?.Trim() ?? "";
        var t = name?.Trim() ?? "";
        // A name that starts with its kind and the number ("Lokalplanforslag F127 Boliger") loses the kind, as the line
        // says it already; a name that is only the kind and the number ("Lokalplan 051") stays.
        if (n.Length > 0 && System.Text.RegularExpressions.Regex.Match(t, @"^(?:lokalplanforslag|forslag til lokalplan|lokalplan|kommuneplanramme)\s+(.*)$",
                System.Text.RegularExpressions.RegexOptions.IgnoreCase) is { Success: true } kind
            && kind.Groups[1].Value.StartsWith(n, StringComparison.OrdinalIgnoreCase) && kind.Groups[1].Value.Length > n.Length)
        {
            t = kind.Groups[1].Value;
        }
        if (n.Length == 0 || t.StartsWith(n, StringComparison.OrdinalIgnoreCase))
        {
            return t.Length > 0 ? t : n;
        }
        return t.Length == 0 ? n : n + between + t;
    }

    /// <summary>
    /// Afløb that isn't public may mean a new discharge permit and distances to wells. Secondary buildings are left out:
    /// a carport's "Ingen udledning" says nothing about the house's sewer.
    /// </summary>
    public static IReadOnlyList<SiteObs> DrainageWarnings(IEnumerable<SiteBuilding> buildings, SiteCodeText codes, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        var kinds = buildings.Where(b => !IsSecondary(b)).Select(b => b.Drainage).OfType<int>().Where(d => !BbrCodes.PublicDrainage.Contains(d)).Distinct()
            .Select(d => SiteText.LowerFirst(SiteText.Code(codes, BbrCodes.Drainage, d, c), c)).ToList();
        return kinds.Count == 0 ? Array.Empty<SiteObs>()
            : [new SiteObs(SiteObsLevel.Check, SiteText.Fill(c, "Site_ObsDrainage", string.Join("; ", kinds)), SiteText.Get("Site_SrcBbr", c))];
    }

    /// <summary>byg500, as BBR writes them.</summary>
    public static IReadOnlyList<SiteObs> NoteWarnings(IEnumerable<SiteBuilding> buildings, SiteCodeText codes, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        var src = SiteText.Get("Site_SrcBbr", c);
        return buildings.Where(b => !string.IsNullOrWhiteSpace(b.Notes))
            .Select(b => new SiteObs(SiteObsLevel.Know, SiteText.Fill(c, "Site_ObsNotes", BuildingName(b, codes, c), b.Notes!.Trim()), src))
            .ToList();
    }

    /// <summary>
    /// No zone is said as probably landzone: Plandata's zone map has only byzone and sommerhusområde, the rest is
    /// landzone (planloven § 34), but a gap in the map looks the same.
    /// </summary>
    public static string ZoneText(SitePlanning planning, CultureInfo? language = null) =>
        planning.Zone ?? SiteText.Get("Site_ZoneNone", language ?? Language.Current);

    /// <summary>
    /// Parts that leave the data incomplete without it missing outright. Without the own
    /// parcel, the buildings are only those on the house number.
    /// </summary>
    public static IReadOnlyList<SiteObs> PartNotes(SiteFacts facts, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        var (bbr, dar, mat) = (SiteText.Get("Site_SrcBbr", c), SiteText.Get("Site_SrcDar", c), SiteText.Get("Site_SrcMat", c));
        var notes = new List<SiteObs>();
        if (!facts.Cases.IsOk)
        {
            notes.Add(new(SiteObsLevel.Check, SiteText.Fill(c, "Site_NoteCases", SiteText.Down(facts.Cases.Part, c)), bbr));
        }
        if (!facts.LotParcels.IsOk && facts.Lot.IsOk)
        {
            notes.Add(new(SiteObsLevel.Check, SiteText.Fill(c, "Site_NoteLotParcels", SiteText.Down(facts.LotParcels.Part, c)), bbr));
        }
        if (!facts.Parcels.IsOk && facts.Buildings.IsOk)
        {
            notes.Add(new(SiteObsLevel.Check, SiteText.Fill(c, "Site_NoteParcels", SiteText.Down(facts.Parcels.Part, c)), dar));
        }
        if (!facts.Ejerlav.IsOk)
        {
            notes.Add(new(SiteObsLevel.Know, SiteText.Fill(c, "Site_NoteEjerlav", SiteText.Down(facts.Ejerlav.Part, c)), mat));
        }
        return notes;
    }

    internal static string ProtectionName(SiteProtectionKind kind, CultureInfo c) => SiteText.Get(kind switch
    {
        SiteProtectionKind.BeachProtection => "Site_BeachProtection",
        SiteProtectionKind.DuneProtection => "Site_DuneProtection",
        _ => "Site_ProtectedForest",
    }, c);

    /// <summary>
    /// A protection on the whole lot needs a permit, on a part of it is to check.
    /// </summary>
    public static IReadOnlyList<SiteObs> LotWarnings(SiteLot? lot, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        var src = SiteText.Get("Site_SrcMat", c);
        var w = new List<SiteObs>();
        if (lot == null)
        {
            return w;
        }
        foreach (var p in lot.Protections)
        {
            var name = ProtectionName(p.Kind, c);
            w.Add(p.Extent == SiteExtent.Whole
                ? new(SiteObsLevel.Permit, SiteText.Fill(c, "Site_ProtectionWhole", name), src)
                : new(SiteObsLevel.Check, SiteText.Fill(c, "Site_ProtectionPart", name, SiteText.M2(p.AreaM2, c), SiteText.M2(lot.AreaM2, c)), src));
        }
        foreach (var p in lot.Parcels.Where(p => p.Provisional))
        {
            w.Add(new(SiteObsLevel.Check, SiteText.Fill(c, "Site_ObsProvisional", p.Number ?? SiteText.Get("Site_Unknown", c)), src));
        }
        // Without a 7000 number's, as the building right's lot area is (BuildingRight.Counted).
        var road = lot.Parcels.Count > 1 ? lot.Parcels.Where(p => !p.PublicRoad).Sum(p => p.RoadAreaM2 ?? 0) : lot.RoadAreaM2;
        // A road lot has no lot area for the road to count in: the building right says it can't be reckoned.
        if (BuildingRight.IsRoadOnly(lot))
        {
            w.Add(new(SiteObsLevel.Know, SiteText.Get(lot.Parcels.Count > 1 ? "Site_RoadAreaWholeSeveral" : "Site_RoadAreaWhole", c), src));
        }
        else if (road > 0)
        {
            w.Add(new(SiteObsLevel.Know, SiteText.Fill(c, "Site_RoadArea", SiteText.M2(road, c)), src));
        }
        if (lot.Parcels.Count > 1)
        {
            w.Add(new(SiteObsLevel.Know, SiteText.Fill(c, "Site_SeveralParcels", lot.Parcels.Count), src));
            // Left out of the building right's lot area (BuildingRight.Counted).
            foreach (var p in lot.Parcels.Where(p => p.PublicRoad))
            {
                w.Add(new(SiteObsLevel.Check, SiteText.Fill(c, "Site_ObsPublicRoad", p.Number!), src));
            }
        }
        return w;
    }

    /// <summary>The checks that couldn't be made are named, as unknown is never "no".</summary>
    public static IReadOnlyList<SiteObs> OwnershipWarnings(SiteOwnership ownership, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        var (bbr, mat) = (SiteText.Get("Site_SrcBbr", c), SiteText.Get("Site_SrcMat", c));
        var w = new List<SiteObs>();
        if (ownership.Condominium is { IsOk: true, Value: true })
        {
            w.Add(new(SiteObsLevel.Check, SiteText.Get("Site_Condominium", c), bbr));
        }
        if (ownership.ForeignGround is { IsOk: true, Value: true })
        {
            w.Add(new(SiteObsLevel.Check, SiteText.Get("Site_ForeignGround", c), bbr));
        }
        if (ownership.Agricultural.IsOk && !string.IsNullOrEmpty(ownership.Agricultural.Value))
        {
            w.Add(new(SiteObsLevel.Check, SiteText.Fill(c, "Site_Agricultural", ownership.Agricultural.Value), mat));
        }
        var unknown = new List<string>();
        if (!ownership.Condominium.IsOk)
        {
            unknown.Add(SiteText.Get("Site_CheckCondominium", c));
        }
        if (!ownership.ForeignGround.IsOk)
        {
            unknown.Add(SiteText.Get("Site_CheckForeignGround", c));
        }
        if (!ownership.Agricultural.IsOk)
        {
            unknown.Add(SiteText.Get("Site_CheckAgricultural", c));
        }
        if (unknown.Count > 0)
        {
            w.Add(new(SiteObsLevel.Check, SiteText.Fill(c, "Site_Unchecked", string.Join(", ", unknown)), SiteText.Get("Site_SrcBbrMat", c)));
        }
        return w;
    }

    /// <summary>
    /// byg070 codes needing Slots- og Kulturstyrelsen's permit: fredet (1, 2, 6, 7) or medieval parts with tinglyste
    /// fredningsbestemmelser (4). The rest is to check.
    /// </summary>
    public static IReadOnlyList<int> ListedPermit { get; } = [1, 2, 4, 6, 7];

    /// <summary>
    /// Without the building's name. Without an asbestos code, fibercement (3) on roof or
    /// walls is warned of, as it may contain asbestos.
    /// </summary>
    public static IReadOnlyList<SiteObs> BuildingWarnings(SiteBuilding b, SiteCodeText codes, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        var src = SiteText.Get("Site_SrcBbr", c);
        var w = new List<SiteObs>();
        if (b.Listed is { } listed)
        {
            w.Add(new(ListedPermit.Contains(listed) ? SiteObsLevel.Permit : SiteObsLevel.Check, SiteText.Code(codes, BbrCodes.Listed, listed, c) + ".", src));
        }
        else if (b.ConservationRef)
        {
            w.Add(new(SiteObsLevel.Check, SiteText.Get("Site_ConservationRef", c), src));
        }
        if (b.Asbestos is { } asbestos && asbestos != 5)
        {
            w.Add(new(SiteObsLevel.Check, SiteText.Code(codes, BbrCodes.Asbestos, asbestos, c) + " (BBR).", src));
        }
        else if (b.Asbestos == null && (b.RoofMaterial == 3 || b.WallMaterial == 3))
        {
            w.Add(new(SiteObsLevel.Check, SiteText.Get((b.RoofMaterial == 3, b.WallMaterial == 3) switch
            {
                (true, true) => "Site_FiberBoth",
                (true, false) => "Site_FiberRoof",
                _ => "Site_FiberWall",
            }, c), src));
        }
        return w;
    }

    /// <summary>
    /// The same warning on several buildings is said once, with their numbers ("… (bygning 1, 2, 3, 9)").
    /// </summary>
    public static IReadOnlyList<SiteObs> BuildingsWarnings(IEnumerable<SiteBuilding> buildings, SiteCodeText codes, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        return buildings.SelectMany(b => BuildingWarnings(b, codes, c).Select(w => (Building: b, Obs: w)))
            .GroupBy(x => x.Obs)
            .Select(g => g.Count() == 1
                ? g.Key with { Text = $"{BuildingName(g.First().Building, codes, c)}: {g.Key.Text}" }
                : g.Key with
                {
                    Text = SiteText.Fill(c, "Site_ObsOnBuildings", SiteText.Capital(g.Key.Text.TrimEnd('.'), c),
                        string.Join(", ", g.Select(x => x.Building.Number?.ToString(c) ?? SiteText.LowerFirst(Use(x.Building.UseCode, codes, c), c)))),
                })
            .ToList();
    }

    /// <summary>m²: byg042–044 of the non-secondary buildings, inside the house's floor area in BBR.</summary>
    public static double IntegratedM2(IEnumerable<SiteBuilding> buildings) =>
        buildings.Where(b => !IsSecondary(b)).Sum(b => (b.IntegratedGarageM2 ?? 0) + (b.IntegratedCarportM2 ?? 0) + (b.IntegratedShedM2 ?? 0));

    /// <summary>A secondary building (use 9xx: garage, carport, udhus, drivhus …).</summary>
    public static bool IsSecondary(SiteBuilding b) => b.UseCode is >= 900 and <= 999;

    /// <summary>The main building: by floor area, by built area when none has one.</summary>
    public static SiteBuilding? Largest(IEnumerable<SiteBuilding> buildings) =>
        buildings.OrderByDescending(b => b.FloorAreaM2 ?? -1).ThenByDescending(b => b.BuiltAreaM2 ?? -1).FirstOrDefault();

    /// <summary>Its use, its BBR number, and "– under opførelse" for status 3.</summary>
    public static string BuildingName(SiteBuilding b, SiteCodeText codes, CultureInfo? language = null) =>
        Building(b, codes, language ?? Language.Current, (c, use, n) => SiteText.Fill(c, "Site_BuildingName", use, n));

    /// <summary>The number first, "Bygning 1: Fritliggende enfamiliehus".</summary>
    public static string BuildingHeading(SiteBuilding b, SiteCodeText codes, CultureInfo? language = null) =>
        Building(b, codes, language ?? Language.Current, (c, use, n) => SiteText.Fill(c, "Site_BuildingHeading", n, use));

    // The use, with its number as $numbered puts it, and "– under opførelse" for status 3.
    private static string Building(SiteBuilding b, SiteCodeText codes, CultureInfo c, Func<CultureInfo, string, int, string> numbered)
    {
        var use = Use(b.UseCode, codes, c);
        var name = b.Number is { } n ? numbered(c, use, n) : use;
        return b.Status == 3 ? SiteText.Fill(c, "Site_UnderConstruction", name) : name;
    }

    /// <summary>
    /// For height and storeys: the first lokalplan delområde that gives the figure wins over the kommuneplanramme.
    /// The plot ratio has its own order (PlotRatio).
    /// </summary>
    public static (double? Value, string? Source) ApplicablePlanValue(SitePlanning planning, Func<SiteSubarea, double?> subarea,
        Func<SitePlanFrame, double?> frame, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        foreach (var p in planning.LocalPlans)
        {
            foreach (var s in p.Subareas)
            {
                if (subarea(s) is { } v)
                {
                    return (v, SiteText.Fill(c, "Site_SourceSubarea", p.Number, s.Number));
                }
            }
        }
        foreach (var f in planning.Frames)
        {
            if (frame(f) is { } v)
            {
                return (v, SiteText.Fill(c, "Site_SourceFrame", f.Number));
            }
        }
        return (null, null);
    }

    /// <summary>
    /// The max. plot ratio the lot is held to (planloven § 18, BR18 § 166): the delområde's, then the lokalplan's, and
    /// the ramme's only without any lokalplan. $use: the main building's byg021, for plot ratios by use.
    /// </summary>
    public static PlanPlotRatio PlotRatio(SitePlanning planning, int? use, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        // Newest first, as Plandata's own plan hierarchy takes them; the layer's order among equals.
        var plans = planning.LocalPlans.OrderByDescending(p => p.Adopted ?? DateOnly.MinValue).ToList();
        if (plans.FirstOrDefault(p => p.Complex || p.Subareas.Any(s => s.Complex)) is { } complex)
        {
            return new(BuildingRightGap.Complex, Source: SiteText.Fill(c, "Site_SourceLocalPlan", complex.Number));
        }
        foreach (var p in plans)
        {
            foreach (var s in p.Subareas)
            {
                if (FromRow(s.MaxPlotRatio, s.PlotRatioBasis, s.ByUse, SiteText.Fill(c, "Site_SourceSubarea", p.Number, s.Number), use, c) is { } found)
                {
                    return found;
                }
            }
        }
        foreach (var p in plans)
        {
            if (FromRow(p.MaxPlotRatio, p.PlotRatioBasis, p.ByUse, SiteText.Fill(c, "Site_SourceLocalPlan", p.Number), use, c) is { } found)
            {
                return found;
            }
        }
        if (plans.Count > 0)
        {
            var named = SiteText.Fill(c, "Site_SourceLocalPlan", string.Join("/", plans.Select(p => p.Number).Where(n => !string.IsNullOrEmpty(n))));
            return new(plans.Any(p => p.ByUse is null) ? BuildingRightGap.PlansStale : BuildingRightGap.LocalPlanNoMax, Source: named);
        }
        foreach (var f in planning.Frames)
        {
            if (f.MaxPlotRatio is { } v)
            {
                return Found(v, f.PlotRatioBasis, SiteText.Fill(c, "Site_SourceFrame", f.Number), fromFrame: true);
            }
        }
        return new(BuildingRightGap.NoMax);
    }

    // A row's bebygpct before its bygpctN; several bygpctN are told apart by the building's use, else a gap. Null: the
    // row gives no figure, and the next level is asked.
    private static PlanPlotRatio? FromRow(double? ratio, int? basis, IReadOnlyList<SitePlotRatioByUse>? byUse, string source, int? use, CultureInfo c)
    {
        if (ratio is { } v)
        {
            return Found(v, basis, source);
        }
        if (byUse is not { Count: > 0 })
        {
            return null;
        }
        string For(SitePlotRatioByUse u) => u.Use is { } code ? SiteText.Fill(c, "Site_SourceUse", source, Plandata.UseText(code, c)) : source;
        if (Single(byUse) is { } one)
        {
            return Found(one.Ratio, one.Basis, For(one));
        }
        if (use is { } bbr && PickByUse(byUse, bbr) is { } picked)
        {
            return Found(picked.Ratio, picked.Basis, For(picked));
        }
        return new(BuildingRightGap.ByUse, Source: source, Detail: ByUseText(byUse, c));
    }

    // "åben-lav boligbebyggelse 30 %, tæt-lav boligbebyggelse 40 %".
    internal static string ByUseText(IEnumerable<SitePlotRatioByUse> byUse, CultureInfo c) =>
        string.Join(", ", byUse.Select(u => (u.Use is { } code ? Plandata.UseText(code, c) : SiteText.Get("Site_PlanUseAll", c))
            + " " + SiteText.Percent(u.Ratio, c)));

    private static PlanPlotRatio Found(double ratio, int? basis, string source, bool fromFrame = false) =>
        new(ratio <= 0 ? BuildingRightGap.MaxZero : basis == BuildingRight.BasisAreaAsWhole ? BuildingRightGap.AreaAsWhole : BuildingRightGap.None,
            ratio, basis, source, fromFrame);

    // The one set when they all give the same figure of the same; null when they differ.
    private static SitePlotRatioByUse? Single(IEnumerable<SitePlotRatioByUse> sets)
    {
        var list = sets.ToList();
        return list.Count > 0 && list.Select(u => (u.Ratio, u.Basis)).Distinct().Count() == 1 ? list[0] : null;
    }

    // The specific use first (a detached house is åben-lav), then boligområde for any dwelling, then a set without a
    // use, which Plandata applies to every use.
    private static SitePlotRatioByUse? PickByUse(IReadOnlyList<SitePlotRatioByUse> sets, int bbr)
    {
        var specific = PlanUse(bbr);
        IEnumerable<SitePlotRatioByUse>[] tries =
        [
            sets.Where(u => specific is { } s && u.Use == s),
            sets.Where(u => bbr is >= 110 and < 200 && u.Use == PlanUseDwelling),
            sets.Where(u => u.Use is null),
        ];
        foreach (var t in tries)
        {
            if (t.Any())
            {
                return Single(t);
            }
        }
        return null;
    }

    private const int PlanUseDwelling = 1100;

    /// <summary>
    /// BBR's byg021 as Plandata's specifik anvendelse, where the two lists say the same; null where they don't (an office
    /// is no one code). 1110 åben-lav, 1120 tæt-lav, 1130 etagebolig, 6110 sommerhus.
    /// </summary>
    public static int? PlanUse(int bbr) => bbr switch
    {
        120 => 1110,
        121 or 122 or 130 or 131 or 132 => 1120,
        140 => 1130,
        510 => 6110,
        _ => null,
    };

    /// <summary>
    /// Without any lokalplan: "Ingen lokalplan i Plandata på adressen", what the data has, not a claim of law, as only
    /// the point is asked.
    /// </summary>
    public static string LocalPlansLine(IReadOnlyList<SiteLocalPlan> plans, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        if (plans.Count == 0)
        {
            return SiteText.Get("Site_NoLocalPlan", c);
        }
        return string.Join("\n", plans.Select(p =>
        {
            var subareas = p.Subareas.Select(s => s.Number).Where(n => !string.IsNullOrEmpty(n)).ToList();
            return PlanName(p.Number, p.Name, " – ")
                + (subareas.Count > 0 ? SiteText.Fill(c, "Site_LocalPlanSubareas", string.Join("/", subareas)) : "")
                + (p.Adopted is { } d ? SiteText.Fill(c, "Site_LocalPlanAdopted", d) : "");
        }));
    }

    /// <summary>
    /// A changed building gives both today's floor area and the case's, as BBR doesn't say whether
    /// the case's is the new total or the addition; a negative one as BBR has it, marked.
    /// </summary>
    public static IReadOnlyList<string> CaseLines(IEnumerable<SiteCase> cases, IReadOnlyList<SiteBuilding> buildings, SiteCodeText codes,
        CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        var unknownArea = SiteText.Get("Site_UnknownArea", c);
        string M2(double? v) => v switch
        {
            null => unknownArea,
            < 0 => SiteText.Fill(c, "Site_AreaNegative", SiteText.M2(v, c)),
            _ => SiteText.M2(v, c),
        };
        var lines = new List<string>();
        // BBR gives a case once per building: one line per number, unless the kind or the state differs (a demolition
        // and an extension under one number stay two lines, each with its own word). No number: each on its own.
        var merged = cases.GroupBy(k => (Number: string.IsNullOrEmpty(k.Number) ? Guid.NewGuid().ToString() : k.Number, k.Code, k.Started, k.Permit))
            .Select(g => g.First() with { Changes = [.. g.SelectMany(k => k.Changes).Distinct()] });
        foreach (var k in merged)
        {
            var what = k.Changes.Select(ch =>
            {
                var old = ch.ExistingId == null ? null : buildings.FirstOrDefault(b => b.Id == ch.ExistingId);
                var number = old?.Number ?? ch.New?.Number;
                var who = number is { } n ? SiteText.Fill(c, "Site_CaseBuilding", n) : SiteText.Get("Site_CaseSomeBuilding", c);
                if (k.Code == 6 && ch.ExistingId != null)
                {
                    return SiteText.Fill(c, "Site_CaseDemolished", who);
                }
                if (ch.ExistingId != null)
                {
                    return old?.FloorAreaM2 is null && ch.New?.FloorAreaM2 is null
                        ? SiteText.Fill(c, "Site_CaseChangedNoArea", who)
                        : SiteText.Fill(c, "Site_CaseChanged", who, M2(old?.FloorAreaM2), M2(ch.New?.FloorAreaM2));
                }
                var name = ch.New is { } nb ? BuildingName(nb with { Status = null }, codes, c) : SiteText.Get("Site_UnknownUse", c);
                return SiteText.Fill(c, "Site_CaseNew", SiteText.LowerFirst(name, c), M2(ch.New?.FloorAreaM2));
            });
            var state = k.Started is { } started ? SiteText.Fill(c, "Site_CaseStarted", started)
                : k.Permit is { } permit ? SiteText.Fill(c, "Site_CasePermit", permit)
                : SiteText.Get("Site_CaseNoPermit", c);
            lines.Add(SiteText.Fill(c, "Site_CaseLine", string.IsNullOrEmpty(k.Number) ? SiteText.Get("Site_CaseNoNumber", c) : k.Number, string.Join("; ", what), state));
        }
        return lines;
    }

    /// <summary>$fallM is the ground's fall at the house, m.</summary>
    public static string TerrainWord(double fallM, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        return SiteText.Get(fallM < 0.3 ? "Site_TerrainFlat" : fallM < 1.0 ? "Site_TerrainGentle" : "Site_TerrainSloping", c);
    }

    private static string Use(int? code, SiteCodeText codes, CultureInfo c) =>
        code is { } u ? codes(BbrCodes.Use, u, c) ?? SiteText.Fill(c, "Site_UseCode", u) : SiteText.Get("Site_UnknownUse", c);
}
