namespace Jega.Core;

/// <summary>The Toposolid's points split between Revit's Toposolid.Create and SlabShapeEditor.AddPoints after it.</summary>
public static class ToposolidPoints
{
    /// <summary>How many of the $count points sent (LotTerrainResult.Sent: the edge's first) go to Create, at most $most
    /// (Config's MaxCreatePoints); the rest, in their order, to AddPoints.</summary>
    public static int AtCreate(int count, int? most = null)
    {
        var limit = most ?? Config.Current.Terrain.MaxCreatePoints;
        if (limit < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(most), "Create needs at least one point.");
        }
        return Math.Min(limit, count);
    }
}
