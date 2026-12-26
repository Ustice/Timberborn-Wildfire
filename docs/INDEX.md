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

## Testing and earlier evidence

Start with the [settlement regression guide](qa/settlement-season.md) to choose a case.
The [observer guide](../scripts/qa/season/README.md) supplies the commands.
For performance, use the [recorder and matched runs](../scripts/qa/baseline/README.md).
See [package validation](TEST_PLAN.md#release-validation) for release checks.

[Earlier test reports](https://github.com/Ustice/Timberborn-Wildfire/tree/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa)
describe the builds used in those experiments.

## Design records and history

- [Implementation baseline](BASELINE.md) preserves the previous simulation model and packed formats.

The [design records](history/2026-09-04/README.md) preserve earlier gameplay rationale, implementation descriptions, and dated technical findings. They describe their original code and environment, not necessarily the current implementation.

Deleted process documents remain in Git history. Earlier file-kanban tickets and evidence manifests are on branch `archive/file-kanban-2026-05-23`.
