# Paired ash removal and native water contamination

The development command `qa-native-ash-washout INDEX` requests up to three ash units from the GPU and converts existing native clean water only for the quantity actually removed. The current dose is 0.02 physical column volume (depth plus overflow) per removed tainted ash unit, capped at full native contamination. The same pairing is now bound to automatic washout; dose balance is still being evaluated. Automatic gameplay, reload and master-disable behavior now have live proof below.

The exclusive washout command reports removed quantity and the ash contamination at the command's position in the input stream. It refuses active ash sources; complete removal clears ash contamination. Collection and washout share one ordered removal path, so competing commands cannot spend the same ash. Later simulation movement or new ash does not rewrite the receipt. Generic queued inputs and persisted pending-input lists reject this acknowledged operation.

Before dispatch, the native adapter prepares single-use writes against the current settled water column. During the shared resource transaction, the validated GPU receipt selects the matching native dose. The native write preserves every other column field and publishes through the game's own cache update. Save and reentry are excluded across this pairing; indeterminate delivery prevents subsequent save or replay. Zero removal or clean ash causes no native contamination write. Already contaminated water saturates at one without adding volume. The reported converted quantity is measured from native before/after contamination.

The native column adapter and its independent water-volume, fluid-flow and reload proof are described in [the water prototype](native-water-taint-prototype.md). Automatic dispatch and saturation now have implementation and native/unit coverage. Dose tuning, clean/saturated in-game controls and native soil effects remain separate verification work.

## Regression investigation

The first shader draft added a separate washout branch. Its washout cases passed, but all five existing collection cases returned unchanged commands without valid receipts. The previous committed shader passed the competing-collector control. The revised shader shares removal and receipt publication for both operations; the tests cover their distinct eligibility rules and competition for one ash budget. This identifies a source-dependent regression without claiming an unverified compiler cause.

All 247 Core tests, 2,069 native tests and 70 script tests pass. Licensed Unity passes 16 collection/application/washout regressions plus the two mixed-command and invalid-receipt cases. All 45 deployed files matched. Test and build evidence is recorded under `qa-evidence/owned-native-staging-2026-09-11/ash-washout-*`.

## First live pairing

`QA-Native-AshWaterLoadFixture` is a byte-identical copy of the authored fixture: native water and entities are unchanged from `QA-Native-WaterBefore`, with only transport cell 11332 set to three ash units, contamination seven and no active source. Normal UI load and paused readback confirmed this state.

`QA-Native-AshWaterBefore` at tick 1149 versus `QA-Native-AshWaterAfter` at tick 1150 proves three removed tainted ash units and 0.06 native volume converted. The GPU transport became zero. Native column 1332 changed only contamination, from zero to 0.2185493; depth 0.2745376, overflow zero, floor and old depth were unchanged. All other native water fields and every entity remained identical. Only WaterMapNew, WildfireRuntime and native DateSaltService changed.

A second request produced a valid zero-removal receipt and zero native conversion. `QA-Native-AshWaterEmptyRepeat` retained the entire native water singleton and every entity exactly. Normal UI reload into `QA-Native-AshWaterReloaded` retained those same values and the complete FIRE snapshot row exactly. No water effect was replayed.

This first command bypassed normal runtime completion: its derived ash display remained at three until reload removed the stale ASH row. This identified a command dispatch defect, not duplicated authoritative ash. Live evidence is under `ash-water-*` in the same directory.

## Normal completion path

The command now runs through the ordinary fire-system consequence consumer, tick publication and runtime followups within the shared save exclusion. Both cadence-driven and explicit resource steps use the same derived-state refresh. Native tests verify successful completion and fail-stop behavior after a synchronization failure; all 2,071 native tests pass.

Repeating the authored fixture in `QA-Native-AshWaterCompleteBefore` and `QA-Native-AshWaterCompleteAfter` produced the same three-unit removal and 0.06 native conversion. The derived ash entry disappeared immediately, before saving. Only the target native column's contamination changed, and every entity remained identical. Normal UI reload into `QA-Native-AshWaterCompleteReloaded` preserved the complete WildfireRuntime snapshot, complete WaterMapNew singleton and every entity exactly. The saved file hashes are `2bf7be372fe260abe4c8ca6c9bee1313d5e21cd7124206eb44d024387987a926` before reload and `bb113757f760691ba5aaeb43753b43b08d81fe104ba09bc3f38c6050f9beac6b` after reload. Evidence uses the `ash-water-complete-*` prefix.

## Automatic admission

A world-lifecycle singleton registers one washout producer with the existing resource scheduler. Water applications, ash collection, fertilizer application and washout rotate after completed admission. A full input queue still runs only one ordinary step; washout introduces no extra fire ticks. The producer defers while native water is starting or running in parallel and never forces a barrier. It reads enabled current-world candidates, skips active ash sources and non-submerged cells, rotates through cell candidates, and prepares against the actual native column. Every admission uses the ordinary consequence and runtime publication path. Unload releases the producer and its native binding.

The old late-native-tick washout route, which queued an unreceipted ash removal, is no longer bound. This avoids saving native contamination while leaving its paired removal in a legacy pending queue that is not persisted. The native tests cover clean/tainted candidate retention across disable/re-enable, active-source exclusion, busy-water deferral without native control, fair four-way admission, and saturated-column field preservation. All 2,077 native tests pass with the lifecycle binding. The first automatic attempt and its timing correction are described below.

The first automatic gameplay attempt retained all three ash units after two seconds and another eight seconds, without dispatch errors. Inspection of native TickableSingletonService explains why: TickAll finishes parallel work, invokes ordinary and late singletons, then immediately marks parallel water unfinished again. Frame updates therefore cannot wait for its settled flag to become true by polling between native ticks.

When submerged ash requires that window, the runtime now defers elapsed frame updates to the producer's native late tick. It transfers elapsed time to the existing cadence dispatcher, without adding elapsed time, forcing a native barrier or manufacturing an extra fire step. Other frame updates continue normally; losing the need for the window returns deferred time to ordinary dispatch. Unload clears deferred time. The read-only native-water probe reports producer registration, attempts, native parallel deferrals, candidates inspected and prepared admissions.

Validation of the native-boundary change: all 2,079 native tests passed, followed by the additional master-disable deferred-time case. That case proves disabling drops pending cadence without a conversion or catch-up tick after re-enabling.

## Automatic gameplay and master-disable proof

`QA-Native-AutoAshBoundaryBefore` at tick 1149 retained three tainted ash units over clean native water. Three seconds of normal speed-one gameplay, without an explicit washout command, produced `QA-Native-AutoAshBoundaryAfter` at tick 1152: one prepared washout admission, zero remaining GPU ash, no derived ash entry, and contamination in ordinary flowing water. The previously clean western region (x below 45) contained 22 contaminated columns and 0.059931901 physical contaminated volume, consistent with the 0.06 conversion followed by native fluid movement. Existing badwater farther east is excluded from that measure.

Normal UI reload into `QA-Native-AutoAshBoundaryReloaded` preserved the complete WildfireRuntime snapshot, complete WaterMapNew singleton and every entity exactly. Two more seconds of ordinary gameplay produced no prepared washout, retained zero ash, and reduced the western contaminated volume to 0.053552709 as fluid continued moving. No second dose was minted.

Both master-setting changes used the native Enable Wildfire checkbox, with dialogs closed before gameplay. `QA-Native-AutoAshDisabledBefore` versus `QA-Native-AutoAshDisabledAfter` proves that native water advanced during three seconds while the complete FIRE row stayed exact at tick 1149, all three ash units remained, and western contamination stayed zero. Re-enabling and running three seconds produced `QA-Native-AutoAshReenabledAfter` at tick 1152: one prepared washout, no ash, and western contaminated volume 0.059931885. Settings finish enabled at visual intensity 100%.

Evidence uses `automatic-boundary-*`, `automatic-disabled-*`, `automatic-reenabled-*` and the listed native saves under the same evidence directory. These checks prove automatic admission, ordinary fluid participation, exact reload, no replay during continued play, and recoverable master-disable behavior for this fixture. They do not establish natural dose balance or whole-frame performance at scale.

## Clean and saturated controls

`QA-Native-AutoCleanAshBefore` contained three clean ash units at cell 11332 over clean water. Three seconds of ordinary gameplay produced `QA-Native-AutoCleanAshAfter` at tick 1152: one prepared automatic washout, no GPU or derived ash, and zero contaminated columns in the western control region. The existing 30 FertileAsh goods remained exactly unchanged; washout created no fertilizer goods. The fixture changed only the source save's packed ash contamination. Evidence: `automatic-clean-*` and `automatic-ash-control-fixtures.json`.

The separate paused saturation fixture changed only the same native column's contamination to 1. `QA-Native-SaturatedAshBefore` at tick 1149 versus `QA-Native-SaturatedAshAfter` at tick 1150 proves explicit receipted removal of three tainted ash units with zero additional converted water volume. The complete WaterMapNew singleton and every native entity remained exact. GPU and derived ash both cleared. Evidence: `saturated-ash-*`. This is an explicit saturation control; flowing water would dilute the fixture before automatic contact, so it does not claim automatic saturation at the moment of admission.
