using Jega.Core;
using static Jega.Core.Tests.LineLevelsTests;

namespace Jega.Core.Tests;

// Language.Current is the whole process's: a test that speaks Danish runs alone, after the others, never beside them.
[CollectionDefinition(nameof(Language), DisableParallelization = true)]
public class LanguageCollection;

// The numbers as a Danish user reads them: a decimal comma and a thousands point, in texts and on the drawing.
[Collection(nameof(Language))]
public class DanishNumbersTests
{
    [Fact]
    public void Shown_and_the_terrain_line_s_labels_speak_danish()
    {
        Assert.True(Language.Use("da-DK"));
        try
        {
            Assert.Equal(("9,98", "0,00", "75,600", "1.024 kB", "5,2 MB", "25 ‰"),
                (Shown.Level(9983), Shown.Level(-1), Shown.Metres(75600), Shown.Bytes(1048575), Shown.Bytes(5_500_000), Shown.Permille(25.4)));

            var r = LineLevels.Compute(Slope(), [Piece((0, 0), (2000, 0))], 150);
            Assert.Equal(["LAV 10,15 (10,00)", "HØJ 10,35 (10,20)"], r.Vertices.Select(v => LineLabels.Level(r, v, full: true)));
            Assert.Equal("Ingen koter: linjen ligger helt uden for terrænet i modellen, op til 5,0 m fra det. Tegn den på grunden eller tæt ved den.",
                Assert.Throws<TerrainGridException>(() => LineLevels.Compute(Slope(), [Piece((6000, 0), (8000, 0))])).Message);
        }
        finally
        {
            Language.Reset();
        }
    }

    [Fact]
    public void Just_off_the_terrain_the_danish_label_says_under_0_1_m()
    {
        Assert.True(Language.Use("da-DK"));
        try
        {
            Assert.Equal("Ingen koter: linjen ligger helt uden for terrænet i modellen, under 0,1 m fra det. Tegn den på grunden eller tæt ved den.",
                Assert.Throws<TerrainGridException>(() => LineLevels.Compute(Slope(), [Piece((3010, 0), (3040, 0))])).Message);
        }
        finally
        {
            Language.Reset();
        }
    }
}
