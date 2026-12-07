using System.Globalization;

namespace Jega.Core.Tests;

// The terrain CSV is what the user exports: the fetch (Dtm.TerrainCsv), the model's grid (TerrainGrid.ToCsv) and the
// stored bytes (StoredBytes, in tenths of a mm) must round alike, to the last character, in any culture.
public class TerrainCsvTests
{
    // 2 × 2 cells of 0.4 m from (100, 200) top left, written from (100.3, 199.5): negative X/Y, a negative height, and
    // float noise just under 0 that must not come out as "-0.0".
    private static readonly Dtm Known = new(100, 200, 0.4, 0.4, 2, 2, [-0.00004f, 12.34567f, -2.25f, 171f]);
    private const string KnownCsv = "-100.0,-100.0,-2250.0\n300.0,-100.0,171000.0\n-100.0,300.0,0.0\n300.0,300.0,12345.7\n";

    private static string Stored(TerrainGrid grid) => StoredBytes.Terrain(StoredBytes.Terrain(grid)).ToCsv();

    private static string Column(string csv, int k) => string.Join("\n", csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Split(',')[k]));

    [Theory]
    [InlineData("")]
    [InlineData("da-DK")]
    [InlineData("sv-SE")]  // a minus sign of its own (U+2212) and a decimal comma
    public void The_fetch_the_grid_and_the_stored_bytes_write_the_same_csv(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            Assert.Equal(KnownCsv, Known.TerrainCsv(100.3, 199.5));
            var grid = TerrainGrid.Parse(KnownCsv);
            Assert.Equal(KnownCsv, grid.ToCsv());
            Assert.Equal(KnownCsv, Stored(grid));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    private static readonly double[] Edges =
    [
        0, -0.0, 0.04, -0.04, 0.049999, -0.049999, 0.05, -0.05, 0.050001, -0.050001, 0.15, -0.15, 0.25, -0.25, 0.35, -0.35,
        0.45, -0.45, 1.05, -1.05, 2.675, -2.675, 12345.65, -12345.65, 99999.95, -99999.95, 170999.95, 499999.95,
    ];

    // Tenths of a mm on the 0.05 edges, both signs, and 20,000 heights at 0.01 mm and at the edges themselves.
    [Fact]
    public void The_grid_and_the_stored_bytes_round_every_height_alike()
    {
        var random = new Random(20261109);
        var heights = Edges.Concat(Enumerable.Range(0, 10_000).Select(_ => random.Next(-9_900_000, 49_900_000) / 100.0))
                           .Concat(Enumerable.Range(0, 10_000).Select(_ => random.Next(-1_980_000, 9_980_000) * 0.05))
                           .ToArray();
        var z = new double[2, heights.Length / 2];
        for (var k = 0; k < heights.Length; k++)
        {
            z[k % 2, k / 2] = heights[k];
        }
        var grid = TerrainGrid.FromNodes(-1000, 2000, 400, z);
        Assert.Equal(grid.ToCsv(), Stored(grid));
    }

    // The fetch writes a float's height in m; the grid the same height in mm: the same Z, also on the 0.05 mm edges.
    [Fact]
    public void The_fetch_and_the_grid_write_the_same_height()
    {
        var random = new Random(20261109);
        var heights = Edges.Where(e => e is > -99_000 and < 499_000).Select(e => (float)(e / 1000))
                           .Concat(Enumerable.Range(-2000, 4000).Select(k => k * 0.00005f))
                           .Concat(Enumerable.Range(0, 20_000).Select(_ => (float)(random.NextDouble() * 590 - 95)))
                           .ToArray();
        if (heights.Length % 2 == 1)
        {
            heights = [.. heights, 0f];
        }
        var dtm = new Dtm(0, 0.8, 0.4, 0.4, heights.Length / 2, 2, heights);
        var z = new double[2, dtm.W];
        for (var k = 0; k < heights.Length; k++)
        {
            z[1 - k / dtm.W, k % dtm.W] = (double)heights[k] * 1000;  // Dtm's rows run from the north
        }
        Assert.Equal(Column(TerrainGrid.FromNodes(200, 200, 400, z).ToCsv(), 2), Column(dtm.TerrainCsv(0, 0), 2));
    }
}
