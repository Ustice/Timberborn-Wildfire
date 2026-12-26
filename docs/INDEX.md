# Wildfire documentation

## Current guides

- [Firefighting for both factions](firefighting.md) covers station placement, stalled responses and measured outcomes.
- [Player settings](player-settings.md): master switch, visual intensity and verified recovery limits.
- [Gameplay design](DESIGN.md) describes the intended player experience.
- [Architecture](ARCHITECTURE.md): project ownership, actual execution paths, and compatibility seams.
- [Source map](source-map.md): concepts mapped to code and tests.
- [Validation](TEST_PLAN.md): portable checks, shader execution, native game QA, and evidence.
- [GitHub Issues](https://github.com/Ustice/Timberborn-Wildfire/issues): active backlog and acceptance state.

## Focused references

- [Weather, ignition and civilian hazards](reference/weather-and-ignition.md) covers active drought detection, native environmental inputs and optional integration tests.
- [Resident smoke, wind and profiling backlog](reference/resident-air-and-profiling.md) covers exposure tests, the Mac Breeze pairing and proposed experiments.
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

## Release validation evidence

Use the [settlement replay guide](../scripts/qa/season/README.md) to run a test.
The [settlement log](qa/settlement-season.md) records what happened on specific builds.

<details>
<summary>Browse earlier trials by feature</summary>

**Startup and recovery**

[Early live baseline](qa/live-current-build-baseline.md) · [Fresh faction startup](qa/live-faction-startup.md) · [Corrected Iron Teeth startup](qa/warden-corrected-startup-live.md) · [green placement preview](qa/warden-pivot-placement-live.md) · [doorstep parent fix](qa/warden-doorstep-parent.md) · [completed placement](qa/warden-doorstep-placement-live.md) · [Player settings recovery](qa/player-settings-recovery-live.md) · [Native QA session controls](qa/native-session-control.md)

**Warden placement and equipment**

[Warden public input](qa/warden-public-input-native-contract.md) · [ordinary native hauling](qa/warden-native-supply-first-response-live.md) · [Warden helmet presentation](qa/warden-helmet-presentation.md) · [authored-origin correction](qa/warden-helmet-authored-origin.md) · [native fit report](qa/warden-helmet-native-fit.md) · [Warden coverage display](qa/warden-native-range-display.md) · [Warden movement](qa/native-executor-transform.md) · [Warden district lifecycle](qa/warden-district-lifecycle.md)

**Warden response**

[Generated Warden scenario](qa/warden-generated-scenario-live.md) · [Reactable Warden comparison](qa/warden-reactable-incident-live.md) · [Warden charge and return](qa/warden-native-charge-return-live.md) · [Warden behavior save owner](qa/warden-behavior-save-owner.md) · [Warden water transfer callbacks](qa/warden-water-transfer-callbacks.md) · [Warden containment and forest aftermath](qa/warden-gradual-fuel-live.md)

**Fire Bell**

[Fire Bell preparation](qa/firebell-preparation-live.md) · [Fire Bell mobilization](qa/firebell-mobilization-live.md) · [Fire Bell shared intake and recovery](qa/firebell-shared-intake-live.md) · [Fire Bell native coverage](qa/firebell-native-coverage-live.md) · [Shared fire walking](qa/shared-owned-fire-walk.md)

**Water sources**

[Native water and fire](research/native-water-and-fire.md) · [Water quenching](qa/water-quenching-live.md) · [Native drought ownership](qa/native-drought-ownership-live.md) · [Natural-water ownership and QA source creation](qa/native-water-source-factory.md) · [Native source-to-bucket conversion](qa/warden-natural-source-fill.md) · [Native water removal and precision](qa/native-water-removal-task.md)

**Volunteer trips**

[Connected finite Folktails sortie](qa/folktails-finite-water-sortie.md) · [Folktails physical water trip](qa/folktails-physical-water-trip-live.md) · [Reserved water return](qa/warden-reserved-return.md) · [Borrowed-water recovery](qa/borrowed-water-return-recovery.md) · [Replacement return storage](qa/borrowed-return-replacement.md)

**Ignition and damage**

[Natural ignition](qa/natural-ignition-live.md) · [Native workshop ignition](qa/natural-workshop-ignition-live.md) · [Natural ignition reload and irrigation](qa/natural-ignition-prevention-live.md) · [Tree evaporation survival](qa/tree-evaporation-survival-live.md) · [Native tree fuel retirement](qa/tree-fuel-retirement-live.md) · [Gradual fuel loss and reaction timing](qa/fire-response-timing-live.md) · [Residual heat reload](qa/residual-heat-reload-live.md)

**Smoke and soil**

[Native smoke delivery](qa/smoke-native-delivery.md) · [Soil authority](qa/tainted-ash-soil-authority.md) · [original rendering hook](qa/original-soil-hook-native-counterexample.md) · [native soil source](qa/native-ash-soil-source.md) · [Native ash washout](qa/native-ash-water-pairing.md) · [runoff replay](qa/settlement-season.md#december-20--ash-runoff-above-an-underground-river) · [Native ash growth and liquid washout](qa/ash-growth-water-live.md) · [original growth correction](qa/ash-native-elapsed-growth.md) · [Growth readiness](qa/ash-growth-current-world-readiness.md) · [Initialized ash-growth component proof](qa/ash-growth-initialized-component.md)

**Ash and planting**

[Ash job classification](qa/ash-native-job-marker.md) · [Clean ash application](qa/clean-ash-application-receipt.md) · [planting replay](qa/settlement-season.md#december-22--planting-before-and-after-an-ash-delivery) · [Fertilizer satchel prototype](qa/native-fertilizer-satchel.md) · [Personal inventory registration](qa/personal-inventory-district-registration.md) · [Native fertilizer tree destination](qa/fertilizer-native-destination.md) · [Fertilizer deliveries across shifts](qa/settlement-season.md#december-22--fertilizer-delivery-across-a-shift-change) · [original experiment](qa/finite-fertilizer-job.md)

**Fertilizer delivery and recovery**

[Native satchel return](qa/fertilizer-satchel-native-return.md) · [Fertilizer recovery](qa/fertilizer-satchel-recovery-prototype.md) · [component persistence](qa/fertilizer-recovery-native-persistence.md) · [cancelled delivery replay](qa/settlement-season.md#december-22--reloading-a-cancelled-delivery-before-the-farmer-moves) · [Finite fertilizer native persistence](qa/finite-fertilizer-native-persistence.md) · [Finite fertilizer native target admission](qa/finite-fertilizer-native-target.md) · [Finite fertilizer Runtime/GPU proof](qa/finite-fertilizer-runtime-gpu.md)

**Saved state and inventory**

[Incomplete dispatch safety](qa/legacy-dispatch-fail-stop.md) · [save exclusion](qa/dispatch-save-exclusion.md) · [native callback review](qa/legacy-native-followup-gaps.md) · [Full native domain engine proof](qa/owned-full-domain-engine-proof.md) · [Two-inventory engine proof](qa/two-inventory-session-engine-proof.md) · [Declared storage effects](qa/declared-storage-effects.md)

**Performance**

[Visible effect performance](qa/visible-effect-compaction-live.md) · [Grid cost](research/grid-cost.md) · [Snapshot validation allocation](qa/snapshot-enum-allocation.md) · [Remaining snapshot copies](qa/planner-snapshot-copy-allocation.md)

</details>

## Design records and history

- [Implementation baseline](BASELINE.md) preserves the previous simulation model and packed formats.

The [design records](history/2026-09-04/README.md) preserve earlier gameplay rationale, implementation descriptions, and dated technical findings. They describe their original code and environment, not necessarily the current implementation.

Deleted process documents remain in Git history. Earlier file-kanban tickets and evidence manifests are on branch `archive/file-kanban-2026-05-23`.
