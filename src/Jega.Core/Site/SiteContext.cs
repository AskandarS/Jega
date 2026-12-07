using Box = (double X1, double Y1, double X2, double Y2);

namespace Jega.Core;

/// <summary>The parts of a site: what SiteHub.Get fetches besides the lot (which it has whenever a part needs it), and
/// what SiteContext.FromStored reads back (StoredSite.Holds says from which stored part).</summary>
[Flags]
public enum SiteParts
{
    None = 0,

    /// <summary>The site plan's layers over the lot plus Reach: the lots round it, buildings, road edges, water, covers,
    /// gullies, trees, tree groups, hedges.</summary>
    Layers = 1,

    /// <summary>The buildings alone, over the heights' box (Context Buildings); with Layers, the layers' buildings.</summary>
    Buildings = 2,

    /// <summary>The house numbers and streets over the layers' box (Danmarks Adresseregister).</summary>
    Addresses = 4,

    Terrain = 8,

    /// <summary>The height model's surface, on the terrain's cells: the roofs and the context buildings' tops.</summary>
    Surface = 16,

    /// <summary>BBR's numbers on the buildings on the lot (BbrBuildingNumbers).</summary>
    BuildingNumbers = 32,

    /// <summary>Grunden's facts for Address (SiteFactsFetch); no lot needed.</summary>
    Facts = 64,

    /// <summary>What the site plan is drawn from, fetched or read back from the model alike.</summary>
    Plan = Layers | Addresses | Terrain | BuildingNumbers,
}

// The names a part left out is kept under in SiteContext.Missing; a layer's is its Sources name (Sources.Roads.Name …).
internal static class PartNames
{
    public const string Addresses = "addresses", Terrain = "terrain", Surface = "surface", BuildingNumbers = "buildingNumbers";

    // FromStored's: the stored parts, by the names the model keeps them by.
    public const string Surroundings = StoredBytes.SurroundingsName, Context = StoredBytes.ContextName, Facts = StoredBytes.FactsName;
}

// What SiteHub.Get fetches for the point ($X, $Y): $Parts. $Lot: the lot if known (else fetched). $Cell: the height
// model's spacing. $Reach: the layers' margin round the lot (null: Fetch's widest). $HeightBox: the height model's box
// (null: the lot plus HeightPlan.HeightMargin). $Required: the parts whose failure stops all, not left out.
internal sealed record SiteRequest(double X, double Y, SiteParts Parts)
{
    public List<PointM>? Lot { get; init; }

    public double Cell { get; init; } = HeightCells.Size;

    public double? Reach { get; init; }

    public Box? HeightBox { get; init; }

    public SiteParts Required { get; init; } = SiteParts.Terrain;

    public SiteAddress? Address { get; init; }

    // Hears what Grunden's sheet doesn't show (SiteFactsFetch.Fetch).
    public Action<string>? FactsLog { get; init; }
}

/// <summary>One site as fetched (SiteHub) or read back from the model (FromStored), UTM32 m. A part not asked for is null;
/// one that couldn't be had is null with its reason in Missing. $Lot: null when no part needed it (the facts alone).</summary>
public sealed record SiteContext(double X, double Y, List<PointM>? Lot, DateTime? FetchedUtc)
{
    public double Reach { get; init; }

    public double Cell { get; init; } = HeightCells.Size;

    public Box HeightBox { get; init; }

    public List<Feature>? Lots { get; init; }

    // With their BBR numbers (BbrBuildingNumbers.Key) when those were asked for and had.
    public List<Feature>? Buildings { get; init; }

    public List<Feature>? Roads { get; init; }

    public List<Feature>? Water { get; init; }

    public List<Feature>? Manholes { get; init; }

    public List<Feature>? Gullies { get; init; }

    public List<HouseNumber>? Addresses { get; init; }

    public List<Feature>? Trees { get; init; }

    public List<Feature>? TreeGroups { get; init; }

    public List<Feature>? Hedges { get; init; }

    // From the grid only when first read (WithTerrain): Generate Terrain reads the grid alone, on Revit's thread, and a
    // grid of 3 million nodes is 12 MB more.
    private Lazy<Dtm>? _terrain;

    public Dtm? Terrain { get => _terrain?.Value; init => _terrain = value is null ? null : new Lazy<Dtm>(value); }

    /// <summary>The terrain as the model keeps it (mm from the site's 0,0): FromStored's, with Terrain from it.</summary>
    public TerrainGrid? Grid { get; init; }

    public Dtm? Surface { get; init; }

    // The roofs on the lot (BuildingHeights.Roofs), with the buildings, the terrain and the surface.
    public List<RoofLevels>? Roofs { get; init; }

    public FetchedFacts? Facts { get; init; }

    // The context buildings as the model keeps them (Context.Parse): FromStored's; Get leaves them to SiteFetcher.Make.
    public IReadOnlyList<ContextBuilding>? ContextBuildings { get; init; }

    public IReadOnlyDictionary<string, string> Missing { get; init; } = new Dictionary<string, string>();

    /// <summary>In Missing for a part the model doesn't hold.</summary>
    public static string NotKept => Resources.Strings.Stored_NotKept;

    /// <summary>A site from what the model keeps, without the network; $parts null: all. A part missing or unreadable is
    /// null, with why in Missing under its StoredBytes name ("surroundings" covers the lot and every layer).</summary>
    public static SiteContext FromStored(double x, double y, StoredSite stored, PointM? origin = null, SiteParts? parts = null)
    {
        var missing = new Dictionary<string, string>();
        T? Read<T>(string part, Kept? kept, Func<Kept, T?> parse) where T : class
        {
            if (parts is { } asked && !StoredSite.Holds(asked, part))
            {
                return null;
            }
            if (kept is null || kept.None)
            {
                missing[part] = NotKept;
                return null;
            }
            if (!StoredBytes.TryRead(kept, parse, out var value, out var why))
            {
                missing[part] = why!;
            }
            return value;
        }
        var around = Read(PartNames.Surroundings, stored.Surroundings, k => SurroundingsJson.Read(StoredBytes.ReadJson(k)!));
        var grid = Read(PartNames.Terrain, stored.Terrain, StoredBytes.ReadTerrain);
        var buildings = Read(PartNames.Context, stored.Context, k => Context.Parse(StoredBytes.ReadJson(k)!));
        // FetchedFacts.Parse gives null for facts written by another Jega, which are fetched again.
        var fetched = Read(PartNames.Facts, stored.Facts, k => FetchedFacts.Parse(StoredBytes.ReadJson(k)) ?? throw new StoredDataException(NotKept));
        // The surroundings as read, so no layer is left behind; their own address point, which their lot was found by and
        // the plan is drawn from; $x, $y without them.
        var site = (around ?? new SiteContext(x, y, null, null)) with { ContextBuildings = buildings, Facts = fetched, Missing = missing };
        return grid is null ? site : site.WithTerrain(grid, origin);
    }

    /// <summary>The site with $grid as its terrain (mm from $origin, else the address point): Grid, Terrain (UTM32) and
    /// Cell. For a terrain read once and kept (Jega.Revit's StoredTerrain).</summary>
    public SiteContext WithTerrain(TerrainGrid grid, PointM? origin)
    {
        var (e0, n0) = origin ?? new PointM(X, Y);
        return this with { Grid = grid, _terrain = new Lazy<Dtm>(() => Dtm.FromGrid(grid, e0, n0)), Cell = grid.Step / 1000 };
    }

    /// <summary>The site plan's window: the lot plus $margin (m) on every side; around the address point without a lot.</summary>
    public static Box Window(List<PointM>? lot, double x, double y, double margin)
    {
        var (x1, y1, x2, y2) = lot is null ? (x, y, x, y) : Geometry.Bounds(lot);
        return (x1 - margin, y1 - margin, x2 + margin, y2 + margin);
    }

    /// <summary>The site plan's window for $margin (m) round the lot; more than Reach, what was fetched, throws
    /// ArgumentOutOfRangeException.</summary>
    public Box Window(double margin) => margin > Reach + 1e-9
        ? throw new ArgumentOutOfRangeException(nameof(margin), $"The surroundings reach {Reach} m around the lot, not {margin} m.")
        : Window(Lot, X, Y, margin);

    /// <summary>The margin (m) the site plan gets for $asked: at most Reach, as no more was fetched.</summary>
    public double Margin(double asked) => Math.Min(asked, Reach);

    /// <summary>The lot the address point lies on, among the lots round it; null without them.</summary>
    public Feature? OwnLot => Lots is null ? null : WfsClient.At(Lots, X, Y);

    // The same with every point put where $turn puts it: the address point, the lot, the layers', the roofs', the house
    // numbers' and their streets' name lines (SiteplanDxf's drawing turned to Project North). Not the heights.
    internal SiteContext Turned(Func<PointM, PointM> turn)
    {
        Feature F(Feature f) => f with { Rings = [.. f.Rings.Select(r => r.Select(turn).ToList())] };
        List<Feature>? All(List<Feature>? fs) => fs?.Select(F).ToList();
        var (x, y) = turn(new PointM(X, Y));
        return this with
        {
            X = x, Y = y, Lot = Lot?.Select(turn).ToList(), Lots = All(Lots), Buildings = All(Buildings), Roads = All(Roads), Water = All(Water),
            Manholes = All(Manholes), Gullies = All(Gullies), Trees = All(Trees), TreeGroups = All(TreeGroups), Hedges = All(Hedges),
            Roofs = Roofs?.Select(r => turn(new PointM(r.X, r.Y)) is var t ? r with { X = t.X, Y = t.Y } : r).ToList(),
            Addresses = Addresses?.Select(a => turn(new PointM(a.X, a.Y)) is var t
                ? a with { X = t.X, Y = t.Y, StreetLine = [.. a.StreetLine.Select(l => l.Select(turn).ToList())] } : a).ToList(),
        };
    }

    // Without the lots round it, the lot alone (its outline, no number or area); without buildings or roads, none.
    internal SiteContext ForDrawing() =>
        this with { Lots = Lots ?? (Lot is null ? [] : [new Feature([Lot], [])]), Buildings = Buildings ?? [], Roads = Roads ?? [] };

    // Each layer and the parts of Missing it stands for, in the receipt's order.
    private static readonly (MissingLayer Layer, string[] Parts)[] Layers =
    [
        (MissingLayer.Buildings, [Sources.Buildings.Name]), (MissingLayer.Surface, [PartNames.Surface]), (MissingLayer.Lots, [Sources.Lots.Name]),
        (MissingLayer.Roads, [Sources.Roads.Name]), (MissingLayer.Water, [Sources.Water.Name]),
        (MissingLayer.Covers, [Sources.Manholes.Name, Sources.Gullies.Name]), (MissingLayer.Addresses, [PartNames.Addresses]),
        (MissingLayer.Vegetation, [Sources.Trees.Name, Sources.TreeGroups.Name, Sources.Hedges.Name]),
        (MissingLayer.BuildingNumbers, [PartNames.BuildingNumbers]),
    ];

    /// <summary>The site plan's layers that couldn't be had, each with why (its parts' reasons, each once). Without the
    /// buildings the surface isn't said too: the buildings' line says it all.</summary>
    public IReadOnlyList<(MissingLayer Layer, string? Why)> MissingLayers()
    {
        bool Gone(string[] parts) => parts.Any(Missing.ContainsKey);
        var noBuildings = Gone([Sources.Buildings.Name]);
        return [.. Layers.Where(l => Gone(l.Parts) && !(l.Layer == MissingLayer.Surface && noBuildings))
            .Select(l => (l.Layer, string.Join(" ", l.Parts.Select(Missing.GetValueOrDefault).OfType<string>().Distinct()) is { Length: > 0 } why ? why : null))];
    }

    // The lot's rings (its outline and holes) from the lots round it; its outline alone without them.
    public List<List<PointM>> LotRings => RingsOf(Lots, Lot, X, Y);

    public static List<List<PointM>> RingsOf(List<Feature>? lots, List<PointM>? lot, double x, double y) =>
        WfsClient.At(lots ?? [], x, y)?.Rings ?? (lot is null ? [] : [lot]);
}
