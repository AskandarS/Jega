using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace Jega.Core;

// Grunden: what the fact sheet tells about a site, one record per section. Codes stay codes
// here; their text is the window's (BbrCodes, SiteSheet). A value the source doesn't give is null, never guessed.

/// <summary>How one source of the fact sheet went.</summary>
public enum SitePartStatus
{
    /// <summary>The source answered; an empty answer is data too ("none registered"), not a failure.</summary>
    Ok,

    /// <summary>The source was asked and gave nothing usable: no answer, an HTTP error, an answer it couldn't read.</summary>
    Failed,

    /// <summary>Not asked, as a source it needs gave nothing; $Why is that source's.</summary>
    Skipped,
}

/// <summary>
/// $Why is the FetchException's Reason, as the user reads it ("Datafordeleren BBR_Bygning: HTTP 503"); null when none
/// is known, and the window says "kunne ikke hentes" without brackets.
/// </summary>
public sealed record SitePart(SitePartStatus Status, string? Why = null)
{
    public static SitePart Ok { get; } = new(SitePartStatus.Ok);

    public static SitePart Failed(string? why) => new(SitePartStatus.Failed, why);

    /// <summary>$need's why, carried over.</summary>
    public static SitePart Skipped(SitePart need) => new(SitePartStatus.Skipped, need.Why);

    // Not in the model's JSON (FetchedFacts): it follows from Status.
    [JsonIgnore]
    public bool IsOk => Status == SitePartStatus.Ok;
}

/// <summary>
/// Read $Value only after IsOk: then an empty list or "" means the source has none; otherwise it is default.
/// </summary>
public sealed record SitePart<T>(SitePart Part, T? Value)
{
    public static SitePart<T> Ok(T value) => new(SitePart.Ok, value);

    public static SitePart<T> Failed(string? why) => new(SitePart.Failed(why), default);

    public static SitePart<T> Skipped(SitePart need) => new(SitePart.Skipped(need), default);

    [JsonIgnore]
    [MemberNotNullWhen(true, nameof(Value))]
    public bool IsOk => Part.IsOk;
}

/// <summary>
/// Each section with its source's status, the section's Danish name after it. Roofs, Terrain and Archive come from the
/// model, nothing fetched; Archive is null without a municipality code.
/// </summary>
public sealed record SiteFacts(
    SiteAddress Address,
    // Ok with a null Value when no house number lies at the point, though IsOk says Value isn't null: test it.
    SitePart<string> HouseNumber, // husnummer: DAR's id, found from the point, as the project keeps only text and point
    SitePart<SitePlanning> Planning, // planer
    SitePart<SitePlanExtras> PlanExtras,
    SitePart<IReadOnlyList<string>> Parcels, // jordstykke: the address's own, from DAR
    SitePart<IReadOnlyList<string>> LotParcels, // grund: the other parcels of its BBR grund
    SitePart<SiteLot> Lot, // matrikel
    SitePart<string> Ejerlav, // ejerlav: "" = none named
    SitePart<IReadOnlyList<SiteBuilding>> Buildings, // bygninger
    SitePart<IReadOnlyList<SiteCase>> Cases, // byggesager
    SitePart Floors, // etager: whether the floors could be had
    SitePart<SiteUnits> Units, // enheder
    SiteOwnership Ownership,
    SitePart<IReadOnlyList<SiteRoof>> Roofs,
    SitePart<SiteTerrain> Terrain,
    SiteArchive? Archive,
    DateTime FetchedUtc);

/// <summary>
/// DAR's text, its point (ETRS89/UTM32, m) and its municipality code as DAR and Matriklen write it ("0813").
/// </summary>
public sealed record SiteAddress(string Text, double X, double Y, string? MunicipalityCode);

// ── Plandata ────────────────────────────────────────────────────────────────

/// <summary>$Zone as Plandata's zone map writes it ("Byzone", "Sommerhusområde"; it has no "Landzone", so null is
/// probably rural zone).</summary>
public sealed record SitePlanning(string? Zone, IReadOnlyList<SitePlanFrame> Frames, IReadOnlyList<SiteLocalPlan> LocalPlans);

/// <summary>
/// $MaxPlotRatio in %; $PlotRatioBasis is Plandata's bebygpctaf code, not shown in the mails. The notes are often what
/// the figures leave out.
/// </summary>
public sealed record SitePlanFrame(string? Number, string? Name, string? Use, double? MaxPlotRatio, int? PlotRatioBasis,
    double? MaxStoreys, double? MaxHeightM, string? Document, string? NoteUse = null, string? NoteExtent = null);

/// <summary>
/// Its figures are often only in the PDF, so mostly null on the delområder. $Preservation: bevarbest as free text ("Se
/// § 7", even "Der er ingen bestemmelser"). $ByUse null: stored before Jega fetched the plan's own figures.
/// </summary>
public sealed record SiteLocalPlan(string? Number, string? Name, string? Use, DateOnly? Adopted, string? Document,
    IReadOnlyList<SiteSubarea> Subareas, string? Preservation = null, double? MaxPlotRatio = null, int? PlotRatioBasis = null,
    bool Complex = false, IReadOnlyList<SitePlotRatioByUse>? ByUse = null);

/// <summary>
/// A lokalplan's delområde; $MaxPlotRatio in %, $PlotRatioBasis its own bebygpctaf. $Complex: registered as kompleks, so
/// Plandata holds no extent for it. $ByUse: bygpct1-10 with their anvspec and bygpcth.
/// </summary>
public sealed record SiteSubarea(string? Number, string? Use, double? MaxPlotRatio, double? MaxStoreys, double? MaxHeightM,
    int? PlotRatioBasis = null, bool Complex = false, IReadOnlyList<SitePlotRatioByUse>? ByUse = null);

/// <summary>
/// One of a plan's plot ratios by use: $Use is Plandata's specifik anvendelse (anvspecN; null applies to every use),
/// $Ratio bygpctN in %, $Basis bygpcthN (the bebygpctaf code list).
/// </summary>
public sealed record SitePlotRatioByUse(int? Use, double Ratio, int? Basis);

/// <summary>
/// Lokalplan proposals (planloven § 17: building against one may not start before the plan is adopted) and the
/// kommuneplan's guidelines the sheet warns of.
/// </summary>
public sealed record SitePlanExtras(IReadOnlyList<SitePlanProposal> Proposals, IReadOnlyList<SiteGuideline> Guidelines);

public sealed record SitePlanProposal(string? Number, string? Name, DateOnly? Proposed, string? Document);

/// <summary>$Name is Plandata's bem; often none for flooding.</summary>
public sealed record SiteGuideline(SiteGuidelineKind Kind, string? Name);

/// <summary>The kommuneplan's guidelines the sheet asks for.</summary>
public enum SiteGuidelineKind
{
    /// <summary>Område med risiko for oversvømmelse eller erosion (planloven § 11 a, stk. 1, nr. 14).</summary>
    Flooding,

    /// <summary>Værdifuldt kulturmiljø.</summary>
    CulturalEnvironment,
}

// ── Matriklen ───────────────────────────────────────────────────────────────

/// <summary>
/// The parcels' figures added up. $AreaM2 includes the road area (BR18 § 454); null if a parcel has none.
/// </summary>
public sealed record SiteLot(IReadOnlyList<SiteParcel> Parcels, double? AreaM2, double RoadAreaM2, IReadOnlyList<SiteProtection> Protections);

/// <summary>
/// $Id is DAR's and BBR's jordstykke; a $Number from 7000 is a road lot. $Provisional: a subdivision or a transfer of
/// land in hand, so area and boundaries may change.
/// </summary>
public sealed record SiteParcel(string Id, string? Number, double? AreaM2, double? RoadAreaM2, string? EjerlavId,
    string? PropertyId, IReadOnlyList<SiteProtection> Protections, bool Provisional = false)
{
    /// <summary>A 7000 number ("7000a"): a public road, given a litra, not a matrikelnummer.</summary>
    public bool PublicRoad => Number is { Length: >= 4 } n && n.StartsWith("7000", StringComparison.Ordinal) && (n.Length == 4 || char.IsLetter(n[4]));
}

/// <summary>The kind's _omfang ("Hel" / "Delvis") and _areal (m²).</summary>
public sealed record SiteProtection(SiteProtectionKind Kind, SiteExtent Extent, double? AreaM2);

/// <summary>The protections Matriklen registers per parcel.</summary>
public enum SiteProtectionKind
{
    /// <summary>Strandbeskyttelse (strandbeskyttelse_omfang).</summary>
    BeachProtection,

    /// <summary>Klitfredning (klitfredning_omfang).</summary>
    DuneProtection,

    /// <summary>Fredskov (fredskov_omfang).</summary>
    ProtectedForest,
}

/// <summary>How much of the parcel or lot a protection covers: "Hel" or "Delvis".</summary>
public enum SiteExtent
{
    Whole,
    Part,
}

// ── BBR ─────────────────────────────────────────────────────────────────────

/// <summary>
/// A standing building, codes as BBR has them (fields: PropertyRows.BuildingFromNode). The floors' figures are null when
/// BBR_Etage couldn't be had.
/// </summary>
public sealed record SiteBuilding(
    string Id, // GeoDanmark's BBRUUID
    string? ParcelId,
    int? Number,
    int? Status, // 3 under construction, 6 built
    int? UseCode,
    int? YearBuilt, // BBR writes 1000 for unknown
    int? YearExtended,
    double? FloorAreaM2, // without attic and basement
    double? BuiltAreaM2,
    int? Storeys,
    int? DeviatingFloors, // 0 = none
    double? IntegratedGarageM2, // byg042–044 are inside byg038
    double? IntegratedCarportM2,
    double? IntegratedShedM2,
    double? CoveredAreaM2,
    int? WallMaterial, // 3 here or in RoofMaterial: fibercement herunder asbest
    int? RoofMaterial,
    int? Asbestos, // 5 = none
    int? Heating,
    int? HeatingFuel,
    int? Listed,
    bool ConservationRef, // byg071 set: a reference into FBB
    double? AtticM2,
    double? BasementM2,
    double? BasementDeepM2,
    int? WaterSupply = null,
    int? Drainage = null, // 10 = public sewer
    string? Notes = null, // byg500: the municipality's own note lines
    double? NegativeFloorsM2 = null, // BBR_Etage's areas below 0, counted 0; null also in facts stored without it
    double? BasementUnknownM2 = null); // the basement rows' eta020 without eta022; null in facts stored without it

/// <summary>
/// An open building case: sag012 $Code 6 is demolition; $Permit and $Started are the Danish date of BBR's UTC midnight.
/// </summary>
public sealed record SiteCase(string? Number, int? Code, DateOnly? Permit, DateOnly? Started, IReadOnlyList<SiteCaseChange> Changes);

/// <summary>
/// $ExistingId null is a new building. BBR doesn't say whether $New's area is the new total or only the addition, so
/// the window says both figures.
/// </summary>
public sealed record SiteCaseChange(SiteBuilding? New, string? ExistingId);

/// <summary>Dwellings are use 1xx or 510.</summary>
public sealed record SiteUnits(int Count, int Dwellings);

/// <summary>
/// Each check its own source; one that couldn't be checked is unknown, never "no". $Agricultural "" is none; $Bfe is
/// the key to tinglysning.dk; $Owners are owner kinds, a code, never a name.
/// </summary>
public sealed record SiteOwnership(SitePart<string> Agricultural, SitePart<bool> Condominium, SitePart<bool> ForeignGround,
    SitePart<IReadOnlyList<string>> Bfe, SitePart<IReadOnlyList<int>> Owners);

// ── Jega's own data ─────────────────────────────────────────────────────────

/// <summary>
/// From Load from Address's height model: indicative, not a survey; $EaveM reads too low. X, Y UTM32, m; heights m
/// DVR90; $AreaM2 is GeoDanmark's outline.
/// </summary>
public sealed record SiteRoof(double X, double Y, string? BbrId, double AreaM2, double RidgeM, double? EaveM, double? GroundM);

/// <summary>
/// The terrain over the lot without its buildings, m DVR90, from the terrain the project keeps: lowest and highest;
/// and along the largest building's outline (null without one): lowest and highest.
/// </summary>
public sealed record SiteTerrain(double LowM, double HighM, double? HouseLowM, double? HouseHighM);

/// <summary>
/// Only linked, nothing fetched. $Name, $System and $Url are null for a municipality not in BUILDING_ARCHIVES.
/// </summary>
public sealed record SiteArchive(string MunicipalityCode, string? Name, string? System, string? Url);

// ── What the window shows ───────────────────────────────────────────────────

/// <summary>
/// In the project's language, made by the texts and rules; the window only lays it out. $Credit is what the data's
/// terms ask for.
/// </summary>
public sealed record SiteSheet(SiteOverview Overview, IReadOnlyList<SiteSection> Sections, string Credit);

/// <summary>
/// What one sees first: $Facts the same few lines for every site ("Resumé"); $Obs every OBS line of the sheet,
/// the weightiest first.
/// </summary>
public sealed record SiteOverview(string Title, IReadOnlyList<SiteLine> Facts, IReadOnlyList<SiteObs> Obs, IReadOnlyList<SiteLink> Links);

/// <summary>$Source is the register ("Plandata", "BBR", "Matriklen").</summary>
public sealed record SiteObs(SiteObsLevel Level, string Text, string Source);

/// <summary>How much an OBS line weighs, for its group in the overview.</summary>
public enum SiteObsLevel
{
    /// <summary>Building needs a permit or a dispensation as a rule (landzone, a lokalplan proposal, fredning, protection on the whole lot).</summary>
    Permit,

    /// <summary>To be looked into before the sketch (preservation, flooding, no public sewer, a provisional parcel, asbestos …).</summary>
    Check,

    /// <summary>Good to know (road area, several parcels, BBR's notes).</summary>
    Know,
}

/// <summary>$Hint is for its folded header ("3", "matrikel, BFE").</summary>
public sealed record SiteSection(string Title, IReadOnlyList<SiteLine> Lines, string Hint = "");

/// <summary>
/// $Label "" lets the text run the whole width; $Text may hold line breaks. $Note is a caveat after the text, shown as
/// a note (grey italic) and copied in brackets; alone when $Text is "".
/// </summary>
public sealed record SiteLine(string Label, string Text, SiteLineKind Kind = SiteLineKind.Normal, IReadOnlyList<SiteLink>? Links = null,
    string? Note = null);

/// <summary>How a line is shown.</summary>
public enum SiteLineKind
{
    Normal,

    /// <summary>A heading inside a section: a building ("Bygning 1: …"), the open building cases.</summary>
    Heading,

    /// <summary>An OBS line.</summary>
    Warning,

    /// <summary>A source that couldn't be had: "kunne ikke hentes (why)".</summary>
    Down,

    /// <summary>A caveat ("vejledende …"), smaller.</summary>
    Note,
}

public sealed record SiteLink(string Label, string Url);
