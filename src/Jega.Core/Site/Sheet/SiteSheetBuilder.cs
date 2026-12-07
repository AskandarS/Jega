using System.Globalization;
using static Jega.Core.SiteText;

namespace Jega.Core;

/// <summary>
/// Null for a code the list doesn't have: the sheet then says "kode N". BbrCodes.Text in Jega; tests give their own.
/// </summary>
public delegate string? SiteCodeText(string list, int code, CultureInfo language);

/// <summary>
/// SiteFacts as the window shows it. A source that couldn't be had is SiteLineKind.Down, "kunne ikke hentes
/// (why)"; what the data lacks says "ikke angivet", "ukendt" or "ikke registreret".
/// </summary>
public static class SiteSheetBuilder
{
    private const string MapUrl = "https://www.google.com/maps/search/?api=1&query=";
    private const string TinglysningUrl = "https://www.tinglysning.dk/";

    /// <summary>More than this, and the overview says how many and names the largest; the list is under Bygninger.</summary>
    public const int OverviewBuildings = 2;

    /// <summary>$language null is Language.Current.</summary>
    public static SiteSheet Build(SiteFacts facts, SiteCodeText codes, CultureInfo? language = null)
    {
        var c = language ?? Language.Current;
        var sections = new List<SiteSection> { SheetPlans.Plans(facts, c), Property(facts, codes, c), SheetBuildings.Buildings(facts, codes, c) };
        foreach (var section in new[] { Cases(facts, codes, c), RoofsAndTerrain(facts, codes, c), Archive(facts, c) })
        {
            if (section != null)
            {
                sections.Add(section);
            }
        }
        return new SiteSheet(SheetOverview.Overview(facts, codes, c), sections, Get("Site_Credit", c));
    }

    private static SiteSection Property(SiteFacts facts, SiteCodeText codes, CultureInfo c)
    {
        var lines = new List<SiteLine>();
        var cadastre = Get("Site_LabelCadastre", c);
        if (LotDown(facts) is { } lotDown)
        {
            lines.Add(new(cadastre, Fill(c, "Site_BbrDown", SiteText.Down(lotDown, c)), SiteLineKind.Down));
        }
        else if (Lot(facts) is { } lot)
        {
            var ejerlav = Ejerlav(facts);
            var text = ejerlav == null
                ? Fill(c, "Site_CadastreNoEjerlav", Numbers(lot, c), SiteText.M2(lot.AreaM2, c))
                : Fill(c, "Site_Cadastre", Numbers(lot, c), ejerlav, SiteText.M2(lot.AreaM2, c));
            if (lot.RoadAreaM2 > 0)
            {
                text += Fill(c, "Site_OfWhichRoad", SiteText.M2(lot.RoadAreaM2, c));
            }
            lines.Add(new(cadastre, text));
        }
        else
        {
            lines.Add(new("", Get("Site_NoLot", c)));
        }

        var bfeLabel = Get("Site_LabelBfe", c);
        if (!facts.Ownership.Bfe.IsOk)
        {
            lines.Add(new(bfeLabel, SiteText.Down(facts.Ownership.Bfe.Part, c), SiteLineKind.Down));
        }
        else if (Bfe(facts) is { Count: > 0 } bfe)
        {
            lines.Add(new(bfeLabel, Fill(c, "Site_BfeDetail", string.Join(", ", bfe)), SiteLineKind.Normal,
                new[] { new SiteLink(Get("Site_LinkTinglysning", c), TinglysningUrl) }));
        }
        lines.Add(facts.Ownership.Owners.IsOk
            ? new(Get("Site_LabelOwner", c), SheetOverview.OwnerLine(facts, codes, c))
            : new(Get("Site_LabelOwner", c), SiteText.Down(facts.Ownership.Owners.Part, c), SiteLineKind.Down));

        lines.Add(new(Get("Site_LabelMunicipality", c), SheetOverview.Municipality(facts, c)));
        lines.Add(facts.Planning.IsOk
            ? new(Get("Site_LabelZone", c), SiteRules.ZoneText(facts.Planning.Value, c))
            : new(Get("Site_LabelZone", c), SiteText.Down(facts.Planning.Part, c), SiteLineKind.Down));

        var obs = new List<SiteObs>();
        obs.AddRange(SiteRules.PartNotes(facts, c));
        obs.AddRange(SiteRules.LotWarnings(Lot(facts), c));
        obs.AddRange(SiteRules.OwnershipWarnings(facts.Ownership, c));
        var obsLabel = Get("Site_LabelObs", c);
        lines.AddRange(obs.Select(w => new SiteLine(obsLabel, w.Text, SiteLineKind.Warning)));
        lines.Add(new("", Get("Site_NoteProperty", c), SiteLineKind.Note));
        return new SiteSection(Get("Site_SectionProperty", c), lines, Get("Site_HintProperty", c));
    }

    // A part down is said in the OBS, not here.
    private static SiteSection? Cases(SiteFacts facts, SiteCodeText codes, CultureInfo c)
    {
        if (!facts.Cases.IsOk || facts.Cases.Value.Count == 0)
        {
            return null;
        }
        return new SiteSection(Get("Site_SectionCases", c),
            SiteRules.CaseLines(facts.Cases.Value, Buildings(facts), codes, c).Select(l => new SiteLine("", l)).ToList(),
            facts.Cases.Value.Count.ToString(c));
    }

    // The roofs' ridge (OK tag) only, as the eaves read too low. Data the project hasn't is a note, not "couldn't be reached".
    private static SiteSection? RoofsAndTerrain(SiteFacts facts, SiteCodeText codes, CultureInfo c)
    {
        var lines = new List<SiteLine>();
        if (!facts.Roofs.IsOk)
        {
            lines.Add(Missing(facts.Roofs.Part, "Site_RoofsMissing", c));
        }
        else if (facts.Roofs.Value.Count > 0)
        {
            var buildings = Buildings(facts);
            lines.AddRange(facts.Roofs.Value.OrderByDescending(r => r.AreaM2).Select((r, k) =>
            {
                var b = r.BbrId == null ? null : buildings.FirstOrDefault(x => x.Id == r.BbrId);
                var label = b != null ? SiteText.Capital(SiteRules.BuildingName(b, codes, c), c) : Fill(c, "Site_RoofUnnamed", k + 1);
                return new SiteLine("", r.GroundM is { } ground
                    ? Fill(c, "Site_RoofLine", label, r.AreaM2, Cm(r.RidgeM), Cm(r.RidgeM - ground))
                    : Fill(c, "Site_RoofLineNoGround", label, r.AreaM2, Cm(r.RidgeM)));
            }));
            lines.Add(new("", Get("Site_RoofCaveat", c), SiteLineKind.Note));
        }

        if (!facts.Terrain.IsOk)
        {
            lines.Add(Missing(facts.Terrain.Part, "Site_TerrainMissing", c));
        }
        else if (facts.Terrain.Value is { } t)
        {
            lines.Add(new(Get("Site_LabelLotTerrain", c), Fill(c, "Site_TerrainLot", Cm(t.LowM), Cm(t.HighM), Cm(t.HighM - t.LowM))));
            if (t is { HouseLowM: { } low, HouseHighM: { } high })
            {
                lines.Add(new(Get("Site_LabelHouseTerrain", c),
                    Fill(c, "Site_TerrainHouse", Cm(low), Cm(high), Cm(high - low), SiteRules.TerrainWord(high - low, c))));
            }
        }
        return lines.Count == 0 ? null : new SiteSection(Get("Site_SectionRoofsTerrain", c), lines, Get("Site_HintRoofsTerrain", c));
    }

    // A part of Jega's own data that isn't there: Skipped without a why is the project lacking it (a terrain of its own,
    // fetched before Jega kept it), said as a note; anything else couldn't be had, said as such.
    private static SiteLine Missing(SitePart part, string missingKey, CultureInfo c) =>
        part is { Status: SitePartStatus.Skipped, Why: null or "" }
            ? new SiteLine("", Get(missingKey, c), SiteLineKind.Note)
            : new SiteLine("", SiteText.Down(part, c), SiteLineKind.Down);

    private static SiteSection? Archive(SiteFacts facts, CultureInfo c)
    {
        if (facts.Archive is not { } a)
        {
            return null;
        }
        var line = a is { Name: { } name, System: { } system, Url: { } url }
            ? new SiteLine("", Fill(c, system == "WebLager" ? "Site_ArchiveWebLager" : "Site_Archive", name, system, url), SiteLineKind.Normal,
                new[] { new SiteLink(Fill(c, "Site_ArchiveLink", name), url) })
            : new SiteLine("", Get("Site_ArchiveUnknown", c), SiteLineKind.Normal, new[] { new SiteLink("WebLager", "https://weblager.dk/") });
        return new SiteSection(Get("Site_SectionArchive", c), new[] { line, new SiteLine("", Get("Site_ArchiveNote", c), SiteLineKind.Note) },
            Get("Site_HintArchive", c));
    }

    internal static IReadOnlyList<SiteLink> Links(SiteFacts facts, CultureInfo c)
    {
        var links = new List<SiteLink>();
        if (facts.Planning is { IsOk: true, Value: { } p })
        {
            links.AddRange(p.LocalPlans.Where(l => !string.IsNullOrEmpty(l.Document)).Select(l => new SiteLink(Fill(c, "Site_LinkLocalPlan", l.Number), l.Document!)));
        }
        if (facts.PlanExtras is { IsOk: true, Value: { } x })
        {
            links.AddRange(x.Proposals.Where(f => !string.IsNullOrEmpty(f.Document)).Select(f => new SiteLink(Fill(c, "Site_LinkProposal", f.Number), f.Document!)));
        }
        if (facts.Planning is { IsOk: true, Value: { } q })
        {
            links.AddRange(q.Frames.Where(f => !string.IsNullOrEmpty(f.Document)).Select(f => new SiteLink(Fill(c, "Site_LinkFrame", f.Number), f.Document!)));
        }
        if (Bfe(facts) is { Count: > 0 } bfe)
        {
            links.Add(new SiteLink(Fill(c, "Site_LinkTinglysningBfe", string.Join(", ", bfe)), TinglysningUrl));
        }
        if (facts.Archive is { Name: { } name, Url: { } url })
        {
            links.Add(new SiteLink(Fill(c, "Site_ArchiveLink", name), url));
        }
        links.Add(new SiteLink(Get("Site_MapLink", c), MapUrl + Uri.EscapeDataString(facts.Address.Text)));
        return links;
    }

    internal static SiteLine Document(string label, string text, string linkLabel, string? url) =>
        new(label, text, SiteLineKind.Normal, string.IsNullOrEmpty(url) ? null : new[] { new SiteLink(linkLabel, url) });

    internal static SitePart? LotDown(SiteFacts facts) =>
        !facts.Parcels.IsOk ? facts.Parcels.Part : !facts.Lot.IsOk ? facts.Lot.Part : null;

    internal static SiteLot? Lot(SiteFacts facts) =>
        facts.Parcels.IsOk && facts.Lot is { IsOk: true, Value: { Parcels.Count: > 0 } lot } ? lot : null;

    // One that couldn't be had is said in the OBS.
    internal static string? Ejerlav(SiteFacts facts) =>
        facts.Ejerlav is { IsOk: true, Value: { Length: > 0 } name } ? name : null;

    internal static IReadOnlyList<string> Bfe(SiteFacts facts) =>
        facts.Ownership.Bfe is { IsOk: true, Value: { } bfe } ? bfe : Array.Empty<string>();

    internal static string Numbers(SiteLot lot, CultureInfo c) =>
        string.Join(", ", lot.Parcels.Select(p => p.Number ?? Get("Site_Unknown", c)));

    internal static IReadOnlyList<SiteBuilding> Buildings(SiteFacts facts) =>
        facts.Buildings is { IsOk: true, Value: { } b } ? b : Array.Empty<SiteBuilding>();

    // To the cm, half away from zero (15,625 → 15,63), not .NET's default banker's rounding.
    private static double Cm(double m) => Math.Round(m, 2, MidpointRounding.AwayFromZero);
}
