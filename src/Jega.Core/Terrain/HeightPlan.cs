namespace Jega.Core;

/// <summary>The terrain grid for a lot at one spacing: its size in cells and how many calls fetch it.</summary>
public sealed record TerrainPlan(double Cell, int W, int H)
{
    public long Points => (long)W * H;

    public int Parts => DhmTiles.Split(W, H, HeightPlan.MaxCellsPerCall).Count;

    public bool Fits => Points <= HeightPlan.MaxPoints;
}

/// <summary>How much of the height model Fetch and FetchContext take round a lot, at which spacing, in how many calls.</summary>
public static class HeightPlan
{
    // The most cells a side in one call to Danmarks Højdemodel: the service's limit, not a choice (160 m at 0.4 m).
    // How much is fetched round the lot, the grids offered and the calls at a time: Config.Fetch.
    internal const int MaxCellsPerCall = 400;

    /// <summary>The most terrain points Jega fetches (Config.Fetch.MaxPoints).</summary>
    public static long MaxPoints => Config.Current.Fetch.MaxPoints;

    /// <summary>The grid spacings offered for a large lot (m): the model's own 0.4 m, then coarser ones the service resamples to.</summary>
    public static double[] Cells => Config.Current.Fetch.Cells;

    /// <summary>The terrain grid Fetch would make for the lot (UTM32, m) at $cell: the lot plus 5 m, on whole cells.</summary>
    public static TerrainPlan PlanTerrain(List<PointM> lot, double cell) => Plan(lot, Config.Current.Fetch.TerrainMarginM, cell);

    /// <summary>
    /// How far round the lot (m) Fetch takes the height model: ContextMarginM, so the context comes from the same calls,
    /// less while that takes more calls than the terrain alone; never less than the terrain's own margin.
    /// </summary>
    public static double HeightMargin(List<PointM> lot, double cell)
    {
        var fetch = Config.Current.Fetch;
        var terrain = PlanTerrain(lot, cell);
        for (var margin = fetch.ContextMarginM; margin > fetch.TerrainMarginM; margin -= 10)
        {
            if (Plan(lot, margin, cell) is { Fits: true } plan && plan.Parts <= terrain.Parts)
            {
                return margin;
            }
        }
        return fetch.TerrainMarginM;
    }

    /// <summary>The grid Fetch takes the terrain and the surface on, each (the lot plus HeightMargin at $cell): as many parts as the terrain's own.</summary>
    public static TerrainPlan PlanHeights(List<PointM> lot, double cell) => Plan(lot, HeightMargin(lot, cell), cell);

    /// <summary>The cell the context buildings' heights are fetched at (FetchContext): the finest whose lot plus
    /// ContextMarginM stays within MaxPoints; 0 if none (over about 3.4 km).</summary>
    public static double ContextCell(List<PointM> lot) =>
        Cells.FirstOrDefault(c => Plan(lot, Config.Current.Fetch.ContextMarginM, c).Fits);

    /// <summary>
    /// Whether Fetch's own grids give the context as FetchContext would. Else Fetch keeps none and Context Buildings
    /// fetches it, rather than showing a smaller or coarser one without a word.
    /// </summary>
    public static bool ContextFromFetch(List<PointM> lot, double cell) =>
        HeightMargin(lot, cell) == Config.Current.Fetch.ContextMarginM && cell == ContextCell(lot);

    /// <summary>The grid over the lot plus $margin (m) at $cell, on whole cells.</summary>
    public static TerrainPlan Plan(List<PointM> lot, double margin, double cell)
    {
        var box = Box(lot, margin, cell);
        return new TerrainPlan(cell, HeightCells.Count(box.X2 - box.X1, cell), HeightCells.Count(box.Y2 - box.Y1, cell));
    }

    /// <summary>The lot's box plus $margin (m), snapped outwards to whole cells of $cell (UTM32, m): every grid Jega
    /// fetches or cuts round a lot is this one, so they agree.</summary>
    public static (double X1, double Y1, double X2, double Y2) Box(List<PointM> lot, double margin, double cell)
    {
        var (minX, minY, maxX, maxY) = Geometry.Bounds(lot);
        return HeightCells.Snap(minX, minY, maxX, maxY, margin, cell);
    }

    /// <summary>How far round the lot the layers are fetched: as far as Settings can ask without fetching again
    /// ($siteplanMarginM, if it asks for more), never less than the context's box, whose buildings come from them too.</summary>
    public static double Reach(double siteplanMarginM) =>
        Math.Max(Math.Max(Config.Current.Fetch.SurroundingsMarginM, Config.Current.Fetch.ContextMarginM), siteplanMarginM);
}
