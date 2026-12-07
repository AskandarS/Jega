# Jega architecture

For the people who maintain Jega: how it is built, where things live, and what must not be broken. File references are
paths under `src/`; line numbers are left out on purpose, so the document doesn't go stale with every edit.
`DocsTests` reads the inline code spans and C# blocks here: a file must exist, a Type.Member of Jega's must be declared
in that type and a member's member in the type the first gives (Revit's and .NET's must be names in Jega's code), and a
type named alone must be Jega's, a name in the code or a name the code says as data (a resx key, a schema's name). A
file or a member that goes from the code fails the build's tests until it goes from here too.

One window, several names: the button `Ribbon_SiteFacts` and its window read "Plandata"; in the code its data is
`SiteFacts` and its sheet `SiteSheet` (`SiteSheetBuilder`), in comments and here "Grunden". The class `Plandata` is only the
client for Plandata.dk. The terms are in `docs/GLOSSARY.da.md`.

Contents: 1 Projects and the whole · 2 Source map · 3 Commands · 4 From address to Toposolid · 5 What is stored where ·
6 Coordinates, units and elevations · 7 Texts · 8 Transactions, Undo, the updater and the log · 9 Build, test, deploy ·
10 Invariants · 11 Pitfalls and known limits

---

## 1. Projects and the whole

```mermaid
flowchart LR
  subgraph SV["Public services (HTTPS)"]
    DF[("Datafordeleren<br/>WFS: Matriklen, GeoDanmark<br/>WCS: Danmarks Højdemodel<br/>GraphQL: DAR, BBR, MAT")]
    AV[("Adressevælger")]
    PD[("Plandata.dk WFS")]
  end
  subgraph CORE["Jega.Core: net8.0, no Revit, tested"]
    NET["Net/<br/>ServiceHttp: Log → Retry → Timeout<br/>one client per service"]
    HUB["Site/SiteHub.Get<br/>every part side by side;<br/>one that can be done without<br/>is left out with its reason"]
    CTX["SiteContext<br/>the one shape of a site"]
    MAKE["what is made of it:<br/>Siteplan/ the DXF · Terrain/ CSV, Toposolid points, roofs<br/>Site/ the facts and the sheet"]
    DEC["the decisions, on values:<br/>Placing/ · Settings/ · Terrain/<br/>RefreshPlan, SettingsPlan, ToposolidDecision …"]
    FMT["the stored formats:<br/>Stored/StoredBytes · Formats/SurroundingsJson · Site/Context"]
  end
  subgraph REV["Jega.Revit: Revit's thread"]
    CMD["Commands/ via JegaCommand:<br/>read ModelState once → ask Core → write"]
    WIN["Windows/ AddressWindow, WorkWindow:<br/>the work off Revit's thread"]
    PLC["Placing/ Placement, Laying, SiteTarget:<br/>site mm ↔ internal feet"]
    STO["Stored/ ProjectStore, ModelSite"]
  end
  MODEL[("The model<br/>Extensible Storage: JegaBlob × 4, JegaSite,<br/>JegaOptions, JegaSiteAnchored …<br/>the import, Toposolid, masses, labels")]
  DF <--> NET
  AV <--> NET
  PD <--> NET
  NET --> HUB --> CTX --> MAKE
  CTX --> FMT
  WIN --> HUB
  CMD --> WIN
  CMD --> DEC
  CMD --> PLC --> MODEL
  CMD --> STO
  FMT --> STO
  STO <--> MODEL
  STO -->|"FromStored: only the parts asked for"| CTX
```

A command reads the model's Jega data once (`ModelState`), asks Core what to do (a record or an enum, tested), runs
the slow work off Revit's thread in a window (`WorkWindow`, `AddressWindow`), and writes in one Undo, going on with the
state its writes return. Everything Jega fetches goes through one hub into one shape of a site (`SiteContext`), and
everything it reads back from the model comes out in that same shape (`SiteContext.FromStored`, `ModelSite.Read`), so
the DXF, the terrain and the facts are drawn by the same code from a fresh fetch or from the model.

```mermaid
graph LR
  subgraph "Revit 2025 / 2026 (net8) and 2027 (net10)"
    API["RevitAPI.dll / RevitAPIUI.dll<br/>referenced, never copied"]
    R["Jega.Revit<br/>assembly Jega.dll<br/>x64, WPF"]
  end
  C["Jega.Core<br/>assembly Jega.Core.dll<br/>net8.0, no Revit"]
  T["Jega.Core.Tests<br/>xUnit"]
  S["tools/SiteSurvey<br/>a console survey"]
  R --> C
  R --> API
  T --> C
  S --> C
```

| Project | Target | Depends on | Holds |
|---|---|---|---|
| `src/Jega.Core` | net8.0 | the .NET base library only (`HttpClient`, `System.Text.Json`, `System.Xml.Linq`) | everything that runs without Revit: address search, fetching, the terrain grid, elevations along edges and lines, the Toposolid's points, the context buildings' roofs, the site plan DXF, the facts and their sheet, the settings records, the decisions the commands make, `Config` |
| `src/Jega.Revit` | net8.0-windows (and net10.0-windows for Revit 2027, §9), x64, WPF | Jega.Core; RevitAPI and RevitAPIUI from `$(RevitDir)` (`$(RevitDir2027)` for net10) with `Private=false` | the ribbon, the commands and windows, the site's place in the model, storage in the model, the updater |
| `tests/Jega.Core.Tests` | net8.0 | Jega.Core, xUnit, Microsoft.CodeAnalysis.CSharp (for `DocsTests`) | the tests of Core, and the source tests that hold rules of the whole (`LogTests`, `QuestionTests`, `HeldDocumentTests`, `ReadStateTests`, `GeoreferencingTests`, `DocsTests`); `Data/` holds the real terrain and context of the test case, Skagens Museum, Brøndumsvej 4, 9990 Skagen |
| `tools/SiteSurvey` | net8.0 | Jega.Core (its internals too) | the survey of Site Facts and Load from Address against the real services on a list of addresses kept outside the repository (§9) |

- **No NuGet packages** outside the test project.
- **Both `src` projects** have `Nullable` and `TreatWarningsAsErrors` on.
- **Jega.Revit** also has `EnableDynamicLoading` on, and it turns MSB3277 into a message, because Revit's own
  System.Drawing sits beside .NET's.
- **The rule that keeps it testable:** Jega.Core never references Revit. Whatever can be computed or decided without
  Revit belongs in Core, where it is tested. Jega.Revit converts between Core's world (mm, site coordinates, true north
  up) and Revit's world (internal feet, project north), and its commands translate Core's answers into Revit calls and
  texts.
- **One namespace each:** everything in Core is `Jega.Core`, everything in Revit `Jega.Revit`, whatever the folder. The
  folders sort the files by subject (§2).

---

## 2. Source map

### Jega.Core

**The root**

| File | Responsibility |
|---|---|
| `Log.cs`, `LogText.cs` | The one logger: logfmt, one line per event, key, token and the address field's text (`tekst`) blanked, numbers invariant, also in a message written `$"…{x}…"` (`Info`/`Warn`/`Error`/`Text` take a `LogText`); `Caught` for exceptions (Jega's known failures as one line, anything else a `Fault`, stack trace on one line); `Escaped` at an outermost net (always a `Fault`; one line for a failure said once already); `Once` for what would be said at every call; `PartMissing` for a part the site goes on without. `Op(name)`: a scope (`AsyncLocal`) whose every line, its tasks' too, carries `op=<6 hex>/<name>`; nested, the outer id stays; `JegaCommand` opens one per run. `Step(name, work, fields)` (`StepAsync` for async work): runs `work` and writes one `msg=step step=… ms=…` line as it ends, with the sizes given or added (`step.Add("points", n)`); thrown through, `failed=true` with the reason, and thrown on unchanged. Revit points `Log.To` at `JegaLog` (§8.4) |
| `Build.cs` | `Build.Version`, this build's version from `Directory.Build.props` (e.g. `1.0.0`), written into the stored JSON as `writtenBy` |
| `Resources/Strings.resx`, `Strings.da.resx` | Core's user-facing text, English and Danish, the drawing's (`Drawing_*`) and the sheet's (`Site_*`) too (§7) |

**`Net/`: the services.** The clients, one per service, and the searches round them. They throw only `FetchException`
and never log; the hub and the transport do.

| File | Responsibility |
|---|---|
| `Net/Http/ServiceHttp.cs`, `LogHandler.cs`, `RetryHandler.cs`, `TimeoutHandler.cs` | The transport, knowing nothing of the services: one `HttpClient` over the chain `LogHandler` → `RetryHandler` → `TimeoutHandler` → `HttpClientHandler` (proxy with the Windows login). `LogHandler` writes one `http` line per call to the log, after its tries (method, URL with the key, token and search text as `***`, status or error, time, tries); `RetryHandler` tries a server error, no answer or 429 twice more (`Util/Retry.cs` decides); `TimeoutHandler` times each try on its own, so a timeout says "timeout". `ServiceHttp.Shared` is the one network of a session; tests give their own `HttpMessageHandler`. No `Microsoft.Extensions.*` or Polly: other add-ins in Revit's process may carry other versions |
| `Sources.cs` | The catalogue of everything Jega calls, as constants and no logic: the services' addresses, the registers' versions (`Dar`, `Bbr`, `Mat`), Datafordeleren's limits (`InListMax`, the page sizes), the timeouts, the fields asked of each DAR, BBR and Matriklen entity, the WFS layers (`WfsLayer`: one named field each, `Lots` … `Hedges`, and `WfsLayers`), the height model's coverages, Plandata's themes (`Plandata.Layer`: `PlanZone` …, `PlanLayers`, `PlanExtras`) and Adressevælger's paths. A layer's `Name` is in the log and the stored surroundings: never change it. The clients and the hub take their values from here; how a call is put together stays in them |
| `WfsClient.cs`, `DhmClient.cs` | The WFS (layers, bbox and filter in one place; `Lot` and `LotAt`, the lot the point lies in; `ParcelAt`) and the height model (WCS 1.0, float32 GeoTIFF, in parts of at most `MaxCellsPerCall` cells a side fetched side by side; one failing stops its siblings, apart from the user's own cancel) |
| `Datafordeler.cs`, `DarAddresses.cs` | Datafordeleren's GraphQL with the key (`Query`: one register and version per call, the answer's data cloned; `Pages`, `In`, `What`), and Danmarks Adresseregister on it: the house numbers round a lot (`HouseNumber`) and the address field's fallback |
| `AddressLookup.cs`, `AddressFallback.cs`, `AddressSearch.cs` | Adressevælger with its token: the address field's search and a chosen address's point; once it refuses its token, is gone, answers with a server error (5xx, after the retries) or doesn't answer, DAR for the rest of the lookup's life, the whole address window (`AddressFallback`, which logs the fault it falls back from; `FallbackNote` said once). `AddressSearch`: the ranking and retries round the search (streets fill in and wait for the house number, then the street and postcode, then fewer words), no network, the call injected |
| `CadastreLookup.cs`, `CadastreSearch.cs` | A lot without an address: Matriklen's ejerlav, fetched once per network (`ServiceHttp`) and shared by its fetchers, the lot by its number in one and a point inside it. `CadastreSearch`: the address field reads "225 Skagen Bygrunde" or "matr. 12a, …", matches the ejerlav (case, dots, commas, hyphens aside), the suggestions and their ids (`matr:{code}:{number}`, which `SiteFetcher.AddressPoint` tells from an address's). No network |

`Net/` holds the searches round the clients as well as the clients (`AddressSearch`, `CadastreSearch`,
`AddressFallback`): they belong with the service they search.

**`Formats/`: pure readers and writers**, each tested with a file.

| File | Responsibility |
|---|---|
| `Gml.cs`, `GeoTiff.cs`, `DxfFile.cs`, `FetchException.cs` | GML 3.2 → `Feature` (`Gml.Collections` counts per sub-collection, so an empty one doesn't read as a cut answer; the Matriklen and GeoDanmark fields are read in one place each: `LotNumber`, `RegisteredAreaM2`, `BbrUuid`, `LokalId`), the WCS's float32 GeoTIFF (tag 34264 read too), the DXF R12 file, and `FetchException` with `Guard`/`Unreadable`/`Advised` (an answer Jega can't read names the service; the type goes to the log) |
| `PropertyRows.cs` | Datafordeleren's nodes → the property's rows, as pure functions (`Property.Fetch` asks for the nodes), with the JSON field readers (`Str`, `Num`, `Int`, `IsSet`; Plandata's `Number` uses `Num`, trimmed; `JsonFieldsTests` lists where the readers differ, and why stands at each) |
| `SurroundingsJson.cs` | The kept surroundings: a `SiteContext`'s address point, reach, layers and roofs as JSON (version 1, UTM32 m; a layer added since is missing in older ones and read as none), so the DXF can be drawn again for another area without fetching |

**`Site/`: the site, fetched and read back, and its facts.**

| File | Responsibility |
|---|---|
| `SiteFetcher.cs` | The entry points Revit calls, each through its one `SiteHub` (so the clients and the address field's fallback last as long as the fetcher). `Fetch` for Load from Address: the lot, then one `Get` of the layers, addresses, terrain, surface and building numbers (terrain and surface once, over the lot plus `HeightMargin`: 40 m, less on a large lot so it never takes more parts than the terrain alone, nor more than `MaxPoints`), then `Make`, which calls no network: the terrain CSV cut from it (lot + 5 m), the DXF, the house ground, the surroundings JSON, and the context JSON when the grids are as good as `FetchContext`'s (`HeightPlan.ContextFromFetch`; else none is kept), as one `LoadedSite`. `FetchContext` for Context Buildings (Shift+click, or none kept): buildings, terrain and surface over the lot plus `ContextMarginM` at `HeightPlan.ContextCell`, all three required. `FetchFacts` for Site Facts. `SearchAddress` (Adressevælger, and lots by matrikelnummer first, `CadastreSearch`), `AddressPoint`, `CadastrePoint`, `Lot`, `ParcelAt`, `Graph` and `PlandataGet` (the survey's), `Test` (Test key). Every failure is a `FetchException` whose message is for the user. `Credit` is the data credit |
| `SiteHub.cs` | The one place a site is fetched: `Get(SiteRequest)` → `SiteContext`, with the clients (WFS, height model, Datafordeleren, DAR, Adressevælger, Matriklen) made once and shared. The lot first when a part needs it, then every part asked for side by side. A part not in `SiteRequest.Required` that fails is left out, its reason in `Missing`, logged once (`Optional`, `Log.PartMissing`); the lot or a required part failing stops the others and is what `Get` throws. The building numbers start once the buildings and lots are in, waited for at most `BuildingNumbersTimeout`. The surface must lie on the terrain's cells, else it is left out. One `fetch` step in the log |
| `SiteContext.cs` | `SiteParts` (the flags a caller asks for; `Plan` is what the site plan draws), `SiteRequest`, `PartNames` (what a missing part is kept under), and `SiteContext`, the one shape of a site, fetched (`SiteHub`) or read back from the model (`FromStored`: only the parts asked for; a part the model doesn't hold is `NotKept`, one it can't read gives why). `WithTerrain`: the stored grid (`Grid`, mm) with `Terrain` (UTM32) made from it only when first read. `Window`, `Margin` (the plan's margin, at most `Reach`, for Export and every redraw), `OwnLot`, `LotRings`, `ForDrawing`, `Turned`, and `MissingLayers()`: the plan's layers that couldn't be had, in the receipt's order, each reason once |
| `LoadedSite.cs`, `MissingLayer.cs` | What one `Fetch` gives Load from Address (`Context`, `Csv`, `Dxf`, `HouseGroundMm`, `LotMm`, `SurroundingsJson`, `ContextJson`, `SkippedLayers`); the layers a receipt names missing (Jega.Revit's `Receipts.MissingLine` has a text for each, and no default) |
| `SiteFacts.cs`, `SiteFactsFetch.cs` | Site Facts (Grunden): each source a `SitePart` (ok / failed with why / skipped), the facts, and the sheet the window shows (`SiteSheet`). Codes stay codes; nothing is guessed. `FetchedFacts`: what Load from Address fetched for it (the plans, the proposals and guidelines, and Datafordeleren side by side, each behind its own guard, so a fault in one never fails the others or the load), kept in the model as JSON (`version` 2, `writtenBy`; another version, or one with a part missing, reads as null). `Facts` puts them together with the model's own parts for the sheet |
| `Plandata.cs`, `Property.cs`, `BbrCodes.cs`, `Municipalities.cs` | The sources, the network injected: Plandata's WFS at the point, the four plan layers as one part and the proposals and guidelines (lokalplanforslag, oversvømmelse, kulturmiljø) as another (one failed layer fails its part only; nothing tried again here, `Get` does); DAR, BBR and Matriklen through Datafordeleren's GraphQL (`GraphQuery`), each part with the parts it needs (a parcel Matriklen gives in both its gældende and foreløbige version counts once; vand and afløb from the buildings' BBR_Grund where a building has none; no house number at the point and a `ParcelLookup` given, the parcel under it is the anchor, for a lot picked by its matrikelnummer); BBR's code lists (teknik.bbr.dk) in Danish, English with the code; the 98 municipalities by code (BBR's list) |
| `BbrBuildingNumbers.cs` | BBR's building numbers (byg007) on GeoDanmark's buildings on the lot (`BBRUUID` looked up in `BBR_Bygning`, kept on the building as `jega.bygningsnummer`, `Key`) |
| `OwnSiteData.cs` | The parts the model has itself, from a `SiteContext`: the roofs and the terrain over the lot (`BuildingHeights.LotRange`), the municipality code, and its building case archive |
| `SiteRules.cs`, `BuildingRight.cs` | The OBS rules as pure functions, each line with its weight (`SiteObsLevel`: needs a permit / check before the sketch / good to know) and source. The building right: the max. plot ratio a lot is held to (`SiteRules.PlotRatio`: the delområde's, then the lokalplan's, newest first; a lokalplan without one is a gap, never the ramme's; the kommuneplanramme's only without any lokalplan, with a note; a complex plan is a gap), and what is left of it (`BuildingRight`, `BuildingRightGap`) |
| `Site/Sheet/SiteSheetBuilder.cs`, `SheetOverview.cs`, `SheetPlans.cs`, `SheetBuildings.cs`, `SheetRight.cs`, `SiteSheetText.cs`; `SiteText.cs` | The sheet from the facts in the language spoken (`Site_*` texts, `SiteText`): the overview ("Resumé", up to eleven lines in a fixed order, fewer when a source is missing; the OBS lines; the links), the plans, the buildings, the building right's line and figures, as the detail sections the window folds; the sheet as plain text for Copy and the survey's reports |
| `Context.cs` | Reads the context JSON (version 1) into `ContextBuilding`s, each with its roof when the file has `surface` (a file without it, or `Config.Fetch.ContextRoofs` off: flat at the top), and the measured site (`Surface`); `Write` makes it. Anything it can't read, damaged fields too, is a `ContextException` |
| `ContextToggle.cs` | What a click on Context Buildings does (`Of`: off, the stored context, or fetch), whether its receipt is shown (`Says`) and the lot's own buildings' line (`Own`) |

The neighbours' buildings are split by subject in Core (`Site/Context.cs` reads and writes them, `Terrain/BuildingMesh.cs`
makes their shells) and kept together by button in Revit (`Context/`).

**`Siteplan/`: the site plan DXF.**

| File | Responsibility |
|---|---|
| `SiteplanDxf.cs`, `SiteplanDxf.Sheet.cs`, `SiteplanDxf.Labels.cs` | The site plan as DXF R12 text: layers, clipping, boundary lengths, spot elevations, the roofs' ridge and eaves (`TAGKOTER`), the own buildings' BBR numbers (`BYGNINGSNR`: on top of the roof's block, else alone in the building, else loose by it as the house numbers), setback line, legend, scale bar and notes, in the language it is given (`Drawing_*`). `Write(SiteContext, Request)`: the site, and the terrain, window and `Look` (title, language, setback, hidden layers, roof levels, 0,0, turn); `Texts` the same drawing's texts as the file has them (`PlanText`, DXF mm), without writing it, for Terrain Line. `Look.Of` makes the `Look` from the project's settings; the margin and "paper straight" are read by the caller (the window and the turn), not by it, so `SettingsChange` keeps its own list of what redraws, held by `SiteplanLookTests.A_setting_the_look_reads_is_one_ok_redraws_for`. The sheet (frame, notes, legend, scale bar, the building number key) is in `SiteplanDxf.Sheet.cs`, the plan's texts in `SiteplanDxf.Labels.cs`; the key zooms to the numbered buildings, at most 64 mm wide, its numbers down to 0.8 mm, and with under half of them fitting (however many there are) only the note is written. `SiteplanDxf.Drawing` is `partial` across the three files, as they share its state |
| `SheetLayout.cs` | The site plan's sheet cut into boxes (plan, legend, scale bar, building number key, notes) before anything is drawn, paper mm |
| `SiteplanLayers.cs` | The site plan's DXF layer names (`GRUND`, `SKEL` …), the same in every language: SiteplanDxf draws on them, Config colours them, Revit finds the import's lot by `GRUND`, Settings > Layers lists them |
| `SiteplanView.cs` | Which plan view the site plan is imported in (`SiteplanView.For`): a plan of the level Settings chose (`ProjectOptions.SiteplanLevel`; empty = the view it would be in): that view when it is one, else the level's first floor plan (one that isn't dependent or hiding imports first, `PlanView.Preferred`); none: the view it would be in, and `NoPlan` for the receipt. A redraw made "Only in that plan" without a view of its own goes in the user's plan when it shows imports, else its level's first that does (`ViewOnly`). An import standing in another view than that is out of step (`Moves`: Refresh draws it again there). A stored level gone since is shown as such (`Gone`); an untouched OK keeps it (`SiteplanView.Read`) |

**`Terrain/`: the height model, the terrain and what stands on it.**

| File | Responsibility |
|---|---|
| `Dtm.cs`, `HeightPlan.cs`, `DhmTiles.cs`, `HeightCells.cs` | The height model's grid (`Dtm`: crop, place, elevation, the terrain CSV), how much of it is taken round a lot at which spacing (`HeightPlan`, `TerrainPlan`, `Box`, `Reach`, `ContextCell`), how a grid is cut into calls (`DhmTiles.Split`: even parts, never under 2 cells), and the 0.4 m cells (`HeightCells`: valid heights, cell centres, boxes snapped to whole cells) |
| `TerrainGrid.cs` | The one reader of the terrain CSV, and the stored grid in mm. Validates a complete, regular grid without duplicates; bilinear `ElevationAt`; `MaxCells`; `Line` and `Tenths`, the CSV's one writer. `TerrainGridException` |
| `EdgeSampler.cs`, `EdgeLevels.cs`, `LineLevels.cs` | `EdgePoint`: points along a closed ring, every corner plus steps of at most 400 mm (`EdgeSampler.DefaultStep`); the elevations along a closed ring (the lot boundary: every point, highest, lowest, span); and along an open or closed chain of pieces (Terrain Line: a value at every vertex, fall and slope per piece, highest and lowest) |
| `LineChains.cs`, `LineLabels.cs` | Terrain Line's lines joined end to end into chains (`Join`, any unit, a tolerance per axis; a branch splits), and the texts on a chain from its levels (a level at every vertex, `Clear` of its cross; HIGH / LOW; the falls, each only where it `Fits` along its piece; which pieces a label is at). `Place`: a text moved, on the view's paper, to the nearest of a few places within about three text heights clear of the texts already there (`Label.Bounds`, `Label.Overlap`), one standing on its line or cross never back across it; none clear, the one on the fewest texts, never onto a cross (its own, or `crosses`: the view's, kept apart by `TerrainLines`); every place on a cross, where it was asked. The point and turn it is asked at are Revit's |
| `LotTerrain.cs` | The Toposolid's points (`Compute`): edge samples plus every grid node inside `InteriorStepMm` (0.4 m, every node) apart, holes left out, kept clear of the edge; run off Revit's thread with progress and cancel, as one `compute` step. The nodes are thinned by `Tin.Thin` with the edge points sent (`SentEdge`, `ToposolidEdge.Kept`) fixed, never candidates (Tin measures candidates on the hull's sides wrongly, `TinTests`), to `Tolerances.ToposolidInsideMm` (25 mm) or the project's `MaxToposolidPoints` (20,000 sent in all by default, a limit on time): `Inside` the nodes sent, the most needed first, `LeftOut` the others, `WorstMm`, `BudgetHit`; logged as `tin_mm`, `tin_nodes_all`, `tin_kept`, `tin_worst_mm`, `tin_over`, `tin_rounds`, `tin_ms`, `budget`, `budget_hit`, `sent` (all points sent, as `draw`'s `points`). `thin: false` sends every node (Settings' levels, which don't need it). The Toposolid is made with `Sent`: `SentEdge`, then `Inside`; `Edge` stays whole for the check; `Corners` (the lot's and the holes') tell whether a Toposolid is in place. `LevelAt` for the "Terrain" level and the terrain point choices, from the whole grid and `AllPoints` (every point, sent or not), so thinning never moves the level. `HolesOffLot` moves a hole's corner nearer the lot's boundary than `Tolerances.HoleOffLotMm` (1 mm) along its bisector into the hole until it is that far, as Revit refuses a hole that touches the outline; each step stays in the hole and, from a corner on the lot, gets further from the boundary (one just outside it is taken in), at most `Tolerances.HoleOffLotMaxMm` (10 mm); `moved` counts the corners moved on the `holes_off_lot` step. Then a lot's corner within 1 mm of a side of the moved hole (`lot_corners_on_sides`, each lot's corner once) gets a corner put on the side, moved off across it: at least 1 mm from the side's ends and 2 mm from one put before (lot's corners nearer each other share one), so a side between two moved corners that would pass a lot's corner nearer gets one too; none on a side under 2 mm, and none at all when the hole would then cross itself (a side from a corner put is never under 1 mm, so only crossing is checked). Moving the hole's own corners has no such check: a hole of sides about 3 mm or a strip 1-2.5 mm wide along the boundary can come out unsound, and Revit's refusal then leaves it out, logged. `corners_not_clear` is measured on the hole as sent: its corners under 1 mm from the lot's sides and the lot's corners under 1 mm from its sides. A corner that can't move without coming nearer stays, and a side from a corner moved clear can still pass a lot's corner nearer (one sharing another's put corner, down to about 0.25 mm; a hole's corner just over 1 mm from the lot's corner, about 0.7 mm); the measure counts them all. Generate Terrain and Draw Lot Boundary both take their holes from it. `IsHole`: which rings on an imported plan's `GRUND` are holes (smaller than the lot by over `Tolerances.LotItselfMm2`, the middle on it) |
| `ToposolidEdge.cs`, `EdgeLine.cs` | The edge points a Toposolid is made with (`ToposolidEdge.Kept`): per ring its corners and, between them, only the points the terrain bends at by more than 10 mm in height (`Tolerances.ToposolidEdgeMm`, Douglas-Peucker along the ring), so Revit has no straight stretches to merge (expected, not yet seen in Revit); the edge's rings with a grid over their pieces, for the terrain's height at a point on the edge (`EdgeLine`) |
| `ToposolidPoints.cs` | The points split between `Toposolid.Create` and the slab shape editor's `AddPoints` after it (`AtCreate`): of the points sent (`LotTerrainResult.Sent`, the edge's first), at most `Config.Terrain.MaxCreatePoints` (9,000) to `Create`, the rest, the edge's first, added. Revit 2025's `Create` keeps only about 10,000 points and leaves edge points out to get there; `AddPoints` is expected to keep every one |
| `ToposolidInputs.cs`, `ToposolidDecision.cs`, `ToposolidCheck.cs`, `PlanIndex.cs` | The Toposolid's fingerprint as text (`SiteInputs`: SHA-256 of the lot, the points it is made with and their heights, and the thickness, site mm; Revit 0's DVR90 left out; the site's place, `Place`, and whether two places are the same, `SamePlace`; whether its shape was changed by hand, `ShapeChanged`); whether the one made before is kept, moved with the site or made again, and why (`ToposolidDecision.Read`, `Edited`, `Earlier` for one an earlier Jega made, `Coarse` for one made without the points Revit refused after `Create`, recorded by `ToposolidInputs.Coarse`; Revit only follows, keeps or logs); where a Toposolid lies against the terrain along its edge (`ToposolidCheck.Check`, every edge point and every boundary vertex; the shift, `Shift`; in place by the lot's corners, `InPlace`; and `StillTheTerrain`) and inside (`Between`: Revit's top triangles at the nodes left out, with how many are over 25 mm + `Tolerances.ToposolidReadBackMm` (0.1 mm, as the points come back from Revit's feet), logged as `what=between`), its vertices found through `PlanIndex` (points in square cells, so the nearest is looked for among neighbours only) |
| `Tin.cs`, `Delaunay.cs` | Terrain points thinned so Delaunay triangles over those kept, across their convex hull, lie within a tolerance of every point left out (`Tin.Thin`). Fixed points and the hull's corners are always sent; then each round, in each triangle, the candidate furthest off, if it is over the tolerance and over half the round's worst, so a budget (`maxPoints`) goes coarse first, to where the terrain is furthest off, and `Added` is in that order. Near the budget a round takes at most half the room left, so the next mends what it put further off; the last cannot be mended, so with the budget hit the points are sent as at the round with the least worst (which can be a few under `maxPoints`). `TinResult`: `Points` to send, `LeftOut` (every other point given), `WorstMm`, `OverTolerance`, `SamePlace` (points at one place, to 0.01 mm: the first is sent, the others measured against it), `Rounds`, `BudgetHit` (also when the hull alone is over it). Four points within 1 mm of one circle (`CircleMm`, asked from all four, since from a thin triangle the same four look far apart) may be split either way, as Revit may: a point there is measured against every triangle of the corners joined so, over 64 corners bounded by their heights. Only candidates in triangles changed since the last round are measured again; a cancel is checked every round. The triangulation (`Delaunay`) is built one point at a time with Lawson's flips, rounded to 0.01 mm and exact (orient in `long`, incircle in `Int128`, at most 10.7 km across). Known fault, not fixed: candidates on the hull's sides (in line with other points) are measured wrongly, so `LotTerrain` sends the edge as fixed points |
| `BuildingHeights.cs` | The buildings' heights from the height model: the roofs on the lot (`Roofs`, `RoofLevels`: ridge and eaves), the house ground (`HouseGround`, the highest terrain along the largest building, offered for ±0.00), `GroundAtCorners`, and the lot's lowest and highest terrain (`LotRange`, every cell on the lot) |
| `SiteSurface.cs` | The measured site: terrain and surface on one grid over the context's box, which cells are indoors; the heights packed for the context file (`Pack`, `Unpack`) |
| `BuildingMesh.cs` | A building's roof read from the measured site inside its outline (`RoofGrid`) and its closed shell of triangles (`Triangles`, `Triangle3` in `Util/Triangle3.cs`). `All`: every context building's triangles, side by side (`Parallel.For`, the order kept, progress per building, cancel), the lot's own only with `withLot`, as one `compute` step; over `Config.Context.MaxTrianglesPerBuilding` (20,000) a roof is read on a coarser grid, else it is a flat box (`BuildingShape`: `Full`, `Coarser`, `Flat`), and over `MaxTriangles` (400,000) in all the largest go flat first |

**`Placing/`: where the site goes, decided in mm.** Revit reads its points, converts them to mm at the boundary
(`Units.MmOf`) and asks these.

| File | Responsibility |
|---|---|
| `ProjectOrigin.cs` | The project's origin (a `PointM`): the address point rounded to whole metres (a half up), the site's 0,0, of the CSV, the lot and the context (`ModelState.Origin`); m ↔ mm for the site's and the lot's points (`OffsetMm`, `ToMm` rounded as the lot is kept, `FromMm`, `AddressMm`) |
| `SiteFrame.cs` | The site's frame in the model: its 0,0 (mm from the internal origin) and true north's axes there; site mm ↔ model mm (`ToModel`, `ToSite`). Revit's `Placement` carries one |
| `RealCoordinates.cs` | The shared coordinates read as UTM32: where they put a site (`At`), whether they could be this model's at all (`TooFar`: over 10 km from the internal origin; `Fits`, `Local`, `HasCoordinates`, `OnOwn`), and how links and the site would move (`Moves`) |
| `AnchoredPlace.cs` | The site kept from its anchor (a point, true north its direction), so moving or turning the anchor takes it along (`From`, `Place`); carried with the model Revit turned (`Carried`, `SharedOf`, `FromShared`, `ModelTurned`); where the place is taken from (`Source`: coordinates, anchor, carried, import, frame) and whether a command can run on the frame (`RunsOnFrame`); held over 10 km away or out (`Held`, said in km by `HeldKm`, brought back in on `BackTo`), and onto a point that comes near a site kept far from it (`KeptAt`) |
| `SiteMove.cs` | How far the site, its import or its Toposolid moved and turned, and what counts as a move (`Followed`, `Stale`, `ByHand`, `Follow`, `PutBack`, `Shows` …), how far over 10 km reads (`Km`, `FarKm`), every threshold from `Tolerances` |
| `SiteplanTurn.cs` | The turn the site plan's drawing is given for the view it stands in (`For`), whether the one drawn fits (`Fits`, 0.01°) and whether it is drawn again for it (`DrawnAgain`) |
| `LotEdge.cs` | Whether the lot boundary region still follows the site (`OnLot`, for `LotEdgeCommand.Stale`): some side starts within `Tolerances.LotCornerMm` of some lot corner, per axis; one is enough |
| `AddressMove.cs`, `AddressLoad.cs` | What Load from Address decides on values: whether an address is new and how far (`IsNew`, `Away`, `InMetres`), whether it sets coordinates (`SetCoordinates`), where the site goes (`Target`: by real coordinates, on the landing point, at its offset from the old site, or where the old one was) and where one with nothing kept lands (`Landing`: the point, or the Project Base Point or internal origin when it lies too far out); the georeference box (`GeoreferenceTicked`), the anchor (`Anchor`), the places offered over real coordinates (`NewPlaces`), the facts kept or replaced (`Facts`), the options written (`OptionsToWrite`), and its steps in order (`Steps`) |
| `AnchorMove.cs` | What Settings' OK does when the anchor changes: georeference (`Georeferences`), put the coordinates before back or forget them (`Coordinates`), and with which turn the site lands (`Turn`), or whether it stays, the point over 10 km off (`Lands`), and what is said of it before OK and after (`Said`) |
| `RefreshPlan.cs` | What Refresh decides: the same address (`SameAddress`), offering a deleted site plan again (`OfferRedraw`), reloading (`Reload`), why the masses stay as they are (`Masses`), what Generate did to the Toposolid (`Toposolid`, `ToposolidProblem`) and its receipt's headline (`Headline`) |
| `Georeferencing.cs` | How giving the project real coordinates came out (`GeoreferenceOutcome`), beside the user's line for it, so the outcome is never read back from the text |

**`Stored/`: what a model keeps of Jega's.**

| File | Responsibility |
|---|---|
| `ModelState.cs`, `SiteData.cs`, `Anchored.cs` | `ModelState`: what a model keeps of Jega's own (the options, the site, the frame, where the site is kept from its anchor, the anchor offset, the coordinates before), as one read gives it; Revit reads it once per command (`ProjectStore.ReadState`) and every write returns the new one. `Origin` and `AddressMm` from it. `Anchored`: the row of `JegaSiteAnchored` (§5.1) |
| `StoredBytes.cs`, `StoredParts.cs` | The stored parts' byte formats (`terrain`, and the JSON parts, each with its version byte; `Kept`: a part's bytes; `TryRead`: a part, or why it can't be read, the same reason in every reader) and what Jega keeps in a model for "Jega in the model": the four data parts and the three kinds of elements (`siteplan`, `masses`, `ground`), measured from the same pieces `FromStored` reads, with what clearing each loses. A new part is one line in `StoredParts` |

**`Settings/`: the settings and what an OK in Settings does.**

| File | Responsibility |
|---|---|
| `ProjectOptions.cs` | The project's settings record, stored as JSON in the model. Missing fields take their defaults; settings no longer kept are passed over. `Problems()` validates them for the Settings window |
| `MachineOptions.cs` | This PC's settings, `%APPDATA%\Jega\settings.json`: the protected key and the Adressevælger token. Saved atomically (`.part`, then a move) |
| `Config.cs` | `Config.Current`: names, looks and limits in one place (line styles, types, DXF layers and colours, fetch margins and limits, default steps, the Toposolid's budget of points sent `Terrain.MaxToposolidPoints` and how many go to `Toposolid.Create`, `Terrain.MaxCreatePoints`, the context buildings' triangles `Context`). Code only today, and `Current` has no setter; meant to become a file. Not in it, as facts rather than choices: the height model's 0.4 m cells (`HeightCells.Size`) and the sampling that follows them (`EdgeSampler.DefaultStep`), the services' URLs and limits (`Sources`, `HeightPlan.MaxCellsPerCall`), the stored surface's step (`SiteSurface.RoundMm`), tolerances (`Tolerances`). The terrain line styles' names are constants (`RevitLook.TerrainLineName`, a contract with every model) |
| `Language.cs`, `Texts.cs` | The language Jega speaks (`Current`, a culture from `Config.Languages`): Core's texts and how numbers are shown. Set by the host; invariant until then, as in the tests. `Texts.Fill`: Core's texts and Revit's (a global `using static` in Jega.Revit) with their values filled in, numbers in the language spoken (`Texts.Numbers`) |
| `SettingsChange.cs` | What an OK in Settings changed (`Of`): the project at all, the drawing only (a layer, "Only in that plan" or a level chosen for the site plan: redraw, no Refresh; back to the active view: neither, `LevelLater`), the language, the floor's DVR90, the cross and text sizes, the anchor, the offset (`NewOffset`) |
| `SettingsPlan.cs`, `LevelsChoice.cs`, `RedrawFault.cs` | What the OK does with its change: the questions it asks, in order (`Questions`: redraw, coordinates, putting them back, the floor with links), where the floor's DVR90 goes (`FloorInJega`, `ToWrite`), the cross family (`Cross`), how Revit's 0 is said (`Zero`); the rules of the Elevations tab (`LevelsChoice`: absolute, a typed floor, or a terrain point on a level; the amber line when a level moved); why a redraw at OK failed (`RedrawFaults.Of`) |

**`Util/`: the general pieces.**

| File | Responsibility |
|---|---|
| `Geometry.cs` | Plane geometry generic over `IPlanPoint`, in the points' unit (`PointM` for the drawing, `PointMm` for the terrain, the masses and Revit's points converted at the boundary; `Setback` in `PointM` alone): inside (a point of the ring's own type, or x, y where there is no point, as a grid's nodes), area, centre, label point, lot centre, offset ring, the least turned box (`LongBox`), a ring less what it shares (`Unshared`), clipping (`ClipRing`) |
| `Label.cs` | Text fitted into a shape: `Spots` (along its long side or level, clear of what to avoid), `Even` (one height for many, so the plan is even), `Strip` (a road parcel), and text boxes (`Bounds`, `Overlap`, `Upright`). Used for the roof levels and the parcel numbers |
| `PointM.cs`, `PointMm.cs`, `PointMm3.cs`, `IPlanPoint.cs`, `Direction.cs`, `SharedFrame.cs`, `Triangle3.cs` | The point types, the unit in the type (§6): `PointM`, a point on the plan in m (UTM32, or the site plan's turned system); `PointMm`, in mm with its length and distance; `PointMm3`, with its height (site mm and Z mm DVR90, or mm from Revit's internal origin); `IPlanPoint<TSelf>`, what the geometry that works in any unit takes, so a point keeps its unit's type through it; `Direction`, a unit vector with no unit; `SharedFrame`, the shared coordinates in the model (the internal origin's shared E/N in mm, true north's axes); `Triangle3`, a context building's triangle |
| `Tolerances.cs` | Every tolerance of the site's places, moves, turns and terrain, named: lengths in mm (Revit takes them through `Units.FeetFromMm`), angles in degrees. Float guards (1e-9, 1e-6) and the geometry's own steps stay where they are |
| `Angles.cs` | Degrees and radians |
| `Shown.cs`, `Typed.cs` | Numbers as the user reads them (`Shown.Level`: metres to two decimals, never "-0,00"; `Metres`, `Permille`, `Bytes`), in the language spoken; and as the user types them in a field (`Typed.Number`, `Int`: either decimal mark, only finite numbers, null when the text isn't one) |
| `Retry.cs` | Whether a failed call is tried again and after how long: server error, no answer, 429 (Retry-After, at most 5 s); three tries. `RetryHandler` asks it |
| `WhileOpen.cs` | What is kept per open document for a session, matched by a given `same`, never hashed; one no longer `open` is held until `Prune` or the next look; without a value, `WhileOpen<T, bool>`. Revit's `PerDocument.Map` gives them for `Document` |
| `ReceiptOrder.cs` | A receipt's lines in the order shown (`Shown`): what happened, the steps to take, then what can be done after, the floor line last |
| `WorkEnd.cs` | How work off Revit's thread ended (`Done`, `Cancelled`, `Failed`; `WorkEnds.Of`), so a failure is said apart from a cancel |

### The building right

`BuildingRight.Reckon` gives one `BuildingRight`: floor area / lot area against the plan's max., or a `BuildingRightGap`
saying why not. Its fields:

- `TotalM2` is byg038 + the used attic + the basement's high part + secondary buildings' built area; `BasementLowM2`
  (below 1.25 m) and `BasementUnknownM2` (no height in BBR) are left out, the second said beside it. `Empty`: BBR has
  no standing building. `RoadAreaM2` is part of `LotAreaM2` (BR18 § 454).
- `Basis` is Plandata's bebygpctaf for the row the max. comes from. `Parcels` is how many parcels `LotAreaM2` is of;
  `Own`: the address's own alone (bebygpctaf 4); `OwnOnly`: BBR's other parcels couldn't be had; `RoadLeftOut`: a
  7000 number was taken out. They choose the sentence under Bygninger (`Site_RightCounted*`).
- For the gaps: `Zone` (FrameInLandzone), `Farm` (a landbrugsnotering, FrameInLandzone), `Protection`
  (ProtectedWhole). LocalPlanNoMax gives no BR18 § 170 figure: read as a right, it would promise what the plan's
  other rules may take away.
- The order: PlansDown, then what holds for the whole lot (RoadOnly, ProtectedWhole, FrameInLandzone: no lokalplan,
  and rural zone or no zone, with or without a ramme, as Plandata never writes "Landzone"; the price is a hole in the
  zone map in byzone without a ramme, which reads as rural zone too), then the plan's own gaps; the plan wouldn't
  decide on such a lot anyway. ProtectedWhole and FrameInLandzone carry the plan's max. (`Source`) only when the plan
  gave one, ProtectedWhole not in rural zone either; the sheet leaves it out without. A road lot's note says the whole
  lot is road (`BuildingRight.IsRoadOnly`), not that the road counts in the lot area.

`BuildingRight.Counted` picks the parcels: all of BBR's grund (one property's adjoining parcels, § 454), but the
address's own (DAR's) alone where the plan reckons per parcel, and without a public road (7000) among several. When none
of DAR's parcels is among them, or every parcel is a 7000 number, all count. Plandata's OBS line on road area leaves a
7000 number's out the same way.

### How to add a source or a part

The catalogue says *what* is asked, the hub *fetches* it, the context *carries* it, the parts *use* it:

1. **The catalogue** (`Net/Sources.cs`): a line for the new field, layer or theme (a `WfsLayer` or `Plandata.Layer`
   field, added to its list too). A new kind of service also needs a client in `Net/` and, for a new answer, a reader in
   `Formats/`. One field a register doesn't have makes Datafordeleren's GraphQL refuse the whole query: the part goes
   missing with its reason (`SiteHub`'s `Optional`, the log, the receipt), and the survey shows it (§9).
2. **The flag** in `SiteParts` (`Site/SiteContext.cs`), so a caller can ask for the part; in `SiteParts.Plan` too if
   the site plan draws it.
3. **The field** in `SiteContext` that holds the answer (null when not asked for, or missing with its reason in
   `Missing`; a name that isn't a layer's `Sources` name goes in `PartNames`). `SiteContext` is the one shape of a site:
   the plan (`SiteplanDxf.Write(site, request)`), Grunden (`SiteFactsFetch.Facts`) and Revit's readers
   (`ModelSite.Read(doc, parts, swallows)`) all take it.
4. **The line** in `SiteHub.Get`: like `Layer(Sources.Water)` for a WFS layer, else like
   `run.Part(SiteParts.Addresses, PartNames.Addresses, …)`, and the result into the new `SiteContext` field.
5. **What Load from Address makes of it:** `SiteFetcher.Make` (the CSV, the DXF, the surroundings, the context) takes
   the `SiteContext` as `Get` gave it; a part it draws goes through `ForDrawing`/`Turned` and `SiteplanDxf.Drawing`.
6. **If the model keeps it:** in `Formats/SurroundingsJson.cs` (a layer of the plan: written, and read as none when an
   older file hasn't it), else a stored part of its own (`StoredBytes`, `StoredParts`, `StoredSite.Holds`), and read
   back in `SiteContext.FromStored`. Forget `SurroundingsJson` and the layer is drawn at Load from Address but gone at
   the next redraw, without an error.
7. **If the receipt names it missing:** a member of `MissingLayer` and its parts in `SiteContext.MissingLayers`; the
   build then fails until `Receipts.MissingLine` (Jega.Revit) has its text.

A field of the facts (DAR, BBR, Matriklen, Plandata.dk) on the Plandata sheet takes another way, step by step in
`docs/ADD-A-FIELD.md`.

### Jega.Revit

**The root**

| File | Responsibility |
|---|---|
| `App.cs` | `IExternalApplication`: the "Jega" tab with four panels (Site: Load from Address with Load Terrain CSV File in its list, Site Facts, Refresh, Layers, and Work Direction and True / Project North small and stacked; Model; Terrain Elevations; Jega), each button's availability (§3), the texts said again when the language changes (`Relabel`); registers the updater; its events (a view activated, a document closed) are outermost nets |
| `JegaLog.cs` | `%APPDATA%\Jega\jega.log` (`LogFile`), where `Core.Log`'s lines go (`Append`): a session line (Jega and Revit versions) heading each file, under 1 MB, shared with a second Revit; `Caught`, the one way Revit's side logs a failure it catches and goes on from (§8.4) |
| `BuildInfo.cs`, `Icons.cs` | The build (time; the source folder in Debug builds) for About; the ribbon icons, drawn in code |
| `Resources/Strings.resx`, `Strings.da.resx` | All user-facing text on the Revit side, English and Danish (§7) |

**`Commands/`: the buttons**, each a `JegaCommand` but About.

| File | Responsibility |
|---|---|
| `JegaCommand.cs` | The base of every command but About: one `Log.Op` (the class's name) around the run, `ProjectStore.ReadState` once, the project's language first, a read-only file said once per model, a Refresh first when the command places by the frame and the anchor or the import moved since (`UsesFrame`, `SiteTarget.Stale`), then `Run`; an unforeseen failure to `Log.Escaped` and `Ui.Failed` (§3) |
| `ProjectOnly.cs` | The buttons' availability: `ProjectOnly`, `WritableProject`, `PlanViewOnly`, `Always` (§3) |
| `AddressCommand.cs` | Load from Address: `AddressWindow`, then `CoordinateChoice`, then the site, the import and the terrain in one group; settings another Jega saved are written over only when the user says so |
| `SiteFactsCommand.cs` | Site Facts (Grunden): the sheet from the facts the model keeps (no key, no call), put together with the kept surroundings and terrain (`ModelSite.Read` of the facts, layers and terrain; `SiteFactsFetch.Facts`, `SiteSheetBuilder`), in `SiteFactsWindow` |
| `RefreshCommand.cs` | Refresh. `Run` is also called by Settings' OK, by the commands that place by the frame (`JegaCommand`), and by Work Direction after `Laying.CarryWithModel`. The context masses' triangles (`ContextMasses.Compute`) are computed before its group, off Revit's thread, and only drawn inside it |
| `LotTerrainCommand.cs` | Generate Terrain. `Generate` is also called by Refresh and Settings: reads everything from the model first (the terrain by `ModelSite`, the lot, its holes, the settings), computes the points and the level's height off Revit's thread (`WorkWindow`), then keeps or makes the Toposolid (`ToposolidDecision`). `TerrainPoints` for Settings |
| `LotEdgeCommand.cs` | Draw Lot Boundary: the filled region and its type (`EdgeRegions`), the window with the boundary's elevations and the offset (`ResultWindow`); `Stale` asks Core's `LotEdge.OnLot` |
| `ContextCommand.cs` | Context Buildings: on, off and fetch again (Shift+click), by `ContextToggle`; the fetch in `WorkWindow`; the masses by `ContextMasses` |
| `TerrainLineCommand.cs`, `UpdateTerrainCommand.cs` | Terrain Line: the line styles, the first-run dialog, the seed line and Create Similar. Load Terrain CSV File |
| `SettingsCommand.cs`, `LayersCommand.cs` | Settings: reads the model and this PC into `SettingsInputs`, shows the window, works out what OK changed (`SettingsChange`) and what it does (`SettingsPlan`, `AnchorMove`), applies it in one group, then Refresh in it. Layers: Settings opened on its Layers tab |
| `ViewNorthCommand.cs` | True / Project North: the active plan view's Orientation (`PLAN_VIEW_NORTH`) switched, the site plan drawn again for it when it stands in that view (`SiteplanRedraw.Straighten`) and the view's labels made again, in one Undo; silent unless a view template holds the orientation. The only thing in Jega that touches a view's orientation |
| `WorkDirectionCommand.cs` | Work Direction: posts Revit's Rotate Project North (the whole model turns, the coordinates and true north stay) and Refreshes once the project has turned; turns nothing itself. In a True North view it says so instead |
| `ExportCommand.cs`, `AboutCommand.cs` | Export: the DXF and the CSV from the model (read-only). About: licence, credit, and the build |

**`Windows/`: the windows and the receipts.**

| File | Responsibility |
|---|---|
| `AddressWindow.cs` | The address window: search and fetching off Revit's thread; Site Facts' facts fetched beside the site, on their own; Cancel once the site is had skips only the facts; the check box "Georeference the project to the address", set in a project without coordinates, fixed once a site stands; the large-lot choice (`GridChoice`) |
| `WorkWindow.cs` | Work off Revit's thread (no Revit call in it) with its steps and Cancel: no window the first 0.3 s, then a modal one over Revit. Context Buildings' fetch, the masses' triangles and Generate Terrain's points; cancelled or failed is null, with how it ended (`WorkEnd`) and, for a failure, the caller's own text (`Run(…, failed)`; "nothing was changed" by default) |
| `SiteFactsWindow.cs` | The sheet beside Revit (not a dialog) in the sheet's language: the overview, the OBS groups with a coloured bar, the links, the details in `Expander`s; Copy the overview as plain text (`SiteSheetText`); Fetch Again with this PC's key, shown but not kept |
| `ResultWindow.cs` | Draw Lot Boundary's window: the boundary's elevations (`EdgeLevels`) and the offset |
| `Receipts.cs` | Receipt pieces several commands share: the terrain's numbers, the ±0.00 step, what can be done after a new terrain (`Next`: Generate Terrain, then the floor line, in Load from Address, Refresh and Load Terrain), the credit, a layer left out (`MissingLine`, one switch over `MissingLayer` without a default), "Revit stopped …" (`RevitStopped`) |
| `Ui.cs` | The WPF building blocks, `Fill`, `Receipt` with `ReceiptText`, `Ask`/`AskYesNo` (every question with choices, the same Cancel and order; `QuestionTests`), and `Failed` (a command stopped unexpectedly) |

**`Placing/`: the site in the model.** Revit's side of `Core/Placing/`: it reads Revit's points and writes them.

| File | Responsibility |
|---|---|
| `Placement.cs` | **The site ↔ model transform**, a value: the frame laid last (`Get`), the landing from Settings' anchors (`Landing`), an import's place (`At`), Revit's own points as one (`FromProject`, `OnBase`), `Point` into the model and `ToCsv` back; its `Frame` is Core's `SiteFrame`. Where the site belongs and what writes it: the classes below |
| `SiteplanMark.cs` | Jega's marked site plan import (`Role`, `Find`); every reading of its place (`AddressPoint`) and turn (`North`, the drawing's turn included); the import Refresh puts back (`ToFollow`: a hand import with a `GRUND` layer is marked) and putting it on the site (`PutOn`) |
| `SharedCoordinates.cs` | The project's shared coordinates: the address at its real E/N (`Place`; null too far out, `RealCoordinates.TooFar`), whether the project has coordinates of its own (`HasCoordinates`), whether they are this site's (`OnOwn`), whether they would place an address (`Fits`), how links and the site would move (`Moves`), and whether there are links (`HasLinks`) |
| `AnchorPoint.cs` | The point the site's 0,0 goes on (`Of`: Settings' anchor, plus the offset a neighbour address kept, `HoldHere`/`ForgetHold`), and how receipts name it (`Describe`, `PointName`, `BackTo`) |
| `Georeferencer.cs` | Real coordinates (`Apply`, whose outcome is Core's `Georeferencing`, never read back from its text; the coordinates before it kept in `JegaCoordinatesBefore`), the Project Base Point to a new address (`MoveOrigin`), and Settings' line on georeferencing at OK (`Preview`) |
| `SiteTarget.cs` | Where the site belongs from its anchor (`Of`, `JegaSiteAnchored` placed from the anchor as it is now), whether a command must Refresh first (`RunsOnFrame`, `Stale`: by `Laying.FollowAnchor`'s tolerances, no geometry), whether Work Direction carried it last (`CarriedLast`), and the receipts' line on it (`Status`) |
| `Laying.cs` | The only writer of the frame and of where the site is kept from its anchor: `Lay`, `FollowAnchor` (Refresh: the frame laid on the target, the import put back), `MoveSiteTo` (Settings), `CarryWithModel` (Work Direction) |
| `CoordinateChoice.cs` | Where Load from Address puts a site, asked before anything changes (another address than the one before, nearby or far off, real coordinates or not), and Settings leaving Manual georeference in a project with coordinates of its own (`ExistingCoordinates`) |
| `Dvr90.cs` | The DVR90 of Revit's 0 (`AtRevitZero`: `FloorDvr90Mm`, else the Survey Point's elevation, `SurveyPointMm`), and how it is described in receipts |
| `Transforms.cs` | The north angle of an import transform, and whether it is mirrored |

**`Stored/`: Jega's data in the model.**

| File | Responsibility |
|---|---|
| `ProjectStore.cs`, `ProjectStore.Parts.cs` | **Everything kept in the model** (Extensible Storage) and the element marks (§5.1); the model's Jega data in one read (`ReadState`, Core's `ModelState`; each `Write*` returns the state with its part read again); the site's four stored parts (`ReadStored(doc, parts)`, only those asked for; `Has` without unpacking), as bytes. `partial`: the two share the storage helpers |
| `BlobStore.cs` | The stored parts as bytes, each by name on a `DataStorage` of its own (`JegaBlob`, one schema for all) |
| `ModelSite.cs` | The one way into the site the model keeps: `Read(doc, parts, swallows)` = `SiteContext.FromStored` of only the parts asked for (`ProjectStore.ReadStored(doc, parts)`), the terrain from `StoredTerrain` (its `Dtm` made only when read), as one `read` step in the log. `swallows`: the caller goes on without a part that can't be read, so `ModelSite` logs it once; a caller that throws it on (`FormatException`) logs it where it is caught. Used by the redraw, Export, `LotOutline`, Site Facts, Context Buildings and Generate Terrain |
| `StoredTerrain.cs` | The stored terrain as a `TerrainGrid`, kept by its stamp (the document, its DataStorage, `ImportedUtc`), so its bytes are unpacked only after a new terrain; one that can't be read is logged once per stamp |
| `Cleanup.cs` | Settings' "Jega in the model": what Jega keeps (`StoredParts`, measured) and draws (found by role, copies left out), and clearing the chosen parts in one transaction |

**`Terrain/`: the Toposolid and its level.**

| File | Responsibility |
|---|---|
| `ExistingToposolid.cs` | The Toposolid made before: kept, moved and turned with the site (`Follow`, in place by the lot's corners: `ToposolidCheck.InPlace`), or moved up or down (`Keep`, `LevelTo`), rather than made again, as `ToposolidDecision` says; why it is made again, and the check along the edge (`ToposolidCheck`), to the log |
| `ToposolidMaker.cs` | Makes it (`Rebuild` from a `ToposolidPlan`, one `TransactionGroup` of three transactions: `Draw`, `Add`, `Finish`; `Generate` times it as the `draw` step, `Create` and `AddPoints` apart). `Draw`: `Toposolid.Create` with the plan's `Created` (`ToposolidPoints.AtCreate`) and its shift, measured at those points. `Add`: the slab shape editor's `AddPoints` with its `Added`, in a transaction of its own (`RollBackOnErrors`), so a refusal, thrown or posted as an error, rolls back only the points added; it is logged once and said, and the Toposolid from `Create` kept. The "Jega Terrain" type (`TerrainType`, `DefaultType`), Revit's warnings (`WarningCollector`) |
| `ToposolidReceipt.cs`, `ToposolidRecord.cs`, `ToposolidVertices.cs` | The receipt and the question before making it again; the fingerprint on the element (`JegaBuilt`; the inputs themselves are `Core/Terrain/ToposolidInputs.cs`); its vertices in mm for the check (`ToposolidCheck`) and the log ("Toposolid checked") |
| `TerrainLevel.cs` | The "Terrain" level, its plan view and level heads |
| `TerrainMarks.cs` | What every command that brings a terrain draws after it: the cross (`Prepare` outside a transaction, then in it), the terrain line labels |

**`TerrainLines/`: Terrain Line's labels and their updater.**

| File | Responsibility |
|---|---|
| `TerrainLines.cs` | All terrain line labels (text notes and crosses) and their text type: `Update(doc, views)` for some views or all, the chains (`Chains`, by Core's `LineChains.Join`, each piece keeping its line), each label marked with the lines of its pieces (`JegaLabelLines`), and `Held` for shared models (§8.3). Each text goes where Core's `LineLabels.Place` puts it on the view's paper, clear of the view's terrain line labels and crosses so far and, where the view shows the site plan import (`SiteplanRedraw.ShowsImports`; a dependent view as its parent), of the plan's texts (`SiteplanRedraw.Texts`, through the import's transform). The plan's texts are drawn before the old labels go, and only when a plan with terrain lines shows the import; a plan that can't be drawn is logged once and the labels are placed without it |
| `TerrainLineUpdater.cs` | The `IUpdater` that keeps the labels up to date, only in the views where a terrain line changed (`Views`, §8.3) |
| `CrossSymbol.cs` | Makes the "Jega Cross" generic annotation family from Revit's template into `%APPDATA%`, with a fixed-size fallback, and loads it |

**`Context/`, `Lot/`, `Siteplan/`: what a button draws.**

| File | Responsibility |
|---|---|
| `Context/ContextMasses.cs` | Context Buildings' and Refresh's masses: the stored buildings (`Stored`, `ModelSite.Read` with `swallows: true`), their triangles from `BuildingMesh.All` (`Compute`: in a `WorkWindow`, off Revit's thread, before the transaction), and the DirectShape masses made from them (`Build`, one `draw` step; each building's triangles as a mesh, in the model's first phase, keeping the workset and demolished phase of the mass it replaces (`Inherited.Standing`); Revit's first refusal logged, the rest counted) |
| `Lot/LotOutline.cs`, `Lot/EdgeRegions.cs` | The lot's outline and holes in model coordinates: from the stored site, else from a `GRUND` layer in an import (the rings Core's `LotTerrain.IsHole` takes for holes); the holes in site mm moved off the outline Revit gets (`HolesOffLot`, Core's `LotTerrain.HolesOffLot`), for Generate Terrain and Draw Lot Boundary alike; the lot boundary's filled region type |
| `Siteplan/SiteplanImport.cs` | The site plan DXF into the model in place of the one before, for Load from Address and every redraw: a temp folder of its own, Origin to Origin in mm, `OrientToView` off, in the view it is given only when `ImportViewOnly`, turned and moved onto the target, otherwise on that view's level (`IMPORT_BASE_LEVEL`, offset 0: it moves with the level; Revit not setting it is logged, never a failed import), marked, the turn its drawing was given kept on it (`JegaSiteplanTurn`) |
| `Siteplan/SiteplanRedraw.cs` | Draws the DXF again from what the model keeps (`ModelSite.Read`; nothing fetched) and imports it in place of the old one: when Settings changes a layer, "Only in that plan", or the language (asked first) (`Run`; made "Only in that plan" without a view of its own, a plan of its level that shows imports and isn't dependent first, Core's `SiteplanView.ViewOnly`, also for `AtTarget`); for its view's north with the paper straight, or into the chosen level's plan when it stands in another view (`Unfitting`, `Straighten`: Refresh, True / Project North); a deleted one where the site belongs (`AtTarget`: Refresh, asked first). Each in a plan of the level Settings chose (`OnLevel`, which reads the floor plans for Core's `SiteplanView.For`; Load from Address too), a level chosen in Settings drawn again there (`SettingsChange.Layers`); without a level a redraw keeps the import's own view (Load from Address: the active one), so back to "the active view" draws nothing again (`SettingsChange.LevelLater`). `Texts`: the import's texts as a redraw at its own turn would place them, for the terrain line labels. `Failed`: what drawing, writing or importing the plan can meet, the one list its callers catch |

**`Settings/`: the Settings window and this PC.**

| File | Responsibility |
|---|---|
| `SettingsWindow.cs` | The window (five tabs, built in code), the language, OK/Cancel and the error text; `Accept` reads the pages in the tabs' order |
| `LocationPage.cs`, `LevelsPage.cs`, `PlanPage.cs`, `LayersPage.cs` | One class per tab (Georeference, Elevations, Site plan & terrain, Layers): its fields, its `Panel`, and `Read`, which reads them back into the options and adds what's wrong to the problems; the Elevations tab's rules are Core's `LevelsChoice` |
| `DataPage.cs`, `ModelPage.cs` | The Jega tab: on this PC (the key and Test, the token, the version, the log's buttons: open the log, its folder, report a fault on GitHub) and in this project (Jega in the model, `Cleanup`: Clear selected, Clear all) |
| `SettingsInputs.cs`, `Fields.cs`, `TerrainPointTexts.cs` | What the window opens with (`SettingsInputs`, `LevelChoice`), and the pages' pieces: `Int`/`Number` from a text field (`Typed`: either decimal mark, not the other language's thousands), `Page`, `UnderBox`, `Choices`; each terrain point in its words for both pages and the receipts (`TerrainPointTexts.Of`) |
| `ProjectLanguage.cs` | The project's language (Settings) made the one spoken: both resx, the numbers, the ribbon (`Apply`, `Use`, and `Try` for a change that may not be saved; §7) |
| `Keys.cs`, `Secret.cs` | A `SiteFetcher` from this PC's key, or the "needs your key" dialog that opens Settings (`FetcherOrAsk`); DPAPI protect and unprotect of the key |

**`Util/`: Revit's general pieces.**

| File | Responsibility |
|---|---|
| `Units.cs` | **mm ↔ feet**, the only place they are converted (`FeetFromMm`, `MmFromFeet`), and Revit's points as Core's (`MmOf`, `Mm3Of`, `FeetOf`) |
| `Transactions.cs` | `InTransaction`: a change in a transaction of its own, one Undo; false when Revit stopped it |
| `ElementMove.cs` | An element turned and moved inside a transaction, unpinned for it (`TurnAndMove`): the site plan import, the lot boundary, the Toposolid |
| `Inherited.cs` | What an element made again takes over from the one it replaces. The Toposolid and the context masses (`Standing`) are created in the model's first phase, always, also the first time; the workset and a demolished phase come from the one replaced. The site plan import (`From`) takes the old one's workset and both phases; the first one goes where Revit puts it |
| `LineStyles.cs` | Jega's line styles (subcategories of Lines) and the dash pattern |
| `PerDocument.cs` | A Core `WhileOpen` for `Document` (`IsValidObject`, Revit's `Equals`): Refresh's declined redraw, the read-only warning, the updater's problem. A closed model is held until the next `DocumentClosed` (`App`) prunes them all; a cancelled close keeps it (`HeldDocumentTests`) |

`tools/ClearKey.ps1` (with `ClearKey.cmd` and `RestoreKey.cmd`) takes the key out of `settings.json` and puts it back,
to test the first-run flow. The other tools are in §9.

---

## 3. Commands

All commands are `TransactionMode.Manual`, except Site Facts, Export and About, which are `ReadOnly`. Every command
but About derives from `JegaCommand` (`Commands/JegaCommand.cs`), whose `Execute` reads the model's Jega data once
(`ProjectStore.ReadState`), applies the project's language (`ProjectLanguage.Apply`, §7) and then calls the command's
`Run(data, doc, state)`; a command that writes goes on with the `ModelState` its write returns rather than reading the
model again (`ReadStateTests` holds where the model is read). A command that places by the frame (`UsesFrame`: Load
Terrain CSV File, Generate Terrain, Draw Lot Boundary, Context Buildings, Terrain Line, Work Direction, Settings and
Layers) is Refreshed first when the site's anchor (or true north) or the site plan import has moved or turned since the
frame was laid, or nothing is kept from the anchor yet (a model from before) (`SiteTarget.Stale`: by
`Laying.FollowAnchor`'s tolerances, no geometry). Quiet when that went well (its own Undo, "Refresh"); Refresh's
receipt first, headed `Refresh_First` (`Refresh_FirstShared` under real coordinates), when it has a problem or put back
an import moved by hand; the command doesn't run when Revit stopped Refresh.

A failure `Run` doesn't catch itself goes to `Log.Escaped` (stack trace in `jega.log`, also for a refusal by Revit or a
failure Jega knows; one line when it was said once already) and `Ui.Failed` (what it was, the log's path as
`%APPDATA%\…`, so a screenshot shows no user name, and a link to its folder), and the command returns `Cancelled`,
never out into Revit's own dialog. Revit's `OperationCanceledException` (Esc in a pick) is `Cancelled` without a
message. About needs no document and stays a plain `IExternalCommand`.

The availability classes are in `Commands/ProjectOnly.cs`, chosen in `App`. Site Facts and Export have `ProjectOnly`:
greyed out with no document open and in the family editor. Work Direction and True / Project North have
`PlanViewOnly`. The buttons that write the model have `WritableProject`, for now the same: `doc.IsReadOnly` there
greyed them out in an ordinary project in Revit 2025. A file opened read-only is said once per model before the first
writing command (`ReadOnly_Warning`); what a model that really is read-only (a cloud model with view rights only) does
is untried: a failure there goes through `JegaCommand` like any other, to the log and `Ui.Failed`. About has `Always`,
so it can be opened before any project.

| Button | Class | Needs | Writes in the model | Undo |
|---|---|---|---|---|
| Load from Address | `AddressCommand` | a plan view with a level; a key | the site, Grunden's facts, the frame and where the site is kept from its anchor, the terrain, the surroundings, the import, the cross family, the labels, the context (from the same calls, when as good as Context Buildings' own; an old address's masses go); real-world coordinates when the check box is set | 1 (group) |
| Site Facts | `SiteFactsCommand` | facts kept by Load from Address; a key only for Fetch Again | nothing (the sheet beside Revit; Fetch Again shows fresh facts in the window only) | 0 |
| Work Direction | `WorkDirectionCommand` | a plan view in Project North (`PlanViewOnly`) | nothing itself: posts Revit's Rotate Project North, carries the site with the model, then Refresh once the project has turned | Revit's, then Refresh's |
| True / Project North | `ViewNorthCommand` | a plan view (`PlanViewOnly`) | the active view's Orientation, switched; the site plan drawn again for it if it stands there; the view's labels made again; silent unless a template holds the orientation | 1 |
| Load Terrain CSV File | `UpdateTerrainCommand` | a CSV in Jega's format | the terrain, the cross family, the labels | 1 |
| Refresh | `RefreshCommand` | a stored terrain | a deleted site plan drawn again (asked first), the site laid where it belongs and the import put back (`FollowAnchor`), the site plan straightened for its view, the labels, the context masses if shown, the Toposolid if there is one | 1 (group) |
| Generate Terrain | `LotTerrainCommand` | a terrain and a lot | the Toposolid, the "Terrain" level with its plan view and level heads, the "Jega Terrain" type | 1 |
| Draw Lot Boundary | `LotEdgeCommand` | a plan view with a level, a terrain, a lot | the filled region and its type; the offset, if changed in the window | 1, or 2 with the offset |
| Context Buildings | `ContextCommand` | a site from Load from Address; a key only for Shift+click or without a stored context (a large lot, a coarser grid, no surface) | the context JSON (when fetched), the masses | 1 |
| Terrain Line | `TerrainLineCommand` | a plan view, a terrain | the line styles, the cross family, its plan's labels, a seed line | 1, then the user's own drawing |
| Settings, Layers | `SettingsCommand`, `LayersCommand` (on the Layers tab) | nothing | the options, the language too; optionally a redrawn site plan, shared coordinates, the floor's DVR90 (the Survey Point's elevation, or `FloorDvr90Mm`), the cross and text sizes; then Refresh. "Clear selected"/"Clear all" on the Jega tab: the chosen parts gone, in a transaction of their own | 1 (group, Refresh inside); a clearing 1 |
| Export | `ExportCommand` | a terrain | nothing (writes two files) | 0 |
| About | `AboutCommand` | nothing | nothing | 0 |

```mermaid
graph TD
  LFA["Load from Address"] --> KEYS["Keys.FetcherOrAsk"]
  CB["Context Buildings"] --> KEYS
  KEYS -->|no key| SET["Settings"]
  LFA --> IMP["SiteplanImport"]
  SET -->|a layer or the language changed| RD["SiteplanRedraw"] --> IMP
  REF -->|deleted, or not straight for its view| RD
  SET -->|OK, the project changed| REF["Refresh"]
  CMD["a command that places by the frame"] -->|the anchor or the import moved| REF
  WD["Work Direction"] -->|after Revit's turn| REF
  REF -->|a Toposolid exists| GEN["LotTerrainCommand.Generate"]
  GT["Generate Terrain"] --> GEN
  LFA --> UPD["TerrainLines.Update"]
  LTF["Load Terrain CSV File"] --> UPD
  REF --> UPD
  TL["Terrain Line"] --> UPD
  SET --> UPD
  UP["TerrainLineUpdater"] --> UPD
```

What each one calls, on its main path:

- **Load from Address:** `Keys.FetcherOrAsk` → the state's options (`OptionsUnreadable`: asked before writing over them) →
  `AddressWindow` (`SiteFetcher.SearchAddress`, `AddressPoint`, `Lot`, `PlanTerrain` and `GridChoice`; `Fetch`, which
  draws the DXF in the language spoken and dates the surroundings, beside `FetchFacts`; `TerrainGrid.Parse`) →
  `CoordinateChoice.Ask` (`AddressMove`, `AddressLoad`) → `CrossSymbol.Prepare` → one group:
  - [Site] `ProjectStore.WriteSite`, `WriteSiteFacts`, the options' anchor, `ContextMasses.Remove` and `ClearContext`
    (new address), `WriteContext` (the context from the same calls), in the order of `AddressLoad.Steps`:
    `Laying.FollowAnchor` (not for a new address by real coordinates), `Georeferencer.MoveOrigin`,
    `Georeferencer.Apply` (real-world coordinates), the target (`SharedCoordinates.Place`, `Placement.Landing` within
    reach, `AddressMove.Landing`, or where the old one was), `AnchorPoint.HoldHere` (a new address kept in place)
  - [Import site plan] `SiteplanImport.Import` in the view `SiteplanRedraw.OnLevel` gives (drawn again first with the
    paper straight in a turned project):
    `doc.Import` (Origin to Origin, mm), turn and move onto the target, mark it, keep the drawing's turn
  - [Load terrain] `Laying.Lay`, `WriteTerrain`, `WriteSurroundings`,
    `TerrainMarks.Draw` (`CrossSymbol.Load`, `TerrainLines.Update`)
  - the receipt names each layer left out with its reason (`MissingLayers`, `Receipts.MissingLine`)
- **Site Facts:** `ModelSite.Read(doc, Facts | Layers | Terrain, swallows: true)` → `SiteFactsFetch.Facts` →
  `SiteSheetBuilder` → `SiteFactsWindow` (shown, not a dialog); Fetch Again: `SiteFetcher.FetchFacts` with this PC's
  key.
- **True / Project North:** [one transaction] `PLAN_VIEW_NORTH` switched, `SiteplanRedraw.Straighten`,
  `TerrainLines.Update` of the view.
- **Work Direction:** posts Revit's Rotate Project North; once the project has turned, `Laying.CarryWithModel` (its own
  transaction) → `RefreshCommand.Run`.
- **Load Terrain CSV File:** file dialog → `TerrainGrid.Parse` → `CrossSymbol.Prepare` → `WriteTerrain`,
  `TerrainMarks.Draw`.
- **Refresh:** `StoredTerrain.TryGet` → the redraw question (a deleted site plan; `RefreshPlan.OfferRedraw`) →
  `TerrainMarks.Prepare` (the cross family, outside any transaction) → with the masses shown, `ContextMasses.Stored` and
  `ContextMasses.Compute` (`BuildingMesh.All` in a `WorkWindow`, off Revit's thread and before the group; cancelled or
  failed, the masses are left as they are and said, `RefreshPlan.Masses`) → one group: [Refresh]
  `SiteplanRedraw.AtTarget` (if yes), `Laying.FollowAnchor`, `SiteplanRedraw.Straighten`, `TerrainMarks.Draw`,
  `ContextMasses.Build` → `LotTerrainCommand.Generate` (if a Toposolid exists).
- **Generate Terrain:** `ModelSite.Read(doc, Terrain)` → `LotOutline.Find` and `Holes` (`ModelSite.Read` of the
  layers) → `WorkWindow`: `LotTerrain.Compute`, `LevelAt` → the fingerprint (`ToposolidInputs`) →
  `ToposolidDecision.Read` → keep (record or move: `ExistingToposolid.Kept`, `Follow`, `Keep`, `LevelTo`) or, as one
  `draw` step, `ToposolidMaker.Rebuild`: delete the old one, `TerrainLevel`, `TerrainType`, `Toposolid.Create` and
  `ToposolidCheck.Shift` at its points → `AddPoints` (`ToposolidPoints.AtCreate`; its own transaction,
  `RollBackOnErrors`) → the check (`ToposolidCheck.Check`), `LevelTo`, `Mark`, `WriteBuilt`, in one
  `TransactionGroup`. If Revit refuses it with holes, it all rolls back and tries again without them; Revit refusing
  `AddPoints` gives up only the points added.
- **Draw Lot Boundary:** `StoredTerrain.TryGet`, `LotOutline.Find` → `EdgeRegions.FindType` or `CreateType`, delete
  the old region, `FilledRegion.Create` (with holes moved off the outline as the Toposolid's,
  `LotOutline.HolesOffLot`, else without) → `ResultWindow` (`EdgeLevels.Compute`) →
  [Offset] `ProjectStore.WriteOffset`.
- **Context Buildings:** `ContextToggle.Of` (shown and no Shift: [off] `ContextMasses.Remove`). Otherwise
  `ContextMasses.Stored` (`ModelSite.Read` of the buildings and the surface kept by Load from Address; one that can't
  be read is said, not fetched over), or (Shift+click, or none kept) `Keys.FetcherOrAsk` → `WorkWindow` →
  `SiteFetcher.FetchContext` → `Context.Parse` → `ContextMasses.Compute` (`BuildingMesh.All` in a `WorkWindow`, off
  Revit's thread, before the transaction) → [on] `WriteContext` (when fetched), `ContextMasses.Build`.
- **Terrain Line:** `StoredTerrain.TryGet`, `CrossSymbol.Prepare` → [Terrain Line] `CrossSymbol.Load`, the two line
  styles, `RemoveSeeds`, `TerrainLines.Update` of its own plan, a seed detail line → `PostCommand(CreateSimilar)`.
- **Settings:** reads everything (`SettingsInputs`, `LotTerrainCommand.TerrainPoints`) → `SettingsWindow` (its Jega tab
  may clear parts at once: `Cleanup.Clear`, its own transaction) → `SettingsChange.Of` → `SettingsPlan.Questions` (the
  redraw for the language, a layer changed is drawn again unasked; the coordinates; putting them back; the floor with
  links) → `ProjectLanguage.Try` (the chosen language spoken; back if not saved) → `MachineOptions.Save` (outside any
  transaction) → one group: [Settings] `WriteOptions` (`SettingsPlan.ToWrite`), `SiteplanRedraw.Run`, an anchor
  changed (`AnchorMove`): `Georeferencer.Apply`, putting coordinates back, `Laying.MoveSiteTo` (`Landing` with the
  site's own turn kept, but real coordinates' north; a point over 10 km off leaves the site where it is,
  `AnchorMove.Lands`, and the receipt says why, `AnchorMove.Said`, as the page did before OK); the floor's DVR90 (the
  Survey Point's elevation, or `FloorDvr90Mm`), a new offset `WriteOffset` (`SettingsChange.NewOffset`), then once
  `TerrainLines.Update` for the cross and text size, the offset and a redraw of the site plan → `Keep` →
  `RefreshCommand.Run` (not when only the drawing changed) → `Assimilate`.
- **Export:** `ModelSite.Read(doc, Terrain)` → folder dialog → the stored CSV, and `ModelSite.Read` of the surroundings
  → `SiteplanDxf.Write` in the project's language → two files.

---

## 4. From address to Toposolid

```mermaid
sequenceDiagram
  participant U as User
  participant W as AddressWindow (WPF, worker threads)
  participant F as SiteFetcher (Core)
  participant S as Services
  participant C as AddressCommand (Revit thread)
  U->>W: types "Brøndumsvej 4"
  W->>F: SearchAddress (200 ms debounce)
  F->>S: Adressevælger /husnumre/soeg
  U->>W: picks, Load
  W->>F: AddressPoint(id) → text, E, N (UTM32 m)
  W->>F: Lot(E, N) → the lot the point lies in
  W-->>U: a large lot? GridChoice (0.4 / 0.8 / 1.2 m …)
  W->>F: Fetch(…)
  par in parallel
    F->>S: WFS: nine layers round the lot (lot + HeightPlan.Reach, 50 m by default, so Settings can show more without fetching)
    F->>S: DAR house numbers, and BBR building numbers once the buildings are in
    F->>S: WCS dhm_terraen and dhm_overflade (lot + HeightMargin, whole 0.4 m cells, as many parts as the terrain alone)
  end
  W->>F: FetchFacts(…), beside Fetch: Plandata, DAR, BBR, Matriklen for Site Facts
  F->>F: Make: the terrain cut to lot + 5 m, Roofs, and ContextJson if ContextFromFetch, from both grids
  F-->>W: LoadedSite(Context, Csv, Dxf, HouseGroundMm, LotMm, SurroundingsJson, ContextJson, SkippedLayers)
  W->>W: TerrainGrid.Parse(Csv)
  W-->>C: the window closes with the result
  C->>C: one group: Site → import DXF → store terrain, frame, labels
  U->>C: moves the Project Base Point, Refresh
  C->>C: FollowAnchor: frame := Target (the anchor's place and true north), the import put back
  U->>C: Generate Terrain
  C->>C: LotTerrain.Compute (off Revit's thread) → Toposolid.Create + AddPoints on the "Terrain" level
```

Step by step:

1. **Address point**: Adressevælger's *adgangspunkt* as E/N in ETRS89/UTM32, metres (DAR when Adressevælger can't).
   The project's origin is that point rounded to whole metres (`ProjectOrigin.Of`): the site's 0,0.
2. **Lot**: Matriklen's `Jordstykke_Gaeldende` the point lies in (`WfsClient.Lot`; even-odd, so holes count), or a lot
   picked by its matrikelnummer.
3. **Terrain plan**: the lot's box plus `TerrainMarginM` (5 m), snapped outwards to whole cells, so at 0.4 m the values
   are the model's own and not resampled. More than `MaxCellsPerCall` (400) cells a side means parts. More than
   `MaxPoints` (3,000,000; the 0.4 m grid up to about 680 m) refuses that grid, and the window offers a coarser one.
   The limit is the time and memory, not the bytes: the grid is read on every terrain line edit, and Generate Terrain
   holds every node inside the lot as a candidate for `Tin`.
4. **Fetch** (`SiteHub.Get`, all side by side): nine WFS layers (lots, buildings, roads, water, manholes, gullies,
   trees, tree groups, hedges; `Sources.WfsLayers`), DAR's house numbers, the height model's terrain and surface
   (`dhm_terraen`, `dhm_overflade`), and BBR's building numbers once the buildings and lots are in. Only the lot and the
   terrain are required; every other part the load goes on without, said in the receipt. Site Facts' facts are a
   `FetchFacts` of their own beside it, so a fault there never fails the load. A WFS answer must be a
   `FeatureCollection`, and one that says `numberReturned < numberMatched` fails rather than draw a plan with buildings
   missing.
5. **What Core makes** (`SiteFetcher.Make`), in memory, everything from the site's 0,0:
   - the **terrain CSV**: one line per cell centre, `X,Y,Z` in mm, X/Y from the site's 0,0, Z DVR90, rows from the
     south
   - the **surroundings JSON** (UTM32 m)
   - the **DXF**, with its 0,0 at the site's 0,0
   - the **house ground**: the highest terrain along the largest building on the lot, offered for ±0.00
   - the **lot** in mm from the site's 0,0
   - the **context JSON**, when the grids are as good as Context Buildings' own
6. **In Revit**, after the window closes: §3, Load from Address.
7. **Refresh**, after the user has moved or turned the anchor (the Survey Point, the Project Base Point, true north):
   `Laying.FollowAnchor` lays the frame on `SiteTarget.Of` (`JegaSiteAnchored` placed from the anchor as it is now; by
   real coordinates `SharedCoordinates.Place`) and puts the import back on it. The import is only a drawing: moved by
   hand it is put back and said, exploded or deleted nothing is lost.
8. **Generate Terrain**:
   - the stored lot, placed by the frame, back to site mm (`Placement.ToCsv`)
   - `LotTerrain.Compute`, off Revit's thread: the edge every ≤ 400 mm (`EdgeStepMm`) plus every corner, nodes inside
     every 400 mm, every node of the grid (`InteriorStepMm`), holes left out
   - of the edge only the points it needs within 10 mm (`Tolerances.ToposolidEdgeMm`; `LotTerrainResult.SentEdge`,
     `ToposolidEdge.Kept`): given every point, Revit leaves some out on its own, already below 1,000 edge points, and
     the edge sags there
   - of the nodes inside only those `Tin.Thin` needs for every other to lie within 25 mm (`Tolerances.ToposolidInsideMm`)
     of Delaunay triangles over those sent, the edge sent fixed, at most `MaxToposolidPoints` (20,000, the project's own in Settings > Site plan & terrain > Advanced) sent in all; the
     receipt says "within 25 mm of the height model's points" (`Generate_Within`), or with the budget hit the worst in
     whole mm rounded up (`Generate_BudgetHit`, `Shown.MmUp`). The promise
     holds at the nodes, not for the terrain between them, and against our triangles; Revit's are measured after it is
     made (`ToposolidCheck.Between`, `what=between`: `left_out`, `measured`, `median_mm`, `worst_mm`, `over`)
   - model points `Placement.Point(x, y, Z = DVR90 − Dvr90.AtRevitZero)`
   - `Toposolid.Create` on the "Terrain" level at the lowest point, with the points sent (`LotTerrainResult.Sent`: the
     edge's first) up to `MaxCreatePoints` (9,000; `ToposolidPoints.AtCreate`). Revit 2025's `Create` keeps only about
     10,000 points and leaves edge points out to get there
   - one median shift is corrected (`ToposolidCheck.Shift`: at `Create`'s points, the inside too, on a vertex of their
     own within 1 mm; at least 3 and half of them, or none), before any point is added
   - the rest, in their order, added with the slab shape editor's `AddPoints`, lifted by the same shift, in a
     transaction of its own: refused, thrown or posted as an error, only they are rolled back, the Toposolid from
     `Create` is kept and said (`Generate_AddRefused`), and recorded coarse, so the next run makes it again
     (`ToposolidDecision.Coarse`, `Generate_WhyAgainCoarse`) rather than keep it or move it. `AddPoints` is expected to
     keep every point (seen with 41,978; the largest lots are untried). The `draw` step logs `created`, `create_ms`,
     `added`, `add_ms`, `add_refused`, and the shift at the added points alone (`added_median_mm`, `added_median_of`)
   - checked (`ToposolidCheck.Check`): every edge point, sent or not, on the boundary between the two vertices it lies
     between, and every vertex on the boundary (within 10 mm of the edge, `EdgeLine`) against the terrain there; logged
     as Revit made it and as made (after `LevelTo`)
   - the site moved or turned later: followed (`ExistingToposolid.Follow`) unless the place is the same
     (`ToposolidInputs.SamePlace`); in place when most of the lot's corners have a vertex (`ToposolidCheck.InPlace`)
   - a Toposolid recorded as "site@place" with all edge points and all nodes at its spacing (by default 800 mm, so a
     project at today's default is compared with that) has another fingerprint (`EarlierSiteInputs`): made again once,
     and said so (`ToposolidDecision.Earlier`). One from 0.9.0-beta.1 (a fingerprint without "@") is not recognised:
     it is made again as "changed". Any later change to the spacing, the thinning, its tolerances or budget does the
     same, as "changed"
   - moved up or down later (`ExistingToposolid.Keep`), it is still the terrain while no boundary vertex is off by more
     than 20 mm (`ToposolidCheck.StillTheTerrain`)
   - the level moved to Settings' "Terrain level at"; the Toposolid marked and fingerprinted

**After the first load, nothing reads the import for the site's place.** Everything is placed from the stored **frame**
(where the site was laid last), which only `Laying` writes: Load from Address and Refresh (`Laying.Lay`,
`FollowAnchor`), Settings (`Laying.MoveSiteTo`) and Work Direction (`Laying.CarryWithModel`); where the site belongs is
kept beside it from the anchor (`JegaSiteAnchored`, `SiteTarget.Of`). Moving the anchor does nothing until Refresh.
That is deliberate (one consistent place, one Undo); every command that places by the frame Refreshes first when the
anchor or the import moved since (§3, `UsesFrame`). Only the updater can't (§11). Work Direction carries the site with
the model Revit turned (its own transaction before Refresh: the site's shared coordinates kept in `JegaSiteAnchored`),
as Revit may turn about another point than the anchor. Revit's own Rotate Project North is carried too when the import
lies where the shared coordinates carry the site (`AnchoredPlace.ModelTurned`); without an import it reads as true
north turned, and the site turns about its anchor.

---

## 5. What is stored where

### 5.1 In the model (Extensible Storage, `ProjectStore.cs`)

- **Schema rules:** every schema is read with `AccessLevel.Public` and written with `AccessLevel.Vendor` under the
  `.addin`'s VendorId `JEGA` (`ProjectStore.VendorId`): anyone can read what Jega keeps, only Jega can change it.
- **Numbers:** numbers that aren't `int` are stored as invariant text (`"R"`).
- **Where each schema lives:** each one is on its own `DataStorage` element, found as the `DataStorage` with the lowest
  id that has a valid entity of that schema. Two people writing a schema for the first time in a shared model, before
  each other's sync, make two; by the lowest id everyone uses the same one afterwards, and the other's first write is
  passed over. The exceptions are `JegaBuilt`, `JegaElement`, `JegaOwner`, `JegaSiteplanTurn` and `JegaLabelLines`,
  which sit on Jega's own elements, and `JegaBlob`, one `DataStorage` per part, found by `Name`.
- **Fixed forever:** a schema in a model can't gain or change a field; a new layout is a new GUID. Every field below is
  a contract with every model ever saved.
- **Which Jega wrote it:** the four JSONs (the options, and the surroundings, context and facts, in their blobs)
  carry the version that wrote them (`WrittenBy` in the options, `writtenBy` in the other three; `Build.Version`), and
  each `JegaBlob` has its own `WrittenBy`. Jega doesn't read it yet: it is there so a later one can tell which models
  had a bug of an earlier one. A JSON from before 0.9.0-beta.1 has none.

**The site's four parts as bytes (since 1.0):** the terrain, the context (with the surface), the surroundings and the
facts are each one `JegaBlob` on a `DataStorage` of its own (`BlobStore.cs`), found by `Name`. A new part is a new name,
never a new schema. `Data` starts with the format's version byte (`Jega.Core.StoredBytes`, tested in
`StoredBytesTests`):

- `terrain` v1: `01`, x0, y0, step (float64 LE, mm), nx, ny (int32 LE), then gzip of nx × ny heights in 0.1 mm, rows
  from the south, west to east, each the zigzag 7-bit difference from the one before. Over `TerrainGrid.MaxCells`
  (12,000,000) is refused before anything is allocated.
- `context`, `surroundings`, `facts` v1: `01`, the JSON's UTF-8 length (int32 LE, at most 64 MB), then the JSON gzipped.
- gzip's CRC-32 and the length/count catch damage: `TerrainGridException`/`FormatException` with a plain message, never a
  wrong part.

**The context JSON** (v1, `Context.Write`, read by `Context.Parse`): `version`, `units` (`mm`), `origin`, `z`
(`DVR90`), `source`, `writtenBy`, then `buildings`: per building in the box, `ring` (its outline in mm from the
project's origin, or the address point without one), `base` (its ground: the lowest terrain at its corners), `top`
(the 90th percentile of the surface inside it: the roof without a chimney), both mm DVR90, `own` (it stands on the lot)
and `bbr` (GeoDanmark's BBRUUID, if any). A building under 4 surface cells or lower than `ContextMinHeightM` (1.5 m)
is left out. `surface` is the one grid over the box the roofs are read from: `x0`, `y0` (the south-west cell's centre),
`step` (mm), `nx`, `ny`, `heights` (terrain and surface, `SiteSurface.Pack`), `buffered` (true when a `drawn` box was
given) and `beyond` (the outlines of the buildings outside `drawn`; empty when `drawn` is null, as the whole box is
drawn). It is still version 1: a Jega that doesn't know `surface` reads the buildings alone.

A Jega from before 1.0.0 kept them as text: the CSV in `JegaSettings.Csv`, each JSON in `JegaContext`,
`JegaSurroundings`, `JegaSiteFacts`. That text is never read: such a model opens as one without the four parts, until
Load from Address fetches them again. Writing the settings writes `JegaSettings.Csv` as "", writing or clearing a JSON
part deletes its old schema's `DataStorage`. "Jega in the model" clears the text only with a part that has bytes: a part
kept only as text shows as not kept there, greyed out, and its text goes when the part is written. Those three schemas are
never written again; `JegaSettings` keeps the terrain's source, `ImportedUtc` and the offset.

**Clearing (Settings > Jega > Jega in the model):** `Core.StoredParts` lists the four data parts and three kinds of elements
(`siteplan`: the import and its CAD type when no other import uses it; `masses`; `ground`: Toposolid, Terrain level,
lot boundary) and measures the data from `ProjectStore.ReadStored` (the same pieces as `FromStored`).
`Cleanup.Clear` deletes the chosen parts' `DataStorage` (`ProjectStore.Storages`: the blob, the old text, and for the
terrain its settings) and elements (`ProjectStore.Marked`, so copies stay) in one transaction; in a shared model a part
with anything borrowed or not current (`TerrainLines.Held`) is left and said; the Terrain level only goes when nothing
but Jega's is on it and its plans are on no sheet and hold nothing of the user's. Clearing the terrain removes the
labels (`TerrainLines.Update`). Site, options, coordinates, line styles, text type and cross family are never cleared.

| Schema | GUID | Where | Fields | Written by |
|---|---|---|---|---|
| `JegaBlob` | `3f6b9d2e-8c41-4a7e-b05d-e19a72c4f638` | one DataStorage per part | `Name` (`terrain`, `context`, `surroundings`, `facts`), `Version` (int, the format; also `Data[0]`), `WrittenBy` (`Build.Version`), `WrittenUtc` (ISO "o"), `Data` (array of byte) | `BlobStore.Write`, from `ProjectStore.WriteTerrain` and the JSON parts' writes (Load from Address, Load Terrain CSV File, Context Buildings) |
| `JegaSettings` | `629cadf7-f6d3-44f6-9fb7-43d609f9558f` | DataStorage | `SchemaVersion` (int, 1), `Csv` (written as "" since 1.0; an older model's terrain as text, never read), `FileName` (the CSV's name, or the address), `FilePath` (the same: never a folder on someone's PC), `ImportedUtc` (the terrain's stamp), `LastOffsetMm` (int), `SamplingMm` (int, unused), `Dvr90OverrideMm` (unused, always ""; `ProjectOptions.FloorDvr90Mm` keeps the floor) | `WriteTerrain`, `WriteOffset`, Settings |
| `JegaOptions` | `1824e7c3-73d0-4a0d-9a6c-981333f878dd` | DataStorage | `Json` = `ProjectOptions` | Settings; Load from Address (the anchor) |
| `JegaSite` | `d97cbc99-2292-4224-a94a-fb07e100c303` | DataStorage | `Address`, `AddressE`, `AddressN` (UTM32 m), `Lot` (`x,y;x,y;…` mm from the site's 0,0), `HouseGroundMm`, `FrameX`, `FrameY` (internal feet), `FrameAngle` (rad, counter-clockwise from project north): where the site was laid last; all text | Load from Address, Refresh (frame), Settings (frame) |
| `JegaSiteAnchored` | `9d3b6e17-52a8-4c0f-b1e4-6a7c2f80d935` | DataStorage | `Anchor` (`ProjectOptions.SiteAnchor` it was kept from, `shared-base` under real coordinates that didn't place it), `X`, `Y` (internal feet along the anchor's east and north), `Turn` (rad from the anchor's north, true north), `SiteE`, `SiteN` (the site's 0,0 in the shared coordinates then, mm), `North` (true north then, rad), `By` (who wrote it); text. None: the frame stands until Refresh keeps it (an import moved since is followed once) | `Laying.Lay` (Load from Address, Refresh, Settings), `Laying.CarryWithModel` (Work Direction, its own transaction) |
| `JegaSurroundings` | `ec4fbd4c-c87b-4dde-96e3-5770d089ecd3` | DataStorage | `Json` = the surroundings v1 (`SurroundingsJson`, UTM32 m), with an optional `fetchedUtc` (ISO "o", UTC): when it was fetched, the date of the drawing's credit. The `surroundings` blob holds the same JSON | nothing now: never read; deleted when the part is written or cleared |
| `JegaSiteFacts` | `7f2c4e9a-1b6d-4a83-9e57-c0d3a8f15b26` | DataStorage | `Json` = `FetchedFacts` v2 (`version`, `writtenBy`, `fetchedUtc`, `planning`, `planExtras`, `property`; camelCase, enums as names; v1 is not read: load again). The `facts` blob holds the same JSON | nothing now: never read; deleted when the part is written or cleared |
| `JegaContext` | `3ec034ae-fb35-495e-8a49-d9e0ede1479f` | DataStorage | `Json` (context v1, mm from the site's 0,0). The `context` blob holds the same JSON | nothing now: never read; deleted when the part is written or cleared |
| `JegaCoordinatesBefore` | `b0aad07a-258f-4622-ac88-923444aaac6e` | DataStorage | `EastWest`, `NorthSouth` (shared coordinates of Revit's 0, feet), `Angle` (rad); text, empty = none | `Georeferencer.Apply` (only when Jega's are set over the project's own); Settings puts them back |
| `JegaAnchorOffset` | `e2f70f4d-f319-43ba-bbbb-65d58c69b38a` | DataStorage | `X`, `Y` (internal feet; text, empty = on the anchor): where the site's 0,0 is held from the Revit anchor after a new address was kept in place | `AnchorPoint.HoldHere` (Load from Address), `AnchorPoint.ForgetHold` |
| `JegaOrientationBefore`, `JegaImportOrigin` | `7c1e4b2a-5f83-4d6e-9a17-2b8c0d3e6f41`, `af005244-bbdc-47e4-952f-51661c55c2a5` | DataStorage | **Retired**: left in older models, unread; never reuse the GUIDs. The first held the project's orientation while the plan set true north; the second an import's own 0,0 when it was drawn from the lot's centre. Jega sets true north only by real coordinates now, and the drawing's 0,0 is always the site's | nothing |
| `JegaBuilt` | `b9862aa3-2091-475b-b5d8-d4e4b9491752` | on the Toposolid | `Inputs` (SHA-256 of the outline, points and thickness in site mm, then `@` the site's place and `#` its shape as made, with `coarse:` before it when Revit refused the points added after `Create`; `Core.ToposolidInputs`), `Dvr90Mm` | Generate Terrain |
| `JegaSiteplanTurn` | `5b0a7c1e-3d2f-4a86-9c41-7e2d6f8b1a93` | on the site plan import | `TurnDeg`: the turn its drawing was given (the import's north is its own turn plus this) | `SiteplanImport` |
| `JegaElement` | `ebc7dc20-447c-4c69-8b5d-9d32f778d837` | on Jega's elements | `Role` | `ProjectStore.Mark` |
| `JegaOwner` | `cccaf877-a02a-44cc-955b-4dab6684b7cd` | beside `JegaElement`, on the elements Jega makes again and deletes | `Element`: the UniqueId of the element the mark was put on; on another element it is a copy (rule 7) | `ProjectStore.Mark(own: true)` |
| `JegaLabelLines` | `c882cb01-b098-4bc6-95f9-489bf8988ed2` | on each terrain line label (text note, cross) | `Lines`: UniqueIds, space separated. **The contract:** a label knows *some* of its chain's lines (the pieces it is at); every line of a chain is on some label in its view; one gone or no longer a terrain line means that view is made again | `TerrainLines` (`ProjectStore.MarkLines`) |

**Roles** (`JegaElement.Role`). Jega finds and replaces its elements by role, never by name, so the user may rename
them.

| Role | On | Made by |
|---|---|---|
| `Siteplan` | the site plan `ImportInstance` | `SiteplanImport`; `Laying.FollowAnchor` adopts a hand import with a `GRUND` layer (`SiteplanMark.ToFollow`) |
| `LotTerrain` | the `Toposolid` | Generate Terrain |
| `TerrainLevel` | the "Terrain" `Level` | Generate Terrain |
| `LotEdge` | the lot boundary `FilledRegion` | Draw Lot Boundary |
| `Context` | the neighbours' `DirectShape`s | Context Buildings |
| `LineLabel` | label `TextNote`s and cross `FamilyInstance`s | `TerrainLines.Update` |
| `LineSeed` | the temporary seed detail line | Terrain Line |
| `LabelText` | the labels' `TextNoteType` | `TerrainLines` |
| `Cross <size>` | the fixed-size cross `Family` | `CrossSymbol.Load` |

**Outside Extensible Storage**, Jega changes ordinary Revit data:

- **The Survey Point's elevation** (the shared elevation at the internal origin). Settings sets it to the floor's DVR90
  for relative elevations, unless the floor is kept in Jega instead (`ProjectOptions.FloorDvr90Mm`,
  `SettingsPlan.FloorInJega`): always under Manual georeference (an anchor other than the shared coordinates), and when
  the project has links (Revit links, or linked CAD not in a drafting view, `SharedCoordinates.HasLinks`) and the user
  answers at OK to keep the links where they are. Once kept in Jega, that is the one used. If the Survey Point still
  holds a floor from before, Settings says so (`Levels_RelativeKeptSurvey`).
- **Shared coordinates and true north.** Only real-world coordinates change them (`Georeferencer.Apply`: the site's
  0,0 gets its E/N and true north, nothing in the model moves; a surveyor's are left alone unless the user sets Jega's
  over them, and then the previous values are kept in `JegaCoordinatesBefore`, which Settings can put back), and a new
  address moves the Project Base Point's E/N (`Georeferencer.MoveOrigin`, true north kept). Nothing else turns true
  north: the site turns to it, never the other way round.
- **Named elements and types**, all from `Config.Current.Revit`, made once and the user's afterwards:
  - line styles "Jega Edge", "Jega Line" and "Jega Line (elevations only)"
  - text type "Jega 2mm" (renamed `Jega <n>mm`, e.g. "Jega 2.5mm", when its size changes)
  - family "Jega Cross"
  - Toposolid type "Jega Terrain"
  - level "Terrain" ("Jega Terrain" if the name is taken) with a plan view
  - filled region type "Jega Lot Boundary"
- **The CAD type** "Jega siteplan.dxf", from the import's file name (`SiteplanImport.Name`, a constant, not in
  `Config`): invariant 13.
- **Workset and phases** (`Inherited`): the Toposolid and the context masses are created in the model's first phase,
  always (`Inherited.Standing`: they stand there already); the workset and a demolished phase come from the one they
  replace, and the first one goes in the active workset. The site plan import takes the old one's workset and phases
  (`Inherited.From`); the first one goes where Revit puts it: the active workset, the view's phase. An element owned by
  a view keeps the view's workset.

**Size:** the terrain as bytes is about 1.4 bytes a point (Skagens Museum: 78,588 points, 107 kB against 1.85 MB of
CSV); a million points about 1.5 MB against 25 MB of CSV, the largest grid Jega fetches (`MaxPoints`, 3 million)
about 4.4 MB. The JSON parts shrink to between a sixth (surroundings) and three quarters (a context, whose surface is
packed already).

### 5.2 On the PC

| Path | What | Written by |
|---|---|---|
| `%APPDATA%\Jega\settings.json` | `MachineOptions`: `DatafordelerKeyProtected` (DPAPI, CurrentUser, entropy `Jega.DatafordelerKey`, Base64), `AddressToken`. Never in a model | Settings (the Jega tab, On this PC) |
| `%APPDATA%\Jega\<Revit version>\Jega Cross.rfa` and `.kind` | the cross family, and whether it is `parametric 1` or `fixed <mm>` | `CrossSymbol.Prepare` |
| `%APPDATA%\Jega\jega.log` | one logfmt line per event (`Core.Log`, §8.4); over 1 MB it becomes `jega.old.log` (one kept) and a new one starts. Called `updater.log` before 0.9 | `Core.Log` → `JegaLog.Append` |
| `%LOCALAPPDATA%\Jega\last-folder.txt` | Load Terrain CSV File's last folder | `UpdateTerrainCommand` |
| `%TEMP%\Jega\<guid>\Jega siteplan.dxf` | the DXF for one import; deleted after it. Kept only after a failed import in Load from Address, so it can be imported by hand; a redraw (`SiteplanImport.FromText`) always deletes it | Load from Address, the redraw |
| `%APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle` | the add-in (one `Jega.addin` per Revit, §9); an old copy in `%APPDATA%\Autodesk\Revit\Addins\2025` is removed | `-p:DeployToRevit=true`, or the installer (§9) |

---

## 6. Coordinates, units and elevations

```mermaid
graph LR
  UTM["ETRS89 / UTM32 (EPSG:25832)<br/>E, N in metres (PointM)<br/>fetching, surroundings"] -->|"minus the project's origin, × 1000<br/>ProjectOrigin.ToMm"| SITE["Site coordinates (PointMm)<br/>mm from the site's 0,0<br/>true north up (+Y)<br/>CSV, lot, context, DXF"]
  SITE -->|"Placement.Point: SiteFrame.ToModel, mm → ft"| INT["Revit internal<br/>feet, project north +Y"]
  INT -->|"Units.MmOf, Placement.ToCsv"| SITE
  DVR["Z: mm DVR90"] -->|"− Dvr90.AtRevitZero, mm → ft"| Z["Revit Z, feet"]
```

- **The site's 0,0 is the project's origin:** the address point rounded to whole metres, a half up
  (`ProjectOrigin.Of`, `ModelState.Origin`), so shared coordinates read as round numbers there. The CSV, the stored
  lot, the context and the DXF all use it; the address point itself is information only. A model without an origin
  (none stored) uses the address point.
- **Site coordinates** are Core's frame: mm from the site's 0,0, axes east and north.
- **Point types carry the unit:** `PointM` is UTM32 or the drawing in m (the project's origin too), `PointMm`/`PointMm3`
  mm (from the site's 0,0, from Revit's internal origin or in the shared coordinates: the variable's name says which),
  `Direction` a unit vector with no unit. `Geometry` and `LineChains` are generic over `IPlanPoint`, so a point keeps its
  type through them. Nothing converts between them implicitly.
- **Feet stay in Revit:** Revit's points go into Core's geometry as mm (`Units.MmOf`, `Units.Mm3Of`), tolerances too
  (`Tolerances`, lengths in mm, angles in degrees; Revit takes a length through `Units.FeetFromMm`). The one exception
  is `ModelState.Frame`, `AnchorOffset` and `CoordinatesBefore`, kept in feet as stored (§5) because Revit lays the site
  (and Settings puts the coordinates back) by those exact numbers; Core only asks whether there is a frame and its angle.
- **`Placement`** is an `Origin` (the site's 0,0 in internal feet, Z 0) and a `Rotation` (true north → internal), and the
  same as Core's `SiteFrame` in mm (`Frame`). `Point(xMm, yMm, zFeet)` goes into the model; `ToCsv(XYZ)` comes back
  in site mm and drops Z.
  - `Get` returns the stored **frame**. Without one, `Landing` uses Settings' anchor (`ProjectOptions.SiteAnchor`): the
    shared coordinates (the default, `shared`: `SharedCoordinates.Place`, the site's 0,0 at its real E/N), the Survey
    Point, the Project Base Point or the internal origin, always turned by the project's true north
    (`AnchorPoint.Of`).
  - `SharedCoordinates.Place` is only trusted if it lands within 10 km of the internal origin
    (`RealCoordinates.TooFar`). Otherwise the shared coordinates aren't UTM32, and Jega georeferences or falls back to
    the anchor.
- **North angle:** `Transforms.NorthAngle(t) = atan2(−BasisY.X, BasisY.Y)`, radians counter-clockwise from project
  north. A mirrored import (BasisX × BasisY pointing down) can't be followed, and Jega says so.
- **Elevations:** all terrain heights are mm DVR90.
  - `Dvr90.AtRevitZero` is `ProjectOptions.FloorDvr90Mm` when set, else the Survey Point's elevation
    (`Dvr90.SurveyPointMm`, the shared elevation of the internal origin).
  - Revit Z = DVR90 − `AtRevitZero`. 0 means absolute elevations, which is the default.
  - "Relative" makes Settings set the Survey Point's elevation to the floor's DVR90, or keep it in `FloorDvr90Mm`
    (Manual georeference, or links the user keeps where they are; §5.1).
  - "Terrain point on a level" works out the same value once, at OK, and stores it the same way (`LevelsChoice`).
- **Grids:** the height model's rows run **from the north** (GeoTIFF); `TerrainGrid` and the CSV run **from the south**.
  `Dtm.TerrainCsv` and `Dtm.FromGrid` convert. The model's cells are 0.4 m.
- **Units:** `Units.FeetFromMm` and `MmFromFeet` (Revit's `UnitUtils`) are the only conversions. The DXF is imported
  in millimetres, Origin to Origin.
- **Numbers shown** go through `Texts.Numbers` (Core's, also Revit's by a global using), the project's language (§7):
  a decimal comma in Danish, a point in English. Elevations are in metres to two decimals (`Shown.Level`; "-0,00" is
  written "0,00"). Stored numbers are invariant `"R"`, and the fields in Settings read a comma or a point
  (`Typed.Number`).

---

## 7. Texts

- **Two resx files**, English as the neutral culture:
  - `src/Jega.Revit/Resources/Strings.resx`, generated as `Jega.Revit.Resources.Strings`
  - `src/Jega.Core/Resources/Strings.resx`, generated as `Jega.Core.Resources.Strings`
  - each with a `Strings.da.resx` beside it, all the same keys in Danish, built into `da\Jega.resources.dll` and
    `da\Jega.Core.resources.dll` beside the add-in. Its words follow `docs/GLOSSARY.da.md`.
- **Generated at build:** the classes are written into `obj/` (`StronglyTypedFileName` in each csproj). Don't check in
  a generated Designer file.
- **The generated class's namespace must equal the resource's manifest name.** If it doesn't, every lookup returns
  nothing, and only at run time, inside Revit.
- **The language is the project's**, chosen in Settings (`ProjectOptions.Language`, a culture from
  `Config.Languages`: Dansk da-DK, the default, or English en-GB). It decides the texts, the numbers and what is written
  on the drawing. It is kept in the project, not on the PC, so the labels in a shared model don't change language with
  whoever edits a line.
  - `ProjectLanguage.Apply(doc)` sets `Core.Language` and both `Strings.Culture`. It runs first in every command,
    when a view is activated (`App`, `ViewActivated`, never failing out into Revit), and in the updater for its own
    document (and back after). So after an Undo or a Synchronize the next command speaks the project's again. A
    family has no language: the one spoken before stays.
  - Settings speaks the chosen language with `ProjectLanguage.Try` before saving, so its receipt is in it, and keeps it
    only once the transaction is committed (`Keep`); otherwise the language spoken before again, not the stored one,
    so it works in a family too.
  - A stored language means `Core.Language.Of` of it: the one Config offers, ignoring case, else the default.
    Compare languages with `Core.Language.Same` (case ignored). Only `ProjectOptions.Problems` asks whether a
    language is offered at all.
  - A change of language in Settings offers to draw the site plan again in it (`SiteplanRedraw`, with an anchor change
    one question), as an imported DXF keeps the language it was drawn in.
  - When the language changes, `App.Relabel` says every panel title, button text, tooltip and long description again.
    Only the tab's name, "Jega", stays.
- **Translations:** a translation is `Strings.<culture>.resx` (e.g. `Strings.da.resx`) beside each file, with the same
  keys. An entry missing from it falls back to English. Another language is a line in `Config.Languages` and a resx
  beside each `Strings.resx`. Settings' fields read a number back with a comma or a point (`Fields`, `Typed`): a
  culture with another minus (U+2212, e.g. sv-SE) or a space as thousands separator needs that reading taught first.
- **Keys** are grouped by command:
  - Revit: `Ribbon_*`, `Receipt_*`, `Address_*`, `LoadTerrain_*`, `Refresh_*`, `Generate_*`, `LotEdge_*`,
    `TerrainLine_*`, `Context_*`, `Export_*`, `Settings_*`, `Location_*`, `Levels_*` (the Elevations tab, by its old
    name), `Plan_*`, `Data_*`, `Model_*`, `Placement_*`, `Cross_*`, `Dvr90_*`, `Keys_*`, `About_*`, `Work_*`, `Undo_*`
    (the Undo names), `Check_*` and more
  - Core: `Fetch_*`, `Grid_*`, `Edge_*`, `Line_*`, `Context_*`, `Surroundings_*`, `Options_*`, `Machine_*`, `Stored_*` (a stored part that can't be read or kept), `Site_*`
    (the sheet), and `Drawing_*`, the site plan DXF's texts
  - New keys go beside their kin, not at the end of the file.
- **The drawing's texts** (`Drawing_*`) are looked up in the language the DXF is written in, which `SiteplanDxf.Write`
  takes as a parameter (`Look.Language`); Jega passes the project's. So tests, and a drawing in another
  language, need nothing global. `Strings.da.resx` in Core holds them in Danish; the build puts it in
  `da\Jega.Core.resources.dll` beside the add-in.
- **Rules:**
  - One whole sentence per entry, never glued from pieces. `{0}`, `{1}` … are filled by `Texts.Fill` (Core and Revit); a
    translation may move them.
  - Core's `Options_*` start with the Settings field's label as Jega.Revit names it: rename a label, rename both.
  - Vocabulary: **elevation** is a height (a kote); **level** is only ever a Revit Level.
- **Not in resx, on purpose:**
  - the DXF's layer names (`SKELMAAL`, `KOTER` …), which are CAD names, the same in every language
  - element and type names, which are `Config`'s
  - schema names
  - the messages of argument checks (`ArgumentException`, `ArgumentOutOfRangeException`), which are for developers and
    never reach the user
  - the log's lines, which are English for whoever reads a report (§8.4)
- **Receipts** (`ReceiptText`, `Ui.Receipt`): every command ends with the same shape, except quiet successes:
  - `Result`: one line, the first problem if there is one
  - `Lines`: what happened
  - `Steps`: what must be done, numbered only when there are two or more
  - `Next`: what can be done after, the floor line last (`ReceiptOrder.Shown` in Core puts the three in this order)
  - `Details`, under "Show details"
  - `Footer`: the data credit
  - `Warning`: the icon

---

## 8. Transactions, Undo, the updater and the log

### 8.1 One Undo per action

- **Groups:** Load from Address, Refresh, Settings and Generate Terrain's rebuild (`ToposolidMaker.Rebuild`) use a
  `TransactionGroup` with several transactions inside,
  `Assimilate`d into one Undo entry. Returning before `Assimilate` disposes the group, which rolls everything back.
  Settings runs Refresh inside its own group (groups nest), so the settings and what they change are one entry.
- **Load from Address's import** has its own transaction inside the group, so a failed import leaves the site and the
  terrain loaded.
- **Generate Terrain** makes the Toposolid in a `TransactionGroup` of three transactions (`Draw`, `Add`, `Finish`),
  one Undo; `AddPoints` has its own, so Revit refusing it rolls back only the points added. Keeping or moving the
  Toposolid uses a small one of its own.
- **Settings** commits its own transaction and then runs Refresh, both in its group: one Undo entry. "Clear selected"
  on its Jega tab commits a transaction of its own at once.
- **`Commit()` is checked** everywhere (`Transactions.InTransaction` says false when Revit stopped it). One that didn't
  commit gives a "Revit stopped …" receipt (`Receipts.RevitStopped`).
- **Outside any transaction:** all fetching, all windows, all work off Revit's thread (`WorkWindow`: the points, the
  masses' triangles; the masses' are computed before Refresh's group), saving `settings.json`, and
  `CrossSymbol.Prepare` (a family document can't be created inside a project transaction; `CrossSymbol.Load` runs
  inside it).
- **An unforeseen failure** (`JegaCommand`) leaves `Run` through its `using`s, so a transaction or group not yet
  committed is disposed and rolled back before the message shows; one committed before it stays. The message doesn't
  promise that nothing changed.

### 8.2 Revit's failures

Generate Terrain installs a `WarningCollector` (`IFailuresPreprocessor`). It deletes Revit's warnings (overlaps, lines
slightly off axis) and lists each kind once in the receipt. Errors are left to Revit, but in the `AddPoints`
transaction (`RollBackOnErrors`), where one rolls back only the points added and is said in the receipt.

### 8.3 The updater

```mermaid
graph TD
  E["the user adds, changes or deletes any OST_Lines element"] --> R["Revit calls TerrainLineUpdater.Execute inside that transaction"]
  R --> F{"a family?"}
  F -->|yes| Z["done"]
  F -->|no| S{"a real (non-seed) curve added?"}
  S -->|yes| D["delete the seeds (not one someone else holds)"]
  S -->|no| V
  D --> V{"views of the terrain lines changed: of a Jega style now, or a label's line gone or restyled"}
  V -->|none| Z
  V -->|some| W["TerrainLines.Update, those views"]
  W --> H{"shared model: labels in a view borrowed by someone, or changed in central?"}
  H -->|yes| N["that view left as it is, and said"]
  H -->|no| L["its labels deleted, then for its Jega-styled lines: chains, LineLevels.Compute, text notes, crosses"]
```

- **Registration:** `TerrainLineUpdater`, id `92a64d07-eeba-4e3a-be9d-88cd2635cca9`, is registered in `App.OnStartup`
  as **optional**, so a model opened without Jega gives no warning. Its priority is `Annotations`.
- **Triggers:** addition, any change and deletion of elements in `OST_Lines`, in every document. Labels and crosses
  aren't lines, so the updater doesn't trigger itself.
- **Only what changed:** `TerrainLines.Update(doc, views)` deletes and makes again the labels of the views it is given;
  none means all (Refresh, Settings, Load from Address, Load Terrain CSV File: setting up, one person at a time).
  Terrain Line gives its own plan. The updater gives the views of the terrain lines drawn or changed: a line of a Jega
  style now. A line deleted, or one of another style changed (perhaps it was a terrain line), can't be asked its view
  or its style before: then the labels are asked instead, as each knows the lines of the pieces it is at, by UniqueId
  (`JegaLabelLines`, `ProjectStore.LinesOf`, §5.1), and a view with a label whose line is gone or no longer a terrain
  line is made again. After a deletion every view's labels are asked (a deleted line could be anywhere); after another
  line's change only those in its view. That works for lines anyone drew, whenever, and right after opening a model;
  nothing is kept in memory. Labels from before `JegaLabelLines` don't know their lines: a Refresh makes them again.
  An ordinary line drawn costs nothing; one edited costs a filtered lookup of its view's labels
  (`ExtensibleStorageFilter`).
- **Chains keep their lines:** `TerrainLines.Chains` joins a view's lines of one style end to end (1 mm, Core's
  `LineChains.Join`), turning pieces round as needed; each `Piece` carries its curve and its line's UniqueId, so a label
  is marked with exactly the lines it is at (`LineLabels.PiecesAt`, `PieceAt`): a vertex both its pieces, a fall its
  piece, HIGH/LOW the piece it lies on, a chain off the terrain all.
- **Revit's answer is local:** `GetCheckoutStatus` and `GetModelUpdatesStatus` tell what this copy knows since its last
  Reload Latest, so a label borrowed a moment ago elsewhere can still refuse an edit; rare, and Revit says so. `Held`
  answers "free" in a model it can't ask (detached keeping its worksets). The labels' text type and the seeds are left
  alone too when someone else holds them.
- **Shared models:** before deleting a view's labels, `Held` asks `WorksharingUtils`: borrowed by someone else
  (`CheckoutStatus.OwnedByOtherUser`) or changed in central (`ModelUpdatesStatus.UpdatedInCentral`,
  `DeletedInCentral`)? Then that view is left as it is, and `TerrainLine_Borrowed` or `TerrainLine_NotCurrent` is said
  by the next Terrain Line or Refresh, with the way out: Reload Latest, then Terrain Line in that plan (which makes
  only that plan again). The user's own edit never fails over a label. Jega's commands (Refresh, Settings,
  Generate Terrain …) write the shared DataStorage, the Toposolid and the lot region: two people running them at once
  get Revit's own "owned by" message. Set the site up one person at a time; Terrain Line is free for everyone.
- **The terrain** is read by its stamp (`StoredTerrain`: the document, its DataStorage, `ImportedUtc`, read with
  `ProjectStore.ReadWithStorage` without unpacking it), so an edit unpacks the terrain's bytes only after a new terrain
  was loaded.
- **No UI:** it can't show a dialog or load a family. A problem is kept per model (`PerDocument`) and shown by the next
  Terrain Line, or cleared by a Refresh, which makes every view again; the exception goes to `%APPDATA%\Jega\jega.log`
  (it is an outermost net, `Log.Escaped`). Crosses only appear once a button has loaded the family. It skips families.
- **Cost:** see §11.

### 8.4 Failures and the log

- **One log:** `Core.Log`, one logfmt line per event, to `%APPDATA%\Jega\jega.log` through `JegaLog.Append` (Revit sets
  `Log.To` at startup; tests catch it with `Log.Capture`). Each file starts with a `session` line (Jega's version,
  Revit's). The key, the token and the address field's text are `***` (`apikey`, `token`, `key`, `tekst`); the
  chosen address and the lot's ids and coordinates stay in the calls' addresses, so a log is looked through before it
  goes into a public issue. Numbers are invariant, also in a message
  written `$"…{x}…"` (`LogText`). Lines are English, for whoever reads a report.
- **Every run is one op:** `JegaCommand` opens `Log.Op` with the command's name, so every line of the run, its tasks'
  too, carries `op=<id>/<name>`. The slow parts are steps (`Log.Step`/`StepAsync`: `msg=step step=… ms=…` and their
  sizes): `fetch` (`SiteHub.Get`: `parts`, `missing`), `read` (`ModelSite.Read`), `compute` (`LotTerrain.Compute`,
  `BuildingMesh.All`), `draw` (the Toposolid, the context masses). Each service call is one `http` line
  (`LogHandler`). A `Log.Step` never takes an `async` lambda (it would time only to the first `await`;
  `LogTests.No_async_lambda_is_given_to_Log_Step`).
- **The one that swallows logs.** A `catch` that doesn't throw on says in the log what it caught (`Log`, `JegaLog`, or a
  helper that logs for its callers: `SiteHub.Left`, `AddressFallback.Leave`, `SiteFactsFetch.JegaFault`,
  `SiteFetcher.FaultAside`), or says why not where it is (`// Not logged: …`). `LogTests.Every_catch_that_swallows_logs`
  reads every `catch` in `src` and fails on one that does neither; only the log itself is excused, in the test.
- **Revit's side logs through `JegaLog.Caught`:** Revit refusing what was asked as one line with where, type and
  Revit's message: its `InvalidOperationException` (but a deleted element, a change outside a transaction or an
  updater's forbidden call, which only Jega's own code causes), its `IOException` and its cancel. Everything else, Revit's
  other exceptions (its `ArgumentException` too) and Jega's own failures, goes with the stack, through `Core.Log.Caught`.
  The outermost nets (`JegaCommand`, `App`'s startup, view activated, document closed and shutdown, the updater, the
  Refresh after Work Direction, the site facts' guard in `AddressWindow`) use `Core.Log.Escaped`, the stack always;
  `LogTests.Revit_logs_a_failure_through_JegaLog_Caught_and_at_its_outermost_nets_Log_Escaped` holds both and counts
  the nets. A catch in Revit that is quiet on cancel is quiet only for its own `OperationCanceledException`
  (`LogTests.A_catch_in_Revit_is_quiet_only_for_its_own_cancel`).
- **A part the site can do without** is swallowed in one place, the hub (`Optional` → `Log.PartMissing`, its reason in
  `SiteContext.Missing` for the receipt). A stored part that can't be read is logged once by `ModelSite` when its caller
  goes on without it (`swallows: true`), else where the caller catches it; the stored terrain once per stamp
  (`StoredTerrain`); what would be said at every call, once (`Log.Once`).
- **What the user sees** is the receipt in the user's language; the log has the exception, the type and the stack. A
  failure Jega knows (`FetchException`, `TerrainGridException`, `StoredDataException` …) is one line; one nobody foresaw
  has its stack on the line.

---

## 9. Build, test, deploy

```
dotnet build Jega.sln                          # needs the .NET 8 SDK and Revit 2025's API on .NET 8 (below)
dotnet test  Jega.sln                          # Core's tests (the live ones skipped without a key), some seconds
dotnet build Jega.sln -p:DeployToRevit=true    # lays out %APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle
```

- **Revit 2025's API on .NET 8.** The net8 build is for every Revit 2025 and 2026, so it is built against an API
  that runs on .NET 8: Revit 2025 before update .5. From .5, Revit 2025 and 2026 run .NET 10 (a net8 add-in still
  loads there), and a net8 build against their `RevitAPI.dll` stops with CS1705. Point `RevitDir` (`-p:RevitDir`, or
  the environment for Pack) at a folder with an earlier 2025's `RevitAPI.dll` and `RevitAPIUI.dll`, kept outside the
  repository (they are Autodesk's). Releases are built against 25.4.60.9, signed by Autodesk; sha256
  B164DBDFB69087A700BA24C81175097DFA3C5A49F88BB19E8D82CF5C744F5173 (RevitAPI) and
  DF69E795B62FEAFE779CA9F10E71643D4C5DBC81F9EE67CA5BF1C330EFC94437 (RevitAPIUI). No NuGet package is referenced.
- **Two targets.** `Jega.Revit` builds for `net8.0-windows` against Revit 2025's API (above) and, only where both
  are found, also for `net10.0-windows` against Revit 2027's (Revit 2027 runs .NET 10):
  - the .NET 10 SDK or later (`NETCoreSdkVersion` ≥ 10.0; `winget install Microsoft.DotNet.SDK.10`)
  - `RevitAPI.dll` in `RevitDir2027` (default `C:\Program Files\Autodesk\Revit 2027`)
  - Without them the build is the plain net8 one, without a warning. `-p:Jega2027=false` leaves 2027 out anyway.
  - `Jega.Core` stays `net8.0`; the .NET 10 build uses it as it is.
- **The bundle** (`Jega.bundle`, the same from the deploy target and from Pack):
  - `PackageContents.xml`: one component per Revit, `SeriesMin` = `SeriesMax` = `R2025`, `R2026` and, with the 2027
    build, `R2027`
  - `Contents\`: the net8 DLLs, shared by `Contents\2025\Jega.addin` and `Contents\2026\Jega.addin` (`..\Jega.dll`)
  - `Contents\2027\`: the net10 DLLs beside their own `Jega.addin` (`Jega.dll`), so the two builds never overwrite
    each other
  - Revit 2027 reads all users' bundles from `%ProgramFiles%\Autodesk\ApplicationPlugins` (Windows' folder, wherever
    Revit itself is installed), not `%ProgramData%`, so
    "All users" gets two bundles, which `Pack.ps1` stages in `dist\stage\All users\`: `Jega.bundle` (R2025, R2026) in
    `%ProgramData%` and `Jega 2027.bundle` (R2027 only, its own ProductCode and UpgradeCode, as Autodesk's loader keeps one package per
    UpgradeCode) in Program Files. Each names only its own
    versions, so a Revit that reads both places still loads Jega once. "Only this user" has one bundle for all three.
- **The deploy target** (`DeployAddin` in `Jega.Revit.csproj`, run by each target's build):
  - copies the build and writes `Jega.addin` (AddInId `3f6d2a1e-8c47-4b95-9a0e-5d1c7e2b4f63`, `Jega.Revit.App`,
    VendorId `JEGA`, which must never change: it names Jega's schemas in saved projects, §5.1)
  - stops with a clear message if Revit has the DLL open
- **Build metadata:** every build carries `BuildTime`, and Debug builds also carry `SourceDir`. About shows them.
- **The version** is set once, in `Directory.Build.props` at the root (`1.0.0`), for every project: the
  assemblies' version and `Build.Version`, which goes into the stored JSON (§5.1). Raise it there for each release.
- **Release packaging:** `tools/Pack.ps1` builds Release, stages `Jega.bundle` (with `DATA.md`, `NOTICE` and `LICENSE`)
  and runs Inno Setup on `tools/Jega.iss`, giving `dist/Jega-setup.exe`: one name for every version, so
  `releases/latest/download/Jega-setup.exe` always works. The installer asks "Only this user" (`%APPDATA%`, no
  administrator, preselected) or "All users of this computer" (`%ProgramData%` and, for Revit 2027, Program Files; UAC;
  `/ALLUSERS /VERYSILENT /SUPPRESSMSGBOXES` for IT), and refuses or offers to remove a copy in the other folder, since
  two copies load the same AddInId twice. Pack checks the 2027 part
  (whole, `net10.0`) when `PackageContents.xml` names `R2027`; `-Require2027` stops without it. Pack also zips the
  bundle (`dist/Jega-<version>-bundle.zip`; `-NoInstaller` stops there) and refuses a bundle with PDBs, stray renamed
  files or the builder's folder in it; Release builds map the source to `/_/` (`PathMap` in `Directory.Build.props`).
- **The tests cover Core:**
  - `TerrainGrid` (parsing and every rejection), the stored bytes (`StoredBytesTests`)
  - `EdgeSampler`, `EdgeLevels`, `LineLevels`, `LineChains`, `LineLabels`
  - `LotTerrain` (holes, non-convex lots, the level choices), `ToposolidDecision`, `ToposolidCheck`
  - `AddressSearch` (ranking, retries), `CadastreSearch`
  - `SiteFetcher` (GML, GeoTIFF, parts, the CSV, the DXF's pieces, the lot centre, clipping), and the whole `Fetch` and
    `FetchFacts` without the network through a fake handler (`SiteFetchOfflineTests`, `FakeServices`); Datafordeleren's
    exact GraphQL queries (`DatafordelerQueryTests`); the transport's retries and timeouts (`ServiceHttpTests`)
  - the site plan with every layer on a synthetic lot, compared line by line with golden DXF files
    (`SiteplanAllLayersGoldenTests`; `JEGA_UPDATE_GOLDEN=1` saves them again); a move of code must leave them unchanged
  - the kept surroundings (`SurroundingsJson`: golden JSON with every layer, a file from 0.9, round trip with its
    fetched date; a redraw equals a fresh drawing of the same date; the credit's date in both languages)
  - the language a stored value means (`Language.Of`), the drawing in Danish and English, numbers on Danish
    (`DanishNumbersTests`, a collection without parallelism, as it sets the language)
  - `Context` and the context JSON, `BuildingMesh`
  - the decisions the commands make: `RefreshPlan`, `SettingsPlan`, `SettingsChange`, `AnchorMove`, `AddressMove`,
    `AddressLoad`, `ContextToggle`, `LevelsChoice`, `SiteFrame`, `SiteMove`, `AnchoredPlace`, `RealCoordinates`,
    `LotEdge`
  - `ProjectOptions`, `MachineOptions`, `Config` and `Tolerances`
  - the test case Skagens Museum, Brøndumsvej 4, 9990 Skagen: its real 0.4 m terrain as a whole grid and its levels
    along the house (`SkagensMuseumTests`); its recorded facts, matr. 225 of 5,858 m² (`SiteFetchOfflineTests`,
    `PropertyTests`); the live fetch with its context from `FetchContext` (`LiveTests`, below)
  - **rules of the whole, read in the source** (Revit can't run in the tests): every catch logs or says why
    (`LogTests`), every question is built by `Ui.Ask` (`QuestionTests`), no `Document` held in a static field
    (`HeldDocumentTests`), the model's state read only where it may be (`ReadStateTests`), georeferencing never read
    back from its text (`GeoreferencingTests`), and the docs name only code that is there (`DocsTests`: the files,
    types and members in the code spans and C# blocks of the docs that ship, `docs/` and the READMEs, `CONTRIBUTING.md`
    and the CHANGELOG's coming version, as the top of this file says)
- **`LiveTests`** fetches the test case from the real services, but only with `JEGA_DATAFORDELER_KEY` set (output in
  `JEGA_LIVE_OUT` or `%TEMP%`). Without the key they show as skipped (`LiveFact`).
- **Not covered:** what only runs in Revit (the Revit calls of `Placement`, keep / move, the updater, the windows),
  tested by hand in Revit. The decisions they make are Core's and are
  tested there (`LineChains`, `ToposolidDecision`, `RefreshPlan` …); `Geometry.OffsetRing` through `Setback`
  (`LabelTests`).
- **`tools/SiteSurvey`** (in `Jega.sln`, built with it, never run by `dotnet test`): Site Facts and Load from Address
  against the real services, on a list of addresses kept outside the repository, as Revit runs them; nothing asserted,
  a survey with reports. `dotnet run --project tools/SiteSurvey -- <sheets|load|cadastre|pick>`, with the key in
  `JEGA_DATAFORDELER_KEY` and the list in `JEGA_SURVEY_ADDRESSES` (the runs and their variables: `tools/SiteSurvey/README.md`).
  It is the check after a change to a source, a field or the sheet: which parts fail, with which reason, how often.
- **The other tools:** `tools/LiveBatch.ps1` runs the live tests on a batch of addresses; `tools/RenderDxf.ps1` renders a
  DXF to an image for a look; `tools/ClearKey.ps1` (§2).

---

## 10. Invariants

Break one of these and something drifts without a word.

1. **Core's frame is mm from the site's 0,0 (the project's origin), true north up.** The CSV, the stored lot, the
   context and the DXF all use it. Anything that reads an import's place goes through `SiteplanMark.AddressPoint`.
2. **The frame, not the import, is the truth between Refreshes.** Only `Laying` writes the frame: Load from Address
   and Refresh (`Lay`, `FollowAnchor`), Settings' move (`MoveSiteTo`) and Work Direction (`CarryWithModel`). The import
   is only a drawing: Refresh puts it back on the frame. Only a new address lands by the project's true north; after
   that the site keeps its turn, kept from its anchor (`JegaSiteAnchored`).
3. **Heights never come from geometry.** `Placement.ToCsv` drops Z; elevations always come from the terrain grid.
4. **mm ↔ feet only in `Units`.** Don't call `UnitUtils` elsewhere. Core gets mm, never feet (the stored frame, anchor
   offset and coordinates before aside, §6), and its tolerances come from `Tolerances`, never a number written into a
   comparison.
5. **One terrain format, one reader.** The CSV (mm, the site's 0,0, DVR90, regular, no holes) is what's exported and
   loaded, and only `TerrainGrid.Parse` reads it; the stored bytes are the same grid (`StoredBytes`), and
   `TerrainGrid.Line` is the CSV's one writer.
6. **A schema's GUID keeps its layout forever.** New fields go into the `ProjectOptions` JSON (missing fields take
   their defaults) or into a new schema with a new GUID. That is why the coordinates before, the anchor offset and where
   the site is kept from its anchor each have their own. The `ProjectOptions` JSON's names are a contract too: a renamed
   property keeps its stored name with `[JsonPropertyName]`, and `ProjectOptionsTests.TheStoredNamesStay` fails until
   it does.
7. **Jega only deletes what it marked**, and finds its elements by role, not by name. Copy and paste carries the mark.
   On what Jega makes again and deletes (the site plan import, the Toposolid and its level, the lot boundary, the
   context masses) the mark also names its element (`JegaOwner`), so a copy is the user's: never found, moved or
   deleted. A copied terrain line stays a terrain line (its seed has no owner); a copied label is Jega's.
8. **The Toposolid is made on a level at its lowest point, and the level is moved afterwards** (`LevelTo`). Made on a
   level above its lowest point, Revit refuses it as too thin. `Level.Elevation` depends on the elevation base: use
   `ProjectElevation`.
9. **The fingerprint leaves out the DVR90 of Revit's 0 on purpose**, so a ±0.00 change moves the Toposolid instead of
   rebuilding it. A rebuild deletes what hangs on it (tags, spot elevations).
10. **±0.00 is only set by the user**, in Settings. No other command changes the Survey Point's elevation or
    `FloorDvr90Mm`, but for one corner: with options it can't read, Load from Address writes the default options over
    them (after asking, `AddressLoad.OptionsToWrite`), and a floor kept in them goes with them.
11. **Revit's angle signs aren't trusted.** `Georeferencer.Apply` tries the angle there was and both signs of the
    site's own as `ProjectPosition.Angle`, and keeps the one where the project's north agrees and the shared coordinates
    then put the site where it lies (`Tolerances.SameTurnDeg`, `Tolerances.SamePlaceMm`); none fits, nothing changes.
    `GetTotalTransform()` of the project location, not its inverse, turns true-north directions into the model's: the
    inverse came out at twice the angle. Don't simplify either without testing in Revit.
12. **Family documents stay outside transactions:** `CrossSymbol.Prepare` before, `Load` inside, never in the updater.
13. **The import is found by its mark, then by the CAD type name** `Jega siteplan.dxf`, which must stay as it is, or old
    imports and types pile up. Exactly one marked import is followed; a copy or a mirror stops the terrain following,
    and the receipts say so.
14. **The key never goes into a model.** It stays in `MachineOptions`, protected for the Windows user; another user or
    PC can't read it, and Settings then asks for it again.
15. **The data credit** (`SiteFetcher.Credit`, and the DXF's notes) stays wherever fetched data is shown: it is a term of
    the data's licence.
16. **Numbers:** what is stored or written to a file is invariant. What is shown goes through `Texts.Numbers`, which
    reads `Core.Language.Current`, in Core and Revit alike; a field that shows a number must read it back with a comma
    or a point (`Number` in Settings).
17. **Every terrain line label is marked with its lines** (`ProjectStore.MarkLines`, the contract in §5.1), and every
    line of a chain is on some label in its view. Code that makes labels must keep that, or the updater misses a
    deleted line.
18. **The updater and `TerrainLines.Update` never delete or change what someone else holds** (`TerrainLines.Held`):
    in a shared model that would refuse the user's whole edit. Anything new that writes from inside the updater asks
    `Held` first.
19. **The language is the project's, applied first by every command.** Text written into the model (labels, Comments,
    the DXF) is in it. `JegaCommand` applies it before `Run`, so a new command derives from it rather than from
    `IExternalCommand`; that also keeps an unforeseen failure out of Revit's own dialog.
20. **The terrain line styles are found by name**, "Jega Line" and "Jega Line (elevations only)": a terrain line is
    any line of one of them (`LineStyles.TerrainLineStyles`). The names are a contract with every model, like a
    schema's GUID: never change them in `Config`, nor let an office's config do it. Their colour, weight and dash may
    change.
21. **Changing `ProjectPosition.Angle` moves no geometry**; it only decides which point keeps its shared coordinates.
    Jega changes it in two places only. `Georeferencer.Apply` sets it at the site's 0,0, so that point gets the project
    origin's E/N and keeps them; set about another point, the site would drift at every turn after the first. Settings,
    putting back the project's own coordinates (`JegaCoordinatesBefore`), sets the kept angle at Revit's 0, where it was
    read. The floor's DVR90 in Settings and `Georeferencer.MoveOrigin` write a `ProjectPosition` with the angle as it was.
22. **True north is the shared coordinates', never the import's.** The site turns to it (Load from Address lands a new
    address by it; Refresh lays the site by its anchor's true north); nothing in Jega turns true north to the site or
    to an import. A surveyor's coordinates (`RealCoordinates.Local` says no) are never changed unless the user chooses
    to set Jega's over them, and then they are kept in `JegaCoordinatesBefore` to be put back.
23. **A damaged part never stops the user.** A stored part that can't be read is logged once and said (`ModelSite`,
    `StoredTerrain`, the receipt), and the command goes on without it; Load from Address writes a fresh one over it,
    after a `warn` in the log for each part it can't read (`StoredParts.Measure`). A part a fetch can do without is left out with its reason, never a failed load.
24. **The decisions are Core's.** A command's "should we …?" is a call to a tested Core function that returns a value
    (`RefreshPlan`, `SettingsPlan`, `ToposolidDecision` …); Revit asks the user, writes and says it. A new rule goes
    into Core with its test, not into a command.
25. **The one that swallows logs, or says why not** (`// Not logged: …`, §8.4). `LogTests` reads every `catch`.

---

## 11. Pitfalls and known limits

- **A view's labels are made again as a whole** when one of its terrain lines changes (§8.3): labels the user has moved
  by hand in that view go back. The shared-model checks are tested with two users.
- **A view someone else holds** is asked again at every edit there and left as it is: its labels show the old
  elevations until that person has synchronized and Terrain Line is run in it. Said, never silent.
- **Terrain lines drawn with Revit's own Detail Line after a new work direction** reach only the updater, which can't
  Refresh: their labels are placed by the frame before until the next Jega button or Refresh. Rotate Project North
  ends a running Detail Line tool, so the usual way back in, Terrain Line, Refreshes first.
- **A copied label** (Copy/Paste, a duplicated view with detailing) keeps the lines of the one it was copied from; it is
  made again with its view at the next change there, or by Refresh.
- **Jega's setup commands in a shared model** (Load from Address, Refresh, Settings, Generate Terrain, Draw Lot Boundary)
  write shared elements; two people at once get Revit's "owned by" message.
- **Cancel in a long Refresh** (the masses' window) leaves the masses as they are while the frame and the plan move; the
  receipt says so, and the next Refresh draws them again.
- **The DXF is R12.**
  - Text outside ASCII must be `\U+XXXX`. The file is UTF-8 text with `DWGCODEPAGE ANSI_1252`.
  - Revit's import needs every standard table (VPORT, LTYPE, LAYER, STYLE, VIEW, UCS, APPID); a file with only LTYPE and
    LAYER failed.
  - Revit shows the DXF's DASHED line type solid, so after the import Jega sets a line pattern on the `AFSTAND_SKEL`
    subcategory.
  - Revit orients an import to the view by default (`OrientToView`): in a True North view it turned the new site
    plan by true north's angle before Jega's own turn. `SiteplanImport.Import` sets it off, for every import, and logs
    when Revit turns a new import all the same.
  - A ring from `ClipRing` is already closed. Closing it again gave a zero-length segment that Revit dropped.
- **The site plan is imported in one plan view** (`ImportViewOnly`, on by default: "Current view only"): the active
  one, or a plan of the level chosen in Settings (`ProjectOptions.SiteplanLevel`); it doesn't follow to other levels.
  The Terrain level is a choice there (`SettingsInputs.PlanLevels`), not for Revit's 0 (`Levels`): it moves with the
  terrain, and an import on it with it. Not "Current view only", the import's Base Level is its view's level, offset 0
  (`SiteplanImport`), so it moves with any level it stands on; one imported by an older Jega keeps what Revit gave it
  until it is drawn again. An exploded import's lines are the user's: Jega doesn't set their level.
- **The cross** needs "Metric Generic Annotation.rft", or any `*Generic Annotation*.rft`, under Revit's template folders.
  Without one there are no crosses, and the receipt says so.
- **Adressevælger** runs on its documented example token by default (`SiteFetcher.DefaultAddressToken`). If the
  service starts to require real tokens, or answers with a server error, address search falls back to DAR for the rest
  of the lookup (`AddressFallback`); its refusal (HTTP 401/403 from `adressevaelger.dk`) says so (`Fetch_TokenRefused`)
  and points to the token in Settings, not to the key.
- **A single no-data cell** in the height model over the lot fails the whole load (`Fetch_Hole`).
- **Real-world coordinates** are recognised by a 10 km test (§6). Shared coordinates in another system close to 0,0 are
  taken as local.
- **A large lot's Toposolid** sends at most `MaxToposolidPoints` (20,000; the project can choose 1,000-100,000), and a context building's roof is coarser over
  `MaxTrianglesPerBuilding`: caps against a Revit that takes minutes. With the budget hit the Toposolid is further off
  than 25 mm where the terrain is worst, and the receipt says how far. Revit is expected to keep every point Jega sends
  (the first 9,000 by `Toposolid.Create`, the rest by `AddPoints`; seen with 41,978), so the cap is meant for time
  alone. Tin takes up to about 11 s on the largest lots, without progress of its own (Cancel works). A model from an
  older Jega is made again with the thinned points at its first Generate (also from Refresh).
- **A project from before the language** speaks Danish, the default, at its first opening: numbers get a decimal
  comma. Labels written since have it, older ones a point until a Refresh.
- **Renaming "Jega Line" in Line Styles** makes its lines ordinary lines (§10, 20): Jega no longer follows them, and
  Terrain Line makes a new "Jega Line". The guide says so: change its colour or weight, not its name.
