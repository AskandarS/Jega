namespace Jega.Core.Tests;

public class FeatureFieldsTests
{
    private static Feature With(string field, string? value) =>
        new([], value is null ? [] : new Dictionary<string, string> { [field] = value });

    [Theory]
    [InlineData("612", 612.0)]
    [InlineData(" 612 ", 612.0)]
    [InlineData("612.5", 612.5)]
    [InlineData("6,12", null)]
    [InlineData("\u00a0612", null)]
    [InlineData("1e400", null)]
    [InlineData("NaN", null)]
    [InlineData("abc", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void The_registered_area_is_a_number_as_written_invariant(string? value, double? expected) =>
        Assert.Equal(expected, With("registreretAreal", value).RegisteredAreaM2);

    [Theory]
    [InlineData("BBRUUID")]
    [InlineData("id.lokalId")]
    public void An_empty_or_missing_id_is_none(string field)
    {
        string? Read(Feature f) => field == "BBRUUID" ? f.BbrUuid : f.LokalId;
        Assert.Equal("0a1b", Read(With(field, "0a1b")));
        Assert.Null(Read(With(field, "")));
        Assert.Null(Read(With(field, null)));
    }

    [Fact]
    public void A_lot_without_a_number_has_an_empty_one()
    {
        Assert.Equal("12a", With("matrikelnummer", "12a").LotNumber);
        Assert.Equal("", With("matrikelnummer", null).LotNumber);
    }
}
