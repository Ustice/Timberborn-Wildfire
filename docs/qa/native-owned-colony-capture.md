# Native owned colony capture

The development-only `TimberbornOwnedImportDiagnostics` performs one read-only capture after the first settled parallel tick in a loaded world. It publishes no simulator, bindings, inventory or consequence history. Release-policy builds omit it.

The first real colony probe exposed an empty native terrain column: Timberborn creates a `(floor=0, ceiling=0)` base sentinel whenever the bottom voxel is air, including below floating terrain. Owned environment capture now skips that sentinel because it has no solid voxel supporting soil. Other empty, overlapping and out-of-domain terrain columns still reject.

Two regression cases failed with the original exception before the fix. All 1,921 native tests pass after it. All 45 deployed files matched. Normal GUI loading of `QA-OwnedCapture-Started` and three native ticks reached the next capture stage without the terrain exception (`QA-OwnedCapture-EmptyBaseFixed`, tick 6).

Evidence: `qa-evidence/live-registration-2026-09-11/owned-empty-column-{red,green,native}.log` and `empty-column-parity.json`.

## Current boundary

The colony capture next rejected a mismatch between projected local slots and native positioned occupied blocks. The terrain fix does not establish complete colony capture or activate owned production dispatch.
