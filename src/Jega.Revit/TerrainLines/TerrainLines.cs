using System.Globalization;
using Autodesk.Revit.DB;
using Jega.Core;
using Jega.Revit.Resources;
using Box = (double X1, double Y1, double X2, double Y2);

namespace Jega.Revit;

// Detail lines of the style "Jega Line" or "… (elevations only)" in a plan get labels from the terrain grid. An
// update removes the labels of the views it is given and makes them again, so they always match the lines. Lines
// that meet end to end are one line; an arc is one piece.
internal static class TerrainLines
{
    public const string LabelRole = "LineLabel";

    // A short line the Terrain Line button selects for Create Similar, so Revit's Detail Line tool starts in that
    // style: the API can't choose the tool's style itself. Never labelled; removed once a real line is drawn.
    public const string SeedRole = "LineSeed";

    // Inside a transaction (or an updater). Not a seed someone else is holding.
    public static void RemoveSeeds(Document doc)
    {
        var seeds = ProjectStore.Marked(doc, SeedRole, typeof(CurveElement)).Where(s => Held(doc, s.Id) is null).ToList();
        if (seeds.Count > 0)
        {
            doc.Delete(seeds.Select(e => e.Id).ToList());
        }
    }

    // Inside a transaction (or an updater). Crosses and texts aren't Lines, so the updater never hears them. Labels are
    // never removed without a word when the terrain can't be read. $views (null: all) leaves the rest of the model,
    // and other people's views in a shared one, alone.
    public static string? Update(Document doc, ModelState state, IReadOnlySet<ElementId>? views = null)
    {
        var hasTerrain = StoredTerrain.TryGet(doc, out var stored, out var grid, out _);
        if (stored is not null && !hasTerrain)
        {
            return Strings.TerrainLine_Unreadable;
        }
        bool InScope(Element e) => views is null || views.Contains(e.OwnerViewId);
        // The style is the option: the full one shows the falls and HIGH / LOW, "elevations only" doesn't.
        var styles = LineStyles.TerrainLineStyles(doc);
        var curves = styles.Count == 0 || stored is null || grid is null ? []
            : new FilteredElementCollector(doc).OfClass(typeof(CurveElement)).Cast<CurveElement>()
                .Where(c => c.ViewSpecific && InScope(c) && c.LineStyle is { } s && styles.ContainsKey(s.Id) && c.GeometryCurve is { IsBound: true }
                            && !ProjectStore.Is(c, SeedRole))
                .ToList();
        // Before the old labels go: a plan that can't be drawn leaves them made without it, never without labels.
        var siteplan = SiteplanTexts(doc, state, curves);
        var old = ProjectStore.Marked(doc, LabelRole, typeof(TextNote)).Concat(ProjectStore.Marked(doc, LabelRole, typeof(FamilyInstance)))
            .Where(InScope).ToList();
        // A view whose labels someone else has borrowed, or that changed in central since Reload Latest, is left and
        // said: deleting them would make Revit refuse the whole edit, the user's own line elsewhere too.
        var problems = new List<string>();
        var held = new HashSet<ElementId>();
        if (doc.IsWorkshared)  // Held says null otherwise; this spares asking for every label
        {
            foreach (var e in old)
            {
                if (held.Contains(e.OwnerViewId) || Held(doc, e.Id) is not { } owner)
                {
                    continue;
                }
                held.Add(e.OwnerViewId);
                problems.Add(Fill(owner.Length > 0 ? Strings.TerrainLine_Borrowed : Strings.TerrainLine_NotCurrent,
                    doc.GetElement(e.OwnerViewId)?.Name ?? "", owner));
            }
            old = old.Where(e => !held.Contains(e.OwnerViewId)).ToList();
        }
        if (old.Count > 0)
        {
            doc.Delete(old.Select(e => e.Id).ToList());
        }
        string? Said() => problems.Count == 0 ? null : string.Join("\n", problems);
        curves = curves.Where(c => !held.Contains(c.OwnerViewId)).ToList();
        if (curves.Count == 0 || stored is null || grid is null)
        {
            return Said();
        }
        var placement = Placement.Get(doc, state);
        var (textType, textMm) = TextType(doc, state);
        var cross = CrossSymbol.Find(doc);
        var crossMm = CrossSymbol.SizeMm(doc, state);
        // The two styles are never joined: each keeps its option. The full style first, so where chains of the two meet
        // the corner's label is its own (HIGH / LOW with it), and the other's isn't written on top of it.
        var labelled = new Dictionary<ElementId, (List<(XYZ At, Element Text)> Labelled, List<Box> Taken, List<Box> Crosses)>();
        foreach (var group in curves.GroupBy(c => (c.OwnerViewId, c.LineStyle.Id)).OrderBy(g => styles[g.Key.Id] ? 0 : 1))
        {
            // In a section or a drafting view the elevations would be wrong.
            if (doc.GetElement(group.Key.OwnerViewId) is ViewPlan view)
            {
                if (!labelled.TryGetValue(view.Id, out var inView))
                {
                    labelled[view.Id] = inView = ([], SiteplanBoxes(view, siteplan), []);
                }
                foreach (var chain in Chains(group.ToList()))
                {
                    Label(doc, view, chain, grid, placement, stored.LastOffsetMm, textType, textMm, cross, crossMm, styles[group.Key.Id], inView);
                }
            }
        }
        return Said();
    }

    // Drawn only when a plan with $curves shows the import; none, or it can't be drawn: the lines' texts keep clear of
    // each other only.
    private static (ImportInstance Import, IReadOnlyList<SiteplanDxf.PlanText> Texts)? SiteplanTexts(Document doc, ModelState state, List<CurveElement> curves)
    {
        if (SiteplanMark.Find(doc) is not { } import
            || !curves.Select(c => c.OwnerViewId).Distinct().Any(id => doc.GetElement(id) is ViewPlan v && Shows(v, import)))
        {
            return null;
        }
        return SiteplanRedraw.Texts(doc, state, import) is { } texts ? (import, texts) : null;
    }

    // A view-specific import shows in its view and the views dependent on it.
    private static bool Shows(ViewPlan view, ImportInstance import) =>
        SiteplanRedraw.ShowsImports(view.Document, view) && !(import.Category is { } c && view.GetCategoryHidden(c.Id))
        && (import.ViewSpecific ? import.OwnerViewId == view.Id || import.OwnerViewId == view.GetPrimaryViewId() : !import.IsHidden(view));

    // The site plan's texts where $view shows the import: DXF mm through the import's transform, as LotOutline reads
    // its corners back, then onto the view's paper.
    private static List<Box> SiteplanBoxes(ViewPlan view, (ImportInstance Import, IReadOnlyList<SiteplanDxf.PlanText> Texts)? siteplan)
    {
        if (siteplan is not ({ } import, var texts) || !Shows(view, import))
        {
            return [];
        }
        var toModel = import.GetTotalTransform();
        var (ax, ay) = OnPaper(view, toModel.OfVector(XYZ.BasisX));
        return [.. texts.Select(t =>
        {
            var (x, y) = OnPaper(view, toModel.OfPoint(new XYZ(Units.FeetFromMm(t.X), Units.FeetFromMm(t.Y), 0)));
            return LineLabels.SiteplanBox(t, x, y, view.Scale, ax, ay);
        })];
    }

    // A point (or direction) on $view's paper: mm along its right and up.
    private static (double X, double Y) OnPaper(View view, XYZ p) =>
        (Units.MmFromFeet(p.DotProduct(view.RightDirection)) / view.Scale, Units.MmFromFeet(p.DotProduct(view.UpDirection)) / view.Scale);

    // The owner's name, or "" when it changed in central since Reload Latest. Revit answers from what this copy knows:
    // a good guess, not a guarantee. A model it can't answer for (detached keeping its worksets): null, no one else.
    public static string? Held(Document doc, ElementId id)
    {
        if (!doc.IsWorkshared)
        {
            return null;
        }
        try
        {
            if (WorksharingUtils.GetCheckoutStatus(doc, id, out var owner) == CheckoutStatus.OwnedByOtherUser)
            {
                return owner;
            }
            return WorksharingUtils.GetModelUpdatesStatus(doc, id) is ModelUpdatesStatus.UpdatedInCentral or ModelUpdatesStatus.DeletedInCentral
                ? "" : null;
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException)
        {
            // Not logged: unknown is taken as free, as in a model that isn't shared.
            return null;
        }
    }

    // Jega's label text type, marked: found again after it is renamed for another size.
    private const string TextTypeRole = "LabelText";

    // A Jega name first among the marked: Edit Type > Duplicate copies the mark. Never an office's own type, so Settings
    // never resizes one; never makes one, so Settings can call it.
    public static TextNoteType? FindTextType(Document doc) =>
        ProjectStore.Marked(doc, TextTypeRole, typeof(TextNoteType)).OfType<TextNoteType>().OrderBy(t => IsJegaName(t.Name) ? 0 : 1).FirstOrDefault()
        ?? new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().FirstOrDefault(t => t.Name == Config.Current.Revit.LabelTextType);

    // On paper. Read from the type: Edit Type may have changed it.
    public static double TextSizeMm(Document doc, ModelState state) =>
        FindTextType(doc)?.get_Parameter(BuiltInParameter.TEXT_SIZE) is { } p ? Units.MmFromFeet(p.AsDouble()) : state.Options.LabelTextMm;

    // Inside a transaction. Renamed only while it has a Jega name and the new one is free. No type yet: it is made at
    // the size with the first label.
    public static void SetTextSizeMm(Document doc, double mm)
    {
        if (FindTextType(doc) is not { } type)
        {
            return;
        }
        // Marked now, so it is found again under its new name (one from before the mark has only Config's name).
        if (!ProjectStore.Is(type, TextTypeRole))
        {
            ProjectStore.Mark(type, TextTypeRole);
        }
        type.get_Parameter(BuiltInParameter.TEXT_SIZE).Set(Units.FeetFromMm(mm));
        var name = TextTypeName(mm);
        if (type.Name != name && IsJegaName(type.Name)
            && !new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Any(t => t.Name == name))
        {
            type.Name = name;
        }
    }

    // Config's name at its size, else "Jega <size>mm".
    private static string TextTypeName(double mm) =>
        Math.Abs(mm - Config.Current.Revit.LabelTextMm) < 1e-6 ? Config.Current.Revit.LabelTextType : $"Jega {mm.ToString("0.##", CultureInfo.InvariantCulture)}mm";

    // A name the user gave in Edit Type is kept.
    private static bool IsJegaName(string name) =>
        name == Config.Current.Revit.LabelTextType || (name.StartsWith("Jega ", StringComparison.Ordinal) && name.EndsWith("mm", StringComparison.Ordinal)
            && double.TryParse(name[5..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out _));

    // Its size changes only from Settings, so what is set in Edit Type stays until then.
    private static (ElementId Id, double SizeMm) TextType(Document doc, ModelState state)
    {
        if (FindTextType(doc) is { } existing)
        {
            // Not marked while someone else is holding it: then used as it is.
            if (!ProjectStore.Is(existing, TextTypeRole) && Held(doc, existing.Id) is null)
            {
                ProjectStore.Mark(existing, TextTypeRole);
            }
            return (existing.Id, Units.MmFromFeet(existing.get_Parameter(BuiltInParameter.TEXT_SIZE).AsDouble()));
        }
        var size = state.Options.LabelTextMm;
        var source = doc.GetElement(doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType)) as TextNoteType
            ?? new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().First();
        // The name may be taken by an office's own type.
        var taken = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Select(t => t.Name).ToHashSet();
        var name = TextTypeName(size);
        for (var n = 2; taken.Contains(name); n++)
        {
            name = $"{TextTypeName(size)} ({n})";
        }
        var type = (TextNoteType)source.Duplicate(name);
        type.get_Parameter(BuiltInParameter.TEXT_SIZE).Set(Units.FeetFromMm(size));
        ProjectStore.Mark(type, TextTypeRole);
        return (type.Id, size);
    }


    // Every label keeps the lines of the pieces it is at (ProjectStore.MarkLines), so every line of the chain is on a
    // label in the view: all the updater needs (ARCHITECTURE §5.1). $inView: vertices other chains labelled here, and
    // the texts and crosses there so far.
    private static void Label(Document doc, View view, List<Piece> pieces, TerrainGrid grid, Placement placement, int offset,
        ElementId textType, double textMm, FamilySymbol? cross, double crossMm, bool full,
        (List<(XYZ At, Element Text)> Labelled, List<Box> Taken, List<Box> Crosses) inView)
    {
        var (labelled, taken, crosses) = inView;
        var labels = new Labeller(doc, view, pieces, placement, textType, textMm, cross, crossMm, taken, crosses);
        var points = labels.Chain.Select(c => (IReadOnlyList<PointMm>)c.Tessellate().Select(placement.ToCsv).ToList()).ToList();
        LineLevelsResult r;
        try
        {
            r = LineLevels.Compute(grid, points, offset);
        }
        catch (TerrainGridException e)
        {
            // Not logged: the drawing says it, in the one label of a chain off the terrain (it has all its lines).
            labels.Text(labels.Chain[0].GetEndPoint(0) + view.UpDirection * labels.Away(3), e.Message, 0, VerticalTextAlignment.Bottom, null, pieces.Select(p => p.Line).ToArray());
            return;
        }
        labels.Vertices(r, full, labelled);
        labels.Between(r, full);
        if (full)
        {
            labels.Falls(r);
        }
    }

    // One chain's labels and crosses in a view, each marked with the lines it is at.
    private sealed class Labeller
    {
        private readonly Document _doc;
        private readonly View _view;
        private readonly List<Piece> _pieces;
        private readonly Placement _placement;
        private readonly ElementId _textType;
        private readonly double _textMm;
        private readonly FamilySymbol? _cross;
        private readonly int _scale;
        private readonly double _crossMm;
        private readonly List<Box> _taken;
        private readonly List<Box> _crosses;

        public Labeller(Document doc, View view, List<Piece> pieces, Placement placement, ElementId textType, double textMm, FamilySymbol? cross,
            double crossMm, List<Box> taken, List<Box> crosses)
        {
            (_doc, _view, _pieces, _placement, _textType, _textMm, _cross, _crossMm, _taken, _crosses) =
                (doc, view, pieces, placement, textType, textMm, cross, crossMm, taken, crosses);
            Chain = pieces.Select(p => p.Curve).ToList();
            _scale = view.Scale;
        }

        public List<Curve> Chain { get; }

        // Moved clear of the texts and crosses in the view so far (LineLabels.Place), and counted among them; its point's
        // $cross counts only after it, so it never moves the text from where it was drawn.
        public Element Text(XYZ at, string text, double rotation, VerticalTextAlignment vertical, Box? cross, params string[] lines)
        {
            var (x, y) = OnPaper(_view, at);
            var (px, py, box) = LineLabels.Place(x, y, _textMm, text, Angles.ToDegrees(rotation), vertical == VerticalTextAlignment.Bottom, _taken, cross,
                _crosses);
            _taken.Add(box);
            if (cross is { } c)
            {
                _taken.Add(c);
                _crosses.Add(c);
            }
            at += _view.RightDirection * Paper(px - x) + _view.UpDirection * Paper(py - y);
            var note = TerrainLines.Text(_doc, _view, at, text, rotation, _textType, vertical);
            ProjectStore.MarkLines(note, lines);
            return note;
        }

        // The cross at $at on paper, if there is one: its text's $cross.
        private Box? CrossBox(XYZ at)
        {
            if (_cross is null)
            {
                return null;
            }
            var (x, y) = OnPaper(_view, at);
            return LineLabels.CrossBox(x, y, _crossMm);
        }

        private void Cross(XYZ at, params string[] lines)
        {
            if (TerrainLines.Cross(_doc, _view, at, _cross) is { } made)
            {
                ProjectStore.MarkLines(made, lines);
            }
        }

        // The distances suit a 3 mm text: they grow and shrink with the text, whatever its default size.
        private const double SetForMm = 3;

        public double Away(double mm) => Paper(Scaled(mm));

        private double Scaled(double mm) => mm * _textMm / SetForMm;

        private double CrossMm => _cross is null ? 0 : _crossMm;

        private double Paper(double mm) => Units.FeetFromMm(mm * _scale);

        // Set off along the outside of the corner, or past an end.
        public void Vertices(LineLevelsResult r, bool full, List<(XYZ At, Element Text)> labelled)
        {
            for (var i = 0; i < r.Vertices.Count; i++)
            {
                var v = r.Vertices[i];
                var at = _placement.Point(v.X, v.Y, Chain[0].GetEndPoint(0).Z);
                var lines = LineLabels.PiecesAt(r, i).Select(k => _pieces[k].Line).ToArray();
                // Labelled already by another chain meeting here: that label holds this chain's lines too.
                if (labelled.FirstOrDefault(l => Units.Flat(l.At, at) < Units.FeetFromMm(Tolerances.SameLabelMm)) is { Text: { } shared })
                {
                    ProjectStore.MarkLines(shared, ProjectStore.LinesOf(shared).Concat(lines).Distinct());
                    continue;
                }
                var text = LineLabels.Level(r, v, full);
                (double X, double Y)? outgoing = i < Chain.Count ? Along(Tangent(Chain[i], 0)) : null;
                var away = LineLabels.Outward(outgoing, Back(r, i));
                var mm = LineLabels.Clear(text, _textMm, CrossMm, away.X, away.Y, Scaled(5));
                labelled.Add((at, Text(at + FromPaper(away) * Paper(mm), text, 0, VerticalTextAlignment.Middle, CrossBox(at), lines)));
                Cross(at, lines);
            }
        }

        // From vertex $i back along the piece before it, round from the last on a closed chain; null at an open start.
        private (double X, double Y)? Back(LineLevelsResult r, int i)
        {
            if (i > 0)
            {
                return Along(-Tangent(Chain[i - 1], 1));
            }
            return r.Closed ? Along(-Tangent(Chain[^1], 1)) : null;
        }

        // A model direction in the view's plane as a direction on paper, and back.
        private (double X, double Y) Along(XYZ v) => (v.DotProduct(_view.RightDirection), v.DotProduct(_view.UpDirection));

        private XYZ FromPaper((double X, double Y) d) => _view.RightDirection * d.X + _view.UpDirection * d.Y;

        public void Between(LineLevelsResult r, bool full)
        {
            foreach (var p in LineLabels.Between(r, full))
            {
                var at = _placement.Point(p.X, p.Y, Chain[0].GetEndPoint(0).Z);
                var line = _pieces[LineLabels.PieceAt(r, p.Distance)].Line;
                var text = LineLabels.Level(r, p, full);
                Text(at + _view.UpDirection * Paper(LineLabels.Above(text, _textMm, CrossMm, Scaled(2))), text, 0, VerticalTextAlignment.Bottom, CrossBox(at), line);
                Cross(at, line);
            }
        }

        // The text turns with the piece (LineLabels.Reading); the arrow (LineLabels.Fall) follows.
        public void Falls(LineLevelsResult r)
        {
            foreach (var f in r.Falls)
            {
                var curve = Chain[f.Piece];
                var (tx, ty) = Along(Tangent(curve, 0.5));
                var (degrees, forward, above) = LineLabels.Reading(tx, ty);
                var text = LineLabels.Fall(r, f.Piece, forward);
                if (!LineLabels.Fits(text, _textMm, Units.MmFromFeet(curve.Length) / _scale))
                {
                    continue;
                }
                Text(curve.Evaluate(0.5, true) + FromPaper(above) * Away(1), text, Angles.ToRadians(degrees), VerticalTextAlignment.Bottom, null, _pieces[f.Piece].Line);
            }
        }
    }

    private static TextNote Text(Document doc, View view, XYZ at, string text, double rotation, ElementId type, VerticalTextAlignment vertical)
    {
        var options = new TextNoteOptions(type)
        {
            HorizontalAlignment = HorizontalTextAlignment.Center,
            VerticalAlignment = vertical,
            Rotation = rotation,
        };
        var note = TextNote.Create(doc, view.Id, at, text, options);
        ProjectStore.Mark(note, LabelRole);
        return note;
    }

    // None if the symbol isn't loaded.
    private static FamilyInstance? Cross(Document doc, View view, XYZ at, FamilySymbol? symbol)
    {
        if (symbol is null)
        {
            return null;
        }
        var cross = doc.Create.NewFamilyInstance(at, symbol, view);
        ProjectStore.Mark(cross, LabelRole);
        return cross;
    }

    // $t normalized (0 start, 1 end); flat on the plan.
    private static XYZ Tangent(Curve c, double t)
    {
        var d = c.ComputeDerivatives(t, true).BasisX;
        return new XYZ(d.X, d.Y, 0).Normalize();
    }

    // Curve turned to run the chain's way; Line: the UniqueId of the line it is of.
    private readonly record struct Piece(Curve Curve, string Line);

    private static List<List<Piece>> Chains(List<CurveElement> lines)
    {
        var ends = lines.Select(l => (Units.MmOf(l.GeometryCurve.GetEndPoint(0)), Units.MmOf(l.GeometryCurve.GetEndPoint(1)))).ToList();
        return LineChains.Join(ends, Tolerances.LineEndsMm)
            .Select(chain => chain.Select(p => new Piece(p.Reversed ? lines[p.Line].GeometryCurve.CreateReversed() : lines[p.Line].GeometryCurve,
                lines[p.Line].UniqueId)).ToList())
            .ToList();
    }
}
