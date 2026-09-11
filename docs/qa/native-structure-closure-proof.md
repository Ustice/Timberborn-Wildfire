# Native structure closure proof

Managed native investigation of independent closure ownership. The original proof did not activate a same-entity alternative to reconstruction. Construction safety now uses this native blocker contract through `FireConstructionSite`; it does not change the finished-building damage threshold or material lifecycle route.

The installed `BlockableObject.Block(object)`/`Unblock(object)` APIs track independent owner tokens. They mutate the token set before invoking ObjectBlocked/ObjectUnblocked, emitting events only for the first blocker and final release. A wildfire-owned token can therefore coexist with native player pause without writing the player's persisted Paused field.

Actual managed native test cases prove:

- Repeated Block/Unblock is idempotent; one owner cannot remove another owner's closure.
- Actual PausableBuilding.Pause/Resume methods coexist with a separate fire token in both release orders.
- Block and Unblock callback exceptions occur after token mutation; the existing NativeResourceTransaction becomes indeterminate and prevents replay/save.
- The actual Workplace.OnObjectBlocked → UnassignAllWorkers → Worker.Unemploy chain clears native employment and emits unemployment. Closure is not employment preservation.
- ConstructionSite.IsOn remains false until all blockers release.

Full native suite at the original proof: **827 passed**, zero failed/skipped. The construction-safety extension also checks the actual mod-owned token against native `ConstructionSite.IsOn` and tests flames and residual heat separately from cold fuel. These fixtures use actual installed managed methods and callbacks; they do not create GameObjects, fake Unity liveness, or prove native world registration, live movement, positive scene resolution or actual builders.

Closure is separate from repair. Reopening cannot heal structural damage or mint construction materials. The existing rollback selects Unfinished for every positive damage; its 10% helper is unused. No alternative threshold is adopted here. Moving reconstruction later can reduce disruptive lifecycle work while preserving the need for material-funded repair; a subthreshold scorch policy would still need a conserved minor-repair path.

The current reconstruction deletes A and creates a distinct unfinished B. Normal ConstructionSite completion marks that same B finished; special DeleteOnFinishConstructionSite blueprints require separate handling. Exact repair ownership must track B directly, preserve A's retained origin tombstone, and never forward delayed A events or cell-selected repair effects to B/C.

Replacement also depends on GPU material birth semantics. Archived/CapturedSource adoption requires the same identity, and Fresh starts history at zero. A new native Guid/TargetId cannot silently inherit A by changing the origin binding or refill its material through a fresh default. B needs an explicitly conserved repair-material birth or a separately designed GPU-authorized history-preserving transition. This proof changes neither protocol nor policy.

## Owned closure prototype

The development owned session now explicitly synchronizes native structure closure after a completed step and after exact checkpoint restore. Staging a second GPU backend remains free of native closure effects. Closure derives from canonical positive body damage or any active owned cell with flames or heat at least five. Cooling releases only undamaged buildings; it cannot erase damage or replenish material.

The native adapter resolves exact entity Guids, checks component ownership, and keeps one independent blocker token per building. It never resolves replacements by location, writes player pause, or transfers a retired owner's closure to a new building. Delivery runs under the same resource guard as save and inventory mutations. Explicit development-session discard releases its tokens; indeterminate native mutations remain fail-stop.

All 2,052 native tests pass. New managed coverage checks multi-cell cooling, persistent damage and exact restore, no effects during restore staging, replacement identity, and callback reentry/failure. All 45 deployed files matched.

Native `QA-Owned-StructureClosureFixture` retained Hauling Post `42c27595-04d0-4a11-867f-4475f6b57971`, target 252, with five assigned workers. Igniting owned cell 32611 closed that exact building at tick three: `fire_blocked=True`, `native_unblocked=False`, and `player_paused=False`. Native saves showed all five workers unassigned, and the native panel displayed Workers 0/5. At tick 75 all 18 building cells had zero heat and flames, canonical damage was four, and 85 aggregate fuel units remained. The building stayed blocked; closure did not delete it or heal its damage.

Actual GPU restore was exact. `QA-Owned-StructureCold` and native UI reload/resume into `QA-Owned-StructureReloaded` retained an identical 4,530,144-byte owned payload (`e32dff4b8d96efc83d9a657da08cf5811e9131bd1b241961176aedf5b91e8494`) and every inventory. Resume restored the cold damaged building's native blocker. Toggling player pause on and off through the native panel left the independent fire token blocked in both states. Evidence is under `qa-evidence/owned-native-staging-2026-09-11/structure-closure-*`. Owned repair and production activation remain separate work.


## Native closure explanations

The owned closure adapter now publishes native floating icons and selected-building status messages through one presentation component per native building. It shows “Closed: unsafe fire heat” while an owned cell is dangerous and “Closed: fire damage” after cooling if canonical damage remains. The statuses are derived, never saved as a second authority. Explicit session discard deactivates them with its blocker; deletion lets the native status subject remove its registrations. Status publication runs inside the same guarded native delivery as closure.

All 2,057 native tests passed and all 45 deployed files matched. On `QA-Owned-StructureStatusFixture`, the previously damaged warehouse at (21,24,4) restored its cold damage icon and retained 30 Fertile Ash. Igniting replacement warehouse `b1a9b9c4-ea8b-4e51-963d-7817bc35a7d4` at (26,24,4) showed the red heat icon and unsafe-heat message at tick 193, while its damage status remained inactive. Native UI reload into `QA-Owned-StructureStatusHotReloaded` retained every inventory and the exact 4,534,853-byte payload (`3ded2d2c60bb19be324b3312ad41cf306abd1c1a7f9dcf3e781b6849e218d8d4`), and restored the heat status.

At tick 253, that warehouse had fuel zero, heat zero, its fire blocker still active, heat status inactive and damage status active. The native panel showed the lasting-damage message. Explicit QA Stop removed both buildings' fire icons and the selected status. Normal native UI reload and resume into `QA-Owned-StructureStatusCooledReloaded` restored the cold damage status, every inventory and the exact 4,534,855-byte payload (`2be06d2e9b06a8092088e15ce78cf12ee73efd3b0ce43d46a7d37679ddb5ce0c`). Evidence is under `qa-evidence/owned-native-staging-2026-09-11/structure-status-*`. This closes the prototype's silent-closure presentation gap; normal-player repair controls and owned production dispatch remain open.
