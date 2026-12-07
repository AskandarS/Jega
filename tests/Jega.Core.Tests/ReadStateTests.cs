using System.Text.RegularExpressions;

namespace Jega.Core.Tests;

// The model's Jega data is read once per command (ProjectStore.ReadState, a ModelState) and handed on, so a command
// never mixes what it read before a write with what it reads after. Read in the source, as Revit can't run here.
public class ReadStateTests
{
    // Outside ProjectStore only by its name: a using static of it would get past this.
    private static readonly Regex PartRead =
        new(@"\bProjectStore\.(ReadOptions|ReadSite|ReadFrame|ReadCoordinatesBefore|ReadAnchored|ReadAnchorOffset)\s*\(|\busing\s+static\s+[\w.]*ProjectStore\s*;");

    private static readonly Regex StateRead = new(@"\bProjectStore\.ReadState\s*\(");

    // Where Revit calls Jega outside a command's Run, or a window inside one has written: they read for themselves.
    private static readonly Dictionary<string, int> StateReaders = new()
    {
        ["JegaCommand.cs"] = 1,
        ["App.cs"] = 1,
        ["AboutCommand.cs"] = 1,
        ["TerrainLineUpdater.cs"] = 1,
        ["WorkDirectionCommand.cs"] = 1,
        ["Keys.cs"] = 1,
    };

    private static List<string> OutsideProjectStore()
    {
        var revit = $"{Path.DirectorySeparatorChar}Jega.Revit{Path.DirectorySeparatorChar}";
        return LogTests.SourceFiles().Where(f => f.Contains(revit, StringComparison.Ordinal)
            && !Path.GetFileName(f).StartsWith("ProjectStore", StringComparison.Ordinal)).ToList();
    }

    [Fact]
    public void The_six_parts_are_read_only_in_ProjectStore()
    {
        Assert.Matches(PartRead, "var frame = ProjectStore.ReadFrame(doc);");
        Assert.Matches(PartRead, "var stored = ProjectStore.ReadOptions(doc, out var unreadable);");
        Assert.Matches(PartRead, "using static Jega.Revit.ProjectStore;");
        Assert.DoesNotMatch(PartRead, "var surroundings = SiteplanRedraw.ReadSite(doc, state);");
        Assert.DoesNotMatch(PartRead, "var state = ProjectStore.ReadState(doc);");
        Assert.Empty(OutsideProjectStore()
            .SelectMany(f => File.ReadLines(f).Where(l => PartRead.IsMatch(l)).Select(l => $"{Path.GetFileName(f)}: {l.Trim()}")));
    }

    [Fact]
    public void The_state_is_read_only_where_Revit_calls_Jega()
    {
        var found = OutsideProjectStore()
            .Select(f => (Name: Path.GetFileName(f), Count: StateRead.Matches(File.ReadAllText(f)).Count))
            .Where(n => n.Count > 0).ToDictionary(n => n.Name, n => n.Count);
        Assert.Equal(StateReaders.OrderBy(n => n.Key), found.OrderBy(n => n.Key));
    }
}
