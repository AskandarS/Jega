namespace Jega.Core;

/// <summary>Lines on a plan joined end to end into chains, each turned to run the chain's way. Any unit, with its
/// $tolerance (per axis) for "the same point".</summary>
// An open chain starts at a free end, a closed one anywhere; a branch (three lines at one point) splits into chains.
public static class LineChains
{
    /// <summary>The chains of the lines whose $ends are given, each a list of (line index, reversed).</summary>
    public static List<List<(int Line, bool Reversed)>> Join<P>(IReadOnlyList<(P Start, P End)> ends, double tolerance)
        where P : struct, IPlanPoint<P>
    {
        bool Near(P a, P b) => Math.Abs(a.X - b.X) <= tolerance && Math.Abs(a.Y - b.Y) <= tolerance;
        P StartOf((int Line, bool Reversed) p) => p.Reversed ? ends[p.Line].End : ends[p.Line].Start;
        P EndOf((int Line, bool Reversed) p) => p.Reversed ? ends[p.Line].Start : ends[p.Line].End;
        var left = Enumerable.Range(0, ends.Count).ToList();
        bool Free(int p, int end)
        {
            var at = end == 0 ? ends[p].Start : ends[p].End;
            return !left.Any(o => o != p && (Near(ends[o].Start, at) || Near(ends[o].End, at)));
        }

        var chains = new List<List<(int Line, bool Reversed)>>();
        while (left.Count > 0)
        {
            var freeStart = left.FindIndex(p => Free(p, 0));
            var freeEnd = freeStart < 0 ? left.FindIndex(p => Free(p, 1)) : -1;
            var first = freeStart >= 0 ? freeStart : freeEnd >= 0 ? freeEnd : 0;
            var original = left[first];
            left.RemoveAt(first);
            var chain = new List<(int Line, bool Reversed)> { (original, first == freeEnd) };
            while (!Near(EndOf(chain[^1]), StartOf(chain[0])))
            {
                var end = EndOf(chain[^1]);
                var next = left.FindIndex(p => Near(ends[p].Start, end) || Near(ends[p].End, end));
                if (next < 0)
                {
                    break;
                }
                var piece = left[next];
                left.RemoveAt(next);
                chain.Add((piece, !Near(ends[piece].Start, end)));
            }
            chains.Add(chain);
        }
        return chains;
    }
}
