using Jega.Core.Resources;
using static Jega.Core.Texts;

namespace Jega.Core;

/// <summary>One point on the edge with its levels, mm DVR90: the terrain, and the terrain plus the offset.</summary>
public readonly record struct LevelPoint(double Distance, double X, double Y, int? Corner, double Terrain, double Level);

/// <summary>The levels along an edge: every sampled point, its corners, the highest and lowest point.</summary>
public sealed record EdgeLevelsResult(
    IReadOnlyList<LevelPoint> Points, double Offset, double Length, LevelPoint Highest, LevelPoint Lowest)
{
    public IEnumerable<LevelPoint> Corners => Points.Where(p => p.Corner is not null);

    /// <summary>Highest minus lowest terrain along the edge, mm.</summary>
    public double Span => Highest.Terrain - Lowest.Terrain;
}

/// <summary>
/// The levels along the building's edge: the terrain plus a fixed offset (mm, negative for foundations). No plinth
/// rules, as judging the plinth and stepping is the architect's; throws when the edge leaves the grid.
/// </summary>
public static class EdgeLevels
{
    public static EdgeLevelsResult Compute(TerrainGrid grid, IReadOnlyList<PointMm> ring, double offset = 0,
        double step = EdgeSampler.DefaultStep)
    {
        if (!double.IsFinite(offset))
        {
            throw new ArgumentOutOfRangeException(nameof(offset), "The offset must be a number in mm.");
        }
        var points = At(grid, EdgeSampler.Sample(ring, step), offset, Strings.Edge_Outside, Strings.Edge_Partly);
        var highest = points.MaxBy(p => p.Terrain);
        var lowest = points.MinBy(p => p.Terrain);
        return new EdgeLevelsResult(points, offset, EdgeSampler.Perimeter(ring), highest, lowest);
    }

    // The terrain and the level at each of $samples; a TerrainGridException ($allOutside, else $partly; both filled with
    // how many of how many, and the farthest off the grid in m, which Line_* say as "less than 0.1 m" when it rounds to
    // 0.0: the third section of its format) when any lies off the grid.
    internal static List<LevelPoint> At(TerrainGrid grid, IReadOnlyList<EdgePoint> samples, double offset, string allOutside, string partly)
    {
        var off = samples.Where(p => !grid.Contains(p.X, p.Y)).ToList();
        if (off.Count > 0)
        {
            var farthest = off.Max(p => Math.Sqrt(Math.Pow(Math.Max(Math.Max(grid.X0 - p.X, p.X - grid.MaxX), 0), 2)
                + Math.Pow(Math.Max(Math.Max(grid.Y0 - p.Y, p.Y - grid.MaxY), 0), 2)));
            throw new TerrainGridException(Fill(off.Count == samples.Count ? allOutside : partly, off.Count, samples.Count, farthest / 1000));
        }
        return [.. samples.Select(p =>
        {
            var terrain = grid.ElevationAt(p.X, p.Y);
            return new LevelPoint(p.Distance, p.X, p.Y, p.Corner, terrain, terrain + offset);
        })];
    }
}
