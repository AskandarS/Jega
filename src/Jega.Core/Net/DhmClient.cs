using System.Globalization;
using Jega.Core.Resources;
using static Jega.Core.FetchException;
using static Jega.Core.Texts;

namespace Jega.Core;

// Danmarks Højdemodel on Datafordeleren's WCS, with the user's key: a box of the terrain or the surface as one grid.
internal sealed class DhmClient(ServiceHttp http, string key)
{
    // The height model over the box (on whole $cell): $coverage Sources.DhmTerrain (the terrain) or DhmSurface (the
    // surface: roofs and tree crowns). Larger than one call allows (HeightPlan.MaxCellsPerCall a side): fetched in
    // parts, a few at a time, and put together into one grid.
    public async Task<Dtm> Get((double X1, double Y1, double X2, double Y2) box, CancellationToken ct = default,
        string coverage = Sources.DhmTerrain, double cell = HeightCells.Size)
    {
        var (w, h) = (HeightCells.Count(box.X2 - box.X1, cell), HeightCells.Count(box.Y2 - box.Y1, cell));
        var tiles = DhmTiles.Split(w, h, HeightPlan.MaxCellsPerCall);
        if (tiles.Count == 1)
        {
            // The size asked for, as the parts below are checked: the terrain is cut and the surface laid on it by cells.
            var one = await Part(box, w, h, coverage, ct);
            if (one.W != w || one.H != h)
            {
                throw FetchException.Advised(Fill(Strings.Fetch_PartSize, Strings.Fetch_Terrain, one.W, one.H, w, h), what: Strings.Fetch_Terrain);
            }
            return one;
        }
        var z = new float[(long)w * h];
        using var slots = new SemaphoreSlim(Config.Current.Fetch.ParallelParts);
        // The first part that fails stops the rest: the grid is lost anyway. Its own source, so the parts it stops end as
        // cancelled and the caller gets the failure, while the user's $ct still gives a cancel.
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var parts = tiles.Select(t => Task.Run(async () =>
        {
            var (pi, pj, pw, ph) = t;
            await slots.WaitAsync(stop.Token);
            try
            {
                // Rows run from the top (north): this part starts pi cells east of the box's west edge, pj down from its north edge.
                var x1 = box.X1 + pi * cell;
                var y2 = box.Y2 - pj * cell;
                var part = await Part((x1, y2 - ph * cell, x1 + pw * cell, y2), pw, ph, coverage, stop.Token);
                if (part.W != pw || part.H != ph)
                {
                    throw FetchException.Advised(Fill(Strings.Fetch_PartSize, Strings.Fetch_Terrain, part.W, part.H, pw, ph), what: Strings.Fetch_Terrain);
                }
                Dtm.Place(z, w, part, pi, pj);
            }
            catch (Exception) when (!stop.IsCancellationRequested)
            {
                stop.Cancel();
                throw;
            }
            finally
            {
                slots.Release();
            }
        }, stop.Token)).ToList();
        try
        {
            await Task.WhenAll(parts);
        }
        catch (FetchException) when (ct.IsCancellationRequested)
        {
            throw new OperationCanceledException(ct);
        }
        return new Dtm(box.X1, box.Y2, cell, cell, w, h, z);
    }

    // One call: the box as w × h cells.
    private async Task<Dtm> Part((double X1, double Y1, double X2, double Y2) box, int w, int h, string coverage, CancellationToken ct)
    {
        var bbox = string.Create(CultureInfo.InvariantCulture, $"{box.X1:F2},{box.Y1:F2},{box.X2:F2},{box.Y2:F2}");
        var tif = await http.Get($"{Sources.WcsUrl}?service=WCS&version=1.0.0&request=GetCoverage&coverage={coverage}&crs=EPSG:25832" +
                                 $"&bbox={bbox}&width={w}&height={h}&format=GTiff&apiKey={Uri.EscapeDataString(key)}", Strings.Fetch_Terrain, ct);
        return Guard(Strings.Fetch_Terrain, () => GeoTiff.Read(tif));
    }
}
