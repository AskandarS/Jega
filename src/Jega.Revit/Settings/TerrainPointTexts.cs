using Jega.Core;
using Jega.Revit.Resources;

namespace Jega.Revit;

// Each terrain point of ProjectOptions.TerrainLevels in its words, so Settings' two pages offer the same points and the
// summaries and Generate Terrain's receipt say them alike: the choice, the point in a sentence, the receipt's headline
// (a whole sentence each, so a translation needn't glue parts together).
internal static class TerrainPointTexts
{
    public sealed record Texts(string Choice, string Point, string Made);

    // A value none of them is (none Settings writes) reads as the lowest, where the Toposolid starts.
    public static Texts Of(string at) => at switch
    {
        ProjectOptions.LevelHighest => new(Strings.Levels_AtHighest, Strings.Dvr90_PointHighest, Strings.Generate_MadeHighest),
        ProjectOptions.LevelAverage => new(Strings.Levels_AtAverage, Strings.Dvr90_PointAverage, Strings.Generate_MadeAverage),
        ProjectOptions.LevelAddress => new(Strings.Levels_AtAddress, Strings.Dvr90_PointAddress, Strings.Generate_MadeAddress),
        ProjectOptions.LevelHouse => new(Strings.Levels_AtHouse, Strings.Dvr90_PointHouse, Strings.Generate_MadeHouse),
        _ => new(Strings.Levels_AtLowest, Strings.Dvr90_PointLowest, Strings.Generate_MadeLowest),
    };

    // Settings' choices, in ProjectOptions' order.
    public static (string Value, string Label)[] Choices => [.. ProjectOptions.TerrainLevels.Select(at => (at, Of(at).Choice))];
}
