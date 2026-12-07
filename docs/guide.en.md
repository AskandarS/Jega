# Jega: the guide

*[Dansk udgave](vejledning.da.md) · [Front page](../README.en.md)*

The guide to Jega 1.0.0. Installing and the short overview are on the [front page](../README.en.md).

- [The key](#the-key)
- [Install and uninstall](#install-and-uninstall)
- [Step by step](#step-by-step)
- [Plandata](#plandata)
- [The site plan](#the-site-plan)
- [The neighbouring buildings](#the-neighbouring-buildings)
- [The ribbon](#the-ribbon)
- [Settings](#settings) ([Language](#language), [Elevations](#elevations), [Georeference](#georeference),
  [The coordinates in the project](#the-coordinates-in-the-project))
- [Data and credit](#data-and-credit)
- [Privacy](#privacy)
- [Known limitations](#known-limitations)
- [Report a bug](#report-a-bug)
- [For BIM managers](#for-bim-managers)

## The key

Jega fetches with your own free API key for Datafordeleren.

1. Create a user at [datafordeler.dk](https://datafordeler.dk). The way on the site (in Danish only): **Log på
   Datafordeleren > Datafordeler Administration**, log in with e-mail or MitID (the first time: **Opret Bruger**,
   create user).
2. Make an API key for it: **IT-systemer > Opret (create) > API-Keys > Opret**. The key is shown only once, so copy it
   straight away. A new key can take up to 15 minutes before it works.
3. Jega's Settings has the link **Get a key at datafordeler.dk** on the **Jega** tab, under **On this PC**.

*The video is in Danish.*

https://github.com/user-attachments/assets/06826247-5b5b-4243-8e1c-1eeed88d9d4e

The key is your own, tied to your Datafordeler user. You are responsible for it and for keeping Datafordeleren's terms;
whether one key may be shared in an office is for the terms to say, not Jega.

Jega needs **Autodesk Revit 2025, 2026 or 2027** (full Revit) on Windows x64. The installer puts Jega into all of
them; Revit 2025 and 2026 share one build, Revit 2027 has its own.

## Install and uninstall

1. Download [`Jega-setup.exe`](https://github.com/AskandarS/Jega/releases/latest/download/Jega-setup.exe). The link
   always gives the newest version; the version is in the file's properties and under
   [Releases](https://github.com/AskandarS/Jega/releases). The file is new and few have downloaded it yet, so the
   browser may warn that it "isn't commonly downloaded". Choose to keep the file (in Edge: right-click the file >
   **Keep**).
2. Close Revit.
3. Run the file. Jega isn't signed yet, so Windows may say "Windows protected your PC". Click **More info**, then
   **Run anyway**.
4. Follow the installer. It first asks who Jega is for:
   - **Only this user** (preselected): no administrator rights, in
     `%APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle`.
   - **All users of this computer**: needs an administrator, in `%ProgramData%\Autodesk\ApplicationPlugins\Jega.bundle`
     and, for Revit 2027, in `%ProgramFiles%\Autodesk\ApplicationPlugins\Jega 2027.bundle` (Revit 2027 looks for all
     users' add-ins only there). For IT roll-out: `Jega-setup.exe /ALLUSERS /VERYSILENT /SUPPRESSMSGBOXES`.

   Revit finds Jega itself, whichever you choose. Jega may be installed only one of the two ways: the installer offers
   to remove your own copy when you choose all users, and stops with a message if Jega is already installed for all
   users. For IT roll-out: remove the users' own copies first (`%APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle`),
   as the installer sees only its own user's.
5. Start Revit. Revit shows **Security - Unsigned Add-In** ("The publisher of this add-in could not be verified"), as
   Jega isn't signed yet. Choose **Always Load**; Revit asks only the first time.
6. The **Jega** tab is now in the ribbon.

**A new version:** run the new installer. It installs over the old one without uninstalling first. With Revit open,
the installer asks you to close it and press **Retry**. Coming from 0.9.0-beta.1, run **Load from Address** again
(the same address) to get the Plandata facts, the building numbers and the neighbouring buildings' roofs; until then
**Plandata** says "The project has no site facts yet".

**Uninstall:**

1. Close Revit.
2. Open Windows' **Settings > Apps > Installed apps**, find **Jega 1.0.0 (Revit)** and choose **Uninstall**.

The uninstall removes `Jega.bundle` from the folder Jega was installed in (for all users, `Jega 2027.bundle` too).
Your key stays, so a reinstall needs no new key: it is in `%APPDATA%\Jega` with the log and the elevation cross family. To remove them too, type `%APPDATA%\Jega`
in File Explorer's address bar, press Enter and delete the folder; delete `%LOCALAPPDATA%\Jega` (the last terrain CSV
folder) as well, if it is there.

What Jega made stays in the models as ordinary Revit elements. They open without Jega and without a warning. The
terrain lines' elevations just no longer follow. To take Jega's data out of a model first, use **Settings > Jega >
Jega in the model** (see [For BIM managers](#for-bim-managers)).

## Step by step

### 0. Open a project and switch it to English

Open a project, or make a new one from your template: Jega's buttons are greyed out until one is open. Then press
**Indstillinger** (Settings) in the Jega tab, choose **English** in the list top right, and press **OK**.

Do it once in each project, before Load from Address: the language is saved in the project, and every new project
starts in Danish. (Switched later, Jega offers to draw the site plan again in English.)

### 1. The first time: your key

Press **Settings** again, now in English, and go to the **Jega** tab. Paste the key into **Datafordeler API key**
under **On this PC** and press **Test**. Three lines saying OK mean the map data, the terrain and the addresses answer.
Press **OK**. Forget it, and Load from Address asks for the key and carries on once it is saved.

### 2. Load from Address

Open a floor plan (Floor Plan or Site Plan) and press **Load from Address**. Type the address, e.g. Vejle Rådhus,
`Skolegade 1, 7100 Vejle`, pick the suggestion and press **Load** (or Enter). Jega fetches in the background;
**Cancel** stops it without putting anything in. At the last step, once the lot and the terrain are fetched, **Cancel**
skips only the lot's facts: the rest goes in.

The tick box **Georeference the project to the address (real coordinates, ETRS89/UTM32)** above **Load** is on to
start with. Turn it off for **Manual georeference** (see [Georeference](#georeference)). With a site in place already
it is locked: change it under Settings > Georeference.

**A lot without an address** (an empty building plot, say) you find in the same field by its cadastral number and
ejerlav (cadastral district), e.g. `225 Skagen Bygrunde`. The field's text doesn't mention it, but the suggestions come
as you type. Jega then uses a point on the lot instead of the address point.

The site plan and the terrain come in, and usually the neighbouring buildings too (shown with **Context Buildings**).
The lot's facts from Plandata.dk, BBR and Matriklen are fetched as well and kept in the model, so **Plandata** opens
without fetching (see [Plandata](#plandata)).

The project gets real coordinates (ETRS89/UTM32). The project's origin is placed on the Project Base Point (the
address point, whole metres), so the coordinates are round numbers. True north follows the coordinates. It all takes
one Undo.

- If the lot is over about 160 m across, Jega first asks how fine the terrain grid should be.
- If the project has coordinates already, Jega asks first (see [Georeference](#georeference)).
- If Adressevælger doesn't answer, answers with a server error or refuses its token, Jega searches Danmarks
  Adresseregister on Datafordeleren with your key instead and says so under the field, e.g. "Adressevælger couldn't be
  used (400, unknown token); searching via Datafordeleren now." That search doesn't forgive typos: type street, number
  and town.
- If the neighbouring lots, the buildings, the roads, the water, the trees and hedges, the manhole covers and gullies,
  the street names and house numbers, BBR's building numbers or the height model's surface (roof heights and
  neighbouring buildings) can't be fetched, the site plan comes without them and the message says so; only the lot and
  the terrain are needed. Load again later.

The lot is the one cadastral parcel the address point lies in; a property of several parcels gets that one only, the
others appear as neighbouring lots.

### 3. Fit the house

The site plan is placed by the real coordinates and needn't be turned. Draw the house on the lot; if it is drawn
already, move it onto the lot with Revit's Move and Rotate.

To work square to the house, press **Work Direction**. It is Revit's Rotate Project North: choose
**Align Selected Line or Plane** and click one of the house's walls, lines or faces. The whole model turns together;
the coordinates and true north stay. Once the turning is done, Jega runs **Refresh** itself (its own Undo).

The site plan is drawn for the view it stands in: in Project North the map (the lot, the buildings, the roads and the
rest) lies turned as the model does, in True North north up. The frame, the title, the notes and the legend lie
straight in both, and the north arrow points north with its N upright. When the map lies turned, a note on the drawing
says by how many degrees. Jega's **True / Project North** draws it again at once. After **Work Direction**,
**Refresh** draws it again in the same place, and the message says "The site plan was drawn again for the view's
north: its frame and texts straight, the lines turned with the model."; the elevations, the lot boundary and the
Toposolid follow as before. If you switch the view's orientation in Revit's properties, the next Jega button
straightens it (Refresh runs first). With the plan imported in every view (**Only in that plan** off), it can lie
straight in one kind of view at a time; it is drawn for the plan it is drawn again in (the chosen level's, or without
one the view you are in when it is on the plan's level). **Export** always
writes north up. To have the whole plan turn as one, paper and all, turn **The paper lies straight** off
under Settings > **Site plan & terrain**.

Work Direction only works in a plan view set to Project North; switch with **True / Project North**.

**The site plan is only a drawing.** The site follows its coordinates (or, with Manual georeference, its point), not
the import. Move or turn the site plan by hand, and **Refresh** puts it back and says so; delete or explode it and
nothing is lost, and Refresh offers to draw it again.

### 4. Refresh

**Refresh** lays the site where it belongs and brings the site plan, the terrain line elevations, the neighbouring
buildings (if shown) and the Toposolid (if made) along. A lot boundary drawn with **Draw Lot Boundary** follows too;
one you edited by hand is left as it is, and Refresh asks you to draw it again. One Undo. When the site moved with its
point, the message says how far and how much it turned ("The site follows Survey Point: moved 21.77 m, turned 0.0°").

Jega's other buttons refresh first when the site's point, true north or the site plan has moved or turned since. If the
site plan has been deleted, Refresh offers to draw it again from what the model keeps.

### 5. Generate Terrain

**Generate Terrain** makes a Toposolid on the lot, bounded by the lot boundary and shaped by the terrain. The
Toposolid is placed on its own level, "Terrain", at the lowest point of the terrain by default. To choose
another point: Settings > **Site plan & terrain** > **Terrain point for the Terrain level**. On a large lot Jega works
out the points in the background; after a moment a window shows how far it has come, with **Cancel**.

The Toposolid gets its own type, "Jega Terrain", copied from the model's Toposolid type. If the template has no
Toposolid type, Jega says so; get one with Manage > Transfer Project Standards.

If you have changed the Toposolid by hand, Jega asks before it makes it again; when the site only moves, a Toposolid
you edited moves with it instead of being made again. A copy you make of it is yours: Jega doesn't touch it.

The Toposolid doesn't get every point of the height model: **Jega thins the points, so the edge holds to 10 mm and the
surface inside the lot to 25 mm.** Along the boundary a point is left out only when the edge without it still lies
within 10 mm of the terrain, that is, where the terrain runs straight; every bend stays. Inside the lot Jega reckons
with every point of the height model (every 0.4 m) and puts points where the surface would otherwise be furthest off
the terrain, until every point left out lies within 25 mm of it, measured against Jega's own triangles between the
points sent. The height model itself is uneven at centimetre level, so anything finer than
25 mm mostly copies noise. Jega does this because Revit is slow with many points, and because Revit thins an edge
with many points itself, and then it can be much further off. Afterwards Jega measures every edge point, the left-out
ones too: the message says how many were measured and the largest deviation. A Toposolid made by an earlier version
of Jega is made again once; with spot elevations or tags on it, Jega asks first.

A Toposolid gets at most 20,000 points (the edge is always sent whole), so Revit doesn't take too long. Over about 2 ha they aren't always enough for
25 mm. They then go where the terrain was furthest off, and the message says how far the points left out lie from the
Toposolid at most. Revit 2025 keeps only about 10,000 points when it makes a Toposolid, and leaves edge points
out to get there. So Jega makes it with at most 9,000, the edge points first, and adds the rest afterwards. Should
Revit refuse the rest, Jega keeps the Toposolid without them (coarser), and the message says so. The next **Generate
Terrain** or **Refresh** then makes it again, even with nothing changed, and says why.

### 6. Terrain Line

Press **Terrain Line** in a plan view and draw a line along the house. Revit's Detail Line starts in the line style
"Jega Line (elevations only)": every corner and end gets its elevation and a cross.

Switch the line to "Jega Line" in Properties for the falls and slopes of each segment and HIGH / LOW too. A segment
shorter than its fall's text gets none; the elevations at its ends give the fall. Move, edit or
delete the line, and the elevations follow. A text that would lie on another of the terrain lines' own labels or on
the site plan's texts moves a little way to a clear place by its point or segment; with none clear close by, it takes the
place on the fewest texts (never onto an elevation cross), or stays where it is.

### 7. As needed

- **Plandata:** what the registers say about the lot (see [Plandata](#plandata)).
- **Context Buildings:** shows and hides the neighbouring buildings. **Shift+click** fetches them again.
- **Layers:** the site plan's layers and roof heights. At OK it is drawn again; nothing is fetched.
- **Relative elevations:** Settings > **Elevations (±0.00)** > **Relative elevations**, and enter the floor's
  elevation (see [Elevations](#elevations)).
- **Offset:** whole mm added to every elevation from Terrain Line and Draw Lot Boundary (elevation = terrain + offset),
  e.g. a paving's thickness (150) or an excavation (-900). Set it in Settings > **Elevations (±0.00)** > **Offset**, or
  in the lot elevations' window after **Draw Lot Boundary**; it is the same value, and the labels on the plan follow.
- **Export:** the site plan DXF and the terrain CSV to a folder you choose, as `<name>-siteplan.dxf` and
  `<name>-terrain.csv`; the name is the project file's. The DXF is always north up, as the surveyor's and the
  municipality's plans are.

## Plandata

The **Plandata** button in the Site panel opens a window beside Revit ("Plandata: <the address>") with what the public
registers say about the lot you loaded, the most important first. The sources are Plandata.dk (zone, local plan,
municipal plan framework), Matriklen (the lot) and BBR (the buildings and the open building cases), plus the roofs and
the terrain Jega keeps in the model.

The facts are fetched with **Load from Address** and kept in the model, so the window opens without fetching and
without a key. If the project has none yet (loaded with 0.9.0-beta.1, say), the window says "The project has no site
facts yet"; run Load from Address again with the same address.

- **Summary:** municipality, zone, local plan, municipal plan framework, max. building (plot ratio, storeys, height),
  lot (cadastral number and BFE number), buildings, drainage and water, building right (indicative, see below),
  ownership and building cases.
- **Notes under NB and Info** (the most important first), e.g. rural zone (landzone), a
  local plan proposal (Planning Act § 17), preservation provisions, flooding, a valuable cultural environment, beach
  protection, dune protection and protected forest, drainage without a public sewer, a provisional parcel,
  owner-occupied flats, a building on someone else's land and fibre cement, which may contain asbestos. With nothing to
  note, it says "Nothing to note in the registers Jega checks – still read the local plan."
- **Details**, to unfold: Plans, Lot and property, Buildings, Open building cases, Roofs and terrain (measured on the
  height model, indicative) and Existing drawings (the municipality's building archive).
- **Links** to the plans' documents, Tinglysning (easements), the municipality's building archive and **Map**. The Map
  link opens Google Maps with the address: the address is sent to Google, but only when you click it.
- **Copy** puts the overview, the notes and the links on the clipboard as text.
- **Fetch Again** fetches from Plandata.dk and Datafordeleren again (with your key) and shows it in the window only;
  Load from Address is what keeps it in the model.

If a source couldn't be reached, its line says so ("couldn't be fetched", with the reason in brackets when it is known), and where to look it up instead
(plandata.dk or bbr.dk). A lot with no zone in Plandata.dk's zone map reads "No zone in Plandata.dk – probably rural
zone (landzone)" in the Summary, with a line under *Info*: check the zone with the municipality.

**Building right, indicative (algorithmic lookup):** the plan's max. plot ratio of the lot's area against the floor area BBR
says is built (with the used attic, and a basement as BR18 counts it), as floor area left, e.g. "built approx. 23 % of
max. 30 % → approx. 60 m² floor area left". The line is in the Summary, the figures under Buildings. Where it can't be
reckoned (no plot ratio in Plandata.dk, or BBR missing, say), the line says why. The lot area is the parcels BBR has
as one plot (BR18 § 454); where the plan reckons per parcel, the address's own alone, and a road number (7000) among
them isn't counted. Under Buildings, by the plan's max., it says which. With no local plan and the lot in rural zone
(or probably so, as Plandata.dk has no zone), nothing is reckoned: the municipal plan framework gives no building
right there, and building is decided by a rural zone permit or a notice to the municipality. In urban zone and summer
cottage area the framework's figure is reckoned, but the line says the framework gives no building right; the
municipality can ban building above it (planloven § 12, stk. 3). With dune protection, beach protection or protected
forest on the whole lot (Matriklen), the plan's max. is shown when it has one (not in rural zone without a local plan)
but no m²: building usually needs a dispensation. A lot all road area is not reckoned. Road, protection and rural
zone are decided before the plan's own gaps. Where the local plan gives no plot ratio in Plandata.dk, nothing is
reckoned: the line points to the plan's PDF.

The plans are looked up at one point on the lot, so a local plan covering only part of the lot can be missing.
Easements, rural zone permits and a real assessment of the building right aren't included; the building right is
an algorithmic lookup in BBR, Matriklen and Plandata.dk and indicative only; it is not an assessment of the building
right, the municipality decides that. The window states its sources itself: "Indicative:
check in the sources; the plan's PDF is what counts." Jega is not affiliated with Plandata.dk or the agencies.

## The site plan

The site plan is a DXF, imported in your plan view: the lot with its boundary lengths, the neighbouring lots and
parcel numbers, buildings, road and path edges, lakes and streams, trees and hedges, manhole covers and road gullies
with their level, street names and house numbers, the setback line, spot elevations, roof heights, north arrow, scale
bar, legend and notes. Each kind of thing is on its own layer (`GRUND`, `SKEL`, `BYGNINGER`, `BYGNINGSNR`, `VAND`,
`KOTER`, `TAGKOTER`, `SKELMAAL` …), which you can also turn on and off with Revit's Visibility/Graphics (Imported
Categories). **House numbers** are off by default in a new project: switch them on under **Layers**.

The buildings are GeoDanmark's roof surfaces, not facades. The texts are sized for the drawing's scale on A3; it is in
the frame (SCALE 1:x; MÅLESTOK 1:x in a Danish project).

**The building numbers** from BBR are bottom right, in a small map of the lot and its buildings as the plan lies,
headed "BUILDING NUMBERS (BBR)". The small map and the scale bar each have their own box: the small map above the scale
bar when there is room under the legend, else under it. The numbers are the same as in the Plandata window. A building
too small for its number is counted under the small map ("see BBR"), and with under half of the numbers fitting only
the note is written. A building without a number has no link to BBR in GeoDanmark. The layer is `BYGNINGSNR`, turned
off under **Layers**.

## The neighbouring buildings

**Context Buildings** shows the buildings around the lot as masses (Generic Models), with heights and roofs from
Danmarks Højdemodel's surface model (DSM). Load from Address usually brings them; if not, the first press fetches them
with your key. Press again to hide them and again to show them; **Shift+click** fetches them anew. Refresh moves them
with the lot. With many buildings, Jega works out the roofs in the background, with a window and **Cancel**.

The roofs are read from the surface model inside each building's outline, cell by cell (0.4 m). Jega guesses no roof
shape: a gable, an L or a dormer is what the surface model shows, and so is a chimney or a tree over the roof. The
outline is GeoDanmark's, so an overhang isn't seen. A building too narrow to read a roof in stands flat at its height.
Neighbouring buildings fetched with an older Jega have no roof to read and stand flat until you fetch again.

The buildings on the lot itself are left out to start with: you usually model the existing building yourself. Tick
Settings > **Site plan & terrain** > **Include the buildings on the lot** to have them too.

## The ribbon

Before you switch a project to English (and in every new project), the ribbon is in Danish:

| English | Danish | Panel (Danish) |
|---|---|---|
| Load from Address | Hent fra adresse | Site (Grund) |
| Load Terrain CSV File (the arrow under it) | Indlæs terræn fra CSV | Site (Grund) |
| Plandata | Plandata | Site (Grund) |
| Refresh | Opdater | Site (Grund) |
| Layers | Lag | Site (Grund) |
| Work Direction | Arbejdsretning | Site (Grund) |
| True / Project North | True / Project North | Site (Grund) |
| Generate Terrain | Opret terræn | Model |
| Draw Lot Boundary | Tegn grund | Model |
| Context Buildings | Nabobygninger | Model |
| Terrain Line | Terrænlinje | Terrain Elevations (Terrænkoter) |
| Settings | Indstillinger | Jega |
| Export | Eksportér | Jega |
| About | Om Jega | Jega |

The buttons are greyed out with no project open and in the family editor; **Work Direction** and **True / Project
North** outside plan views too. **About** always works.

The buttons not covered above:

- **Load Terrain CSV File:** a terrain in Jega's own format, as **Export** writes it: one `X,Y,Z` line per point in
  mm, no header, a point as decimal separator; X and Y from the origin (the address point, whole metres), Z DVR90; a
  regular grid without holes. The file is checked before anything is kept.
- **Draw Lot Boundary:** the lot as a filled region ("Jega Lot Boundary") exactly on its boundary, with the elevations
  along it and the highest and lowest point. Refresh moves it with the site; one you edited by hand it leaves as it
  is and asks you to draw again.
- **True / Project North:** switches the active plan view between True North and Project North, as in Properties. A
  view template that sets the orientation decides.
- **About:** the version (at the bottom), the licence and where the data comes from.

## Settings

**Settings** has five tabs. Most of it is saved in the project, so everyone working in it sees the same. The key is
saved on your PC only. The defaults are in the window. OK is one Undo, the Refresh it runs included.

- **Georeference:** how the lot is placed. By default Jega georeferences the project. **Manual georeference** is the
  way out (see [Georeference](#georeference)).
- **Elevations (±0.00):** what Revit's 0 is (see [Elevations](#elevations)), and the terrain lines' **Offset** (see
  [As needed](#7-as-needed)), **Elevation cross size** and **Label text size**.
- **Site plan & terrain:** whether and where the site plan is imported (**Import the site plan**, and under it **Plan**: **The active view** by
  default, or one of the project's levels, Jega's Terrain level (or **Jega Terrain**) too once **Generate Terrain** has
  made it; the site plan lies at the height of its floor plan's level and moves with the level, unless **Only in that
  plan** is on (changed, the site plan is drawn again at OK); choose a level and it is drawn again there; back to
  **The active view** it stays where it is until the next **Load from Address**; a level deleted since shows as
  **(deleted level)**), whether the paper lies straight (**The paper lies straight (only the map turns)**, on by
  default; off, the whole plan turns as one), **Margin around the lot**, **Setback from boundary**, the Toposolid's
  **Thickness**, where the "Terrain" level goes, and whether the neighbouring buildings include the buildings on the
  lot itself (**Include the buildings on the lot**). Under
  **Advanced**: the Toposolid's **Point spacing inside the lot**, **Point spacing along the lot boundary** and **Most
  points in the Toposolid** (20,000 by default; more is closer on large lots, but Revit is slower).
- **Layers:** the site plan's layers and roof heights (the same as the **Layers** button), e.g. **Trees, tree groups
  and woods (GeoDanmark; seen from the air, no species)**, **Hedges and fences (GeoDanmark)**, **Manhole covers with
  cover level (GeoDanmark; the kind isn't known)**, **Road gullies with level (GeoDanmark)**, **House numbers in the
  buildings (Danmarks Adresseregister)** (off by default), **Street names (Danmarks Adresseregister)** and **Building
  numbers on the lot (BBR's, in the key by the scale bar)**.
- **Jega:** *On this PC*: your Datafordeler key and **Test**, the log (**Open the log**, **Open the folder**, **Report
  a fault**) and under **Advanced** an Adressevælger token of your own (normally empty) and the version. *Jega in the
  model*: what Jega keeps and has drawn in the project, and how much, with **Clear selected…** and **Clear all…** (see
  [For BIM managers](#for-bim-managers)).

### Language

The language is the list top right: **Dansk** (the default) or **English**. It changes when you press OK and applies
to the ribbon, the windows (Plandata too), the messages and the drawing's title, notes and legend. The layer names
(`GRUND`, `KOTER` …) are always Danish.

The language is saved in the project. A new project starts in Danish. If there is a site plan already, Jega offers to
draw it again in the new language.

### Elevations

- **Absolute elevations** (default): Revit's 0 is 0.00 m DVR90. The terrain lies at its real height.
- **Relative elevations:** the floor (±0.00) is at Revit's 0. Enter its elevation in m DVR90 in **Floor elevation
  (±0.00)**, e.g. `10.13`. **Use the ground elevation along the house** fills in the highest terrain along the
  existing building; add the plinth yourself. At OK the terrain and the Toposolid move; the building stays. The Project
  Base Point gets the floor's elevation: elevations measured from the Project Base Point show the height above the
  floor, those from the Survey Point DVR90. With links, Jega asks first. With Manual georeference the floor's elevation
  is kept in Jega only.
- **A terrain point on one of your levels:** choose a point of the terrain (the lowest, say) and one of your levels.
  The terrain moves up or down so that point is on the level. The number is worked out at OK; Settings tells you if it
  no longer fits.

Jega's own elevations on the terrain lines always show DVR90. An elevation just under 0 reads "0.00".

### Georeference

By default **Load from Address** gives the project real coordinates (ETRS89/UTM32): the project's origin on the
Project Base Point gets the address's E and N in whole metres, and true north follows the coordinates. This changes
the project's shared coordinates, so links placed by shared coordinates move with it.

- **The project has shared coordinates already** (a template's, a surveyor's): Jega asks first and says how far from
  the Project Base Point the project's coordinates place the address. If they fit the address, choose **Keep the
  project's coordinates** (the site is placed by them; nothing changes in the project) or **Give the project the
  address's coordinates (ETRS89/UTM32)** (the site is placed on the Project Base Point; the project's coordinates are
  overwritten, and links placed by them move with them; Jega keeps the project's previous coordinates, so they can be
  put back when you turn Manual georeference on). With a site in place already (turning Manual georeference off), each
  choice says how many metres and degrees the site moves. If they don't fit, the choices are **Manual georeference**
  or **Give the project the address's coordinates (ETRS89/UTM32)**.
- **A new address in the same project** replaces the current one; there is one address at a time. Jega asks whether to
  **Keep the project's origin** (the new address is placed by the real coordinates, 850 m from the current one, say)
  or **Move the project's origin to the new address** (the new address is placed on the origin). Over 10 km from
  Revit's Internal Origin the project's origin can't be kept, and the other choice is **Manual georeference**.
- **Manual georeference:** Jega doesn't change the project's coordinates (e.g. System 34 or a surveyor's). The address
  is placed at the point you choose in **Placed at (in Revit)**: Project Base Point (default), Survey Point or Internal
  Origin, turned by the project's true north. The site follows that point: move the point, or turn the project's true
  north, and press **Refresh**, and the site plan, the terrain and the elevations follow. The site plan is only a
  drawing: move it by hand and Refresh puts it back. If the chosen point is over 10 km from the site (e.g. the Survey
  Point in a georeferenced model), the site stays where it is and follows the point from there; Settings and the
  message say how far off the point is. Load from Address lands a first site by the same rule (on the Project Base
  Point). Use Manual georeference only when the address can't follow the project's coordinates.
- **Back from Manual georeference:** turn it off in Settings. If the project's coordinates aren't the address's own,
  Jega asks as at Load from Address.

The address point is the address's official point in the address register, not a surveyed control point. The
coordinates fit the lot and the terrain, but not well enough for setting out.

### The coordinates in the project

- **The project's origin** is the Project Base Point. It gets the address point's E and N in whole metres
  (ETRS89/UTM32), e.g. E 595,129 / N 6,399,156. Everything Jega places is measured from it: the site plan, the terrain,
  the lot and the neighbouring buildings.
- **The Survey Point** is moved by Revit out to the coordinate system's 0,0, over 6,000 km away. It is not an error:
  that is how shared coordinates work in Revit. Don't move it: the project's coordinates would move with it.
- **Two crosses on the site plan:** the large cross is the drawing's 0,0, the project's origin (the address point,
  whole metres). The small cross is the address point, the address's official point in the address register, at most
  about 0.7 m from it.
- **Other models** (the engineer's, the landscape architect's, the surveyor's) in ETRS89/UTM32 are placed in the same
  place when you link them with **Auto – By Shared Coordinates**.
- **Export:** the DXF and the CSV are in mm from the project's origin, not in UTM32. The origin's E/N is in the note on
  the site plan. Pass it on with the files.
- **North:** Revit's True North (Jega's "true north") follows the grid of ETRS89/UTM32 (map north), not the geographic
  North Pole. That applies to every model georeferenced in ETRS89/UTM32, and it is what makes them fit together. The
  difference (the meridian convergence) is 0° at 9° east and grows eastwards: about 1.3° in Skagen, about 3° in
  Copenhagen and about 5° on Bornholm
  ([Klimadatastyrelsen](https://cdn1.gopublic.dk/klimadatastyrelsen/media/2917583/001-etrs89-utm.pdf),
  [meridian convergence](https://en.wikipedia.org/wiki/Transverse_Mercator_projection#Convergence)). Sun studies in
  Revit use True North: 3° is about 12 minutes of the sun. Jega doesn't set the project's location for them
  (Manage > Location). You choose it yourself.
- **Distances:** ETRS89/UTM32 is a map projection. Distances on the map differ from distances on the ground, up to
  about 40 cm per km in zone 32
  ([Klimadatastyrelsen](https://cdn1.gopublic.dk/klimadatastyrelsen/media/2917583/001-etrs89-utm.pdf)). On Bornholm,
  which Jega also computes in UTM32, it is over 1 m per km
  ([scale factor](https://en.wikipedia.org/wiki/Transverse_Mercator_projection#Point_scale)). The boundary lengths are
  the map's. For setting out, use a surveyor's measurements.

## Data and credit

Lots from Matriklen (Geodatastyrelsen), buildings, roads and water from GeoDanmark, the terrain and the roofs from
Danmarks Højdemodel, and the building numbers, the buildings and the building cases in the Plandata window from the
Building and Housing Register (BBR), all via Datafordeleren. Addresses from Danmarks Adresseregister via Adressevælger,
and the street names and house numbers round the lot from Danmarks Adresseregister via Datafordeleren. Zone, local plan
and municipal plan framework from Plandata.dk (the Danish Agency for Planning and Rural Affairs and the
municipalities). Sources, terms and licences (CC BY 4.0 among them): [DATA.md](../DATA.md).

The data's terms require the source to be named. Jega writes it on the site plan, in the messages after **Load from
Address**, **Context Buildings** (when they are fetched) and **Export** and in **About**; the Plandata window has its
own sources line (see [DATA.md](../DATA.md#data-in-jega-english)). Keep it when you use the drawing further:

> Contains data from Klimadatastyrelsen (Danmarks Højdemodel, GeoDanmark, Danmarks Adresseregister) and
> Geodatastyrelsen (Matriklen) via Datafordeleren and Adressevælger.

**Everything Jega draws and shows is indicative.** The elevations are good to about ±0.1 m. The height model was flown
some years ago, and a tree over a roof reads as roof. The boundaries are the cadastral map's, not a survey. The
Plandata window is the registers' facts, fetched automatically: check in the sources; the plan's PDF is what counts.
Check against a survey and official sources before you design to, apply for a permit with, or build from anything.
Jega is not affiliated with Plandata.dk or the agencies and comes without warranty.

## Privacy

**On your PC** (your Windows user only):
- `%APPDATA%\Jega\settings.json`: your Datafordeler key, encrypted for your Windows user, and any Adressevælger token
  of your own (unencrypted). The key never goes into the project file.
- `%APPDATA%\Jega\jega.log`: what Jega did, errors and notes for a bug report (at most about 1 MB, then
  `jega.old.log`). The key, the token and what you type in the address field are `***` in it; the address you choose
  and the lot's ids and coordinates stand in the calls it logs. The same folder holds the elevation cross family.
- `%LOCALAPPDATA%\Jega\last-folder.txt`: the folder you last loaded a terrain CSV from.
- While fetching, the site plan is written briefly to `%TEMP%\Jega\`. It is deleted after the import; if the import
  fails, it stays, so you can import it yourself.

**In the project file:** the settings, the address and its coordinates, the terrain, the lot, the surroundings, the
neighbouring buildings and the lot's facts for the Plandata window (plans, cadastre, BBR's buildings, ownership and
building cases). An unsaved project's Export files are named after the address. Bear it in mind when you pass the
model or the files on.

**Sent:**
- What you type in the address field, as you type, to Adressevælger (`adressevaelger.dk`); if it fails, to
  Danmarks Adresseregister on Datafordeleren with your key instead (`graphql.datafordeler.dk`). A cadastral number and
  ejerlav are looked up in Matriklen on Datafordeleren with your key.
- An area round the lot (coordinates) and your key to Datafordeleren (`wfs.datafordeler.dk`, `wcs.datafordeler.dk`).
- An area round the lot (coordinates), the address and the lot's numbers and your key to Danmarks Adresseregister,
  Matriklen and BBR on Datafordeleren (`graphql.datafordeler.dk`).
- The lot's point (coordinates) to Plandata.dk (`geoserver.plandata.dk`), without a key.
- Jega's name and version (`User-Agent: Jega/1.0.0`) to the services, so they can tell the call comes from
  Jega.
- The address to Google, **only** if you click the **Map** link in the Plandata window (it opens Google Maps in your
  browser). The window's other links open the public sites (the plans' documents, Tinglysning, the municipality's
  archive).

All over HTTPS. The key and the token are in the address of each call, so an office proxy that opens HTTPS can see
them. Jega sends only to the services above, and no usage data.

## Known limitations

- Danish addresses only.
- Revit 2024 and earlier can't load Jega (they run .NET Framework; Jega needs .NET 8 or later).
- Not signed yet, so Windows and Revit ask at install and first start.
- **Plandata:** the plans are looked up at one point on the lot, so a local plan covering only part of the lot can be
  missing. Plandata.dk's zone map has holes: a lot with no zone reads "probably rural zone". Easements, rural zone
  permits and a real assessment of the building right aren't included; the building right is an algorithmic lookup
  and indicative only; the municipality decides.
- **Lots of several parcels:** where BBR has several parcels as one lot, the site plan's lot (layer GRUND), the terrain
  and the Toposolid cover the address's own parcel only. Plandata and the building right count them all, and the
  **Generate Terrain** message says so. Draw the rest by hand if you need it: the terrain is fetched only to 5 m
  outside the address's parcel, so a Toposolid stretched further (Edit Sketch) has no heights from the height model
  there.
- The neighbouring buildings' roofs are what the height model's surface shows: a tree or a chimney over the roof reads
  as roof, an overhang isn't seen, and the house may have changed since the flight. The roofs are built cell by cell
  (0.4 m), so their faces are slightly uneven, and a ridge or eaves at an angle to the grid get small teeth. In the
  Hidden Line visual style every small face shows its edge and looks noisy; Shaded shows them calmer. Indicative.
- **With Manual georeference the site follows its point** (the Survey Point, the Project Base Point or the Internal
  Origin) and the project's true north. Move the point by accident and the site follows at the next Refresh (or the
  next command that places by the site). Pin the point once the site is in place.
- The site plan is imported in one plan view, the one you are in or a plan of the level chosen in Settings (**Only in
  that plan**, on by default); it doesn't follow up to other levels. If the chosen level has no floor plan, the site
  plan stays in the view it would be in without the choice (at **Load from Address** the one you are in), and the
  message says so and names the view's level: that is the level the site plan stands on when **Only in that plan** is
  off. Drawn again on the chosen level, the message names the level too.
- **Revit 2027:** with Accelerated Graphics (Options › Graphics), Revit doesn't show the site plan's text on screen.
  The text is there and prints and exports to PDF; turn Accelerated Graphics off to see it.
- A single hole in the height model in the terrain grid (the lot and 5 m around it) stops the fetch.
- A lot over about 3.5 km across can't be fetched. Over about 160 m the terrain is fetched in several parts, and over
  about 680 m on a coarser grid than the height model's 0.4 m. On the largest lots at 0.4 m, Generate Terrain takes
  about a minute and a couple of GB of memory, and the terrain lines follow more slowly when edited. A Toposolid
  gets at most 20,000 points, so Revit doesn't take too long over it; over about 2 ha it then lies more than 25 mm off
  the height model in places, and the message says how much (section 5).
- The Toposolid is up to 25 mm off the height model's points inside the lot and 10 mm along the boundary, because Jega
  thins the points (section 5). That holds at the points (every 0.4 m), not for the terrain between them, and is
  measured against Jega's own triangles; Revit's are expected to be the same, but that isn't guaranteed. The terrain
  lines read the whole height model, not the Toposolid, so they can lie up to 25 mm off it (more where the cap of
  20,000 points was reached).
- The elevation cross is made from Revit's "Metric Generic Annotation.rft" template. Without it, the elevations come
  without crosses. Jega says so.
- The services give at most a certain number of features per call. With a very large **Margin around the lot**,
  neighbouring lots or buildings can therefore be missing from the site plan; the message says what is missing, not
  why. Lower the margin and load again.
- Manhole covers and gullies are only those seen from the air: in roads and squares, rarely in gardens; the kind of
  cover isn't known.
- Trees are only the prominent ones seen from the air, without species, height or crown size; a garden full of small
  trees looks empty.
- **Work Direction** only works in a view set to Project North. Jega says so.
- The terrain lines' labels follow the view's direction. After Work Direction, the next Refresh straightens them.
- A mirrored site plan can't be followed by the terrain. Jega says so.
- A lot boundary you edited by hand after **Draw Lot Boundary** doesn't follow Refresh: draw it again.
- The terrain lines' labels are made again when a terrain line in the view changes, and by Refresh and True / Project
  North. A label you moved, deleted or hid comes back. For fewer, use the style "Jega Line (elevations only)", which
  shows only the elevations at the corners.
- One site plan per project.
- Shared models have been tried with two users. Let one user load the address and set up the terrain, and synchronize
  before Refresh (see [For BIM managers](#for-bim-managers)).
- Address search uses Adressevælger's shared token, as Klimadatastyrelsen recommends until its user management is
  ready. Should the service later need a token of your own, it goes in Settings > Jega > On this PC > Advanced. If
  Adressevælger fails, Jega searches via Datafordeleren with your key (see
  [Load from Address](#2-load-from-address)).
- Datafordeleren is changing its services. If fetching suddenly stops working, look for a new version (see
  [Keep up](#keep-up)).

## Report a bug

Under [Issues](https://github.com/AskandarS/Jega/issues), or with **Report a fault** under Settings > Jega.

**GitHub issues are public.** Never write a client's address or show one in a screenshot; hide addresses,
coordinates (E/N) and file names. Show the bug with a public address if you can, e.g. Vejle Rådhus, Skolegade 1, 7100
Vejle, or Skagens Museum, Brøndumsvej 4, 9990 Skagen. That goes for text copied from the Plandata window too: it holds
the address, the cadastral number and the BFE number.

If the message after **Load from Address** says "Left out of the site plan because drawing the layer failed: …", that
is a bug in Jega, not in the data. Please report it with the layer's name.

Please include:
- Jega's version (**About**, at the bottom) and Revit's version.
- What you did, what you saw, and what you expected.
- `jega.log` as an attachment. It is in `%APPDATA%\Jega` (**Settings > Jega > Open the folder**); when Jega stops
  unexpectedly, its message has an **Open the folder** button. Look through the log first: it holds the addresses you
  loaded, with the lot's ids and coordinates, and view names, paths and error texts. Change the addresses to a public
  one, or remove them.

Never send your key or `settings.json`.

### Keep up

New versions come under [Releases](https://github.com/AskandarS/Jega/releases). Press **Watch > Custom > Releases** on
GitHub to be told.

## For BIM managers

**What Jega puts in the model:**
- The line styles "Jega Edge", "Jega Line" and "Jega Line (elevations only)", the text type "Jega 2mm" (the name
  follows **Label text size**: "Jega 4mm" and so on), the family "Jega Cross", the Toposolid type "Jega Terrain", the
  filled region type "Jega Lot Boundary" and the site plan's CAD import.
- **The elements** (the Toposolid, the "Terrain" level, the lot boundary, the neighbouring buildings, the site plan and
  the terrain lines' labels) and the text type Jega finds by a mark, so you may rename them.
- **The types, the line styles and the family** Jega finds by name. Rename "Jega Edge", "Jega Terrain", "Jega Lot
  Boundary" or "Jega Cross", and Jega makes a new one with the old name the next time it needs it. Rename the two "Jega
  Line" styles, and Jega no longer follows the lines. Change colour and weight as you like, not the name.
- The level "Terrain" ("Jega Terrain" if the name is taken) with its plan, when you press Generate Terrain.
- Data on hidden DataStorage elements: the settings, the address, the terrain (packed: about 4.4 MB at the largest grid
  of 3 million points, a few hundred kB for an ordinary lot), the lot, the surroundings, the neighbouring buildings
  (with the surface grid for their roofs) and the lot's facts for the Plandata window. Never your key. Other add-ins
  can read them, but only Jega can change them.
- A model from an older Jega may have a terrain frame (the line style "Jega Grid"). Jega no longer draws it and
  doesn't touch it: delete it if you like.

**Jega in the model** (Settings > Jega): what Jega keeps (the terrain, the neighbouring buildings, the surroundings, the
lot's facts) and has drawn (the site plan, the neighbouring buildings, the Toposolid, the "Terrain" level and the lot
boundary), and how much room it takes. **Clear selected…** and **Clear all…** remove it, after asking, in one step you
can undo. Copies you made are left alone; in a shared model what someone else has borrowed is skipped, and said. The
"Terrain" level is cleared only when nothing but Jega's stands on it. The settings, the address, the line styles, the
text type and the family stay; the types ("Jega Terrain" and so on) then go with **Manage > Purge Unused** like any
other.

**Copies are yours:** a copy of Jega's Toposolid, level, lot boundary or neighbouring buildings Jega never moves or
deletes. A copy of the site plan can disappear, though, when Jega draws the site plan again (Load from Address,
Layers, language, and Refresh after Work Direction); import it again where you need it. A copied terrain line is still
a terrain line.

**Coordinates:** Load from Address changes the project's shared coordinates and true north (see
[Georeference](#georeference)). Relative elevations give the Project Base Point the floor's elevation. With links,
Jega asks first. With Manual georeference, Jega leaves the coordinates alone.

**The neighbouring buildings** are DirectShapes in Generic Models with a comment ("Jega context: …" in English, "Jega
nabobygning: …" in Danish), made as meshes (triangles): they have no volume in schedules and go to IFC as
tessellations. They appear in schedules and IFC exports. Filter them by **Comments**, or hide them with Context
Buildings before the export.

**Worksets and phases:** the first time, what Jega makes lands in the active workset. The Toposolid and the
neighbouring buildings always stand in the model's first phase, as they exist already; a demolished phase you set is
kept. The site plan's import gets the view's phase the first time. An element Jega makes again keeps the old one's
workset and demolished phase; the site plan's import its phase created too. The exception: turn **Context Buildings** off and on again, and they are made anew in the active
workset. Refresh keeps the sorting. To hide them without losing it, turn their workset off in the view.

**Shared models** (tried with two users): synchronize and choose Reload Latest before you run Refresh. Synchronize
after Refresh too: until you do, the others can't run Refresh. If Refresh says "The site plan isn't in the model",
choose **Cancel**, synchronize and try again. If it happens again, attach jega.log to the bug report.

**Network:** only `adressevaelger.dk`, `wfs.datafordeler.dk`, `wcs.datafordeler.dk`, `graphql.datafordeler.dk` and
`geoserver.plandata.dk`, over HTTPS (and Google Maps in the browser if you click **Map** in the Plandata window). A
firewall or proxy must let them through. Jega uses Windows' proxy settings and signs in to the proxy with the user's
Windows login. If the proxy refuses, the message says it is the office network, not the key.
