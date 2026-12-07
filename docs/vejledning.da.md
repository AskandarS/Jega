# Jega: vejledning

*[English version](guide.en.md) · [Forsiden](../README.md)*

Vejledningen til Jega 1.0.0. Installation og det korte overblik står på [forsiden](../README.md).

- [Nøglen](#nøglen)
- [Installation og afinstallation](#installation-og-afinstallation)
- [Trin for trin](#trin-for-trin)
- [Plandata](#plandata)
- [Situationsplanen](#situationsplanen)
- [Nabobygningerne](#nabobygningerne)
- [Båndet](#båndet)
- [Indstillinger](#indstillinger) ([Sprog](#sprog), [Koter](#koter), [Georeference](#georeference),
  [Koordinaterne i projektet](#koordinaterne-i-projektet))
- [Data og kreditering](#data-og-kreditering)
- [Privatliv](#privatliv)
- [Kendte begrænsninger](#kendte-begrænsninger)
- [Meld en fejl](#meld-en-fejl)
- [For BIM-ansvarlige](#for-bim-ansvarlige)

## Nøglen

Jega henter med din egen gratis API-nøgle til Datafordeleren.

1. Opret en bruger på [datafordeler.dk](https://datafordeler.dk): **Log på Datafordeleren > Datafordeler
   Administration**, log ind med e-mail eller MitID (første gang: **Opret Bruger**).
2. Lav en API-nøgle til din bruger: **IT-systemer > Opret > API-Keys > Opret**. Nøglen vises kun én gang, så kopiér den
   med det samme. Der kan gå op til 15 minutter, før en ny nøgle virker.
3. I Jega står linket **Hent en nøgle på datafordeler.dk** under **Indstillinger > Jega > På denne pc**.

https://github.com/user-attachments/assets/06826247-5b5b-4243-8e1c-1eeed88d9d4e

Nøglen er din egen og knyttet til din bruger hos Datafordeleren. Du er selv ansvarlig for den og for at overholde
Datafordelerens vilkår; om én nøgle må deles på kontoret, afgør vilkårene, ikke Jega.

Jega kræver **Autodesk Revit 2025, 2026 eller 2027** (fuld Revit) på Windows x64. Installeren lægger Jega i dem alle;
Revit 2025 og 2026 bruger de samme filer, Revit 2027 sine egne.

## Installation og afinstallation

1. Hent [`Jega-setup.exe`](https://github.com/AskandarS/Jega/releases/latest/download/Jega-setup.exe). Linket giver
   altid den nyeste udgave; versionen står i filens egenskaber og under
   [Releases](https://github.com/AskandarS/Jega/releases). Filen er ny og hentet af få endnu, så browseren advarer
   måske: "Jega-setup.exe downloades sjældent". Vælg at beholde filen (i Edge: højreklik på filen > **Behold**).
2. Luk Revit.
3. Kør filen. Jega er ikke signeret endnu, så Windows siger måske "Windows beskyttede din pc". Klik på
   **Flere oplysninger** og så **Kør alligevel**.
4. Følg installeren. Den spørger først, hvem Jega skal installeres for:
   - **Kun denne bruger** (valgt på forhånd): ingen administratorrettigheder, i
     `%APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle`.
   - **Alle brugere på computeren**: kræver administrator, i `%ProgramData%\Autodesk\ApplicationPlugins\Jega.bundle`
     og, til Revit 2027, i `%ProgramFiles%\Autodesk\ApplicationPlugins\Jega 2027.bundle` (Revit 2027 leder kun dér
     efter add-ins for alle brugere). Til it-udrulning: `Jega-setup.exe /ALLUSERS /VERYSILENT /SUPPRESSMSGBOXES`.

   Revit finder Jega selv, uanset valget. Jega må kun være installeret på én af de to måder: installeren tilbyder at
   fjerne din egen kopi, når du vælger alle brugere, og stopper med en besked, hvis Jega allerede er installeret for
   alle. Ved it-udrulning: fjern først brugernes egne kopier (`%APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle`),
   for installeren ser kun sin egen brugers.
5. Start Revit. Revit viser **Security - Unsigned Add-In** ("The publisher of this add-in could not be verified"),
   fordi Jega ikke er signeret endnu. Vælg **Always Load**; Revit spørger kun første gang.
6. Fanen **Jega** står nu i båndet.

**Ny version:** kør den nye installer. Den lægges oven på den gamle uden at afinstallere først. Er Revit åben, beder
installeren dig lukke den og trykke **Forsøg igen**. Kommer du fra 0.9.0-beta.1, så kør **Hent fra adresse** igen
(samme adresse) for at få Plandata-oplysningerne, bygningsnumrene og nabobygningernes tage med; indtil da siger
**Plandata** "Projektet har ingen grundoplysninger endnu".

**Afinstallation:**

1. Luk Revit.
2. Åbn Windows' **Indstillinger > Apps > Installerede apps**, find **Jega 1.0.0 (Revit)**, og vælg
   **Afinstaller**.

Afinstallationen fjerner `Jega.bundle` fra den mappe, Jega blev installeret i (for alle brugere også
`Jega 2027.bundle`). Din nøgle bliver, så du ikke skal indtaste den igen, hvis du installerer Jega igen. Den ligger i mappen `%APPDATA%\Jega` sammen med loggen og
kotekrydsets familie. Vil du også fjerne dem, så skriv `%APPDATA%\Jega` i Stifinderens adresselinje, tryk Enter, og
slet mappen. Slet også `%LOCALAPPDATA%\Jega` (den mappe, du sidst indlæste en terræn-CSV fra), hvis den findes.

Det, Jega har lavet, bliver i modellerne som almindelige Revit-elementer. De åbner uden Jega og uden advarsel.
Terrænlinjernes koter følger bare ikke længere med. Vil du have Jegas data ud af en model først, så brug
**Indstillinger > Jega > Jega i modellen** (se [For BIM-ansvarlige](#for-bim-ansvarlige)).

## Trin for trin

### 1. Åbn et projekt

Åbn et projekt, eller opret et nyt fra din skabelon. Jegas knapper er grå, indtil et projekt er åbent.

### 2. Første gang: din nøgle

Tryk **Indstillinger** i fanen Jega, og gå til fanen **Jega**. Sæt nøglen ind i **Datafordeler-API-nøgle** under
**På denne pc**, og tryk **Test**. Tre linjer med OK betyder, at kortdata, terræn og adresser svarer. Tryk **OK**.

Glemmer du det, spørger **Hent fra adresse** efter nøglen og fortsætter, når den er gemt.

### 3. Hent fra adresse

Åbn en plantegning (Floor Plan eller Site Plan), og tryk **Hent fra adresse**. Skriv adressen, fx Vejle Rådhus,
`Skolegade 1, 7100 Vejle`. Vælg forslaget, og tryk **Hent** (eller Enter). Jega henter i baggrunden; **Annullér**
stopper, uden at noget lægges ind. I det sidste trin, når grunden og terrænet er hentet, springer **Annullér** kun
grundens oplysninger over: resten lægges ind.

Fluebenet **Georeferér projektet til adressen (virkelige koordinater, ETRS89/UTM32)** over **Hent** er slået til fra
start. Slå det fra for **Manuel georeference** (se [Georeference](#georeference)). Står grunden allerede, er fluebenet
låst: skift det under Indstillinger > Georeference.

**En grund uden adresse** (fx en tom byggegrund) finder du i samme felt med matrikelnummer og ejerlav, fx
`225 Skagen Bygrunde`. Feltets tekst nævner det ikke, men forslagene kommer, mens du skriver. Jega bruger så et punkt
på grunden i stedet for adressepunktet.

Situationsplanen og terrænet kommer ind. Nabobygningerne hentes som regel med og gemmes i modellen; du viser dem med
**Nabobygninger**. Grundens oplysninger fra Plandata.dk, BBR og Matriklen hentes også og gemmes i modellen, så
**Plandata** åbner uden at hente (se [Plandata](#plandata)).

Projektet får virkelige koordinater (ETRS89/UTM32). Projektets nulpunkt placeres på Project Base Point
(adressepunktet, hele meter), så koordinaterne er runde tal. Geografisk nord følger koordinaterne. Det hele fortrydes i
ét trin.

- Er grunden over ca. 160 m, spørger Jega først, hvor fint terrænnettet skal være.
- Har projektet allerede koordinater, spørger Jega først (se [Georeference](#georeference)).
- Svarer Adressevælger ikke, svarer den med en serverfejl, eller afviser den tokenet, søger Jega i stedet i Danmarks
  Adresseregister på Datafordeleren med din nøgle og siger det under feltet, fx "Adressevælger kunne ikke bruges (400,
  ukendt token); søger nu via Datafordeleren." Den søgning tåler ikke stavefejl, så skriv vej, nummer og by.
- Kan naboskel, bygninger, veje, vand, træer og hegn, brønddæksler og riste, vejnavne og husnumre, BBR's
  bygningsnumre eller højdemodellens overflade (tagkoter og nabobygninger) ikke hentes, kommer situationsplanen uden
  dem, og meddelelsen siger det. Kun grunden og terrænet er nødvendige. Hent igen senere.

Grunden er det jordstykke (matrikelnummer), adressepunktet ligger i. Består ejendommen af flere jordstykker, hentes
kun det ene; de andre står som nabogrunde på situationsplanen.

### 4. Få huset til at passe

Situationsplanen er placeret efter de virkelige koordinater og skal ikke drejes. Tegn huset på grunden. Er huset
tegnet før, så flyt det hen på grunden med Revits Move og Rotate.

Vil du arbejde lige efter huset, så tryk **Arbejdsretning**. Det er Revits Rotate Project North: vælg
**Align Selected Line or Plane**, og klik på en af husets vægge, linjer eller flader. Hele modellen drejer samlet;
koordinaterne og geografisk nord bliver. Når drejningen er færdig, kører Jega selv **Opdater** (sin egen Undo-post).

Situationsplanen tegnes for den visning, den står i: i Project North ligger kortet (grund, bygninger, veje og det
øvrige indhold) drejet som modellen, i True North nord-op. Rammen, titlen, noterne og signaturen står lige i begge, og
nordpilen peger mod nord med N'et opret. Ligger kortet drejet, siger en note på tegningen hvor mange grader. Jegas
**True / Project North** tegner den igen med det samme. Efter **Arbejdsretning** tegner Jegas **Opdater** den igen på
samme sted, og meddelelsen siger "Situationsplanen er tegnet igen efter visningens nord: ramme og tekster lige,
stregerne drejet med modellen."; koterne, grunden og Toposolid'en følger som før. Skifter du visningens orientering i
Revits egenskaber, retter næste Jega-knap den op (Opdater kører først). Er planen importeret i alle visninger (**Kun i
den plan** slået fra), kan den kun stå lige i én slags visning ad gangen; den tegnes for den planvisning, den tegnes
igen i (det valgte niveaus, eller uden niveau den, du står i, når den er på planens niveau). **Eksportér** skriver altid nord-op. Vil du hellere have, at hele planen drejer som én, papiret med,
så slå **Papiret står lige** fra under Indstillinger > **Situationsplan og terræn**.

Arbejdsretning virker kun i en planvisning, der står i Project North. Skift med **True / Project North**.

**Situationsplanen er kun en tegning.** Grunden følger sine koordinater (eller, med Manuel georeference, sit punkt), ikke
importen. Flytter eller drejer du situationsplanen i hånden, lægger **Opdater** den tilbage og siger det; sletter eller
exploder du den, mister du intet, og Opdater tilbyder at tegne den igen.

### 5. Opdater

Tryk **Opdater**. Alt følger med: grunden, terrænlinjernes koter, nabobygningerne (hvis de vises) og Toposolid'en (hvis
den er oprettet). En grund, du har tegnet med **Tegn grund**, følger også med; har du rettet den i hånden, lader
Opdater den være og beder dig tegne den igen. Det fortrydes i ét trin. Er grunden flyttet med sit punkt, siger
meddelelsen, hvor langt og hvor meget den er drejet ("Grunden følger Survey Point: flyttet 21,77 m, drejet 0,0°").

Jegas andre knapper kører selv Opdater først, hvis grundens punkt, geografisk nord eller situationsplanen er flyttet
eller drejet siden sidst. Er situationsplanen slettet, tilbyder Opdater at tegne den igen ud fra det, modellen har
gemt.

### 6. Opret terræn

Tryk **Opret terræn**. Jega opretter en Toposolid på grunden, afgrænset af skellet og formet efter terrænet.
Toposolid'en placeres på sit eget niveau, "Terrain", som standard i terrænets laveste punkt. Et andet punkt vælger du i
Indstillinger > **Situationsplan og terræn** > **Terrænpunkt for niveauet Terrain**. På en stor grund regner Jega
punkterne i baggrunden; efter et øjeblik viser et vindue, hvor langt den er, med **Annullér**.

Toposolid'en får sin egen type, "Jega Terrain", kopieret fra modellens Toposolid-type. Har skabelonen ingen
Toposolid-type, siger Jega det; hent en med Manage > Transfer Project Standards.

Har du ændret Toposolid'en i hånden, spørger Jega, før den laves om; flytter grunden sig bare, flyttes en Toposolid,
du har rettet i hånden, med i stedet for at blive lavet om. En kopi, du laver af den, er din: Jega rører den ikke.

Toposolid'en får ikke alle højdemodellens punkter: **Jega tynder punkterne ud, så kanten holder 10 mm og fladen inde på
grunden 25 mm.** Langs skellet udelades et punkt kun, når kanten uden det stadig ligger højst 10 mm fra terrænet, altså
på stykker, hvor terrænet går lige; alle knæk bliver. Inde på grunden regner Jega med alle højdemodellens punkter (hver
0,4 m) og lægger punkterne der, hvor fladen ellers ville ligge længst fra terrænet, til alle udeladte punkter ligger
højst 25 mm fra den, målt mod Jegas egne trekanter mellem de sendte punkter. Højdemodellen er selv ujævn på cm-niveau,
så mere præcist end 25 mm gengiver mest støj. Jega gør det, fordi Revit er længe om en
Toposolid med mange punkter, og fordi Revit selv tynder en kant med mange punkter ud, og så kan den afvige meget mere.
Bagefter måler Jega alle kantpunkterne, også de udeladte: meddelelsen siger, hvor mange der er målt, og den største
afvigelse. En Toposolid fra en tidligere version af Jega laves om én gang; hænger der koter eller tags på den, spørger
Jega først.

En Toposolid får højst 20.000 punkter (kanten sendes altid hel), så Revit ikke bliver for længe om den. Over ca. 2 ha rækker de ikke altid til
25 mm. Så er de lagt, hvor terrænet ellers var længst væk, og meddelelsen siger, hvor langt det udeladte så højst
ligger fra Toposolid'en. Revit 2025 beholder kun ca. 10.000 punkter, når den opretter en Toposolid, og smider
kantpunkter væk for at nå dertil. Derfor opretter Jega den med højst 9.000, kantpunkterne først, og lægger resten på
bagefter. Vil Revit ikke tage resten, beholder Jega Toposolid'en uden dem (grovere), og meddelelsen siger det. Næste
**Opret terræn** eller **Opdater** laver den så om, også selvom intet er ændret, og siger hvorfor.

### 7. Terrænlinje

Tryk **Terrænlinje** i en planvisning, og tegn en linje langs huset. Revits Detail Line starter i linjestilen
"Jega Line (elevations only)": hvert knæk og hver ende får terrænkoten og et kryds.

Sæt linjen til stilen "Jega Line" i Properties for også at få fald og hældning på hvert stykke og HØJ / LAV. Et stykke,
der er kortere end sin faldtekst, får ingen; koterne i dets ender viser faldet. Flyt,
ret eller slet linjen, og koterne følger med. En tekst, der ville ligge oven i en anden af terrænlinjernes egne tekster
eller i situationsplanens, flyttes et lille stykke til en fri plads ved sit punkt eller stykke; er der ingen fri tæt
ved, kommer den dér, hvor den rammer færrest tekster (aldrig oven i et kotekryds), eller bliver stående.

### 8. Efter behov

- **Plandata:** hvad registrene siger om grunden (se [Plandata](#plandata)).
- **Nabobygninger:** viser og skjuler nabobygningerne. **Shift+klik** henter dem igen.
- **Lag:** vælg, hvilke lag og tagkoter situationsplanen tegnes med. Ved OK tegnes den igen; intet hentes.
- **Relative koter:** Indstillinger > **Koter (±0,00)** > **Relative koter**, og skriv gulvets kote (se [Koter](#koter)).
- **Offset:** et tillæg i hele mm, der lægges til alle koter fra Terrænlinje og Tegn grund (kote = terræn + offset), fx
  en belægnings tykkelse (150) eller en udgravning (-900). Sæt det i Indstillinger > **Koter (±0,00)** > **Offset**,
  eller i skelkoternes vindue efter **Tegn grund**; det er samme værdi, og koterne på planen følger med.
- **Eksportér:** skriver situationsplanens DXF og terrænets CSV til en mappe, du vælger, som `<navn>-siteplan.dxf` og
  `<navn>-terrain.csv`; navnet er projektfilens. DXF'en er altid nord opad, som landinspektørens og kommunens planer.

## Plandata

Knappen **Plandata** i panelet Grund åbner et vindue ved siden af Revit ("Plandata: <adressen>") med det, de
offentlige registre siger om grunden, du har hentet, det vigtigste først. Kilderne er Plandata.dk (zone, lokalplan,
kommuneplanramme), Matriklen (grunden) og BBR (bygningerne og de åbne byggesager) samt de tage og det terræn, Jega har
gemt i modellen.

Oplysningerne hentes sammen med **Hent fra adresse** og gemmes i modellen, så vinduet åbner uden at hente og uden
nøgle. Har projektet ingen endnu (fx hentet med 0.9.0-beta.1), siger vinduet "Projektet har ingen grundoplysninger
endnu"; kør Hent fra adresse igen med samme adresse.

- **Resumé:** kommune, zone, lokalplan, kommuneplanramme, maks. bebyggelse (bebyggelsesprocent, etager, højde), grund
  (matrikel og BFE-nr.), bygninger, afløb og vand, byggeret (vejledende, se nedenfor), ejerforhold og byggesager.
- **Bemærkninger under OBS og Info** (det vigtigste først), fx landzone, lokalplanforslag
  (planlovens § 17), bevaringsbestemmelser, oversvømmelse, værdifuldt kulturmiljø, strandbeskyttelse, klitfredning og
  fredskov, afløb uden offentlig kloak, foreløbigt jordstykke, ejerlejligheder, bygning på fremmed grund og
  fibercement, som kan indeholde asbest. Er der intet, står der "Intet at bemærke i de registre, Jega slår op i – læs
  stadig lokalplanen."
- **Detaljer**, som kan foldes ud: Planer, Grund og ejendom, Bygninger, Åbne byggesager, Tag og terræn (målt på
  højdemodellen, vejledende) og Eksisterende tegninger (kommunens byggesagsarkiv).
- **Links** til planernes dokumenter, Tinglysning (servitutter), kommunens byggesagsarkiv og **Kort**. Linket Kort
  åbner Google Maps med adressen: adressen sendes til Google, men kun når du klikker på det.
- **Kopiér** lægger overblikket, bemærkningerne og linkene på udklipsholderen som tekst.
- **Hent igen** henter fra Plandata.dk og Datafordeleren igen (med din nøgle) og viser det kun i vinduet; Hent fra
  adresse er den, der gemmer i modellen.

Kunne en kilde ikke nås, står det i linjen ("kunne ikke hentes", med grunden i parentes, når den kendes), med besked om at slå op på plandata.dk eller
bbr.dk. En grund uden zone i Plandata.dk's zonekort står som "Ingen zone i Plandata.dk – sandsynligvis landzone"
i Resumé og med en linje under *Info*: tjek zonen hos kommunen.

**Byggeret, vejledende (algoritmisk opslag):** planens maks. bebyggelsesprocent af grundens areal mod det etageareal, BBR
siger er bygget (med udnyttet tagetage og en kælder, som BR18 tæller den), som etageareal tilbage, fx "bebygget ca. 23 %
af maks. 30 % → ca. 60 m² etageareal tilbage". Linjen står i Resumé, tallene under Bygninger. Kan den ikke regnes (fx
ingen bebyggelsesprocent i Plandata.dk, eller BBR mangler), siger linjen hvorfor. Grundarealet er de jordstykker,
BBR har som én grund (BR18 § 454); regner planen for det enkelte jordstykke, kun adressens eget, og et vejnummer
(7000) blandt dem tælles ikke med. Under Bygninger, ved planens maks., står hvilke. Er der ingen lokalplan, og ligger
grunden i landzone (eller sandsynligvis i landzone, fordi Plandata.dk ingen zone har), regnes intet:
kommuneplanrammen giver ingen byggeret dér, og byggeri afgøres ved landzonetilladelse eller anmeldelse til kommunen.
I byzone og sommerhusområde regnes rammens tal, men linjen siger, at rammen ikke giver en byggeret; kommunen kan
nedlægge forbud mod byggeri over den (planloven § 12, stk. 3). Ligger klitfredning, strandbeskyttelse eller fredskov
på hele grunden (Matriklen), vises planens maks., når den har et (ikke i landzone uden lokalplan), men ingen m²:
byggeri kræver som regel dispensation. Er hele grunden vejareal, regnes intet. Vej, fredning og landzone afgøres før
planens egne mangler. Har lokalplanen ingen bebyggelsesprocent i Plandata.dk, regnes intet: linjen peger på
lokalplanens pdf.

Planerne slås op i ét punkt på grunden, så en lokalplan, der kun dækker en del af grunden, kan mangle. Servitutter,
landzonetilladelser og en egentlig byggeretsvurdering er ikke med; byggeretten er et algoritmisk opslag i BBR,
Matriklen og Plandata.dk og kun vejledning; den er ikke en byggeretsvurdering, det afgør kommunen. Vinduet skriver selv kilderne: "Vejledende: tjek i kilderne; planens pdf
gælder." Jega er ikke tilknyttet Plandata.dk eller styrelserne.

## Situationsplanen

Situationsplanen er en DXF, importeret i din planvisning: grunden med skelmål, nabogrunde og matrikelnumre,
bygninger, vej- og stikanter, søer og vandløb, træer og hegn, brønddæksler og nedløbsriste med kote, vejnavne og
husnumre, afstand til skel, koter, tagkoter, nordpil, målestok, signaturforklaring og noter. Hver slags ligger på sit
eget lag (`GRUND`, `SKEL`, `BYGNINGER`, `BYGNINGSNR`, `VAND`, `KOTER`, `TAGKOTER`, `SKELMAAL` …), som du også kan slå
til og fra med Revits Visibility/Graphics (Imported Categories). **Husnumrene** er slået fra som standard i et nyt
projekt: slå dem til under **Lag**.

Bygningerne er GeoDanmarks tagflader, ikke facader. Teksterne er sat til tegningens målestok på A3; den står i rammen
(MÅLESTOK 1:x).

**Bygningsnumrene** fra BBR står nederst til højre i en miniature af grunden og dens bygninger, som planen ligger, med
overskriften "BYGNINGSNUMRE (BBR)". Miniaturen og målestokken står i hver sin boks: miniaturen over målestokken, når der
er plads under signaturforklaringen, ellers under den. Numrene er de samme som i Plandata-vinduet. En bygning, der er
for lille til sit nummer, tælles under miniaturen ("se BBR"), og får under halvdelen af numrene plads, står kun noten.
En bygning uden nummer har ingen kobling til BBR i GeoDanmark. Laget hedder `BYGNINGSNR` og slås fra under **Lag**.

## Nabobygningerne

**Nabobygninger** viser bygningerne omkring grunden som volumen (Generic Models), med højder og tag fra Danmarks
Højdemodels overflade (DSM). De hentes som regel med ved Hent fra adresse; ellers henter første tryk dem med din
nøgle. Tryk igen for at skjule dem og igen for at vise dem; **Shift+klik** henter dem på ny. Opdater flytter dem med
grunden. Er der mange bygninger, regner Jega tagene i baggrunden med et vindue og **Annullér**.

Taget læses fra overflademodellen inden for hver bygnings omrids, celle for celle (0,4 m). Jega gætter ingen tagform:
en saddel, et L eller en kvist er det, overflademodellen viser, og det er en skorsten eller et træ over taget også.
Omridset er GeoDanmarks, så et udhæng ses ikke. En bygning, der er for smal til at læse et tag i, står flad i sin
højde. Nabobygninger hentet med en ældre Jega har intet tag at læse og står flade, til du henter igen.

Bygningerne på selve grunden kommer ikke med fra start: den eksisterende bygning tegner du typisk selv. Sæt flueben
ved Indstillinger > **Situationsplan og terræn** > **Medtag bygningerne på grunden** for at få dem med.

## Båndet

Fanen **Jega** har fire paneler. Skifter du projektet til engelsk (se [Sprog](#sprog)), hedder knapperne som i den
engelske kolonne.

| Knap | Engelsk | Panel |
|---|---|---|
| Hent fra adresse | Load from Address | Grund |
| Indlæs terræn fra CSV (pilen under Hent fra adresse) | Load Terrain CSV File | Grund |
| Plandata | Plandata | Grund |
| Opdater | Refresh | Grund |
| Lag | Layers | Grund |
| Arbejdsretning | Work Direction | Grund |
| True / Project North | True / Project North | Grund |
| Opret terræn | Generate Terrain | Model |
| Tegn grund | Draw Lot Boundary | Model |
| Nabobygninger | Context Buildings | Model |
| Terrænlinje | Terrain Line | Terrænkoter |
| Indstillinger | Settings | Jega |
| Eksportér | Export | Jega |
| Om Jega | About | Jega |

Knapperne er grå uden et åbent projekt og i familieeditoren. **Arbejdsretning** og **True / Project North** er også grå
uden for planvisninger. **Om Jega** virker altid.

De knapper, der ikke er nævnt ovenfor:

- **Indlæs terræn fra CSV:** indlæser et terræn i Jegas eget format, sådan som **Eksportér** skriver det. Én linje pr.
  punkt, `X,Y,Z` i mm, ingen overskrift, punktum som decimaltegn. X og Y regnes fra nulpunktet (adressepunktet, hele
  meter), Z er DVR90. Nettet skal være regelmæssigt og uden huller. Filen kontrolleres, før noget gemmes.
- **Tegn grund:** tegner grunden som en Filled Region ("Jega Lot Boundary") præcis langs skellet og viser koterne langs
  det med højeste og laveste punkt. Opdater flytter den med grunden; har du rettet den i hånden, lader Opdater den
  være og beder dig tegne den igen.
- **True / Project North:** skifter den aktive planvisning mellem True North og Project North, som i Properties. En
  view template, der styrer orienteringen, bestemmer.
- **Om Jega:** versionen (nederst), licensen og hvor data kommer fra.

## Indstillinger

**Indstillinger** har fem faner. Det meste gemmes i projektet, så alle, der arbejder i det, ser det samme. Nøglen
gemmes kun på din pc. Standardværdierne står i vinduet. OK fortrydes i ét trin, også den Opdater, den kører.

- **Georeference:** hvordan grunden placeres. Fra start georefererer Jega projektet. **Manuel georeference** er
  nødudgangen (se [Georeference](#georeference)).
- **Koter (±0,00):** hvad Revits 0 er (se [Koter](#koter)), og terrænlinjernes **Offset** (se
  [Efter behov](#8-efter-behov)), **Størrelse på kotekryds** og **Tekststørrelse**.
- **Situationsplan og terræn:** om og hvor situationsplanen importeres (**Importér situationsplanen**, og under den **Plan**: **Den aktive
  visning** som standard, eller et af projektets niveauer, også niveauet Terrain (eller **Jega Terrain**), når **Opret
  terræn** har lavet det; situationsplanen ligger i sin planvisnings niveaus højde og følger niveauet, når det flyttes,
  medmindre **Kun i den plan** er slået til (ændres den, tegnes situationsplanen igen ved OK); vælger du et niveau,
  tegnes den igen dér; tilbage til **Den aktive visning** bliver den, hvor den ligger, til næste **Hent fra adresse**;
  et slettet niveau vises som **(slettet niveau)**), om papiret står lige (**Papiret står lige (kun kortet drejer)**,
  slået til som standard; slået fra drejer hele planen som én), **Margen om grunden**, **Afstand til skel**,
  Toposolid'ens **Tykkelse**, hvor niveauet "Terrain" lægges, og om nabobygningerne også tæller bygningerne på selve
  grunden (**Medtag bygningerne på grunden**). Under **Avanceret**: Toposolid'ens
  **Punktafstand inde på grunden**, **Punktafstand langs skel** og **Højst punkter i Toposolid'en** (20.000 som
  standard; flere er mere præcist på store grunde, men Revit er langsommere).
- **Lag:** hvilke lag og tagkoter situationsplanen tegnes med (samme som knappen **Lag**), fx **Træer, trægrupper og
  skov (GeoDanmark; set fra luften, ingen art)**, **Hegn (GeoDanmark)**, **Brønddæksler med dækselkote (GeoDanmark;
  typen kendes ikke)**, **Nedløbsriste med kote (GeoDanmark)**, **Husnumre i bygningerne (Danmarks Adresseregister)**
  (slået fra som standard), **Vejnavne (Danmarks Adresseregister)** og **Bygningsnumre på grunden (BBR's, i
  miniaturen ved målestokken)**.
- **Jega:** *På denne pc*: din Datafordeler-nøgle og **Test**, loggen (**Åbn loggen**, **Åbn mappen**, **Meld en
  fejl**) og under **Avanceret** et eget Adressevælger-token (normalt tomt) og versionen. *Jega i modellen*: hvad Jega gemmer
  og har tegnet i projektet, og hvor meget, med **Ryd valgte…** og **Ryd alle…** (se
  [For BIM-ansvarlige](#for-bim-ansvarlige)).

### Sprog

Sproget vælger du øverst til højre: **Dansk** (standard) eller **English**. Det skifter, når du trykker OK, og gælder
båndet, vinduerne (også Plandata), meddelelserne og tegningens titel, noter og signaturforklaring. Lagnavnene
(`GRUND`, `KOTER` …) er altid danske.

Sproget gemmes i projektet. Et nyt projekt starter på dansk. Er der allerede en situationsplan, tilbyder Jega at
tegne den igen på det nye sprog.

### Koter

- **Absolutte koter** (standard): Revits 0 er 0,00 m DVR90. Terrænet ligger i sin virkelige højde.
- **Relative koter:** gulvet (±0,00) ligger i Revits 0. Skriv gulvets kote i m DVR90 i **Gulvkote (±0,00)**, fx
  `10,13`. Knappen **Brug terrænkoten langs bygningen** udfylder feltet med det højeste terræn langs den eksisterende
  bygning; læg selv soklen til. Ved OK flytter terrænet og Toposolid'en sig; bygningen bliver.
  Project Base Point får gulvkoten: koter målt fra Project Base Point viser højden over gulvet, koter målt fra Survey
  Point viser DVR90. Har projektet links, spørger Jega først. Med Manuel georeference gemmes gulvkoten kun i Jega.
- **Terrænpunkt på et af dine niveauer:** vælg et punkt i terrænet (fx det laveste) og et af dine niveauer. Terrænet
  flyttes op eller ned, så punktet ligger på niveauet. Tallet regnes ud ved OK; Indstillinger siger til, hvis det ikke
  passer længere.

Jegas egne koter på terrænlinjerne viser altid DVR90. En kote lige under 0 skrives "0,00".

### Georeference

Fra start giver **Hent fra adresse** projektet virkelige koordinater (ETRS89/UTM32): projektets nulpunkt på Project
Base Point får adressens E og N i hele meter, og geografisk nord følger koordinaterne. Det ændrer projektets delte
koordinater, så links, der er placeret efter delte koordinater, flyttes med.

- **Projektet har allerede delte koordinater** (fx fra en skabelon eller en landinspektør): Jega spørger først og
  siger, hvor langt fra Project Base Point projektets koordinater placerer adressen. Passer de med adressen, vælger du
  **Behold projektets koordinater** (grunden placeres efter dem; intet ændres i projektet) eller **Giv projektet
  adressens koordinater (ETRS89/UTM32)** (grunden placeres på Project Base Point; projektets koordinater overskrives,
  og links placeret efter dem flytter med; Jega gemmer projektets tidligere koordinater, så de kan sættes tilbage, når
  du slår Manuel georeference til). Står grunden allerede (du slår Manuel georeference fra), siger hvert valg, hvor
  mange meter og grader grunden flytter sig. Passer de ikke, er valgene **Manuel georeference** eller **Giv projektet
  adressens koordinater (ETRS89/UTM32)**.
- **En ny adresse i samme projekt** erstatter den nuværende; der er én adresse ad gangen. Jega spørger, om du vil
  **Behold projektets nulpunkt** (den nye adresse placeres efter de virkelige koordinater, fx 850 m fra den
  nuværende) eller **Flyt projektets nulpunkt til den nye adresse** (den nye adresse placeres på nulpunktet). Er den
  nye adresse over 10 km fra Revits Internal Origin, kan nulpunktet ikke beholdes, og det andet valg er **Manuel
  georeference**.
- **Manuel georeference:** Jega ændrer ikke projektets koordinater (fx System 34 eller en landinspektørs). Adressen
  placeres ved det punkt, du vælger under **Placeres ved (i Revit)**: Project Base Point (standard), Survey Point
  eller Internal Origin, drejet efter projektets geografiske nord. Grunden følger punktet: flyt punktet, eller drej
  projektets geografiske nord, og tryk **Opdater**, så følger situationsplanen, terrænet og koterne med. Situationsplanen
  er kun en tegning: flytter du den i hånden, lægger Opdater den tilbage. Ligger det valgte punkt over 10 km fra
  grunden (fx Survey Point i en georefereret model), bliver grunden, hvor den er, og følger punktet derfra; Indstillinger
  og meddelelsen siger, hvor langt væk punktet er. Hent fra adresse lægger en første grund efter samme regel (på
  Project Base Point). Brug Manuel georeference kun, når adressen ikke kan følge projektets koordinater.
- **Tilbage fra Manuel georeference:** slå den fra i Indstillinger. Er projektets koordinater ikke adressens egne,
  spørger Jega som ved Hent fra adresse.

Adressepunktet er adressens officielle punkt i adresseregistret, ikke et opmålt fikspunkt. Koordinaterne passer med
grunden og terrænet, men er ikke gode nok til afsætning.

### Koordinaterne i projektet

- **Projektets nulpunkt** er Project Base Point. Det får adressepunktets E og N i hele meter (ETRS89/UTM32), fx
  E 595.129 / N 6.399.156. Alt, hvad Jega placerer, regnes fra det: situationsplanen, terrænet, grunden og
  nabobygningerne.
- **Survey Point** flytter Revit ud til koordinatsystemets 0,0, over 6.000 km væk. Det er ikke en fejl: sådan virker
  delte koordinater i Revit. Flyt det ikke: så flytter projektets koordinater med.
- **To kryds på situationsplanen:** det store kryds er tegningens 0,0, projektets nulpunkt (adressepunktet, hele
  meter). Det lille kryds er adressepunktet, adressens officielle punkt i adresseregistret, højst ca. 0,7 m derfra.
- **Andre modeller** (konstruktør, landskab, landinspektør) i ETRS89/UTM32 placeres samme sted, når du linker dem med
  **Auto – By Shared Coordinates**.
- **Eksportér:** DXF'en og CSV'en er i mm fra projektets nulpunkt, ikke i UTM32. Nulpunktets E/N står i noten på
  situationsplanen. Giv dem videre sammen med filerne.
- **Nord:** Revits True North, som Jega kalder geografisk nord, følger nettet i ETRS89/UTM32 (kortets nord), ikke den
  geografiske nordpol. Det gælder alle modeller, der er georefereret i ETRS89/UTM32, og det er det, der får dem til at
  passe sammen. Forskellen (meridiankonvergensen) er 0° ved 9° øst og vokser mod øst: ca. 1,3° i Skagen, ca. 3° i
  København og ca. 5° på Bornholm
  ([Klimadatastyrelsen](https://cdn1.gopublic.dk/klimadatastyrelsen/media/2917583/001-etrs89-utm.pdf),
  [meridiankonvergens](https://en.wikipedia.org/wiki/Transverse_Mercator_projection#Convergence)). Solstudier i Revit
  bruger True North: 3° svarer til ca. 12 minutter på solens gang. Projektets sted til solstudiet (Manage > Location)
  sætter Jega ikke. Det vælger du selv.
- **Afstande:** ETRS89/UTM32 er en kortprojektion. Afstande på kortet afviger fra afstande i marken, op til ca. 40 cm
  pr. km i zone 32 ([Klimadatastyrelsen](https://cdn1.gopublic.dk/klimadatastyrelsen/media/2917583/001-etrs89-utm.pdf)).
  På Bornholm, som Jega også regner i UTM32, er det over 1 m pr. km
  ([skalafaktor](https://en.wikipedia.org/wiki/Transverse_Mercator_projection#Point_scale)). Skelmålene er kortets. Til
  afsætning bruges en landinspektørs opmåling.

## Data og kreditering

Grundene kommer fra Matriklen (Geodatastyrelsen), bygninger, veje og vand fra GeoDanmark, terrænet og tagene fra
Danmarks Højdemodel og bygningsnumrene, bygningerne og byggesagerne i Plandata-vinduet fra Bygnings- og
Boligregistret (BBR), alle via Datafordeleren. Adresserne kommer fra Danmarks Adresseregister via Adressevælger, og
vejnavne og husnumre omkring grunden fra Danmarks Adresseregister via Datafordeleren. Zone, lokalplan og
kommuneplanramme kommer fra Plandata.dk (Plan- og Landdistriktsstyrelsen og kommunerne). Kilder, vilkår og licenser
(bl.a. CC BY 4.0) står i [DATA.md](../DATA.md).

Dataenes vilkår kræver, at kilden nævnes. Jega skriver det på situationsplanen, i meddelelserne efter **Hent fra
adresse**, **Nabobygninger** (når de hentes) og **Eksportér** og i **Om Jega**; Plandata-vinduet har sin egen
kildelinje (se [DATA.md](../DATA.md#kreditering)). Lad teksten stå, når du bruger tegningen videre:

> Indeholder data fra Klimadatastyrelsen (Danmarks Højdemodel, GeoDanmark, Danmarks Adresseregister) og
> Geodatastyrelsen (Matriklen) via Datafordeleren og Adressevælger.

**Alt, hvad Jega tegner og viser, er vejledende.** Koterne er gode til ca. ±0,1 m. Højdemodellen er fløjet for nogle
år siden, og et træ over et tag læses som tag. Skellene er matrikelkortets, ikke en opmåling. Plandata-vinduet er
registrenes oplysninger, hentet automatisk: tjek i kilderne; planens pdf gælder. Kontrollér mod opmåling og officielle
kilder, før du projekterer efter, søger byggetilladelse med eller bygger efter noget. Jega er ikke tilknyttet
Plandata.dk eller styrelserne og leveres uden garanti.

## Privatliv

**På din pc** (kun din Windows-bruger):
- `%APPDATA%\Jega\settings.json`: din Datafordeler-nøgle, krypteret til din Windows-bruger, og et eventuelt eget
  Adressevælger-token (ukrypteret). Nøglen kommer aldrig i projektfilen.
- `%APPDATA%\Jega\jega.log`: hvad Jega gjorde, fejl og noter til en fejlrapport (højst ca. 1 MB, derefter
  `jega.old.log`). Nøglen, tokenet og det, du skriver i adressefeltet, står som `***`; den adresse, du vælger, og
  grundens id'er og koordinater står i de kald, loggen skriver. Samme mappe har kotekrydsets familie.
- `%LOCALAPPDATA%\Jega\last-folder.txt`: den mappe, du sidst indlæste en terræn-CSV fra.
- Under hentningen skrives situationsplanen kort i `%TEMP%\Jega\`. Den slettes efter importen; fejler importen, bliver
  den, så du kan importere den selv.

**I projektfilen:** indstillingerne, adressen og dens koordinater, terrænet, grunden, omgivelserne, nabobygningerne og
grundens oplysninger til Plandata-vinduet (planer, matrikel, BBR's bygninger, ejerforhold og byggesager). Er projektet
ikke gemt, får Eksportérs filer adressen som navn. Tænk på det, når du sender modellen eller filerne videre.

**Det sendes:**
- Det, du skriver i adressefeltet, mens du skriver, til Adressevælger (`adressevaelger.dk`); fejler den, i stedet
  til Danmarks Adresseregister på Datafordeleren med din nøgle (`graphql.datafordeler.dk`). Et matrikelnummer og
  ejerlav slås op i Matriklen på Datafordeleren med din nøgle.
- Et område omkring grunden (koordinater) og din nøgle til Datafordeleren (`wfs.datafordeler.dk`,
  `wcs.datafordeler.dk`).
- Et område omkring grunden (koordinater), adressen og grundens numre og din nøgle til Danmarks Adresseregister,
  Matriklen og BBR på Datafordeleren (`graphql.datafordeler.dk`).
- Grundens punkt (koordinater) til Plandata.dk (`geoserver.plandata.dk`), uden nøgle.
- Jegas navn og version (`User-Agent: Jega/1.0.0`) til tjenesterne, så de kan se, at kaldet kommer fra Jega.
- Adressen til Google, **kun** hvis du klikker på linket **Kort** i Plandata-vinduet (det åbner Google Maps i din
  browser). De andre links i vinduet åbner de offentlige sider (planernes dokumenter, Tinglysning, kommunens arkiv).

Alt går over HTTPS. Nøglen og tokenet står i adressen på hvert kald, så en kontor-proxy, der åbner HTTPS-trafik, kan
se dem. Jega sender kun til tjenesterne herover. Jega sender ingen brugsdata.

## Kendte begrænsninger

- Kun danske adresser.
- Revit 2024 og tidligere kan ikke indlæse Jega (de kører .NET Framework; Jega kræver .NET 8 eller nyere).
- Jega er ikke signeret endnu, så Windows og Revit spørger ved installationen og første start.
- **Plandata:** planerne slås op i ét punkt på grunden, så en lokalplan, der kun dækker en del af grunden, kan mangle.
  Plandata.dk's zonekort har huller: en grund uden zone står som "sandsynligvis landzone". Servitutter,
  landzonetilladelser og en egentlig byggeretsvurdering er ikke med; byggeretten er et algoritmisk opslag og kun
  vejledning; det afgør kommunen.
- **Grunde med flere jordstykker:** har BBR flere jordstykker som én grund, dækker situationsplanens grund (laget
  GRUND), terrænet og Toposolid'en kun adressens eget jordstykke. Plandata og byggeretten regner med dem alle, og
  kvitteringen fra **Opret terræn** siger det. Tegn resten i hånden, hvis du skal bruge det: terrænet er kun hentet
  til 5 m uden for adressens jordstykke, så en Toposolid trukket længere ud (Edit Sketch) har ingen højder fra
  højdemodellen dér.
- Nabobygningernes tage er det, højdemodellens overflade viser: et træ eller en skorsten over taget læses som tag, et
  udhæng ses ikke, og huset kan være ændret siden flyvningen. Tagene er bygget celle for celle (0,4 m), så tagfladerne
  er let ujævne, og en kip eller tagfod på skrå af nettet får små takker. I visningsstilen Hidden Line står hver lille
  flade med sin kant og ser støjende ud; Shaded viser dem roligere. Vejledende.
- **Med Manuel georeference følger grunden sit punkt** (Survey Point, Project Base Point eller Internal Origin) og
  projektets geografiske nord. Flytter du punktet ved et uheld, flytter grunden med ved næste Opdater (eller næste
  kommando, der placerer efter grunden). Lås gerne punktet (Pin), når grunden står rigtigt.
- Situationsplanen importeres i én planvisning, den du står i, eller en planvisning af det niveau, du har valgt i
  Indstillinger (**Kun i den plan**, slået til som standard); den følger ikke med op på andre niveauer. Har det
  valgte niveau ingen planvisning, bliver situationsplanen i den visning, den ville have ligget i uden valget (ved
  **Hent fra adresse** den, du står i), og meddelelsen siger det og nævner visningens niveau: det er dét,
  situationsplanen står på, når **Kun i den plan** er slået fra. Tegnes den igen på det valgte niveau, nævner
  meddelelsen også niveauet.
- **Revit 2027:** med Accelerated Graphics (Options › Graphics) viser Revit ikke situationsplanens tekst på skærmen.
  Teksten er der og kommer med på print og PDF; slå Accelerated Graphics fra for at se den.
- Ét hul i højdemodellen i terrænnettet (grunden og 5 m omkring) stopper hentningen.
- En grund over ca. 3,5 km på tværs kan ikke hentes. Over ca. 160 m hentes terrænet i flere dele, og over ca. 680 m
  i et grovere net end højdemodellens 0,4 m. På de største grunde i 0,4 m tager Opret terræn omkring et minut og et
  par GB hukommelse, og terrænlinjerne følger langsommere med, når de ændres. En Toposolid får
  højst 20.000 punkter, så Revit ikke bliver for længe om den; over ca. 2 ha ligger den så mere end 25 mm fra
  højdemodellen nogle steder, og meddelelsen siger hvor meget (afsnit 6).
- Toposolid'en afviger op til 25 mm fra højdemodellens punkter inde på grunden og 10 mm langs skellet, fordi Jega
  tynder punkterne ud (afsnit 6). Det gælder punkterne (hver 0,4 m), ikke terrænet imellem dem, og er målt mod Jegas
  egne trekanter; Revits trekanter forventes ens, men det er ikke garanteret. Terrænlinjerne læser hele højdemodellen,
  ikke Toposolid'en, så de kan ligge op til 25 mm fra den (mere, hvor loftet på 20.000 punkter er nået).
- Kotekrydset laves fra Revits skabelon "Metric Generic Annotation.rft". Mangler den, kommer koterne uden kryds. Jega
  siger det.
- Tjenesterne giver højst et vist antal objekter pr. kald. Med en meget stor **Margen om grunden** kan naboskel eller
  bygninger derfor mangle på situationsplanen; meddelelsen siger, hvad der mangler, men ikke hvorfor. Sæt margenen ned,
  og hent igen.
- Brønddæksler og riste er kun dem, der ses fra luften: i veje og på pladser, sjældent i haver; typen kendes ikke.
- Træer er kun de markante, der ses fra luften, uden art, højde eller kronestørrelse; en have fuld af småtræer ser tom
  ud.
- **Arbejdsretning** virker kun i en visning, der står i Project North. Jega siger det.
- Terrænlinjernes koter står efter visningens retning. Efter Arbejdsretning rettes de ved næste Opdater.
- En spejlet situationsplan kan terrænet ikke følge. Jega siger det.
- En grund, du har rettet i hånden efter **Tegn grund**, følger ikke med ved Opdater. Tegn den igen.
- Terrænlinjernes koter laves om, når en terrænlinje i samme visning ændres, og ved Opdater og True / Project North.
  En kote, du har flyttet, slettet eller skjult, kommer da tilbage. Vil du have færre, så brug stilen "Jega Line
  (elevations only)", som kun viser koterne i knækkene.
- Én situationsplan ad gangen i et projekt.
- Delte modeller er prøvet med to brugere. Lad én bruger hente adressen og sætte terrænet op, og synkronisér før
  Opdater (se [For BIM-ansvarlige](#for-bim-ansvarlige)).
- Adressesøgningen bruger Adressevælgers fælles token, som Klimadatastyrelsen anbefaler, indtil deres brugerstyring er
  klar. Kræver tjenesten senere et eget token, sætter du det i Indstillinger > Jega > På denne pc > Avanceret. Fejler
  Adressevælger, søger Jega via Datafordeleren med din nøgle (se [Hent fra adresse](#3-hent-fra-adresse)).
- Datafordeleren lægger sine tjenester om. Holder hentningen pludselig op med at virke, så se efter en ny udgave (se
  [Følg med](#følg-med)).

## Meld en fejl

Meld fejl og idéer under [Issues](https://github.com/AskandarS/Jega/issues), eller med **Meld en fejl** under
Indstillinger > Jega.

**Issues på GitHub er offentlige.** Skriv aldrig en klients adresse, og vis den aldrig på et skærmbillede. Skjul
adresse, koordinater (E/N) og filnavne. Prøv at vise fejlen med en offentlig adresse, fx Vejle Rådhus, Skolegade 1,
7100 Vejle, eller Skagens Museum, Brøndumsvej 4, 9990 Skagen. Det gælder også tekst kopieret fra Plandata-vinduet: den
indeholder adressen, matriklen og BFE-nummeret.

Siger meddelelsen efter **Hent fra adresse** "Udeladt af situationsplanen, fordi tegningen af laget fejlede: …", er
det en fejl i Jega, ikke i dataene. Meld den med lagets navn.

Skriv gerne:
- Jegas version (**Om Jega** viser den nederst) og Revits version.
- Hvad du gjorde, hvad du så, og hvad du havde ventet.
- `jega.log` som vedhæftet fil. Den ligger i `%APPDATA%\Jega` (**Indstillinger > Jega > Åbn mappen**); stopper Jega
  uventet, har beskeden knappen **Åbn mappen**. Se loggen igennem, før du vedhæfter den: den har de adresser, du har
  hentet, med grundens id'er og koordinater, og visningsnavne, stier og fejltekster. Ret adresserne til en offentlig
  adresse, eller fjern dem.

Send aldrig din nøgle eller `settings.json`.

### Følg med

Nye udgaver kommer under [Releases](https://github.com/AskandarS/Jega/releases). Tryk **Watch > Custom > Releases** på
GitHub for at få besked.

## For BIM-ansvarlige

**Det lægger Jega i modellen:**
- Linjestilene "Jega Edge", "Jega Line" og "Jega Line (elevations only)", teksttypen "Jega 2mm" (navnet følger
  **Tekststørrelse**: "Jega 4mm" osv.), familien "Jega Cross", Toposolid-typen "Jega Terrain", Filled Region-typen
  "Jega Lot Boundary" og situationsplanens CAD-import.
- **Elementerne** (Toposolid'en, niveauet "Terrain", grunden, nabobygningerne, situationsplanen og terrænlinjernes
  koter) og teksttypen finder Jega ved et mærke, så dem må du omdøbe.
- **Typerne, linjestilene og familien** finder Jega ved navnet. Omdøber du "Jega Edge", "Jega Terrain", "Jega Lot
  Boundary" eller "Jega Cross", laver Jega en ny med det gamle navn, næste gang den skal bruges. Omdøber du de to
  "Jega Line"-stile, følger Jega ikke længere linjerne. Skift gerne farve og tykkelse, men ikke navnet.
- Niveauet "Terrain" ("Jega Terrain", hvis navnet er taget) med sin planvisning, når du trykker Opret terræn.
- Data på skjulte DataStorage-elementer: indstillingerne, adressen, terrænet (pakket: ca. 4,4 MB ved det største net
  på 3 mio. punkter, en almindelig grund nogle hundrede kB), grunden, omgivelserne, nabobygningerne (med
  overfladens net til tagene) og grundens oplysninger til Plandata-vinduet. Aldrig din nøgle. Andre add-ins kan læse
  dem, men kun Jega kan ændre dem.
- En model fra en ældre Jega kan have en terrænramme (linjestilen "Jega Grid"). Jega tegner den ikke længere og rører
  den ikke: slet den, hvis du vil.

**Jega i modellen** (Indstillinger > Jega): viser, hvad Jega gemmer (terrænet, nabobygningerne, omgivelserne,
grundens oplysninger) og har tegnet (situationsplanen, nabobygningerne, Toposolid'en, niveauet "Terrain" og grunden),
og hvor meget det fylder. **Ryd valgte…** og **Ryd alle…** fjerner det, efter at have spurgt, i ét trin, der kan
fortrydes. Kopier, du har lavet, rører Jega ikke; i en delt model springes det, en anden har lånt, over, og det siges.
Niveauet "Terrain" ryddes kun, når intet andet end Jegas står på det. Indstillingerne, adressen, linjestilene,
teksttypen og familien bliver; typerne ("Jega Terrain" osv.) kan derefter fjernes med **Manage > Purge Unused** som
alle andre.

**Kopier er dine:** en kopi af Jegas Toposolid, niveau, grund eller nabobygninger flytter eller sletter Jega ikke. En
kopi af situationsplanen kan dog forsvinde, når Jega tegner situationsplanen igen (Hent fra adresse, Lag, sprog, og
Opdater efter Arbejdsretning); importér den igen, hvor du skal bruge den. En kopieret terrænlinje er stadig en
terrænlinje.

**Koordinater:** Hent fra adresse ændrer projektets delte koordinater og geografisk nord (se
[Georeference](#georeference)). Relative koter giver Project Base Point gulvkoten. Har projektet links, spørger Jega
først. Med Manuel georeference rører Jega ikke koordinaterne.

**Nabobygningerne** er DirectShapes i Generic Models med en kommentar ("Jega nabobygning: …" på dansk, "Jega context:
…" på engelsk), lavet som mesh (trekanter): de har intet volumen i skemaer og kommer i IFC som tessellering. De kommer
med i skemaer og IFC-eksport. Filtrér dem fra på **Comments**, eller slå dem fra med Nabobygninger før eksporten.

**Worksets og faser:** første gang havner det, Jega laver, i det aktive workset. Toposolid'en og nabobygningerne står
altid i modellens første fase, for de findes allerede; en nedrivningsfase, du har sat, beholdes. Situationsplanens
import får visningens fase første gang. Laver Jega et element igen, beholder det det gamles workset og
nedrivningsfase; situationsplanens import også oprettelsesfasen.
Undtagelse: slår du **Nabobygninger** fra og til igen, laves de på ny i det aktive workset. Opdater beholder
sorteringen. Vil du skjule dem uden at miste den, så slå deres workset fra i visningen.

**Delt model** (prøvet med to brugere): synkronisér og vælg Reload Latest, før du kører Opdater. Synkronisér også
efter Opdater: indtil da kan de andre ikke køre Opdater. Siger Opdater "Situationsplanen er ikke i modellen", så vælg
**Annullér**, synkronisér og prøv igen. Sker det igen, så send jega.log med i fejlrapporten.

**Netværk:** kun `adressevaelger.dk`, `wfs.datafordeler.dk`, `wcs.datafordeler.dk`, `graphql.datafordeler.dk` og
`geoserver.plandata.dk` over HTTPS (og Google Maps i browseren, hvis du klikker på **Kort** i Plandata-vinduet). En
firewall eller proxy skal lukke dem igennem. Jega bruger Windows' proxyindstillinger og logger på proxyen med
brugerens Windows-login. Afviser proxyen, siger meddelelsen, at det er kontorets netværk og ikke nøglen.
