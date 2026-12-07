using Jega.Core;

namespace Jega.Core.Tests;

// The numbers as the user reads them, under the invariant language the tests speak (a point, not a comma).
public class ShownTests
{
    [Theory]
    [InlineData(9983, "9.98")]
    [InlineData(-358, "-0.36")]
    [InlineData(10000, "10.00")]
    [InlineData(-1, "0.00")]
    [InlineData(-4.9, "0.00")]
    [InlineData(-5, "-0.01")]
    [InlineData(4.9, "0.00")]
    public void ALevelIsMetresWithTwoDecimals(double mm, string shown) => Assert.Equal(shown, Shown.Level(mm));

    [Theory]
    [InlineData(75600, "75.600")]
    [InlineData(1234.4, "1.234")]
    public void MetresHaveThreeDecimals(double mm, string shown) => Assert.Equal(shown, Shown.Metres(mm));

    [Theory]
    [InlineData(9983, 9980)]
    [InlineData(-358, -360)]
    [InlineData(10196, 10200)]
    public void ALevelAsWrittenIsBackInMm(double mm, double written) => Assert.Equal(written, Shown.LevelAsWritten(mm), 9);

    [Theory]
    [InlineData(25.4, "25 ‰")]
    [InlineData(0, "0 ‰")]
    [InlineData(104.1666, "104 ‰")]
    public void APermilleIsWhole(double permille, string shown) => Assert.Equal(shown, Shown.Permille(permille));

    // Float noise just over a whole mm doesn't read one more.
    [Theory]
    [InlineData(23.4, "24")]
    [InlineData(36, "36")]
    [InlineData(36.0000001, "36")]
    [InlineData(1234.2, "1,235")]
    public void ADeviationIsWholeMmRoundedUp(double mm, string shown) => Assert.Equal(shown, Shown.MmUp(mm));

    // As Cleanup.Size wrote them in Settings > Jega.
    [Theory]
    [InlineData(0, "1 kB")]
    [InlineData(1536, "2 kB")]
    [InlineData(2560, "2 kB")]
    [InlineData(1048575, "1,024 kB")]
    [InlineData(1048576, "1.0 MB")]
    [InlineData(5_500_000, "5.2 MB")]
    public void ASizeInKbOrMb(long bytes, string shown) => Assert.Equal(shown, Shown.Bytes(bytes));

    // A text's numbers in the language Jega speaks (Jega.Revit's dialogs fill theirs the same way), not the machine's.
    [Fact]
    public void A_text_is_filled_in_the_language_Jega_speaks()
    {
        Assert.Same(Language.Current, Texts.Numbers);
        Assert.Equal("1.50 m, 12,345 m²", Texts.Fill("{0:0.00} m, {1:N0} m²", 1.5, 12345));
        Assert.Equal(string.Format(Language.Current, "{0} {1:0.0}", "a", -0.25), Texts.Fill("{0} {1:0.0}", "a", -0.25));
    }
}
