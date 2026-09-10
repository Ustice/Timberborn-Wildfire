# Fire Bell mobilization — September 10, 2026

Source `ed5a3e0` connects the ordinary staffed Fire Bell and workplace consent controls to physical, finite river-water response. Source `0cbb0c1` corrects the new intake's native reload footprint. The final positive run, protected-workplace control, live consent cancellation and extinguished-scene reload all used `0cbb0c1`, installed as a local development Release on macOS / Apple M2 Pro, Timberborn `1.1.2.4-52e959e-xsm`. All 45 deployed files matched source/build hashes. The full native suite passed **1,860 tests, zero failures or skips**. No shader changed.

This is one normal recruitment/response loop around a **QA-seeded incident**. It does not certify natural ignition, the complete brigade policy, visuals, performance or a release package. Timberborn was launched normally without command-line arguments; the QA admission fixture remained disabled (`admissions_enabled=false`, `offer=none`). File-bridge commands only observed state, controlled simulation speed and created exclusive copied saves during these response runs.

## Setup and implemented behavior

The starting settlement comes from [normal bell construction, keeper arrival and workplace opt-in](firebell-preparation-live.md). The staffed bell is at native `(16,18,4)`; the consenting Lumberjack Flag employs Ibuax. The fixture uses a 20-hour workday. No command assigns either worker, teleports a responder, creates a water source or supplies water in this experiment.

The copied `QA-FireBell-Reload841` save had SHA-256 `20cac89bf55bed05dfe27dd4da55df031828432551b79fc108414f0315a9e48b`. Offline preparation removed its empty, unreferenced old QA intake and seeded only ground-cell heat/burning for a healthy pine at `(23,10,4)`: cell 21023 changed from packed value 4872 to 13224 (fuel 8, heat 10, burning 1). Upper cells 26023 and 31023 stayed unlit with fuel 8. Resources, workers, buildings and consent were preserved. The resulting `QA-FireBell-NormalIncident841`, also copied byte-for-byte as `QA-FireBell-FinalPositive841`, has SHA-256 `2a6abc2eed1125cdbedd36f5b47fdd64f7f8499b974fa1ec552786eb38747be5`.

Normal mobilization requires a keeper physically at an operational bell during work hours, a consenting workplace in its district, safe routes to a reachable clean shore and fire approach, and accessible storage capacity for unused water. It discovers and creates a native owned `Wildfire.NaturalWaterIntake` automatically. The final run created one at native `(30,14,2)`, with dry working shore `(30.5,3,13.5)` in Unity coordinates. Ownership and native finite collection use the same resource transaction boundary as the earlier explicit QA prototype. Drinking storage is not drawn down; stored-water fallback is still absent.

The implementation bounds simultaneous responders to three per bell and searches within sixteen units. This single-worker run does **not** establish those limits or competition between bells as live evidence. Workplace arbitration decides when the employee accepts the offer. Authorization is rechecked during the trip; retained-water recovery remains independent of consent. The bell panel now reports waiting, mobilization and response state.

## Matched positive and protected-workplace runs

The corrected-build positive and control start checkpoints match all **115,000 packed fire cells**, dimensions and tick. The control's only player intervention before advancing was unchecking the donor workplace's volunteer checkbox.

| Native checkpoint | Observed response and outcome |
| --- | --- |
| `QA-FireBell-FinalStart841` | Idle employee; 297 total native inventory/carried Water; ground fire seeded; one automatically discovered empty intake. |
| `QA-FireBell-FinalBucket849` | Employee physically approaching the fire, carrying exactly one Water in responder equipment; total Water 298; return bound to the native medium tank. |
| Application at tick 851 | Shared simulator diagnostics record the positive Water change. |
| `QA-FireBell-FinalApplied854` | Bucket consumed; total Water 297; ground heat 0, water 2, burning 0; all three tree cells retain fuel 8. Native workplace behavior has resumed at the same Lumberjack Flag. |
| `QA-FireBell-FinalStable864` | Pine alive, two-log yield intact, no remaining fire or borrowed trip. Every ordinary Water inventory goods list matches the positive start. Other colony activity continued. |
| `QA-FireBell-Protected864` | No Water pickup; total Water 297; the same pine is dead with zero log yield and fuel 0 in all three cells. |

The final positive native behavior is `WaitInsideIdlyWorkplaceBehavior` at the original donor, with no borrowed executor state or assigned return. The panel reads “Watching: no safely reachable fire.” The physical responder starts from its actual workplace and moves through native executors; no explicit borrowed-duty offer or source-creation command is involved.

## Consent withdrawal and water recovery

A separate unchanged initial fixture was advanced directly to `QA-FireBell-LiveBucket849`. The employee carried one Water, total Water was 298 and cancellation was false. Without reloading, unchecking the donor's native checkbox produced `QA-FireBell-LiveRevoked849`: consent false, cancellation true, bucket still present.

By `QA-FireBell-LiveRecovered854`, the tank had received exactly one Water, total Water remained 298, responder equipment was empty and ordinary donor work had resumed. The fire still burned with zero cell water; the entire advance log reported no positive Water application. This isolates actual live consent withdrawal from the separate policy that cancels loaded trip intent.

## Reload failure, correction and exact comparisons

The first implementation completed a physical response but failed when reloading its saved intake during a carried-bucket trip. Native `TerrainPhysicsPostLoader.RemoveBlockObjects` threw a `NullReferenceException`. Inspection of the installed game's IL showed that an empty block occupation never entered native terrain-validity indexing. The subsequent removal path assumed a labeled entity, which the intake also lacked.

`0cbb0c1` gives the production intake a minimal `Bottom` occupation, native label and `Overridable=true`. The exact formerly failing `QA-FireBell-Bucket849` then loaded successfully. `QA-FireBell-BucketReloadFixed849` preserved all 115,000 packed fire cells, every nonempty native inventory goods list, source identity and serialized source water exactly. Loaded intent subsequently recovered its unused bucket. Actual construction overriding the intake remains unverified.

The final completed scene also reloaded successfully: `QA-FireBell-FinalStable864` and `QA-FireBell-FinalReload864` match all fire fields, every nonempty native inventory goods list and the intake record exactly. The entire corrected-build Player log contains no exception, dispatch failure or mobilization failure. The first build's failing log is retained separately; it is not counted as clean evidence.

## Evidence and remaining gates

Local evidence is under `qa-evidence/firebell-mobilization-2026-09-10/`: fixture recipe, installed hashes, test/deploy logs, full Player logs for both revisions, native IL, exclusive-save receipts, extracted checkpoint records, and `compare.py` / `comparison.json` with 25 passing checks. Native saves are in the copied `QA Generated Folktails 2026-09-10` settlement. The game was closed and the QA controller lock released afterward.

The [shared-intake follow-up](firebell-shared-intake-live.md) retains bounded pending offers, verifies three-of-four recruitment and loaded keeper cancellation, and corrects collection after a native column drains. It also exposes a containment timing gap in a later incident. Remaining gates include competing bells and broader worker policy; intake lifecycle and construction replacement; blocked or tainted shores; full/deleted return storage; repeated and elevated targeting; explicit stored-water policy; readable range/cancellation feedback and visible response equipment; prevention and natural ignition; broader material lifecycle; representative performance; and clean packaged two-faction acceptance.
