using System.Globalization;

namespace Jega.Core;

/// <summary>Numbers as the user reads them, in texts, fields and labels on the drawing, in the language's way
/// (Language.Current: a comma in Danish). What Jega stores or writes to files stays invariant.</summary>
public static class Shown
{
    /// <summary>A length in mm as metres with three decimals: 75.600.</summary>
    public static string Metres(double mm) => (mm / 1000).ToString("0.000", Texts.Numbers);

    /// <summary>A level (DVR90) in mm as metres with two decimals: 10.25. Danmarks Højdemodel is good to about ±0.1 m,
    /// so a third decimal would claim a precision the terrain doesn't have. Under 5 mm either way: 0.00, never -0.00.</summary>
    public static string Level(double mm) => TwoDecimals(mm / 1000).ToString("0.00", Texts.Numbers);

    // Metres to be written with two decimals: under 0.005 either way 0, as .NET keeps the sign of a negative number
    // that rounds to 0 ("-0.00"), which reads as a fault. Level's rule, for the site plan's own formats too.
    internal static double TwoDecimals(double m) => Math.Abs(m) < 0.005 ? 0 : m;

    /// <summary>A level (mm) as Level writes it, back in mm: 9983 → 9980. For what is worked out from written levels
    /// (a fall), so it adds up on the drawing, as the site plan's note does (SiteplanDxf).</summary>
    public static double LevelAsWritten(double mm) =>
        double.Parse((mm / 1000).ToString("0.00", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) * 1000;

    /// <summary>A deviation in whole mm, rounded up, so it never reads less than measured: 23.4 → 24.</summary>
    public static string MmUp(double mm) => Math.Ceiling(Math.Round(mm, 6)).ToString("N0", Texts.Numbers);

    /// <summary>A fall (slope) in ‰, as Danish drawings give it, whole: 25 ‰. The terrain's ±0.1 m makes a decimal
    /// claim too much on any piece shorter than a few hundred metres.</summary>
    public static string Permille(double permille) => string.Create(Texts.Numbers, $"{permille:0} ‰");

    /// <summary>A size in bytes: whole kB under a MiB (at least 1, so a part kept never reads 0), else MB with one
    /// decimal.</summary>
    public static string Bytes(long bytes) => bytes < 1 << 20
        ? string.Create(Texts.Numbers, $"{Math.Max(1, Math.Round(bytes / 1024.0)):N0} kB")
        : string.Create(Texts.Numbers, $"{bytes / 1048576.0:0.0} MB");
}
