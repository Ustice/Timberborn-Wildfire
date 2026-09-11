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

This proves one ordinary forester application and its continuing growth effect. Crop-worker application, explicit designation cancellation, generic hauling, and additional player presentation remain separate acceptance work.

## Reload and paused-workplace recovery

A second player designation targeted the adjacent birch at `(14,28,4)`. Native builders also completed a Small Warehouse, entity `4c8e395c-7386-46f1-ae90-d94d754664c5`, using three Logs; its native goods selector accepted FertileAsh. No recovery inventory or cargo was authored.

- `QA-Fertilizer-ReturnPickup`, tick 1341: the forester approached the second birch with satchel 1 and gatherer output 1. The original birch retained applied ash 1; the second had none and its order remained pending.
- `QA-Fertilizer-SatchelReload1341`: normal UI reload retained the exact satchel, job, character position, reservations, pending order, transport, ash entries and tick. `satchel-reload-checks.json` checks those eight boundaries.
- The player then paused the forester workplace, removing its worker. `QA-Fertilizer-PausedCargo` captures the interruption before advancing.
- `QA-Fertilizer-RecoveryWalk`, tick 1345: native behavior history records `FertilizerRecoveryRoot` at day 4.46 followed by an ordinary inventory need. The satchel is empty and the warehouse holds the returned unit. Gatherer output remains 1, original applied ash remains 1, and the second birch still has no ash and a pending order. The workplace remains paused with zero workers.

Thus the three collected units remain conserved across application, loaded cargo and independent recovery: one applied, one in gatherer output, one returned to storage. Pausing the workplace does not apply fertilizer or complete its pending designation.

The full runtime was not identical across this reload: the newly built warehouse acquired one fuel unit at cell 22421, and six newly eligible native resources/buildings acquired previously missing damage rows. Those differences are preserved as a separate live-world registration defect in the same check file; they are not included in the passing cargo/ash persistence claim.
