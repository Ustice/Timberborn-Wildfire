# Owned paid reconstruction

The first owned reconstruction slice is explicit development QA for a fully destroyed, cold Hauling Post or Small Warehouse. It supports empty non-construction inventories and no structural dependents. Partial damage, unsupported building families, surviving usable stock, and dangerous cells reject before native preparation or mutation.

The session uses the exact retained owner and canonical damage. The adapter verifies its original native construction cost, captures the blueprint and placement before deletion, and disables native recovery. Finished construction inventory is already-paid body backing; it is discarded with the destroyed body. No salvage is added to the replacement.

The native replacement has a distinct Guid, starts unfinished with empty inventory, and requires its full original cost from ordinary builders. A typed player-preference snapshot preserves requested workers, worker type, workplace priority, volunteer consent, and pause through native setters and exact readback. Small Warehouse preferences retain the selected good, hauler priority, and one settled storage mode through native setters and exact readback. Neither snapshot copies employment or resource state. The replacement receives no owned material before native completion. Subsequent lifecycle reconciliation retires the old origin and archives its exact remaining GPU material. The completed replacement is an ordinary fresh native material birth; it never inherits the old target, damage, or archived slots. This is full-cost reconstruction, not proportional repair or a new material-transfer protocol.

Preparation is read-only under the shared resource guard. Native mutation and identity receipt run under its mutation scope. Failure after deletion or creation prevents replay and saving. The development command is `qa-owned-rebuild <owned-cell-index>`; advance once afterward to reconcile the native lifecycle. The command does not pass arguments to the game launcher.

All 2,057 native tests and 70 script tests pass. Tests cover original retirement, exact archives, no material while unfinished, distinct completed ownership, complete restore, rejected hot/partial damage, safe preparation failure, and fail-stop mutation failure. All 45 deployed files matched.

## Native payment, completion and two reloads

`QA-Owned-PaidRebuildFixture` copied the cold damaged Hauling Post checkpoint. Its district-center output was deliberately authored to contain 20 Logs and 10 Planks as finite QA supplies; the owned checkpoint was unchanged. Normal builders performed all subsequent delivery and construction. Fixture authoring is recorded in `structure-rebuild-fixture.json`.

The original Hauling Post `42c27595-04d0-4a11-867f-4475f6b57971` was replaced by native unfinished entity `4ad48f30-9ed8-4338-88e3-e549585fdcb2`. The native panel showed 0% construction, Logs 0/20 and Planks 0/10. Tick 76 retired the original owner and archived its 18 slots byte-for-byte. No recovered stack appeared; every other inventory was unchanged. The replacement had no inventory stock, owner binding, or active fuel. Actual GPU restore was exact.

Ordinary construction reached 18 Logs, 10 Planks and 1.71875 build hours (the panel showed 85%). `QA-Owned-RebuildDeliveryFast` at owned tick 78 contained a 4,532,287-byte payload (`73018ec3e44f5011ac7594b28459eed75f678797860fb417d557cfbe4242fc01`). Normal UI reload and explicit resume preserved that payload, every inventory, and the entire replacement entity exactly. Construction materials still supplied no owned fuel.

Builders then completed the same replacement Guid with the full 20 Logs and 10 Planks. It became target 964 at tick 79, with 18 fresh slots, total fuel 90, no inherited damage, and no fire blocker. The native panel showed Workers 5/5. All 18 original archives remained exact and retained under the retired original identity; the old damage registration was retired rather than transferred to the replacement.

`QA-Owned-RebuildFinished` contained a 4,533,825-byte payload (`8e9941628e325d9f979fb5eaac537b563314c29f590dfefeede19b54d4328168`). A second normal UI reload and explicit resume into `QA-Owned-RebuildFinishedReloaded` preserved that payload, every inventory, and the complete replacement entity exactly. Native readback confirmed the new identity, fuel five in cell 32611, no fire blocker, and player pause off. Evidence is under `qa-evidence/owned-native-staging-2026-09-11/structure-rebuild-*` and the `QA-Owned-Rebuild*` saves.

This proves the full-cost empty-Hauling-Post route. Other building families, stock conservation across reconstruction, partial repair, structural dependents, and automatic production dispatch remain open.

## Nondefault workplace preferences

The follow-up settings build passed all 2,057 native tests and all 45 deployed files matched. `QA-Owned-RebuildSettingsFixture` copied the cold damaged original with three workers requested, VeryHigh workplace priority, and player pause enabled. Worker type remained Beaver and Iron Teeth volunteer consent remained false.

Native reconstruction created `c746b496-7539-4d3d-9d75-6d0305813ac4`. `QA-Owned-SettingsBefore` and `QA-Owned-SettingsPending` had identical Workplace, WorkplaceWorkerType, WorkplacePriority, PausableBuilding and Wildfire.FireBrigadeWorkplace fields across the replacement. The native panel showed Workers 0/3, highest workplace priority, Paused, and zero supplied construction materials.

Normal UI reload/resume into `QA-Owned-SettingsReloaded` preserved the complete replacement entity, every inventory, and the 4,530,425-byte owned checkpoint (`49307c294aeb0177eec64f41f935a7b87739e0ffc67cd2c0428fe2852f2cac2a`). After explicitly using the native Resume control and prioritizing construction, ordinary builders completed the full 20-Log/10-Plank cost. `QA-Owned-SettingsFinished` retained three requested and assigned workers, VeryHigh workplace priority, Beaver worker type and volunteer consent false. Its actual GPU restore was exact. Evidence is under `qa-evidence/owned-native-staging-2026-09-11/structure-settings-*`. Bot selection and affirmative Folktails volunteer consent remain outside this live fixture.
