using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;
using Jega.Core;

namespace Jega.Revit;

// The site's four stored parts: the terrain, the context (with the surface), the surroundings and Grunden's facts. Kept
// as bytes in BlobStore (Core.StoredBytes). The text an older Jega kept them as is never read: it goes when the part is
// written, or cleared with its bytes ("Jega in the model" greys out a part kept only as text).
internal static partial class ProjectStore
{
    // The terrain's settings ("Csv", an older Jega's terrain, is written "").
    private static readonly Guid SettingsGuid = new("629cadf7-f6d3-44f6-9fb7-43d609f9558f");
    // An older Jega: each JSON part in a schema of its own. Only deleted now.
    private static readonly Guid ContextGuid = new("3ec034ae-fb35-495e-8a49-d9e0ede1479f");
    private static readonly Guid SurroundingsGuid = new("ec4fbd4c-c87b-4dde-96e3-5770d089ecd3");
    private static readonly Guid SiteFactsGuid = new("7f2c4e9a-1b6d-4a83-9e57-c0d3a8f15b26");

    private static readonly (string Name, Guid Old)[] JsonParts =
        [(StoredBytes.ContextName, ContextGuid), (StoredBytes.SurroundingsName, SurroundingsGuid), (StoredBytes.FactsName, SiteFactsGuid)];

    public static ProjectSettings? Read(Document doc) => ReadWithStorage(doc)?.Settings;

    // With the DataStorage: StoredTerrain keeps its grid by it and ImportedUtc.
    public static (ProjectSettings Settings, ElementId Storage)? ReadWithStorage(Document doc)
    {
        var schema = Schema.Lookup(SettingsGuid);
        if (schema is null || Storage(doc, schema) is not { } ds)
        {
            return null;
        }
        var e = ds.GetEntity(schema);
        return (new ProjectSettings(e.Get<string>("FileName"), e.Get<string>("FilePath"), e.Get<string>("ImportedUtc"),
            e.Get<int>("LastOffsetMm"), e.Get<int>("SamplingMm")), ds.Id);
    }

    // Null when there are no bytes; TerrainGridException when they can't be read.
    public static TerrainGrid? ReadTerrain(Document doc) => StoredBytes.ReadTerrain(KeptPart(doc, StoredBytes.TerrainName));

    // The four parts as the model keeps them, for SiteContext.FromStored and StoredParts; only those holding $parts
    // (null: all), the others null, so a reader never takes out bytes it doesn't need.
    public static StoredSite ReadStored(Document doc, SiteParts? parts = null)
    {
        bool Asked(string name) => parts is not { } p || StoredSite.Holds(p, name);
        Kept? Part(string name) => Asked(name) ? KeptPart(doc, name) : null;
        return new(Part(StoredBytes.SurroundingsName), Part(StoredBytes.TerrainName), Part(StoredBytes.ContextName), Part(StoredBytes.FactsName));
    }

    // Whether the model keeps the JSON part $name (StoredBytes names) at all, without unpacking it.
    public static bool Has(Document doc, string name) => BlobStore.Has(doc, name);

    // Inside an open transaction. The settings schema's CSV field stays (a schema's layout is fixed), always "".
    public static void Write(Document doc, ProjectSettings s)
    {
        var schema = SettingsSchema();
        var ds = Storage(doc, schema) ?? DataStorage.Create(doc);
        var e = new Entity(schema);
        e.Set("SchemaVersion", SchemaVersion);
        e.Set("Csv", "");
        e.Set("FileName", s.FileName);
        // The name only, never where it was on this PC: the .rvt gets sent on. The field stays: a schema's layout is fixed.
        e.Set("FilePath", s.FileName);
        e.Set("ImportedUtc", s.ImportedUtc);
        e.Set("LastOffsetMm", s.LastOffsetMm);
        e.Set("SamplingMm", s.SamplingMm);
        // Unused (ProjectOptions.FloorDvr90Mm keeps it, also without a terrain); the field stays.
        e.Set("Dvr90OverrideMm", "");
        ds.SetEntity(e);
    }

    // Inside an open transaction. Mm, level = terrain + offset; the labels are made again with it ($labels false: the
    // caller makes them once for all its changes). Why they couldn't be (TerrainLines.Update), or null.
    public static string? WriteOffset(Document doc, Core.ModelState state, int offsetMm, bool labels = true)
    {
        if (Read(doc) is not { } stored || stored.LastOffsetMm == offsetMm)
        {
            return null;
        }
        Write(doc, stored with { LastOffsetMm = offsetMm });
        return labels ? TerrainLines.Update(doc, state) : null;
    }

    // Inside an open transaction. $source: the file's name, never its folder (the .rvt gets sent on), or the address it
    // was fetched for. The project's offset is kept.
    public static void WriteTerrain(Document doc, TerrainGrid grid, string source)
    {
        var previous = Read(doc);
        BlobStore.Write(doc, StoredBytes.TerrainName, StoredBytes.Terrain(grid));
        Write(doc, new ProjectSettings(source, source, DateTime.UtcNow.ToString("o"), previous?.LastOffsetMm ?? 0, (int)EdgeSampler.DefaultStep));
    }

    // Inside an open transaction, as every Write and Clear of a part: it was for another address.
    public static void ClearContext(Document doc) => ClearJson(doc, StoredBytes.ContextName, ContextGuid);

    public static void WriteContext(Document doc, string json) => WriteJson(doc, StoredBytes.ContextName, ContextGuid, json);

    public static void WriteSurroundings(Document doc, string json) => WriteJson(doc, StoredBytes.SurroundingsName, SurroundingsGuid, json);

    public static void WriteSiteFacts(Document doc, string json) => WriteJson(doc, StoredBytes.FactsName, SiteFactsGuid, json);

    // They were for another load.
    public static void ClearSiteFacts(Document doc) => ClearJson(doc, StoredBytes.FactsName, SiteFactsGuid);

    // Its bytes', the text an older Jega kept, and for the terrain its settings (without a terrain they are for
    // nothing): deleting them all clears the part.
    public static IReadOnlyList<ElementId> Storages(Document doc, string part)
    {
        var old = part == StoredBytes.TerrainName ? SettingsGuid : JsonParts.FirstOrDefault(p => p.Name == part).Old;
        return [.. BlobStore.Storages(doc, part), .. old == Guid.Empty ? [] : AllOf(doc, old)];
    }

    private static Kept? KeptPart(Document doc, string name) => Kept.Of(BlobStore.Read(doc, name));

    // As bytes; the text an older Jega kept goes with its DataStorage.
    private static void WriteJson(Document doc, string name, Guid old, string json)
    {
        BlobStore.Write(doc, name, StoredBytes.Json(json));
        DeleteAll(doc, old);
    }

    private static void ClearJson(Document doc, string name, Guid old)
    {
        BlobStore.Delete(doc, name);
        DeleteAll(doc, old);
    }

    // Every DataStorage with this schema: two people writing it first in a shared model can have made two.
    private static void DeleteAll(Document doc, Guid guid)
    {
        var all = AllOf(doc, guid);
        if (all.Count > 0)
        {
            doc.Delete([.. all]);
        }
    }

    private static List<ElementId> AllOf(Document doc, Guid guid) =>
        Schema.Lookup(guid) is { } schema
            ? new FilteredElementCollector(doc).OfClass(typeof(DataStorage)).WherePasses(new ExtensibleStorageFilter(guid))
                .Where(ds => ds.GetEntity(schema).IsValid()).Select(ds => ds.Id).ToList()
            : [];

    private static Schema SettingsSchema() => SchemaOf(SettingsGuid, "JegaSettings",
        "Jega: the terrain grid (CSV text, mm, DVR90) and the project's last used settings.", b =>
        {
            b.AddSimpleField("SchemaVersion", typeof(int));
            b.AddSimpleField("Csv", typeof(string));
            b.AddSimpleField("FileName", typeof(string));
            b.AddSimpleField("FilePath", typeof(string));
            b.AddSimpleField("ImportedUtc", typeof(string));
            b.AddSimpleField("LastOffsetMm", typeof(int));
            b.AddSimpleField("SamplingMm", typeof(int));
            // Unused, always "" (ProjectOptions.FloorDvr90Mm); kept, as a schema's layout is fixed.
            b.AddSimpleField("Dvr90OverrideMm", typeof(string));
        });
}
