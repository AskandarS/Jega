# Jega

**From a Danish address to a site plan, terrain and planning data in Revit, in moments.**

*[Dansk udgave](README.md)*

Jega is a free, open source Revit add-in for the Danish building industry. You type an address. Jega fetches the lot,
the neighbours, the buildings, the road edges and the terrain from Denmark's open data (Matriklen, Danmarks Højdemodel,
GeoDanmark, Danmarks Adresseregister, BBR and Plandata.dk) and puts them into your model: the site plan as a DXF in the
plan view, the terrain as a Toposolid on the lot, the neighbouring buildings as 3D volumes with roofs, and the project
georeferenced in real coordinates. No server, no Jega account, no subscription: Jega talks to the public services
directly, with your own free key.

> **Version 1.0.0** for Revit 2025, 2026 and 2027 on Windows. Needs a free key from Datafordeleren (see the
> [guide](docs/guide.en.md)). Jega works, but it is new. Bugs and ideas are welcome (see [Report a bug](#report-a-bug)).
> Jega speaks Danish to start with: step 0 of the [guide](docs/guide.en.md#0-open-a-project-and-switch-it-to-english)
> switches a project to English.

**[Download Jega (Jega-setup.exe)](https://github.com/AskandarS/Jega/releases/latest/download/Jega-setup.exe)** · The
full guide: [docs/guide.en.md](docs/guide.en.md)

*The video is in Danish.*

https://github.com/user-attachments/assets/432afff4-4503-4ec8-adce-2772e753ddb9

## What Jega does

- **The site plan** as a DXF in your plan view (or on the level you choose under **Settings > Site plan &
  terrain**): the lot with its boundary lengths, the neighbouring lots and parcel
  numbers, buildings, road and path edges, water, trees and hedges, manhole covers and gullies, street names, the
  setback line, spot elevations, roof heights, north arrow, scale bar, legend and notes, each on its own layer. House
  numbers are off by default; switch them on under **Layers**. Bottom right, a small map of the numbered buildings with
  the **building numbers from BBR** and the scale bar, each in its own box (with under half of the numbers fitting: only
  a note).
- **Plandata** (new): a window with what the public registers say about the lot. First a **Summary** with the
  municipality, zone, local plan, municipal plan framework, max. building, lot, buildings, drainage and water,
  building right (indicative), ownership and building cases; then the notes under *NB* and *Info*; the
  details unfold. **Copy** gives it all as text. Sources: Plandata.dk, BBR and Matriklen.
- **Lots without an address** (new): search by cadastral number and ejerlav in the address field, e.g.
  `225 Skagen Bygrunde`.
- **The terrain** from Danmarks Højdemodel, a **Toposolid** on the lot, **the lot** as a filled region and **terrain
  lines** with elevations, falls and HIGH / LOW that follow as you edit the line.
- **The neighbouring buildings** as masses (Generic Models, mesh) with heights and **roof shapes from the height
  model's surface (DSM)** (new).
- **Real coordinates** (ETRS89/UTM32) and **export** of the site plan (DXF) and the terrain (CSV).

How the data flows: Jega fetches once, straight from the public services, and keeps what it fetched in the model.

```mermaid
flowchart LR
  A["Address or cadastral number"] --> J["Jega in Revit"]
  subgraph K["Denmark's open data"]
    M["Matriklen"]
    H["Danmarks Højdemodel"]
    G["GeoDanmark"]
    D["Danmarks Adresseregister"]
    B["BBR"]
    P["Plandata.dk"]
  end
  K --> J
  J --> S["The site plan (DXF)"]
  J --> T["The terrain (Toposolid)<br/>and terrain lines"]
  J --> N["Neighbouring buildings with roofs"]
  J --> PD["The Plandata window"]
  J --> GM["Kept in the model:<br/>Refresh and Export without a network"]
```

**What Jega doesn't do:** it is not a survey, and everything is indicative. It doesn't model the existing building,
and the Toposolid covers the lot only. Easements, rural zone permits and a real assessment of the building right
aren't included: the building right is an algorithmic lookup in BBR, Matriklen and Plandata.dk and indicative only;
it is not an assessment of the building right, the municipality decides that. Jega doesn't
know what is under a manhole cover: utility information is obtained from LER before excavation (LER Act § 7). Danish
addresses only, full Revit on Windows only (Revit LT can't run add-ins).

## Requirements

- **Autodesk Revit 2025, 2026 or 2027** (full Revit) on **Windows x64**. The installer puts Jega into all of them;
  Revit 2025 and 2026 share one build, Revit 2027 has its own.
- **A free Datafordeler API key.** At [datafordeler.dk](https://datafordeler.dk) (in Danish only): **Log på
  Datafordeleren > Datafordeler Administration** (the first time: **Opret Bruger**, create user), then **IT-systemer >
  Opret > API-Keys > Opret**. Copy the key right away: it is shown only once and can take up to 15 minutes to start
  working. The key is your own; keeping Datafordeleren's terms is up to you. Step by step in the
  [guide](docs/guide.en.md#the-key).
- **Internet** to Datafordeleren, Adressevælger and Plandata.dk over HTTPS (see [Data and privacy](#data-and-privacy)).

## Install

1. Download **[Jega-setup.exe](https://github.com/AskandarS/Jega/releases/latest/download/Jega-setup.exe)** (always
   the newest; earlier versions under [Releases](https://github.com/AskandarS/Jega/releases)). If the browser warns
   that the file "isn't commonly downloaded", choose to keep it (in Edge: right-click > **Keep**).
2. Close Revit and run the file. Jega isn't signed yet, so Windows may say "Windows protected your PC": click **More
   info**, then **Run anyway**.
3. Follow the installer. It first asks who Jega is for:
   - **Only this user** (preselected): no administrator rights, in
     `%APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle`.
   - **All users of this computer**: needs an administrator, in `%ProgramData%\Autodesk\ApplicationPlugins\Jega.bundle`
     and, for Revit 2027, in `%ProgramFiles%\Autodesk\ApplicationPlugins\Jega 2027.bundle` (Revit 2027 looks for all
     users' add-ins only there). For IT roll-out: `Jega-setup.exe /ALLUSERS /VERYSILENT /SUPPRESSMSGBOXES`.

   Revit finds Jega itself, whichever you choose. Jega may be installed only one of the two ways: the installer offers
   to remove your own copy when you choose all users, and stops with a message if Jega is already installed for all
   users. For IT roll-out: remove the users' own copies first (`%APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle`),
   as the installer sees only its own user's.
4. Start Revit. At **Security - Unsigned Add-In**, choose **Always Load**; Revit asks only the first time. The **Jega**
   tab is now in the ribbon.

**A new version:** run the new installer over the old one. With Revit open, it asks you to close it and press
**Retry**.

**Uninstall:** close Revit, then choose **Jega 1.0.0 (Revit)** under Windows' **Settings > Apps > Installed
apps > Uninstall**. It removes `Jega.bundle` from the folder Jega was installed in (for all users, `Jega 2027.bundle`
too). Your key, the log and the elevation cross family stay in `%APPDATA%\Jega`; delete that folder yourself (and
`%LOCALAPPDATA%\Jega`, if it is there) to remove them too. What Jega made stays in the models as ordinary Revit elements and opens without Jega. To take Jega's
data out of a model first: **Settings > Jega > Jega in the model**.

## Quick start

1. **Open a project** and press **Indstillinger** (Settings) in the Jega tab. To switch it to English, choose
   **English** top right and press **OK**, then open **Settings** again. Paste the key on the **Jega** tab under **On
   this PC**, press **Test** (three lines saying OK) and press **OK**.
2. **Open a floor plan** and press **Load from Address**. Type the address (e.g. `Skolegade 1, 7100 Vejle`) or a
   cadastral number and ejerlav, pick the suggestion and press **Load**. The site plan, the terrain, the neighbouring
   buildings and the lot's facts come in, and the project gets real coordinates. It all takes one Undo.
3. **Press Plandata** to see what the registers say about the lot. The window reads what Load from Address kept in
   the model.
4. **Draw the house on the lot**, and use **Generate Terrain**, **Terrain Line**, **Context Buildings** and **Export**
   as needed. The site follows the project's shared coordinates (under Manual georeference the point you chose: the
   Project Base Point, the Survey Point or the Internal Origin): if you change the coordinates or true north (or, under
   Manual georeference, move that point), press **Refresh**, and the site plan, the terrain and the labels follow. The site plan is only a
   drawing: moved by hand, Refresh puts it back and says so.

Step by step, the ribbon, the settings, elevations and georeference: [docs/guide.en.md](docs/guide.en.md).

## Upgrading from 0.9.0-beta.1

Run the new installer, then run **Load from Address** again with the same address in the projects you carry on with.
Only then does the project get the Plandata facts and the building numbers on the site plan. Until then **Plandata**
says "The project has no site facts yet", and the neighbouring buildings stand flat until you load again (or
**Shift+click** **Context Buildings**).

## Data and privacy

Jega fetches from **Datafordeleren** (Matriklen, GeoDanmark, Danmarks Højdemodel, Danmarks Adresseregister and BBR)
with your key, from **Adressevælger** (the address search) and from **Plandata.dk** (the plans, no key). What you type
in the address field and an area round the lot go to those services; nowhere else, and Jega sends no usage data. The
**Map** link in the Plandata window opens Google Maps and sends the address to Google, but only when you click it. The
key is kept encrypted on your PC, never in the project file.

**Everything is indicative: check in the sources; the plan's PDF is what counts.** Elevations are good to about
±0.1 m, and the boundaries are the cadastral map's. Jega is not affiliated with Plandata.dk or the agencies. Sources,
terms, credit and what is kept where: [DATA.md](DATA.md) and the [guide](docs/guide.en.md#privacy).

## Known limitations

- The plans are looked up at one point on the lot: a local plan covering only part of the lot can be missing.
- Plandata.dk's zone map has holes: a lot with no zone reads "probably rural zone (landzone)". Check the zone with the
  municipality.
- Easements, rural zone permits and a real assessment of the building right aren't included; the building right in
  Plandata is an algorithmic lookup and indicative only (the plan's plot ratio against what BBR says is built); the
  municipality decides.
- With several parcels to the lot (BBR counts them as one), the site plan's lot, the terrain and the Toposolid cover
  the address's own parcel only; the building right in Plandata counts them all.
- The neighbouring buildings' roofs from the height model are indicative: a tree or a chimney over a roof reads as
  roof.
- Revit 2024 and earlier can't load Jega.
- Jega isn't signed yet, so Windows and Revit ask at install and first start.

The whole list is in the [guide](docs/guide.en.md#known-limitations).

## Report a bug

Report bugs and ideas under [Issues](https://github.com/AskandarS/Jega/issues). **Issues are public:** never write a
client's address, and hide addresses, coordinates and file names in screenshots. Show the bug with a public address if
you can, e.g. Skagens Museum, Brøndumsvej 4, 9990 Skagen. Include Jega's version (**About**, at the bottom) and
Revit's, what you did and saw, and attach `jega.log` (**Settings > Jega > Open the folder**, or `%APPDATA%\Jega`; look
through it first: it holds the addresses you loaded and their coordinates). Never send your key or `settings.json`. More in the [guide](docs/guide.en.md#report-a-bug).

New versions: [Releases](https://github.com/AskandarS/Jega/releases) (**Watch > Custom > Releases** tells you).

## For developers

**Jega.Core** is a stand-alone .NET 8 library without Revit: the address search, the fetching from Datafordeleren and
Plandata.dk, the terrain, the roofs, the Plandata sheet and the site plan as a DXF, covered by tests that run without a
key or a network. It can be used in other programs, e.g. an Archicad add-on or a web page; Jega.Revit is
only the layer that puts it into Revit. The GPLv3 holds there too: [NOTICE](NOTICE)'s exception is about Revit's API
alone. The API isn't promised stable in 1.0, and there is no NuGet package yet. Contributions and ports are welcome.

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md): how Jega is built, where things live, and what must not break
- [docs/ADD-A-FIELD.md](docs/ADD-A-FIELD.md): adding a field from Datafordeleren's GraphQL to Plandata
- [CONTRIBUTING.md](CONTRIBUTING.md): build, test, contribute

## More

- [Guide](docs/guide.en.md) (step by step, the ribbon, settings, coordinates, BIM managers)
- [DATA.md](DATA.md) (sources, terms, credit) · [CHANGELOG.md](CHANGELOG.md) (changes)
- [CONTRIBUTING.md](CONTRIBUTING.md) (build, test, contribute) · [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) ·
  [docs/GLOSSARY.da.md](docs/GLOSSARY.da.md) (the Danish words)

## License

Jega is free software under the **GNU General Public License, version 3** (see [LICENSE](LICENSE)). It comes with **no
warranty**. [NOTICE](NOTICE) also permits conveying it combined with Revit and its API.

Autodesk and Revit are trademarks of Autodesk, Inc. Jega is not affiliated with or endorsed by Autodesk.

Made by Shamer Askandar. Developed with AI assistance.
