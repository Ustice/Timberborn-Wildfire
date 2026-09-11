# Native damage membership

The production initializer previously registered damage targets only once. Native buildings and plants created afterward did not receive damage state until a reload. `TimberbornNativeMembershipLifecycle` now coalesces native creation, finished-state and deletion notifications before the next fire tick. Tree cutting also invalidates membership. The collector excludes previews and unpositioned entities.

`ReconcileNativeMembership` stages a complete observation before publication. Existing identities keep their original accounting descriptor, damage and last-damaged tick, even when current harvest yield differs. New identities receive their actual descriptor; missing identities retire. Duplicate identities, changed specs and invalid footprints reject before publication. Unchanged entries retain their previous state and applied-event objects.

## Executed native proof

Local evidence: `qa-evidence/live-registration-2026-09-11/`. The development build passed 1,916 native tests; all 45 deployed files matched. Timberborn launched normally without arguments. The existing disposable Iron Teeth colony loaded at tick 2706; no save reload occurred during construction or planting.

- Native builders completed small warehouse `e44b9017-ebc4-486c-85bd-cc98c97cbf75` at `(22,24,4)`, paying three Logs. Its damage target appeared by tick 2716 and remained registered after construction finished.
- A naturally spawned birch, `9c0b959b-e0e6-43f2-af0b-645e74ca197c`, registered at `(6,48,16)`.
- Farmers planted canola `2f34482a-4ffe-4b8f-80c1-24a31a9df401` at `(23,26,4)`; its crop damage target appeared by tick 2769.
- Kohlrabi `5883afa6-adc2-4fc8-927e-073562402fc9` remained excluded, consistently with its explicitly nonburnable catalog profile.
- Native demolition removed only the empty test warehouse. By tick 2772 its entity and damage target were both gone.
- All 831 original targets retained identical damage and last-damaged ticks through these operations. `native-membership-checks.json` records ten passing checks. Unit coverage separately exercises nonzero damage preservation and atomic rejection.
- A normal GUI reload at tick 2772 preserved every damage row, packed fire cell and transport field exactly (`membership-reload-checks.json`).

## Remaining boundary

This fixes damage membership, not material activation. Before reload the completed warehouse cell `22422` and planted canola cell `22623` still had zero fuel. Canola also retained zero fuel after reload: the legacy restore deliberately preserves saved fuel for currently burnable material, so reloading is not a remedy. Their native existence does not establish a working combustion input. Material transitions must also preserve remaining fuel, material metadata, overlapping owners and save history; this report does not claim that work is complete.
