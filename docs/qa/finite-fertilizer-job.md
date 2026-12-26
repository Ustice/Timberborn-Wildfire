# Fertilizer delivery prototype

This is a historical test record. The unregistered workplace that supplied a
single offer has been removed. Farms and foresters use
[FertilizerDesignationWorkplaceBehavior](../../src/Wildfire.Timberborn/Fertilizer/FertilizerDesignationWorkplaceBehavior.cs).
See [the settlement replay](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-22--fertilizer-delivery-across-a-shift-change)
for the current save and reload checks.

## Original experiment

Source: `ef9e319` then `427aad5`, based on `cd26a4a`, plus the explicit pending-offer cancellation follow-up. The reviewed job draft was 398 lines across three files/four types; the cancellation adds two lines. Existing Resources net change is +58 lines. This is a finite explicit-offer prototype, not shipping fertilizer admission. No template/configurator/tool binding, recurrence, nearest-source search, new cargo ledger, or actor-driven simulator step is added.

A workplace holds one fixture-supplied plant, source inventory and limit. `CancelUnlaunchedOffer` explicitly clears only the pending offer; it does not cancel an active actor job, alter reservations or discard temporary eligibility failures. Successful native worker transfer assigns a beaver-owned `FertilizerBehavior`/`IJobBehavior`. The executor checks exact employment, native `PlanterBuilding.CanPlant`, range, live growing/nondead/nondying target, native soil ceiling, same district/public-output source, exact one-unit reservation, arrival and installed recovery ordering. Original placement and `CoordinatesAtBaseZ` soil coordinates are distinct retained facts. Four native hours bound this disposable job; that is a prototype cancellation limit, not a shipping scheduling policy.

Pickup uses the existing native satchel transfer. Once standing at the target, the existing normal resource coordinator offers one conditional ash application. Accepted `Added=1` consumes only within the existing positive privilege; Ready phase, exact target and actual native manager ownership are checked before consumption and before phase publication. Valid rejected zero changes disposition inside the same inner guard, without consumption privilege. Both completed dispositions rotate the fixed Water → AshCollection → FertilizerApplication order. Prepared/null retains that producer's turn and runs one ordinary step without trying another producer into the full queue.

## Executed managed evidence

- Full native adapter suite: **1,538 passed, zero skipped**. Core: **228 passed**. These counts describe the isolated source, before later root smoke/growth tests.
- Ownership counterfactual: removing Ready/manager/exit checks makes all three actual manager-boundary tests fail; corrected tests pass. This directly tests the common pre/post-consumption boundary, not positive Unity admission.
- Rejected callback save/capture/nested write attempts are excluded; consumption privilege is absent. An `IOException` or misleading nested `NotApplied` after a returned step becomes `Committed` with original cause retained, poisons further work, and cannot replay the swap. Changed receipt cell/limit/added fields cannot publish actor disposition. Null/full queue performs no callback or swap at this lower step seam.
- Actual native `BehaviorManager.SaveRunningExecutor` / `LoadRunningExecutor` invoke the new executor. A supplied surviving actor behavior restores cancel-only intent; missing behavior skips executor load. Load performs no movement or resource write. The first owned Tick clears intent even without an employer/target. This does **not** execute native `SaveRunningBehavior` under positive Unity object truth.
- Exact-source cleanup preserves foreign stock and capacity references and physical quantities. Actual managed `GoodReserver.UnreserveStock` clears its owned reference; positive Unity-dependent native reservation counter release remains an engine check.
- Actual native death during capture reaches later native listeners even if diagnostics throw; capture fails and the existing poison remains. No unguarded cleanup bypass occurs, repeated deletion unsubscribes once.
- An actual concrete Idle executor registered with the real Runtime fixture declines; one ordinary dispatch, field revision and normal save admission remain intact. **Accepted and Tainted concrete Ready-through-Runtime now pass in the [bounded Metal component proof](finite-fertilizer-runtime-gpu.md); null/full-queue remains an engine gate.** Lower receipt/scheduler proof is not substituted for it.

Scratch evidence: `/tmp/wildfire-fertilizer-finite-job/` contains full/focused logs, the ownership RED log, native lifecycle/walking IL and exact source reports.

## Required physical and native persistence acceptance

The [CPU native finite-persistence probe](finite-fertilizer-native-persistence.md) now closes full actor behavior-reference Save/Load, native stock reservation PostLoad/release and cancel-on-first-owned-Tick for supplied adult graphs. It includes real pickup for loaded saves and the native walker/model stop chain. Physical travel and complete adult lifecycle remain open; the supplied Ready-through-Runtime boundary is covered below.

The [CPU native target-admission probe](finite-fertilizer-native-target.md) also closes real native placement, computed group/range/soil admission and negative controls for supplied plant/employer graphs. The subsequent [Runtime/GPU proof](finite-fertilizer-runtime-gpu.md) adds actual public-source initialization, native employment/district membership, pickup, accepted/Tainted concrete Ready dispatch, native consumption/retention and separately settled current-transport growth. Adult liveness and post-pickup positions/Ready are supplied; physical travel and shipping bindings remain open.

The sole controller should use a disposable fixture world and explicit test-only composition of the native adult/workplace components plus the inactive fertilizer components. Native actor, employer, plant and inventory must be real GameObjects with native component caches; do not force fake-positive Unity truth. Initialize satchel and actor recovery ordering through the actual native modules. No production template admission is supplied by this change.

1. First prove the complete actor-owned behavior reference through native `BehaviorManager.Save/Load`. Test employer/source disappearance, no action during Load, and first owned Tick cancellation. Prove native source reservation counters release exactly once and loaded private stock survives for recovery; no application intent is resumed.
2. Use a real growing Carrot with the native Farmhouse employer/group/range and actual source district inventory. Record exact soil anchor, source access and observed actor position. Prove reserve → actual source arrival → pickup → target arrival separately from any phase-injected protocol fixture.
3. A bounded protocol fixture may explicitly supply real actor position/Ready phase and coherent field observation after an actual native pickup. Label this as protocol setup, **not a physical trip**. Exercise normal `Runtime.DispatchFireUpdate`, not a direct coordinator-only replacement: accepted one consumes exactly one native ash and publishes Ending; Full/Tainted/InvalidSurface zero leaves it loaded; full command queue runs exactly one ordinary step and does not try another prepared producer. Check native consumption/district accounting and all runtime followups.
4. Between preparation and receipt, change native running executor or phase. Before-consume drift must consume nothing and fail-stop the already admitted step; native consumed callback drift must retain actual consumed quantity and fail-stop without replay. Test callback save/nested write rejection and valid rejected disposition failure.
5. Complete a physical Forester/Pine route using the [native destination implementation and controller recipe](fertilizer-native-destination.md). Its managed proof does not establish physical travel.

## Native tree destination follow-up

The original finite-job source used center-only walking and did not establish Forester travel. Follow-up `5c8aa14` now uses actual `TreeRemoveYieldStrategy.Reacher.Destination`, native Walker.GoTo and verified endpoint/identity arrival while keeping soil coordinates separate. See [native destination evidence and physical acceptance](fertilizer-native-destination.md). Existing vector callers remain unchanged; no cutting, yield reservation or model adjustment is invoked. The source gap is corrected, while actual Forester/Pine physical delivery remains a controller gate.

## Independent review and finite-offer limits

An authenticated tools-disabled Claude review of exact `427aad5` completed successfully (exit 0, `is_error=false`, 287.78 seconds). Its prompt, immutable source hashes, full response and checked disposition are preserved in `/tmp/wildfire-fertilizer-finite-job-claude-review/`.

The proposed accepted-callback poisoning fix was rejected: actual Core already wraps failed native commits as `Indeterminate`; relabeling them `Committed` would be wrong. Rotating on prepared/null contradicts the approved full-queue contract. Releasing a reservation without exact source identity would release foreign reservations; native reservation deserialization already uses the same inventory reference serializer and rejects an obsolete reference.

The stale pending-offer finding led to an explicit internal `CancelUnlaunchedOffer`, with a regression showing that an active native manager/executor, reservation, source quantity and movement remain unchanged. Cancellation is idempotent and requires an explicit fixture/control caller; it does not automatically discard on temporary worker unavailability. Failure after reservation/native launch still ends that attempt rather than reacquiring another access. This does not establish a shipping designation lifecycle. No automatic retry/recurrence/cancellation policy or broader cleanup was added.
