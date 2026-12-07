using Jega.Core.Resources;

namespace Jega.Core;

/// <summary>
/// The fall along one piece of a terrain line, from its start to its end: Fall is the end's terrain minus the
/// start's, so negative means the piece runs downhill in the drawn direction. Length along the piece, mm.
/// </summary>
public readonly record struct PieceFall(int Piece, double Length, double Fall)
{
    /// <summary>Fall over length, in ‰, as falls are given on Danish drawings; positive uphill in the drawn direction.</summary>
    public double SlopePermille => Length > 0 ? Fall / Length * 1000 : 0;
}

/// <summary>The levels along a terrain line: a level at every vertex, the fall of every piece, highest and lowest.</summary>
public sealed record LineLevelsResult(
    IReadOnlyList<LevelPoint> Vertices, IReadOnlyList<PieceFall> Falls, bool Closed, double Offset,
    LevelPoint Highest, LevelPoint Lowest);

/// <summary>
/// The terrain along a line drawn on the plan (Terrain Line); an arc comes in tessellated, but only its ends are
/// vertices. The highest and lowest point may lie between vertices (Corner null); throws when the line leaves the grid.
/// </summary>
public static class LineLevels
{
    public static LineLevelsResult Compute(TerrainGrid grid, IReadOnlyList<IReadOnlyList<PointMm>> pieces, double offset = 0,
        double step = EdgeSampler.DefaultStep)
    {
        if (pieces.Count == 0 || pieces.Any(p => p.Count < 2))
        {
            throw new ArgumentException("A terrain line needs at least one piece of two points.", nameof(pieces));
        }
        if (!(step > 0))
        {
            throw new ArgumentOutOfRangeException(nameof(step), "The sampling distance must be above 0.");
        }
        var closed = pieces[0][0].DistanceTo(pieces[^1][^1]) <= Tolerances.LineEndsMm;

        // Samples along every piece: each piece's start is a vertex, and an open line's very end is one too.
        var samples = new List<EdgePoint>();
        var distance = 0.0;
        var lengths = new List<double>();
        for (var k = 0; k < pieces.Count; k++)
        {
            var piece = pieces[k];
            var length = 0.0;
            for (var s = 0; s < piece.Count - 1; s++)
            {
                var (a, b) = (piece[s], piece[s + 1]);
                var d = a.DistanceTo(b);
                foreach (var (f, p) in EdgeSampler.Along(a, b, d, step))
                {
                    samples.Add(new EdgePoint(distance + length + d * f, p.X, p.Y, s == 0 && f == 0 ? k : null));
                }
                length += d;
            }
            lengths.Add(length);
            distance += length;
        }
        if (!closed)
        {
            samples.Add(new EdgePoint(distance, pieces[^1][^1].X, pieces[^1][^1].Y, pieces.Count));
        }

        var points = EdgeLevels.At(grid, samples, offset, Strings.Line_Outside, Strings.Line_Partly);

        var vertices = points.Where(p => p.Corner is not null).ToList();
        var falls = Enumerable.Range(0, pieces.Count)
            .Select(k => new PieceFall(k, lengths[k], vertices[(k + 1) % vertices.Count].Terrain - vertices[k].Terrain))
            .ToList();
        return new LineLevelsResult(vertices, falls, closed, offset, points.MaxBy(p => p.Terrain), points.MinBy(p => p.Terrain));
    }
}
