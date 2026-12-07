using Jega.Core;

namespace Jega.Revit;

// What Settings opens with, read from the model and this PC before the window shows.
internal sealed record SettingsInputs
{
    public required ProjectOptions Options { get; init; }
    // Revit 0's DVR90.
    public required double Dvr90Mm { get; init; }
    // Relative elevations kept in Jega, not in the Survey Point's elevation (see SettingsCommand).
    public required bool FloorInJega { get; init; }
    // The Survey Point's elevation, which may still hold a floor set before.
    public required double SurveyPointMm { get; init; }
    // The terrain lines' offset; null without a terrain yet.
    public required int? OffsetMm { get; init; }
    public required double TrueNorth { get; init; }
    public required MachineOptions Machine { get; init; }
    public required double? HouseGroundMm { get; init; }
    public required string? SiteStatus { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
    public required bool KeyMissing { get; init; }
    // What choosing real coordinates will do here (Georeferencer.Preview), null = just move.
    public required string? Georeference { get; init; }
    // What choosing each anchor will do with the site (AnchorMove.Said), by anchor.
    public required IReadOnlyDictionary<string, string> AnchorNotes { get; init; }
    public required IReadOnlyDictionary<string, double> TerrainPoints { get; init; }
    public required IReadOnlyList<LevelChoice> Levels { get; init; }
    // Levels and Jega's Terrain level: the ones the site plan can lie on.
    public required IReadOnlyList<LevelChoice> PlanLevels { get; init; }
    // Opened from Layers in the ribbon, on its tab.
    public required bool OnLayers { get; init; }
    // "Jega in the model" (Cleanup), run from the window as the user asks; the window only shows them.
    public required Func<Cleanup.Overview> Look { get; init; }
    public required Func<IReadOnlyCollection<string>, string> Clear { get; init; }
}
