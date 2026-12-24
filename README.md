# OptiStruct ETABS Helper — source development preview

**NOT FOR CONSTRUCTION. This is a source-only development snapshot, not a qualified production release or a downloadable installer.** The source is intended for continued independent engineering verification. Missing, stale, ambiguous, or unqualified evidence must not be interpreted as a design pass.

## Current scope

- Category-based Windows WPF navigation: Home dashboard, Seismic, Loads, Model Tools, Detailing, Advanced and Reports. The Home dashboard does not duplicate tool entries (31 distinct routes).
- Seismic setup and reviews: mass source, stiffness, modal results and participation, periods and principal-axis studies, response spectrum, torsional irregularity, drift/displacement, base-shear share and wall density. Indian, US and Eurocode reference profiles are separate; current-edition coverage, code applicability and complete design validation remain open. Upper/lower-bound studies are review-only; variant writes and solves are not qualified.
- Loads: wind, combinations, equivalent signed gravity loads and thickness review, loading diagrams. Named shell uniform-load-set rows are kept separately from direct assignments, with native units and signs; completeness and load transfer are NOT CHECKED.
- Model tools: per-end secondary beam review/preview, member end releases, read-only mesh inventory and trial mesh planning. The release writer and automatic mesh assignment are not qualified for production; no generic automatic assignment is enabled by these preview features.
- Detailing: numbered beam plans (configurable anchored line tolerance and alternative vertical order), draft reinforcement cages, section and schedule exports, confinement and shortening screening. Draft marks do not change ETABS identities; design/detailing adequacy and native CAD review remain open.
- Reports: standalone HTML/DOCX/PDF report writer preserves calculation inputs and results, separately captured provenance and snapshot digests. DOCX/PDF use desktop Microsoft Word; actual rendering/pagination and OneNote integration remain unqualified.

The [coverage ledger](docs/engineering/STRUCTDESK_PARITY.md) maps the 20 reference workflows, all represented at the feature-route level. **None has verified complete end-to-end reference parity.** An independent implementation is maintained; the reference application, source archive, licensed standards texts and commercial binaries are not redistributed.

## Build and offline tests

Windows x64, .NET 8 Desktop Runtime/SDK and the vendor-installed ETABS 24 API are required to build the main plugin. ETABS licensing remains entirely under the vendor's normal terms. No vendor API DLL, model database, private QA archive, installer executable or protected standards document is included.

```powershell
dotnet build .\csietabsplugin.csproj -c Release "-p:EtabsApiPath=C:\Program Files\Computers and Structures\ETABS 24\ETABSv1.dll"
dotnet run --project .\src\EtabsWindAutomation.SmokeTests\EtabsWindAutomation.SmokeTests.csproj -c Release
dotnet build .\src\Etabs24Checks\Etabs24Checks.csproj -c Release
dotnet run --project .\src\Etabs24Checks\Etabs24Checks.csproj -c Release -- --detail-report-offline
dotnet run --project .\src\Etabs24Checks\Etabs24Checks.csproj -c Release -- --typed-offline
dotnet run --project .\src\Etabs24Checks\Etabs24Checks.csproj -c Release -- --mesh-offline
dotnet run --project .\src\Etabs24Checks\Etabs24Checks.csproj -c Release -- --hub-offline
```

The output assembly is `bin/Release/net8.0-windows/EtabsHelper.Plugin.dll`. Do not replace an existing installed plugin or run model-changing commands with this preview. Native checks must use a separately approved disposable QA model in a licensed ETABS session; verify and preserve the actual active model and solver settings.

See [validation and limitations](docs/engineering/VALIDATION.md). Passing builds, numerical fixtures, offscreen UI or previous native sample results do not independently establish code compliance or authorize production deployment.

## Source and third-party terms

The repository is being made available as a development snapshot by its owner. No additional license grant is asserted here. CSI ETABS and vendor assemblies are subject to their respective license terms; obtain them through authorized vendor channels. Engineering references have their own copyright and licensing. This repository is not affiliated with CSI or the reference product.