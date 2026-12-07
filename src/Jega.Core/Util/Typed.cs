using System.Globalization;

namespace Jega.Core;

/// <summary>Numbers as the user types them in a field (Settings); null when the text isn't one.</summary>
public static class Typed
{
    /// <summary>A whole number, with a leading sign.</summary>
    public static int? Int(string text) =>
        int.TryParse(text.Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;

    /// <summary>A decimal number with either mark as the decimal one (2,5 or 2.5). $shown: the field's language (null:
    /// Language.Current).</summary>
    // Not the other language's mark before three last digits: 1,000 in English or 1.000 in Danish is a thousand to
    // whoever typed it, not 1.
    public static double? Number(string text, CultureInfo? shown = null)
    {
        text = text.Trim();
        var other = (shown ?? Texts.Numbers).NumberFormat.NumberDecimalSeparator == "," ? '.' : ',';
        var at = text.IndexOf(other);
        var thousands = at >= 0 && text.Length - at == 4 && text[(at + 1)..].All(char.IsDigit);
        // .NET reads "NaN" and "Infinity" as numbers; no field takes one.
        return !thousands && double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && double.IsFinite(v) ? v : null;
    }
}
