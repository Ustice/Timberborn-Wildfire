# Native owned session staging

The development-only probe constructs an unpublished owned session from a complete native colony capture, reads its actual GPU buffers, serializes the complete owned snapshot, constructs a second GPU backend through complete restore, and requires byte-identical re-encoding. Each backend owns a cloned ComputeShader so its buffer bindings cannot replace those of the running legacy simulator. Both sessions and shader clones are disposed after verification. Neither session steps or publishes into gameplay; the hazard sink rejects any accidental delivery.

Initial native accounting explicitly chooses catalog capacity for constructed bodies and zero catalog capacity for unknown material. Known natural bodies use one positive declared primary yield as their one-time body capacity: Cuttable for trees, and Cuttable or otherwise Gatherable for other plants. Auxiliary seasonal yields and every inventory role are excluded from body capacity. Material projection still represents known physical stock separately. This declared-capacity choice does not replace actual native yield or authorize later reconstruction of spent fuel.

## Native failure and fix

The first real GPU session constructed successfully, but complete restore rejected living `BlueberryBush(Clone)` owner `00685db2-2596-477d-af63-01809fc3809d` with disabled Gatherable yield. The native save showed growth progress `0.584767342` and zero currently exposed Berries. The physical plant was still present. Existing restoration treated unavailable harvest on a living plant as unsupported terminal material.

Complete restore now accepts known living crops and vegetation with classified named yields while retaining exact saved GPU and body-accounting authority. It does not infer actual harvest from the declared yield. Disabled-yield plants remain ineligible for fresh material activation; dead plants still require their separate lifecycle route. Supplied-world regressions cover active/archived history with zero or three archived fuel bands, complete codec equivalence, unchanged capacity, no native effects and rejected dead-state admission.

## Verification on September 11

All **1,968 native-assembly tests** pass and all **45 deployed artifacts** match. Timberborn launched normally without arguments. `QA-Owned-StagingFixed` was a byte-identical copy of the same tick-six fixture used to reproduce the failure.

The native probe completed for **165,000 cells and 953 owners**, using two real GPU backends and complete native rereads. The **4,512,697-byte** encoded snapshot was identical after restore, with SHA-256 `9037d984e51bc09e549c94b1c3b23c1d9adb6966add4cf8e19499df4b3a41b3a`. This colony also contains 189 dead Pines, 114 dead Oaks and 87 dead Birches; their retained tree material passed the complete observation route.

The running legacy game then saved `QA-Owned-StagingFixedCaptured` at tick eight with 835 legacy targets and zero burning cells. Native entity membership and every inventory matched the source fixture. Evidence is in ignored `qa-evidence/owned-native-staging-2026-09-11/`, including the initial failure, native source inspection, exact final log, tests, deploy and parity.

This proves native/GPU construction and complete in-memory codec restore. It is not yet an owned gameplay step, native owned save-file activation, live owner birth/retirement proof, or structural repair integration.

## Retained-owner advancement

`AdvanceRetainedWorld` now stages current native definitions, placement and baseline against exact saved accounting and GPU history. The final full native reread must agree before managed registry/consumer publication. A whole material handoff then precedes the step when needed, and a completed accepted receipt is mandatory before consequence delivery. A deferred handoff does not run an ordinary step. Preflight failure leaves published managed state and the GPU untouched; indeterminate/rejected execution prevents saving. Reentrant advancement, capture and disposal are excluded.

Seven managed coordinator cases cover movement of spent fuel with unchanged body history and complete restore, changed membership/definition or late native movement before execution, deferred handoff and retry, rejected receipt poisoning, and a not-applied upload failure with reentry checks. The full native suite passes **1,975 tests**.

The 45-file matching local build loaded `QA-Owned-AdvanceFixture`, copied from the previous tick-eight native capture. The development probe constructed and restored the complete owned session, executed one cold owned step at tick one with **zero deltas and zero damage targets**, and required exact complete codec restore into a third real GPU backend. The legacy game then saved `QA-Owned-AdvanceCaptured` at tick ten; every native inventory and entity identity matched the source.

This is a bounded cold owned step inside the loaded game, with isolated shader bindings and no gameplay publication. Native birth/retirement, burning effect delivery, structural repair, production scheduling and performance remain separate work. The full-world preflight is a correctness implementation and has not been accepted as a per-frame production schedule.

## Native membership advancement and interactive checks

`AdvanceNativeWorld` stages births and explicit absent-owner retirement alongside retained accounting. Every historical identity is reread; deleted, uninitialized, invalid and resurrected retired identities reject before publication. New owners require supported fresh material and receive initial accounting once. Retired original witnesses remain in the complete saved history. Managed regressions include replacement, overlapping building removal revealing spent tree material, exact restore, and deferred/rejected execution. The native suite passes **1,981 tests**; **70 script tests** pass.

Development-only `qa-owned-start`, `qa-owned-step`, `qa-owned-status`, `qa-owned-verify`, and `qa-owned-stop` commands retain an isolated session for deliberate native lifecycle experiments. They do not publish it as the production simulator. Verification restores the complete codec into another actual GPU backend and compares exact bytes.

In `QA-Owned-LifecycleFixture`, native builders paid three Logs and completed `SmallWarehouse.IronTeeth` owner `8fda4796-c62e-4bed-9448-2dc85654830d` at (24,24,4). An owned step admitted the building: tick one, 954 owners, 2,482 known slots, zero damage. Complete actual-GPU restore was exact (SHA-256 `5a652e091020e7505044f6c2350cd3d7a46d9eb1c889e50e6200791f3ed6350d`). The native save `QA-Owned-WarehouseComplete` is at legacy tick 55.

Normal demolition removed that owner and created `RecoveredGoodStack` owner `7c446444-ad8b-4536-8fc8-2ef81a72c3f6` with three Logs. The next owned step rejected `UnsupportedInventoryRole` before publication. This identifies a concrete recovered-stock route still needed; native demolition retirement is not yet claimed as passed. Other pending work includes unready plant and repair activation, stock epochs, burning delivery, native owned save activation, production scheduling and performance. Evidence is in `qa-evidence/owned-native-staging-2026-09-11/`.
