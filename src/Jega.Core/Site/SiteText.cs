using System.Globalization;
using Jega.Core.Resources;

namespace Jega.Core;

// Core's texts in a language of their own (the sheet's Site_*, the plan's Drawing_*), and the sheet's numbers as the
// mails write them.
internal static class SiteText
{
    public static string Get(string key, CultureInfo c) =>
        Strings.ResourceManager.GetString(key, c) ?? throw new InvalidOperationException($"No text {key} in Core's Strings.");

    public static string Fill(CultureInfo c, string key, params object?[] args) => string.Format(c, Get(key, c), args);

    // As many decimals as it has, thousands grouped (173875 → "173.875" in Danish).
    public static string Number(double v, CultureInfo c) => v.ToString("#,0.##########", c);

    public static string Percent(double v, CultureInfo c) => Fill(c, "Site_Percent", Number(v, c));

    public static string M2(double? v, CultureInfo c) => v is { } x ? Number(x, c) + " m²" : Get("Site_Unknown", c);

    public static string Down(SitePart part, CultureInfo c) =>
        string.IsNullOrEmpty(part.Why) ? Get("Site_DownNoWhy", c) : Fill(c, "Site_Down", part.Why);

    public static string Capital(string s, CultureInfo c) => s.Length == 0 ? s : char.ToUpper(s[0], c) + s[1..];

    // To run on in a line, but an abbreviation ("SOP: Minirenseanlæg", "BBR") stays as it is.
    public static string LowerFirst(string s, CultureInfo c) =>
        s.Length == 0 || (s.Length > 1 && char.IsUpper(s[1])) ? s : char.ToLower(s[0], c) + s[1..];

    public static string Code(SiteCodeText codes, string list, int code, CultureInfo c) =>
        codes(list, code, c) ?? Fill(c, "Site_Code", code);
}
