using System.Globalization;
using System.Text;

namespace Jega.Core;

/// <summary>
/// A SiteSheet as plain text for Kopiér and the live tests' reports: one writer, so what is tested is what the user
/// copies. Also the names the window and the text share.
/// </summary>
public static class SiteSheetText
{
    /// <summary>The overview, OBS and links; with $details also every section.</summary>
    public static string Plain(string address, SiteSheet sheet, DateTime fetchedUtc, CultureInfo c, bool details = false)
    {
        var nl = Environment.NewLine;
        // A line's own breaks as "; ", without a full stop before them ("… på adressen.; Kommuneplanramme" read wrong).
        static string OneLine(string text)
        {
            var parts = text.Replace("\r\n", "\n").Split('\n');
            return string.Join("; ", parts.Select((t, i) => i < parts.Length - 1 ? t.TrimEnd('.') : t));
        }
        static string Labelled(SiteLine l) => l.Label.Length == 0 ? WithNote(l) : $"{l.Label}: {WithNote(l)}";
        // The note in brackets after the text, as plain text has no grey italic; alone without a text.
        static string WithNote(SiteLine l) => l.Note is not { Length: > 0 } note ? OneLine(l.Text)
            : l.Text.Length == 0 ? OneLine(note)
            : $"{OneLine(l.Text)} ({OneLine(note)})";
        var o = sheet.Overview;
        var sb = new StringBuilder();
        sb.Append(address).Append(nl).Append(nl);
        sb.Append(o.Title.ToUpper(c)).Append(nl);
        foreach (var line in o.Facts)
        {
            sb.Append(Labelled(line)).Append(nl);
        }
        sb.Append(nl);
        if (o.Obs.Count == 0)
        {
            sb.Append(NoObs(c)).Append(nl);
        }
        // By name: Check and Know are both "Info", one group.
        foreach (var group in o.Obs.GroupBy(x => GroupName(x.Level, c)))
        {
            sb.Append(group.Key.ToUpper(c)).Append(nl);
            foreach (var x in group)
            {
                sb.Append("- ").Append(OneLine(x.Text)).Append(" (").Append(x.Source).Append(')').Append(nl);
            }
            sb.Append(nl);
        }
        if (o.Links.Count > 0)
        {
            sb.Append(Links(c).ToUpper(c)).Append(nl);
            foreach (var link in o.Links)
            {
                sb.Append(link.Label).Append(": ").Append(link.Url).Append(nl);
            }
            sb.Append(nl);
        }
        if (details)
        {
            foreach (var section in sheet.Sections)
            {
                sb.Append(section.Title.ToUpper(c)).Append(nl);
                foreach (var line in section.Lines)
                {
                    sb.Append(Labelled(line)).Append(nl);
                    foreach (var link in line.Links ?? [])
                    {
                        sb.Append("  ").Append(link.Label).Append(": ").Append(link.Url).Append(nl);
                    }
                }
                sb.Append(nl);
            }
        }
        if (sheet.Credit.Length > 0)
        {
            sb.Append(OneLine(sheet.Credit)).Append(nl);
        }
        return sb.Append(Fetched(fetchedUtc, c)).Append(nl).ToString();
    }

    public static string GroupName(SiteObsLevel level, CultureInfo c) => SiteText.Get(level switch
    {
        SiteObsLevel.Permit => "Site_GroupPermit",
        SiteObsLevel.Check => "Site_GroupCheck",
        _ => "Site_GroupKnow",
    }, c);

    public static string ObsTitle(int count, CultureInfo c) => SiteText.Fill(c, "Site_ObsTitle", count);

    public static string Links(CultureInfo c) => SiteText.Get("Site_LabelLinks", c);

    public static string Details(CultureInfo c) => SiteText.Get("Site_Details", c);

    public static string NoObs(CultureInfo c) => SiteText.Get("Site_NoObs", c);

    /// <summary>In local time, and dd.MM.yyyy whatever the language, as the sheet writes dates.</summary>
    public static string Fetched(DateTime utc, CultureInfo c) => SiteText.Fill(c, "Site_FetchedAt",
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture));
}
