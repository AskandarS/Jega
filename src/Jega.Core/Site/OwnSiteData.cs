namespace Jega.Core;

/// <summary>
/// The sheet's parts from what Load from Address kept in the model (the roofs and the terrain), nothing
/// fetched or guessed. Skipped here means the project hasn't the data, not a failure: the window leaves the section out.
/// </summary>
public static class OwnSiteData
{
    /// <summary>
    /// The municipalities' building case archives. WebLager can't be linked to an address or
    /// a municipality, so it goes to the front page.
    /// </summary>
    public static IReadOnlyDictionary<int, (string Name, string System, string Url)> Archives { get; } = new Dictionary<int, (string, string, string)>
    {
        [101] = ("Københavns Kommune", "FilArkiv", "https://public.filarkiv.dk/101"),
        [151] = ("Ballerup Kommune", "FilArkiv", "https://public.filarkiv.dk/151"),
        [161] = ("Glostrup Kommune", "WebLager", "https://weblager.dk/"),
        [201] = ("Allerød Kommune", "FilArkiv", "https://public.filarkiv.dk/201"),
        [336] = ("Stevns Kommune", "FilArkiv", "https://public.filarkiv.dk/336"),
        [461] = ("Odense Kommune", "WebLager", "https://weblager.dk/"),
        [480] = ("Nordfyns Kommune", "FilArkiv", "https://public.filarkiv.dk/480"),
        [561] = ("Esbjerg Kommune", "WebLager", "https://weblager.dk/"),
        [661] = ("Holstebro Kommune", "WebLager", "https://weblager.dk/"),
        [740] = ("Silkeborg Kommune", "FilArkiv", "https://public.filarkiv.dk/740"),
        [746] = ("Skanderborg Kommune", "FilArkiv", "https://public.filarkiv.dk/746"),
        [791] = ("Viborg Kommune", "FilArkiv", "https://public.filarkiv.dk/791"),
        [810] = ("Brønderslev Kommune", "FilArkiv", "https://public.filarkiv.dk/810"),
        [851] = ("Aalborg Kommune", "WebLager", "https://weblager.dk/"),
        [860] = ("Hjørring Kommune", "FilArkiv", "https://public.filarkiv.dk/"),
    };

    /// <summary>The kommunekode of the lot at the address point, as Matriklen writes it ("0813").</summary>
    public static string? MunicipalityCode(SiteContext? site) =>
        site?.OwnLot?.Props.GetValueOrDefault("kommunekode")?.Trim() is { Length: > 0 } code ? code : null;

    /// <summary>
    /// Name, system and link null for a municipality not in Archives (the window then says where to look); null for a
    /// code that isn't digits ("ukendt").
    /// </summary>
    public static SiteArchive? Archive(string? municipalityCode)
    {
        if (municipalityCode is not { Length: > 0 } code || !code.All(char.IsAsciiDigit))
        {
            return null;
        }
        return int.TryParse(code, out var number) && Archives.TryGetValue(number, out var hit)
            ? new SiteArchive(code, hit.Name, hit.System, hit.Url)
            : new SiteArchive(code, null, null, null);
    }

    /// <summary>Largest first, as in the mail; each one's ground from $site's Terrain when it has one. Skipped also for
    /// surroundings kept before the roofs were.</summary>
    public static SitePart<IReadOnlyList<SiteRoof>> Roofs(SiteContext? site)
    {
        if (site?.Roofs is not { } kept)
        {
            return Skipped<IReadOnlyList<SiteRoof>>();
        }
        var dtm = site.Terrain;
        var roofs = new List<SiteRoof>();
        foreach (var roof in kept)
        {
            // One without its GeoDanmark outline has no area and is left out.
            if (BuildingHeights.BuildingOf(roof, site.Buildings ?? []) is not { } building)
            {
                continue;
            }
            var ring = building.Rings[0];
            roofs.Add(new SiteRoof(roof.X, roof.Y, building.BbrUuid,
                Math.Abs(Geometry.Area(ring)), roof.Ridge, roof.Eave, dtm is null ? null : BuildingHeights.GroundAtCorners(ring, dtm)));
        }
        return SitePart<IReadOnlyList<SiteRoof>>.Ok([.. roofs.OrderByDescending(r => r.AreaM2)]);
    }

    /// <summary>m DVR90. The lot as the site plan's note gives it (BuildingHeights.LotRange); along the largest building
    /// the figure Settings offers for ±0.00 (BuildingHeights.HouseGround).</summary>
    public static SitePart<SiteTerrain> Terrain(SiteContext? site)
    {
        if (site?.Terrain is not { } dtm || site.OwnLot?.Rings is not { } lot)
        {
            return Skipped<SiteTerrain>();
        }
        // Under 4 cells the lot is too small to say anything of.
        if (BuildingHeights.LotRange(dtm, lot, atLeast: 4) is not var (lowest, highest))
        {
            return Skipped<SiteTerrain>();
        }
        var buildings = site.Buildings ?? [];
        var low = BuildingHeights.House(buildings, lot) is { } house ? BuildingHeights.GroundAtCorners(house, dtm) : null;
        var high = BuildingHeights.HouseGround(buildings, lot, dtm) / 1000;
        return SitePart<SiteTerrain>.Ok(new SiteTerrain(lowest, highest,
            low is null || high is null ? null : low, low is null || high is null ? null : high));
    }

    // Not had, nothing failed: Skipped without a why.
    private static SitePart<T> Skipped<T>() => new(new SitePart(SitePartStatus.Skipped), default);
}
