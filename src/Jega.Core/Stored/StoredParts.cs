namespace Jega.Core;

/// <summary>
/// A stored part measured: $Bytes in the model, the numbers its line shows ($Content, in the order StoredParts gives
/// them), when it was fetched, and why it can't be read ($Problem) if so.
/// </summary>
public sealed record PartMeasure(string Part, long Bytes, IReadOnlyList<double> Content, DateTime? FetchedUtc = null, string? Problem = null);

/// <summary>
/// What Jega keeps in a model, for Settings' "Jega in the model": the data parts and the kinds of elements Jega draws.
/// A new part is one line here, with its texts in Jega.Revit's resx (Model_&lt;part&gt;, _Content, _Loses).
/// </summary>
public static class StoredParts
{
    /// <summary>The kinds of elements: the site plan import; the neighbours' masses; the Toposolid, its level and the lot boundary.</summary>
    public const string Siteplan = "siteplan", Masses = "masses", Ground = "ground";

    /// <summary>The data parts, in the list's order.</summary>
    public static readonly IReadOnlyList<string> Data = [StoredBytes.SurroundingsName, StoredBytes.TerrainName, StoredBytes.ContextName, StoredBytes.FactsName];

    /// <summary>The kinds of elements, in the list's order.</summary>
    public static readonly IReadOnlyList<string> Elements = [Siteplan, Masses, Ground];

    /// <summary>
    /// Each data part kept, measured as SiteContext.FromStored reads it; Content in Model_&lt;part&gt;_Content's order.
    /// The context's surface width is 0 without a surface, which Cleanup shows as its own text.
    /// </summary>
    public static IReadOnlyList<PartMeasure> Measure(StoredSite site) =>
    [
        .. new[]
        {
            Measure(StoredBytes.SurroundingsName, site.Surroundings, k =>
            {
                var s = SurroundingsJson.Read(StoredBytes.ReadJson(k)!);
                List<List<Feature>?> layers = [s.Lots, s.Buildings, s.Roads, s.Water, s.Manholes, s.Gullies, s.Trees, s.TreeGroups, s.Hedges];
                return ([layers.Count(l => l is { Count: > 0 }) + (s.Addresses is { Count: > 0 } ? 1 : 0), s.Buildings!.Count, s.Addresses?.Count ?? 0], s.FetchedUtc);
            }),
            Measure(StoredBytes.TerrainName, site.Terrain, k => StoredBytes.ReadTerrain(k) is { } g ? ([g.Count, g.Step / 1000], null) : ([0, 0], null)),
            Measure(StoredBytes.ContextName, site.Context, k =>
            {
                var (buildings, width, height) = Context.Measure(StoredBytes.ReadJson(k)!);
                return ([buildings, width, height], null);
            }),
            Measure(StoredBytes.FactsName, site.Facts, k =>
            {
                var f = FetchedFacts.Parse(StoredBytes.ReadJson(k)) ?? throw new StoredDataException(SiteContext.NotKept);
                var plans = (f.Planning.Value?.Frames.Count ?? 0) + (f.Planning.Value?.LocalPlans.Count ?? 0);
                return ([plans, f.Property.Buildings.Value?.Count ?? 0, f.Property.Cases.Value?.Count ?? 0], f.FetchedUtc);
            }),
        }.OfType<PartMeasure>(),
    ];

    /// <summary>When the site was fetched: the surroundings' date, else the facts'; null when neither says.</summary>
    public static DateTime? Fetched(IEnumerable<PartMeasure> parts) =>
        parts.Where(p => p.FetchedUtc is not null).OrderBy(p => p.Part == StoredBytes.SurroundingsName ? 0 : 1).FirstOrDefault()?.FetchedUtc;

    private static PartMeasure? Measure(string part, Kept? kept, Func<Kept, (double[] Content, DateTime? Fetched)> read)
    {
        if (kept is null || kept.None)
        {
            return null;
        }
        return StoredBytes.TryRead(kept, read, out var measured, out var why)
            ? new PartMeasure(part, kept.Size, measured.Content, measured.Fetched)
            : new PartMeasure(part, kept.Size, [], Problem: why);
    }
}
