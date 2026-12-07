# Data i Jega

Jega henter åbne data direkte fra de offentlige tjenester med **din egen nøgle**. Intet går andre steder hen: ingen
andre end tjenesterne får din nøgle, dine adresser eller dine data. Nøglen ligger krypteret på din egen computer
(`%APPDATA%\Jega\settings.json`, beskyttet til din Windows-bruger).

Datafordeleren tager nøglen i adressen på hvert kald (`apiKey=…`), og Adressevælger tokenet (`token=…`). Over HTTPS
er de skjult for andre på nettet, men en kontor-proxy, der åbner HTTPS-trafik (TLS-inspektion), kan se og logge dem.
Plandata.dk får hverken nøgle eller token. I Jegas egen log (`%APPDATA%\Jega\jega.log`) står nøglen, tokenet og det,
du skriver i adressefeltet, som `***`. Den adresse, du vælger, og grundens id'er og koordinater står i de kald, loggen
skriver: se den igennem, og ret eller fjern adresserne, før du vedhæfter den et offentligt sted.

## Kilder

| Hvad | Kilde | Tjeneste |
|---|---|---|
| Grunde (matrikelskel, matrikelnumre, areal); en grund uden adresse fundet ud fra matrikelnummer og ejerlavskode | Matriklen, Geodatastyrelsen | Datafordeleren, WFS |
| Ejerlavenes navne og koder (alle, én gang, mens Revit kører), til at søge en grund uden adresse | Matriklen, Geodatastyrelsen | Datafordeleren, GraphQL (med nøglen) |
| Bygninger, vejkanter, søer, vandløb, grøfter, træer, trægrupper, skov, hegn, brønddæksler, nedløbsriste | GeoDanmark, Klimadatastyrelsen | Datafordeleren, WFS |
| Bygningsnumre på situationsplanen (de egne bygninger), via GeoDanmarks henvisning til BBR (`BBRUUID`) | Bygnings- og Boligregistret (BBR) | Datafordeleren, GraphQL (med nøglen) |
| Terræn (og overflade til tagkoterne og nabobygningernes højder og tage) | Danmarks Højdemodel, Klimadatastyrelsen | Datafordeleren, WCS |
| Adresser og adressepunkter | Danmarks Adresseregister (DAR), Klimadatastyrelsen | Adressevælger, adressevaelger.dk |
| Vejnavne og husnumre omkring grunden; adressens husnummer og kommune til Plandata | Danmarks Adresseregister (DAR), Klimadatastyrelsen | Datafordeleren, GraphQL (med nøglen) |
| **Plandata**: zone, kommuneplanrammer (med notater), lokalplaner og delområder (med bevaringsbestemmelser), lokalplanforslag, kommuneplanens retningslinjer for oversvømmelse og værdifuldt kulturmiljø | Plandata.dk, Plan- og Landdistriktsstyrelsen; kommunerne ejer de fleste lag | Plandata.dk, WFS (geoserver.plandata.dk, åben, uden nøgle) |
| **Plandata**: bygninger (med afløb, vand og kommunens notater; afløb og vand fra BBR-grunden, når bygningen ingen har), etager, enheder, byggesager, ejerforhold og ejerforholdskode (aldrig navne) | Bygnings- og Boligregistret (BBR) | Datafordeleren, GraphQL (med nøglen). BBR's kodelister (teknik.bbr.dk) ligger i Jega |
| **Plandata**: jordstykker (med status), ejerlav, samlet fast ejendom og BFE-nummer | Matriklen, Geodatastyrelsen | Datafordeleren, GraphQL (med nøglen) |

## Netværk

Jega kontakter kun disse værter, alle over HTTPS:

- `adressevaelger.dk` (adressesøgningen, med tokenet)
- `wfs.datafordeler.dk`, `wcs.datafordeler.dk` og `graphql.datafordeler.dk` (med nøglen)
- `geoserver.plandata.dk` (Plandata.dk, uden nøgle; får kun grundens punkt)

Plandata.dk slås op i ét punkt: adressepunktet, eller grundens midte for en grund uden adresse. GraphQL får adressens
og grundens id'er (husnummer, jordstykke, BFE-nummer) og ved en matrikelsøgning hele listen over ejerlav. Linkene i
Plandata-vinduet (planernes pdf'er, kommunens arkiv over eksisterende tegninger, tinglysning.dk og kortet hos Google
Maps med adressen) åbnes først, når du klikker på dem, og så i din browser.

## Vilkår og licens

Alle data, Jega henter, må bruges, deles og tilpasses, også erhvervsmæssigt, under
[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/deed.da), når kilden krediteres (se nedenfor):

- **Klimadatastyrelsens** Danmarks Højdemodel, GeoDanmark og Danmarks Adresseregister. Vilkårene står hos
  [Klimadatastyrelsen](https://www.klimadatastyrelsen.dk/om-klimadatastyrelsen/vilkaar-og-priser).
- **Geodatastyrelsens** Matriklen. Vilkårene står hos
  [Geodatastyrelsen](https://gst.dk/data-og-kort/koeb-af-data-og-kort/koeb-af-matrikeldata-og-kort/vilkaar-for-brug-af-frie-geografiske-data-fra-geodatastyrelsen)
  og [Datafordeleren](https://datafordeler.dk/vejledning/brugervilkaar/ejendomsoplysninger-ebr-og-mat/).
- **Bygnings- og Boligregistret (BBR)**, de frie grunddata. Vilkårene står hos
  [Datafordeleren](https://datafordeler.dk/vejledning/brugervilkaar/bygnings-og-boligregistret-bbr/); kreditér
  "Bygnings- og Boligregistret (BBR)".
- **Plandata.dk**, som Plan- og Landdistriktsstyrelsen driver. Kommunerne ejer de fleste lag. For alle lag med
  kommunernes planlægning og for de lag, Plan- og Landdistriktsstyrelsen selv ejer, er licensen CC BY 4.0; lag fra
  andre myndigheder har egne vilkår (temaets metadata). Jega bruger kun kommunernes planer og zonekortet. Vilkårene står
  under Licensvilkår på [Plandata.dk's side om webservices](https://www.plandata.dk/webservices).

Datafordelerens egne [brugervilkår](https://datafordeler.dk/vejledning/brugervilkaar/) gælder for din nøgle. Du er
selv ansvarlig for din nøgle og for at overholde Datafordelerens, Adressevælgers og Plandata.dk's vilkår.

Jega er ikke tilknyttet Plandata.dk, Plan- og Landdistriktsstyrelsen, Klimadatastyrelsen, Geodatastyrelsen eller
Datafordeleren, og ingen af dem står bag Jega.

## Kreditering

Dataenes vilkår kræver, at kilden nævnes. Jega skriver det på situationsplanen, i meddelelserne efter **Hent fra
adresse**, **Nabobygninger** (når de hentes) og **Eksportér** og i **Om Jega**:

> Indeholder data fra Klimadatastyrelsen (Danmarks Højdemodel, GeoDanmark, Danmarks Adresseregister) og
> Geodatastyrelsen (Matriklen) via Datafordeleren og Adressevælger.

Situationsplanens note om bygningsnumrene nævner BBR. **Plandata**-vinduet og det, **Kopiér** tager med, slutter med:

> Kilder: Adressevælger (Klimadatastyrelsen), Plandata.dk (Plan- og Landdistriktsstyrelsen og kommunerne) og
> Datafordeleren: Bygnings- og Boligregistret (BBR) og Matriklen (Geodatastyrelsen). Vejledende: tjek i kilderne;
> planens pdf gælder.

Lad teksterne stå, når du bruger tegningen eller teksten videre.

## Vejledende, ikke opmåling

Koter, skel og andre data er vejledende: koterne ca. ±0,1 m, skellene som på matrikelkortet. De erstatter ikke
opmåling. Kontrollér mod opmåling og officielle kilder, før der projekteres, søges byggetilladelse eller bygges efter
dem. Jega leveres uden garanti (GPL-3.0, afsnit 15 og 16 i `LICENSE`).

Plandata.dk's kort- og tabeldata er ikke juridisk bindende: lokalplanens og kommuneplanens pdf gælder (linkene står i
vinduet). Plandata.dk slås op i ét punkt, så en plan, der kun dækker en del af grunden, kan mangle. BBR er ejernes egne
indberetninger og kan være forkerte eller forældede. Jega læser ikke servitutter, tinglysning, landzonetilladelser
eller BR18.

---

## Data in Jega (English)

Jega fetches open data straight from the public services with **your own key**; nothing goes anywhere else.
Sources: Matriklen (Geodatastyrelsen), GeoDanmark and Danmarks Højdemodel (Klimadatastyrelsen) via Datafordeleren,
addresses from Danmarks Adresseregister (Klimadatastyrelsen) via Adressevælger, and the street names and house numbers
round the lot from Danmarks Adresseregister via Datafordeleren's GraphQL (with the key). **Plandata** adds Plandata.dk
(run by Plan- og Landdistriktsstyrelsen, the Danish Agency for Planning and Rural Affairs; the municipalities own most
of its layers), looked up at one point (the address point, or the middle of a lot without an address), and the
Building and Housing Register (BBR) and Matriklen's property data via Datafordeleren's GraphQL; the site plan's building
numbers are BBR's too. Jega contacts only `adressevaelger.dk`, `wfs.datafordeler.dk`, `wcs.datafordeler.dk`,
`graphql.datafordeler.dk` and `geoserver.plandata.dk` (no key); the links in the Plandata window open in your browser
only when clicked. You are responsible for your key and for the services' terms. All of it is under
[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/): the terms are at
[Klimadatastyrelsen](https://www.klimadatastyrelsen.dk/om-klimadatastyrelsen/vilkaar-og-priser),
[Geodatastyrelsen](https://gst.dk/data-og-kort/koeb-af-data-og-kort/koeb-af-matrikeldata-og-kort/vilkaar-for-brug-af-frie-geografiske-data-fra-geodatastyrelsen),
Datafordeleren for [Matriklen](https://datafordeler.dk/vejledning/brugervilkaar/ejendomsoplysninger-ebr-og-mat/) and
[BBR](https://datafordeler.dk/vejledning/brugervilkaar/bygnings-og-boligregistret-bbr/), and
[Plandata.dk](https://www.plandata.dk/webservices) (Licensvilkår), and Datafordeleren's own
[terms of use](https://datafordeler.dk/vejledning/brugervilkaar/) cover your key. The key goes in the address of every
call (`apiKey=…`), the Adressevælger token likewise: hidden by HTTPS, but an office proxy that inspects HTTPS can see
and log them; Jega's own log (`%APPDATA%\Jega\jega.log`) writes them, and the address field's text, as `***`, but the
address you choose and the lot's ids and coordinates stand in the calls it logs: look it through, and change or remove
the addresses, before you attach it anywhere public. Required
credit, kept on the site plan, in the summaries and in About: *Contains data from Klimadatastyrelsen (Danmarks
Højdemodel, GeoDanmark, Danmarks Adresseregister) and Geodatastyrelsen (Matriklen) via Datafordeleren and
Adressevælger*; in Plandata and its Copy: *Sources: Adressevælger (Klimadatastyrelsen), Plandata.dk (the Danish Agency
for Planning and Rural Affairs and the municipalities) and Datafordeleren: the Building and Housing Register (BBR) and
Matriklen (Geodatastyrelsen). Indicative: check in the sources; the plan's PDF is what counts.* Jega is not affiliated
with Plandata.dk or any of the agencies. Levels and boundaries are indicative (levels about ±0.1 m), not a survey;
Plandata.dk's data aren't legally binding (the plan's PDF is), and BBR is the owners' own reporting; no warranty
(GPL-3.0, sections 15 and 16).
