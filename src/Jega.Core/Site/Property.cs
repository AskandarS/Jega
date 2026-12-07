using System.Globalization;
using System.Text.Json;
using Jega.Core.Resources;
using static Jega.Core.PropertyRows;
using static Jega.Core.Texts;

namespace Jega.Core;

/// <summary>
/// One query to a register on Datafordeleren's GraphQL → the answer's "data"; a FetchException when it can't be had.
/// $what names it in the message ("Datafordeleren BBR_Bygning").
/// </summary>
public delegate Task<JsonElement> GraphQuery(string service, string query, string what, CancellationToken ct);

/// <summary>The id of the parcel a point (UTM32, m) lies on, or null (WfsClient.ParcelAt).</summary>
public delegate Task<string?> ParcelLookup(double x, double y, CancellationToken ct);

/// <summary>The property parts of SiteFacts, as Property.Fetch gives them.</summary>
public sealed record PropertyFacts(
    SitePart<string> HouseNumber,
    SitePart<IReadOnlyList<string>> Parcels,
    SitePart<IReadOnlyList<string>> LotParcels,
    SitePart<SiteLot> Lot,
    SitePart<string> Ejerlav,
    SitePart<IReadOnlyList<SiteBuilding>> Buildings,
    SitePart<IReadOnlyList<SiteCase>> Cases,
    SitePart Floors,
    SitePart<SiteUnits> Units,
    SiteOwnership Ownership);

/// <summary>
/// The property, its building cases, its cadastre and its ownership from Datafordeleren, one part at a time: a
/// failing source is said on its own line, and the parts that need it are Skipped.
/// </summary>
public static class Property
{
    /// <summary>
    /// BBR's Livscyklus of a standing building: 6 built, 3 under construction. A status in neither this nor NotStanding
    /// is kept, and logged.
    /// </summary>
    public static IReadOnlyList<int> Standing { get; } = [6, 3];

    /// <summary>2 projected, 9 ended (demolished), 10 historic, 11 in error, 12 temporarily ended, 14 shelved: left out.</summary>
    public static IReadOnlyList<int> NotStanding { get; } = [2, 9, 10, 11, 12, 14];

    /// <summary>How far round the address point (m, each way) its access point is looked for.</summary>
    public const double PointReachM = 2;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// Only a cancel throws. With $parcelAt, a point without a house number is a lot without an address, its parcel the
    /// anchor. ServiceHttp under $graph retries (no answer, 429, 5xx), so nothing here does.
    /// </summary>
    public static async Task<PropertyFacts> Fetch(GraphQuery graph, SiteAddress address, Action<string>? log = null, CancellationToken ct = default,
        ParcelLookup? parcelAt = null)
    {
        // The anchor is DAR's parcel for the house number, not BBR's: some addresses have no grund in BBR, and their
        // buildings sit on the parcel under a neighbouring house number.
        var number = await Part(Datafordeler.What("DAR_Husnummer"), () => HouseNumber(graph, address, log, ct, parcelAt), ct);
        var houseNumber = new SitePart<string>(number.Part, number.IsOk && number.Value.Id.Length > 0 ? number.Value.Id : null);
        var parcels = new SitePart<IReadOnlyList<string>>(number.Part, number.IsOk ? number.Value.Parcels : null);
        var own = parcels.Value ?? [];

        var lotParcels = await Part<IReadOnlyList<string>>(Datafordeler.What("BBR_GrundJordstykke"), async () =>
        {
            var grunde = own.Count == 0 ? [] : Distinct(await In(graph, Sources.Bbr, "BBR_GrundJordstykke", "jordstykke", own, Sources.BbrGroundOfParcelFields, ct), "grund");
            var all = grunde.Count == 0 ? [] : Distinct(await In(graph, Sources.Bbr, "BBR_GrundJordstykke", "grund", grunde, Sources.BbrParcelsOfGroundFields, ct), "jordstykke");
            return all.Except(own).ToList();
        }, ct, parcels.Part);
        IReadOnlyList<string> allParcels = [.. own.Union(lotParcels.Value ?? [])];

        // Matriklen and BBR side by side: neither needs the other.
        var cadastre = Cadastre(graph, parcels.Part, allParcels, ct);
        var buildings = Buildings(graph, houseNumber, allParcels, log, ct);
        await Task.WhenAll(cadastre, buildings);
        var (lot, ejerlav, agricultural, bfe, owners) = cadastre.Result;
        var b = buildings.Result;
        return new PropertyFacts(houseNumber, parcels, lotParcels, lot, ejerlav, b.Buildings, b.Cases, b.Floors, b.Units,
            new SiteOwnership(agricultural, b.Condominium, b.ForeignGround, bfe, owners));
    }

    // By the point, as the project keeps no DAR id; the text only chooses among several (HouseNumberAt). None or unclear
    // is a failure, never the nearest. A text unlike the project's (DAR renamed the street since) goes to $log.
    // Status 3 is DAR's current.
    private static async Task<(string Id, IReadOnlyList<string> Parcels)> HouseNumber(GraphQuery graph, SiteAddress address, Action<string>? log,
        CancellationToken ct, ParcelLookup? parcelAt)
    {
        var polygon = Datafordeler.BoxWkt((address.X - PointReachM, address.Y - PointReachM, address.X + PointReachM, address.Y + PointReachM));
        var points = await Nodes(graph, Sources.Dar, "DAR_Adressepunkt", $"position: {{ within: {{ wkt: \"{polygon}\", crs: 25832 }} }}", Sources.DarPointIdFields, ct);
        var ids = Distinct(points, "id_lokalId");
        var numbers = ids.Count == 0 ? [] : await In(graph, Sources.Dar, "DAR_Husnummer", "adgangspunkt", ids,
            Sources.DarNumberAtPointFields, ct, ", status: { eq: \"3\" }");
        if (parcelAt is not null && Distinct(numbers, "id_lokalId").Count == 0 && await parcelAt(address.X, address.Y, ct) is { } parcel)
        {
            log?.Invoke($"No house number at the point of \"{address.Text}\": the parcel under it ({parcel}) is the lot");
            return ("", [parcel]);
        }
        var what = Datafordeler.What("DAR_Husnummer");
        var n = HouseNumberAt(numbers, address.Text) ?? throw new FetchException(Distinct(numbers, "id_lokalId").Count == 0
            ? Fill(Strings.Fetch_NoHouseNumber, what, address.Text)
            : Fill(Strings.Fetch_HouseNumberUnclear, what, string.Join("; ", Distinct(numbers, "adgangsadressebetegnelse")), address.Text));
        var text = Str(n, "adgangsadressebetegnelse") ?? "";
        if (!string.Equals(text.Trim(), address.Text.Trim(), StringComparison.Ordinal))
        {
            log?.Invoke($"DAR's house number at the address point reads \"{text}\", the project's address \"{address.Text}\": taken by the point");
        }
        return (Str(n, "id_lokalId") ?? "", Distinct([n], "jordstykke"));
    }

    // matrikel ← jordstykke, then ejerlav, landbrug with the BFE numbers, and the owner kinds ← matrikel.
    private static async Task<(SitePart<SiteLot>, SitePart<string>, SitePart<string>, SitePart<IReadOnlyList<string>>, SitePart<IReadOnlyList<int>>)> Cadastre(
        GraphQuery graph, SitePart parcels, IReadOnlyList<string> allParcels, CancellationToken ct)
    {
        var lot = await Part(Datafordeler.What("MAT_Jordstykke"), async () =>
            Lot(allParcels.Count == 0 ? [] : await In(graph, Sources.Mat, "MAT_Jordstykke", "id_lokalId", allParcels, Sources.MatParcelFields, ct)), ct, parcels);
        var ejerlav = Part(Datafordeler.What("MAT_Ejerlav"), async () => EjerlavId(lot.Value!) is not { } id ? ""
            : Distinct(await Nodes(graph, Sources.Mat, "MAT_Ejerlav", Eq("id_lokalId", id), Sources.MatEjerlavNameFields, ct), "ejerlavsnavn") is [var name, ..] ? name : "",
            ct, lot.Part);
        // One query for both: the samlede faste ejendomme's landbrugsnotering and BFE number.
        var properties = Part<IReadOnlyList<JsonElement>>(Datafordeler.What("MAT_SamletFastEjendom"), async () => PropertyIds(lot.Value!) is not { Count: > 0 } ids ? []
            : await In(graph, Sources.Mat, "MAT_SamletFastEjendom", "id_lokalId", ids, Sources.MatPropertyFields, ct), ct, lot.Part);
        var p = await properties;
        // "" = no landbrugsnotering; several properties: their notes, each once.
        var agricultural = new SitePart<string>(p.Part, p.IsOk ? string.Join(", ", Distinct(p.Value, "landbrugsnotering")) : null);
        var bfe = new SitePart<IReadOnlyList<string>>(p.Part, p.IsOk ? Distinct(p.Value, "BFEnummer") : null);
        // The owner kind of each property (a code, never a name), by its BFE number (BBR's bfeNummer is a Long: the
        // numbers go unquoted, and only ones that read as whole numbers).
        var owners = await Part<IReadOnlyList<int>>(Datafordeler.What("BBR_Ejendomsrelation"), async () =>
        {
            var numbers = bfe.Value!.Where(n => long.TryParse(n, NumberStyles.None, Inv, out _)).ToList();
            var rows = await Datafordeler.In(numbers, list => Nodes(graph, Sources.Bbr, "BBR_Ejendomsrelation", $"bfeNummer: {{ in: {list} }}",
                Sources.BbrOwnershipFields, ct), quoted: false);
            return OwnerCodes(rows);
        }, ct, bfe.Part);
        return (lot, await ejerlav, agricultural, bfe, owners);
    }

    private sealed record BuildingParts(SitePart<IReadOnlyList<SiteBuilding>> Buildings, SitePart<IReadOnlyList<SiteCase>> Cases,
        SitePart Floors, SitePart<SiteUnits> Units, SitePart<bool> Condominium, SitePart<bool> ForeignGround);

    // bygninger ← husnummer; byggesager, etager, enheder, fremmed_grund ← bygninger; ejerlejlighed ← enheder.
    private static async Task<BuildingParts> Buildings(GraphQuery graph, SitePart<string> houseNumber, IReadOnlyList<string> parcels,
        Action<string>? log, CancellationToken ct)
    {
        // Each building's grund (BBR_Bygning.grund), for its vand and afløb (GroundWater).
        var groundOf = new Dictionary<string, string>();
        var rows = await Part(Datafordeler.What("BBR_Bygning"), async () =>
        {
            var onLot = parcels.Count == 0 ? [] : await In(graph, Sources.Bbr, "BBR_Bygning", "jordstykke", parcels, Sources.BbrBuildingFields, ct);
            // A lot without an address has no house number: its parcel's buildings only.
            var onHouse = houseNumber.Value is { } hn ? await Nodes(graph, Sources.Bbr, "BBR_Bygning", Eq("husnummer", hn), Sources.BbrBuildingFields, ct) : [];
            var nodes = ById(onLot.Concat(onHouse));
            foreach (var n in nodes)
            {
                if (Str(n, "id_lokalId") is { Length: > 0 } id && Str(n, "grund") is { Length: > 0 } g)
                {
                    groundOf[id] = g;
                }
            }
            return nodes.Select(BuildingFromNode).ToList();
        }, ct, houseNumber.Part);
        var all = rows.Value ?? [];

        // A case keeps the building's future version as a BBR_Bygning row of its own; such a row is case data, not a
        // building. Without the cases (failed) none is left out: the sheet says a building may be counted twice.
        var cases = await Part(Datafordeler.What("BBR_Sagsniveau"), async () =>
        {
            if (all.Count == 0)
            {
                return new CaseData([], []);
            }
            var levels = await In(graph, Sources.Bbr, "BBR_Sagsniveau", "sagsdataBygning", all.Select(b => b.Id).Where(id => id.Length > 0).Distinct().ToList(),
                Sources.BbrCaseLevelFields, ct);
            var caseIds = Distinct(levels.Where(l => NonEmpty(l, "sagsdataBygning")), "byggesag");
            var sager = caseIds.Count == 0 ? [] : await In(graph, Sources.Bbr, "BBR_BBRSag", "id_lokalId", caseIds, Sources.BbrCaseFields, ct);
            return OpenCases(levels, sager, all);
        }, ct, rows.Part);

        var standing = await GroundWater(graph, StandingBuildings(all, cases.Value?.CaseRows ?? [], log), groundOf, ct);
        var buildingIds = standing.Select(b => b.Id).Where(id => id.Length > 0).Distinct().ToList();
        var open = cases.Value?.Open ?? [];
        var newIds = open.SelectMany(c => c.Changes).Select(ch => ch.New?.Id).OfType<string>().Where(id => id.Length > 0);
        var floorIds = buildingIds.Union(newIds).ToList();

        // The floors (BR18 § 455 counts the used attic and the basement but its deep part; byg038 has neither), units,
        // and the buildings on fremmed grund, side by side.
        var floorsTask = Part(Datafordeler.What("BBR_Etage"), async () =>
            floorIds.Count == 0 ? [] : await In(graph, Sources.Bbr, "BBR_Etage", "bygning", floorIds, Sources.BbrFloorFields, ct), ct, rows.Part);
        var unitsTask = Part(Datafordeler.What("BBR_Enhed"), async () => buildingIds.Count == 0 ? []
            : await In(graph, Sources.Bbr, "BBR_Enhed", "bygning", buildingIds, Sources.BbrUnitFields, ct), ct, rows.Part);
        var foreignTask = Part(Datafordeler.What("BBR_BygningEjendomsrelation"), async () => buildingIds.Count != 0
            && AnyTrue(await In(graph, Sources.Bbr, "BBR_BygningEjendomsrelation", "bygning", buildingIds, Sources.BbrForeignGroundFields, ct), "bygningPaaFremmedGrund"),
            ct, rows.Part);
        var floors = await floorsTask;
        var units = await unitsTask;
        var unitIds = Distinct(units.Value ?? [], "id_lokalId");
        var condominium = await Part(Datafordeler.What("BBR_EnhedEjendomsrelation"), async () => unitIds.Count != 0
            && AnyTrue(await In(graph, Sources.Bbr, "BBR_EnhedEjendomsrelation", "enhed", unitIds, Sources.BbrCondominiumFields, ct), "ejerlejlighed"),
            ct, units.Part);
        var foreign = await foreignTask;

        var floorRows = floors.IsOk ? floors.Value : null;
        IReadOnlyList<SiteBuilding> withFloors = [.. standing.Select(b => WithFloors(b, floorRows))];
        IReadOnlyList<SiteCase> openWithFloors = [.. open.Select(c => c with
        {
            Changes = [.. c.Changes.Select(ch => ch with { New = ch.New is { } n ? WithFloors(n, floorRows) : null })],
        })];
        return new BuildingParts(
            new SitePart<IReadOnlyList<SiteBuilding>>(rows.Part, rows.IsOk ? withFloors : null),
            new SitePart<IReadOnlyList<SiteCase>>(cases.Part, cases.IsOk ? openWithFloors : null),
            floors.Part,
            new SitePart<SiteUnits>(units.Part, units.IsOk ? Units(units.Value) : null),
            condominium,
            foreign);
    }

    // Vand and afløb from the buildings' grund (gru009/gru010) where a building has none of its own: BBR keeps them
    // there for most buildings. Only a help: without the grund (failed or a fault in Jega) the buildings' own stay, said
    // in the log.
    private static async Task<IReadOnlyList<SiteBuilding>> GroundWater(GraphQuery graph, IReadOnlyList<SiteBuilding> buildings,
        IReadOnlyDictionary<string, string> groundOf, CancellationToken ct)
    {
        var needed = buildings.Where(b => !Known(b.WaterSupply, BbrCodes.WaterOnBuildings) || !Known(b.Drainage, BbrCodes.DrainageOnBuildings))
            .Select(b => groundOf.GetValueOrDefault(b.Id)).OfType<string>().Distinct().ToList();
        if (needed.Count == 0)
        {
            return buildings;
        }
        return await SiteFactsFetch.Guarded<IReadOnlyList<SiteBuilding>>("BBR_Grund", async () =>
        {
            var grounds = await In(graph, Sources.Bbr, "BBR_Grund", "id_lokalId", needed, Sources.BbrGroundFields, ct);
            var byId = new Dictionary<string, (int? Water, int? Drainage)>();
            foreach (var g in grounds)
            {
                if (Str(g, "id_lokalId") is { Length: > 0 } id)
                {
                    byId[id] = (Int(g, "gru009Vandforsyning"), Int(g, "gru010Afloebsforhold"));
                }
            }
            return [.. buildings.Select(b => groundOf.TryGetValue(b.Id, out var g) && byId.TryGetValue(g, out var w) ? WithGroundWater(b, w.Water, w.Drainage) : b)];
        }, _ => buildings, ct);
    }

    // ── Querying ────────────────────────────────────────────────────────────

    // All nodes of $entity matching $filter, Sources.PropertyPageSize a page, all at one time (Datafordeler.Pages).
    private static Task<List<JsonElement>> Nodes(GraphQuery graph, string service, string entity, string filter, string fields, CancellationToken ct)
    {
        var at = Datafordeler.Now();
        return Datafordeler.Pages(graph, service, entity, paging => $"{paging}, {at}, where: {{ {filter} }}", fields, Datafordeler.What(entity),
            Sources.PropertyPageSize, ct);
    }

    // All nodes of $entity whose $field is one of $ids, in parts (Datafordeler.In); $also: more of the filter
    // (", status: { eq: \"3\" }").
    private static Task<List<JsonElement>> In(GraphQuery graph, string service, string entity, string field, IReadOnlyCollection<string> ids,
        string fields, CancellationToken ct, string also = "") =>
        Datafordeler.In(ids, list => Nodes(graph, service, entity, $"{field}: {{ in: {list} }}{also}", fields, ct));

    private static string Eq(string field, string value) => $"{field}: {{ eq: {JsonSerializer.Serialize(value)} }}";

    // One part: Skipped with the first need's why if a need isn't Ok, not run; else Ok, or Failed as
    // SiteFactsFetch.Guarded says.
    private static async Task<SitePart<T>> Part<T>(string what, Func<Task<T>> fetch, CancellationToken ct, params SitePart[] needs) =>
        needs.FirstOrDefault(n => !n.IsOk) is { } need
            ? SitePart<T>.Skipped(need)
            : await SiteFactsFetch.Guarded(what, async () => SitePart<T>.Ok(await fetch()), SitePart<T>.Failed, ct);
}
