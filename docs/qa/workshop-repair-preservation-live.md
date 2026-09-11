# Workshop stock, batch and repair verification — September 10, 2026

Native Timberborn `1.1.2.4-52e959e-xsm`, macOS / Apple M2 Pro. Source `6e7a194` includes stock and construction-cost fix `d2a4427`. All 45 installed files matched the Release development build. The unchanged shader bundles were reused. All 1,893 native tests pass; two actual Manufactory cases cover paying once for the interrupted batch and paying normally for the next batch.

The copied 13-beaver Folktails fixture starts with a paused Grill at `(16,14,4)`, tick 72. It contains four logs, 28 potatoes and seven grilled potatoes. Resuming through the native UI under the explicit `natural-ignition-test` preset produces a fire at tick 80. The default preset is restored immediately. This accelerates ignition opportunities only; it is not default incident pacing evidence.

| Checkpoint | Native result |
| --- | --- |
| Fire damage, tick 80 | Original Grill becomes an unfinished replacement at 75% construction. Four logs, 27 potatoes and seven grilled potatoes survive in its production inventory. Nineteen of the native 25-log building cost remain in construction inventory. |
| Interrupted batch | Recipe, 80% fuel, 7.21% progress and `IngredientsConsumed=true` survive reconstruction. The earlier helper dropped this flag; an actual native-method regression reproduced charging a second input. |
| Cooled, tick 140 | No heated or burning cells remain. The same full Grill entity, production stock and construction stock persist. |
| Repair supply | A separate copied save adds exactly six logs to the District Center. Everything else matches the cooled save. Native load and exclusive capture preserve the complete Grill, all inventories, and fire/transport state. |
| Repaired, tick 240 | Native builders finish the same replacement entity using those six logs. Construction inventory contains 25 logs and the District Center has none. The normal building appearance returns; Ibuax is working at the Grill. |
| Production resumed | Four logs, 24 potatoes and 19 grilled potatoes remain. Twelve additional products, three subsequent input charges and an active batch are consistent with preserving the original paid input. No second charge for the interrupted batch. |
| Repaired reload | Complete Grill, every inventory, all entity IDs and full fire/transport payload match exactly. |

The final native run passes 18 saved-state comparisons. Intermediate `d2a4427` checks separately proved stock and construction-cost preservation plus exact damaged-state reload before exposing the batch-flag bug. Evidence is under ignored `qa-evidence/workshop-repair-preservation/`: command receipts, exclusive native save hashes, screenshots, build logs, `compare-batch.py` and `batch-checks.json`. Saves are `QA-Batch-*` in `ExperimentalSaves/QA Generated Folktails 2026-09-10`.

This verifies this legacy reconstruction and finite-supply repair scenario. It does not establish all damage stages, repair blocking throughout an active incident, general warehouse/cargo conservation, owned-material replacement lineage, default ignition balance, or release-package acceptance. Native production inventories are hidden by the unfinished building UI but remain in the save and become visible when construction finishes.
