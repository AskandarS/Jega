using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using static Jega.Revit.Ui;

namespace Jega.Revit;

// The receipt pieces more than one command shows; each command words its own result and steps.
internal static class Receipts
{
    // Revit has already said why in its own warning; the model is as it was.
    public static ReceiptText RevitStopped(string button) => new(Fill(Strings.Revit_Stopped, OneLine(button))) { Warning = true };

    // The open data's terms ask for it wherever Jega shows what it fetched.
    public static string Credit => Fill(Strings.Receipt_Credit, SiteFetcher.Credit);

    // A line, not a step. The one text for every receipt, so Refresh can tell it's there.
    public static string FloorLine(ModelState state) => state.Site?.HouseGroundMm is { } house
        ? Fill(Strings.Receipt_FloorLineHouse, Shown.Level(house))
        : Strings.Receipt_FloorLine;

    public static bool AbsoluteLevels(Document doc, ModelState state) => ProjectOptions.IsAbsolute(Dvr90.AtRevitZero(doc, state).Mm);

    // What can be done after a new terrain, in the same order in every receipt: Generate Terrain, then the floor line.
    // $relative: said instead of the floor line under relative levels; $floorSaid: the receipt has it already.
    public static string?[] Next(Document doc, ModelState state, bool hasToposolid, string? relative = null, bool floorSaid = false) =>
    [
        hasToposolid ? null : Strings.Address_GenerateLine,
        NextFloor(doc, state, relative, floorSaid),
    ];

    private static string? NextFloor(Document doc, ModelState state, string? relative, bool floorSaid)
    {
        if (!AbsoluteLevels(doc, state))
        {
            return relative;
        }
        return floorSaid ? null : FloorLine(state);
    }

    public static string Levels(Document doc, ModelState state)
    {
        var (mm, fromSurvey) = Dvr90.AtRevitZero(doc, state);
        return Dvr90.Describe(doc, state, mm, fromSurvey);
    }

    // A layer left out of the site plan, as the receipt says it. No default: a new MissingLayer without its text fails
    // the build (CS8509). CS8524 only asks for numbers no member has, which nothing makes.
#pragma warning disable CS8524
    public static string MissingLine(MissingLayer layer) => layer switch
    {
        MissingLayer.Buildings => Strings.Address_NoBuildings,
        MissingLayer.Surface => Strings.Address_NoSurface,
        MissingLayer.Lots => Strings.Address_NoLots,
        MissingLayer.Roads => Strings.Address_NoRoads,
        MissingLayer.Water => Strings.Address_NoWater,
        MissingLayer.Covers => Strings.Address_NoManholes,
        MissingLayer.Addresses => Strings.Address_NoAddresses,
        MissingLayer.Vegetation => Strings.Address_NoVegetation,
        MissingLayer.BuildingNumbers => Strings.Address_NoBuildingNumbers,
    };
#pragma warning restore CS8524

    // $line with why, when the fetch kept one (SiteContext.MissingLayers).
    public static string Missing(string line, string? why) => why is null ? line : Fill(Strings.Address_MissingWhy, line, why);

    public static IEnumerable<string> Terrain(Document doc, ModelState state, TerrainGrid grid)
    {
        var z = Enumerable.Range(0, grid.Nx).SelectMany(i => Enumerable.Range(0, grid.Ny).Select(j => grid[i, j])).ToList();
        yield return Fill(Strings.Receipt_Terrain, grid.Count, grid.Nx, grid.Ny, Shown.Metres(grid.Step), Shown.Level(z.Min()), Shown.Level(z.Max()));
        // At the address point, not the site's 0,0 (the project's origin, up to 0.7 m off it).
        var (ax, ay) = state.AddressMm is { } a ? (a.X, a.Y) : (0d, 0d);
        if (grid.Contains(ax, ay))
        {
            yield return Fill(Strings.Receipt_AtAddress, Shown.Level(grid.ElevationAt(ax, ay)));
        }
        yield return Fill(Strings.Receipt_Extent, Shown.Metres(grid.X0), Shown.Metres(grid.MaxX), Shown.Metres(grid.Y0), Shown.Metres(grid.MaxY));
        var p = Placement.Get(doc, state).Frame;
        var (x, y) = p.Origin;
        var angle = p.AngleToTrueNorth.ToString("0.00", Numbers);
        yield return Fill(Strings.Receipt_Placed, Shown.Metres(x), Shown.Metres(y), angle);
    }
}
