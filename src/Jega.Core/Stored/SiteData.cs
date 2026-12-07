namespace Jega.Core;

/// <summary>The site Load from Address kept: the lot's corners in mm from the site's 0,0, true north; the highest
/// terrain along the house in mm DVR90; the address point in ETRS89/UTM32 m; null where not known.</summary>
public sealed record SiteData(string Address, List<PointMm> Lot, double? HouseGroundMm, double? AddressE, double? AddressN);
