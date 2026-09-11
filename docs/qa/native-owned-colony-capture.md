# Native owned colony capture

The development-only `TimberbornOwnedImportDiagnostics` performs one read-only capture after the first settled parallel tick in a loaded world. It publishes no simulator, bindings, inventory or consequence history. Release-policy builds omit it.

The first real colony probe exposed an empty native terrain column: Timberborn creates a `(floor=0, ceiling=0)` base sentinel whenever the bottom voxel is air, including below floating terrain. Owned environment capture now skips that sentinel because it has no solid voxel supporting soil. Other empty, overlapping and out-of-domain terrain columns still reject.

Two regression cases failed with the original exception before the fix. All 1,921 native tests pass after it. All 45 deployed files matched. Normal GUI loading of `QA-OwnedCapture-Started` and three native ticks reached the next capture stage without the terrain exception (`QA-OwnedCapture-EmptyBaseFixed`, tick 6).

Evidence: `qa-evidence/live-registration-2026-09-11/owned-empty-column-{red,green,native}.log` and `empty-column-parity.json`.

## Native placement reservations

The next failure came from `OccupyAllBelow`: native positioning appends occupied cells down to z0, including below an authored block with no occupation. The footprint validator now accounts for those native placement reservations while assigning material slots only to authored occupied blocks. Underground reservation depth does not create fuel or change local material identity.

A regression failed before the fix and passes at three placement heights, all four rotations and both flip modes. All 1,922 native tests pass. All 45 deployed files matched. Normal GUI load and three native ticks reached inventory capture without the footprint exception (`QA-OwnedCapture-BelowFootprintFixed`). Evidence is in `owned-below-footprint-{red,green,native}.log` and `below-footprint-parity.json`.

## Current boundary

The next colony capture failure is an inventory without a supported owning role. The disposable colony retains construction inventories on finished player-built buildings; declaration support is being completed before composition or owned production dispatch is enabled.
