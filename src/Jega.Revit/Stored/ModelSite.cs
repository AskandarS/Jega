using Autodesk.Revit.DB;
using Jega.Core;

namespace Jega.Revit;

// The one way into the site the model keeps: SiteContext.FromStored of what ProjectStore holds, only $parts taken out
// and unpacked. The terrain comes from StoredTerrain's cache, which the terrain lines' updater keeps warm on every edit.
internal static class ModelSite
{
    // A log step like the fetch, as unpacking a large site takes time too. $swallows: the caller goes on without an
    // unreadable part, so it is logged here; otherwise the caller throws (Unreadable) and it is logged where caught.
    // Once per command either way; the terrain is StoredTerrain's to log.
    public static SiteContext Read(Document doc, ModelState state, SiteParts parts, bool swallows) => Core.Log.Step("read", step =>
    {
        var site = Unpacked(doc, state, parts, swallows);
        step.Add("missing", site.Missing.Count);
        return site;
    }, ("what", "site"), ("parts", int.PopCount((int)parts)));

    private static SiteContext Unpacked(Document doc, ModelState state, SiteParts parts, bool swallows)
    {
        var kept = state.Site;
        // A terrain of one's own has no address point; its 0,0 is then the terrain's.
        var (x, y) = (kept?.AddressE ?? 0, kept?.AddressN ?? 0);
        var origin = state.Origin;
        var site = SiteContext.FromStored(x, y, ProjectStore.ReadStored(doc, parts & ~SiteParts.Terrain), origin, parts & ~SiteParts.Terrain);
        foreach (var (part, why) in site.Missing.Where(m => swallows && m.Value != SiteContext.NotKept))
        {
            if (Core.Log.Once(Said(part, why)))
            {
                Core.Log.Warn("stored part unreadable", ("part", part), ("why", why));
            }
        }
        if (!parts.HasFlag(SiteParts.Terrain))
        {
            return site;
        }
        return StoredTerrain.TryGet(doc, out _, out var grid, out var problem)
            ? site.WithTerrain(grid, origin)
            : site with { Missing = new Dictionary<string, string>(site.Missing) { [StoredBytes.TerrainName] = problem } };
    }

    // The exception for a reader that can't go on without $part to throw, carrying why it is missing.
    public static StoredDataException Unreadable(SiteContext site, string part)
    {
        var why = site.Missing.GetValueOrDefault(part) ?? SiteContext.NotKept;
        return Core.Log.SaidOnceAs(new StoredDataException(why), Said(part, why));
    }

    // Shared by the readers that swallow a part and those that throw it, so a command says it once.
    private static string Said(string part, string why) => $"part unreadable {part} {why}";
}
