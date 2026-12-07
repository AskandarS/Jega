# Ordliste: Jega på dansk

Den danske udgave af Jegas brugerflade (`Strings.da.resx` i Jega.Revit og Jega.Core) holder sig til denne liste. Står
et ord ikke her, er det almindeligt dansk. Ret listen først, når et ord skal ændres, og så teksterne efter den.

Dansk er Jegas standardsprog: et projekt, der ikke har valgt sprog, taler dansk. Engelsk vælges pr. projekt i
Indstillinger.

**Grundvalget:** Revit findes ikke på dansk, så danske tegnestuer kører engelsk Revit. Derfor gælder:

- **Navne på ting, man klikker på eller vælger i Revit** (Survey Point, Toposolid, Edit Type, Properties, Detail Line,
  Generic Models, Insert > Import CAD, Rotate Project North …) beholdes på engelsk, så brugeren kan finde dem.
- **Fagbegreber i den løbende tekst** skrives på almindeligt dansk fagsprog (kote, punktkote, niveau, geografisk
  nord, delte koordinater).

**Stilen i brugerfladen:** eksplicit og formel. Sig tingen igen i stedet for "de/dem/den", hvor det kan læses på to
måder. "Adressen" er det hele (situationsplan, terræn, naboer): "Adressen er placeret efter de virkelige koordinater
(ETRS89/UTM32)". "Grunden" er kun grunden, "situationsplanen" kun tegningen. "Placeret/placeres" om adressens plads
efter E/N; "ligger" om koter. Projektets nulpunkt skrives "(adressepunktet, hele meter)". **Plandata** er knappen og
vinduet, **Plandata.dk** kilden, så de to ikke forveksles. Teksterne siger, hvad data har, ikke hvad loven siger:
"Ingen lokalplan i Plandata.dk på stedet", ikke "Ingen vedtaget lokalplan". "På stedet" frem for "på adressen", da en
grund kan være uden adresse.

## 1. Fagtermer

| Engelsk | Dansk | Begrundelse |
|---|---|---|
| elevation | **kote** | En højde. "Terrain elevation" = terrænkote, "floor elevation" = gulvkote. |
| Elevations (fanen) | Koter | Fanen hedder "Koter (±0,00)". |
| Terrain Elevations (panelet) | Terrænkoter | |
| level | **niveau** | Altid og kun en Revit Level; forveksles ikke med kote. |
| the Terrain level | niveauet "Terrain" | "Terrain" er et navn fra `Config` og oversættes ikke. |
| Revit's 0 | Revits 0 | Revits interne nul, ikke ±0,00. |
| ±0.00 | ±0,00 | Dansk decimalkomma. |
| absolute / relative elevations | absolutte / relative koter | |
| lot | **grund** | Det, man bygger på. |
| lot boundary | **skel** | "Along the lot boundary" = langs skellet. |
| parcel | **jordstykke** | Matriklens ord for den enkelte flade. |
| site | grund | Panelet "Site" = Grund. |
| site plan | **situationsplan** | |
| terrain | **terræn** | |
| terrain grid | terrænnet | |
| terrain line | terrænlinje | |
| Toposolid | **Toposolid** | Revits elementtype; bøjes ikke. |
| offset | **Offset** (feltnavn), "offset" i løbende tekst | Som i Revit. |
| spot elevation | **punktkote** | På situationsplanen (DXF) bare "koter". |
| ridge / eaves | **OK tag** / **tagfod** | Med "ca." på tegningen; signaturen siger "Tagkoter". |
| manhole cover | **brønddæksel** | GeoDanmarks punkt, set fra luften; typen kendes ikke. Laget `BROENDE`. |
| gully (road gully) | **nedløbsrist**, rist | Laget `RISTE`. |
| cover level | **dækselkote** | Koten på dækslet (m DVR90). |
| house number | **husnummer** | Danmarks Adresseregisters; i den bygning, adressen hører til. Laget `HUSNUMRE`, slået fra som standard. |
| street name | **vejnavn** | Laget `VEJNAVNE`. |
| name line | **navnelinje** | Adresseregistrets linje, hvor vejnavnet skal stå. |
| tree / tree group / wood | **træ** / **trægruppe** / **skov** | GeoDanmarks, set fra luften; kun markante træer. Laget `TRAEER`. |
| hedge | **hegn** | Også stakit og mur i GeoDanmarks betydning. Laget `HEGN`. |
| vegetation (legend group) | **BEPLANTNING** | Gruppen i signaturforklaringen. |
| Survey Point / Project Base Point / Internal Origin | uoversat | Revits navne. |
| shared coordinates | **delte koordinater** | |
| real-world coordinates, real coordinates | **virkelige koordinater** | Med "(ETRS89/UTM32)", hvor teksten står alene og systemet ikke er nævnt. Aldrig "rigtige koordinater". |
| georeference (fanen), Manual georeference | **Georeference**, **Manuel georeference** | Fanen i Indstillinger og fluebenet på den. |
| the project's origin | **projektets nulpunkt**, nulpunktet | Adressepunktet i hele meter, på Project Base Point. Brugerfladen siger "(adressepunktet, hele meter)". Laget `NULPUNKT`. |
| anchor (the point the site follows) | **punktet**, ankerpunktet | Survey Point, Project Base Point, Internal Origin eller de delte koordinater: det, grunden følger ved Opdater. |
| true north / project north | **geografisk nord** / projektnord | Visningens Orientation "True North" / "Project North" står på engelsk. |
| Work Direction | **Arbejdsretning** | knap i panelet Grund; Revits Rotate Project North |
| True / Project North | **True / Project North** | knap i panelet Grund; Revits egne ord |
| Layers (tab and button) | **Lag** | fanen i Indstillinger og knappen i panelet Grund |
| Rotate Project North, Orientation, View Template | (står på engelsk) | Revits egne navne |
| setback | **afstand til skel** | Byggeloven/BR18's ord. |
| address point | **adressepunkt** | Adresseregistrets eget ord er *adgangspunkt*; Jega siger adressepunkt, fordi det er adressens punkt. |
| neighbouring buildings / neighbours | **nabobygninger** / naboer | Comments på nabobygningerne: "Jega nabobygning". |
| house | **bygningen** | Både den eksisterende på grunden og den, der tegnes; ikke alle er huse. "Along the house" = langs bygningen. |
| floor plan / plan view / view | plantegning / planvisning / visning | |
| fall / slope | fald / hældning | |
| HIGH / LOW (på planen) | HØJ / LAV | |
| elevation cross | kotekryds | |
| label (på planen) | påskrift | |
| line style | linjestil | |
| masses (Generic Models) | volumen (Generic Models) | Nabobygningerne; aldrig "klodser". De har tag fra Danmarks Højdemodels overflade. |
| roof (of a neighbouring building) | **tag** | "Med højder og tag fra Danmarks Højdemodel". |
| could not form (a mass) | **kunne ikke danne** | Om en bygning, Revit afviser; ikke "ekstrudere". |
| building number (BBR) | **bygningsnummer** | BBR's nummer for bygningen på grunden; på situationsplanen i en lille nøgle, `BYGNINGSNUMRE (BBR)`, laget `BYGNINGSNR`; *Building 1* = **Bygning 1**. |
| cadastral number / ejerlav | **matrikelnummer** / **ejerlav** | Ejerlav bruges på begge sprog. En grund uden adresse skrives **matr. 225, Skagen Bygrunde**. |
| provisional parcel | **foreløbigt jordstykke** | Matriklens; en udstykning eller arealoverførsel er i gang. |
| property, BFE number | **ejendom**, **BFE-nr.** | Samlet fast ejendom. |
| local plan / subarea / local plan proposal | **lokalplan** / **delområde** / **lokalplanforslag** | Plandata.dk's ord. |
| municipal plan / municipal plan framework | **kommuneplan** / **kommuneplanramme** | |
| urban zone / summer house area / rural zone | **byzone** / **sommerhusområde** / **landzone** | Ingen zone i Plandata.dk: "sandsynligvis landzone". |
| plot ratio | **bebyggelsesprocent** | "Maks. bebyggelse: bebyggelsesprocent 80 % · højde 10 m · 3 etager". |
| building case | **byggesag** | BBR's; "Åbne byggesager". |
| drainage / water supply | **afløb** / **vand** | BBR's kodelister; linjen hedder "Afløb og vand". |
| ownership | **ejerforhold** | BBR's ejerforholdskode; aldrig navne. |
| the Planning Act | **planloven** | "Planlovens § 17" om lokalplanforslag. |
| indicative | vejledende | |
| survey / surveyor | opmåling / landinspektør | |
| service | tjeneste | |
| key (API key) / token | nøgle, API-nøgle / token | |
| ribbon | båndet | |
| log | **loggen**, `jega.log` | "Åbn loggen", "Detaljer i %APPDATA%\Jega\jega.log." |

### Beskederne efter hver kommando

| Engelsk | Dansk |
|---|---|
| receipt | meddelelse |
| Nothing was loaded | Intet blev hentet (fra nettet) / Intet blev indlæst (fra en fil) |
| Nothing was changed / refreshed | Intet blev ændret / opdateret |
| Revit stopped X and showed its reason in the warning just before this one | Revit stoppede X og viste årsagen i advarslen lige før denne |
| … then press Refresh | … og tryk så på Opdater |
| X again (et trin) | Kør X igen |
| please report it | så meld det gerne |
| Jega stopped unexpectedly (a failure no command foresaw) | Jega stoppede uventet |
| Open the folder / Open the log / Report a fault | Åbn mappen / Åbn loggen / Meld en fejl |
| the key was refused / Adressevælger refused the token | nøglen blev afvist / Adressevælger afviste tokenet |
| (recommended) | (anbefalet) |
| Cancel / Close / OK | Annullér / Luk / OK (bydeform med accent på knapper og i teksterne om dem; "Annulleret" om det, der skete) |

### Hente, indlæse, Undo

| Engelsk | Dansk |
|---|---|
| fetch, load (from address) | **hente** (fra nettet) |
| load (a file, a family, a type) | **indlæse** |
| store / keep in the model, save | gemme |
| clear (Jega's data in the model) | **rydde** ("Ryd valgte…", "Ryd alle…", "Ryddet: …") |
| One Undo. | Fortrydes i ét trin. |
| Undo (Revits knap) | Undo |
| Undo-navne | "Jega: " + knappens danske navn, fx "Jega: Hent fra adresse" |

## 2. Knapper og paneler

Store knapper har et linjeskift, som i den engelske.

| Engelsk | Dansk |
|---|---|
| Panel: Site / Model / Terrain Elevations / Jega | **Grund** / **Model** / **Terrænkoter** / **Jega** |
| Load from Address | **Hent fra adresse** |
| Load Terrain CSV File | **Indlæs terræn fra CSV** |
| Refresh | **Opdater** |
| Layers | **Lag** |
| Work Direction | **Arbejdsretning** |
| True / Project North | **True / Project North** |
| Generate Terrain | **Opret terræn** |
| Draw Lot Boundary | **Tegn grund** (den tegner grunden; teksterne om, hvad den følger, siger "skellet") |
| Context Buildings | **Nabobygninger** |
| Plandata | **Plandata** (samme navn på begge sprog; i koden `SiteFacts`, i kommentarerne og ARCHITECTURE "Grunden") |
| Terrain Line | **Terrænlinje** |
| Settings | **Indstillinger** |
| Export | **Eksportér** |
| About | **Om Jega** |

### Plandata-vinduet

| Engelsk | Dansk |
|---|---|
| Summary | **Resumé** |
| NB / Info (the groups) | **OBS** / **Info** (Info er én gruppe: noter at tjekke og godt at vide) |
| Links / Details | Links / **Detaljer** |
| Municipality / Zone / Local plan / Municipal plan framework / Max. building | Kommune / Zone / **Lokalplan** / **Kommuneplanramme** / **Maks. bebyggelse** (linjerne i Resumé) |
| Lot / Buildings / Drainage and water / Ownership / Building cases | Grund / Bygninger / Afløb og vand / Ejerforhold / Byggesager |
| Plans / Lot and property / Open building cases / Roofs and terrain / Existing drawings | Planer / **Grund og ejendom** / Åbne byggesager / Tag og terræn / Eksisterende tegninger (de foldede afsnit) |
| Proposals and guidelines | Forslag og retningslinjer |
| Copy / Fetch Again | **Kopiér** / **Hent igen** |
| the lot's facts (Plandata.dk, BBR and Matriklen) | **grundens oplysninger** (Plandata.dk, BBR og Matriklen) |
| Indicative: check in the sources; the plan's PDF is what counts. | Vejledende: tjek i kilderne; planens pdf gælder. |

## 3. Indstillinger og dialoger

Core's `Options_*` begynder med feltets danske navn fra denne tabel: omdøb et felt, omdøb begge.

| Engelsk | Dansk |
|---|---|
| Georeference / Elevations (±0.00) / Site plan & terrain / Layers / Jega | **Georeference** / **Koter (±0,00)** / **Situationsplan og terræn** / **Lag** / **Jega** |
| On this PC / Jega in the model (the Jega tab) | **På denne pc** / **Jega i modellen** |
| Clear selected… / Clear all… | **Ryd valgte…** / **Ryd alle…** |
| Advanced | Avanceret |
| Manual georeference / Placed at (in Revit) | Manuel georeference / Placeres ved (i Revit) |
| Absolute / Relative elevations | Absolutte koter / Relative koter |
| Floor elevation (±0.00) | Gulvkote (±0,00) |
| Use the ground elevation along the house | Brug terrænkoten langs bygningen |
| Terrain point on a level | Terrænpunkt på et af dine niveauer (feltet); "Terrænpunkt på et niveau" i meddelelserne |
| Terrain lines / Offset / Elevation cross size / Label text size | Terrænlinjer / Offset / Størrelse på kotekryds / Tekststørrelse |
| Margin around the lot / Setback from boundary | Margen om grunden / Afstand til skel |
| Thickness / Terrain point for the Terrain level | Tykkelse / Terrænpunkt for niveauet Terrain |
| Import the site plan / Plan / The active view / (deleted level) | Importér situationsplanen / Plan / Den aktive visning / (slettet niveau) |
| Only in that plan / The paper lies straight | Kun i den plan / Papiret står lige |
| Highest along the house | Højeste langs bygningen |
| Point spacing inside the lot / along the lot boundary | Punktafstand inde på grunden / langs skel |
| Most points in the Toposolid | Højst punkter i Toposolid'en |
| Only buildings over (roof heights) | Kun bygninger over (feltet); "Tagkoter kun på bygninger over" i meddelelserne |
| Include the buildings on the lot | Medtag bygningerne på grunden |
| Datafordeler API key / Adressevælger token | Datafordeler-API-nøgle / Adressevælger-token |
| The project has shared coordinates already | Projektet har allerede delte koordinater |
| Keep the project's coordinates / Give the project the address's coordinates (ETRS89/UTM32) | Behold projektets koordinater / Giv projektet adressens koordinater (ETRS89/UTM32) |
| Keep the project's origin / Move the project's origin to the new address | Behold projektets nulpunkt / Flyt projektets nulpunkt til den nye adresse |
| off / on (i noter) | slået fra / slået til |

## 4. Uoversat

**Revits egne navne:** Survey Point, Project Base Point, Internal Origin, Toposolid, Generic Models, Filled Region,
Properties, Edit Type, Edit Sketch, Edit Boundary, Detail Line, Insert > Import CAD, Origin to Origin, Comments, Text
Size, Size, Undo, Rotate Project North, Align Selected Line or Plane, Orientation, True North, Project North, Reload
Latest; filnavne og stier; Shift (i Shift+klik); HTTP, GeoTIFF, JSON, DXF, CSV, API.

**Navne i modellen fra `Config`** (`Settings/Config.cs` i Jega.Core), som teksterne nævner i anførselstegn, så
brugeren finder dem: "Jega Line", "Jega Line (elevations only)", "Jega Cross", "Jega Terrain", "Jega Lot Boundary",
niveauet "Terrain", "Jega Edge", "Jega 2mm". Sprogene "Dansk" og "English" står hver på sit eget sprog.

**Egennavne og standarder:** Datafordeleren, Adressevælger, Danmarks Adresseregister, Matriklen, GeoDanmark, Danmarks
Højdemodel, Klimadatastyrelsen, Geodatastyrelsen, Plandata.dk, Plan- og Landdistriktsstyrelsen, Bygnings- og
Boligregistret (BBR), DVR90, ETRS89/UTM32, EPSG:25832, System 34, GPL-3.0, Jega. På engelsk skrives Plan- og
Landdistriktsstyrelsen "the Danish Agency for Planning and Rural Affairs" og BBR "the Building and Housing Register
(BBR)"; de andre står på dansk.

**BBR's kodelister** (afløb, vand, anvendelse, ejerforhold …) er BBR's egne danske ord og står i `Site/BbrCodes.cs`, ikke
i resx; på engelsk vises det danske ord med koden.

## 5. Tal

- Pladsholdere formateres af Jega efter sproget (komma på dansk). Tal skrevet direkte i teksten får dansk komma:
  "±0,1 m", "0,5 til 10 mm". En kote lige under 0 skrives "0,00", aldrig "-0,00".
- "to" i intervaller = "til": "10 til 5000 mm". Tusindtal uden punktum, som i den engelske (5000, 10000).
- Undtagelse: `Grid_NotNumbers` siger, at CSV-filen bruger '.' som decimaltegn. Det er filformatet.

## 6. I koden

Koden er på engelsk; to ord betyder to ting, så de står her:

- **Sheet:** Plandata-arket (`SiteSheet`, `SiteSheetBuilder`, mappen `Site/Sheet/`) og situationsplanens papir med
  ramme, signatur og målestok (`SheetLayout`, `SiteplanDxf.Sheet.cs`). Det første er et vindue, det andet en del af
  DXF'en.
- **Site:** grunden med alt, Jega har om den (`SiteContext`, `SiteHub`, `SiteFetcher`), men `SiteFacts` er
  Plandata-vinduets oplysninger, og panelet "Site" er Grund.
