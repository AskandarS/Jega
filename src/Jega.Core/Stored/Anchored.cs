namespace Jega.Core;

/// <summary>The site kept from its anchor: the offset along its east and north (mm), the turn (radians), and
/// its 0,0 (shared coordinates, mm) and true north (radians) then, so a model Revit turned can carry it.</summary>
public sealed record Anchored(string Anchor, double X, double Y, double Turn, double SiteE, double SiteN, double North, string By);
