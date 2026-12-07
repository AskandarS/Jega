using System.Text.Json;
using System.Text.Json.Serialization;

namespace Jega.Core;

/// <summary>
/// What Load from Address fetched for Grunden, kept in the model as JSON so Grunden opens without
/// a key or a call. Roofs, terrain and archive are not here: the model keeps them anyway (SiteFactsFetch.Facts).
/// </summary>
public sealed record FetchedFacts(SitePart<SitePlanning> Planning, SitePart<SitePlanExtras> PlanExtras, PropertyFacts Property, DateTime FetchedUtc)
{
    /// <summary>A new one when a record here changes shape; another is fetched again.</summary>
    public const int Version = 2;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter() },
    };

    // The stored shape: the version and which Jega wrote it first (ARCHITECTURE.md §5.1), then the facts.
    internal sealed record Stored(int Version, string WrittenBy, DateTime FetchedUtc, SitePart<SitePlanning> Planning,
        SitePart<SitePlanExtras> PlanExtras, PropertyFacts Property);

    public string ToJson() => JsonSerializer.Serialize(new Stored(Version, Build.Version, FetchedUtc, Planning, PlanExtras, Property), Json);

    /// <summary>Null is "fetch again", never an error for the user: the model may be written by another Jega.</summary>
    public static FetchedFacts? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(json, Json);
            return stored is { Version: Version, Planning: not null, PlanExtras: not null, Property: not null } && Complete(stored)
                ? new FetchedFacts(stored.Planning, stored.PlanExtras, stored.Property, DateTime.SpecifyKind(stored.FetchedUtc, DateTimeKind.Utc))
                : null;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            // Not logged: null is "fetch again", as for facts of another Jega.
            return null;
        }
    }

    // Every part there with its status: System.Text.Json leaves a part missing from the JSON null, which the sheet would
    // trip on. A value may be null (a failed part has none); a part and its status may not.
    private static bool Complete(Stored s)
    {
        var p = s.Property;
        var o = p.Ownership;
        SitePart?[] parts =
        [
            s.Planning.Part, s.PlanExtras.Part, p.HouseNumber?.Part, p.Parcels?.Part, p.LotParcels?.Part, p.Lot?.Part, p.Ejerlav?.Part,
            p.Buildings?.Part, p.Cases?.Part, p.Floors, p.Units?.Part,
            o?.Agricultural?.Part, o?.Condominium?.Part, o?.ForeignGround?.Part, o?.Bfe?.Part, o?.Owners?.Part,
        ];
        return parts.All(x => x is not null);
    }
}

/// <summary>
/// Nothing here throws but a cancel: a failing part, even with an answer in a shape not seen before, is Failed on its
/// own line, as the site plan and the terrain mustn't be lost for a line in Grunden.
/// </summary>
public static class SiteFactsFetch
{
    /// <summary>
    /// $log hears what the sheet doesn't show. $parcelAt finds the parcel under a point, for a lot without an address.
    /// </summary>
    public static async Task<FetchedFacts> Fetch(Func<string, CancellationToken, Task<byte[]>> get, GraphQuery graph, SiteAddress address,
        Action<string>? log = null, CancellationToken ct = default, ParcelLookup? parcelAt = null)
    {
        var planning = Guarded("Plandata", () => Plandata.Fetch(get, address.X, address.Y, ct), why => SitePart<SitePlanning>.Failed(why), ct);
        var extras = Guarded("Plandata", () => Plandata.FetchExtras(get, address.X, address.Y, ct), why => SitePart<SitePlanExtras>.Failed(why), ct);
        var property = Guarded("Datafordeleren", () => Property.Fetch(graph, address, log, ct, parcelAt), AllFailed, ct);
        await Task.WhenAll(planning, extras, property);
        return new FetchedFacts(planning.Result, extras.Result, property.Result, DateTime.UtcNow);
    }

    /// <summary>$fetched with the parts the model has itself: $site's roofs and terrain (SiteContext.FromStored).</summary>
    public static SiteFacts Facts(FetchedFacts fetched, SiteAddress address, SiteContext? site)
    {
        var p = fetched.Property;
        return new SiteFacts(address, p.HouseNumber, fetched.Planning, fetched.PlanExtras, p.Parcels, p.LotParcels, p.Lot, p.Ejerlav, p.Buildings, p.Cases,
            p.Floors, p.Units, p.Ownership, OwnSiteData.Roofs(site), OwnSiteData.Terrain(site),
            OwnSiteData.Archive(address.MunicipalityCode), fetched.FetchedUtc);
    }

    // A source or a part on its own: a FetchException is the service's, its Reason; anything else is a fault in Jega,
    // never blamed on the service (JegaFault). Under the user's $ct a call can end in another exception (the connection
    // closing): a cancel, never $failed.
    internal static async Task<T> Guarded<T>(string what, Func<Task<T>> fetch, Func<string, T> failed, CancellationToken ct)
    {
        try
        {
            return await fetch();
        }
        catch (FetchException e)
        {
            ct.ThrowIfCancellationRequested();
            Log.PartMissing(what, e);
            return failed(e.Reason);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            return failed(JegaFault(what, e));
        }
    }

    // A fault in Jega's own code while $what was read: logged with its stack trace, and the text the sheet says for it.
    internal static string JegaFault(string what, Exception e)
    {
        Log.Fault("site facts: " + what, e);
        return Texts.Fill(Resources.Strings.Fetch_JegaFault, what);
    }

    // Every property part Failed with one reason: the whole fetch fell over before the parts could say for themselves.
    private static PropertyFacts AllFailed(string why) => new(
        SitePart<string>.Failed(why),
        SitePart<IReadOnlyList<string>>.Failed(why),
        SitePart<IReadOnlyList<string>>.Failed(why),
        SitePart<SiteLot>.Failed(why),
        SitePart<string>.Failed(why),
        SitePart<IReadOnlyList<SiteBuilding>>.Failed(why),
        SitePart<IReadOnlyList<SiteCase>>.Failed(why),
        SitePart.Failed(why),
        SitePart<SiteUnits>.Failed(why),
        new SiteOwnership(SitePart<string>.Failed(why), SitePart<bool>.Failed(why), SitePart<bool>.Failed(why),
            SitePart<IReadOnlyList<string>>.Failed(why), SitePart<IReadOnlyList<int>>.Failed(why)));
}
