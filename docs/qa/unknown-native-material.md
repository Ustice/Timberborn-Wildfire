# Unknown native material and reload

The September 11 native check verifies the explicit unknown import profile. Spec-based building, tree, crop and stored-good adapters no longer invent generic fuel for missing catalog entries. They retain occupied cells and target IDs, and use the unknown material companion with zero capacity. Explicit generic fixture constructors still provide their requested material.

Known physical goods can contribute fuel inside an unknown building. The copied district center contained 14 Log, 3 Plank, 222 Berries and 151 Water: its body contributed zero, Log contributed two, and Plank one. The gatherer flag with no stock imported zero fuel. Three known small warehouses retained two fuel each, and the new Canola imported two. All native inventories matched the source copy.

The first draft exposed a legacy reload defect: an unknown building's composite was reconstructed from current stock instead of retaining spent GPU fuel. The final reload now accepts positive known-stock contributions even when the enclosing body uses the unknown profile. An empty unknown body still contributes zero and loses any historical generic fallback fuel through the existing occupancy reconciliation. Heat and wetness survive that removal.

## Executed evidence

- Four unknown-adapter regressions failed against the old fallback, then passed. Two depleted composite reload regressions failed against the first draft, then passed for remaining fuel zero and one.
- Final native-assembly suite: **1,936 passed, zero failed or skipped**. No shader changes.
- Local Release deployment matched all **45** tracked source/build artifacts. Timberborn launched normally, without game arguments.
- `QA-Unknown-FreshImport` was an exact copy of the earlier disposable native colony fixture with no Wildfire runtime snapshot. Native save `QA-Unknown-Initial0` captured fresh import at tick zero.
- The paused reload fixture changed only two packed cells: district-center fuel one with heat seven/wetness two, and historical generic gatherer fuel fifteen with the same ambient fields. No native entity or inventory was authored.
- Native `QA-Unknown-ReloadBeforeFix0` reproduced the unwanted district-center refill to three. Loading the identical fixture on the corrected build produced `QA-Unknown-ReloadFixed0`: district fuel one; empty gatherer fuel zero; both ambient fields preserved. Only the gatherer cell differed from the supplied snapshot. All other **114,999** cells, transport and fire metadata, non-FIRE snapshot rows, and native inventories matched exactly.

Ignored local evidence is under `qa-evidence/unknown-material-2026-09-11/`: fixture manifests, `prepare-reload.py`, `check-reload.py`, before/after native reports, red/green test logs, deployments and artifact parity. Native save request logs remain under `qa-evidence/live-registration-2026-09-11/`.

This verifies fresh legacy import and a paused reload boundary. It does not activate owned material lifecycle publication, prove stock delivery accounting during play, or assign burn tuning to uncatalogued buildings. Existing native body accounting is separate from the material companion tested here.
