# Test data

Real data about the test case, Skagens Museum, Brøndumsvej 4, 9990 Skagen (a public museum), fetched with Jega on
21 October 2026, so the tests run without a key:

| File | What | Source |
|---|---|---|
| `skagens-museum-terrain.csv` | the terrain grid, 0.4 m, mm from the project's origin, DVR90 | Danmarks Højdemodel (Klimadatastyrelsen) via Datafordeleren |
| `skagens-museum-surroundings.json` | lots, buildings, roads and water round the lot, and the roofs on it | Matriklen (Geodatastyrelsen), Danmarks Højdemodel (Klimadatastyrelsen), GeoDanmark, via Datafordeleren |
| `skagens-museum-context.json` | the neighbouring buildings with their heights | GeoDanmark and Danmarks Højdemodel via Datafordeleren |
| `skagens-museum-siteplan*.dxf` | the site plan Jega drew from the files above, in four variants: Danish with the defaults, English with other options, from the project's origin, turned (`SiteplanGoldenTests`) | drawn by Jega |
| `skagens-museum-plandata-*.json` | Plandata's four layers at the address point, as its WFS answers them: `zone`, `ramme` (kommuneplanramme), `lokalplan`, `delomraade` (`PlandataTests`, `SiteFactsFetchTests`) | Plandata.dk (Plan- og Landdistriktsstyrelsen and the municipalities), open, recorded November 2026 |
| `skagens-museum-dar-*.json` | the address point and the house number, as Datafordeleren's GraphQL answers them (`PropertyTests`) | Danmarks Adresseregister via Datafordeleren, recorded November 2026 |
| `skagens-museum-bbr-*.json` | the buildings, floors, units, cases and their relations (`PropertyTests`) | BBR via Datafordeleren, recorded November 2026 |
| `skagens-museum-mat-*.json` | the parcels, their ejerlav and the property (`PropertyTests`) | Matriklen (Geodatastyrelsen) via Datafordeleren, recorded November 2026 |
| `skolegade-1-bbr.json` | the four BBR_Bygning and thirteen BBR_Etage nodes of Skolegade 1, 7100 Vejle (Vejle's town hall offices; lot 6,692 m²), the fields Jega reads (`BuildingRightTests`) | BBR via Datafordeleren, recorded 7 November 2026 |
| `synthetic-siteplan-all.dxf`, `synthetic-siteplan-all-turned.dxf`, `synthetic-surroundings.json` | a made-up site with every layer, its site plan north up and turned (`SiteplanAllLayersGoldenTests`) and its kept surroundings (`SurroundingsJsonTests`); `JEGA_UPDATE_GOLDEN=1` saves them again, never in a commit that only moves code | made up in the test, drawn by Jega |
| `synthetic-fetch-siteplan.dxf`, `synthetic-fetch-surroundings.json` | the site plan and surroundings `SiteFetcher.Fetch` gives for a made-up lot (Prøvevej 1, 9999 Prøveby), its date and version as placeholders (`SiteFetchOfflineTests`) | made up in the test, drawn by Jega |

The address and its point come from Danmarks Adresseregister via Adressevælger. The proposals and guidelines layers
have nothing at the museum; their tests use small answers written in the test itself.

The live tests keep nothing here: `SiteLiveTests` runs 51 public addresses written in the test. The survey
(`tools\SiteSurvey`, not a test) reads its addresses (any, also private ones) from a file outside the repository
(`JEGA_SURVEY_ADDRESSES`) and writes its reports to `JEGA_LIVE_OUT`. Neither the list nor the reports go in here.

Contains data from Klimadatastyrelsen (Danmarks Højdemodel, GeoDanmark, Danmarks Adresseregister), Geodatastyrelsen
(Matriklen), the Building and Housing Register (BBR) and Plandata.dk (the Danish Agency for Planning and Rural Affairs
and the municipalities) via Datafordeleren, Adressevælger and Plandata's WFS, under
[CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) and the services' terms (see `DATA.md` at the root). The data
are indicative, not a survey. Replace them only with data about a public
building, never a client's address.
