namespace Jega.Core;

/// <summary>What a model keeps of Jega's own, read once per command; a write returns the state to go on with.
/// $Frame, $AnchorOffset: internal feet and radians; $CoordinatesBefore: Revit's 0 in shared feet, radians.</summary>
public sealed record ModelState(
    ProjectOptions Options,
    bool OptionsUnreadable,
    SiteData? Site,
    (double X, double Y, double Angle)? Frame,
    Anchored? Anchored,
    (double X, double Y)? AnchorOffset,
    (double EastWest, double NorthSouth, double Angle)? CoordinatesBefore)
{
    /// <summary>UTM32, m: the address point rounded, which the CSV, the lot and the site plan are measured from; null
    /// without an address point.</summary>
    public PointM? Origin => Site is { AddressE: { } e, AddressN: { } n } ? ProjectOrigin.Of(e, n) : null;

    /// <summary>The address point in mm from the origin; null without one.</summary>
    public PointMm? AddressMm => Site is { AddressE: { } e, AddressN: { } n } ? ProjectOrigin.AddressMm(e, n) : null;
}
