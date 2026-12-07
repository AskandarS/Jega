using System.Text.Json;
using Jega.Core.Resources;

namespace Jega.Core;

/// <summary>
/// A building around the lot: its outline (mm from the site's 0,0), ground and top (mm DVR90), and its roof as the
/// surface measured it (none: flat at its top). BuildingMesh makes its geometry.
/// </summary>
public sealed record ContextBuilding(bool Own, string? Bbr, double Base, double Top, IReadOnlyList<PointMm> Ring, RoofGrid? Roof = null)
{
    public double Height => Top - Base;
}

public sealed class ContextException(string message) : Exception(message);

/// <summary>
/// The context as stored in the model: the buildings around the lot, outlines from GeoDanmark, heights from Danmarks
/// Højdemodel. Same 0,0 as the terrain and the site plan; indicative, like the terrain.
/// </summary>
public static class Context
{
    /// <summary>The buildings in the file; throws ContextException with a plain reason if it isn't one.</summary>
    public static IReadOnlyList<ContextBuilding> Parse(string json) => Read<IReadOnlyList<ContextBuilding>>(json, root =>
    {
        var buildings = Buildings(root);
        return Config.Current.Fetch.ContextRoofs && Surface(root, buildings) is { } site
            ? [.. buildings.Select(b => b with { Roof = BuildingMesh.Read(b.Ring, site, b.Base) })]
            : buildings;
    });

    // The measured site in the file; null in a file without one. Throws ContextException as Parse does. For the tests:
    // Parse reads the roofs from it itself.
    internal static SiteSurface? Surface(string json) => Read(json, root => Surface(root, Buildings(root)));

    /// <summary>The file as Settings' "Jega in the model" shows it: the masses Parse makes, and the surface's width and
    /// height (m; 0 without one), without reading the surface itself. Throws ContextException as Parse does.</summary>
    public static (int Buildings, double WidthM, double HeightM) Measure(string json) => Read(json, root =>
    {
        var buildings = Buildings(root).Count;
        return root.TryGetProperty("surface", out var s) && s.ValueKind == JsonValueKind.Object
            ? (buildings, s.GetProperty("nx").GetInt32() * s.GetProperty("step").GetDouble() / 1000, s.GetProperty("ny").GetInt32() * s.GetProperty("step").GetDouble() / 1000)
            : (buildings, 0, 0);
    });

    // $read of the file's root; ContextException with a plain reason if it isn't JSON, or isn't a context.
    private static T Read<T>(string json, Func<JsonElement, T> read)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            throw new ContextException(Strings.Context_NotJson);
        }
        using (doc)
        try
        {
            return read(doc.RootElement);
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or FormatException or IndexOutOfRangeException)
        {
            // A field missing, or of another type ("version": "1", a ring of one number): not a context Jega can read.
            throw new ContextException(Strings.Context_NotContext);
        }
    }

    private static List<ContextBuilding> Buildings(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("version", out var version) || version.GetInt32() != 1)
        {
            throw new ContextException(Strings.Context_NotContext);
        }
        if (!root.TryGetProperty("units", out var units) || units.GetString() != "mm")
        {
            throw new ContextException(Strings.Context_NotMm);
        }
        var buildings = new List<ContextBuilding>();
        foreach (var b in root.GetProperty("buildings").EnumerateArray())
        {
            var ring = b.GetProperty("ring").EnumerateArray().Select(p => new PointMm(p[0].GetDouble(), p[1].GetDouble())).ToList();
            var (bottom, top) = (b.GetProperty("base").GetDouble(), b.GetProperty("top").GetDouble());
            // A ring needs three corners and some height; anything else can't become a mass and is skipped.
            if (ring.Count < 3 || top - bottom <= 0)
            {
                continue;
            }
            var bbr = b.TryGetProperty("bbr", out var id) && id.ValueKind == JsonValueKind.String ? id.GetString() : null;
            buildings.Add(new ContextBuilding(b.GetProperty("own").GetBoolean(), bbr, bottom, top, ring));
        }
        return buildings;
    }

    // The site as Write writes it ("surface": one grid over the box, the terrain and the surface packed, and the
    // outlines of the buildings beyond the drawn ones). Heights that don't add up to the grid are a damaged file, as a
    // ring of one number would be.
    private static SiteSurface? Surface(JsonElement root, IReadOnlyList<ContextBuilding> buildings)
    {
        if (!root.TryGetProperty("surface", out var s) || s.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        var (nx, ny) = (s.GetProperty("nx").GetInt32(), s.GetProperty("ny").GetInt32());
        var (ground, top) = SiteSurface.Unpack(s.GetProperty("heights").GetString()!, nx * ny);
        var beyond = s.GetProperty("beyond").EnumerateArray()
            .Select(IReadOnlyList<PointMm> (ring) => ring.EnumerateArray().Select(p => new PointMm(p[0].GetDouble(), p[1].GetDouble())).ToList());
        try
        {
            return SiteSurface.Make(s.GetProperty("x0").GetDouble(), s.GetProperty("y0").GetDouble(), s.GetProperty("step").GetDouble(),
                nx, ny, ground, top, buildings.Select(b => b.Ring).Concat(beyond));
        }
        catch (ArgumentException)
        {
            throw new FormatException();
        }
    }

    /// <summary>
    /// The context JSON (ARCHITECTURE.md §5.1) of the buildings in $box (UTM32, m), outlines in mm from $origin, else
    /// from the address point ($x, $y), with the one surface grid the roofs are read from.
    /// </summary>
    public static string Write(List<Feature> buildings, Dtm dtm, Dtm dsm, List<PointM> lot,
        (double X1, double Y1, double X2, double Y2) box, double x, double y, PointM? origin = null,
        (double X1, double Y1, double X2, double Y2)? drawn = null)
    {
        static long Mm(double m) => (long)Math.Round(m * 1000);
        static bool Outside(List<PointM> ring, (double X1, double Y1, double X2, double Y2) b) =>
            ring.Max(p => p.X) < b.X1 || ring.Min(p => p.X) > b.X2 || ring.Max(p => p.Y) < b.Y1 || ring.Min(p => p.Y) > b.Y2;
        var (e0, n0) = origin ?? new PointM(x, y);
        var list = new List<object>();
        var beyond = new List<IEnumerable<long[]>>();
        foreach (var b in buildings)
        {
            var ring = b.Rings[0];
            if (Outside(ring, box))
            {
                continue;
            }
            if (BuildingHeights.Roof(ring, dtm, dsm) is not var (bottom, top, _, _) || top - bottom < Config.Current.Fetch.ContextMinHeightM)
            {
                continue;
            }
            var pts = Geometry.Open(ring);
            if (drawn is { } near && Outside(ring, near))
            {
                beyond.Add(pts.Select(p => new[] { Mm(p.X - e0), Mm(p.Y - n0) }));
                continue;
            }
            list.Add(new
            {
                own = Geometry.OnLot(ring, [lot]),
                bbr = b.Props.GetValueOrDefault("BBRUUID"),
                @base = Mm(bottom),
                top = Mm(top),
                ring = pts.Select(p => new[] { Mm(p.X - e0), Mm(p.Y - n0) }),
            });
        }
        // Row by row from the south, as the site's frame runs; no-data as NaN.
        static float[] Heights(Dtm grid)
        {
            var mm = new float[grid.W * grid.H];
            for (var j = 0; j < grid.H; j++)
            {
                for (var i = 0; i < grid.W; i++)
                {
                    double z = grid.Z[j * grid.W + i];
                    mm[(grid.H - 1 - j) * grid.W + i] = HeightCells.Valid(z) ? (float)Math.Round(z * 1000) : float.NaN;
                }
            }
            return mm;
        }
        var (sx, sy) = HeightCells.Centre(dsm, 0, dsm.H - 1);
        return JsonSerializer.Serialize(new
        {
            version = 1,
            units = "mm",
            origin = origin is null ? "address point" : "project origin",
            z = "DVR90",
            source = "GeoDanmark (outlines), Danmarks Hoejdemodel terrain and surface (heights); indicative",
            writtenBy = Build.Version,
            buildings = list,
            surface = new { x0 = Mm(sx - e0), y0 = Mm(sy - n0), step = Mm(dsm.Dx), nx = dsm.W, ny = dsm.H, heights = SiteSurface.Pack(Heights(dtm), Heights(dsm)), buffered = drawn is not null, beyond },
        });
    }
}
