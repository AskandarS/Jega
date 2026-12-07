using System.Globalization;
using Jega.Core;

namespace Jega.Core.Tests;

// What Settings' fields read, as Fields.Int and Fields.Number read it in Revit (worked out by hand from them).
public class TypedTests
{
    [Theory]
    [InlineData("12", 12)]
    [InlineData(" +5 ", 5)]
    [InlineData("-5", -5)]
    [InlineData("1.0", null)]
    [InlineData("1 000", null)]
    [InlineData("", null)]
    public void AWholeNumber(string text, int? n) => Assert.Equal(n, Typed.Int(text));

    [Theory]
    [InlineData("2.5", 2.5)]
    [InlineData("2,5", 2.5)]
    [InlineData(" 7 ", 7.0)]
    [InlineData("-0.4", -0.4)]
    [InlineData("1,000", null)]
    [InlineData("1,00", 1.0)]
    [InlineData("1.000", 1.0)]
    [InlineData("1,000.5", null)]
    [InlineData("abc", null)]
    public void ADecimalInEnglish(string text, double? v) => Assert.Equal(v, Typed.Number(text, CultureInfo.InvariantCulture));

    [Theory]
    [InlineData("2,5", 2.5)]
    [InlineData("2.5", 2.5)]
    [InlineData("1.000", null)]
    [InlineData("1,000", 1.0)]
    public void ADecimalInDanish(string text, double? v) => Assert.Equal(v, Typed.Number(text, CultureInfo.GetCultureInfo("da-DK")));

    [Fact]
    public void TheLanguageSpokenByDefault() => Assert.Null(Typed.Number("1,000"));

    // Not a number a field can hold: NaN would reach Revit's Survey Point as "changed", infinity as a height.
    [Theory]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("-Infinity")]
    [InlineData("∞")]
    [InlineData("-∞")]
    public void NothingEndlessIsANumber(string text)
    {
        Assert.Null(Typed.Number(text, CultureInfo.InvariantCulture));
        Assert.Null(Typed.Number(text, CultureInfo.GetCultureInfo("da-DK")));
    }
}
