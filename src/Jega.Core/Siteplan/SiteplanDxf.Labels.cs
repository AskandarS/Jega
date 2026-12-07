using Jega.Core.Resources;
using Layer = Jega.Core.SiteplanLayers;

namespace Jega.Core;

public static partial class SiteplanDxf
{
    private sealed partial class Drawing
    {
        // Left by one step for a later one.
        private (double X, double Y, string Label, List<PointM> Visible)? ownLabel;
        private double roofHeight;
        private string? streetSample;
        private readonly List<(double X, double Y, string Layer, string Level)> pointLevels = [];

        // A level beside its symbol at ($px, $py): up right, else the first of the other corners clear; none, left out.
        private void PlaceBeside(double px, double py, double textMm, double rowMm, string level, string layer)
        {
            var dx = P(1.2) + P(textMm) * CharWidth * level.Length / 2;
            Place(new[] { (1, 1), (-1, 1), (1, -1), (-1, -1) }.Select(c => (px + c.Item1 * dx, py + c.Item2 * P(rowMm), P(textMm), level, layer, 0.0, false)), P(0.3));
        }

        // The heights a text in a building may have, largest first; Label.Even picks one (EvenShare).
        private double[] InBuildingHeights => [P(1.4), P(1.3), P(1.2), P(1.1), P(1.0)];

        // Fitted into the building by Label at one height (Label.Even: the largest, 1.4 to 1.0 mm on paper, at which nine
        // in ten fit); no room: left out, or on one line at the middle moved in 3 mm steps. A roof is its building's by its
        // middle (BuildingHeights.Roofs puts it there). Before the spot elevations, so their levels keep clear of these.
        public void Roofs()
        {
            var kept = site.Buildings!.Select(b => b.Rings[0]).ToList();
            List<PointM>? RingOf(RoofLevels r) => BuildingHeights.BuildingOf(r, site.Buildings!)?.Rings[0];
            var roofItems = ((Shown(Layer.RoofLevels) ? site.Roofs : null) ?? [])
                .Where(r => InBox(r.X, r.Y))
                .Select(r => (Roof: r, Ring: RingOf(r)))
                .Where(i => i.Ring is null || Math.Abs(Geometry.Area(i.Ring)) >= roofLook.MinAreaM2)
                .Select(i => (i.Roof, i.Ring, Numbers: (IReadOnlyList<string>)(i.Roof.Eave is { } e && !roofLook.RidgeOnly
                    ? [T(nameof(Strings.Drawing_RoofRidge), i.Roof.Ridge), T(nameof(Strings.Drawing_RoofRidge), e)]
                    : [T(nameof(Strings.Drawing_RoofRidge), i.Roof.Ridge)])))
                .ToList();
            roofHeight = Label.Even([.. roofItems.Where(i => i.Ring is not null).Select(i => (i.Ring!, i.Numbers))], InBuildingHeights, EvenShare);
            // The first place in the building clear of the texts so far, but those in other buildings (which can't meet
            // it, and whose turned boxes would only stand in the way): both lines, else the ridge alone.
            Label.Block? InBuilding(List<PointM> ring, IReadOnlyList<string> numbers)
            {
                var here = texts.Where(o => !kept.Any(k => k != ring && Geometry.Inside(k, o.X, o.Y))).ToList();
                IReadOnlyList<string>[] tries = numbers.Count > 1 ? [numbers, [numbers[0]]] : [numbers];
                return tries.Select(t => FirstClear(Label.Spots(ring, t, roofHeight), Layer.RoofLevels, 0, here)).FirstOrDefault(b => b is not null);
            }
            foreach (var (r, ring, numbers) in roofItems)
            {
                if (ring is not null && InBuilding(ring, numbers) is { } inside)
                {
                    Put(inside, Layer.RoofLevels);
                    Drawn(Layer.RoofLevels);
                    continue;
                }
                if (ring is not null && roofLook.SkipCrowded)
                {
                    continue;
                }
                var words = numbers.Count > 1 ? T(nameof(Strings.Drawing_RoofBoth), r.Ridge, r.Eave) : numbers[0];
                (double, double, double, string, string, double, bool) At(double dy) => (r.X, r.Y + P(dy), roofHeight, words, Layer.RoofLevels, 0.0, false);
                if (Place(new[] { 0.0, 3, -3, 6, -6, 9, -9 }.Select(At), P(0.3)))
                {
                    Drawn(Layer.RoofLevels);
                }
                else if (!roofLook.SkipCrowded)
                {
                    texts.Add(At(0));
                    Drawn(Layer.RoofLevels);
                }
            }
        }

        // Terrain (DVR90) at the lot's and its buildings' corners; a corner within 8 mm on paper of one marked is skipped,
        // so close corners don't pile up. The level up right of the x, else the first other corner clear; else the x alone.
        public void SpotElevations()
        {
            if (dtm is not null && own is not null && Shown(Layer.Levels))
            {
                var marked = new List<PointM>();
                foreach (var (kx, ky) in own.SkipLast(1).Concat(ownBuildings.SelectMany(r => r.SkipLast(1))))
                {
                    if (!InBox(kx, ky) || marked.Any(m => Math.Sqrt((kx - m.X) * (kx - m.X) + (ky - m.Y) * (ky - m.Y)) < P(8)))
                    {
                        continue;
                    }
                    if (Z(kx, ky) is not { } z)
                    {
                        continue;
                    }
                    marked.Add(new(kx, ky));
                    var d = P(0.8);
                    Poly([new(kx - d, ky - d), new(kx + d, ky + d)], Layer.Levels, false);
                    Poly([new(kx - d, ky + d), new(kx + d, ky - d)], Layer.Levels, false);
                    PlaceBeside(kx, ky, 1.4, 1.6, Core.Shown.TwoDecimals(z).ToString("N2", language), Layer.Levels);
                    Drawn(Layer.Levels);
                }
            }
        }

        // Each in the GeoDanmark building its address belongs to (by id), fitted as the roofs are; several in one are one
        // text ("12, 14", "2-16" past three). No building or no room: at the address point, moved to the first place
        // clear, else left out. The drawing's own address is left out: the title has it.
        public void HouseNumbers()
        {
            if (!Shown(Layer.HouseNumbers) || site.Addresses is not { } addresses)
            {
                return;
            }
            const double own = Tolerances.OwnAddressMm / 1000;
            var shown = addresses.Where(a => InBox(a.X, a.Y) && (Math.Abs(a.X - site.X) > own || Math.Abs(a.Y - site.Y) > own)).ToList();
            var byId = site.Buildings!.Where(b => b.LokalId is not null).GroupBy(b => b.LokalId!).ToDictionary(g => g.Key, g => g.First().Rings[0]);
            // The numbers of a building, in one text: sorted by the number, then its letter.
            static string Joined(IEnumerable<string> numbers)
            {
                var sorted = numbers.Distinct().OrderBy(n => int.TryParse(new string(n.TakeWhile(char.IsDigit).ToArray()), out var i) ? i : int.MaxValue)
                    .ThenBy(n => n, StringComparer.Ordinal).ToList();
                return sorted.Count > 3 ? $"{sorted[0]}-{sorted[^1]}" : string.Join(", ", sorted);
            }
            var inBuildings = shown.Where(a => a.BuildingId is not null && byId.ContainsKey(a.BuildingId))
                .GroupBy(a => a.BuildingId!).Select(g => (Ring: byId[g.Key], Text: Joined(g.Select(a => a.Number)), Points: g.ToList())).ToList();
            var height = Label.Even([.. inBuildings.Select(i => (i.Ring, (IReadOnlyList<string>)[i.Text]))], InBuildingHeights, EvenShare);
            var loose = shown.Where(a => a.BuildingId is null || !byId.ContainsKey(a.BuildingId)).Select(a => (a.X, a.Y, Text: a.Number)).ToList();
            foreach (var (ring, text, points) in inBuildings)
            {
                if (FirstClear(Label.Spots(ring, [text], height), Layer.HouseNumbers, P(0.3)) is not { } block)
                {
                    // No room in the building: each number at its own point.
                    loose.AddRange(points.Select(a => (a.X, a.Y, Text: a.Number)));
                    continue;
                }
                Put(block, Layer.HouseNumbers);
                foreach (var _ in points)
                {
                    Drawn(Layer.HouseNumbers);
                }
            }
            foreach (var (px, py, text) in loose)
            {
                if (Place(new[] { 0.0, 1.5, -1.5, 3, -3 }.Select(dy => (px, py + P(dy), P(1.2), text, Layer.HouseNumbers, 0.0, false)), P(0.3)))
                {
                    Drawn(Layer.HouseNumbers);
                }
            }
        }

        // Each street once, along the register's own name line: its longest piece in the window, read from below or the
        // right; no room, or no line in the window: left out.
        public void StreetNames()
        {
            if (!Shown(Layer.StreetNames) || site.Addresses is not { } addresses)
            {
                return;
            }
            foreach (var street in addresses.Where(a => a.Street.Length > 0).GroupBy(a => a.Street))
            {
                var pieces = street.First().StreetLine.SelectMany(l => Geometry.ClipLine(l, box)).Where(p => p.Count > 1).ToList();
                if (pieces.Count == 0)
                {
                    continue;
                }
                var piece = pieces.OrderByDescending(Length).First();
                var total = Length(piece);
                var name = street.Key;
                if (Place(new[] { 0.5, 0.35, 0.65, 0.2, 0.8 }.Select(fraction =>
                    {
                        var (px, py, angle) = Along(piece, fraction * total);
                        return (px, py, P(1.8), name, Layer.StreetNames, Label.Upright(angle), false);
                    }), P(0.3)))
                {
                    Drawn(Layer.StreetNames);
                    streetSample ??= name;
                }
            }
        }

        // The covers' and gullies' levels, last of the plan's texts (the least important), beside their symbols as the
        // spot elevations' are: up right, else the first of the other corners clear; none clear, the symbol alone.
        public void CoverLevels()
        {
            foreach (var (px, py, layer, level) in pointLevels)
            {
                PlaceBeside(px, py, 1.2, 1.4, level, layer);
            }
        }

        private static double Length(List<PointM> line) =>
            line.Zip(line.Skip(1), (a, b) => Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y))).Sum();

        // The point $distance along $line from its start, and the line's direction there (degrees, counter-clockwise from east).
        private static (double X, double Y, double AngleDeg) Along(List<PointM> line, double distance)
        {
            var left = distance;
            for (var i = 0; i + 1 < line.Count; i++)
            {
                var (a, b) = (line[i], line[i + 1]);
                var len = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                if (left <= len || i + 2 == line.Count)
                {
                    var f = len > 0 ? Math.Clamp(left / len, 0, 1) : 0;
                    return (a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f, Angles.ToDegrees(Math.Atan2(b.Y - a.Y, b.X - a.X)));
                }
                left -= len;
            }
            return (line[0].X, line[0].Y, 0);
        }

        // Last, so it keeps clear of every number: fitted by Label clear of its holes (the parcels inside it) and the
        // texts so far; on a building is fine. No room: Geometry.LabelPoint.
        public void OwnLotLabel()
        {
            if (ownLabel is { } start && own is not null)
            {
                var spot = FirstClear(Label.Spots(start.Visible, [start.Label], P(2.5), [.. ownLot!.Rings.Skip(1)], Label.Strip(start.Visible)), Layer.Text, P(0.5));
                Text(spot?.X ?? start.X, spot?.Y ?? start.Y, P(2.5), start.Label, rot: spot?.AngleDeg ?? 0);
            }
        }
    }
}
