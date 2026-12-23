# Wildfire Documentation

Use the entry point that matches the work. Source and fresh validation establish implemented behavior; design decisions explain intent; dated records preserve earlier evidence without defining current machine or backlog state.

## Current guides

- [Firefighting for both factions](firefighting.md) covers station placement, stalled responses and measured outcomes.
- [Visible effect performance](qa/visible-effect-compaction-live.md): GPU compaction, populated-map counterfactual and active forest verification.
- [Player settings](player-settings.md): master switch, visual intensity and verified recovery limits.
- [Gameplay design](DESIGN.md) describes the intended player experience.
- [Implementation baseline](BASELINE.md) preserves the previous simulation model and packed formats.
- [Native water and fire](research/native-water-and-fire.md) describes the stacked channel experiment.
- [Grid cost](research/grid-cost.md) compares the existing Metal kernel across four grid sizes.
- [Architecture](ARCHITECTURE.md): project ownership, actual execution paths, and compatibility seams.
- [Source map](source-map.md): concepts mapped to code and tests.
- [Validation](TEST_PLAN.md): portable checks, shader execution, native game QA, and evidence.
- [Weather, ignition and civilian hazards](reference/weather-and-ignition.md) covers active drought detection, native environmental inputs and optional integration tests.
- [Resident smoke, wind and profiling backlog](reference/resident-air-and-profiling.md) covers exposure tests, the Mac Breeze pairing and proposed experiments.
- [GitHub Issues](https://github.com/Ustice/Timberborn-Wildfire/issues): active backlog and acceptance state.

## Release validation evidence

- [Replacement return storage](qa/borrowed-return-replacement.md): native cancelled-bucket recovery after master disable, demolition, full storage and missing-destination reload.
- [Player settings recovery](qa/player-settings-recovery-live.md): native controls, normal-restart persistence, exact fire/inventory recovery and resumed simulation.

- [Current-build live baseline](qa/live-current-build-baseline.md): verified deployment, ordinary GPU ticks, and tick-33 save/reload at `8cbeb19`.
- [Fresh faction startup](qa/live-faction-startup.md): populated Folktails success and the Iron Teeth Warden preview failure on that build.
- [Corrected Iron Teeth startup](qa/warden-corrected-startup-live.md), [green placement preview](qa/warden-pivot-placement-live.md), [doorstep parent fix](qa/warden-doorstep-parent.md), and [completed placement](qa/warden-doorstep-placement-live.md): placement, district connection and native Warden assignment passed; subsequent ordinary hauling exposed a missing public-input validator.
- [Warden public input](qa/warden-public-input-native-contract.md): native validator and emptying behavior regressions; [ordinary native hauling](qa/warden-native-supply-first-response-live.md) subsequently supplied both stations with 20 Water.
- [Warden helmet presentation](qa/warden-helmet-presentation.md): lazy attachment, ownership and lifecycle proof; the [authored-origin correction](qa/warden-helmet-authored-origin.md) reverses a measured preview-export offset, and the [native fit report](qa/warden-helmet-native-fit.md) verifies the measured half-scale pose and bounded live presentation behavior.
- [Warden coverage display](qa/warden-native-range-display.md): native placement-preview and selection highlighting of potential response surfaces; rendering and preview cleanup passed in the subsequent live run.
- [Native executor Transform](qa/native-executor-transform.md): the first live Warden response exposed a custom-component lookup error; four executor initialization regressions and the subsequent live path-start retry pass.
- [Generated Warden scenario](qa/warden-generated-scenario-live.md): native supply, physical water application, and approach/return reload; early tree death and upper-cell fire limit gameplay usefulness.
- [Tree evaporation survival](qa/tree-evaporation-survival-live.md): fixes and verifies undamaged pine death on water loss; mortality after actual fuel loss still precedes the Warden response.
- [Reactable Warden comparison](qa/warden-reactable-incident-live.md): material-based tree mortality, bounded elevated response, and a fixed native stump crash; matched containment preserves some fuel and delays death, but whole-tree rescue remains open.
- [Water quenching](qa/water-quenching-live.md): fixes wetting-induced sustaining heat; the prepared pine survives the measured incident while its control dies, but native drying differs before and after reload.
- [Native drought ownership](qa/native-drought-ownership-live.md): removes the artificial fire-triggered drought timer; the Warden-saved pine remains Healthy before and after reload, while the matched control dies.
- [Warden charge and return](qa/warden-native-charge-return-live.md): earlier Water pickup, unsafe-route withdrawal, retained-charge saves and return to ordinary activity.
- [Warden behavior save owner](qa/warden-behavior-save-owner.md): the worker owns new sortie behaviors so station deletion cannot orphan their saved executor; native reference/load tests pass, with live demolition/reload still pending.
- [Shared fire walking](qa/shared-owned-fire-walk.md): three jobs share native path monitoring while preserving their phase, resource and save decisions; the extraction awaits live acceptance.
- [Natural-water ownership and QA source creation](qa/native-water-source-factory.md): native volume remains authoritative, with persisted source identity and exact scheduled credit observation. Earlier CPU Unity probes verify their recorded factory, removal, restore and map boundaries; the new normal Game source/shore composition still needs colony validation.
- [Native source-to-bucket conversion](qa/warden-natural-source-fill.md): exact native clean credit becomes Water through Produced accounting, after credit settles; positive public pickup and complete physical delivery remain open.
- [Native water removal and precision](qa/native-water-removal-task.md): actual finite-column removal produces receipts; full-quantum retry fills a bucket and preserves native surplus without rounding up insufficient volume.
- [Ash job classification](qa/ash-native-job-marker.md): actual native work-status and nonworking-worker selection regressions preserve ash collection as the gatherer's assigned job.
- [Warden water transfer callbacks](qa/warden-water-transfer-callbacks.md): native return rejects a destination disabled after debit; existing failure guards block saving incomplete transfers.
- [Reserved water return](qa/warden-reserved-return.md): actual Unity components prove one reserved Water return and disabled-destination refusal, including native reservation release; full adult lifecycle and physical recovery remain open.
- [Borrowed-water recovery](qa/borrowed-water-return-recovery.md): persistent return assignment uses native arbitration and reserves capacity only at arrival; physical recovery and complete actor restore remain open.
- [Connected finite Folktails sortie](qa/folktails-finite-water-sortie.md): development commands connect source creation, borrowed work, settled pickup, shared suppression and cancellation recovery; subsequent live reports cover physical trips and normal bell recruitment.
- [Folktails physical water trip](qa/folktails-physical-water-trip-live.md): native river pickup, one suppression application, normal-work resumption and loaded-bucket return pass; the later normal-mobilization report establishes healthy tree preservation.
- [Residual heat reload](qa/residual-heat-reload-live.md): corrects the discovered heat-loss defect; all 115,000 fire cells survive native reload exactly and the loaded bucket returns with water conserved.
- [Native tree fuel retirement](qa/tree-fuel-retirement-live.md): ordinary logging clears the harvested pine’s three fuel cells before reload; every FIRE field survives the subsequent native reload exactly.
- [Fire Bell preparation](qa/firebell-preparation-live.md): normal construction, native keeper arrival and saved workplace opt-in pass; its logging finding is corrected by the native retirement follow-up.
- [Fire Bell mobilization](qa/firebell-mobilization-live.md): normal recruitment, finite river-water response, matched protected-workplace control, live consent cancellation and corrected intake reload pass for one seeded incident; scale, policy and release gates remain.
- [Fire Bell shared intake and recovery](qa/firebell-shared-intake-live.md): three-of-four recruitment, corrected collection after a native column drains, three unused buckets returned and exact residual-credit reload; its containment failure led to the reaction-timing follow-up.
- [Gradual fuel loss and reaction timing](qa/fire-response-timing-live.md): actual GPU diagnosis of two-roll exhaustion; normal Fire Bell containment in two starting phases, finite-water recovery, partial-burn reload and a matched unprotected loss. Broader balance and release gates remain.
- [Warden containment and forest aftermath](qa/warden-gradual-fuel-live.md): matched two-trip tree rescue on gradual fuel, recorded native response, wider fire burnout/cooling, retained water and bounded reload/performance findings.
- [Fire Bell native coverage](qa/firebell-native-coverage-live.md): normal selection/placement overlay, range and volunteer explanation, actual native preview transforms and in-game movement/rotation/cleanup.
- [Natural ignition](qa/natural-ignition-live.md): bounded native sources, conditional GPU ignition, a dry dead birch start and cause banner; default pacing remains open; the workshop follow-up is below.
- [Native workshop ignition](qa/natural-workshop-ignition-live.md): empty/paused/active Grill controls, native production, exact burning/repaired reload, finite-stock native repair, repeat ignition and a remaining inventory-loss concern.
- [Natural ignition reload and irrigation](qa/natural-ignition-prevention-live.md): exact burning-state reload, full burnout/cooling and native dry/irrigated/low-moisture controls, with 18 passing evidence checks.
- [Native QA session controls](qa/native-session-control.md): guarded native save copies with closed-file receipts and pause/resume requests; complete game-save and frame application remain live checks.
- [Warden district lifecycle](qa/warden-district-lifecycle.md): native death and deletion continue after cleanup failures while the shared resource guard prevents inconsistent saves.
- [Incomplete dispatch safety](qa/legacy-dispatch-fail-stop.md) and [save exclusion](qa/dispatch-save-exclusion.md) cover interrupted delivery and reentrant saves. The [native callback review](qa/legacy-native-followup-gaps.md) links the original findings to later corrections.
- [Soil authority](qa/tainted-ash-soil-authority.md) explains why the [original rendering hook](qa/original-soil-hook-native-counterexample.md) failed. The [native soil source](qa/native-ash-soil-source.md) feeds the game's own contamination tasks.
- [Native ash washout](qa/native-ash-water-pairing.md) links ash removal to measured pollution. The [runoff replay](qa/settlement-season.md#december-20--ash-runoff-above-an-underground-river) checks the two pools, the river below and the warning clock across reload.
- [Native smoke delivery](qa/smoke-native-delivery.md): partial native status/speed changes reject saves until reload; completed actor history remains valid, and callback-driven speed changes are preserved.
- [Native ash growth and liquid washout](qa/ash-growth-water-live.md) shows how growth responds to clean and tainted ash, irrigation and reloading. The [original growth correction](qa/ash-native-elapsed-growth.md) explains why loading a save grants no extra growth.
- [Growth readiness](qa/ash-growth-current-world-readiness.md) covers current transport, global enablement, settled native reads and safe publication after callbacks.
- [Initialized ash-growth component proof](qa/ash-growth-initialized-component.md): actual CPU Unity entity/timer/soil-base application and callback-failure guard; authored requests, no production readiness or live fertility claim.
- [Clean ash application](qa/clean-ash-application-receipt.md) covers conditional receipts and guarded consumption. The [planting replay](qa/settlement-season.md#december-22--planting-before-and-after-an-ash-delivery) follows a worker to the plot.
- [Fertilizer satchel prototype](qa/native-fertilizer-satchel.md) covers one unit, reservations and teardown. [Personal inventory registration](qa/personal-inventory-district-registration.md) covers both the satchel and Warden equipment.
- [Native satchel return](qa/fertilizer-satchel-native-return.md): actual headless Unity one-unit transfer and capacity release, plus disabled-destination refusal.
- [Fertilizer recovery](qa/fertilizer-satchel-recovery-prototype.md) and [component persistence](qa/fertilizer-recovery-native-persistence.md) cover the early prototype. The [cancelled delivery replay](qa/settlement-season.md#december-22--reloading-a-cancelled-delivery-before-the-farmer-moves) checks the worker's next trip after loading.
- [Fertilizer deliveries across shifts](qa/settlement-season.md#december-22--fertilizer-delivery-across-a-shift-change) covers field marks, cargo and resuming a delivery. The [original experiment](qa/finite-fertilizer-job.md) records the earlier prototype.
- [Native fertilizer tree destination](qa/fertilizer-native-destination.md): native offset paths and exact destination identity prevent false arrival; physical delivery remains open.
- [Finite fertilizer native persistence](qa/finite-fertilizer-native-persistence.md): full actor behavior references, actual reservation release and native walker/model cancellation; supplied adult state, no physical trip or Ready application.
- [Finite fertilizer native target admission](qa/finite-fertilizer-native-target.md): actual placement/soil/group/range controls on supplied native graphs; no actor, public source, physical trip or Ready application.
- [Finite fertilizer Runtime/GPU proof](qa/finite-fertilizer-runtime-gpu.md): actual native pickup, concrete supplied Ready executor, Metal acceptance/rejection, native consumption and separate current-transport late growth; no physical trip or shipping binding.
- [Full native domain engine proof](qa/owned-full-domain-engine-proof.md): bounded OWNED4 formation/restore with native objects and the 33-layer world domain; production still uses WF1.
- [Two-inventory engine proof](qa/two-inventory-session-engine-proof.md): exact restore, actual native consumption receipts and reserved-stock preservation under the shared guard, using explicit synthetic damage inputs.
- [Declared storage effects](qa/declared-storage-effects.md): exact inventory identity, reserved-stock preservation, one owner budget and verified withdrawal receipts.
- [Snapshot validation allocation](qa/snapshot-enum-allocation.md): measured optimization and limits of its small-grid comparison.
- [Remaining snapshot copies](qa/planner-snapshot-copy-allocation.md): full-domain allocation attribution, callback isolation regression, and why removing a copy needs an explicit ownership boundary.

## Focused references

- [Ash decisions](ash-simulation-model.md) and [steam decisions](steam-simulation-model.md).
- [Conditional ash receipts](reference/ash-collection-receipts.md): simulator-owned removal and host commit evidence.
- [Native owned-walk stopping](reference/native-owned-walker-stop.md): path callbacks, scheduler timing and restored executor ownership.
- [Civilian carrying emergency prototype](reference/carry-emergency-prototype.md): development opt-in, native ownership and remaining needs/recovery limitations.
- [Persistent burn-damage identity](reference/burn-damage-identity.md): native entity keys, legacy saves and restoration evidence.
- [QA tooling](qa-tooling.md) and [Timberborn deploy pipeline](reference/timberborn-deploy-pipeline.md).
- [Versioning](release/versioning.md) and [Workshop packaging/publication](release/workshop.md).
- [Native API reference](reference/timberborn-native-api-reference.md), [API support requests](reference/native-api-support-requests.md), and [blueprint reference](reference/blueprint-reference.md).
- [Timberborn UI](reference/timberborn-ui.md), [status icon design](reference/status-icon-design-language.md), and [debug panels](timberborn-debug-panels.md).
- [Menu reference](timberborn-menu-coordinate-guide.md) and [bottom-menu reference](timberborn-bottom-menu-guide.md). Captured coordinates describe their recorded scene, not a current window.

## Design records and history

The [design records](history/2026-09-04/README.md) preserve earlier gameplay rationale, implementation descriptions, and dated technical findings. They describe their original code and environment, not necessarily the current implementation.

Deleted process documents remain in Git history. Earlier file-kanban tickets and evidence manifests are on branch `archive/file-kanban-2026-05-23`.
