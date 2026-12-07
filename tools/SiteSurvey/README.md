# SiteSurvey

Runs Plandata (`SiteFacts`) and Load from Address against the real services on a list of addresses kept outside the
repository (the list and everything written stay where the variables point, never in the repository). Nothing is asserted:
it is a survey, not a test, and `dotnet test` never runs it. It is in `Jega.sln` and built with it, so a change to
Core that breaks it fails the build; it reads Core's internals (`InternalsVisibleTo`). Run it after a change to a
source, a field or the sheet (`docs/ADD-A-FIELD.md`): it shows which parts fail, how often and why.

Every run needs a Datafordeler key in `JEGA_DATAFORDELER_KEY`; the key is never written. Reports go to `JEGA_LIVE_OUT`
(default: the temp folder).

```
dotnet run --project tools\SiteSurvey -- <sheets|load|cadastre|pick>
```

| Run | Reads | Writes to `JEGA_LIVE_OUT` |
|---|---|---|
| `sheets` | `JEGA_SURVEY_ADDRESSES` | per address as `SiteLiveTests` does it: the address search, `Plandata.Fetch` and `FetchExtras`, `Property.Fetch`, `SiteFacts` and the sheet in Danish, timed. `site-NNN-*.txt` per address, `site-parts.tsv` (a line per part), `survey-summary.tsv` (a line per address), `survey-stats.txt` (the parts' counts and reasons, grouped, and the times) |
| `load` | `JEGA_SURVEY_ADDRESSES` | Load from Address as Revit's address window runs it (`AddressWindow`): the point, the lot, the finest grid that fits, `SiteFetcher.Fetch` with a new project's options beside `FetchFacts`. `load-summary.tsv` (a line per address, rewritten after each), `load-stats.txt`, `dxf\` (ten telling DXFs) |
| `cadastre` | `JEGA_SURVEY_CADASTRE` | Matriklen's search for each text: what `SearchAddress` offers, the first lot's point and whether `Lot` finds the lot under it. `cadastre.tsv` |
| `pick` | `JEGA_SURVEY_PICK` (the file to write), `JEGA_SURVEY_SEED` and `JEGA_SURVEY_EXCLUDE` (optional) | a list for `sheets` and `load`: addresses inside Plandata's polygons (lokalplanforslag, sommerhusområde, oversvømmelse, kulturmiljø), in landzone and round towns over the country, from DAR's address points within a box, each checked to lie inside its polygon. The list, and `<file>.log` beside it. `JEGA_SURVEY_SEED` gives other addresses (the default seed is fixed, so a list can be made again); `JEGA_SURVEY_EXCLUDE` is an earlier list whose addresses are never picked again |

The address list: one address per line (`Skolegade 1, 7100 Vejle`); after a tab, optionally a category and after
another a note (for a proposal `plannr|plannavn`, to check that it is found). Empty lines and lines starting with `#`
are skipped. A matrikel text (`225 Skagen Bygrunde`) takes the first lot offered in `load`. The cadastre list: one text
per line, `#` for a comment.
