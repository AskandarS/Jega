using System.Text.RegularExpressions;

namespace Jega.Core.Tests;

public class GeoreferencingTests
{
    [Theory]
    [InlineData(GeoreferenceOutcome.Georeferenced, false)]
    [InlineData(GeoreferenceOutcome.Failed, true)]
    [InlineData(GeoreferenceOutcome.OtherSystem, true)]
    public void Only_georeferenced_is_not_a_problem(GeoreferenceOutcome outcome, bool problem) =>
        Assert.Equal(problem, new Georeferencing(outcome, "x").IsProblem);

    // Two languages can word two outcomes alike, and the one spoken can change between the call and the check.
    [Fact]
    public void The_outcome_decides_not_its_text()
    {
        Assert.False(new Georeferencing(GeoreferenceOutcome.Georeferenced, "Kunne ikke").IsProblem);
        Assert.True(new Georeferencing(GeoreferenceOutcome.Failed, "Georefereret").IsProblem);
    }

    // An outcome read back from a translated text: what the user reads decides what Jega does.
    private static readonly Regex AgainstText = new(@"[=!]=\s*Strings\.\w+|\bStrings\.\w+\s*[=!]=|\.Equals\(\s*Strings\.");

    [Fact]
    public void Nothing_is_decided_by_comparing_with_a_translated_text()
    {
        Assert.Matches(AgainstText, "if (real == Strings.Placement_GeoreferenceFailed)");
        Assert.DoesNotMatch(AgainstText, "problems.Add(Strings.Placement_GeoreferenceFailed);");
        Assert.Empty(LogTests.SourceFiles().Where(f => AgainstText.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName));
    }
}
