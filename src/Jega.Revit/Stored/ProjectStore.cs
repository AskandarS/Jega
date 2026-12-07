using Autodesk.Revit.DB;
using Autodesk.Revit.DB.ExtensibleStorage;

namespace Jega.Revit;

// The terrain itself is ReadTerrain's.
internal sealed record ProjectSettings(string FileName, string FilePath, string ImportedUtc, int LastOffsetMm, int SamplingMm);

// Extensible Storage on DataStorage elements (the site's parts as bytes in BlobStore). Also marks the elements Jega
// draws, so a new run replaces them instead of adding more.
internal static partial class ProjectStore
{
    // Fixed forever: a new layout gets a new GUID and SchemaVersion, never a changed schema under the same GUID.
    // Every schema is readable by anyone and written only by Jega (VendorId, the .addin's): another add-in or a
    // script can read what Jega keeps, not change it. The site's stored parts and their schemas: ProjectStore.Parts.cs.
    private static readonly Guid MarkGuid = new("ebc7dc20-447c-4c69-8b5d-9d32f778d837");
    // The Settings window's options (Core.ProjectOptions) as one JSON field: new options need no new schema.
    private static readonly Guid OptionsGuid = new("1824e7c3-73d0-4a0d-9a6c-981333f878dd");
    // The site: what Load from Address knows (the lot, the house's terrain, the address point in UTM32) and
    // where the site was laid last (Laying.Lay).
    private static readonly Guid SiteGuid = new("d97cbc99-2292-4224-a94a-fb07e100c303");
    // On the Toposolid: what it was made from and at which DVR90 of Revit's 0, so a new run can keep or move it.
    private static readonly Guid BuiltGuid = new("b9862aa3-2091-475b-b5d8-d4e4b9491752");
    // On each terrain line label: the lines it is for (their UniqueIds), so the updater finds the labels of a line
    // deleted or taken out of Jega's styles, whoever drew it and whenever.
    private static readonly Guid LabelLinesGuid = new("c882cb01-b098-4bc6-95f9-489bf8988ed2");
    // Beside the mark: the element it was put on (its UniqueId). Revit copies both with the element, so a copy the user
    // made (a Toposolid for the design) has another's id and isn't taken for Jega's, nor deleted when Jega's is made again.
    private static readonly Guid OwnerGuid = new("cccaf877-a02a-44cc-955b-4dab6684b7cd");
    // On the site plan import: the turn its drawing was given (SiteplanDxf.Write's turnDeg, a plan drawn in the
    // project's working direction), so the site's north is the import's own turn plus this (SiteplanMark.North).
    private static readonly Guid DrawnTurnGuid = new("5b0a7c1e-3d2f-4a86-9c41-7e2d6f8b1a93");
    private const int SchemaVersion = 1;
    // The .addin's VendorId (Jega.Revit.csproj): Revit lets only an add-in with this id write Jega's schemas.
    internal const string VendorId = "JEGA";

    // Once per command (JegaCommand) and where Revit calls Jega outside one; the command hands it on. The six parts are
    // private, so nothing reads them past the state (ReadStateTests).
    public static Core.ModelState ReadState(Document doc) =>
        new(ReadOptions(doc, out var unreadable), unreadable, ReadSite(doc), ReadFrame(doc), ReadAnchored(doc), ReadAnchorOffset(doc),
            ReadCoordinatesBefore(doc));

    // The defaults when none are saved; $unreadable: settings are stored but couldn't be read, so these are the defaults.
    private static Core.ProjectOptions ReadOptions(Document doc, out bool unreadable) =>
        Core.ProjectOptions.FromJson(Schema.Lookup(OptionsGuid) is { } schema && Storage(doc, schema) is { } ds
            ? ds.GetEntity(schema).Get<string>("Json") : null, out unreadable);

    // Inside an open transaction.
    public static Core.ModelState WriteOptions(Document doc, Core.ModelState state, Core.ProjectOptions options)
    {
        var schema = OptionsSchema();
        var ds = Storage(doc, schema) ?? DataStorage.Create(doc);
        var e = new Entity(schema);
        e.Set("Json", options.ToJson());
        ds.SetEntity(e);
        return state with { Options = ReadOptions(doc, out var unreadable), OptionsUnreadable = unreadable };
    }

    // Every schema of Jega's alike (see the GUIDs above), found if the model or session has it, else built.
    // $documentation word for word as models have it (null: none): the same GUID must build the same schema, its text too.
    internal static Schema SchemaOf(Guid guid, string name, string? documentation, Action<SchemaBuilder> fields)
    {
        if (Schema.Lookup(guid) is { } existing)
        {
            return existing;
        }
        var b = new SchemaBuilder(guid);
        b.SetSchemaName(name);
        b.SetVendorId(VendorId);
        b.SetReadAccessLevel(AccessLevel.Public);
        b.SetWriteAccessLevel(AccessLevel.Vendor);
        if (documentation is not null)
        {
            b.SetDocumentation(documentation);
        }
        fields(b);
        return b.Finish();
    }

    private static Schema OptionsSchema() => SchemaOf(OptionsGuid, "JegaOptions",
        "Jega: the project's settings from the Settings window, as JSON (Jega.Core.ProjectOptions).", b => b.AddSimpleField("Json", typeof(string)));

    private static void TextFields(SchemaBuilder b, params string[] fields)
    {
        foreach (var field in fields)
        {
            b.AddSimpleField(field, typeof(string));
        }
    }

    // Null if Load from Address hasn't run here.
    private static Core.SiteData? ReadSite(Document doc)
    {
        if (SiteEntity(doc) is not { } e || e.Get<string>("Address").Length == 0)
        {
            return null;
        }
        var lot = e.Get<string>("Lot").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split(','))
            .Where(p => p.Length == 2 && Number(p[0]) is not null && Number(p[1]) is not null)
            .Select(p => new Core.PointMm(Number(p[0])!.Value, Number(p[1])!.Value)).ToList();
        return new Core.SiteData(e.Get<string>("Address"), lot, Number(e.Get<string>("HouseGroundMm")), Number(e.Get<string>("AddressE")), Number(e.Get<string>("AddressN")));
    }

    // Inside an open transaction. $lotMm: mm from the site's 0,0; $e, $n: the address point, UTM32 m.
    public static Core.ModelState WriteSite(Document doc, Core.ModelState state, string address, double e, double n,
        IEnumerable<Core.PointMm> lotMm, double? houseGroundMm)
    {
        UpdateSite(doc, entity =>
        {
            entity.Set("Address", address);
            entity.Set("AddressE", Text(e));
            entity.Set("AddressN", Text(n));
            entity.Set("Lot", string.Join(";", lotMm.Select(p => $"{Text(p.X)},{Text(p.Y)}")));
            entity.Set("HouseGroundMm", houseGroundMm is { } h ? Text(h) : "");
        });
        return state with { Site = ReadSite(doc) };
    }

    // Where the site was laid last (Refresh, Load from Address, a new anchor): its 0,0 (internal feet) and north
    // (radians counter-clockwise from project north); null if never laid.
    private static (double X, double Y, double Angle)? ReadFrame(Document doc) =>
        SiteEntity(doc) is { } e && Number(e.Get<string>("FrameX")) is { } x && Number(e.Get<string>("FrameY")) is { } y
            && Number(e.Get<string>("FrameAngle")) is { } a ? (x, y, a) : null;

    // Inside an open transaction. Said in jega.log with who wrote it ($by, filled in by the compiler), so a frame that
    // turns back (0° under an import at 11°) can be traced. Every write returns $state with its part read back, so the
    // command goes on with what a new read would give.
    public static Core.ModelState WriteFrame(Document doc, Core.ModelState state, double x, double y, double angle,
        [System.Runtime.CompilerServices.CallerMemberName] string by = "")
    {
        // Formatted on its own: a nested $"…" takes the machine's culture before the outer one sees it.
        var was = ReadFrame(doc) is { } f ? Core.Log.Text($"{Core.Angles.Signed(Core.Angles.ToDegrees(f.Angle)):0.###}°") : "none";
        Core.Log.Info($"Frame written by {by}: {Units.MmFromFeet(x):0},{Units.MmFromFeet(y):0} mm, {Core.Angles.Signed(Core.Angles.ToDegrees(angle)):0.###}° (was {was})");
        UpdateSite(doc, entity =>
        {
            entity.Set("FrameX", Text(x));
            entity.Set("FrameY", Text(y));
            entity.Set("FrameAngle", Text(angle));
        });
        return state with { Frame = ReadFrame(doc) };
    }

    private static Entity? SiteEntity(Document doc) =>
        Schema.Lookup(SiteGuid) is { } schema && Storage(doc, schema) is { } ds ? ds.GetEntity(schema) : null;

    // The site and the frame are written at different times: each keeps the other's fields.
    private static void UpdateSite(Document doc, Action<Entity> edit)
    {
        var schema = SiteSchema();
        var ds = Storage(doc, schema) ?? DataStorage.Create(doc);
        var e = ds.GetEntity(schema);
        if (!e.IsValid())
        {
            e = new Entity(schema);
            foreach (var field in schema.ListFields())
            {
                e.Set(field.FieldName, "");
            }
        }
        edit(e);
        ds.SetEntity(e);
    }

    private static Schema SiteSchema() => SchemaOf(SiteGuid, "JegaSite",
        "Jega: the site from Load from Address (lot in mm from the address point, house terrain mm DVR90, " +
        "address point UTM32 m) and the situationsplan import's last place (internal feet, radians). Numbers as text.",
        b => TextFields(b, "Address", "AddressE", "AddressN", "Lot", "HouseGroundMm", "FrameX", "FrameY", "FrameAngle"));

    // Left in older models, unread; never reuse these GUIDs: JegaOrientationBefore 7c1e4b2a-5f83-4d6e-9a17-2b8c0d3e6f41,
    // JegaImportOrigin af005244-bbdc-47e4-952f-51661c55c2a5.

    // The project's own shared coordinates before Jega gave it real ones ("real coordinates", Georeferencer.Apply),
    // so leaving that anchor can put them back (Settings). Its own schema: a schema can't get new fields once it's in
    // a model.
    private static readonly Guid CoordinatesGuid = new("b0aad07a-258f-4622-ac88-923444aaac6e");

    // Shared east/west and north/south of Revit's 0 in feet, the angle to true north in radians; null if none.
    private static (double EastWest, double NorthSouth, double Angle)? ReadCoordinatesBefore(Document doc) => ReadPosition(doc, CoordinatesGuid);

    // Inside an open transaction. Null forgets it.
    public static Core.ModelState WriteCoordinatesBefore(Document doc, Core.ModelState state, (double EastWest, double NorthSouth, double Angle)? before)
    {
        WritePosition(doc, CoordinatesGuid, "JegaCoordinatesBefore", "the project's shared coordinates before Jega gave it real ones", before);
        return state with { CoordinatesBefore = ReadCoordinatesBefore(doc) };
    }

    private static (double EastWest, double NorthSouth, double Angle)? ReadPosition(Document doc, Guid guid) =>
        Schema.Lookup(guid) is { } schema && Storage(doc, schema) is { } ds && ds.GetEntity(schema) is var e
        && Number(e.Get<string>("EastWest")) is { } ew && Number(e.Get<string>("NorthSouth")) is { } ns && Number(e.Get<string>("Angle")) is { } a
            ? (ew, ns, a) : null;

    private static void WritePosition(Document doc, Guid guid, string name, string what, (double EastWest, double NorthSouth, double Angle)? before)
    {
        var schema = PositionSchema(guid, name, what);
        var ds = Storage(doc, schema) ?? DataStorage.Create(doc);
        var e = new Entity(schema);
        e.Set("EastWest", before is { } b ? Text(b.EastWest) : "");
        e.Set("NorthSouth", before is { } n ? Text(n.NorthSouth) : "");
        e.Set("Angle", before is { } a ? Text(a.Angle) : "");
        ds.SetEntity(e);
    }

    private static Schema PositionSchema(Guid guid, string name, string what) => SchemaOf(guid, name,
        $"Jega: {what} (shared E/W and N/S of Revit's 0 in feet, angle in radians). Numbers as text; empty = none kept.",
        b => TextFields(b, "EastWest", "NorthSouth", "Angle"));

    // Where "Keep the site plan in place" holds the site's 0,0, from the Revit anchor (internal feet): a neighbour
    // loaded with "Keep the old place" lies its true offset from the first address, and Refresh mustn't pull it onto the
    // first one's place. Its own schema, as above.
    private static readonly Guid AnchorOffsetGuid = new("e2f70f4d-f319-43ba-bbbb-65d58c69b38a");

    // Internal feet; null: none, on the anchor.
    private static (double X, double Y)? ReadAnchorOffset(Document doc) =>
        Schema.Lookup(AnchorOffsetGuid) is { } schema && Storage(doc, schema) is { } ds && ds.GetEntity(schema) is var e
        && Number(e.Get<string>("X")) is { } x && Number(e.Get<string>("Y")) is { } y
            ? (x, y) : null;

    // Inside an open transaction. Null forgets it.
    public static Core.ModelState WriteAnchorOffset(Document doc, Core.ModelState state, (double X, double Y)? offset)
    {
        if (offset is null && Schema.Lookup(AnchorOffsetGuid) is null)
        {
            return state with { AnchorOffset = ReadAnchorOffset(doc) };
        }
        var schema = AnchorOffsetSchema();
        var ds = Storage(doc, schema) ?? DataStorage.Create(doc);
        var e = new Entity(schema);
        e.Set("X", offset is { } a ? Text(a.X) : "");
        e.Set("Y", offset is { } b ? Text(b.Y) : "");
        ds.SetEntity(e);
        return state with { AnchorOffset = ReadAnchorOffset(doc) };
    }

    private static Schema AnchorOffsetSchema() => SchemaOf(AnchorOffsetGuid, "JegaAnchorOffset",
        "Jega: where the site plan's anchor is held, from the Revit anchor (internal feet), after a neighbour " +
        "address kept its true offset. Numbers as text; empty = on the anchor.",
        b => TextFields(b, "X", "Y"));

    // Where the site belongs from its anchor (SiteTarget.Of), beside the frame above, which is only where it was laid
    // last: so moving the Survey Point or the Project Base Point moves it, whatever became of the import. Its own
    // schema, as above.
    private static readonly Guid AnchoredGuid = new("9d3b6e17-52a8-4c0f-b1e4-6a7c2f80d935");

    // Null if none kept (a model from before). X, Y stored in internal feet, kept in mm.
    private static Core.Anchored? ReadAnchored(Document doc)
    {
        if (Schema.Lookup(AnchoredGuid) is not { } schema || Storage(doc, schema) is not { } ds || ds.GetEntity(schema) is not { } e)
        {
            return null;
        }
        double? N(string field) => Number(e.Get<string>(field));
        return N("X") is { } x && N("Y") is { } y && N("Turn") is { } turn && N("SiteE") is { } siteE && N("SiteN") is { } siteN
            && N("North") is { } north
            ? new Core.Anchored(e.Get<string>("Anchor"), Units.MmFromFeet(x), Units.MmFromFeet(y), turn, siteE, siteN, north, e.Get<string>("By"))
            : null;
    }

    // Inside an open transaction. Said in jega.log with who wrote it, as WriteFrame.
    public static Core.ModelState WriteAnchored(Document doc, Core.ModelState state, Core.Anchored kept)
    {
        Core.Log.Info($"Anchored written by {kept.By}: {kept.Anchor}, {kept.X:0},{kept.Y:0} mm, {Core.Angles.Signed(Core.Angles.ToDegrees(kept.Turn)):0.###}°");
        var schema = AnchoredSchema();
        var ds = Storage(doc, schema) ?? DataStorage.Create(doc);
        var e = new Entity(schema);
        e.Set("Anchor", kept.Anchor);
        e.Set("X", Text(Units.FeetFromMm(kept.X)));
        e.Set("Y", Text(Units.FeetFromMm(kept.Y)));
        e.Set("Turn", Text(kept.Turn));
        e.Set("SiteE", Text(kept.SiteE));
        e.Set("SiteN", Text(kept.SiteN));
        e.Set("North", Text(kept.North));
        e.Set("By", kept.By);
        ds.SetEntity(e);
        return state with { Anchored = ReadAnchored(doc) };
    }

    private static Schema AnchoredSchema() => SchemaOf(AnchoredGuid, "JegaSiteAnchored",
        "Jega: where the site belongs from the anchor Settings > Georeference chose (Anchor): the offset along the " +
        "anchor's east and north (internal feet, X, Y), the turn from its north (radians, Turn); its 0,0 in the shared " +
        "coordinates then (mm, SiteE, SiteN) and true north then (radians, North); who wrote it (By). Numbers as text.",
        b => TextFields(b, "Anchor", "X", "Y", "Turn", "SiteE", "SiteN", "North", "By"));

    private static string Text(double v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    private static double? Number(string s) =>
        double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : null;

    // Inside a transaction. A fingerprint of its inputs and the DVR90 of Revit's 0 then (mm), so a new run can keep or
    // move it.
    public static void WriteBuilt(Element element, string inputs, double dvr90Mm)
    {
        var e = new Entity(BuiltSchema());
        e.Set("Inputs", inputs);
        e.Set("Dvr90Mm", dvr90Mm.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        element.SetEntity(e);
    }

    // Null: not made by Jega.
    public static (string Inputs, double Dvr90Mm)? ReadBuilt(Element element)
    {
        if (Schema.Lookup(BuiltGuid) is not { } schema || element.GetEntity(schema) is not { } e || !e.IsValid()
            || !double.TryParse(e.Get<string>("Dvr90Mm"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var mm))
        {
            return null;
        }
        return (e.Get<string>("Inputs"), mm);
    }

    private static Schema BuiltSchema() => SchemaOf(BuiltGuid, "JegaBuilt",
        "Jega: what a Toposolid was made from (a fingerprint) and the DVR90 of Revit's 0 then (mm, as text).",
        b => TextFields(b, "Inputs", "Dvr90Mm"));

    // Inside a transaction. $own: only this element is Jega's, not a copy of it (one Jega makes again and deletes: the
    // Toposolid, the frame); without it a copy is Jega's too (a terrain line copied is a terrain line).
    public static void Mark(Element element, string role, bool own = false)
    {
        var e = new Entity(MarkSchema());
        e.Set("Role", role);
        element.SetEntity(e);
        if (own)
        {
            var owner = new Entity(OwnerSchema());
            owner.Set("Element", element.UniqueId);
            element.SetEntity(owner);
        }
    }

    // Inside a transaction.
    public static void Unmark(Element element)
    {
        foreach (var guid in new[] { MarkGuid, OwnerGuid, DrawnTurnGuid })
        {
            if (Schema.Lookup(guid) is { } schema)
            {
                element.DeleteEntity(schema);
            }
        }
    }

    // Inside a transaction. Degrees counter-clockwise, SiteplanDxf.Write's turnDeg; 0 = drawn true north up.
    public static void WriteDrawnTurn(Element import, double degrees)
    {
        var e = new Entity(DrawnTurnSchema());
        e.Set("TurnDeg", Text(degrees));
        import.SetEntity(e);
    }

    // 0 for one drawn true north up, or from before the turn was kept, or imported by hand.
    public static double ReadDrawnTurn(Element import) =>
        Schema.Lookup(DrawnTurnGuid) is { } schema && import.GetEntity(schema) is { } e && e.IsValid()
            && Number(e.Get<string>("TurnDeg")) is { } degrees ? degrees : 0;

    private static Schema DrawnTurnSchema() => SchemaOf(DrawnTurnGuid, "JegaSiteplanTurn",
        "Jega: the turn the site plan import's drawing was given (degrees counter-clockwise, as text): " +
        "its north is the import's own turn plus this.",
        b => TextFields(b, "TurnDeg"));

    // Not a copy of one.
    public static bool Is(Element element, string role) =>
        Schema.Lookup(MarkGuid) is { } schema && element.GetEntity(schema) is { } e && e.IsValid() && e.Get<string>("Role") == role
        && !IsCopy(element);

    // In any view; copies the user made of them left out.
    public static List<Element> Marked(Document doc, string role, Type ofClass) =>
        WithRole(doc, role, ofClass).Where(el => !IsCopy(el)).ToList();

    // Marked, but not Jega's (left alone).
    public static int Copies(Document doc, string role, Type ofClass) => WithRole(doc, role, ofClass).Count(IsCopy);

    // For jega.log when the import with this role isn't found: every import (linked CAD too), its mark and, in a shared
    // model, its workset, holder and the central's say, so none marked can be told from two, or from a copy. Reads only.
    public static string TraceImports(Document doc, string role)
    {
        var mark = Schema.Lookup(MarkGuid);
        var owner = Schema.Lookup(OwnerGuid);
        var imports = new FilteredElementCollector(doc).OfClass(typeof(ImportInstance)).Cast<ImportInstance>().ToList();
        var lines = new List<string>
        {
            $"{role} import not found: {imports.Count} imports, {Marked(doc, role, typeof(ImportInstance)).Count} marked " +
            $"{role}, {Copies(doc, role, typeof(ImportInstance))} copies; schemas loaded: mark {mark is not null}, " +
            $"owner {owner is not null}; shared {doc.IsWorkshared}{Central(doc)}",
        };
        foreach (var import in imports)
        {
            var marked = mark is not null && import.GetEntity(mark) is { } m && m.IsValid() ? m.Get<string>("Role") : "no mark";
            var own = owner is not null && import.GetEntity(owner) is { } o && o.IsValid()
                ? o.Get<string>("Element") == import.UniqueId ? "own" : $"copy of {o.Get<string>("Element")}"
                : "no owner";
            lines.Add($"  {import.Id} {import.UniqueId} \"{doc.GetElement(import.GetTypeId())?.Name}\": {marked}, {own}, " +
                      $"linked {import.IsLinked}, view-specific {import.ViewSpecific}{SharedState(doc, import)}");
        }
        return string.Join("\n", lines);
    }

    // The central model's path, for jega.log; "" in a model that isn't shared.
    private static string Central(Document doc)
    {
        if (!doc.IsWorkshared)
        {
            return "";
        }
        try
        {
            return $", central \"{ModelPathUtils.ConvertModelPathToUserVisiblePath(doc.GetWorksharingCentralModelPath())}\"";
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException e)
        {
            // Not logged: it goes into the log line it is for.
            return $", central unread ({e.Message})";
        }
    }

    // An element's workset, who holds it and whether the central has a newer one, for jega.log; "" in a model that
    // isn't shared.
    private static string SharedState(Document doc, Element element)
    {
        if (!doc.IsWorkshared)
        {
            return "";
        }
        try
        {
            var workset = doc.GetWorksetTable().GetWorkset(element.WorksetId).Name;
            var status = WorksharingUtils.GetCheckoutStatus(doc, element.Id, out var holder);
            return $", workset \"{workset}\", {status}{(string.IsNullOrEmpty(holder) ? "" : $" ({holder})")}, " +
                   $"central {WorksharingUtils.GetModelUpdatesStatus(doc, element.Id)}";
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException e)
        {
            // Not logged: it goes into the log line it is for.
            return $", shared state unread ({e.Message})";
        }
    }

    private static IEnumerable<Element> WithRole(Document doc, string role, Type ofClass)
    {
        if (Schema.Lookup(MarkGuid) is not { } schema)
        {
            return [];
        }
        // Only elements with Jega's mark are read: the updater asks on every line drawn, in models with thousands.
        return new FilteredElementCollector(doc).OfClass(ofClass).WherePasses(new ExtensibleStorageFilter(MarkGuid))
            .Where(el => el.GetEntity(schema) is { } e && e.IsValid() && e.Get<string>("Role") == role);
    }

    // Carries the mark of another element (Mark's $own): a copy of it. No owner kept: Jega's, as a copy is too.
    private static bool IsCopy(Element element) =>
        Schema.Lookup(OwnerGuid) is { } schema && element.GetEntity(schema) is { } e && e.IsValid() && e.Get<string>("Element") != element.UniqueId;

    // Inside a transaction. $lines: the UniqueIds of the lines the label is for.
    public static void MarkLines(Element label, IEnumerable<string> lines)
    {
        var e = new Entity(LabelLinesSchema());
        e.Set("Lines", string.Join(" ", lines));
        label.SetEntity(e);
    }

    // Made since Jega kept the lines; older ones are made again by Refresh. In $view only, or in every view.
    public static IEnumerable<Element> LabelsWithLines(Document doc, ElementId? view = null) =>
        Schema.Lookup(LabelLinesGuid) is null
            ? []
            : (view is null ? new FilteredElementCollector(doc) : new FilteredElementCollector(doc, view))
                .WherePasses(new ExtensibleStorageFilter(LabelLinesGuid)).WhereElementIsNotElementType().ToList();

    // By UniqueId; none for a label from before.
    public static string[] LinesOf(Element label) =>
        Schema.Lookup(LabelLinesGuid) is { } schema && label.GetEntity(schema) is { } e && e.IsValid()
            ? e.Get<string>("Lines").Split(' ', StringSplitOptions.RemoveEmptyEntries)
            : [];

    // The one with the lowest id. Two people writing a schema for the first time in a shared model, each before the
    // other's sync, give it two DataStorage; by the lowest id everyone reads and writes the same one after syncing (a
    // collector's order isn't promised), and the other's first write is passed over.
    private static DataStorage? Storage(Document doc, Schema schema) =>
        new FilteredElementCollector(doc).OfClass(typeof(DataStorage)).Cast<DataStorage>()
            .Where(ds => ds.GetEntity(schema).IsValid())
            .MinBy(ds => ds.Id.Value);

    private static Schema MarkSchema() => SchemaOf(MarkGuid, "JegaElement", null, b => TextFields(b, "Role"));

    private static Schema OwnerSchema() => SchemaOf(OwnerGuid, "JegaOwner",
        "Jega: the element Jega's mark was put on (UniqueId); on another element it is a copy, not Jega's.",
        b => TextFields(b, "Element"));

    private static Schema LabelLinesSchema() => SchemaOf(LabelLinesGuid, "JegaLabelLines",
        "Jega: the terrain lines a label is for, by UniqueId, space separated.", b => TextFields(b, "Lines"));
}
