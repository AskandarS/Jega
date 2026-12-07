using Jega.Core.Resources;

namespace Jega.Core;

/// <summary>The height model's WCS answer as a grid.</summary>
public static class GeoTiff
{
    /// <summary>The WCS answer: an uncompressed little-endian float32 GeoTIFF, read by a minimal reader.</summary>
    public static Dtm Read(byte[] tif)
    {
        if (tif.Length < 8 || tif[0] != 'I' || tif[1] != 'I' || tif[2] != 42 || tif[3] != 0)
        {
            throw FetchException.Advised(Strings.Fetch_NotGeoTiff);
        }
        int U16(int o) => BitConverter.ToUInt16(tif, o);
        int U32(int o) => (int)BitConverter.ToUInt32(tif, o);
        var tags = new Dictionary<int, double[]>();
        var ifd = U32(4);
        for (var i = 0; i < U16(ifd); i++)
        {
            var e = ifd + 2 + i * 12;
            var (tag, type, count) = (U16(e), U16(e + 2), U32(e + 4));
            var size = type switch { 3 => 2, 4 => 4, 12 => 8, _ => 1 };
            var at = count * size > 4 ? U32(e + 8) : e + 8;
            tags[tag] = Enumerable.Range(0, count).Select(k => type switch
            {
                3 => U16(at + 2 * k),
                4 => U32(at + 4 * k),
                12 => BitConverter.ToDouble(tif, at + 8 * k),
                _ => double.NaN,
            }).ToArray();
        }
        // 256/257 size, 258 bits, 259 compression (1 = none), 339 sample format (3 = float), 273/279 strips,
        // 33550 pixel size, 33922 tie point (pixel 0,0 → x, y); or instead 34264, the 4 × 4 transformation by rows.
        double Tag(int t, double fallback) => tags.TryGetValue(t, out var v) ? v[0] : fallback;
        if (Tag(259, 1) != 1 || Tag(258, 0) != 32 || Tag(339, 3) != 3 || !tags.ContainsKey(273) || Corner(tags) is not { } corner)
        {
            throw FetchException.Advised(Strings.Fetch_GeoTiffLayout);
        }
        var raw = new List<byte>();
        for (var k = 0; k < tags[273].Length; k++)
        {
            raw.AddRange(tif.AsSpan((int)tags[273][k], (int)tags[279][k]).ToArray());
        }
        var bytes = raw.ToArray();
        var z = new float[bytes.Length / 4];
        Buffer.BlockCopy(bytes, 0, z, 0, z.Length * 4);
        var (w, h) = ((int)tags[256][0], (int)tags[257][0]);
        if (z.Length < w * h)
        {
            throw FetchException.Advised(Strings.Fetch_GeoTiffShort);
        }
        return new Dtm(corner.X0, corner.Y0, corner.Dx, corner.Dy, w, h, z);
    }

    // The grid's top left corner and cell size, from the tie point and the pixel size or from the transformation; null
    // when neither is there, or the transformation turns or mirrors the grid (Jega's grids run east and south).
    private static (double X0, double Y0, double Dx, double Dy)? Corner(Dictionary<int, double[]> tags)
    {
        if (tags.TryGetValue(33922, out var tie) && tags.TryGetValue(33550, out var size) && tie.Length >= 5 && size.Length >= 2)
        {
            return (tie[3], tie[4], size[0], size[1]);
        }
        if (tags.TryGetValue(34264, out var m) && m.Length >= 8 && m[1] == 0 && m[4] == 0 && m[0] > 0 && m[5] < 0)
        {
            return (m[3], m[7], m[0], -m[5]);
        }
        return null;
    }
}
