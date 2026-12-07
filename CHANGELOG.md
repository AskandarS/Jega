# Changelog

All notable changes to Jega are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the versions follow
[Semantic Versioning](https://semver.org/).

## [Unreleased]

## [1.0.0] - 2026-12-07

**Plandata:** what the public registers say about the lot, in a window beside Revit. For Revit 2025, 2026 and 2027,
and for Danish addresses, now as an ordinary GitHub release. What Plandata shows is indicative, like the rest of
Jega's data ([DATA.md](DATA.md)). Under the hood, everything Jega computes and decides is now in Jega.Core, a library
without Revit, tested without a key or a network (README, *For developers*).

### Added

- **Plandata** (a new button on the Site panel): what Plandata.dk, BBR and Matriklen say about the lot you loaded, in
  a window beside Revit that stays open while you work. Its **Summary** has these lines, in a fixed order:
  municipality, zone, local plan, municipal plan framework, maximum building (plot ratio, height, storeys), the
  building right, the lot, the buildings, drainage and water, ownership and building cases. Under it the notes under **NB** (in
  Danish **OBS**) and *Info*, the most important first, each with its source (a local plan proposal, a rural or
  summer house zone, a preservation clause, flooding, a valuable cultural environment, private drainage, a provisional
  parcel, BBR's notes …), and the links (the plans' PDFs, the municipality's archive of existing drawings, the Land
  Registry, the map). The details are folded: plans with their subareas, lot and property, buildings, open building
  cases, roofs and terrain, existing drawings. **Copy** takes the summary, the notes and the links as text, with the
  sources and the date. **Fetch Again** (with your key) shows the facts fresh, in the window only. Plandata says what
  the data have, not what the law says; where Plandata.dk has nothing it says "not given in Plandata.dk", and the plan's PDF is
  what counts. Its credit, in the window and in Copy, names Plandata.dk (Plan- og Landdistriktsstyrelsen and the
  municipalities), the Building and Housing Register (BBR) and Matriklen (Geodatastyrelsen). Jega is not affiliated
  with Plandata.dk or the agencies.
- **Building right, indicative (algorithmic lookup)** in Plandata: the plan's maximum plot ratio against the floor
  area BBR says is built (with the used attic, and a basement as BR18 counts it), as floor area left, on a line of the
  Summary and with its figures under the buildings; also in Copy. Where it can't be reckoned (no plot ratio in
  Plandata, a ratio for the plan's area as a whole, BBR or the lot missing, a lot all road, rural zone with no local
  plan, where the framework gives no building right, a protection on the whole lot …), the line says why. Where the
  lot's subarea has a plot ratio, it comes before the local plan's own, the same in Summary, Plans and the building
  right. A local plan
  with no plot ratio in Plandata points to its PDF. With no local plan in urban zone or summer cottage area the framework's figure is used, and the line says it is
  no building right; the municipality can ban building above it. The lot area is the parcels BBR has as one plot
  (BR18 § 454), the address's own alone where the plan reckons per parcel, and without a public road (7000) among
  them; under the buildings it says which. It is an algorithmic lookup in BBR, Matriklen and Plandata.dk and
  indicative only, not an assessment of the building right: the municipality decides, and easements, rural zone
  permits and the plan's PDF still count.
- **Load from Address fetches the lot's facts too** (Plandata.dk, BBR, Matriklen) and keeps them in the model, so
  Plandata opens without a key or a call, also for a colleague in a shared model. Each source is fetched on its own:
  one that fails never stops the load, and Plandata says which is missing. Cancel, once the lot and the terrain are
  fetched, skips only the facts. Facts that couldn't be fetched at all leave the ones from the last load of the same
  address, and the message says so.
- **A lot without an address:** the address field also finds a lot by its cadastral number and ejerlav, e.g. "225
  Skagen Bygrunde" or "matr. 12a, …", and suggests it as "matr. 225, Skagen Bygrunde". Loaded like an address; its
  Plandata is looked up in the middle of the lot. Text that only looks like a cadastral number still finds the address
  (a street named after a date, such as "6. Julivej").
- **Building numbers from BBR** on the site plan: when at least two buildings on the lot have one, a small key of the
  lot and its buildings with BBR's numbers, the same as in Plandata and BBR (layer `BYGNINGSNR`, off under Layers).
  The numbers come from GeoDanmark's link to BBR, never guessed from where a building lies; a building without the
  link has no number, and the note says so. If BBR can't be fetched, the plan comes without them and the message says
  so.
- **Context Buildings with their roofs:** each neighbouring building's roof is read from Danmarks Højdemodel's surface
  (the DSM) inside its outline, so the masses get pitched roofs, ridges and steps instead of flat tops. The masses
  are made as a mesh of triangles.
- **The Jega tab in Settings:** *On this PC* (the key and Test, the token, the version, **Open the log**, **Open the
  folder**, **Report a fault**) and *Jega in the model*: what Jega keeps and has drawn in this project, and how much,
  with **Clear selected** and **Clear all** (asked first; one Undo).
- **A progress window with Cancel** for the slow parts, off Revit's thread: the Toposolid's points on a large lot, and
  the neighbouring buildings' roofs, in Context Buildings and in Refresh. It shows only after a moment.
- **Revit 2026 and 2027:** tested in both. Revit 2027 runs .NET 10 and gets a build of its own, in the same
  installer.
- **The installer asks who Jega is for:** *Only this user* (`%APPDATA%`, no administrator, preselected) or *All users
  of this computer* (`%ProgramData%`, and Program Files for Revit 2027, which looks only there; administrator;
  `/ALLUSERS /VERYSILENT /SUPPRESSMSGBOXES` for IT roll-out). It
  won't install Jega both ways for the same user, since Revit would then load Jega twice; for an IT roll-out,
  remove the users' own copies first (README, *Installation*).
- **The site plan on a level of your choice** (Settings > Site plan & terrain, *Plan* under *Import the site plan*): Load from
  Address, Refresh and every redraw import it in a floor plan of that level instead of the active view (not a dependent
  view or one hiding imports while the level has another); Refresh moves one lying in another view there. A level with
  no floor plan leaves it in the view it would be in without the choice (at Load from Address the one you are in), and
  the message says so and names that view's level, as it names the chosen level when the site plan is drawn again
  there. Choosing a level draws the site plan again there, in the same place, turned for that view; back
  to *The active view* it stays where it is until the next Load from Address. A level deleted since shows as *(deleted
  level)*. *Only in that plan* still applies. Jega's Terrain level (or *Jega Terrain*) is among the levels once
  Generate Terrain has made it. Unless it is *Only in that plan*, the site plan stands on the level of the floor plan
  it is imported in (its Base Level, offset 0), so it moves with that level, the Terrain level too (*Terrain point for
  the Terrain level*). A site plan Revit won't set on a level stays where it was imported, and `jega.log` says so.

### Changed

- **The site follows its point, not the import.** Where the site lies is kept from the point it was placed by (the
  shared coordinates by default, or the Survey Point, the Project Base Point or the Internal Origin under Manual
  georeference), so moving that point or turning true north and pressing **Refresh** takes the site plan, the terrain,
  the lot boundary, the labels, the neighbouring buildings and the Toposolid along. The site plan import is only a
  drawing: moved by hand, Refresh puts it back and says so; exploded or deleted, nothing is lost. Work Direction
  carries the site with the model Revit turned. A lot boundary edited by hand is left as it is.
- **A Toposolid edited by hand moves with the site** when the site moves (it is moved, not made again).
- **Smaller terrain line labels by default:** a new project gets 2 mm text and a 3.5 mm level cross.
- **The terrain grid frame is gone:** Jega no longer draws the frame round the terrain or makes the "Jega Grid" line
  style. Frames in older models are left as ordinary lines; delete them if you like.
- **House numbers are off by default** on a new project's site plan; switch them on under Layers. A project whose
  layers were saved keeps them.
- **The installer is always called `Jega-setup.exe`**, so `releases/latest/download/Jega-setup.exe` always gives the
  newest; the version is in the file's properties and in Windows' list of programs ("Jega 1.0.0 (Revit)"). It
  installs over 0.9.0-beta.1. The release is an ordinary release, not a pre-release.
- **The site plan's scale bar** has a box of its own at the bottom of the frame, right of the plan (under the legend
  when the legend reaches down there); the building numbers' key has its own box above it, so it isn't read as the
  key's scale. The notes under the plan take the frame's width.
- **The building numbers' key zooms to the numbered buildings**, not the whole lot, at most 64 mm wide; when fewer
  than half of the numbers would fit, however many there are, only the note is written.
- **The cadastral search** reads "å" and "aa" alike, and the usual abbreviations as the full word (Gl., Sdr., Vr., Nr.,
  Ø. …), so "Gl. Skagen By" finds Gammel Skagen By.
- **Settings' OK is one Undo**, the Refresh it runs included.
- **The Toposolid is thinned to 10 mm along the edge and 25 mm inside the lot:** Generate Terrain reckons with every
  node of the height model inside the lot (every 0.4 m, the new default of *Point spacing inside the lot*) and sends
  Revit only the points it needs for every point left out to lie within 10 mm of the edge, and within 25 mm of the
  surface inside (measured against Jega's own Delaunay triangulation of the points sent), at most 20,000 points; on
  lots over about 2 ha they aren't always enough, so they go where the terrain is furthest off and the message says how
  far off it is at most. Fewer points, so Revit is faster. The 20,000 is Jega's limit on time, not Revit's, and can be changed in
  Settings > Site plan & terrain > Advanced (*Most points in the Toposolid*). Every
  Toposolid made before is made again once (asked first if spot elevations or tags hang on it). A neighbouring
  building's roof keeps at most 20,000 triangles (a coarser grid, else a flat box), as Revit takes minutes over more.
- **Larger lots keep the height model's own 0.4 m grid:** up to about 680 m across (was about 390 m), so the
  Toposolid and the terrain lines follow kerbs and steps a coarser grid smooths away. Lots up to about 3.5 km across
  can be fetched (was about 2 km).
- **Refresh says how far the site followed its point** ("The site follows Survey Point: moved 21.77 m, turned 0.0°")
  in its message, not only under *Show details*.
- An elevation just under 0 is written "0,00", never "-0,00", in the fields and on the drawing.
- `jega.log`: one line per call to a service (method, address with the key, the token and the searched text hidden,
  status, time, tries), every line of a command's run with the same id, the slow steps with their time and size, and
  every failure Jega catches and goes on from, with why. An answer Jega can't read names the service instead of a
  programmer's type name.
- The messages say "could not form" instead of "could not extrude" about a neighbouring building Revit refuses. In
  Danish, Cancel is "Annullér" everywhere. A failure in the neighbouring buildings or the terrain inside Refresh says
  that Refresh goes on with the rest, not that nothing changed.

### Fixed

- **The terrain and the neighbouring buildings stand in the model's first phase**, not the active view's: they are
  there already. Also when they replace earlier ones, so a model whose Toposolid or masses landed in a later phase is
  put right the next time Jega makes them again (Generate Terrain, Refresh, Context Buildings). The workset and a
  demolished phase are still kept.
- **Water, trees and hedges no longer go missing at random** from the site plan: an empty kind in a combined answer
  was read as a cut answer and the whole layer left out.
- **Context Buildings no longer stop with "unexpected GeoTIFF layout"** on some lots: the height model is cut into
  even parts, and one part failing stops the others at once.
- **No more notches along the Toposolid's edge:** Generate Terrain gives Revit only the edge points it needs to follow
  the terrain within 10 mm. The check measures every edge point. A Toposolid made by an earlier Jega is made again once
  (asked first if spot elevations or tags hang on it).
- **Every point stays in the Toposolid, the edge's too:** Revit 2025's `Toposolid.Create` keeps only about 10,000
  points and leaves edge points out to get there, so on a larger lot the edge sagged between the ones kept. Generate
  Terrain now gives `Create` at most 9,000 points, the edge's first, and adds the rest after it
  (Revit's slab shape editor, `AddPoints`). Should Revit refuse those, the Toposolid from `Create` is kept and the
  message says so; the next Generate Terrain or Refresh makes it again, and says why.
- **An anchor point over 10 km from the site no longer moves it** (e.g. the Survey Point at UTM 0,0 in a georeferenced
  model, chosen under Manual georeference): the site stays where it is and follows the point from there, and Settings
  and the message say how far off the point is. Load from Address lands a first site by the same rule (on the Project
  Base Point, or the Internal Origin when that is out too). The message never says "moved 0 km", nor guesses how the
  point was moved (Specify Coordinates, Acquire Coordinates or Move are all the same to it).
- **The terrain lines' labels no longer lie on top of each other or the site plan's texts:** a level or fall that would
  cover another of the terrain lines' labels, or a text of the site plan where the view shows it, moves a little way to
  the nearest clear place by its point or piece (a fall or HIGH / LOW never back across its own line, and never onto a
  cross); with none clear close by it takes the place on the fewest texts, never onto a cross, or stays where it was.
- **A level stands clear of its own cross** however long its text, and a fall whose text is longer than its piece is
  left out (the levels at the piece's ends still give it).
- **A fall on an upright piece reads upwards**, whichever way the piece was drawn.
- An untouched OK in Settings no longer draws the site plan again when layers are hidden.
- A stored part Jega can't read (the terrain, the surroundings, the neighbouring buildings, the facts) is said and
  logged once, and never stops a command that can do without it.
- A call that times out says "timeout", not "no answer", and each try gets its own time limit.
- **A parcel inside the lot that touches its boundary** (in a corner or a single point) no longer gives a Toposolid
  over the whole lot: the hole's corners on the boundary (and a corner put where the lot's own corner is on the hole's
  side) are moved about 1 mm into the hole, so Revit takes the Toposolid with the hole, and Draw Lot Boundary cuts the
  same hole in its region, saying how many holes it left out if Revit still refuses. A Toposolid made without the hole
  is made again once.
- **Cancel or a failure while a Toposolid stands** says it was left as it was, not that none was made; from Refresh or
  Settings a cancel also says to run Generate Terrain to make it again.
- **A Toposolid over the whole lot** says so in Danish or English without Revit's own English text (that goes to
  `jega.log`), and "parcel(s)" is singular or plural as it should be.
- **The check inside the Toposolid** counts a point as over 25 mm only when it is over 25.1 mm, as the points come
  back from Revit's feet a hair off.
- **Only in that plan** changed in Settings draws the site plan again at OK, as a layer does.
- **The address field falls back to Danmarks Adresseregister also when Adressevælger answers with a server error**
  (e.g. 504 at once on some addresses), instead of failing with no suggestions.
- **A Toposolid made from Refresh or Settings** says how far the points left out by the point cap lie, and that the lot
  has more parcels, as Generate Terrain does.

### Known limitations

- With several parcels to the lot (BBR counts them as one), the site plan's lot, the terrain and the Toposolid cover
  the address's own parcel only; the building right in Plandata counts them all, and Generate Terrain says so.

### Upgrading from 0.9.0-beta.1

- Run the installer; it replaces 0.9.0-beta.1. Models from 0.9.0-beta.1 open as before.
- **Run Load from Address again** on a project loaded with 0.9.0-beta.1 (the same address, keeping its place): only
  then does Plandata have the lot's facts, the site plan the building numbers, and the neighbouring buildings their
  roofs. Until then Plandata asks for it, and the neighbouring buildings stay flat (Shift+click on Context Buildings
  also fetches them with roofs). The site plan is drawn again, so a copy of it may go, as with every redraw: import it
  again where you need it.
- **The first Refresh** of an older model keeps the site where it is, from then on by its point. A site plan moved by
  hand and not refreshed before the upgrade is followed that once. The Toposolid is made again in the same place at
  that first Refresh or Generate Terrain, as every Toposolid made before is.
- **The Terrain level** at the lowest or highest point can move a few cm when the Toposolid is made again, as every
  node of the height model every 0.4 m now counts.
- **A project whose Settings were saved with 0.9.0-beta.1** keeps its *Point spacing inside the lot* (then 800 mm by
  default): set it to 400 for the Toposolid to be measured against every node of the height model.
- **Upgrade everyone working in the same model.** Jega now keeps the terrain, the surroundings, the neighbouring
  buildings and Plandata's facts in the model as compact bytes, moved over the first time it writes there. A model
  saved with 1.0 can't be read in full by 0.9.0-beta.1: it sees no terrain, surroundings, neighbouring buildings or
  facts.

## [0.9.0-beta.1] - 2026-10-27

The first public beta: an open beta for Revit 2025 and Danish addresses. How to start is in the README under
[Kom i gang](README.md#kom-i-gang) ([Quick start](README.en.md#quick-start) in English), and what Jega can't do yet
under [Kendte begrænsninger](README.md#kendte-begrænsninger) ([Known limitations](README.en.md#known-limitations)).

### Added

- **Load from Address:** type a Danish address, pick a suggestion, and the site plan and the terrain are fetched from
  Datafordeleren with your own key and loaded into the model. The neighbouring buildings usually come with them. One
  Undo. If the neighbouring lots, the buildings, the roads, the water, the trees and hedges, the manhole covers and
  gullies, the street names and house numbers or the height model's surface can't be fetched, the site plan comes
  without them and the message says which; only the lot and the terrain are needed.
- The address field falls back to Danmarks Adresseregister on Datafordeleren (with the key) when Adressevælger refuses
  its token or doesn't answer; the search is then simpler (street, number and town).
- **Georeference by default:** the project gets real coordinates (ETRS89/UTM32). Its origin sits on the Project Base
  Point (the address point, whole metres), and true north follows the coordinates. A project with shared coordinates
  of its own is asked first. A new address replaces the current one; the project's origin is kept or moved to the new
  address.
- **Manual georeference** (Settings > Georeference): leaves the project's coordinates alone (e.g. System 34, or a
  surveyor's); the site is placed at the Project Base Point (the default), the Survey Point or the Internal Origin.
- **The site plan** as a DXF import: the lot and its boundary lengths, neighbouring lots and parcel numbers,
  buildings, road and path edges, water, the setback line, spot elevations, roof heights, the origin and the address
  point, north arrow, scale bar (1:100 to 1:5000), legend and notes. Each kind of thing is on its own Danish layer.
- **Manhole covers and gullies** (GeoDanmark) on the site plan with their cover level, on their own layers BROENDE and
  RISTE; the kind of cover isn't known, and the note points to LER before excavation (LER Act § 7).
- **Street names and house numbers** (Danmarks Adresseregister, via Datafordeleren's GraphQL) on the site plan: each
  number in the building its address belongs to, each street name once along its own name line; on their own layers
  HUSNUMRE and VEJNAVNE.
- **Trees and hedges** (GeoDanmark) on the site plan: the prominent trees as symbols, tree groups and woods as
  outlines, hedges as lines; layers TRAEER and HEGN.
- Texts on the site plan keep clear of the point symbols (covers, gullies, trees) as well as of each other; a layer
  whose drawing fails is left out and the receipt names it.
- **The site plan is drawn for the view it stands in:** in Project North the map turns with the model, in True North it
  lies north up; frame, texts and legend stay straight in both, the north arrow points north. The True / Project North
  button and Refresh draw it again; Export still writes north up. Settings > Site plan & terrain can turn the whole
  plan as one instead.
- **Refresh:** puts the site plan back on its coordinates and brings the terrain frame, the terrain line labels, the
  neighbouring buildings and the Toposolid up to date; offers to draw a deleted site plan again. Jega's other buttons
  refresh first when needed.
- **Work Direction:** Revit's Rotate Project North from the ribbon, to work square to a building. **True / Project
  North** switches the active plan view.
- **Generate Terrain:** a Toposolid on the lot, shaped by the terrain, on its own "Terrain" level. Jega asks before it
  makes again a Toposolid that was changed by hand.
- **Terrain Line:** elevations along any detail line you draw; with the "Jega Line" style also falls, slopes and
  HIGH / LOW. The labels follow every edit.
- **Draw Lot Boundary:** the lot as a filled region on its boundary, with the elevations along it.
- **Context Buildings:** the neighbouring buildings as masses (Generic Models), heights from Danmarks
  Højdemodel. On and off; Shift+click fetches again.
- **Layers:** choose the site plan's layers and roof heights; it is drawn again without fetching.
- **Elevations:** absolute (DVR90), relative (the floor at ±0.00, the Project Base Point gets the floor's elevation)
  or a terrain point on one of your levels.
- **Export:** the site plan DXF and the terrain CSV to a folder; asks before overwriting. **Load Terrain CSV File**
  reads such a CSV back.
- **Large lots** (over about 160 m) are fetched in parts, with a choice of terrain grid.
- **Danish and English.** Danish is the default; the language belongs to the project. The DXF layer names are always
  Danish.
- **Copies are yours:** a copy of Jega's Toposolid, level, lot boundary, terrain frame, neighbouring buildings or site
  plan is never moved or deleted by Jega.
- **Shared models:** an element made again keeps the old one's workset and phases; Terrain Line leaves a view a
  colleague has borrowed.
- **The data credit** on the site plan, in the messages and in About names Klimadatastyrelsen's datasets (Danmarks
  Højdemodel, GeoDanmark, Danmarks Adresseregister), Geodatastyrelsen's Matriklen, Datafordeleren and Adressevælger
  ([DATA.md](DATA.md)).
- Calls are tried again on server errors, no answer and 429.
- Calls follow Windows' proxy settings and sign in to the proxy with the user's Windows login; a refusing proxy gets
  its own message. Every call carries `User-Agent: Jega/<version>`.
- Your Datafordeler key is stored encrypted for your Windows user, never in the model.
- An unforeseen failure stops the command with a message and writes the details to `%APPDATA%\Jega\jega.log`.
- A per-user installer (no administrator) that puts Jega into Revit 2025, and Revit 2026 if it is there, as an
  Autodesk bundle. Revit 2026 is untried.

[Unreleased]: https://github.com/AskandarS/Jega/compare/v1.0.0...HEAD
[1.0.0]: https://github.com/AskandarS/Jega/releases/tag/v1.0.0
[0.9.0-beta.1]: https://github.com/AskandarS/Jega/releases/tag/v0.9.0-beta.1
