using System.Diagnostics;
using System.Text;
using Jega.Core.Resources;
using Xunit.Abstractions;

namespace Jega.Core.Tests;

// The four stored parts as bytes (StoredBytes): the same back as went in, damage said, and what they weigh against the text.
public class StoredBytesTests(ITestOutputHelper output)
{
    private static string Kept(string name) => Fixtures.DataText(name).ReplaceLineEndings("\n");

    [Fact]
    public void Skagens_Museums_terrain_comes_back_height_for_height_and_as_the_same_csv()
    {
        var csv = Kept("skagens-museum-terrain.csv");
        var grid = TerrainGrid.Parse(csv);
        var watch = Stopwatch.StartNew();
        var bytes = StoredBytes.Terrain(grid);
        var packed = watch.ElapsedMilliseconds;
        var back = StoredBytes.Terrain(bytes);

        Assert.Equal((grid.X0, grid.Y0, grid.Step, grid.Nx, grid.Ny), (back.X0, back.Y0, back.Step, back.Nx, back.Ny));
        for (var j = 0; j < grid.Ny; j++)
        {
            for (var i = 0; i < grid.Nx; i++)
            {
                Assert.Equal(grid[i, j], back[i, j]);
            }
        }
        Assert.Equal(csv, back.ToCsv());
        Assert.Equal(StoredBytes.TerrainVersion, bytes[0]);
        Assert.True(bytes.Length * 10 < Encoding.UTF8.GetByteCount(csv), $"{bytes.Length} bytes");
        output.WriteLine($"Skagen terrain: {grid.Nx} × {grid.Ny} = {grid.Count} points, step {grid.Step} mm; CSV {Encoding.UTF8.GetByteCount(csv):N0} bytes, " +
                         $"bytes {bytes.Length:N0} ({(double)bytes.Length / grid.Count:0.00} per point), packed in {packed} ms");
    }

    // A million points, for the weight per point: each row walks by steps drawn from Skagen's own, so the noise is as
    // real terrain's and nothing repeats for the compression to find (Skagen mirrored out did, and weighed a fifth).
    [Fact]
    public void A_terrain_of_a_million_points_is_about_a_megabyte_and_a_half()
    {
        var skagen = TerrainGrid.Parse(Kept("skagens-museum-terrain.csv"));
        var steps = Enumerable.Range(0, skagen.Ny).SelectMany(j => Enumerable.Range(1, skagen.Nx - 1).Select(i => skagen[i, j] - skagen[i - 1, j])).ToArray();
        var random = new Random(20261107);
        var csv = new StringBuilder();
        for (var j = 0; j < 1000; j++)
        {
            var z = skagen[0, j % skagen.Ny];
            for (var i = 0; i < 1000; i++)
            {
                z = i == 0 ? z : Math.Clamp(z + steps[random.Next(steps.Length)], -5000, 170_000);
                csv.Append(FormattableString.Invariant($"{-250_000 + i * 400.0:0.0},{-250_000 + j * 400.0:0.0},{z:0.0}\n"));
            }
        }
        var text = csv.ToString();
        var grid = TerrainGrid.Parse(text);
        var watch = Stopwatch.StartNew();
        var bytes = StoredBytes.Terrain(grid);
        var packed = watch.ElapsedMilliseconds;
        watch.Restart();
        var back = StoredBytes.Terrain(bytes);
        var unpacked = watch.ElapsedMilliseconds;

        Assert.Equal(grid[999, 999], back[999, 999]);
        Assert.True(bytes.Length < 2_500_000, $"{bytes.Length} bytes");
        output.WriteLine($"1000 × 1000 terrain: CSV {Encoding.UTF8.GetByteCount(text):N0} bytes, bytes {bytes.Length:N0}; packed in {packed} ms, read in {unpacked} ms");
    }

    // Skagens Museum's context (kept before the surface), surroundings and facts: the same JSON back, and their weight.
    [Fact]
    public async Task Skagens_Museums_json_parts_come_back_as_the_same_json()
    {
        var facts = (await SiteFetchOfflineTests.SkagensMuseum().Fetcher("test-key").FetchFacts(SiteFetchOfflineTests.Skagen)).ToJson();
        foreach (var (name, json) in new[]
        {
            ("context (no surface)", Fixtures.DataText("skagens-museum-context.json")),
            ("surroundings", Fixtures.DataText("skagens-museum-surroundings.json")),
            ("facts", facts),
        })
        {
            var bytes = StoredBytes.Json(json);
            Assert.Equal(json, StoredBytes.Json(bytes));
            Assert.Equal(StoredBytes.JsonVersion, bytes[0]);
            output.WriteLine($"Skagen {name}: JSON {Encoding.UTF8.GetByteCount(json):N0} bytes, bytes {bytes.Length:N0}");
        }
    }

    // The context as Load from Address writes it now, with the surface: Skagen's terrain, its buildings stood on it,
    // and a measured surface's noise (trees, a few cm) made up, as the fixture keeps no surface.
    [Fact]
    public void A_context_with_its_surface_comes_back_and_weighs_less()
    {
        var around = SurroundingsJson.Read(Kept("skagens-museum-surroundings.json"));
        var dtm = Dtm.FromGrid(TerrainGrid.Parse(Kept("skagens-museum-terrain.csv")), around.X, around.Y);
        var random = new Random(20261107);
        var surface = new float[dtm.Z.Length];
        for (var k = 0; k < surface.Length; k++)
        {
            var (x, y) = (dtm.X0 + (k % dtm.W + 0.5) * dtm.Dx, dtm.Y0 - (k / dtm.W + 0.5) * dtm.Dy);
            var roof = around.Buildings!.Any(b => Geometry.Inside(b.Rings, x, y)) ? 6 + (float)random.NextDouble() * 0.3f : 0;
            var tree = random.NextDouble() < 0.15 ? (float)random.NextDouble() * 8 : 0;
            surface[k] = dtm.Z[k] + Math.Max(roof, tree) + (float)(random.NextDouble() - 0.5) * 0.06f;
        }
        var dsm = dtm with { Z = surface };
        var box = (dtm.X0, dtm.Y0 - dtm.H * dtm.Dy, dtm.X0 + dtm.W * dtm.Dx, dtm.Y0);
        var json = Context.Write(around.Buildings!, dtm, dsm, around.Lot!, box, around.X, around.Y);
        var watch = Stopwatch.StartNew();
        var bytes = StoredBytes.Json(json);
        var packed = watch.ElapsedMilliseconds;

        Assert.Equal(json, StoredBytes.Json(bytes));
        Assert.NotNull(Context.Surface(StoredBytes.Json(bytes)));
        Assert.True(bytes.Length < Encoding.UTF8.GetByteCount(json), $"{bytes.Length} bytes");
        output.WriteLine($"Skagen context with surface ({dtm.W} × {dtm.H} cells): JSON {Encoding.UTF8.GetByteCount(json):N0} bytes, bytes {bytes.Length:N0}, packed in {packed} ms");
    }

    [Fact]
    public void A_part_is_its_bytes_and_none_without()
    {
        var plane = TerrainGrid.Parse("0.0,0.0,1000.0\n400.0,0.0,1000.0\n0.0,400.0,1000.0\n400.0,400.0,1000.0\n");

        Assert.Equal(4, StoredBytes.ReadTerrain(new(StoredBytes.Terrain(plane)))!.Count);
        Assert.Null(StoredBytes.ReadTerrain(new([])));
        Assert.Null(StoredBytes.ReadTerrain(null));

        Assert.Equal("[]", StoredBytes.ReadJson(new(StoredBytes.Json("[]"))));
        Assert.Null(StoredBytes.ReadJson(new(null)));
        Assert.Null(StoredBytes.ReadJson(null));

        var bytes = StoredBytes.Json("[]");
        Assert.Same(bytes, Jega.Core.Kept.Of(bytes)!.Bytes);
        Assert.Null(Jega.Core.Kept.Of([]));
        Assert.Null(Jega.Core.Kept.Of(null));
        Assert.Equal(9L, new Kept(new byte[9]).Size);
    }

    [Fact]
    public void Broken_bytes_are_said_never_read_as_something_else()
    {
        var good = StoredBytes.Terrain(TerrainGrid.Parse(Kept("skagens-museum-terrain.csv")));
        void Damaged(byte[] bytes) =>
            Assert.Equal(Strings.Grid_Damaged, Assert.Throws<TerrainGridException>(() => StoredBytes.Terrain(bytes)).Message);

        Damaged([]);
        Damaged([2, .. good[1..]]);
        Damaged(good[..(good.Length / 2)]);
        Damaged(good[..33]);
        Damaged([.. good[..40], .. Enumerable.Repeat((byte)0xFF, 64)]);
        var flipped = good.ToArray();
        flipped[^10] ^= 0x5A;
        Damaged(flipped);

        // A header asking for more than MaxCells is refused before anything is made.
        var huge = good.ToArray();
        BitConverter.GetBytes(100_000).CopyTo(huge, 25);
        BitConverter.GetBytes(100_000).CopyTo(huge, 29);
        Assert.Contains("100000 × 100000", Assert.Throws<TerrainGridException>(() => StoredBytes.Terrain(huge)).Message);
        BitConverter.GetBytes(-1).CopyTo(huge, 25);
        Damaged(huge);

        var json = StoredBytes.Json(Kept("skagens-museum-context.json"));
        void Broken(byte[] bytes) =>
            Assert.Equal(Strings.Stored_Damaged, Assert.Throws<StoredDataException>(() => StoredBytes.Json(bytes)).Message);
        Broken([9, .. json[1..]]);
        Broken(json[..(json.Length / 2)]);
        var wrongLength = json.ToArray();
        wrongLength[1] ^= 1;
        Broken(wrongLength);
        var tooLong = json.ToArray();
        BitConverter.GetBytes(int.MaxValue).CopyTo(tooLong, 1);
        Broken(tooLong);
        var flippedJson = json.ToArray();
        flippedJson[^12] ^= 0x5A;
        Broken(flippedJson);
        Broken([1, 0xFF, 0xFF, 0xFF, 0xFF]);
        Broken([]);
    }

    // The header as the format says, little-endian on any machine: the same bytes BitConverter gave on Windows.
    [Fact]
    public void A_json_parts_header_is_its_version_and_its_length_little_endian()
    {
        var json = new string('x', 0x010203);
        var bytes = StoredBytes.Json(json);
        Assert.Equal(new byte[] { StoredBytes.JsonVersion, 0x03, 0x02, 0x01, 0x00 }, bytes[..5]);
        Assert.Equal(BitConverter.GetBytes(json.Length), BitConverter.IsLittleEndian ? bytes[1..5] : bytes[1..5].Reverse().ToArray());
        Assert.Equal(json, StoredBytes.Json(bytes));
    }

    // What the reader refuses is never written: the limit counts UTF-8 bytes, so half as many 'æ' are over it.
    [Fact]
    public void A_json_part_over_the_limit_is_refused_when_written()
    {
        var e = Assert.Throws<InvalidOperationException>(() => StoredBytes.Json(new string('æ', StoredBytes.MaxJsonBytes / 2 + 1)));
        Assert.Contains("65", e.Message);
        Assert.Contains("64", e.Message);
    }

    [Fact]
    public void A_grid_too_large_to_read_is_refused_as_a_csv_too()
    {
        // 2001 × 2001 nodes on paper from two lines of 2001 points: refused before the grid is made.
        var csv = string.Concat(Enumerable.Range(0, 2001).Select(k => $"{k * 400}.0,0.0,1000.0\n0.0,{k * 400}.0,1000.0\n"));
        var e = Assert.Throws<TerrainGridException>(() => TerrainGrid.Parse(csv));
        Assert.Contains("2001 × 2001", e.Message);
    }
}
