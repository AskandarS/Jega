using System.IO.Compression;

namespace Jega.Core;

/// <summary>
/// The measured site: Danmarks Højdemodel's terrain and surface on one grid over the context's box, the roofs read from it.
/// Cells $Step mm, ($X0, $Y0) the south-west cell's middle (mm), row 0 southernmost; mm DVR90, NaN where the model has none.
/// </summary>
public sealed class SiteSurface
{
    private readonly float[] _ground, _raw;
    private readonly bool[] _building;

    private SiteSurface(double x0, double y0, double step, int nx, int ny, float[] ground, float[] raw, bool[] building) =>
        (X0, Y0, Step, Nx, Ny, _ground, _raw, _building) = (x0, y0, step, nx, ny, ground, raw, building);

    public double X0 { get; }
    public double Y0 { get; }
    public double Step { get; }
    public int Nx { get; }
    public int Ny { get; }

    /// <summary>The surface as measured at cell (i, j), everything on it; NaN for none.</summary>
    public float Measured(int i, int j) => _raw[j * Nx + i];

    /// <summary>The middle of cell (i, j), mm.</summary>
    public PointMm Middle(int i, int j) => new(X0 + i * Step, Y0 + j * Step);

    /// <summary>
    /// The site from its heights, row by row from the south, $nx × $ny, and the buildings' $rings (mm), which cells are
    /// indoors. Heights that don't fit the grid throw ArgumentException.
    /// </summary>
    public static SiteSurface Make(double x0, double y0, double step, int nx, int ny, float[] ground, float[] surface,
        IEnumerable<IReadOnlyList<PointMm>> rings)
    {
        if (nx < 1 || ny < 1 || step <= 0 || ground.Length != nx * ny || surface.Length != nx * ny)
        {
            throw new ArgumentException($"{ground.Length} and {surface.Length} heights aren't {nx} × {ny} cells.");
        }
        var building = new bool[nx * ny];
        var site = new SiteSurface(x0, y0, step, nx, ny, ground, surface, building);
        foreach (var ring in rings)
        {
            List<PointMm> outline = [.. ring];
            var (i0, i1, j0, j1) = site.Span(ring);
            for (var j = j0; j <= j1; j++)
            {
                for (var i = i0; i <= i1; i++)
                {
                    building[j * nx + i] |= Geometry.Inside(outline, x0 + i * step, y0 + j * step);
                }
            }
        }
        return site;
    }

    // The cells whose middles lie all round $ring, cut to the site: every point of it lies between four of them.
    // Empty (I1 < I0 or J1 < J0) for a ring beyond the site.
    internal (int I0, int I1, int J0, int J1) Span(IReadOnlyList<PointMm> ring) =>
        (Math.Max(0, (int)Math.Floor((ring.Min(p => p.X) - X0) / Step)), Math.Min(Nx - 1, (int)Math.Ceiling((ring.Max(p => p.X) - X0) / Step)),
         Math.Max(0, (int)Math.Floor((ring.Min(p => p.Y) - Y0) / Step)), Math.Min(Ny - 1, (int)Math.Ceiling((ring.Max(p => p.Y) - Y0) / Step)));

    // Pack's step, mm: the terrain and the surface agree to about 10 mm on open ground. Part of the stored format, so
    // a surface packed with one step is unpacked with it.
    private const int RoundMm = 10;

    /// <summary>
    /// Heights (mm, row by row, NaN for none) as text for the context file, to RoundMm: the terrain, then what
    /// stands on it, as differences, gzipped, in Base64. About a megabyte per million heights; as numbers, ten.
    /// </summary>
    public static string Pack(float[] ground, float[] surface)
    {
        using var bytes = new MemoryStream();
        using (var zip = new GZipStream(bytes, CompressionLevel.Optimal))
        using (var w = new BinaryWriter(zip))
        {
            foreach (var heights in new[] { ground, surface.Select((s, k) => s - (float.IsFinite(ground[k]) ? ground[k] : 0)).ToArray() })
            {
                var before = 0;
                foreach (var z in heights)
                {
                    // 0 is no height; a difference d is 2d + 1 or -2d, always above it.
                    if (!float.IsFinite(z))
                    {
                        w.Write7BitEncodedInt(0);
                        continue;
                    }
                    var now = (int)Math.Round(z / RoundMm);
                    var d = now - before;
                    w.Write7BitEncodedInt(d >= 0 ? 2 * d + 1 : -2 * d);
                    before = now;
                }
            }
        }
        return Convert.ToBase64String(bytes.ToArray());
    }

    /// <summary>What Pack wrote, $count heights of each; anything else throws FormatException.</summary>
    public static (float[] Ground, float[] Surface) Unpack(string text, int count)
    {
        var (ground, standing) = (new float[count], new float[count]);
        try
        {
            using var r = new BinaryReader(new GZipStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress));
            foreach (var heights in new[] { ground, standing })
            {
                var before = 0;
                for (var k = 0; k < count; k++)
                {
                    var code = r.Read7BitEncodedInt();
                    if (code == 0)
                    {
                        heights[k] = float.NaN;
                        continue;
                    }
                    before += code % 2 == 1 ? code / 2 : -code / 2;
                    heights[k] = before * RoundMm;
                }
            }
        }
        catch (Exception e) when (e is EndOfStreamException or InvalidDataException)
        {
            throw new FormatException("The site's heights can't be read.", e);
        }
        return (ground, [.. standing.Select((s, k) => s + (float.IsFinite(ground[k]) ? ground[k] : 0))]);
    }

    /// <summary>The ground at a point (mm), its cell's; null outside the cells or without a height.</summary>
    public double? GroundAt(double x, double y) =>
        Cell(x, y) is var (i, j) && In(i, j) && float.IsFinite(_ground[j * Nx + i]) ? _ground[j * Nx + i] : null;

    /// <summary>True if the point (mm) is inside a building.</summary>
    public bool Indoors(double x, double y) => Cell(x, y) is var (i, j) && In(i, j) && _building[j * Nx + i];

    private (int I, int J) Cell(double x, double y) =>
        ((int)Math.Floor((x - X0 + Step / 2) / Step), (int)Math.Floor((y - Y0 + Step / 2) / Step));

    private bool In(int i, int j) => i >= 0 && j >= 0 && i < Nx && j < Ny;
}
