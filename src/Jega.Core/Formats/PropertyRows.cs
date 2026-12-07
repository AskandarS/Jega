using System.Globalization;
using System.Text.Json;

namespace Jega.Core;

/// <summary>Datafordeleren's nodes → the property's rows, as pure functions (Property.Fetch asks for the nodes).</summary>
public static class PropertyRows
{
    // A building case that is closed (BBR's Livscyklus): afsluttet 9, historisk 10, fejlregistreret 11, henlagt 14.
    private static readonly int[] ClosedCase = [9, 10, 11, 14];

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// The point decides: a single house number there is it, whatever its text. Several (2A and 2B): by $text, ever looser
    /// (case, spaces, dots, Allé/Alle; then street and number, as DAR adds or drops a town name); null if not one.
    /// </summary>
    public static JsonElement? HouseNumberAt(IEnumerable<JsonElement> numbers, string text)
    {
        var all = numbers.GroupBy(n => Str(n, "id_lokalId") ?? "").Select(g => g.Last()).ToList();
        if (all is [var only])
        {
            return only;
        }
        foreach (var key in new Func<string, string>[] { s => s.Trim(), Loose, s => Loose(s.Split(',')[0]) })
        {
            var hits = all.Where(n => key(Str(n, "adgangsadressebetegnelse") ?? "") == key(text)).ToList();
            if (hits.Count > 0)
            {
                return hits is [var one] ? one : null;
            }
        }
        return null;

        static string Loose(string s) => new([.. s.ToLowerInvariant().Replace("allé", "alle").Where(ch => !char.IsWhiteSpace(ch) && ch != '.')]);
    }

    /// <summary>The owner kinds, each once, in order.</summary>
    public static IReadOnlyList<int> OwnerCodes(IEnumerable<JsonElement> relations) =>
        [.. relations.Select(r => Int(r, "ejendommensEjerforholdskode")).OfType<int>().Distinct()];

    /// <summary>
    /// The grund's vand and afløb where the building has none, or only "registreret på bygninger", and the grund has a
    /// real one.
    /// </summary>
    public static SiteBuilding WithGroundWater(SiteBuilding b, int? water, int? drainage) => b with
    {
        WaterSupply = Known(b.WaterSupply, BbrCodes.WaterOnBuildings) || !Known(water, BbrCodes.WaterOnBuildings) ? b.WaterSupply : water,
        Drainage = Known(b.Drainage, BbrCodes.DrainageOnBuildings) || !Known(drainage, BbrCodes.DrainageOnBuildings) ? b.Drainage : drainage,
    };

    // A code that says something: set, and not "registreret på bygninger".
    internal static bool Known(int? code, int onBuildings) => code is { } c && c != onBuildings;

    /// <summary>Codes as BBR has them; the floors' figures null until WithFloors.</summary>
    public static SiteBuilding BuildingFromNode(JsonElement b) => new(
        Id: Str(b, "id_lokalId") ?? "",
        ParcelId: Str(b, "jordstykke"),
        Number: Int(b, "byg007Bygningsnummer"),
        Status: Int(b, "status"),
        UseCode: Int(b, "byg021BygningensAnvendelse"),
        YearBuilt: Int(b, "byg026Opfoerelsesaar"),
        YearExtended: Int(b, "byg027OmTilbygningsaar"),
        // Without attic and basement; often none for garages and sheds: then none, never the built area instead.
        FloorAreaM2: Int(b, "byg038SamletBygningsareal"),
        BuiltAreaM2: Int(b, "byg041BebyggetAreal"),
        Storeys: Int(b, "byg054AntalEtager"),
        DeviatingFloors: Int(b, "byg055AfvigendeEtager"),
        IntegratedGarageM2: Int(b, "byg042ArealIndbyggetGarage"),
        IntegratedCarportM2: Int(b, "byg043ArealIndbyggetCarport"),
        IntegratedShedM2: Int(b, "byg044ArealIndbyggetUdhus"),
        CoveredAreaM2: Int(b, "byg049ArealAfOverdaekketAreal"),
        WallMaterial: Int(b, "byg032YdervaeggensMateriale"),
        RoofMaterial: Int(b, "byg033Tagdaekningsmateriale"),
        Asbestos: Int(b, "byg036AsbestholdigtMateriale"),
        Heating: Int(b, "byg056Varmeinstallation"),
        HeatingFuel: Int(b, "byg057Opvarmningsmiddel"),
        Listed: Int(b, "byg070Fredning"),
        // A reference into the register of listed and conservation-worthy buildings (FBB): only whether it is set.
        ConservationRef: IsSet(b, "byg071BevaringsvaerdighedReference"),
        AtticM2: null,
        BasementM2: null,
        BasementDeepM2: null,
        WaterSupply: Int(b, "byg030Vandforsyning"),
        Drainage: Int(b, "byg031Afloebsforhold"),
        // The municipality's free text, as BBR has it; blank is none.
        Notes: Str(b, "byg500Notatlinjer") is { } notes && notes.Trim() is { Length: > 0 } n ? n : null);

    /// <summary>
    /// The building's attic and basement areas from its BBR floor rows (eta025: 1 attic, 2 basement). $floors null
    /// (couldn't be had): all null, as unknown is not 0.
    /// </summary>
    public static SiteBuilding WithFloors(SiteBuilding building, IReadOnlyList<JsonElement>? floors)
    {
        if (floors is null)
        {
            return building with { AtticM2 = null, BasementM2 = null, BasementDeepM2 = null, NegativeFloorsM2 = null, BasementUnknownM2 = null };
        }
        var own = floors.Where(f => Str(f, "bygning") == building.Id).ToList();
        // BBR's areas are gross areas and never below 0, yet a negative floor row occurs beside a positive one: read as
        // an error in the register, not a correction, so it counts 0 rather than taking area off.
        double Area(JsonElement f, string field) => Math.Max(0, Int(f, field) ?? 0);
        double Sum(string type, string field) => own.Where(f => Str(f, "eta025Etagetype") == type).Sum(f => Area(f, field));
        double Negative(JsonElement f) => -new[] { "eta020SamletArealAfEtage", "eta021ArealAfUdnyttetDelAfTagetage", "eta022Kaelderareal" }
            .Min(field => Math.Min(0, Int(f, field) ?? 0));
        // BBR never writes eta022 0, so a missing one is unknown height, not "no low part".
        var basements = own.Where(f => Str(f, "eta025Etagetype") == "2").ToList();
        return building with
        {
            AtticM2 = Sum("1", "eta021ArealAfUdnyttetDelAfTagetage"),
            BasementM2 = Sum("2", "eta020SamletArealAfEtage"),
            BasementDeepM2 = basements.Where(f => Int(f, "eta022Kaelderareal") is not null)
                .Sum(f => Math.Min(Area(f, "eta020SamletArealAfEtage"), Area(f, "eta022Kaelderareal"))),
            BasementUnknownM2 = basements.Where(f => Int(f, "eta022Kaelderareal") is null).Sum(f => Area(f, "eta020SamletArealAfEtage")),
            NegativeFloorsM2 = own.Sum(Negative),
        };
    }

    /// <summary>Without NotStanding and the case data; one with an unknown status is kept and said to $log.</summary>
    public static IReadOnlyList<SiteBuilding> StandingBuildings(IEnumerable<SiteBuilding> all, IReadOnlyCollection<string> caseRows, Action<string>? log = null)
    {
        var kept = all.Where(b => !(b.Status is { } s && Property.NotStanding.Contains(s)) && !caseRows.Contains(b.Id)).ToList();
        foreach (var b in kept.Where(b => b.Status is { } s && !Property.Standing.Contains(s)))
        {
            log?.Invoke($"BBR building {b.Id} has unknown status {b.Status}: kept, check Property.NotStanding");
        }
        return [.. kept.OrderBy(b => b.Number ?? int.MaxValue).ThenBy(b => b.UseCode ?? 0)];
    }

    /// <summary>$CaseRows: the lot's BBR_Bygning rows that are case data, not buildings.</summary>
    public sealed record CaseData(IReadOnlyList<string> CaseRows, IReadOnlyList<SiteCase> Open);

    /// <summary>
    /// The building cases. Open: no sag010 (finished) and not ClosedCase. A date that can't be read is an error, never
    /// left out.
    /// </summary>
    public static CaseData OpenCases(IEnumerable<JsonElement> levels, IEnumerable<JsonElement> cases, IEnumerable<SiteBuilding> all)
    {
        // A level links a case to the row with the building's future version (sagsdata) and to the building (stamdata).
        // That row is case data unless it is its own stamdata or built (status 6): a finished new building stays.
        var links = levels.Where(l => NonEmpty(l, "byggesag") && NonEmpty(l, "sagsdataBygning"))
            .Select(l => (Case: Str(l, "byggesag")!, Data: Str(l, "sagsdataBygning")!, Stam: Str(l, "stamdataBygning") is { Length: > 0 } s ? s : null))
            .ToList();
        var byId = all.GroupBy(b => b.Id).ToDictionary(g => g.Key, g => g.Last());
        var rows = links.Where(l => l.Stam is not null && l.Stam != l.Data && byId.GetValueOrDefault(l.Data)?.Status != 6)
            .Select(l => l.Data).Distinct().ToList();
        var open = new List<SiteCase>();
        foreach (var s in cases)
        {
            if (IsSet(s, "sag010FuldfoerelseAfByggeri") || ClosedCase.Contains(Int(s, "status") ?? 0))
            {
                continue;
            }
            var id = Str(s, "id_lokalId");
            var changes = links.Where(l => l.Case == id)
                .Select(l => new SiteCaseChange(byId.GetValueOrDefault(l.Data), l.Stam != l.Data ? l.Stam : null)).ToList();
            open.Add(new SiteCase(Str(s, "sag001Byggesagsnummer"), Int(s, "sag012Byggesagskode"),
                DanishDate(Str(s, "sag003Byggetilladelsesdato")), DanishDate(Str(s, "sag005Paabegyndelsesdato")), changes));
        }
        return new CaseData(rows, open);
    }

    /// <summary>
    /// cadastre(): the area null when a parcel has none; a protection Whole only when every parcel is wholly covered.
    /// </summary>
    public static SiteLot Lot(IEnumerable<JsonElement> rows)
    {
        // Matriklen gives a parcel under change in both versions under one id: once, with the gældende figures, marked
        // Provisional; a parcel with only a foreløbig version keeps it.
        var parcels = rows.Select(ParcelFromNode)
            .GroupBy(p => p.Id)
            .Select(g => (g.FirstOrDefault(p => !p.Provisional) ?? g.First()) with { Provisional = g.Any(p => p.Provisional) })
            .ToList();
        if (parcels.Count == 0)
        {
            return new SiteLot([], null, 0, []);
        }
        double? area = parcels.All(p => p.AreaM2 is not null) ? parcels.Sum(p => p.AreaM2!.Value) : null;
        var road = parcels.Sum(p => p.RoadAreaM2 ?? 0);
        var protections = new List<SiteProtection>();
        foreach (var kind in Enum.GetValues<SiteProtectionKind>())
        {
            var on = parcels.SelectMany(p => p.Protections.Where(x => x.Kind == kind)).ToList();
            if (on.Count == 0)
            {
                continue;
            }
            var whole = on.Count == parcels.Count && on.All(x => x.Extent == SiteExtent.Whole);
            double? onArea = on.Any(x => x.AreaM2 is not null) ? on.Sum(x => x.AreaM2 ?? 0) : null;
            protections.Add(new SiteProtection(kind, whole ? SiteExtent.Whole : SiteExtent.Part, onArea));
        }
        return new SiteLot(parcels, area, road, protections);
    }

    /// <summary>A protection is there when its _omfang is: "Hel" whole, else part.</summary>
    public static SiteParcel ParcelFromNode(JsonElement p)
    {
        var protections = new List<SiteProtection>();
        foreach (var (kind, name) in Protections)
        {
            if (Str(p, $"{name}_omfang") is { } extent)
            {
                protections.Add(new SiteProtection(kind, extent == "Hel" ? SiteExtent.Whole : SiteExtent.Part, Num(p, $"{name}_areal")));
            }
        }
        return new SiteParcel(Str(p, "id_lokalId") ?? "", Str(p, "matrikelnummer"), Num(p, "registreretAreal"), Num(p, "vejareal"),
            Str(p, "ejerlavLokalId"), Str(p, "samletFastEjendomLokalId"), protections,
            // "Foreløbig" (KL's Matrikel description; the API's string not yet seen live): only that one, never a guess.
            string.Equals(Str(p, "status")?.Trim(), "Foreløbig", StringComparison.OrdinalIgnoreCase));
    }

    // The protections Matriklen registers per parcel: <name>_omfang and <name>_areal on MAT_Jordstykke.
    private static readonly (SiteProtectionKind Kind, string Name)[] Protections =
    [
        (SiteProtectionKind.BeachProtection, "strandbeskyttelse"),
        (SiteProtectionKind.DuneProtection, "klitfredning"),
        (SiteProtectionKind.ProtectedForest, "fredskov"),
    ];

    /// <summary>The first parcel's that has one.</summary>
    public static string? EjerlavId(SiteLot lot) => lot.Parcels.Select(p => p.EjerlavId).FirstOrDefault(id => !string.IsNullOrEmpty(id));

    /// <summary>The lot's samlede faste ejendomme, each once: the agricultural check asks by them.</summary>
    public static IReadOnlyList<string> PropertyIds(SiteLot lot) =>
        [.. lot.Parcels.Select(p => p.PropertyId).OfType<string>().Where(id => id.Length > 0).Distinct()];

    /// <summary>Dwellings are enh020 1xx, or 510 sommerhus.</summary>
    public static SiteUnits Units(IReadOnlyCollection<JsonElement> units) =>
        new(units.Count, units.Count(u => Int(u, "enh020EnhedensAnvendelse") is { } use && (use / 100 == 1 || use == 510)));

    /// <summary>
    /// BBR's date and time (UTC; a permit on 28 May is "2026-05-27T22:00:00Z") as the date in Denmark; null for none.
    /// One that can't be read is a FormatException, never a date guessed.
    /// </summary>
    public static DateOnly? DanishDate(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso))
        {
            return null;
        }
        var at = DateTimeOffset.Parse(iso, Inv, DateTimeStyles.AssumeUniversal);
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Denmark).DateTime);
    }

    private static readonly TimeZoneInfo Denmark = DanishZone();

    private static TimeZoneInfo DanishZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Europe/Copenhagen");
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            // Not logged: nothing failed, the zone has another name on this Windows.
            return TimeZoneInfo.FindSystemTimeZoneById("Romance Standard Time");
        }
    }

    /// <summary>As strings: a number as it is written.</summary>
    public static List<string> Distinct(IEnumerable<JsonElement> nodes, string field) =>
        nodes.Select(n => Str(n, field)).OfType<string>().Where(v => v.Length > 0).Distinct().ToList();

    // The nodes by id_lokalId, each once in the place it first came, the last answer's version (the house number's
    // query comes after the parcels').
    internal static List<JsonElement> ById(IEnumerable<JsonElement> nodes)
    {
        var list = new List<JsonElement>();
        var at = new Dictionary<string, int>();
        foreach (var n in nodes)
        {
            var id = Str(n, "id_lokalId") ?? "";
            if (at.TryGetValue(id, out var i))
            {
                list[i] = n;
            }
            else
            {
                at[id] = list.Count;
                list.Add(n);
            }
        }
        return list;
    }

    // ── A node's values ─────────────────────────────────────────────────────

    // A string field as it is; a number as it is written; anything else (null, missing) null.
    internal static string? Str(JsonElement node, string field) =>
        node.ValueKind == JsonValueKind.Object && node.TryGetProperty(field, out var v)
            ? v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Number => v.GetRawText(),
                _ => null,
            }
            : null;

    // A whole number, from a number or a numeric string (BBR writes its codes as strings: "132"), its fraction cut off
    // toward zero; else null.
    internal static int? Int(JsonElement node, string field) => Num(node, field) is { } d ? (int)Math.Truncate(d) : null;

    internal static double? Num(JsonElement node, string field) => Num(Str(node, field));

    // A number written as text, invariant; one past a double's range is none.
    internal static double? Num(string? s) => double.TryParse(s, NumberStyles.Float, Inv, out var d) && double.IsFinite(d) ? d : null;

    internal static bool NonEmpty(JsonElement node, string field) => Str(node, field) is { Length: > 0 };

    // Whether a value counts as set: not null, "", "0", 0 or false.
    internal static bool Truthy(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.String => v.GetString() is { Length: > 0 } s && s != "0",
        JsonValueKind.Number => v.GetDouble() != 0,
        JsonValueKind.Object => v.EnumerateObject().Any(),
        JsonValueKind.Array => v.GetArrayLength() > 0,
        _ => false,
    };

    internal static bool IsSet(JsonElement node, string field) => node.TryGetProperty(field, out var v) && Truthy(v);

    internal static bool AnyTrue(IEnumerable<JsonElement> nodes, string field) => nodes.Any(n => IsSet(n, field));
}
