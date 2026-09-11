# Native owned colony capture

The development-only `TimberbornOwnedImportDiagnostics` performs one read-only capture after the first settled parallel tick in a loaded world. It publishes no simulator, bindings, inventory or consequence history. Release-policy builds omit it; a release-policy build passed with zero warnings/errors, and inspection of its assembly confirmed both probe classes are absent.

The first real colony probe exposed an empty native terrain column: Timberborn creates a `(floor=0, ceiling=0)` base sentinel whenever the bottom voxel is air, including below floating terrain. Owned environment capture now skips that sentinel because it has no solid voxel supporting soil. Other empty, overlapping and out-of-domain terrain columns still reject.

Two regression cases failed with the original exception before the fix. All 1,921 native tests pass after it. All 45 deployed files matched. Normal GUI loading of `QA-OwnedCapture-Started` and three native ticks reached the next capture stage without the terrain exception (`QA-OwnedCapture-EmptyBaseFixed`, tick 6).

Evidence: `qa-evidence/live-registration-2026-09-11/owned-empty-column-{red,green,native}.log` and `empty-column-parity.json`.

## Native placement reservations

The next failure came from `OccupyAllBelow`: native positioning appends occupied cells down to z0, including below an authored block with no occupation. The footprint validator now accounts for those native placement reservations while assigning material slots only to authored occupied blocks. Underground reservation depth does not create fuel or change local material identity.

A regression failed before the fix and passes at three placement heights, all four rotations and both flip modes. All 1,922 native tests pass. All 45 deployed files matched. Normal GUI load and three native ticks reached inventory capture without the footprint exception (`QA-OwnedCapture-BelowFootprintFixed`). Evidence is in `owned-below-footprint-{red,green,native}.log` and `below-footprint-parity.json`.

## Complete native observation

Construction inventories remain attached after native building completion. Capture now declares them through the exact `ConstructionSite.Inventory` reference, preserving their role and physical quantities separately from warehouse/output stock. The declaration first exposed these inventories without admitting them as ordinary stock. The subsequent separation below admits their topology while keeping structural stock distinct.

All 1,923 native tests pass. All 45 deployed files matched. Normal GUI loading and three native ticks completed capture: **165,000 cells, 953 bodies**, with no excluded bodies. The read-only compiler probe reports **188 material composition failures**: 178 unknown body profiles and 10 unsupported inventory compositions. `owned-construction-role-native.log` records exact grouped specs. `QA-OwnedCapture-ConstructionRole` saved at tick 12 with 835 existing damage targets and no burning cells.

## Construction accounting separation

`ConstructionSite` declarations are now supported on constructed bodies. Their native stock remains captured for exact observation and restore evidence, but it adds no stored-good material part. Initial body accounting must explicitly exclude that stock because construction costs already supply structural accounting; selecting it again as physical stored stock rejects.

The owned inventory adapter returns a distinct excluded row for construction stock, independently of enabled state, and refuses ordinary withdrawals from it. The shared storage sink requires that exclusion to match the construction role exactly, preserves the complete declaration topology, and does not report intentional exclusion as unavailable stock. Other inventory rows retain normal withdrawal behavior.

All **1,930 native tests** pass. Regression cases cover material duplication, structural cost accounting, enabled/disabled actual native inventory reads and attempted withdrawals, unchanged reservations/stock/counters, and forged or missing exclusions rejected before withdrawal. The first disabled-inventory fixture failed during native reservation setup; its corrected setup reserves while enabled before exercising actual native Disable.

All 45 deployed files matched. Normal GUI loading and three native ticks completed full colony capture again: **953 bodies, 178 remaining material failures, 10 construction rows explicitly excluded**. The six construction inventories serialized by this save remained exactly unchanged before/after observation. Native templates also instantiate construction inventories not represented as saved rows, so the live and serialized counts are intentionally distinct. `QA-OwnedCapture-ConstructionAccounting` saved at tick 15. Evidence: `construction-accounting-final-tests.log`, `construction-accounting-native.log`, `construction-accounting-checks.json`, and `construction-accounting-parity.json`.

## Current boundary

The subsequent [inert-owner route](passive-owned-material.md) admits 78 native bodies with zero material and no effect budget. The same 953-body colony now reports 100 material failures, all unknown profiles in the remaining building/vegetation routes. Its complete existing legacy snapshot and inventories survived reload unchanged.

[Complete colony material capture](owned-colony-materials.md) subsequently resolved those remaining definitions and Warden inventory readback. The 953-body colony now captures with zero material failures; owned production lifecycle activation remains separate work.

Complete native observation is verified for this copied Iron Teeth colony. This is not owned simulator activation or complete consequence delivery. Unknown body profiles, station inventory integration and owned structural repair remain explicit integration gaps. The construction readback proof does not claim live owned fire withdrawal or repair. The production initializer still uses its existing legacy dispatch.
