using System.Globalization;
using static Jega.Core.Tests.FakeServices;

namespace Jega.Core.Tests;

// DhmClient: a box of the height model larger than one call, fetched in parts and put together (no network).
public class DhmTests
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Each cell says where it is, so a part placed wrong shows.
    private static double Height(double x, double y) => 10 + 0.01 * (x - 1000) + 0.1 * (y - 2000);

    private static byte[] Answer(Call c)
    {
        var box = c.Param("bbox")!.Split(',').Select(v => double.Parse(v, Inv)).ToArray();
        var (w, h) = (int.Parse(c.Param("width")!, Inv), int.Parse(c.Param("height")!, Inv));
        var cells = new float[w * h];
        for (var j = 0; j < h; j++)
        {
            for (var i = 0; i < w; i++)
            {
                cells[j * w + i] = (float)Height(box[0] + (i + 0.5) * 0.4, box[3] - (j + 0.5) * 0.4);
            }
        }
        return SiteFetcherTests.Tiff(w, h, box[0], box[3], cells);
    }

    private static DhmClient Client(HttpMessageHandler network) => new(new ServiceHttp(network, (_, _) => Task.CompletedTask), "test-key");

    [Fact]
    public async Task A_box_wider_than_one_call_is_fetched_in_parts_and_put_together()
    {
        var network = new FakeServices(c => Ok(Answer(c)));
        var dtm = await Client(network).Get((1000, 2000, 1000 + 801 * 0.4, 2000 + 3 * 0.4));

        Assert.Equal((801, 3, 1000.0, 2001.2), (dtm.W, dtm.H, dtm.X0, Math.Round(dtm.Y0, 6)));
        Assert.Equal(new TerrainPlan(0.4, 801, 3).Parts, network.Sent.Count);
        Assert.Equal(801 * 3, network.Sent.Sum(c => int.Parse(c.Param("width")!, Inv) * int.Parse(c.Param("height")!, Inv)));
        for (var j = 0; j < dtm.H; j++)
        {
            for (var i = 0; i < dtm.W; i++)
            {
                var (x, y) = HeightCells.Centre(dtm, i, j);
                Assert.Equal(Height(x, y), dtm.Z[j * dtm.W + i], 3);
            }
        }
    }

    // A part of a single row or column comes back from the WCS laid out by tag 34264 rather than the tie point: the
    // parts are as even as can be, never under 2 cells unless the whole grid is.
    [Theory]
    [InlineData(801, new[] { 267, 267, 267 })]
    [InlineData(401, new[] { 201, 200 })]
    [InlineData(400, new[] { 400 })]
    [InlineData(1, new[] { 1 })]
    public void A_side_is_split_evenly(int cells, int[] sizes)
    {
        Assert.Equal(sizes, DhmTiles.Split(cells, 1, 400).Select(t => t.W));
        Assert.Equal(sizes, DhmTiles.Split(1, cells, 400).Select(t => t.H));
        Assert.Equal(sizes.Select((_, k) => sizes.Take(k).Sum()), DhmTiles.Split(cells, 1, 400).Select(t => t.I));
    }

    [Fact]
    public void No_part_is_under_2_cells_or_over_the_most_a_call()
    {
        for (var n = 2; n <= 2000; n++)
        {
            var parts = DhmTiles.Split(n, 1, 400);
            Assert.Equal((n + 399) / 400, parts.Count);
            Assert.Equal(n, parts.Sum(p => p.W));
            Assert.All(parts, p => Assert.InRange(p.W, 2, 400));
        }
    }

    [Fact]
    public void Both_ways_the_parts_cover_the_grid_row_by_row_from_the_top()
    {
        var parts = DhmTiles.Split(801, 401, 400);
        Assert.Equal([(0, 0, 267, 201), (267, 0, 267, 201), (534, 0, 267, 201), (0, 201, 267, 200), (267, 201, 267, 200), (534, 201, 267, 200)], parts);
    }

    [Fact]
    public void A_geotiff_with_a_model_transformation_is_read()
    {
        // 34264 by rows: x = 0.4 i + 100, y = -0.4 j + 200.8.
        double[] m = [0.4, 0, 0, 100, 0, -0.4, 0, 200.8, 0, 0, 0, 0, 0, 0, 0, 1];
        var dtm = GeoTiff.Read(SiteFetcherTests.Tiff(3, 2, 0, 0, [10, 11, 12, 13, 14, 15], m));
        Assert.Equal((100.0, 200.8, 0.4, 0.4, 3, 2), (dtm.X0, dtm.Y0, dtm.Dx, dtm.Dy, dtm.W, dtm.H));
        Assert.Equal([10, 11, 12, 13, 14, 15], dtm.Z);

        // Turned: Jega's grids run east and north.
        double[] turned = [0.4, 0.1, 0, 100, 0, -0.4, 0, 200.8, 0, 0, 0, 0, 0, 0, 0, 1];
        Assert.Throws<FetchException>(() => GeoTiff.Read(SiteFetcherTests.Tiff(3, 2, 0, 0, [10, 11, 12, 13, 14, 15], turned)));
    }

    // The first part fails once the other two are under way; they answer only after 10 s, unless their call is cancelled.
    private sealed class OneFails : HttpMessageHandler
    {
        public int Cancelled;
        private int _started;
        private readonly TaskCompletionSource _othersStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var call = new Call(request.Method, request.RequestUri!, null);
            if (call.Param("bbox")!.StartsWith("1000.00,", StringComparison.Ordinal))
            {
                await _othersStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
                return new HttpResponseMessage(System.Net.HttpStatusCode.BadRequest) { Content = new StringContent("") };
            }
            if (Interlocked.Increment(ref _started) == 2)
            {
                _othersStarted.SetResult();
            }
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10), ct);
            }
            catch (OperationCanceledException)
            {
                Interlocked.Increment(ref Cancelled);
                throw;
            }
            return Ok(Answer(call));
        }
    }

    [Fact]
    public async Task A_part_that_fails_stops_the_others()
    {
        var network = new OneFails();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var e = await Assert.ThrowsAsync<FetchException>(() => Client(network).Get((1000, 2000, 1000 + 801 * 0.4, 2000 + 3 * 0.4)));
        Assert.Equal(400, e.Status);
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(5));
        Assert.Equal(2, network.Cancelled);
    }

    [Fact]
    public async Task Cancelling_while_the_parts_are_fetched_is_still_a_cancel()
    {
        using var user = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        // Every part answers only after 10 s, unless its call is cancelled.
        var slow = new FakeServices(async (call, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(10), ct);
            return Ok(Answer(call));
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Client(slow).Get((1000, 2000, 1000 + 801 * 0.4, 2000 + 3 * 0.4), user.Token));
    }
}
