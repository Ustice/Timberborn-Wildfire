# Returning unused water

The [return assignment](../../src/Wildfire.Timberborn/FireBell/BorrowedDutyBehavior.cs)
survives an interrupted brigade job or a former Warden’s walk. It records
the kind of equipment and an optional destination. The native equipment
inventory owns the water. On reload a missing store leaves the assignment
in place. The next eligible worker decision can [choose another
store](../../src/Wildfire.Timberborn/FireBell/BucketReturnSearch.cs).
Only a brigade bucket can use a bell rack. See the [four-bucket
recall](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-20--four-unused-buckets-and-three-places-at-the-bell)
for a full bell and a deferred deposit after reload.

## Historical fixed-destination prototype

Source checkpoints: `e176c30` (shared native root verification), `89b299b` (recovery), `ca7150e` (native cache fixture), `622baa2` (arrival-only reservation). Equipment dependency: `fed0a21` / `793dfcb`, documented in [reserved water return](warden-reserved-return.md). These checkpoints had no caller of BindReturn or water application. The newer [finite water sortie](folktails-finite-water-sortie.md) supplies an explicit QA caller; shipping station/grade selection and physical end-to-end acceptance remain separate.

Root integration through `1728337` also passes the Release native suite: **1,718 tests, zero failures/skips**, `/tmp/wildfire-integrated-borrowed-return-native.log`, with no compiler warnings.

The existing BorrowedDutyBehavior now owns a versioned, independently persistent return assignment and an optional exact native inventory reference. It derives RootBehavior while preserving its native component name and non-IJobBehavior ownership. The initial explicit binding installed one recovery root after verified native urgent roots and before Worker, preserving fertilizer recovery's immediate-before-Worker adjacency. Never-participating adults and old empty trips do not change their native root list. The current finite caller separates guarded PrepareRecovery (outside native root enumeration) from BindReturn (requires installed order; never inserts during Decide). Assignment remains a guarded pre-pickup operation; unsupported preparation is checked before mutation. Ordinary unsupported recovery reads decline and retain a diagnostic.

Water quantity remains solely in the existing native WardenEquipment inventory. Assignment with a deleted/missing destination survives independently; this distinguishes unresolved borrowed recovery from unrelated Warden water. Recovery never stores or reconstructs an application target or donor job. Native BehaviorManager saves only its current executor, so the actor-owned assignment survives when the manager saves a foreign WaitExecutor. The recovery executor is not additionally registered as IPersistentEntity.

Return-only movement uses existing FireWalk, current native district inventory/validator/access checks, physical stopping proximity and an exact Water1 capacity reservation created only after arrival. No capacity is held during walking. Arrival reserves under the existing guard, then the reserved equipment operation owns its own single guard; the caller validates current manager/phase/binding/destination before transfer and in its commit callback. Post-debit drift fails closed without refund. The arrival operation uses a local flag and finally releases its temporary capacity on ordinary false paths. Walking exit never releases capacity, including an identical foreign Water1/destination tuple. Temporary own-capacity cleanup remains independent of foreign-stock admission. Versioned executor data distinguishes return-only from the original unversioned four empty-trip phases.

Load performs no movement, demand, transfer or root installation. PostInitialize installs a loaded assignment's root. A first owned restored Tick stops the saved path and yields; later native arbitration replans. Missing/full destinations retain stock and assignment and defer retry; no replacement destination is selected. Death and poisoned-resource handling follow existing native teardown and shared guard rules.

## Executed evidence

- Focused borrowed-duty and existing fertilizer-order suite: **52 passed**. The native initializer fixture contains the changed RootBehavior but proves native initialization adds only its ten explicitly named adult roots. Both recovery installation orders preserve fertilizer adjacency, original foreign entries and idempotence.
- Actual SerializedWorldFactory.SaveEntity, BehaviorManager Save/Load and native EntitySaver/EntityLoader preserve an assigned/missing binding while the manager saves/restores WaitExecutor and omits inactive borrowed executor data. This fixture supplies component caches and the assignment; it does not call positive public BindReturn or serialize a complete game actor.
- Actual native inventory/reservation methods reject reserved, disabled or mixed stock; cleanup preserves foreign reservations. Actual existing driver protocol controls prove missing-destination return stops/yields without a new launch. Positive Unity liveness and reserved-amount decrement are not fabricated.
- Three counterfactuals fail: removing the behavior's IPersistentEntity contract loses the assignment on native actor save; using the admission predicate for cleanup leaves owned capacity when foreign stock is present. Restoring these changes makes both pass. A later counterfactual restores walking-exit capacity cleanup and incorrectly clears an identical foreign reservation; the arrival-only design preserves it.
- Full Release native suite: **1,718 passed, zero failures/skips** on final source; the earlier walking-reservation checkpoint passed 1,716. The first full run had one fixture omission: its supplied cache lacked the already globally decorated BorrowedDutyBehavior dependency. Adding that actual component restored the existing transform/event test; production access was not weakened.

Logs: `/tmp/wildfire-borrowed-return-arrival-focused.log`, `/tmp/wildfire-borrowed-return-arrival-full-native.log`, `/tmp/wildfire-borrowed-return-counterfactual-red.log`, `/tmp/wildfire-borrowed-return-arrival-red.log` and `/tmp/wildfire-borrowed-return-transform.log`. Design and native IL: `/tmp/wildfire-folktails-integration-review/RETURN-RECOVERY.md` and `behavior-manager.il.txt`.

## Remaining acceptance boundaries

No engine/game/deployment actions were performed. Controller proof must exercise actual PrepareRecovery followed by BindReturn and native initialized equipment/reserver, physical access/arrival, reserved transfer, native full actor save/reload and resumed ordinary work. A finite fixture may supply Water1 and a fixed eligible return inventory; that proves recovery, not river pickup or completed Folktails suppression.

The foreign-current persistence fixture has no outstanding return reservation, matching the final walking design. Native GoodReserver can separately persist a live reservation, but the installed manager has no public takeover API: its Tick retains the current executor until completion, and normal return exits release capacity before Success. No supported native takeover leaving that reservation has been reproduced. Arrival-only reservation was adopted as a cleaner inactive design, not a fix for a demonstrated native takeover. There is no saved reservation ownership token; recovery never infers ownership of a walking-time foreign reservation from its tuple. Full/missing destinations may remain unavailable indefinitely; retained water is conservation, not a promise of eventual delivery.


## Independent review and source scope

An actual tools-disabled Claude review completed against the earlier `89b299b` recovery/equipment packet: exit0, `is_error=false`, one turn, 425.68 seconds. Exact prompt, raw response and source-checked dispositions are under `/tmp/wildfire-borrowed-water-return-review/`. Its alleged swallowed-poison, capacity-per-access and unused-Own defects were contradicted by exact source/native caller evidence; no general clearance is claimed. The later `622baa2` arrival-only change was independently source reviewed separately and was not in that Claude prompt. No retry was made.

Final recovery delta excluding the separately reviewed equipment dependency: **337 net production lines across six files**, two new concrete helper types and one existing executor partial. The shared compatibility helper owns only identical installed-native hashes, field shape and ordered adult anchors; each recovery keeps its own insertion policy. This is consolidation of a real native contract, not a claim of fewer total lines. No Core/shader/runtime scheduler changes were made.
