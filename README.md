# Jega

**Fra en dansk adresse til situationsplan, terræn og plandata i Revit på et øjeblik.**

*[English version](README.en.md)*

Jega er et gratis Revit-plugin med åben kildekode til den danske byggebranche. Du skriver en adresse. Jega henter
grunden, naboerne, bygningerne, vejkanterne og terrænet fra Danmarks åbne data (Matriklen, Danmarks Højdemodel,
GeoDanmark, Danmarks Adresseregister, BBR og Plandata.dk) og lægger det ind i din model: situationsplanen som DXF i
planen, terrænet som en Toposolid på grunden, nabobygningerne som 3D-volumener med tag, og projektet georefereret i
rigtige koordinater. Ingen server, ingen konto hos Jega, intet abonnement: Jega taler direkte med de offentlige
tjenester med din egen gratis nøgle.

> **Version 1.0.0** til Revit 2025, 2026 og 2027 på Windows. Kræver en gratis nøgle fra Datafordeleren (se
> [vejledningen](docs/vejledning.da.md)). Jega virker, men er nyt. Meld gerne fejl og idéer (se
> [Meld en fejl](#meld-en-fejl)).

**[Hent Jega (Jega-setup.exe)](https://github.com/AskandarS/Jega/releases/latest/download/Jega-setup.exe)** · Hele
vejledningen: [docs/vejledning.da.md](docs/vejledning.da.md)

https://github.com/user-attachments/assets/432afff4-4503-4ec8-adce-2772e753ddb9

## Hvad Jega gør

- **Situationsplanen** som DXF i din planvisning (eller på det niveau, du vælger under **Indstillinger > Situationsplan
  og terræn**): grunden med skelmål, nabogrunde og matrikelnumre, bygninger, vej- og
  stikanter, vand, træer og hegn, brønddæksler og riste, vejnavne, afstand til skel, koter, tagkoter, nordpil,
  målestok, signaturforklaring og noter, hver slags på sit eget lag. Husnumrene er slået fra som standard; slå dem til
  under **Lag**. Nederst til højre en miniature af de nummererede bygninger med **bygningsnumrene fra BBR** og
  målestokken, i hver sin boks (får under halvdelen af numrene plads: kun en note).
- **Plandata** (nyt): et vindue med det, de offentlige registre siger om grunden. Øverst **Resumé** med kommune, zone,
  lokalplan, kommuneplanramme, maks. bebyggelse, grund, bygninger, afløb og vand, byggeret (vejledende), ejerforhold og byggesager; så
  bemærkningerne under *OBS* og *Info*; detaljerne kan foldes ud. **Kopiér** giver det hele som
  tekst. Kilder: Plandata.dk, BBR og Matriklen.
- **Grunde uden adresse** (nyt): søg på matrikelnummer og ejerlav i adressefeltet, fx `225 Skagen Bygrunde`.
- **Terrænet** fra Danmarks Højdemodel, en **Toposolid** på grunden, **grunden** som Filled Region og
  **terrænlinjer** med koter, fald og HØJ / LAV, der følger med, når du retter linjen.
- **Nabobygningerne** som volumen (Generic Models, mesh) med højder og **tagform fra højdemodellens overflade (DSM)**
  (nyt).
- **Virkelige koordinater** (ETRS89/UTM32) og **eksport** af situationsplanen (DXF) og terrænet (CSV).

Sådan løber dataene: Jega henter én gang, direkte fra de offentlige tjenester, og gemmer det hentede i modellen.

```mermaid
flowchart LR
  A["Adresse eller matrikel"] --> J["Jega i Revit"]
  subgraph K["Danmarks åbne data"]
    M["Matriklen"]
    H["Danmarks Højdemodel"]
    G["GeoDanmark"]
    D["Danmarks Adresseregister"]
    B["BBR"]
    P["Plandata.dk"]
  end
  K --> J
  J --> S["Situationsplanen (DXF)"]
  J --> T["Terrænet (Toposolid)<br/>og terrænlinjer"]
  J --> N["Nabobygninger med tag"]
  J --> PD["Plandata-vinduet"]
  J --> GM["Gemt i modellen:<br/>Opdater og Eksportér uden net"]
```

**Det gør Jega ikke:** Jega er ikke en opmåling, og alt er vejledende. Jega tegner ikke den eksisterende bygning som
model, og Toposolid'en dækker kun grunden. Servitutter, landzonetilladelser og en egentlig byggeretsvurdering er ikke
med: byggeretten er et algoritmisk opslag i BBR, Matriklen og Plandata.dk og kun vejledning; den er ikke en
byggeretsvurdering, det afgør kommunen. Jega ved ikke,
hvad der er under et brønddæksel: ledningsoplysninger indhentes i LER før gravearbejde (LER-loven § 7). Kun danske
adresser, kun fuld Revit på Windows (Revit LT kan ikke køre plugins).

## Det skal du bruge

- **Autodesk Revit 2025, 2026 eller 2027** (fuld Revit) på **Windows x64**. Installeren lægger Jega i dem alle;
  Revit 2025 og 2026 bruger de samme filer, Revit 2027 sine egne.
- **En gratis API-nøgle til Datafordeleren.** På [datafordeler.dk](https://datafordeler.dk): **Log på Datafordeleren >
  Datafordeler Administration** (første gang: **Opret Bruger**), så **IT-systemer > Opret > API-Keys > Opret**. Kopiér
  nøglen med det samme: den vises kun én gang og kan være op til 15 minutter om at virke. Nøglen er din egen; du er
  selv ansvarlig for at overholde Datafordelerens vilkår. Trin for trin i [vejledningen](docs/vejledning.da.md#nøglen).
- **Internet** til Datafordeleren, Adressevælger og Plandata.dk over HTTPS (se [Data og privatliv](#data-og-privatliv)).

## Installation

1. Hent **[Jega-setup.exe](https://github.com/AskandarS/Jega/releases/latest/download/Jega-setup.exe)** (altid den
   nyeste; tidligere udgaver under [Releases](https://github.com/AskandarS/Jega/releases)). Advarer browseren om, at
   filen "downloades sjældent", så vælg at beholde den (i Edge: højreklik > **Behold**).
2. Luk Revit, og kør filen. Jega er ikke signeret endnu, så Windows siger måske "Windows beskyttede din pc": klik
   **Flere oplysninger** og så **Kør alligevel**.
3. Følg installeren. Den spørger først, hvem Jega skal installeres for:
   - **Kun denne bruger** (valgt på forhånd): ingen administratorrettigheder, i
     `%APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle`.
   - **Alle brugere på computeren**: kræver administrator, i `%ProgramData%\Autodesk\ApplicationPlugins\Jega.bundle`
     og, til Revit 2027, i `%ProgramFiles%\Autodesk\ApplicationPlugins\Jega 2027.bundle` (Revit 2027 leder kun dér
     efter add-ins for alle brugere). Til it-udrulning: `Jega-setup.exe /ALLUSERS /VERYSILENT /SUPPRESSMSGBOXES`.

   Revit finder Jega selv, uanset valget. Jega må kun være installeret på én af de to måder: installeren tilbyder at
   fjerne din egen kopi, når du vælger alle brugere, og stopper med en besked, hvis Jega allerede er installeret for
   alle. Ved it-udrulning: fjern først brugernes egne kopier (`%APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle`),
   for installeren ser kun sin egen brugers.
4. Start Revit. Ved **Security - Unsigned Add-In** vælger du **Always Load**; Revit spørger kun første gang. Fanen
   **Jega** står nu i båndet.

**Ny version:** kør den nye installer oven på den gamle. Er Revit åben, beder den dig lukke den og trykke **Forsøg
igen**.

**Afinstallation:** luk Revit, og vælg **Jega 1.0.0 (Revit)** under Windows' **Indstillinger > Apps >
Installerede apps > Afinstaller**. Det fjerner `Jega.bundle` fra den mappe, Jega blev installeret i (for alle
brugere også `Jega 2027.bundle`). Din nøgle, loggen og kotekrydsets familie bliver i `%APPDATA%\Jega`; slet selv den
mappe (og `%LOCALAPPDATA%\Jega`, hvis den findes), hvis de også skal væk. Det, Jega har lavet, bliver i modellerne som almindelige Revit-elementer og åbner uden Jega.
Vil du have Jegas data ud af en model først: **Indstillinger > Jega > Jega i modellen**.

## Kom i gang

1. **Åbn et projekt**, og tryk **Indstillinger** i fanen Jega. Sæt nøglen ind på fanen **Jega** under **På denne pc**,
   tryk **Test** (tre linjer med OK), og tryk **OK**.
2. **Åbn en plantegning**, og tryk **Hent fra adresse**. Skriv adressen (fx `Skolegade 1, 7100 Vejle`) eller et
   matrikelnummer og ejerlav, vælg forslaget, og tryk **Hent**. Situationsplanen, terrænet, nabobygningerne og
   grundens oplysninger kommer ind, og projektet får virkelige koordinater. Det fortrydes i ét trin.
3. **Tryk Plandata** for at se, hvad registrene siger om grunden. Vinduet læser det, Hent fra adresse har gemt i
   modellen.
4. **Tegn huset på grunden**, og brug efter behov **Opret terræn**, **Terrænlinje**, **Nabobygninger** og
   **Eksportér**. Grunden følger projektets delte koordinater (med Manuel georeference det punkt, du har valgt:
   Project Base Point, Survey Point eller Internal Origin): ændrer du koordinaterne eller geografisk nord (eller, med
   Manuel georeference, flytter du punktet), så tryk **Opdater**, og situationsplanen, terrænet og koterne følger med. Situationsplanen er kun en
   tegning: flytter du den i hånden, lægger Opdater den tilbage og siger det.

Trin for trin, båndet, indstillingerne, koter og georeference: [docs/vejledning.da.md](docs/vejledning.da.md).

## Opgradering fra 0.9.0-beta.1

Kør den nye installer, og kør så **Hent fra adresse** igen med samme adresse i de projekter, du arbejder videre i.
Først da får projektet Plandata-oplysningerne og bygningsnumrene på situationsplanen. Indtil da siger **Plandata**
"Projektet har ingen grundoplysninger endnu", og nabobygningerne står flade, til du henter igen (eller
**Shift+klikker** på **Nabobygninger**).

## Data og privatliv

Jega henter fra **Datafordeleren** (Matriklen, GeoDanmark, Danmarks Højdemodel, Danmarks Adresseregister og BBR) med
din nøgle, fra **Adressevælger** (adressesøgningen) og fra **Plandata.dk** (planerne, uden nøgle). Det, du skriver i
adressefeltet, og et område omkring grunden sendes til de tjenester; intet andet sted hen, og Jega sender ingen
brugsdata. Linket **Kort** i Plandata-vinduet åbner Google Maps og sender adressen til Google, men kun når du klikker
på det. Nøglen ligger krypteret på din pc, aldrig i projektfilen.

**Alt er vejledende: tjek i kilderne; planens pdf gælder.** Koterne er gode til ca. ±0,1 m, og skellene er
matrikelkortets. Jega er ikke tilknyttet Plandata.dk eller styrelserne. Kilder, vilkår, kreditering og hvad der
gemmes hvor: [DATA.md](DATA.md) og [vejledningen](docs/vejledning.da.md#privatliv).

## Kendte begrænsninger

- Planerne slås op i ét punkt på grunden: en lokalplan, der kun dækker en del af grunden, kan mangle.
- Plandata.dk's zonekort har huller: en grund uden zone står som "sandsynligvis landzone". Tjek zonen hos kommunen.
- Servitutter, landzonetilladelser og en egentlig byggeretsvurdering er ikke med; byggeretten i Plandata er et
  algoritmisk opslag og kun vejledning (planens bebyggelsesprocent mod det, BBR siger er bygget); det afgør kommunen.
- Har grunden flere jordstykker (BBR regner dem som én), dækker situationsplanens grund, terrænet og Toposolid'en kun
  adressens eget jordstykke; byggeretten i Plandata regner med dem alle.
- Nabobygningernes tage fra højdemodellen er vejledende: et træ eller en skorsten over taget læses som tag.
- Revit 2024 og ældre kan ikke indlæse Jega.
- Jega er ikke signeret endnu, så Windows og Revit spørger ved installationen og første start.

Hele listen står i [vejledningen](docs/vejledning.da.md#kendte-begrænsninger).

## Meld en fejl

Meld fejl og idéer under [Issues](https://github.com/AskandarS/Jega/issues). **Issues er offentlige:** skriv aldrig en
klients adresse, og skjul adresser, koordinater og filnavne på skærmbilleder. Vis gerne fejlen med en offentlig
adresse, fx Skagens Museum, Brøndumsvej 4, 9990 Skagen. Skriv Jegas version (**Om Jega**, nederst) og Revits, hvad du
gjorde og så, og vedhæft `jega.log` (**Indstillinger > Jega > Åbn mappen**, eller `%APPDATA%\Jega`; se den igennem
først: den har de adresser, du har hentet, og deres koordinater). Send aldrig din nøgle eller `settings.json`. Mere i [vejledningen](docs/vejledning.da.md#meld-en-fejl).

Nye udgaver: [Releases](https://github.com/AskandarS/Jega/releases) (**Watch > Custom > Releases** giver besked).

## For udviklere

**Jega.Core** er et selvstændigt .NET 8-bibliotek uden Revit: adressesøgningen, hentningen fra Datafordeleren og
Plandata.dk, terrænet, tagene, Plandata-arket og situationsplanen som DXF, dækket af tests, der kører uden nøgle og
uden net. Det kan bruges i andre programmer, fx et plugin til Archicad eller en webside; Jega.Revit er kun det
lag, der lægger det ind i Revit. GPLv3 gælder også dér: [NOTICE](NOTICE)'s undtagelse handler kun om Revits API.
API'et er ikke lovet stabilt i 1.0, og der er ingen NuGet-pakke endnu. Bidrag og porte er velkomne.

- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md): hvordan Jega er bygget, hvor tingene bor, og hvad der ikke må gå i
  stykker
- [docs/ADD-A-FIELD.md](docs/ADD-A-FIELD.md): sådan tilføjer du et felt fra Datafordelerens GraphQL til Plandata
- [CONTRIBUTING.md](CONTRIBUTING.md): byg, test og bidrag

## Mere

- [Vejledning](docs/vejledning.da.md) (trin for trin, båndet, indstillinger, koordinater, BIM-ansvarlige)
- [DATA.md](DATA.md) (kilder, vilkår, kreditering) · [CHANGELOG.md](CHANGELOG.md) (ændringer)
- [CONTRIBUTING.md](CONTRIBUTING.md) (byg selv og bidrag) · [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) ·
  [docs/GLOSSARY.da.md](docs/GLOSSARY.da.md)

## Licens

Jega er fri software under **GNU General Public License, version 3** (se [LICENSE](LICENSE)). Den leveres **uden
garanti**. [NOTICE](NOTICE) giver desuden lov til at videregive den sammen med Revit og Revits API.

Autodesk og Revit er varemærker tilhørende Autodesk, Inc. Jega er ikke tilknyttet eller godkendt af Autodesk.

Lavet af Shamer Askandar. Udarbejdet med AI-assistance.
