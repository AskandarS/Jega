namespace Jega.Core;

/// <summary>A layer of the site plan that couldn't be fetched, as the receipt names it (SiteContext.MissingLayers), in
/// the receipt's order. A new one needs its text in Jega.Revit's Receipts.MissingLine: the switch has no default.</summary>
public enum MissingLayer
{
    /// <summary>GeoDanmark's buildings; without them no roofs or neighbours either.</summary>
    Buildings,

    /// <summary>The height model's surface: no roof heights or neighbours.</summary>
    Surface,

    /// <summary>Matriklen's lots round the own one.</summary>
    Lots,

    Roads,

    Water,

    /// <summary>The manhole covers or the gullies.</summary>
    Covers,

    /// <summary>The house numbers and street names.</summary>
    Addresses,

    /// <summary>The trees, tree groups or hedges.</summary>
    Vegetation,

    /// <summary>BBR's numbers on the own buildings.</summary>
    BuildingNumbers,
}
