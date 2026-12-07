using System.Globalization;
using Jega.Core.Resources;
using Layer = Jega.Core.SiteplanLayers;

namespace Jega.Core;

/// <summary>The site plan as DXF R12 for Revit: 1:1 in mm, 0,0 at the project's origin (or the address point), true north
/// up or turned by $turnDeg; texts sized for A3 at the plan's scale, in its language; layer names in none.</summary>
public static partial class SiteplanDxf
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // The layers' colours, the plot scales, the lot's share of the window and the setback line: Config.Siteplan.

    /// <summary>Always drawn, whatever HiddenLayers says: the lot (LotOutline tells an exploded plan by it), the frame, the
    /// texts (legend, title, notes, parcel numbers) and the origin (the key to the notes' coordinates).</summary>
    public static readonly string[] FixedLayers = [Layer.Lot, Layer.Frame, Layer.Text, Layer.Origin];

    // GeoDanmark's Vejkant types drawn on STI; Kørevej, Internvej and Cykelsti langs vej stay on VEJKANT.
    private static readonly string[] PathTypes = ["Sti, diverse", "Hovedsti"];

    /// <summary>Which roofs get a level: buildings of at least $MinAreaM2, ridge / eaves or the ridge alone, and one with
    /// no clear place left out ($SkipCrowded) or put on its building's middle anyway.</summary>
    public sealed record RoofLabels(double MinAreaM2, bool RidgeOnly, bool SkipCrowded)
    {
        /// <summary>The defaults: Config's least area, the ridge alone (ridge over eaves is cramped in a house at
        /// 1:2000), crowded ones left out.</summary>
        public static RoofLabels Default => new(Config.Current.Siteplan.RoofMinAreaM2, true, true);
    }

    // The paper window (mm, half width and height on A3 landscape), which the texts' sizes are set by.
    private static readonly (double W, double H) WindowMm = (190, 125);

    /// <summary>The plan's title, language, setback (null = Config's), hidden layers, roof levels, 0,0 (null = the address
    /// point) and turn to Project North (counter-clockwise); FitTurnDeg: the frame holds the lot turned this much too.</summary>
    public sealed record Look(string Address, CultureInfo Language, double? SetbackM = null, IReadOnlyCollection<string>? HiddenLayers = null,
        RoofLabels? RoofLabels = null, PointM? Origin = null, double TurnDeg = 0, double FitTurnDeg = 0)
    {
        /// <summary>The plan the project's settings $o ask for, so Load from Address, the redraw and Export draw the same
        /// one; the margin and the paper's turn are the caller's.</summary>
        public static Look Of(ProjectOptions o, string address, CultureInfo language, PointM? origin, double turnDeg = 0,
            double fitTurnDeg = 0) =>
            new(address, language, o.SetbackM, o.HiddenLayerList, o.RoofLabels, origin, turnDeg, fitTurnDeg);
    }

    /// <summary>What Write draws besides the site: the terrain for the spot elevations (null = none), the window $Box
    /// (UTM32, m; SiteContext.Window) and the Look.</summary>
    public sealed record Request(Dtm? Dtm, (double X1, double Y1, double X2, double Y2) Box, Look Look);

    /// <summary>The plan of $site (FetchedUtc is the credit's date; null = today), and the layers left out because their
    /// drawing failed (SiteplanLayers names); the lot, frame, texts and notes can't be.</summary>
    public static (string Dxf, IReadOnlyList<string> SkippedLayers) Write(SiteContext site, Request request)
    {
        var d = Draw(site, request);
        return (d.Finish(), d.Skipped);
    }

    /// <summary>A text as the DXF has it: middle (or $Left end) and height $H in mm from its 0,0, $Rot in degrees
    /// counter-clockwise.</summary>
    public sealed record PlanText(double X, double Y, double H, string S, double Rot, bool Left);

    /// <summary>The texts Write puts in the DXF, without writing it.</summary>
    public static IReadOnlyList<PlanText> Texts(SiteContext site, Request request)
    {
        var d = Draw(site, request);
        d.LeaveOutHidden();
        return d.Written;
    }

    private static Drawing Draw(SiteContext site, Request request)
    {
        // The order matters: lines and point symbols first, then the texts most important first, each clear of the
        // symbols and the texts before it (the own lot's label last: it gives way to all), then what lies outside the
        // plan. A failing optional step (Step) leaves only its layer out.
        var d = new Drawing(site, request);
        d.Lots();
        d.Step(Layer.Buildings, d.Buildings);
        d.Step(Layer.RoadEdges, d.RoadEdges);
        d.Step(Layer.Water, d.Water);
        d.Step(Layer.Setback, d.SetbackLine);
        d.Step(Layer.Hedges, d.Hedges);
        d.Step(Layer.Trees, d.Trees);
        d.Step(Layer.Manholes, d.Manholes);
        d.Step(Layer.Gullies, d.Gullies);
        d.Step(Layer.RoofLevels, d.Roofs);
        d.Step(Layer.Levels, d.SpotElevations);
        d.Step(Layer.StreetNames, d.StreetNames);
        d.Step(Layer.HouseNumbers, d.HouseNumbers);
        d.Step(Layer.Manholes, d.CoverLevels);
        d.OwnLotLabel();
        d.FrameAndNorthArrow();
        d.Notes();
        d.Layout();
        d.Legend();
        d.ScaleBar();
        d.Step(Layer.BuildingNumbers, d.NumberKey);
        d.WriteNotes();
        return d;
    }

    // Write's drawing as it is made: what it is drawn from, the lines and texts so far, and what one step leaves for a
    // later one.
    private sealed partial class Drawing
    {
        // As drawn: turned, when the drawing is; its lots, buildings and roads never null (ForDrawing).
        private readonly SiteContext site;
        private readonly Dtm? dtm;
        private readonly (double X1, double Y1, double X2, double Y2) box;
        private readonly string address;
        private readonly CultureInfo language;

        private readonly RoofLabels roofLook;
        private readonly SiteplanLook look;
        private readonly double setbackM;
        private readonly HashSet<string> hidden;
        private readonly Feature? ownLot;
        private readonly List<PointM>? own;
        private readonly bool apart;
        private readonly double ox;
        private readonly double oy;
        private readonly int scale;
        // The turn (degrees, counter-clockwise about 0,0) everything was given before the drawing, and what stays
        // unturned: the address point as the notes give it (UTM32) and the own lot as the height model sees it.
        private readonly double turn;
        private readonly double geoX;
        private readonly double geoY;
        private readonly Feature? ownLotGeo;

        private List<(List<PointM> Pts, string Layer, bool Closed)> lines = [];
        private List<(double X, double Y, double H, string S, string Layer, double Rot, bool Left)> texts = [];
        // The boxes the point symbols take (covers, gullies, trees): every text keeps clear of them.
        private List<(double X1, double Y1, double X2, double Y2)> marks = [];
        // How much each layer got on the plan (not the legend): the legend's rows and the notes follow it.
        private readonly Dictionary<string, int> drawn = [];
        private readonly List<string> skipped = [];

        // Left by one step for a later one.
        private readonly List<List<PointM>> ownBuildings = [];

        public Drawing(SiteContext s, Request r)
        {
            s = s.ForDrawing();
            var l = r.Look;
            (dtm, box, address, language) = (r.Dtm, r.Box, l.Address, l.Language);
            roofLook = l.RoofLabels ?? RoofLabels.Default;
            look = Config.Current.Siteplan;
            setbackM = l.SetbackM ?? look.SetbackM;
            hidden = (l.HiddenLayers ?? []).Except(FixedLayers).ToHashSet();
            // The drawing's 0,0: the project's origin, or the address point (UTM32, m). An origin apart from the address
            // point has its own layer; at it, the drawing is the one without an origin, so NULPUNKT is left out (not in
            // the layer table either).
            apart = l.Origin is { } o && (o.X, o.Y) != (s.X, s.Y);
            if (!apart)
            {
                hidden.Add(Layer.Origin);
            }
            (ox, oy) = l.Origin ?? new PointM(s.X, s.Y);
            (geoX, geoY) = (s.X, s.Y);
            ownLotGeo = s.OwnLot;
            turn = l.TurnDeg;
            // The margin the given window has round the lot (round the address point without a lot).
            var margin = ownLotGeo is null ? (box.X2 - box.X1) / 2 : box.X2 - ownLotGeo.Rings[0].Max(p => p.X);
            if (turn != 0)
            {
                // Everything turned about 0,0 before it is drawn (Turn), the address point with it; the window is the
                // turned lot's plus that margin.
                site = s.Turned(Turn);
                ownLot = site.OwnLot;
                box = SiteContext.Window(ownLot?.Rings[0], site.X, site.Y, margin);
            }
            else
            {
                site = s;
                ownLot = ownLotGeo;
            }
            // The frame big enough for the lot north up and turned $fitTurnDeg as well as as drawn, round the drawn
            // window's middle: drawn again for True or Project North, the plan keeps its frame and scale.
            if (ownLotGeo is { } lotGeo && (turn != 0 || l.FitTurnDeg != 0))
            {
                var (w, h) = (box.X2 - box.X1, box.Y2 - box.Y1);
                foreach (var deg in new[] { 0, l.FitTurnDeg })
                {
                    var ring = lotGeo.Rings[0].Select(p => Spin(p, deg, new(ox, oy))).ToList();
                    w = Math.Max(w, ring.Max(p => p.X) - ring.Min(p => p.X) + 2 * margin);
                    h = Math.Max(h, ring.Max(p => p.Y) - ring.Min(p => p.Y) + 2 * margin);
                }
                var (cx, cy) = ((box.X1 + box.X2) / 2, (box.Y1 + box.Y2) / 2);
                box = (cx - w / 2, cy - h / 2, cx + w / 2, cy + h / 2);
            }
            own = ownLot?.Rings[0];  // its outline; OnLot also leaves out its holes
            scale = Scale(this.box);
        }

        // $p turned $deg counter-clockwise about $c.
        private static PointM Spin(PointM p, double deg, PointM c)
        {
            var (s, co) = Math.SinCos(Angles.ToRadians(deg));
            var (dx, dy) = (p.X - c.X, p.Y - c.Y);
            return new(c.X + dx * co - dy * s, c.Y + dx * s + dy * co);
        }

        // A point as drawn (turned about 0,0), and back to where it is on the ground.
        private PointM Turn(PointM p) => Spin(p, turn, new(ox, oy));

        private PointM Geo(PointM p) => Spin(p, -turn, new(ox, oy));

        // The terrain at a point of the drawing: the height model lies true north up, so the turn is undone first.
        private double? Z(double px, double py) => dtm is null ? null : Geo(new(px, py)) is var g ? dtm.Elevation(g.X, g.Y) : null;

        // A text of the drawing in its language, with its values filled in by it (Drawing_* keys).
        private string T(string key, params object?[] args) => SiteText.Fill(language, key, args);

        private bool Shown(string layer) => !hidden.Contains(layer);

        private void Poly(List<PointM> pts, string layer, bool closed) => lines.Add((pts, layer, closed));

        private void Text(double tx, double ty, double h, string s, string layer = Layer.Text, double rot = 0, bool left = false) => texts.Add((tx, ty, h, s, layer, rot, left));

        // The layers left out because their step failed.
        public IReadOnlyList<string> Skipped => skipped;

        // One more thing drawn on $layer, on the plan.
        private void Drawn(string layer) => drawn[layer] = drawn.GetValueOrDefault(layer) + 1;

        private int DrawnOn(string layer) => drawn.GetValueOrDefault(layer);

        // A symbol's box on the plan: texts keep clear of it.
        private void Mark(double cx, double cy, double half) => marks.Add((cx - half, cy - half, cx + half, cy + half));

        // Whether a text would stand clear of every symbol and of the texts so far ($among: of these instead), with $pad
        // round it.
        private bool Clear((double X, double Y, double H, string S, string Layer, double Rot, bool Left) t, double pad,
            IEnumerable<(double X, double Y, double H, string S, string Layer, double Rot, bool Left)>? among = null)
        {
            var b = Bounds(t, pad);
            return !marks.Any(m => Overlap(m, b)) && !(among ?? texts).Any(o => Overlap(Bounds(o, 0), b));
        }

        // The first of Label's $spots (best first) whose every line stands clear (Clear), or null.
        private Label.Block? FirstClear(IEnumerable<Label.Block> spots, string layer, double pad,
            IEnumerable<(double X, double Y, double H, string S, string Layer, double Rot, bool Left)>? among = null) =>
            spots.FirstOrDefault(b => b.Placed().All(p => Clear((p.X, p.Y, b.Height, p.Text, layer, b.AngleDeg, false), pad, among)));

        private void Put(Label.Block block, string layer)
        {
            foreach (var p in block.Placed())
            {
                Text(p.X, p.Y, block.Height, p.Text, layer, block.AngleDeg);
            }
        }

        // The share of the texts in buildings Label.Even must fit at the height it picks.
        private const double EvenShare = 0.9;

        private bool InBox(double px, double py) => px >= box.X1 && px <= box.X2 && py >= box.Y1 && py <= box.Y2;

        // The first of $candidates (best first) that stands clear, added to the texts; false if none does.
        private bool Place(IEnumerable<(double X, double Y, double H, string S, string Layer, double Rot, bool Left)> candidates, double pad)
        {
            foreach (var t in candidates)
            {
                if (Clear(t, pad))
                {
                    texts.Add(t);
                    return true;
                }
            }
            return false;
        }

        // One optional layer's step: if it fails, what it drew is taken back, the layer is named in Skipped and the
        // drawing goes on. The lot, the frame and the notes don't go through here: without them there is no plan.
        public void Step(string layer, Action draw)
        {
            var (l, t, m) = (lines.Count, texts.Count, marks.Count);
            var before = new Dictionary<string, int>(drawn);
            try
            {
                draw();
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                Log.Fault("layer skipped: " + layer, e);
                lines.RemoveRange(l, lines.Count - l);
                texts.RemoveRange(t, texts.Count - t);
                marks.RemoveRange(m, marks.Count - m);
                drawn.Clear();
                foreach (var (k, v) in before)
                {
                    drawn[k] = v;
                }
                if (!skipped.Contains(layer))
                {
                    skipped.Add(layer);
                }
            }
        }

        private bool OnLot(double px, double py) => ownLot is not null && Geometry.Inside(ownLot.Rings, px, py);

        private double P(double paperMm) => paperMm * scale / 1000;  // paper millimetres → metres on the ground

        // The lots in the window: the own lot and the neighbours' boundaries, the boundary lengths, the parcel numbers.
        public void Lots()
        {
            foreach (var lot in site.Lots!)
            {
                var mine = lot == ownLot;
                foreach (var ring in lot.Rings)
                {
                    if (Geometry.ClipRing(ring, box) is not { Count: > 0 } c)
                    {
                        continue;
                    }
                    // A neighbour's boundary without the stretches it shares with the own lot: Revit ignores the DXF's
                    // order, so the grey would otherwise be drawn over the red.
                    if (mine || ownLot is null || Geometry.Unshared(c, ownLot.Rings, Tolerances.SharedEdgeMm / 1000) is not { } parts)
                    {
                        Poly(c, mine ? Layer.Lot : Layer.Neighbours, true);
                    }
                    else
                    {
                        parts.ForEach(p => Poly(p, Layer.Neighbours, false));
                    }
                }
                if (mine && Shown(Layer.Lengths))
                {
                    LotDimensions(lot.Rings[0], box, P, language, (tx, ty, h, s, layer, rot) => Text(tx, ty, h, s, layer, rot));
                }
                // The label in the visible part, fitted by Label: level, or along a road parcel (Label.Strip); no room:
                // at Geometry.LabelPoint. The own lot's waits until its buildings are known.
                if (Geometry.ClipRing(lot.Rings[0], box) is { Count: > 0 } visible)
                {
                    var (cx, cy) = Geometry.LabelPoint([.. visible, visible[0]]);
                    var number = lot.LotNumber;
                    if (mine)
                    {
                        ownLabel = (cx, cy, T(nameof(Strings.Drawing_ParcelArea), number, lot.RegisteredAreaM2 ?? 0), visible);
                    }
                    else if (Label.Spots(visible, [number], P(1.4), along: Label.Strip(visible)).FirstOrDefault() is { } spot)
                    {
                        Text(spot.X, spot.Y, P(1.4), number, rot: spot.AngleDeg);
                    }
                    else
                    {
                        Text(cx, cy, P(1.4), number);
                    }
                }
            }
        }

        // The buildings, on the lot or around it.
        public void Buildings()
        {
            foreach (var b in site.Buildings!)
            {
                var onLot = ownLot is not null && Geometry.OnLot(b.Rings[0], ownLot.Rings);
                foreach (var ring in b.Rings)
                {
                    if (Geometry.ClipRing(ring, box) is { Count: > 0 } c)
                    {
                        Poly(c, onLot ? Layer.Buildings : Layer.NeighbourBuildings, true);
                        Drawn(onLot ? Layer.Buildings : Layer.NeighbourBuildings);
                    }
                }
                if (onLot)
                {
                    ownBuildings.Add(b.Rings[0]);
                }
            }
        }

        // GeoDanmark's hedges and fences: lines on HEGN, cut to the window.
        public void Hedges()
        {
            foreach (var piece in ((Shown(Layer.Hedges) ? site.Hedges : null) ?? []).SelectMany(h => h.Rings).SelectMany(l => Geometry.ClipLine(l, box)))
            {
                Poly(piece, Layer.Hedges, false);
                Drawn(Layer.Hedges);
            }
        }

        // GeoDanmark's trees: a tree seen from the air is a circle (2 mm on paper) with a dot, marked so texts keep
        // clear; a tree group or wood its outline, both on TRAEER.
        public void Trees()
        {
            if (!Shown(Layer.Trees))
            {
                return;
            }
            foreach (var (px, py) in (site.Trees ?? []).Where(f => f.Rings.Count > 0 && f.Rings[0].Count > 0).Select(f => f.Rings[0][0]))
            {
                if (!InBox(px, py))
                {
                    continue;
                }
                TreeSymbol(px, py);
                Drawn(Layer.Trees);
            }
            foreach (var ring in (site.TreeGroups ?? []).SelectMany(g => g.Rings))
            {
                if (ring.Count > 3 && Geometry.ClipRing(ring, box) is { Count: > 0 } c)
                {
                    Poly(c, Layer.Trees, true);
                    Drawn(Layer.Trees);
                }
            }
        }

        private void TreeSymbol(double cx, double cy)
        {
            var r = P(1.0);
            Poly(Ring12(cx, cy, r), Layer.Trees, true);
            var d = P(0.3);
            Poly([new(cx - d, cy), new(cx + d, cy)], Layer.Trees, false);
            Poly([new(cx, cy - d), new(cx, cy + d)], Layer.Trees, false);
            Mark(cx, cy, r);
        }

        // No point repeated at a line's end: a zero-length last segment makes Revit lose the side next to it. Revit's
        // import shows the DXF's DASHED solid, so Jega gives the layer a dashed line pattern (AddressCommand).
        public void SetbackLine()
        {
            if (own is not null && setbackM > 0 && Shown(Layer.Setback))
            {
                foreach (var piece in Geometry.Setback(own, setbackM).SelectMany(s => Geometry.ClipLine(s, box)))
                {
                    Poly(piece, Layer.Setback, false);
                    Drawn(Layer.Setback);
                }
            }
        }

        // Road edges, the paths' on their own layer (GeoDanmark's Vejkant type; a cycle track along a road stays a road's).
        public void RoadEdges()
        {
            foreach (var road in site.Roads!)
            {
                var path = PathTypes.Contains(road.Props.GetValueOrDefault("type", ""));
                foreach (var line in road.Rings)
                {
                    foreach (var piece in Geometry.ClipLine(line, box))
                    {
                        Poly(piece, path ? Layer.PathEdges : Layer.RoadEdges, false);
                        Drawn(path ? Layer.PathEdges : Layer.RoadEdges);
                    }
                }
            }
        }

        // Water: a lake's or basin's outline is a closed ring, a stream or ditch a line.
        public void Water()
        {
            foreach (var line in ((Shown(Layer.Water) ? site.Water : null) ?? []).SelectMany(w => w.Rings))
            {
                if (line.Count > 3 && line[0] == line[^1])
                {
                    if (Geometry.ClipRing(line, box) is { Count: > 0 } c)
                    {
                        Poly(c, Layer.Water, true);
                        Drawn(Layer.Water);
                    }
                }
                else
                {
                    foreach (var piece in Geometry.ClipLine(line, box))
                    {
                        Poly(piece, Layer.Water, false);
                        Drawn(Layer.Water);
                    }
                }
            }
        }

        // GeoDanmark's manhole covers and road gullies in the window: a cover is a small circle (1.6 mm on paper), a gully
        // a small square (1.2 mm), each marked so texts keep clear of it; its level (from GeoDanmark's 3D point; a point
        // without "z" gets the symbol alone) is placed later, after the more important texts (CoverLevels).
        public void Manholes() => Points(Shown(Layer.Manholes) ? site.Manholes : null, Layer.Manholes, Circle);

        public void Gullies() => Points(Shown(Layer.Gullies) ? site.Gullies : null, Layer.Gullies, Square);

        // A circle of 1.6 mm on paper as a closed polyline (R12 has CIRCLE, but a polyline keeps the layer's look in
        // every reader and in the legend's sample).
        private void Circle(double cx, double cy, string layer)
        {
            var r = P(0.8);
            Poly(Ring12(cx, cy, r), layer, true);
            Mark(cx, cy, r);
        }

        private void Square(double cx, double cy, string layer)
        {
            var d = P(0.6);
            Poly(Rect(cx - d, cy - d, cx + d, cy + d), layer, true);
            Mark(cx, cy, d);
        }

        // A circle as 12 points, and a rectangle from its lower left corner, counter-clockwise; both open (Poly closes).
        private static List<PointM> Ring12(double cx, double cy, double r) =>
            [.. Enumerable.Range(0, 12).Select(i => new PointM(cx + r * Math.Cos(i * Math.PI / 6), cy + r * Math.Sin(i * Math.PI / 6)))];

        private static List<PointM> Rect(double x1, double y1, double x2, double y2) => [new(x1, y1), new(x2, y1), new(x2, y2), new(x1, y2)];

        // The points of one layer in the window: their symbols now, their levels kept for CoverLevels.
        private void Points(List<Feature>? points, string layer, Action<double, double, string> symbol)
        {
            foreach (var (px, py, feature) in (points ?? []).Where(f => f.Rings.Count > 0 && f.Rings[0].Count > 0)
                         .Select(f => (f.Rings[0][0].X, f.Rings[0][0].Y, f)))
            {
                if (!InBox(px, py))
                {
                    continue;
                }
                symbol(px, py, layer);
                Drawn(layer);
                if (double.TryParse(feature.Props.GetValueOrDefault("z"), NumberStyles.Float, Inv, out var z))
                {
                    pointLevels.Add((px, py, layer, Core.Shown.TwoDecimals(z).ToString("N2", language)));
                }
            }
        }

        // The layers left out that weren't skipped above (the neighbours' boundaries, the buildings, the road and path edges,
        // the cross): taken out here. Then the own lot last, on top of the neighbours' boundaries that share its edges.
        public string Finish()
        {
            LeaveOutHidden();
            lines = [.. lines.Where(l => l.Layer != Layer.Lot), .. lines.Where(l => l.Layer == Layer.Lot)];
            return DxfFile.Write(lines, texts, ox, oy, (P(look.SetbackDashMm), P(look.SetbackGapMm)), hidden);
        }

        public void LeaveOutHidden()
        {
            lines = [.. lines.Where(l => Shown(l.Layer))];
            texts = [.. texts.Where(t => Shown(t.Layer))];
        }

        // After LeaveOutHidden: the texts in the DXF's mm, as DxfFile writes them.
        public IReadOnlyList<PlanText> Written =>
            [.. texts.Select(t => new PlanText(DxfFile.Mm(t.X, ox), DxfFile.Mm(t.Y, oy), DxfFile.Mm(t.H, 0), t.S, t.Rot, t.Left))];
    }

    // The smallest plot scale at which the frame (lot + margin) itself fits the A3 window, not a share of it: else a lot
    // just too big for 1:2000 gets 1:5000 and huge texts. The largest when none fits (a lot up to about 3.5 km across).
    private static int Scale((double X1, double Y1, double X2, double Y2) box)
    {
        var (w, h) = (box.X2 - box.X1, box.Y2 - box.Y1);
        var scales = Config.Current.Siteplan.Scales;
        return scales.Where(s => w <= 2 * WindowMm.W * s / 1000 && h <= 2 * WindowMm.H * s / 1000)
            .DefaultIfEmpty(scales[^1]).First();
    }

    // A text's width per character, as a share of its height (Label's, so a placed text stays inside).
    private const double CharWidth = Label.CharWidth;

    // A text of the drawing's box (m), grown by $pad on every side (Label.Bounds).
    private static (double X1, double Y1, double X2, double Y2) Bounds((double X, double Y, double H, string S, string Layer, double Rot, bool Left) t, double pad) =>
        Label.Bounds(t.X, t.Y, t.H, t.S, t.Rot, t.Left, pad);

    private static bool Overlap((double X1, double Y1, double X2, double Y2) a, (double X1, double Y1, double X2, double Y2) b) => Label.Overlap(a, b);

    // The boundary lengths (SKELMAAL): each boundary's length along it, just outside the lot, never upside down; under 8 mm on paper or
    // outside the window skipped.
    private static void LotDimensions(List<PointM> ring, (double X1, double Y1, double X2, double Y2) box, Func<double, double> p,
        CultureInfo language, Action<double, double, double, string, string, double> text)
    {
        var side = Geometry.Area(ring) > 0 ? 1 : -1;  // counter-clockwise: the inside is on the left
        for (var i = 0; i + 1 < ring.Count; i++)
        {
            var (a, b) = (ring[i], ring[i + 1]);
            var len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
            var (mx, my) = ((a.X + b.X) / 2, (a.Y + b.Y) / 2);
            if (len < p(8) || mx < box.X1 || mx > box.X2 || my < box.Y1 || my > box.Y2)
            {
                continue;
            }
            var (nx, ny) = (-(b.Y - a.Y) / len * side, (b.X - a.X) / len * side);  // into the lot
            var angle = Label.Upright(Angles.ToDegrees(Math.Atan2(b.Y - a.Y, b.X - a.X)));
            text(mx - nx * p(1.4), my - ny * p(1.4), p(1.4), len.ToString("N2", language), Layer.Lengths, angle);
        }
    }
}

// Plane geometry (Geometry) and fitting text into shapes (Label): Util.
