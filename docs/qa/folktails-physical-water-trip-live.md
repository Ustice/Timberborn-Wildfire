# Folktails physical water trip — September 10, 2026

Installed gameplay source `88318c7`, local Release on macOS / Apple M2 Pro, Timberborn `1.1.2.4-52e959e-xsm`. The explicit [finite-water prototype](folktails-finite-water-sortie.md) now has native proof of river pickup, suppression, resumption of ordinary work, and unused-bucket recovery after reload. Normal Fire Bell controls and complete tree containment remain unfinished.

## Disposable preparation

Authoring commits `5d3e49e` and `1c58072` extend the bounded clearing generator to the healthy Folktails base. They retain its native population, district, jobs, river and water stock, add a Lumberjack Flag donor, two lodges, storage, paths and test pines, and reset historical fire state. A Medium Tank leaves spare return capacity. Native blueprint dimensions and the generator's terrain check caught and prevented an unsupported tank placement before installation.

All 45 authored identities/positions, 13 original beavers and four berm voxels survived native saving. The flag acquired Ibuax (`7000ad74-540b-40f2-94e7-fb56afc03df5`) through ordinary staffing. Native hauling filled the return tank; no worker or cargo was assigned by a QA command. The native intake factory admitted `(32,13,2)` with shore `(32.5,3,12.5)` and created source `ddb7b2c1-cbf8-4f26-863d-44ebfad43b26`. An earlier dry intake coordinate was correctly refused without creating a source.

Initial hauling delayed the first offer. A short empty-handed borrowed trip then completed and the same worker resumed native hauling. A later offer outside the normal 16-hour workday remained pending. For the active-shift experiment the controller used the normal working-hours control to select 20 hours. This is a fixture setting, not an accepted emergency night-work policy.

`QA-Folktails-ActiveFire220` is the reusable native starting checkpoint. It contains the same copied two-cell fire input as `QA-Folktails-Fire220`, with working hours changed through the UI. Only the initial heat, wetness and burning bands at cells 21027 and 26027 were authored; no repeated heat stimulus was used. Source saves remain intact.

## Physical pickup and application

The explicit offer selects donor `23254f44-11de-41e3-ae60-7ebd45bb4feb`, the native intake, lower fire cell 21027, southern approach `(27.5,4,12.5)`, and return tank `6da40dd0-f565-4a48-9cc4-f4b38877fa3f:Stockpile`.

- Tick 222: Ibuax accepts through native arbitration; the actual manager owns `BorrowedDutyExecutor` in FetchingWater with an empty equipment inventory.
- Tick 228: the live status passes through AwaitingCredit with Water0 to ApproachingFire with Water1. Native save `QA-Folktails-Bucket228` retains that unit, the original employer, source ownership and independent return assignment. By the native save boundary the actor has already moved from the shore onto the slope at `(30.91515,3.08485079,12.5)`.
- Tick 231: the lower cell receives water and stops burning. At 245 it has fuel 4 / heat 0 / water 2. Equipment is empty, the return assignment is cleared, and the worker is carrying seven ordinary Water on a native hauling job.

The eastern approach `(29.5,4,10.5)` produced an early empty-handed withdrawal at 225 instead. The southern approach completed the pickup and application on the same fire input. The prototype does not expose the precise withdrawal reason; this comparison alone does not establish which safety check rejected the eastern trip.

Water accounting includes both native inventories and native `GoodCarrier.CarriedGood`. Inventory totals alone omit goods in ordinary transit:

| Checkpoint | Inventories | Ordinary carried Water | Total |
| --- | ---: | ---: | ---: |
| Active fire 220 | 310 | 0 | 310 |
| Filled bucket 228 | 311 | 0 | 311 |
| Applied 245 | 289 | 21 | 310 |
| Bucket reloaded 228 | 311 | 0 | 311 |
| Unused bucket recovered 250 | 297 | 14 | 311 |

The source's native credited buffer is empty before and after pickup, and its ownership remains untainted. The unchanged guarded native conversion requires one credited 0.2-volume quantum per Water good; no command injected actor Water. These checkpoints establish the completed native conversion and goods accounting, not a direct measurement of net river-column volume amid ordinary flow.

One application does not save this whole pine: the upper cell burns out and the tree loses its cutting yield. The explicit prototype neither selects another target automatically nor supports a ground-level approach to the upper cell. Normal Folktails response still needs coverage, mobilization, repeated targeting, elevated reach and player feedback.

## Loaded-bucket recovery and persistence finding

Follow-up: [source `2477d43` corrects the residual-heat loss](residual-heat-reload-live.md), with exact native FIRE parity and repeated loaded-bucket recovery. The findings below describe the original `88318c7` run.

Reloading the exact bucket-228 save preserves Water1 and its return binding. On the first owned tick, fire intent is cancelled; native status changes to Returning with `water_intent_false`. Recovery completes at 232. At 250 there is no equipment Water or retained assignment, the worker has resumed ordinary work, and total native Water remains 311. Both fire cells burn out without the prior suppression being replayed. The focused application and reload logs contain no exception or dispatch failure.

This is **not complete active-fire persistence acceptance**. Comparing the native before/after reload snapshots shows 24 non-burning cells lose residual heat; three also reacquire imported wetness. Other serialized FIRE fields are identical. Four derived ash entries refresh their timestamps without changing amount. `TimberbornFireSystem.SanitizePersistentFireSimState` replaces cells with their current import when they lack live fuel and contain heat or another active fire field. That explains the observed loss of heat from empty air and terrain cells and needs correction without restoring removed fuel or burning entities.

## Evidence and next work

Local `qa-evidence/folktails-finite-trip-2026-09-10/` retains generated archives/manifests, native survivor reports, phase traces, exclusive-save receipts, extracted entities, complete goods accounting, reload cell differences, source IL, final Player log, and parity for all 12 installed DLL/PDB/bundle files. Authoring validation passed 23 focused Bun tests and TypeScript checking; the final storage revision passed its seven authoring tests. Gameplay source retains the preceding 1,843 native-test result; no gameplay assembly changed in this tranche.

Active-fire save SHA256: `760873ceeb5a63a594ad8db61fbdef4c4ffe55fa4bbbf6176118f0105af08399`; bucket save: `1cb6984ea17593db49124d3c48522e3db61c37c40e77e3e040805ce9c52c2813`. The healthy source backup still matches `0b9e14cef3869a6339c20528948353535829fad088d4fd7298dcbe0c82b847de`.

Timberborn was closed and the controller lock released. Future launches use no CLI arguments, as requested and recorded in `AGENTS.md`. The next work is preserving residual heat through reload, then completing normal Fire Bell admission and response controls. The overall release goal remains active; no package acceptance or publication is claimed.
