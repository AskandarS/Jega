using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace Jega.Revit;

// Parts of the model's data as bytes, each by name on a DataStorage of its own (one schema for all: a new part is a
// new name, never a new schema). The bytes start with their format's version byte (Core.StoredBytes).
internal static class BlobStore
{
    // Fixed forever, as every schema in ProjectStore. One element per part, not one map of them: a shared model lends
    // whole elements, so two people can each update a part, and clearing a part is deleting its element.
    private static readonly Guid BlobGuid = new("3f6b9d2e-8c41-4a7e-b05d-e19a72c4f638");

    // Null when the model has none by that name.
    public static byte[]? Read(Document doc, string name) =>
        Find(doc, name) is { } ds ? [.. ds.GetEntity(Schema.Lookup(BlobGuid)).Get<IList<byte>>("Data")] : null;

    // Read without its copy of the bytes: Refresh and Settings ask at every run, and a part can be megabytes.
    public static bool Has(Document doc, string name) =>
        Find(doc, name) is { } ds && ds.GetEntity(Schema.Lookup(BlobGuid)).Get<IList<byte>>("Data").Count > 0;

    // More than one only after a shared model's first writes crossed.
    public static IReadOnlyList<ElementId> Storages(Document doc, string name) =>
        Schema.Lookup(BlobGuid) is { } schema
            ? [.. All(doc).Where(ds => ds.GetEntity(schema) is { } e && e.IsValid() && e.Get<string>("Name") == name).Select(ds => ds.Id)]
            : [];

    // Inside an open transaction. Over the one before, if any; its version is $data's first byte.
    public static void Write(Document doc, string name, byte[] data)
    {
        var schema = BlobSchema();
        var ds = Find(doc, name) ?? DataStorage.Create(doc);
        var e = new Entity(schema);
        e.Set("Name", name);
        e.Set("Version", data.Length > 0 ? (int)data[0] : 0);
        e.Set("WrittenBy", Core.Build.Version);
        e.Set("WrittenUtc", DateTime.UtcNow.ToString("o"));
        // Revit's Set takes the field's own type, IList<byte>, not byte[].
        e.Set<IList<byte>>("Data", data);
        ds.SetEntity(e);
    }

    // Inside an open transaction. The part goes with its DataStorage; false when there was none.
    public static bool Delete(Document doc, string name)
    {
        var all = Storages(doc, name);
        if (all.Count == 0)
        {
            return false;
        }
        doc.Delete([.. all]);
        return true;
    }

    private static IEnumerable<DataStorage> All(Document doc) =>
        new FilteredElementCollector(doc).OfClass(typeof(DataStorage)).WherePasses(new ExtensibleStorageFilter(BlobGuid)).Cast<DataStorage>();

    // The one with the lowest id, as ProjectStore.Storage: two people writing a part first, each before the other's
    // sync, make two; after syncing everyone reads and writes the same one.
    private static DataStorage? Find(Document doc, string name) =>
        Schema.Lookup(BlobGuid) is { } schema
            ? All(doc).Where(ds => ds.GetEntity(schema) is { } e && e.IsValid() && e.Get<string>("Name") == name).MinBy(ds => ds.Id.Value)
            : null;

    private static Schema BlobSchema() => ProjectStore.SchemaOf(BlobGuid, "JegaBlob",
        "Jega: one part of the site's data as bytes (Name: \"terrain\", \"context\" …; Version: the format, " +
        "also the first byte of Data; WrittenBy: Jega's version; WrittenUtc: ISO 8601). Data is gzipped, see Jega's ARCHITECTURE.md.", b =>
        {
            b.AddSimpleField("Name", typeof(string));
            b.AddSimpleField("Version", typeof(int));
            b.AddSimpleField("WrittenBy", typeof(string));
            b.AddSimpleField("WrittenUtc", typeof(string));
            b.AddArrayField("Data", typeof(byte));
        });
}
