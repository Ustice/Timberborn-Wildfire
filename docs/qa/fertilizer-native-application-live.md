# Physical fertilizer application — 2026-09-11

An Ironteeth forester accepted one player designation, fetched one collected FertileAsh from its gatherer's native output, walked to a newly planted birch, and applied one unit to its soil. The accepted receipt emptied the satchel and completed the order. A subsequent native interval preserved the applied ash, kept the remaining two stored goods, and measured approximately 3.33% additional growth against an adjacent untreated birch.

## Reproduction and corrections

The initial offer never reached admission because an unarmed `BorrowedDutyWorkplaceBehavior` happened to be first in the native workplace list. Fertilizer ordering incorrectly treated that position as an armed emergency. The diagnostic logged that exact first behavior with `emergency_armed=False`. Ordering now defers to actual emergency authorization. A native list regression fails with the original condition and passes with the correction.

A longer initial interval exposed a second interaction: the gatherer collected the newly applied ash. `QA-Fertilizer-Applied` captures that gatherer already approaching soil cell 22815; `QA-Fertilizer-GrowthHold` records the ash returned to output storage. No goods were duplicated, but the growth benefit was prematurely removed. Collection now excludes soil under living plantable resources, both during selection and immediately before collection. Empty ground and dead plants remain eligible; upper occupied cells do not protect a different soil base.

## Native evidence

Local evidence: `qa-evidence/fertilizer-designations-2026-09-11/`. Timberborn 1.1.2.4 experimental on macOS, normal launches without CLI arguments. Final protection build: 1,914 native tests passed; all 45 installed files matched their sources.

- The gatherer first collected three authored clean field units through real trips, including a carried reload. See [collection evidence](ash-harvest-native-live.md).
- Native builders completed the forester; its worker planted both test birches through the normal planting tool. No fertilizer inventory, worker trip, planted tree, or fertilizer application was authored into these saves.
- The native fertilizer tool marked the birch at `(15,28,4)`, entity `29a209a0-6174-40da-ab75-a573147dfc60`, for one application. Its adjacent control is `cf3c5f78-0f00-44ec-b6de-ee1d1b158e4b` at `(14,28,4)`.
- `QA-Fertilizer-AfterHaul`, tick 962: one pending order; output stock 3; satchel empty; target ash 0.
- `QA-Fertilizer-OrderFixed`, tick 974: native `FertilizerBehavior`/`FertilizerExecutor` owns the forester; phase Approaching; satchel 1; output 2; target ash 0. Position `(15.7999973,4,28.5)` approaches the native tree destination.
- `QA-Fertilizer-Applied`, tick 979: order empty; satchel empty; output 2; target clean ash 1; forester returned to native work/needs.
- The protection build normally reloaded that application checkpoint. `QA-Fertilizer-ProtectedGrowth`, tick 1014, retained clean ash 1, output 2, and zero orders across 0.076822937 native days. Treated growth gain was 0.0113418102; control gain was 0.0109747052; ratio 1.0334501, within native timer precision of the expected 1.0333333. `fertilizer-protected-growth-checks.json` checks those values.

This proves one ordinary forester application and its continuing growth effect. The following sections add farmer application, player panels, cancellation, cargo recovery and ordinary hauling evidence.

## Reload and paused-workplace recovery

A second player designation targeted the adjacent birch at `(14,28,4)`. Native builders also completed a Small Warehouse, entity `4c8e395c-7386-46f1-ae90-d94d754664c5`, using three Logs; its native goods selector accepted FertileAsh. No recovery inventory or cargo was authored.

- `QA-Fertilizer-ReturnPickup`, tick 1341: the forester approached the second birch with satchel 1 and gatherer output 1. The original birch retained applied ash 1; the second had none and its order remained pending.
- `QA-Fertilizer-SatchelReload1341`: normal UI reload retained the exact satchel, job, character position, reservations, pending order, transport, ash entries and tick. `satchel-reload-checks.json` checks those eight boundaries.
- The player then paused the forester workplace, removing its worker. `QA-Fertilizer-PausedCargo` captures the interruption before advancing.
- `QA-Fertilizer-RecoveryWalk`, tick 1345: native behavior history records `FertilizerRecoveryRoot` at day 4.46 followed by an ordinary inventory need. The satchel is empty and the warehouse holds the returned unit. Gatherer output remains 1, original applied ash remains 1, and the second birch still has no ash and a pending order. The workplace remains paused with zero workers.

Thus the three collected units remain conserved across application, loaded cargo and independent recovery: one applied, one in gatherer output, one returned to storage. Pausing the workplace does not apply fertilizer or complete its pending designation.

The full runtime was not identical across this reload: the newly built warehouse acquired one fuel unit at cell 22421, and six newly eligible native resources/buildings acquired previously missing damage rows. Those differences are preserved as a separate live-world registration defect in the same check file; they are not included in the passing cargo/ash persistence claim.

## Native farmer application

The copied `QA-Fertilizer-FarmSupply` fixture adds 30 construction Logs to the district center (7 to 37); `farm-supply-fixture.json` records the source/target hashes and sole edited value. Fertilizer, crops, workers and application state are unchanged. Native builders subsequently paid 20 Logs for Farmhouse `d9d9f073-e8d9-4b65-8e1a-3e8d27c071e2` at `(17,27,4)`.

Its two native workers planted kohlrabi `d1e2380a-b99a-40ba-b5db-2120f3013c40` at `(20,26,4)` and control `c8868c36-3180-482e-8912-a554054ca912` at `(21,26,4)`. The normal fertilizer tool marked only the first crop.

- `QA-Fertilizer-CropOrder`, tick 2621: warehouse 2, satchel 0, both crop ash values 0.
- `QA-Fertilizer-CropPickup`, tick 2624: farmer Valja (`93a7c7ba-8fb5-42c6-8a9c-90820490a19f`) runs native `FertilizerBehavior`, Fetching phase, with one exact warehouse stock reservation and a native destination at its entrance.
- `QA-Fertilizer-CropCarried`, tick 2628: Approaching phase, satchel 1, warehouse 1, position `(22.0979843,4,25.5)`. The crop order remains pending.
- `QA-Fertilizer-CropApplied`, tick 2633: satchel 0, warehouse 1, target clean ash 1, control ash 0; the crop order is gone. The unrelated paused-forester order remains pending.
- `QA-Fertilizer-CropGrowth`, tick 2670: no further stock consumed, target ash retained. Growth gains 0.0273578754 and 0.0264756083 give ratio 1.03332377, matching the expected 1.03333333 within native timer precision.

`crop-application-checks.json` checks conservation across all five saves: original tree ash 1 plus warehouse, satchel and crop ash always totals the three originally collected units. This proves one normal farmer application from hauled warehouse stock and its continuing growth effect.

## Player panels, cancellation and missing storage

The bound beaver panel now displays actual satchel stock and delivery/return status. Selecting a marked native plant shows its pending application and a cancellation button. The previous tool text tied removal to native `Cancel`, whose installed binding is Escape; the tool now documents the explicit plant-panel action. The native alternate-action modifier also removes designations. Modifier-driven bulk removal is not included in the live UI proof below.

The panel build passed all 1,914 native tests; all 45 deployed files matched (`fertilizer-panel-native.log`, `fertilizer-panel-parity.json`). Native screenshots show the loaded satchel, pending crop/cancel button and retained-cargo message. `QA-Fertilizer-PanelLoaded2628` retained the previously recorded farmer satchel; canceling the selected crop removed its order at the same tick. After eight native ticks its unused unit returned to the warehouse without applying ash.

A fresh native order was then painted twice while paused. The save retained exactly one crop order. The farmer fetched one unit again in `QA-Fertilizer-FreshCarried`, tick 2642. This fresh delivery was canceled through the plant panel, and the warehouse's normal goods selector was cleared before advancing. In `QA-Fertilizer-RetainedNoStorage`, tick 2663, the crop remained untreated, its order remained canceled, and the farmer retained one unit while returning to ordinary native workplace behavior. The selected-beaver panel explained that the unused ash was waiting to return.

Restoring the warehouse's FertileAsh allowance through its native goods selector permitted recovery. `QA-Fertilizer-ReturnResumed`, tick 2671, has warehouse 2, satchel 0, no crop ash, and only the unrelated paused-forester order. `cancel-repaint-recovery-checks.json` checks nine saves: all three original units remain conserved, including the original applied tree ash. This establishes cancellation of a fresh live trip, idempotent repainting, missing-input-storage retention and later physical return. It does not rely solely on reload canceling the old intent.

## Full storage, a second farmer and active-return reload

A separate copied fixture changes only the existing ash warehouse allowance and raises its stock from 1 to its native capacity of 30. `full-return-storage-fixture.json` discloses those 29 authored units; this case accounts for 32 total units including the original applied tree ash and retained satchel. It does not claim that those additional units were harvested.

`QA-Fertilizer-FullLoaded2663` and `QA-Fertilizer-FullRetained`, ticks 2663–2683, retain warehouse 30 and Valja's satchel 1 with no crop order or crop ash. Painting a new crop order lets the second farmer, Zunabar, fetch a unit. `QA-Fertilizer-FullSlotFreed` is an early checkpoint: its warehouse is still full because Zunabar is still Fetching, not because the first farmer blocks admission.

By `QA-Fertilizer-FullCapacityReturn`, tick 2698, Zunabar has applied the new crop unit. Warehouse stock is 29; Valja runs native `FertilizerRecoveryRoot`, carrying 1 and holding exactly one native capacity reservation at that warehouse. The player panel displays the return status. Normal UI reload to `QA-Fertilizer-FullRecoveryReload2698` preserves the exact satchel, recovery metadata, capacity reservation, character, orders and entire fire runtime (`full-recovery-reload-checks.json`).

After eight more ticks, `QA-Fertilizer-FullReturned` has warehouse 30, both satchels empty, crop ash 1 and original tree ash 1. Both farmers have returned to ordinary workplace behavior. `full-storage-recovery-checks.json` verifies conservation across all seven checkpoints. No scheduling change was needed: the second worker opened capacity through normal consumption, and the first worker independently returned the retained unit.
