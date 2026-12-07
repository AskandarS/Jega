using System.Globalization;
using Jega.Core.Resources;
using Layer = Jega.Core.SiteplanLayers;

namespace Jega.Core;

public static partial class SiteplanDxf
{
    private sealed partial class Drawing
    {
        private List<(string S, double PaperMm)> notes = [];
        private double left;
        private double row;
        private SheetLayout? layout;

        // A point of the sheet (paper mm from the frame's bottom left) on the drawing.
        private double X(double mm) => box.X1 + P(mm);

        private double Y(double mm) => box.Y1 + P(mm);

        // The own buildings' BBR numbers by outer ring, when at least two have one (one building can't be mistaken).
        // Only in the key by the scale bar (NumberKey), so the plan's texts stay the roofs'.
        private Dictionary<List<PointM>, string>? numberOf;
        private Dictionary<List<PointM>, string> NumberOf => numberOf ??= Numbers();

        private Dictionary<List<PointM>, string> Numbers()
        {
            if (!Shown(Layer.BuildingNumbers))
            {
                return [];
            }
            var numbered = site.Buildings!
                .Where(b => b.Props.GetValueOrDefault(BbrBuildingNumbers.Key) is { Length: > 0 } && ownLot is not null && Geometry.OnLot(b.Rings[0], ownLot.Rings))
                .GroupBy(b => b.Rings[0]).ToDictionary(g => g.Key, g => g.First().Props[BbrBuildingNumbers.Key]);
            return numbered.Count >= 2 ? numbered : [];
        }

        // Frame, the cross at 0,0 (4 mm on paper) and the address point's (2 mm) when apart from it, north arrow (12 mm)
        // in the top right corner.
        public void FrameAndNorthArrow()
        {
            Box(box.X1, box.Y1, box.X2, box.Y2);
            bool Inside(double px, double py) => px > box.X1 && px < box.X2 && py > box.Y1 && py < box.Y2;
            if (Inside(ox, oy))
            {
                Cross(ox, oy, apart ? Layer.Origin : Layer.AddressPoint);
            }
            if (apart && Inside(site.X, site.Y))
            {
                Cross(site.X, site.Y, Layer.AddressPoint);
            }
            var (ax, ay) = (box.X2 - P(12), box.Y2 - P(22));
            // The arrow points to true north: straight up, or turned with the drawing, its N read upright.
            PointM A(double dx, double dy) => Spin(new(ax + dx, ay + dy), turn, new(ax, ay));
            Poly([A(-P(3), 0), A(0, P(12)), A(P(3), 0)], Layer.Frame, true);
            var n = A(0, P(14));
            Text(n.X, n.Y, P(4.0), "N", Layer.Frame, Label.Upright(turn));
        }

        // A cross on $layer, on the plan and in the legend: 4 mm on paper at the drawing's 0,0, 2 mm at the address
        // point apart from it.
        private void Cross(double cx, double cy, string layer)
        {
            var c2 = P((apart && layer == Layer.AddressPoint ? 2.0 : 4.0) / 2);
            Poly([new(cx - c2, cy), new(cx + c2, cy)], layer, false);
            Poly([new(cx, cy - c2), new(cx, cy + c2)], layer, false);
        }

        // Left-aligned on the frame's left edge, as a long line centred runs out past the frame; placed by Layout and
        // written last (WriteNotes).
        public void Notes()
        {
            var z0 = Z(site.X, site.Y);
            notes = new List<(string S, double PaperMm)>
            {
                (T(nameof(Strings.Drawing_Title), address), 4.0),
                (OriginNote(), 2.0),
                (CreditNote(), 2.0),
            };
            if (turn != 0)
            {
                // The turn as -180 to 180: "turned -12°" reads better than "348°" for a project turned a little clockwise.
                Note(T(nameof(Strings.Drawing_Turned), Math.IEEERemainder(turn, 360)));
            }
            TerrainNotes(z0);
            LayerNotes();
            LotAreaNote();
        }

        private void Note(string s) => notes.Add((s, 2.0));

        private string OriginNote() =>
            apart ? T(nameof(Strings.Drawing_OriginProject), ox, oy, geoX, geoY) : T(nameof(Strings.Drawing_OriginAddress), geoX, geoY);

        private string CreditNote()
        {
            var credit = T(nameof(Strings.Drawing_Credit), site.FetchedUtc?.ToLocalTime() ?? DateTime.Now);
            return credit + (NumberOf.Count > 0 ? " " + T(nameof(Strings.Drawing_CreditBbr)) : "");
        }

        // The lot's lowest and highest as well as the address point's level ($z0): that point often lies inside the
        // house, where the height model only interpolates.
        private void TerrainNotes(double? z0)
        {
            if (dtm is not null && ownLotGeo is not null && BuildingHeights.LotRange(dtm, ownLotGeo.Rings) is var (low, high))
            {
                // The difference of the two as written (rounded as N2 rounds them), so it adds up on the drawing.
                static double Written(double v) => double.Parse(v.ToString("F2", Inv), Inv);
                Note(T(nameof(Strings.Drawing_TerrainLot), low, high, Written(high) - Written(low)));
            }
            if (z0 is { } zz)
            {
                var inside = ownBuildings.Any(r => Geometry.Inside(r, site.X, site.Y));
                Note(T(inside ? nameof(Strings.Drawing_TerrainAddressInBuilding) : nameof(Strings.Drawing_TerrainAddress), zz));
            }
        }

        private void LayerNotes()
        {
            if (DrawnOn(Layer.RoofLevels) > 0)
            {
                Note(T(roofLook.RidgeOnly ? nameof(Strings.Drawing_NoteRoofRidge) : nameof(Strings.Drawing_NoteRoof)));
            }
            if (Shown(Layer.Buildings) || Shown(Layer.NeighbourBuildings))
            {
                Note(T(nameof(Strings.Drawing_Buildings)));
            }
            if (NumberOf.Count > 0)
            {
                Note(Key is null ? T(nameof(Strings.Drawing_NoteBuildingNumbersNoKey), NumberOf.Count) : T(nameof(Strings.Drawing_NoteBuildingNumbers)));
            }
            if (DrawnOn(Layer.Manholes) + DrawnOn(Layer.Gullies) > 0)
            {
                Note(T(nameof(Strings.Drawing_NoteManholes)));
            }
            switch (DrawnOn(Layer.HouseNumbers) > 0, DrawnOn(Layer.StreetNames) > 0)
            {
                case (true, true):
                    Note(T(nameof(Strings.Drawing_NoteAddresses)));
                    break;
                case (true, false):
                    Note(T(nameof(Strings.Drawing_NoteHouseNumbers)));
                    break;
                case (false, true):
                    Note(T(nameof(Strings.Drawing_NoteStreetNames)));
                    break;
            }
            if (DrawnOn(Layer.Trees) + DrawnOn(Layer.Hedges) > 0)
            {
                Note(T(nameof(Strings.Drawing_NoteVegetation)));
            }
        }

        // The lot's area twice: registered in Matriklen (the legal figure) and as drawn, so the map's inaccuracy shows.
        private void LotAreaNote()
        {
            if (own is null || ownLot!.RegisteredAreaM2 is not { } registered || registered is not > 0)
            {
                return;
            }
            var drawn = Geometry.Area(ownLot.Rings);
            var dev = (drawn - registered) / registered * 100;
            var inner = InnerParcels();
            var number = ownLot.LotNumber;
            Note(inner.Count switch
            {
                0 => T(nameof(Strings.Drawing_LotArea), number, registered, drawn, dev),
                1 => T(nameof(Strings.Drawing_LotAreaInnerOne), number, registered, drawn, dev, inner[0]),
                _ => T(nameof(Strings.Drawing_LotAreaInnerMany), number, registered, drawn, dev,
                    T(nameof(Strings.Drawing_ListAnd), string.Join(", ", inner.SkipLast(1)), inner[^1])),
            });
        }

        // The parcels in the lot's holes, by name, so the drawing says what's left out.
        private List<string> InnerParcels()
        {
            var inHoles = site.Lots!.Where(l => l != ownLot && Geometry.LotCentre(l.Rings[0]) is var c && Geometry.Inside(own!, c) && !OnLot(c.X, c.Y));
            return inHoles.Select(l => T(nameof(Strings.Drawing_ParcelArea), l.LotNumber, l.RegisteredAreaM2 ?? Geometry.Area(l.Rings))).ToList();
        }

        // The sheet cut into its boxes (SheetLayout) from what the legend, the miniature and the notes will hold, before
        // any of them is drawn.
        public void Layout()
        {
            var rows = LegendRows();
            var groups = rows.Select((r, i) => i == 0 || r.Group != rows[i - 1].Group).Count(g => g);
            // The legend's heading, its groups and rows as Legend steps down, and half a text under the last.
            var legendMm = 4 + 3 + 5 * groups + 4.5 * rows.Count + 2;
            double? keyMm = NumberOf.Count == 0 || own is null || Key is not { } plan ? null
                : 3 + 4 + (plan.Window.Y2 - plan.Window.Y1) * plan.Scale / P(1) + 5 + 3;
            layout = SheetLayout.Of((box.X2 - box.X1) / P(1), (box.Y2 - box.Y1) / P(1), legendMm, keyMm,
                [.. notes.Select(n => new SheetNote(n.S, n.PaperMm))]);
        }

        // Right of the frame, level with its top, in groups, each row a 12 mm sample and its text; left-aligned, so the
        // column lines up. In its box (Layout), so a larger margin takes the column along.
        public void Legend()
        {
            left = X(layout!.Legend.X1 + 3);
            row = Y(layout.Legend.Y2 - 4);
            Text(left, row, P(2.0), T(nameof(Strings.Drawing_Legend)), left: true);
            row -= P(3);
            string? group = null;
            foreach (var (g, kind, layer, sample, text, _) in LegendRows())
            {
                if (g != group)
                {
                    row -= P(5);
                    Text(left, row, P(1.8), g, left: true);
                    group = g;
                }
                row -= P(4.5);
                var mid = left + P(6);
                switch (kind)
                {
                    case "level":
                        var d = P(0.8);
                        Poly([new(left + d, row - d), new(left + 3 * d, row + d)], layer, false);
                        Poly([new(left + d, row + d), new(left + 3 * d, row - d)], layer, false);
                        Text(left + 4 * d + P(0.8), row, P(1.4), sample, layer, left: true);
                        break;
                    case "cross":
                        Cross(mid, row, layer);
                        break;
                    case "manhole":
                        Circle(left + P(1.6), row, layer);
                        Text(left + P(4.0), row, P(1.2), sample, layer, left: true);
                        break;
                    case "gully":
                        Square(left + P(1.6), row, layer);
                        Text(left + P(4.0), row, P(1.2), sample, layer, left: true);
                        break;
                    case "tree":
                        TreeSymbol(left + P(1.6), row);
                        Poly([new(left + P(5), row), new(left + P(12), row)], layer, false);
                        break;
                    case "text":
                        Text(mid, row, P(1.4), sample, layer);
                        break;
                    case "roof":
                        // As on the plan: the ridge over the eaves (the sample's two lines), or the ridge alone.
                        var roofLines = sample.Split('\n');
                        for (var i = 0; i < roofLines.Length; i++)
                        {
                            Text(mid, row + ((roofLines.Length - 1) / 2.0 - i) * Label.LineStep * roofHeight, roofHeight, roofLines[i], layer);
                        }
                        break;
                    default:
                        Poly([new(left, row), new(left + P(12), row)], layer, false);
                        break;
                }
                Text(left + P(16), row, P(2.0), text, left: true);
            }
        }

        // The legend's rows on this plan, in order.
        private List<(string Group, string Kind, string Layer, string Sample, string Text, bool Always)> LegendRows()
        {
            // Kind: how the sample is drawn ("text" as on the plan). Always: the plan's bones (lot, neighbours, lengths,
            // parcel numbers, buildings, road edges, crosses); the other rows only when something was drawn on the layer.
            var (boundaries, ownAndNeighbours, points) = (T(nameof(Strings.Drawing_GroupBoundaries)), T(nameof(Strings.Drawing_GroupBuildings)), T(nameof(Strings.Drawing_GroupPoints)));
            var (roadsGroup, vegetation) = (T(nameof(Strings.Drawing_GroupRoads)), T(nameof(Strings.Drawing_GroupVegetation)));
            var legend = new List<(string Group, string Kind, string Layer, string Sample, string Text, bool Always)>
            {
                (boundaries, "line", Layer.Lot, "", T(nameof(Strings.Drawing_RowLot)), true),
                (boundaries, "line", Layer.Neighbours, "", T(nameof(Strings.Drawing_RowNeighbourLots)), true),
                (boundaries, "line", Layer.Setback, "", T(nameof(Strings.Drawing_RowSetback), setbackM), false),
                (boundaries, "text", Layer.Lengths, 21.99.ToString("N2", language), T(nameof(Strings.Drawing_RowLengths)), true),
                (boundaries, "text", Layer.Text, ownLot?.LotNumber is { Length: > 0 } ownNumber ? ownNumber : "12a", T(nameof(Strings.Drawing_RowParcelNumber)), true),
                (ownAndNeighbours, "line", Layer.Buildings, "", T(nameof(Strings.Drawing_RowOwnBuildings)), true),
                (ownAndNeighbours, "line", Layer.NeighbourBuildings, "", T(nameof(Strings.Drawing_RowNeighbourBuildings)), true),
                (ownAndNeighbours, "text", Layer.HouseNumbers, "12", T(nameof(Strings.Drawing_RowHouseNumber)), false),
                (roadsGroup, "line", Layer.RoadEdges, "", T(nameof(Strings.Drawing_RowRoadEdge)), true),
                (roadsGroup, "line", Layer.PathEdges, "", T(nameof(Strings.Drawing_RowPath)), false),
                (roadsGroup, "text", Layer.StreetNames, streetSample ?? "", T(nameof(Strings.Drawing_RowStreetName)), false),
                (T(nameof(Strings.Drawing_GroupWater)), "line", Layer.Water, "", T(nameof(Strings.Drawing_RowWater)), false),
                (vegetation, "tree", Layer.Trees, "", T(nameof(Strings.Drawing_RowTrees)), false),
                (vegetation, "line", Layer.Hedges, "", T(nameof(Strings.Drawing_RowHedges)), false),
                (points, "level", Layer.Levels, 9.92.ToString("N2", language), T(nameof(Strings.Drawing_RowElevation)), false),
                (points, "manhole", Layer.Manholes, 2.27.ToString("N2", language), T(nameof(Strings.Drawing_RowManhole)), false),
                (points, "gully", Layer.Gullies, 2.15.ToString("N2", language), T(nameof(Strings.Drawing_RowGully)), false),
                roofLook.RidgeOnly
                    ? (points, "roof", Layer.RoofLevels, T(nameof(Strings.Drawing_RoofRidge), 14.37), T(nameof(Strings.Drawing_RowRoofRidge)), false)
                    : (points, "roof", Layer.RoofLevels, T(nameof(Strings.Drawing_RoofRidge), 14.37) + "\n" + T(nameof(Strings.Drawing_RoofRidge), 11.2),
                        T(nameof(Strings.Drawing_RowRoof)), false),
                (points, "cross", Layer.Origin, "", T(nameof(Strings.Drawing_RowOriginProject)), true),
                (points, "cross", Layer.AddressPoint, "", T(apart ? nameof(Strings.Drawing_RowAddressPoint)
                    : nameof(Strings.Drawing_RowOriginAddress)), true),
            };
            // Left out, or nothing of it on this plan.
            return [.. legend.Where(r => Shown(r.Layer) && (r.Always || DrawnOn(r.Layer) > 0))];
        }

        private void Box(double x1, double y1, double x2, double y2) => Poly(Rect(x1, y1, x2, y2), Layer.Frame, true);

        // A round length of about 50 mm on paper, a quarter hatched, a quarter open, a half hatched, in its box (kept
        // clear by Layout, not drawn: on a sheet of boxes a frame round it reads as one more).
        public void ScaleBar()
        {
            var s = layout!.Scale;
            var scaleTop = Y(s.Y2) - P(4);
            Text(left, scaleTop, P(2.0), T(nameof(Strings.Drawing_Scale), scale), left: true);
            var len = new[] { 1, 2, 5, 10, 20, 25, 50, 100, 200, 250, 500 }.Where(n => n <= P(50)).DefaultIfEmpty(1).Max();
            var (sx, sy, bh) = (left, scaleTop - P(10), P(2.0));
            foreach (var (f0, f1, filled) in new[] { (0.0, 0.25, true), (0.25, 0.5, false), (0.5, 1.0, true) })
            {
                Box(sx + f0 * len, sy, sx + f1 * len, sy + bh);
                for (var h = f0 * len + P(1); filled && h < f1 * len; h += P(1))
                {
                    Poly([new(sx + h, sy), new(sx + h, sy + bh)], Layer.Frame, false);
                }
            }
            foreach (var f in new[] { 0, 0.25, 0.5, 1.0 })
            {
                Text(sx + f * len, sy + bh + P(2.5), P(2.0), (f * len).ToString(language), Layer.Frame);
            }
            Text(sx + len + P(3), sy + bh / 2, P(2.0), "m", Layer.Frame, left: true);
        }

        // The miniature's part of the lot (as drawn, m) and its scale (m in the key per m on the plan), or null: no
        // miniature, the note alone (NoteBuildingNumbersNoKey). Worked out once, for Notes and NumberKey.
        private (bool Done, ((double X1, double Y1, double X2, double Y2) Window, double Scale)? Plan) key;
        private ((double X1, double Y1, double X2, double Y2) Window, double Scale)? Key => key.Done ? key.Plan : (key = (true, KeyPlan())).Plan;

        // The lot's box, or the numbered buildings' with a margin where the lot is over twice as wide or high (a farm's
        // buildings on its fields, not the fields); 60 × 45 mm on paper, larger (to 64 × 100 mm, its box being 70 wide)
        // when most numbers don't fit (a terrace estate). Null when not half of them fit, however many there are.
        private ((double X1, double Y1, double X2, double Y2) Window, double Scale)? KeyPlan()
        {
            var numbered = ownBuildings.Where(NumberOf.ContainsKey).ToList();
            if (own is null || numbered.Count == 0)
            {
                return null;
            }
            var all = numbered.SelectMany(r => r).ToList();
            var (x1, y1, x2, y2) = (all.Min(p => p.X), all.Min(p => p.Y), all.Max(p => p.X), all.Max(p => p.Y));
            var pad = Math.Max(2, 0.05 * Math.Max(x2 - x1, y2 - y1));
            var lot = (X1: own.Min(p => p.X), Y1: own.Min(p => p.Y), X2: own.Max(p => p.X), Y2: own.Max(p => p.Y));
            var window = lot.X2 - lot.X1 > 2 * (x2 - x1 + 2 * pad) || lot.Y2 - lot.Y1 > 2 * (y2 - y1 + 2 * pad)
                ? (X1: Math.Max(x1 - pad, Math.Min(lot.X1, x1)), Y1: Math.Max(y1 - pad, Math.Min(lot.Y1, y1)),
                    X2: Math.Min(x2 + pad, Math.Max(lot.X2, x2)), Y2: Math.Min(y2 + pad, Math.Max(lot.Y2, y2)))
                : lot;
            var (s, fits) = (0.0, 0);
            foreach (var (w, h) in new[] { (60.0, 45.0), (64.0, 70.0), (64.0, 100.0) })
            {
                s = Math.Min(P(w) / Math.Max(window.X2 - window.X1, 0.01), P(h) / Math.Max(window.Y2 - window.Y1, 0.01));
                var at = s;
                fits = numbered.Count(r => Label.Spots([.. r.Select(p => new PointM((p.X - window.X1) * at, (p.Y - window.Y1) * at))], [NumberOf[r]], KeyHeights[^1]).Any());
                if (fits >= EvenShare * numbered.Count)
                {
                    break;
                }
            }
            return 2 * fits < numbered.Count ? null : (window, s);
        }

        private double[] KeyHeights => [P(1.8), P(1.6), P(1.4), P(1.2), P(1.0), P(0.8)];

        // The bare BBR number ("1", as BBR and Grunden give it), one height for all, never on top of another; one that
        // doesn't fit is left out and counted under the key. In a box of its own, so the scale beside it isn't read as
        // the key's.
        public void NumberKey()
        {
            if (NumberOf.Count == 0 || own is null || Key is not { } plan || layout!.Key is not { } k)
            {
                return;
            }
            var ((minX, minY, maxX, maxY), s) = plan;
            var numbered = ownBuildings.Where(NumberOf.ContainsKey).ToList();
            var heights = KeyHeights;
            Box(X(k.X1), Y(k.Y1), X(k.X2), Y(k.Y2));
            // Under the heading's row, as Layout counted it: heading, the key, a line for the ones left out, the margin.
            var top = Y(k.Y2) - P(3) - P(1.8);
            Text(left, top, P(1.8), T(nameof(Strings.Drawing_KeyBuildingNumbers)), left: true);
            top -= P(4);
            Func<PointM, PointM> small = p => new(left + (p.X - minX) * s, top - (maxY - p.Y) * s);
            // A ring the window cuts is drawn as the pieces inside it, open: closed, the cut would read as a boundary.
            foreach (var ring in ownBuildings.Prepend(own))
            {
                if (ring.All(p => p.X >= minX && p.X <= maxX && p.Y >= minY && p.Y <= maxY))
                {
                    Poly([.. ring.Select(small)], Layer.BuildingNumbers, true);
                    continue;
                }
                foreach (var piece in Geometry.ClipLine(ring, (minX, minY, maxX, maxY)).Where(p => p.Count > 1))
                {
                    Poly([.. piece.Select(small)], Layer.BuildingNumbers, false);
                }
            }
            var items = numbered.Select(r => (Ring: r.Select(small).ToList(), Lines: (IReadOnlyList<string>)[NumberOf[r]])).ToList();
            var height = Label.Even(items, heights, EvenShare);
            var missing = 0;
            foreach (var (ring, lines) in items)
            {
                if (FirstClear(Label.Spots(ring, lines, height).Concat(Label.Spots(ring, lines, heights[^1])), Layer.BuildingNumbers, 0) is not { } block)
                {
                    missing++;
                    continue;
                }
                Put(block, Layer.BuildingNumbers);
                Drawn(Layer.BuildingNumbers);
            }
            if (missing > 0)
            {
                Text(left, top - (maxY - minY) * s - P(4), P(1.4), T(nameof(Strings.Drawing_KeyBuildingNumbersMissing), missing), Layer.BuildingNumbers, left: true);
            }
        }

        // The notes as Layout wrapped and placed them, clear of the column right of the plan.
        public void WriteNotes()
        {
            foreach (var line in layout!.Lines)
            {
                Text(X(line.X), Y(line.Y), P(line.HeightMm), line.Text, left: true);
            }
        }
    }
}
