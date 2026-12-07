namespace Jega.Core;

/// <summary>How a grid larger than one call to the height model is cut into parts.</summary>
public static class DhmTiles
{
    /// <summary>
    /// The parts of a $w × $h grid, each at most $max cells a side and as even as can be: its top left cell (I, J,
    /// counted from the north-west) and its size, row by row from the top. One part when the grid fits one call.
    /// </summary>
    public static IReadOnlyList<(int I, int J, int W, int H)> Split(int w, int h, int max)
    {
        var parts = new List<(int I, int J, int W, int H)>();
        foreach (var (j, ph) in Side(h, max))
        {
            foreach (var (i, pw) in Side(w, max))
            {
                parts.Add((i, j, pw, ph));
            }
        }
        return parts;
    }

    // One side's parts: as few as fit, their sizes at most one apart. A part of a single row or column comes back from
    // the WCS laid out by tag 34264 rather than the tie point, so a split never leaves one (with 3 ≤ max, never under 2).
    private static IEnumerable<(int Start, int Size)> Side(int n, int max)
    {
        if (n <= 0)
        {
            yield break;
        }
        max = Math.Max(3, max);
        var count = (n + max - 1) / max;
        var (size, more) = (n / count, n % count);
        for (int k = 0, start = 0; k < count; k++)
        {
            var part = size + (k < more ? 1 : 0);
            yield return (start, part);
            start += part;
        }
    }
}
