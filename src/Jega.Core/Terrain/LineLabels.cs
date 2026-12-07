using Jega.Core.Resources;

namespace Jega.Core;

/// <summary>The texts on a terrain line from its levels: a level at every vertex, HIGH / LOW and the falls. $full: the
/// full line style ("elevations only" has no falls, no HIGH / LOW). Place keeps them clear of the texts already there.</summary>
public static class LineLabels
{
    // Across and along the text, in text heights, nearest first: never far from the point or piece it belongs to. A
    // text standing on its line or cross ($bottom) never moves back across it.
    private static readonly (double Across, double Along)[] Moves =
        [(0, 0), (1.25, 0), (-1.25, 0), (2.5, 0), (-2.5, 0), (0, 3), (0, -3), (1.25, 3), (1.25, -3), (-1.25, 3), (-1.25, -3)];

    /// <summary>A text at $x, $y on the view's paper (mm; its bottom middle when $bottom) moved to the nearest of a few places
    /// close by clear of $taken; none clear, the one on the fewest of $taken. Never moved onto $own or $crosses.</summary>
    public static (double X, double Y, (double X1, double Y1, double X2, double Y2) Box) Place(double x, double y, double height, string text,
        double rotDeg, bool bottom, IReadOnlyList<(double X1, double Y1, double X2, double Y2)> taken, (double X1, double Y1, double X2, double Y2)? own = null,
        IReadOnlyList<(double X1, double Y1, double X2, double Y2)>? crosses = null)
    {
        var a = Angles.ToRadians(rotDeg);
        var (ux, uy, nx, ny) = (Math.Cos(a), Math.Sin(a), -Math.Sin(a), Math.Cos(a));
        var (mx, my) = bottom ? (x + nx * height / 2, y + ny * height / 2) : (x, y);
        (double X, double Y, (double, double, double, double) Box, (double, double, double, double) Padded, bool OnCross) At((double Across, double Along) m)
        {
            var (dx, dy) = ((nx * m.Across + ux * m.Along) * height, (ny * m.Across + uy * m.Along) * height);
            var padded = Label.Bounds(mx + dx, my + dy, height, text, rotDeg, false, Label.Margin * height);
            // A cross ($own or $crosses) never moves it from where it was asked: the drawing set it there.
            var onCross = m != Moves[0] && ((own is { } o && Label.Overlap(o, padded)) || (crosses?.Any(c => Label.Overlap(c, padded)) ?? false));
            return (x + dx, y + dy, Label.Bounds(mx + dx, my + dy, height, text, rotDeg, false, 0), padded, onCross);
        }
        var places = Moves.Where(m => !bottom || m.Across >= 0).Select(At).Where(c => !c.OnCross).ToList();
        // The first clear place without counting the rest: the updater places every label of a view on each edit.
        var clear = places.FindIndex(c => !taken.Any(t => Label.Overlap(t, c.Padded)));
        // MinBy keeps the first of equals: the nearest, and where it was asked when every place is as full.
        var (px, py, box, _, _) = clear >= 0 ? places[clear] : places.MinBy(c => taken.Count(t => Label.Overlap(t, c.Padded)));
        return (px, py, box);
    }

    /// <summary>How far (mm on paper) a level's middle stands from its point along ($ax, $ay), any length: at least $least
    /// (also with no direction), and clear of the point's cross ($crossMm wide, 0 for none).</summary>
    // Both boxes are level, so the text is clear once it is past the cross on one axis.
    public static double Clear(string text, double height, double crossMm, double ax, double ay, double least)
    {
        var length = Math.Sqrt(ax * ax + ay * ay);
        if (!(length >= 1e-9))
        {
            return least;
        }
        (ax, ay) = (ax / length, ay / length);
        var reach = crossMm / 2 + Label.Margin * height;
        var wide = (text.Length * height * Label.CharWidth / 2 + reach) / Math.Abs(ax);
        var tall = (height / 2 + reach) / Math.Abs(ay);
        return Math.Max(least, Math.Min(wide, tall));
    }

    /// <summary>How far (mm on paper) a level's bottom stands straight above its point: at least $least, and clear of
    /// the point's cross as in Clear.</summary>
    public static double Above(string text, double height, double crossMm, double least) =>
        Clear(text, height, crossMm, 0, 1, least + height / 2) - height / 2;

    /// <summary>The box (mm on paper) of a cross $crossMm wide at $x, $y.</summary>
    public static (double X1, double Y1, double X2, double Y2) CrossBox(double x, double y, double crossMm) =>
        (x - crossMm / 2, y - crossMm / 2, x + crossMm / 2, y + crossMm / 2);

    /// <summary>The box (mm on paper) of a site plan text at $x, $y on a view at 1:$scale, where the import's x-axis runs
    /// ($ax, $ay) on paper.</summary>
    public static (double X1, double Y1, double X2, double Y2) SiteplanBox(SiteplanDxf.PlanText t, double x, double y, double scale, double ax, double ay) =>
        Label.Bounds(x, y, t.H / scale, t.S, t.Rot + Angles.ToDegrees(Math.Atan2(ay, ax)), t.Left, 0);

    /// <summary>The unit direction on paper a vertex's level is set off: out of the corner between $outgoing and $back
    /// (unit, from the vertex along the pieces after and before), left of $outgoing at a straight joint, past an end.</summary>
    public static (double X, double Y) Outward((double X, double Y)? outgoing, (double X, double Y)? back)
    {
        var (x, y) = (outgoing, back) switch
        {
            ({ } o, { } b) => (-(o.X + b.X), -(o.Y + b.Y)),
            ({ } o, null) => (-o.X, -o.Y),
            (null, { } b) => (-b.X, -b.Y),
            _ => (0.0, 1.0),
        };
        var length = Math.Sqrt(x * x + y * y);
        if (length < 1e-6 && outgoing is { } straight)
        {
            (x, y) = (-straight.Y, straight.X);
            length = Math.Sqrt(x * x + y * y);
        }
        return length > 0 ? (x / length, y / length) : (0, 1);
    }

    /// <summary>A fall's text along a piece going ($tx, $ty) on paper, unit: its angle in degrees read from below or the
    /// right, whether that is the piece's way (Fall's arrow), and the unit direction of the side it stands on.</summary>
    // A piece upright on paper reads upwards, either way it was drawn; the slack takes rounding (a turned view) as upright.
    public static (double AngleDeg, bool Forward, (double X, double Y) Above) Reading(double tx, double ty)
    {
        var forward = tx > 1e-9 || (tx >= -1e-9 && ty >= 0);
        var (x, y) = forward ? (tx, ty) : (-tx, -ty);
        return (Angles.ToDegrees(Math.Atan2(y, x)), forward, (-y, x));
    }

    /// <summary>A fall's text fits along its piece, $lengthMm long on paper: else it isn't written, as Label.Spots
    /// leaves out what doesn't fit. The levels at its ends still give the fall.</summary>
    public static bool Fits(string text, double height, double lengthMm) => text.Length * height * Label.CharWidth <= lengthMm;

    /// <summary>HIGH / LOW are written: the full style, and the line rises at least 1 mm.</summary>
    public static bool Marked(LineLevelsResult r, bool full) => full && r.Highest.Terrain - r.Lowest.Terrain >= 1;

    /// <summary>The level at $p: the terrain; with an offset, the level and the terrain in brackets. HIGH / LOW in
    /// front where it is the highest or lowest (Marked).</summary>
    public static string Level(LineLevelsResult r, LevelPoint p, bool full)
    {
        var marked = Marked(r, full);
        var mark = marked && p == r.Highest ? Strings.Line_High + " "
            : marked && p == r.Lowest ? Strings.Line_Low + " "
            : "";
        var value = r.Offset == 0 ? Shown.Level(p.Terrain) : $"{Shown.Level(p.Level)} ({Shown.Level(p.Terrain)})";
        return mark + value;
    }

    /// <summary>The highest and lowest that lie between vertices, so need a text of their own (Marked only).</summary>
    public static IEnumerable<LevelPoint> Between(LineLevelsResult r, bool full) =>
        new[] { r.Highest, r.Lowest }.Where(p => Marked(r, full) && p.Corner is null);

    /// <summary>The pieces vertex $vertex is on: the one starting there, then the one ending there (round a closed
    /// line, the last).</summary>
    public static int[] PiecesAt(LineLevelsResult r, int vertex)
    {
        return (vertex < r.Falls.Count, Ending(r, vertex)) switch
        {
            (true, >= 0 and var b) => [vertex, b],
            (true, _) => [vertex],
            (false, >= 0 and var b) => [b],
            _ => [],
        };
    }

    // The piece ending at vertex $vertex; -1 at the start of an open line.
    private static int Ending(LineLevelsResult r, int vertex)
    {
        if (vertex > 0)
        {
            return vertex - 1;
        }
        return r.Closed ? r.Falls.Count - 1 : -1;
    }

    /// <summary>The piece at $distance along the line (mm, as LevelPoint.Distance); past the end, the last.</summary>
    public static int PieceAt(LineLevelsResult r, double distance)
    {
        var along = 0.0;
        foreach (var f in r.Falls)
        {
            along += f.Length;
            if (distance <= along + 1e-6)
            {
                return f.Piece;
            }
        }
        return r.Falls.Count - 1;
    }

    /// <summary>The fall of $piece in mm and ‰, the arrow downhill; $forward: the text reads in the piece's drawn
    /// direction, so → is that way.</summary>
    // From its ends' levels as written (to the cm), so it adds up on the drawing as the site plan's note does.
    public static string Fall(LineLevelsResult r, int piece, bool forward)
    {
        double Written(LevelPoint p) => Shown.LevelAsWritten(r.Offset == 0 ? p.Terrain : p.Level);
        var length = r.Falls[piece].Length;
        var fall = Written(r.Vertices[(piece + 1) % r.Vertices.Count]) - Written(r.Vertices[piece]);
        var permille = length > 0 ? fall / length * 1000 : 0;
        return Math.Abs(fall) < 0.5
            ? $"0 mm · {Shown.Permille(0)}"
            : string.Create(Texts.Numbers, $"{((fall < 0) == forward ? "→" : "←")} {Math.Abs(fall):0} mm · {Shown.Permille(Math.Abs(permille))}");
    }
}
