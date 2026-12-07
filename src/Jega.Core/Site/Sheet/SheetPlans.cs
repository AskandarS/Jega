using System.Globalization;
using static Jega.Core.SiteText;

namespace Jega.Core;

// The sheet's Planer (frames, local plans, proposals, guidelines) and the overview's plan lines.
internal static class SheetPlans
{
    // The two parts each on its own: the one that couldn't be had says why, the other is shown as it is.
    internal static SiteSection Plans(SiteFacts facts, CultureInfo c)
    {
        var lines = new List<SiteLine>();
        if (facts.Planning is { IsOk: true, Value: { } p })
        {
            lines.AddRange(PlanLines(p, c));
        }
        else
        {
            lines.Add(new("", Fill(c, "Site_PlansDown", Down(facts.Planning.Part, c)), SiteLineKind.Down));
        }
        lines.AddRange(ExtraLines(facts.PlanExtras, c));
        return new SiteSection(Get("Site_SectionPlans", c), lines, Get("Site_HintPlans", c));
    }

    private static IEnumerable<SiteLine> PlanLines(SitePlanning p, CultureInfo c)
    {
        var notGiven = Get("Site_NotInPlandata", c);
        string Value(double? v, string unitKey) => v is { } x ? Fill(c, unitKey, Number(x, c)) : notGiven;
        // bebygpct, else the plot ratios by use.
        string Ratio(double? ratio, IReadOnlyList<SitePlotRatioByUse>? byUse) =>
            ratio is null && byUse is { Count: > 0 } ? SiteRules.ByUseText(byUse, c) : Value(ratio, "Site_Percent");

        var lines = new List<SiteLine>();
        if (p.Frames.Count == 0)
        {
            lines.Add(new("", Get("Site_NoFrame", c)));
        }
        foreach (var f in p.Frames)
        {
            lines.Add(new("", Fill(c, "Site_FrameLine", SiteRules.PlanName(f.Number, f.Name)), SiteLineKind.Heading));
            lines.Add(new(Get("Site_LabelUse", c), f.Use ?? Get("Site_Unknown", c)));
            lines.Add(new(Get("Site_LabelMaxRatio", c), Value(f.MaxPlotRatio, "Site_Percent")));
            lines.Add(new(Get("Site_LabelMaxStoreys", c), f.MaxStoreys is { } st ? Number(st, c) : notGiven));
            lines.Add(new(Get("Site_LabelMaxHeight", c), Value(f.MaxHeightM, "Site_Metres")));
            if (f.NoteExtent is { Length: > 0 } extent)
            {
                lines.Add(new(Get("Site_LabelNoteExtent", c), extent));
            }
            if (f.NoteUse is { Length: > 0 } use)
            {
                lines.Add(new(Get("Site_LabelNoteUse", c), use));
            }
            lines.Add(SiteSheetBuilder.Document(Get("Site_LabelDocument", c), f.Document ?? Get("Site_NoLink", c), Fill(c, "Site_LinkFrame", f.Number), f.Document));
        }

        if (p.LocalPlans.Count == 0)
        {
            lines.Add(new("", Get("Site_NoLocalPlan", c), SiteLineKind.Heading));
        }
        foreach (var l in p.LocalPlans)
        {
            // Said to be a lokalplan, as the frame above it says "Kommuneplanramme", unless its own name says so.
            var name = SiteRules.PlanName(l.Number, l.Name, " – ");
            name = System.Text.RegularExpressions.Regex.IsMatch(name, @"\blokalplan\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                ? name : Fill(c, "Site_LocalPlanName", name);
            lines.Add(new("", l.Adopted is { } d ? Fill(c, "Site_LocalPlanHeading", name, d) : Fill(c, "Site_LocalPlanHeadingNoDate", name), SiteLineKind.Heading));
            lines.Add(new(Get("Site_LabelUse", c), l.Use ?? Get("Site_Unknown", c)));
            // Not for a plan stored before its own figure was fetched: "not in Plandata" would say what isn't known.
            if (l.ByUse is not null)
            {
                // The delområde's figure at the address before the plan's own, as SiteRules.PlotRatio (Resumé, the
                // building right): otherwise this line and Resumé could give two figures for one lot.
                List<string> fromSubareas = [.. l.Subareas.Where(s => s.MaxPlotRatio is not null || s.ByUse is { Count: > 0 })
                    .Select(s => Fill(c, "Site_RatioFromSubarea", Ratio(s.MaxPlotRatio, s.ByUse), s.Number ?? "?"))];
                lines.Add(new(Get("Site_LabelMaxRatio", c), fromSubareas.Count > 0 ? string.Join(" · ", fromSubareas) : Ratio(l.MaxPlotRatio, l.ByUse)));
            }
            foreach (var s in l.Subareas)
            {
                lines.Add(new("", Fill(c, "Site_Subarea", s.Number ?? "?", s.Use ?? Get("Site_UnknownUse", c), Ratio(s.MaxPlotRatio, s.ByUse))));
            }
            if (!string.IsNullOrEmpty(l.Preservation))
            {
                lines.Add(new(Get("Site_LabelPreservation", c), l.Preservation));
            }
            lines.Add(SiteSheetBuilder.Document("", Fill(c, "Site_LocalPlanDocument", l.Document ?? Get("Site_NoLink", c)), Fill(c, "Site_LinkLocalPlan", l.Number), l.Document));
        }
        return lines;
    }

    private static IEnumerable<SiteLine> ExtraLines(SitePart<SitePlanExtras> extras, CultureInfo c)
    {
        var lines = new List<SiteLine>();
        if (extras is not { IsOk: true, Value: { } x })
        {
            lines.Add(new(Get("Site_LabelExtras", c), Down(extras.Part, c), SiteLineKind.Down));
        }
        else
        {
            foreach (var f in x.Proposals)
            {
                lines.Add(new("", f.Proposed is { } d
                    ? Fill(c, "Site_ProposalHeading", SiteRules.PlanName(f.Number, f.Name), d)
                    : Fill(c, "Site_ProposalHeadingNoDate", SiteRules.PlanName(f.Number, f.Name)), SiteLineKind.Heading));
                lines.Add(SiteSheetBuilder.Document("", Fill(c, "Site_ProposalDocument", f.Document ?? Get("Site_NoLink", c)), Fill(c, "Site_LinkProposal", f.Number), f.Document));
            }
            if (x.Guidelines.Count > 0)
            {
                lines.Add(new("", Get("Site_GuidelinesHeading", c), SiteLineKind.Heading));
                foreach (var g in x.Guidelines)
                {
                    var kind = Get(g.Kind == SiteGuidelineKind.Flooding ? "Site_GuidelineFlooding" : "Site_GuidelineCulture", c);
                    lines.Add(new("", string.IsNullOrEmpty(g.Name) ? kind : $"{kind}: {g.Name}"));
                }
            }
        }
        return lines;
    }

    internal static string PlanLine(SitePlanning p, SitePart<SitePlanExtras> extras, CultureInfo c)
    {
        var lines = new List<string>();
        if (p.LocalPlans.Count > 0 || extras is not { IsOk: true, Value.Proposals.Count: > 0 })
        {
            lines.Add(SiteRules.LocalPlansLine(p.LocalPlans, c));
        }
        if (extras is { IsOk: true, Value: { } x })
        {
            lines.AddRange(x.Proposals.Select(f => Fill(c, "Site_ProposalLine", SiteRules.PlanName(f.Number, f.Name))));
        }
        return string.Join("\n", lines);
    }

    // "1.B.39 Skagen Midtby": the label says it is a kommuneplanramme.
    internal static string FrameLine(SitePlanning p, CultureInfo c) =>
        p.Frames.Count == 0 ? Get("Site_NoFrame", c)
            : string.Join("\n", p.Frames.Select(f => SiteRules.PlanName(f.Number, f.Name)));

    // "bebyggelsesprocent 30 % · højde 8,5 m · 2 etager (kommuneplanramme 1.B.39)": each figure says what it is; the
    // source once when it is the same for all, else after each. The plot ratio in the building right's order, so the
    // two lines never give two figures; none where that order gives none (a lokalplan without one, several by use).
    internal static string MaxLine(SitePlanning p, int? use, CultureInfo c)
    {
        var ratio = SiteRules.PlotRatio(p, use, c);
        var (height, heightSource) = SiteRules.ApplicablePlanValue(p, s => s.MaxHeightM, f => f.MaxHeightM, c);
        var (storeys, storeysSource) = SiteRules.ApplicablePlanValue(p, s => s.MaxStoreys, f => f.MaxStoreys, c);
        var parts = new List<(string Text, string Source)>();
        if (ratio.Gap is BuildingRightGap.None or BuildingRightGap.MaxZero or BuildingRightGap.AreaAsWhole)
        {
            parts.Add((Fill(c, "Site_MaxRatio", Percent(ratio.Max, c)), ratio.Source!));
        }
        if (height is { } h)
        {
            parts.Add((Fill(c, "Site_MaxHeight", Fill(c, "Site_Metres", Number(h, c))), heightSource!));
        }
        if (storeys is { } s)
        {
            parts.Add((SheetBuildings.Storeys(s, c), storeysSource!));
        }
        if (parts.Count == 0)
        {
            return Get("Site_NotInPlandata", c);
        }
        return parts.Select(x => x.Source).Distinct().Count() == 1
            ? $"{string.Join(" · ", parts.Select(x => x.Text))} ({parts[0].Source})"
            : string.Join(" · ", parts.Select(x => $"{x.Text} ({x.Source})"));
    }
}
