# Contributing to Jega

Issues and pull requests are welcome, most of all from people who use Jega on real projects. How Jega is built is in
[docs/ARCHITECTURE.md](docs/ARCHITECTURE.md); read its invariants (§10) before a change to `Jega.Revit`. Adding a field
from Datafordeleren's GraphQL to Plandata is step by step in [docs/ADD-A-FIELD.md](docs/ADD-A-FIELD.md).

## Never a client's address

Issues are public. Never put a client's address in an issue, a screenshot, an attached `jega.log`, a DXF or CSV, a
test, test data or a commit message. Show the same thing with a public address: the test case, **Skagens Museum,
Brøndumsvej 4, 9990 Skagen**, or Vejle Rådhus, Skolegade 1, 7100 Vejle. Test data lives in
`tests/Jega.Core.Tests/Data/`: Skagens Museum (`skagens-museum-*`), Vejle Rådhus (`skolegade-1-bbr.json`) and made-up
sites (`synthetic-*`); never anything else. A key never goes into the code: the live tests read it from an environment
variable (below).

## Reporting a bug

Open an issue with Jega's version (About, at the bottom), Revit's version, what you did, what you saw and what you
expected. Attach `%APPDATA%\Jega\jega.log` (Settings > Jega > Open the folder) once you have looked it through. Only
the key, the token and the address field's text are `***` in it: the address you chose and the lot's ids and
coordinates stand in the calls it logs, beside view names, paths and error texts. Change or remove the addresses
first (the public test addresses above will do). Never send your key or `settings.json`.

## Build

You need the .NET 8 SDK. `Jega.Revit` also needs Revit 2025's `RevitAPI.dll` and `RevitAPIUI.dll`, by default from
`C:\Program Files\Autodesk\Revit 2025`; give another folder with `-p:RevitDir=<folder>`. They must be from Revit
2025.4 or earlier: Revit 2025.5 and 2026.5 run .NET 10, and the build stops with CS1705 (ARCHITECTURE §9).
`Jega.Core` and its tests need no Revit.

```
dotnet build Jega.sln -c Release                            # everything; needs Revit 2025's API (above)
dotnet build src/Jega.Core/Jega.Core.csproj -c Release      # Core only, no Revit
dotnet build src/Jega.Revit -c Release -p:DeployToRevit=true   # into Revit (below); close Revit first
powershell -ExecutionPolicy Bypass -File tools/Pack.ps1 -Require2027   # a release: zip and installer in dist/
```

A release needs the .NET 10 SDK and Revit 2027's API as well (`-Require2027` stops without them). Pack takes Revit
2025's API from the environment variable `RevitDir`, not from `-p:RevitDir` (ARCHITECTURE §9). Revit 2027's API is
taken from `C:\Program Files\Autodesk\Revit 2027`, or from the environment variable `RevitDir2027`
(`-p:RevitDir2027` for a plain build); `-p:Jega2027=false` leaves the 2027 build out.

- **Warnings are errors** in `Jega.Core` and `Jega.Revit`: a build with a warning fails.
- **Build what you share as Release.** A Debug build writes your source folder into `Jega.dll`, and About shows it.
  Release builds name the source `/_/` (`PathMap` in `Directory.Build.props`), in the DLLs, the PDBs and the stack
  traces in `jega.log`.
- **`-p:DeployToRevit=true`** puts the build into Revit as the installer does: an Autodesk bundle,
  `%APPDATA%\Autodesk\ApplicationPlugins\Jega.bundle\`, with `PackageContents.xml` for Revit 2025 and 2026 (and 2027
  when it is built), the DLLs
  (no PDBs) in `Contents\`, and `Contents\2025\Jega.addin` and `Contents\2026\Jega.addin` pointing at them by the
  relative path `..\Jega.dll`. It also removes a `Jega.addin` and `Jega\` folder left in
  `%APPDATA%\Autodesk\Revit\Addins\2025\` by earlier deploys, so Revit doesn't load Jega twice. With Revit open the
  copy fails and the build says so. Revit 2027 is built only where the .NET 10 SDK and Revit 2027 are found
  (ARCHITECTURE §9).
- **A release** is `tools/Pack.ps1`: a Release build staged as the bundle in `dist/stage/`, checked (no PDBs, no
  stray DLLs, no user's folder in any file), zipped as `dist/Jega-<version>-bundle.zip`, and built into
  `dist/Jega-setup.exe` from `tools/Jega.iss` with Inno Setup 6 (`winget install JRSoftware.InnoSetup`;
  `-NoInstaller` skips that step). The installer has the same name for every version, so the release's
  `releases/latest/download/Jega-setup.exe` always works; the version is in its file properties. `dist/` is
  git-ignored.
- **The version** is set once, in `Directory.Build.props` (`1.0.0`).

## Test

```
dotnet test tests/Jega.Core.Tests     # Core's tests; no Revit needed
dotnet test Jega.sln                  # the same, but builds Jega.Revit too: needs Revit 2025's API (above)
```

- The tests cover `Jega.Core`: about 1,700, in some seconds, without a key or a network. Anything in `Jega.Revit` is
  tried by hand in Revit: say in your pull request what you tried, and in which Revit. Revit's decisions are made in
  Core (ARCHITECTURE invariant 24), so a new rule gets its test there.
- **Some tests read the source**, as Revit can't run in a test: every `catch` logs or says why not (`LogTests`), every
  question goes through `Ui.Ask` (`QuestionTests`), no `Document` in a static field (`HeldDocumentTests`), and the docs
  name only code that is there (`DocsTests`): rename a file or a member (`Type.Member`) that a code span or a C# block
  of the docs (`docs/`, the READMEs, this file, the CHANGELOG's coming version) names, and the test fails until the
  docs say the new name. It checks names, not what the text says of them, and other blocks (`xml`, `mermaid`) aren't
  read: look at those by hand.
- **Golden files** (`tests/Jega.Core.Tests/Data/*.dxf`, `synthetic-surroundings.json`,
  `synthetic-fetch-surroundings.json`) hold the site plan character
  for character: a change meant only to tidy the code leaves them as they are. A change meant to change the drawing
  saves them again with `JEGA_UPDATE_GOLDEN=1`, in a commit of its own.
- **`LiveTests`** fetch from the real services. Without their environment variables they show as skipped:
  - `JEGA_DATAFORDELER_KEY`: your Datafordeler key. Fetches the test case and compares it with the stored data.
  - `JEGA_LIVE_ADDRESS` (with the key): any public address, for a look; nothing is checked.
  - `JEGA_LIVE_OUT`: the folder for the files (else `%TEMP%`). `JEGA_LIVE_EAVES=1` and `JEGA_LIVE_SETBACK` (m) for
    the address above.
- **`tools/SiteSurvey`** runs Plandata (`SiteFacts`) and Load from Address on a list of addresses against the real services, as a
  survey (`tools/SiteSurvey/README.md`): the check after a change to a source, a field or the sheet.

## Code and texts

- **Code and comments are in English. The user interface is Danish by default** (a project that hasn't chosen a
  language speaks Danish) and English when the project chooses it in Settings.
- **Comments say why**, never what the code says: a trap in Revit or a service, a decision, a unit or a sign. At most
  three lines; no history (names, dates, "before"), which belongs in the commit message. `///` only on public members
  of `Jega.Core`, `//` everywhere else.
- **Every text the user sees is in resx**, never in the code: `Strings.resx` (English) and `Strings.da.resx`
  (Danish), in `src/Jega.Revit/Resources/` or `src/Jega.Core/Resources/`, by where it is used. A new text goes into
  both, under the same key, beside its kin (not at the end of the file). One whole sentence per entry, never glued
  from pieces. The rules are in [ARCHITECTURE §7](docs/ARCHITECTURE.md#7-texts).
- **The Danish words** follow [docs/GLOSSARY.da.md](docs/GLOSSARY.da.md). Revit's own names (Toposolid, Project Base
  Point, Detail Line …) stay in English in both.
- **The site plan's layer names** are Danish and the same in every language (`src/Jega.Core/Siteplan/SiteplanLayers.cs`).
  A new layer needs its name for Settings > Layers (`Layer_<NAME>`) in both resx of `Jega.Revit`; a test catches a
  missing one.
- **Files go in the folder of their subject** (ARCHITECTURE §2); the namespace stays `Jega.Core` or `Jega.Revit`.

## Pull requests and commits

- **One change per commit**, with a message that says what changed and why. One subject per pull request. A move of
  code changes no behaviour (the tests and golden files stay as they are); a fix comes with a test that failed before.
- The tests must pass, and new behaviour in `Jega.Core` gets a test.
- Contributions are published under GPL-3.0, with the additional permission in [NOTICE](NOTICE) to convey Jega
  combined with Revit and its API, as the rest of Jega.
