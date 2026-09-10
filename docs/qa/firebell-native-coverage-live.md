# Fire Bell native coverage — September 10, 2026

Source **`2c87069`** adds native placement and selection coverage for the Fire Bell's existing **16-tile response sphere**. The panel explains the range, the three-volunteer limit, and the continuing need for clean water and safe routes. This improves preparation feedback without changing dispatch, water, staffing or route policy.

The bell implements `IBuildingWithRange`; the game owns rendering, visible surfaces, preview updates and cleanup. `FireResponseCoverage` shares only surface geometry and bounded map-column enumeration with the existing 20-tile Warden display. Each faction adapter retains its own station lifecycle and range group. Preview anchors use native `BuildingAccessible.CalculateAccess()` for the current placement; finished buildings use published `Accesses[0]`. Native grouping combines existing bells with the active bell preview. Highlighting is potential coverage, not proof of a safe route.

## Native managed validation

The final command `dotnet test tests/Wildfire.Timberborn.Tests/Wildfire.Timberborn.Tests.csproj` passed **1,872 tests, zero failures or skips**. Focused coverage checks passed 20 cases before the test-class rename; the final full run includes the renamed class.

The new native template-composition test verifies exactly one bell range component and the game's preview updater. Geometry covers the 16-tile horizontal and vertical boundary and an off-level exclusion. The shared actual-native access fixture now runs both shipping faction blueprints: 16 placement combinations per faction, including translations, elevations, four rotations and compatibility-only mirroring. Seven cases per faction expose stale published preview accesses; current calculated anchors still match the native entrance and eventual finished access. The Warden's existing geometry/lifecycle checks also pass. These supplied-state tests do not render the native world.

## In-game verification

Verification used Timberborn `1.1.2.4-52e959e-xsm`, macOS / Apple M2 Pro and DevelopmentQA Release. All **45 installed files** matched the build/source hashes after deployment. One controller owned the game and copied save. Timberborn launched normally **without CLI arguments**.

`QA-FireBell-Coverage955` is an exact copy of the previously contained `QA-FireBell-ReactionOutcome955`. The game remained paused at tick 955 throughout this UI check.

- Selecting the existing finished, staffed bell rendered native gold coverage tiles across visible ground and terraces. The panel displayed the localized 16-tile/three-volunteer explanation without clipping.
- Deselecting the bell removed the overlay.
- Selecting the bell through the normal Water construction menu showed coverage for a green placement preview. Moving it east and then across the river updated the combined coverage; rotation changed the preview entrance without a stale overlay.
- Further rotations and positions exercised an invalid footprint and a higher terrace. Native placement feedback continued to show the invalid or disconnected-building condition while coverage remained geometric.
- Exiting the placement tool removed preview coverage. No additional building was placed.

`QA-FireBell-CoverageLoaded955` and `QA-FireBell-CoverageInspected955` are exclusive native save copies before and after inspection. Comparison against the original fixture verifies complete packed fire/transport equality, all nonempty native inventory goods, and every native entity identity. The finished bell's entire saved entity was unchanged during inspection. Water remained 299; the previously rescued pine remained alive with two-log yield, fuel 6/8/8 and no heat/fire.

The Player log contains no exception, dispatch failure or mobilization failure. The game was closed through its native menu and the controller lock released.

## Evidence and limits

Local evidence is in `qa-evidence/firebell-coverage-2026-09-10/`: final native test/deploy logs, installed hashes, fixture provenance, exclusive-save receipts, `comparison.json` with **seven passing bounded checks**, and screenshots `selected-bell.png`, `preview-east.png`, `preview-west-rotated.png`, `preview-high-terrace.png` and `preview-cleared.png`.

This run proves the displayed coverage and its cleanup in a loaded native colony. It does not establish newly constructed multi-bell union behavior, every platform/visible-level combination, or a response at the exact range edge. The visual footprint alone does not establish route safety. Natural ignition, prevention, remaining interruption/fairness cases, representative performance and clean package acceptance remain open.
