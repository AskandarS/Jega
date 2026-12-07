namespace Jega.Core.Tests;

// Revit's receipts where a wording carries what the user must do (the texts are Revit's, read from its resx).
public class ReceiptTextsTests
{
    // Cancelled in Refresh, the masses stay while the lot and the frame move, and nothing runs Refresh again by itself.
    [Theory]
    [InlineData("Strings.resx", "not moved", "Refresh again")]
    [InlineData("Strings.da.resx", "ikke flyttet", "Kør Opdater igen")]
    public void A_cancelled_Refresh_says_the_neighbouring_buildings_were_not_moved(string resx, string notMoved, string again)
    {
        var text = Text(resx, "Refresh_ContextStopped");
        Assert.Contains(notMoved, text);
        Assert.Contains(again, text);
    }

    // A failure leaves them as a cancel does, but comes back at every Refresh: no "again" (the advice follows it).
    [Theory]
    [InlineData("Strings.resx", "not moved", "apart", "again")]
    [InlineData("Strings.da.resx", "ikke flyttet", "forskudt", "igen")]
    public void A_failed_Refresh_says_the_neighbouring_buildings_were_not_moved_without_asking_to_run_it_again(string resx,
        string notMoved, string apart, string again)
    {
        var text = Text(resx, "Refresh_ContextFailed");
        Assert.Contains(notMoved, text);
        Assert.Contains(apart, text);
        Assert.DoesNotContain(again, text);
    }

    // The Danish texts say "Fortryd (Ctrl+Z)", one word for it everywhere; Ctrl+Z finds it in an English Revit too.
    [Fact]
    public void The_danish_texts_say_fortryd_not_undo()
    {
        var said = System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Revit", "Strings.da.resx")).Root!
            .Elements("data").Where(d => System.Text.RegularExpressions.Regex.IsMatch(d.Element("value")!.Value, @"\b(Undo|Redo)\b"))
            .Select(d => (string?)d.Attribute("name"));
        Assert.Empty(said);
    }

    // A failed redraw at Settings' OK says what to check in the user's language, with no slot for .NET's own text (that
    // goes to jega.log only), and that nothing was saved.
    [Theory]
    [InlineData("Strings.resx", "weren't saved")]
    [InlineData("Strings.da.resx", "ikke gemt")]
    public void A_failed_redraw_says_what_to_check_and_nothing_saved(string resx, string notSaved)
    {
        foreach (var fault in Enum.GetValues<RedrawFault>())
        {
            var (text, next) = (Text(resx, $"Settings_Redraw{fault}"), Text(resx, $"Settings_Redraw{fault}Next"));
            Assert.Contains(notSaved, text);
            Assert.DoesNotContain("{0}", text + next);
        }
    }

    // The Toposolid's receipt says the inside's tolerance as it is, in mm, and a tolerance in part mm is never rounded.
    [Theory]
    [InlineData("Strings.resx", "en-GB", 25, "The Toposolid lies within 25 mm of the height model's points.")]
    [InlineData("Strings.da.resx", "da-DK", 25, "Toposolid'en ligger højst 25 mm fra højdemodellens punkter.")]
    [InlineData("Strings.da.resx", "da-DK", 17.5, "Toposolid'en ligger højst 17,5 mm fra højdemodellens punkter.")]
    public void The_receipt_says_the_Toposolid_lies_within_the_tolerance_in_mm(string resx, string culture, double mm, string said) =>
        Assert.Equal(said, string.Format(System.Globalization.CultureInfo.GetCultureInfo(culture), Text(resx, "Generate_Within"), mm));

    // With the budget hit, the worst in whole mm (Shown.MmUp).
    [Theory]
    [InlineData("Strings.resx", "en-GB", "lie up to 36 mm off it.")]
    [InlineData("Strings.da.resx", "da-DK", "ligger op til 36 mm fra den.")]
    public void The_budget_hit_says_the_worst_in_mm(string resx, string culture, string said) =>
        Assert.Contains(said, string.Format(System.Globalization.CultureInfo.GetCultureInfo(culture), Text(resx, "Generate_BudgetHit"),
            20000, "36"));

    // Draw Lot Boundary without its holes says how many, as Generate Terrain does, and gives no cause: the holes were
    // moved off the boundary, so what Revit refused is not known.
    [Theory]
    [InlineData("Strings.resx", "en-GB", "the 2 parcels", "touches")]
    [InlineData("Strings.da.resx", "da-DK", "de 2 jordstykker", "rører")]
    public void The_lot_boundary_without_holes_says_how_many_and_no_cause(string resx, string culture, string two, string cause)
    {
        var (many, one) = (Text(resx, "LotEdge_WithoutHoles"), Text(resx, "LotEdge_WithoutHolesOne"));
        Assert.Contains(two, string.Format(System.Globalization.CultureInfo.GetCultureInfo(culture), many, 2));
        Assert.DoesNotContain("{0}", one);
        Assert.DoesNotContain(cause, many + one);
    }

    private static string Text(string resx, string name) =>
        System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Revit", resx)).Root!
            .Elements("data").Single(d => (string?)d.Attribute("name") == name).Element("value")!.Value;
}
