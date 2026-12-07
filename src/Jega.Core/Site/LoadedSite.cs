namespace Jega.Core;

/// <summary>What Load from Address keeps in the model and imports, from one fetch (SiteFetcher.Fetch). $Context: the
/// site as fetched, with what is missing and why (MissingLayers).</summary>
/// <param name="Context">The site as fetched.</param>
/// <param name="Csv">The terrain: the lot plus Config's margin, mm from the site's 0,0 (TerrainGrid).</param>
/// <param name="Dxf">The site plan, north up (SiteplanDxf).</param>
/// <param name="HouseGroundMm">The highest terrain along the house on the lot, mm DVR90 (offered for ±0.00); null without one.</param>
/// <param name="LotMm">The lot, mm from the site's 0,0, true north, unclosed.</param>
/// <param name="SurroundingsJson">The surroundings kept to draw the plan again (SurroundingsJson).</param>
/// <param name="ContextJson">The context buildings from the same calls (Context.Write); null without the surface.</param>
/// <param name="SkippedLayers">The plan's layers whose drawing failed (SiteplanLayers names).</param>
public sealed record LoadedSite(SiteContext Context, string Csv, string Dxf, double? HouseGroundMm, List<PointMm> LotMm, string SurroundingsJson,
    string? ContextJson, IReadOnlyList<string> SkippedLayers);
