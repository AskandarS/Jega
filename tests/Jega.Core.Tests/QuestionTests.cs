namespace Jega.Core.Tests;

// Revit's dialogs can't be shown here; what can be held is that every question is built in one place (Ui.Ask), so
// they all have the same Cancel, footer and order of choices.
public class QuestionTests
{
    [Fact]
    public void Every_question_with_choices_is_built_by_Ui_Ask()
    {
        var ui = Path.Combine("src", "Jega.Revit", "Windows", "Ui.cs");
        Assert.Empty(LogTests.SourceFiles()
            .Where(f => !f.EndsWith(ui, StringComparison.Ordinal) && File.ReadAllText(f).Contains("AddCommandLink(", StringComparison.Ordinal))
            .Select(Path.GetFileName));
    }
}
