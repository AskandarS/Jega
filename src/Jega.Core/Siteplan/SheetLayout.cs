namespace Jega.Core;

// A box on the site plan's sheet, paper mm, the frame's bottom left at 0,0.
internal sealed record SheetBox(double X1, double Y1, double X2, double Y2)
{
    public bool Overlaps(SheetBox o) => X1 < o.X2 - 1e-9 && o.X1 < X2 - 1e-9 && Y1 < o.Y2 - 1e-9 && o.Y1 < Y2 - 1e-9;

    public bool Holds(SheetBox o) => o.X1 >= X1 - 1e-9 && o.X2 <= X2 + 1e-9 && o.Y1 >= Y1 - 1e-9 && o.Y2 <= Y2 + 1e-9;
}

// A note as SiteplanDxf words it, its text height on paper.
internal sealed record SheetNote(string Text, double HeightMm);

// One written line of the notes: its left end and middle, paper mm.
internal sealed record SheetLine(double X, double Y, double HeightMm, string Text)
{
    public SheetBox Box => new(X, Y - HeightMm / 2, X + Text.Length * HeightMm * SheetLayout.NoteCharWidth, Y + HeightMm / 2);
}

// The paper the sheet is meant for, landscape, mm.
internal sealed record SheetPaper(double WidthMm, double HeightMm)
{
    public static SheetPaper A3 { get; } = new(420, 297);

    public static SheetPaper A4 { get; } = new(297, 210);
}

// Cut into boxes before anything is drawn, so each part draws only in its own. Where there isn't room, in this order:
// the miniature under the scale bar; the notes in two columns; their text smaller, down to MinFactor.
internal sealed record SheetLayout(SheetBox Plan, SheetBox Legend, SheetBox Scale, SheetBox? Key, IReadOnlyList<SheetBox> NoteAreas,
    IReadOnlyList<SheetLine> Lines, int Columns, double TextFactor, bool Fits)
{
    // The column right of the plan: its boxes' width, and the room between the frame and them.
    public const double ColumnMm = 70;
    public const double ColumnGapMm = 7;

    // Between two boxes in the column, and between the column's bottom and the notes beside it.
    public const double GapMm = 6;

    public const double ScaleMm = 20;

    // Revit draws the DXF's text wider than Label.CharWidth (its height is the capitals', and digits are wide): wrapped
    // by Label's figure, a long note ran past the frame and under the boxes.
    public const double NoteCharWidth = 0.8;

    private const double NotesTopMm = 6;
    private const double LinePadMm = 2;
    private const double NoteColumnMinMm = 80;
    private const double MarginMm = 10;

    // The notes keep at least this much under a frame that fills the paper: the sheet in Revit is the user's, and a
    // plan cut down for its notes would be worse than notes past the paper's edge.
    private const double NotesMinMm = 60;

    public const double MinFactor = 0.8;

    // $legendMm: the legend's height from the frame's top; $keyMm: the miniature's box, null without one.
    public static SheetLayout Of(double planW, double planH, double legendMm, double? keyMm, IReadOnlyList<SheetNote> notes, SheetPaper? paper = null)
    {
        paper ??= SheetPaper.A3;
        var plan = new SheetBox(0, 0, planW, planH);
        var (x1, x2) = (planW + ColumnGapMm, planW + ColumnGapMm + ColumnMm);
        var legend = new SheetBox(x1, planH - legendMm, x2, planH);
        // Beside the plan, its bottom on the frame's; under the legend when that reaches down into it (a low frame).
        var scaleBottom = Math.Min(0, legend.Y1 - GapMm - ScaleMm);
        var scale = new SheetBox(x1, scaleBottom, x2, scaleBottom + ScaleMm);
        SheetBox? key = null;
        if (keyMm is { } kh)
        {
            key = legend.Y1 - GapMm - (scale.Y2 + GapMm) >= kh
                ? new SheetBox(x1, scale.Y2 + GapMm, x2, scale.Y2 + GapMm + kh)
                : new SheetBox(x1, scale.Y1 - GapMm - kh, x2, scale.Y1 - GapMm);
        }
        var columnBottom = Math.Min(scale.Y1, key?.Y1 ?? double.MaxValue);
        var top = -NotesTopMm;
        // Down to here beside the column, the plan's width; under it, the whole sheet's.
        var besideTo = columnBottom < top ? columnBottom - GapMm : double.MaxValue;
        var floor = Math.Min(-NotesMinMm, planH - (paper.HeightMm - 2 * MarginMm));
        var sheet = new Sheet(planW, x2, top, besideTo, floor);

        var tries = new List<(int Columns, double Factor)> { (1, 1), (2, 1), (2, 0.9), (2, MinFactor) };
        Flowed? last = null;
        foreach (var (columns, factor) in tries)
        {
            if (columns == 2 && sheet.ColumnWidth < NoteColumnMinMm)
            {
                last = sheet.OneColumn(notes, factor);
            }
            else
            {
                last = columns == 1 ? sheet.OneColumn(notes, factor) : sheet.TwoColumns(notes, factor);
            }
            if (last.Fits)
            {
                break;
            }
        }
        return new SheetLayout(plan, legend, scale, key, last!.Areas, last.Lines, last.Columns, last.Factor, last.Fits);
    }

    private sealed record Flowed(IReadOnlyList<SheetLine> Lines, IReadOnlyList<SheetBox> Areas, int Columns, double Factor, bool Fits);

    // Where the notes may go: from $top down to $floor (where the paper ends), $narrow wide down to $besideTo (beside the
    // column), $wide under it.
    private sealed record Sheet(double Narrow, double Wide, double Top, double BesideTo, double Floor)
    {
        // Two columns only under the plan, beside the column as under it.
        public double ColumnWidth => ((BesideTo < double.MaxValue ? Narrow : Wide) - GapMm) / 2;

        public Flowed OneColumn(IReadOnlyList<SheetNote> notes, double factor)
        {
            var lines = new List<SheetLine>();
            var y = Top;
            foreach (var note in notes)
            {
                var h = note.HeightMm * factor;
                foreach (var text in Wrapped(note.Text, h, () => y > BesideTo ? Narrow : Wide))
                {
                    lines.Add(new SheetLine(0, y - h / 2, h, text));
                    y -= h + LinePadMm;
                }
            }
            var bottom = Math.Min(y + LinePadMm, Floor);
            var areas = new List<SheetBox>();
            if (BesideTo < double.MaxValue)
            {
                // A line that starts beside the column is narrow all the way down, so the narrow box goes down with it.
                var narrowBottom = lines.Where(l => l.Box.Y2 > BesideTo).Select(l => l.Box.Y1).DefaultIfEmpty(Top).Min();
                var beside = new SheetBox(0, Math.Min(narrowBottom, Math.Max(BesideTo, bottom)), Narrow, Top);
                areas.Add(beside);
                if (bottom < Math.Min(beside.Y1, BesideTo))
                {
                    areas.Add(new SheetBox(0, bottom, Wide, Math.Min(beside.Y1, BesideTo)));
                }
            }
            else
            {
                areas.Add(new SheetBox(0, bottom, Wide, Top));
            }
            return new Flowed(lines, areas, 1, factor, y + LinePadMm >= Floor - 1e-9);
        }

        public Flowed TwoColumns(IReadOnlyList<SheetNote> notes, double factor)
        {
            var width = ColumnWidth;
            var lines = new List<SheetLine>();
            var (x, y, column) = (0.0, Top, 0);
            var lowest = Top;
            foreach (var note in notes)
            {
                var h = note.HeightMm * factor;
                foreach (var text in Wrapped(note.Text, h, () => width))
                {
                    if (y - h < Floor && column == 0 && lines.Count > 0)
                    {
                        (x, y, column) = (width + GapMm, Top, 1);
                    }
                    lines.Add(new SheetLine(x, y - h / 2, h, text));
                    y -= h + LinePadMm;
                    lowest = Math.Min(lowest, y + LinePadMm);
                }
            }
            var bottom = Math.Min(lowest, Floor);
            return new Flowed(lines, [new SheetBox(0, bottom, width, Top), new SheetBox(width + GapMm, bottom, 2 * width + GapMm, Top)],
                2, factor, lowest >= Floor - 1e-9);
        }
    }

    // $text cut into lines that fit $width (asked again for each line, as the width changes under the column), at spaces;
    // a word longer than a line is cut, so no line runs past its box.
    private static IEnumerable<string> Wrapped(string text, double h, Func<double> width)
    {
        int Chars() => Math.Max(1, (int)(width() / (h * NoteCharWidth)));
        var line = "";
        foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var rest = word;
            while (rest.Length > 0)
            {
                var chars = Chars();
                if (line.Length > 0 && line.Length + 1 + rest.Length <= chars)
                {
                    line += " " + rest;
                    rest = "";
                }
                else if (line.Length > 0)
                {
                    yield return line;
                    line = "";
                }
                else if (rest.Length <= chars)
                {
                    (line, rest) = (rest, "");
                }
                else
                {
                    yield return rest[..chars];
                    rest = rest[chars..];
                }
            }
        }
        if (line.Length > 0)
        {
            yield return line;
        }
    }
}
