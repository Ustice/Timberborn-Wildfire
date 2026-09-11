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

This proves one ordinary forester application and its continuing growth effect. Crop-worker application, interrupted satchel recovery, generic hauling, and additional player presentation remain separate acceptance work.
