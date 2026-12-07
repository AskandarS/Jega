# Add a field from GraphQL to Plandata

How a field of Datafordeleren's registers (DAR, BBR, Matriklen) gets from the GraphQL answer onto the Plandata sheet,
step by step, with one field as the example: BBR's `byg500Notatlinjer`, the municipality's note on a building, shown as "BBR-notat: …" under the building. The names in the text below are checked against the code
(`DocsTests` reads this file too); the code blocks are copied from the code, and only the names in the C# ones are
checked, so look at them when the code changes. For a layer of the site plan, or a new part of the site, see `docs/ARCHITECTURE.md` ("How to add a source or a
part"); for Plandata.dk's WFS, see the end of this file.

The way, in one line: the catalogue (`Net/Sources.cs`) asks for the field → `Site/Property.cs` fetches the nodes →
`Formats/PropertyRows.cs` reads the field into a record in `Site/SiteFacts.cs` → the sheet (`Site/Sheet/`) says it in
the language spoken (`Site_*` in both resx) → the facts are kept in the model as JSON (`FetchedFacts`) → the tests.

## 1. Ask for it: the catalogue

Each entity's fields are one constant in `Net/Sources.cs`: `Sources.BbrBuildingFields` for `BBR_Bygning`,
`Sources.BbrFloorFields` for `BBR_Etage`, `Sources.MatParcelFields` for `MAT_Jordstykke`, `Sources.DarHouseNumberFields`
for `DAR_Husnummer` and so on. Add the field's name there, as the register's schema spells it:

```csharp
public const string BbrBuildingFields = "byg007Bygningsnummer … byg030Vandforsyning byg031Afloebsforhold byg500Notatlinjer grund";
```

- **Check the name first.** One field the register doesn't have makes Datafordeleren refuse the whole query, and the
  whole part (all the buildings) goes missing with its reason. Try the query with your key in Datafordeleren's GraphQL
  explorer, or with `SiteFetcher.Graph` (the survey uses it), before you add it.
- **The register's version** is `Sources.Bbr` (`BBR/v3`), `Sources.Dar`, `Sources.Mat`; a field that only exists in
  another version is a new version for the whole register, not a line here.
- A field of another entity (one Jega doesn't fetch yet) also needs a call in `Site/Property.cs`: see 2.

## 2. Fetch it: `Property`

`Site/Property.cs` fetches the property's parts through Datafordeleren's GraphQL (`GraphQuery`, the network
injected), each part with the parts it needs: the house number, the parcels, the lot, the buildings, the floors, the
cases, the units, the ownership. A field of an entity Jega already asks for needs nothing here: the nodes come back
with it. The buildings, for example, are asked by parcel and by house number:

```csharp
var onLot = parcels.Count == 0 ? [] : await In(graph, Sources.Bbr, "BBR_Bygning", "jordstykke", parcels, Sources.BbrBuildingFields, ct);
```

A new entity is a new call here with its own `SitePart` (ok / failed with why / skipped), so a fault in it fails only
that part: the sheet says "couldn't be fetched" on its line (`Site_Down`, with the reason), and the rest stands. A new part must also be
listed in `FetchedFacts`' check of a stored JSON (`Complete` in `Site/SiteFactsFetch.cs`), or an older model's facts
without it trip the sheet.

## 3. Read it: `PropertyRows` and the record

`Formats/PropertyRows.cs` turns the nodes into the records of `Site/SiteFacts.cs`, as pure functions. Read the field
with the JSON readers there, never with your own: `Str` (text; null when missing or null), `Num` and `Int` (numbers,
also as text, only finite; "1e400" is none), `IsSet` (set at all). Where the readers differ is listed in
`JsonFieldsTests`, and why stands at each.

```csharp
// The municipality's free text, as BBR has it; blank is none.
Notes: Str(b, "byg500Notatlinjer") is { } notes && notes.Trim() is { Length: > 0 } n ? n : null);
```

Give the record (`SiteBuilding`, `SiteParcel`, `SiteLot` …) a field for it, **last and with a default**
(`string? Notes = null`): the facts are stored in the model as JSON (6), and an older model's JSON has no such field.
Codes stay codes (an `int?`, never a guessed text); unknown stays null, never 0.

A code list (BBR's afløb, vand, anvendelse …) is data in `Site/BbrCodes.cs`, Danish as BBR has it, English with the
code (`BbrCodes.Text`); not in resx.

## 4. Say it: the sheet

The sheet is built in `Site/Sheet/` from the facts, in the language spoken: `SheetOverview.cs` (the Summary's lines,
in a fixed order), `SheetPlans.cs`, `SheetBuildings.cs`, `SheetRight.cs`, put together by
`SiteSheetBuilder.cs`. A line is a `SiteLine` (label, text, kind: normal, heading, warning, down …). The note went
under each building, in `SheetBuildings.Buildings`:

```csharp
if (!string.IsNullOrWhiteSpace(b.Notes))
{
    lines.Add(new("", Fill(c, "Site_NotesLine", b.Notes.Trim())));
}
```

- **A warning** (an NB line: needs a permit, check before the sketch, good to know) is a rule in `Site/SiteRules.cs`
  with its weight (`SiteObsLevel`) and source, as a pure function with its test; the sheet only shows what the rules
  give.
- **Copy** takes the sheet as text (`SiteSheetText`), so a new line is in it by itself.
- Say what the data have, not what the law says ("not given in Plandata.dk", never "no adopted plan"); see
  `docs/GLOSSARY.da.md` for the words.

## 5. The texts, in both languages

Every text the user sees is a `Site_*` entry in Core's `Resources/Strings.resx` (English) **and** `Strings.da.resx`
(Danish), the same key in both, one whole sentence with its `{0}`, never glued from pieces. Put a new key beside its
kin, not at the end of the file. The note's:

```xml
<data name="Site_NotesLine" xml:space="preserve"><value>BBR note: "{0}"</value></data>          <!-- Strings.resx -->
<data name="Site_NotesLine" xml:space="preserve"><value>BBR-notat: "{0}"</value></data>          <!-- Strings.da.resx -->
```

## 6. Older models: the stored facts

Load from Address keeps the facts in the model as JSON (`FetchedFacts.ToJson`, the `facts` part, `version` 2), so
Plandata opens without a key or a call. A model loaded before your field has facts without it:

- **A new field with a default** (3) reads as null from an older JSON (as `NegativeFloorsM2` and `BasementUnknownM2`
  do): the sheet must say nothing then, or "fetch again" where the line can't stand without it. The same goes for a
  node the register sends without the field (`PropertyTests.Missing_new_fields_map_to_null`).
- **A new part** always goes into `Complete` (2): an older JSON without it reads as null, and Plandata asks to load
  again. That is enough; it needs no new version.
- **An existing field that changes** its name or its meaning is a new `FetchedFacts.Version`: facts of another version
  read as null, and Plandata asks to load again. Raise the version only then. Say either in the CHANGELOG's upgrading
  notes.
- Fetch Again in the window shows fresh facts at once, without storing them; Load from Address stores them.

## 7. The tests

All without a key or a network:

- **The reading:** a node with the field, and one without it, in `PropertyTests` (the note:
  `PropertyTests.Water_drainage_and_notes_from_the_node`, `PropertyTests.Node_mapped_to_the_fact_sheet`). The recorded
  answers of the test case are in `tests/Jega.Core.Tests/Data/skagens-museum-bbr-*.json` (`-dar-`, `-mat-`): record a
  new entity's answer there only for the public test case, never a client's address.
- **The query:** if you changed what is asked (a new entity, a new filter), the exact GraphQL in
  `DatafordelerQueryTests`.
- **The sheet:** the line in both languages in `SiteSheetTests`; a rule in `SiteRulesTests`.
- **The stored facts:** a case in `SiteFactsFetchTests` that a stored JSON without the field still reads and shows.
- **Against the real services:** `PropertyLiveTests` with `JEGA_DATAFORDELER_KEY` set, and the survey
  (`dotnet run --project tools/SiteSurvey -- sheets`, `tools/SiteSurvey/README.md`) over many addresses: how often the
  field is there, and whether the part still comes back for all of them.

## Plandata.dk instead of Datafordeleren

Plandata.dk's layers are WFS, not GraphQL, and take no key. A layer's fields are its `Plandata.Layer` in
`Net/Sources.cs` (`PlanLayers`: zone, kommuneplanramme, lokalplan, delområde; `PlanExtras`: proposals and guidelines),
the names as Plandata.dk spells them (`bebygpct`, `maxetager`, `doklink` …). `Site/Plandata.cs` reads them with its own
readers on Jega's rules (`Plandata.Number`, `Plandata.Text`, `Plandata.Code`, `Plandata.Truthy`, and `Plandata.Bare`
for a number written with its own word) into `SitePlanning` (`SitePlanFrame`, `SiteLocalPlan`, `SiteSubarea`) or
`SitePlanExtras`; then 4 to 7 as above, with the recorded answers in `skagens-museum-plandata-*.json` and
`PlandataTests`.
