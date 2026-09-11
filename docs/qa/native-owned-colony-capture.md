# Native owned colony capture

The development-only `TimberbornOwnedImportDiagnostics` performs one read-only capture after the first settled parallel tick in a loaded world. It publishes no simulator, bindings, inventory or consequence history. Release-policy builds omit it; a release-policy build passed with zero warnings/errors, and inspection of its assembly confirmed both probe classes are absent.

The first real colony probe exposed an empty native terrain column: Timberborn creates a `(floor=0, ceiling=0)` base sentinel whenever the bottom voxel is air, including below floating terrain. Owned environment capture now skips that sentinel because it has no solid voxel supporting soil. Other empty, overlapping and out-of-domain terrain columns still reject.

Two regression cases failed with the original exception before the fix. All 1,921 native tests pass after it. All 45 deployed files matched. Normal GUI loading of `QA-OwnedCapture-Started` and three native ticks reached the next capture stage without the terrain exception (`QA-OwnedCapture-EmptyBaseFixed`, tick 6).

Evidence: `qa-evidence/live-registration-2026-09-11/owned-empty-column-{red,green,native}.log` and `empty-column-parity.json`.

## Native placement reservations

The next failure came from `OccupyAllBelow`: native positioning appends occupied cells down to z0, including below an authored block with no occupation. The footprint validator now accounts for those native placement reservations while assigning material slots only to authored occupied blocks. Underground reservation depth does not create fuel or change local material identity.

A regression failed before the fix and passes at three placement heights, all four rotations and both flip modes. All 1,922 native tests pass. All 45 deployed files matched. Normal GUI load and three native ticks reached inventory capture without the footprint exception (`QA-OwnedCapture-BelowFootprintFixed`). Evidence is in `owned-below-footprint-{red,green,native}.log` and `below-footprint-parity.json`.

## Complete native observation

Construction inventories remain attached after native building completion. Capture now declares them through the exact `ConstructionSite.Inventory` reference, preserving their role and physical quantities separately from warehouse/output stock. They remain unsupported for owned material composition until construction-material accounting and effects are integrated; this declaration does not count them twice or authorize consumption.

All 1,923 native tests pass. All 45 deployed files matched. Normal GUI loading and three native ticks completed capture: **165,000 cells, 953 bodies**, with no excluded bodies. The read-only compiler probe reports **188 material composition failures**: 178 unknown body profiles and 10 unsupported inventory compositions. `owned-construction-role-native.log` records exact grouped specs. `QA-OwnedCapture-ConstructionRole` saved at tick 12 with 835 existing damage targets and no burning cells.

## Current boundary

Complete native observation is verified for this copied Iron Teeth colony. This is not owned simulator activation or complete consequence delivery. The unknown profiles and unsupported construction/station inventory routes remain explicit integration gaps. The production initializer still uses its existing legacy dispatch.
