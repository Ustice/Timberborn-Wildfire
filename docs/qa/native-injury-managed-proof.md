# Native injury and interruption of a Warden

The managed API proof below runs in tests. Opt-in settlement replays cover interruptions on approach and while preparing to spray. No automatic damage, injury dose/cadence policy, dispatch binding, UI, admission switch, or separate health ledger is introduced. Natural ignition and real injury activation remain outside release readiness until avoidance and cargo recovery are validated.

Run the bounded proof with the installed Timberborn build:

```sh
dotnet test tests/Wildfire.Timberborn.Tests/Wildfire.Timberborn.Tests.csproj \
  --configuration Release --filter 'FullyQualifiedName~NativeInjury'
```

The fixture reads `StreamingAssets/Modding/Blueprints.zip` beside the configured managed assembly directory. It constructs native Blueprint/Need data using the installed Injury limits and critical/work-refusal specs. The native Blueprint constructor copies specs; the fixture uses the copied NeedSpec so `HasSpec<CriticalNeedSpec>()` is real. The installed InjurableNeedSpec marker is not exercised by this NeedManager/WorkRefuser fixture; it makes no claim about native random-injury admission. Only component dependency fields which would normally be wired by the world are supplied manually. No GameObject is created, no native liveness result is forged, and no automatic entity lifecycle is claimed.

## What executes

- Native `NeedManager.ApplyEffect(in InstantEffect)`, `Need.Apply`, and native clamping. Negative effects add to existing injury; points stay within the installed [-1,0] limits. Positive effects use native treatment polarity. Fractional test inputs are boundary probes, not adopted wildfire doses.
- Actual `NeedManager.Save` and `Load`, using native EntitySaver/EntityLoader, SerializedEntity, ObjectSaver and SerializedNeedValueSerializer. Restoring saved points then adding injury preserves preexisting injury. This tests component serialization in memory, not the whole game save pipeline.
- Missing Injury silently does nothing; disabled Injury remains registered but changes no points. A future caller must check both existence and enabled capability rather than treat absence/no change as damage applied.
- A saturated need emits no second critical-state transition. Therefore event count alone cannot establish whether an effect call completed.
- A throwing critical-state subscriber leaves the newly mutated points and suppresses later listeners. Repeating the effect adds more injury without replaying the missing state transition. Loading also sets points before emitting callbacks, and emits critical-state callbacks even if already critical; load can fail after restoring points.
- Actual `WorkRefuser.OnNeedChangedCriticalState` → `UpdateRefuseWork` → `Worker.Unemploy` → `Workplace.UnassignWorker`. Even a fractional negative Injury value triggers work refusal with the current blueprint. The worker's workplace reference is cleared and the workplace assignment list emptied before employer/worker notifications. Successful order is workplace-unassigned, worker-unemployed, refusal-changed, injury-active. Healing clears refusal but does not re-employ the old job.
- A throwing workplace-unassigned subscriber leaves injury, refusal and unemployment mutated, while worker-unemployed and injury-active listeners are skipped. Repeating injury does not repair that event chain.

The fixtures deliberately do not introduce an `ApplyOnce` token API: an attempted mutation needs real persisted attempt ownership before such a promise can be made. Native points belong to NeedManager; the future exposure module owns its observation interval/cooldown, with a distinct uncertain-operation outcome. A post-mutation exception cannot safely be relabeled unsupported or automatically retried.

## Recovery without treatment

The installed Injury blueprint gives an enabled beaver +0.10 Injury points per day. The managed test starts at −0.25 and calls the native manager’s single-need update with an hour per update. The first update consumes the recent-effect flag. After 24 more hours the resident is at −0.15. After another 48 hours the need is clear, with exactly one critical transition in each direction. No treatment effect is applied in the fixture. We observed bed use in the settlement, so this passive result comes from the managed test.

The installed medical beds for both base factions specify +0.015 Injury points per hour of use. The need update suppresses its passive change when an effect has just been applied. Do not add the two rates together. Badwater contamination has a daily delta of zero. The local definitions classify Injury as StateWithAlert and badwater contamination as Alert. These examples support the distinction between self-resolving and persistent conditions. They do not establish a universal color rule for all alerts.

## Boundaries still requiring Unity/Timberborn

The employment fixture calls real managed listeners, but it does not construct a live employee, attach every game/mod subscriber, run BehaviorManager, advance navigation, or populate a colony inventory. It therefore does not prove reservation or carried-goods conservation across the full native unemployment lifecycle, nor the next tick of Warden/Ash/Carry executors.

Native `Worker.Employed` uses BaseComponent liveness for its workplace. That path reaches cached Unity GameObject state; earlier isolated native experiments established that fabricating a GameObject outside Unity triggers engine-only Object initialization. We do not work around that with a fake truthy object. The WorkRefuser/Unemploy path itself is executable using plain native references and lists, so this proof stops after those real callbacks.

Source expectations to verify rather than count as managed gameplay proof:

- A critical need can end the Warden executor before the worker reaches safety. The live interruption below confirms water retention. We still need an arrival observation for retreat and an interruption while the station has an outstanding stock reservation.
- Ash cancels before collection on lost employment. Once it has a receipt and carried ash, it still returns/deposits without minting or losing units, even while no longer employed.
- CarryEmergency rejects new critical-need admissions. An already owned escape preserves cargo; its critical-needs Holding limitation is unresolved. If injury arrives before a new emergency claim, admission ordering can prevent rescue. Do not clear Injury or grant immunity based on job type to hide that gap.

## Controlled interruption in the game

Run `bun scripts/qa/season/iron.ts injury-standard <archived-stock-dawn>` with the same private compute and effects bundles used for the stocked grove. This mode triggers on a healthy Warden approaching the fire with water. Use `front-standard` instead to interrupt the Warden while preparing a spray. It applies one native Injury effect of −0.25 and follows that resident by ID even after reassignment. The value is a test input. The ordinary mod makes no injury call. A failed observation ends the trial without retrying the effect.

The audit checks the synchronous need change, station and equipment counts with reservations, the subsequent interruption, the replacement responder’s spray receipts and saved Injury points and equipment. Review the native alert in the screenshot separately.

### From the spray site to the medical bed

The private observer follows the worker’s transform for 96 native ticks after the effect. A navigation access point can be a tile away from the actual beaver. The audit joins the start to a live burning target and checks both occupied heights, every consecutive straight segment against both surrounding fields, arrival at the bed and continued treatment. The saved behavior, executor, owner and physical tile must agree with that destination. A missing observation, a position jump over two tiles in this fixture or a hazardous segment fails the check.

In one clear-route replay the beaver stood two tiles from a burning oak at step 613. Treatment started 21 native ticks later at step 625. No sampled foot or head cell contained fire. These straight segments approximate the path between observed positions. They cannot resolve every within-tick turn. Safe travel from this spot says little about what an injured worker would do if a new flame cut off the path.

## Returning unused water

Run `bun scripts/qa/season/iron.ts recovery-standard <injury-trial>` to follow the same resident for another day. The replay loads a copy of the dawn save without applying another injury. It requires the original compute bundle.

For an extracted Mac playtest, keep `WILDFIRE_QA_PACKAGE` pointed at the same unmodified `Wildfire` directory for both days. Keep the matching build number in `WILDFIRE_PLAYTEST_BUILD`. Leave `WILDFIRE_GROVE_SHADER_SHA256` unset for the reload. The runner checks the compute bundle against the parent trial.

The private SeasonObserver watches the former Warden’s equipment and the district’s small and medium tanks. It records the stock changes in `bell-water.txt`. Only a one-unit tank credit immediately following that worker’s debit counts. The audit reconciles every observed tank with both saves, including drinking and hauling during treatment. For older archives without a ledger, `recovery.audit_patient` checks the patient history alone. New runs require both checks.

The audit requires the critical injury to end employment immediately. It checks that the resident stays off the station roster at every loaded observation, including after reload. A new assignment after delivery is fine. Injury, cargo and the fire field must survive reloading. The worker must retain the water through treatment and walk to storage after recovering. Between the last loaded reading and the first empty one, the same resident must deliver one unit and storage must increase by exactly one. The following dawn must show empty equipment and no pending return.

An idle former Warden with a full tank can enter this recovery during post-initialization or on finishing an interrupted sortie. Neither an active Warden trip nor a different bucket assignment can be replaced. A Warden still employed by a station can keep a charge for the next call. The optional WardenTank flag on a pending return distinguishes the gear from an ordinary Folktails bucket. No stored water amount is added to the assignment.

The follow-up audit checks that the same actor occupied the same Iron Teeth medical bed at steps 637, 697, 797, 947, dawn and immediately after reloading. It requires the bed to own the active attraction behavior, the resident to run the effect executor and the resident’s position to match the bed tile. A walk targeting the bed is insufficient. In both paired trials those checks passed.

On December 22, an Iron Teeth Warden was injured on approach at step 601 in Mac .198. A replacement made six sprays. The original worker kept one unit of water through treatment and the dawn save. After reloading the same checkpoint with both the private return search build and the unmodified .198 package, the worker recovered at step 1108, started walking at 1109 and delivered the water to a small tank at 1112. The tank went from zero to one. At the next dawn the equipment was empty and the return assignment had cleared.

All 461 shared patient readings matched. The package replay missed the rendered sample at step 1110 during the walk. The readings on either side still showed a full pack. The observer reconciled 63 stock events across 13 tanks and the worker’s equipment. Stored water fell from 361 to 315 over the day, so the district total alone could not establish the return.

A fresh December 23 replay on Mac .239 matched all 461 shared patient readings after reload and captured step 1110 with the tank still full. The same resident returned one unit at 1112. The replacement Warden started fetching sooner during the fire, so the two incidents differed before dawn.

Both approach trials recorded a 2.103-tile gap between consecutive positions when the Warden switched to the native walk to treatment. That exceeds the two-tile continuity limit used for the separate spray-site trial. The approach trials establish treatment and delivery. Safe escape and a burn dose for normal play remain unverified.

## Remaining controller coverage

Extend the development-only observer on a fresh disposable copy for each case. It should select one stable native EntityId and execute exactly one public NeedManager InstantEffect, with no tick-driven damage. Record pre/post points, need enabled/critical flags, current behavior/executor, worker/workplace IDs, carried good/count, raw stock/capacity reservations and source/destination inventory totals.

Exercise the event at a real Warden fetching, approaching/spraying and returning; an Ash worker before collection and after a positive receipt; and a carrier before emergency admission, escaping and Holding. Inspect immediately after the synchronous call and after the next ordinary behavior tick. Require actual safe-route/arrival receipts, not canceled-walk completion. Save/reload healthy cases in each owned phase and verify points are restored once with native reservation/cargo ownership intact. Test partial failures only in a disposable run whose save is explicitly blocked after the injected failure; inject one temporary throwing subscriber, capture the changed points/job state, and do not retry the dose or overwrite the baseline save.

An empty-handed idle/wander evacuation is separate movement coverage. General injury integration alone does not demonstrate avoidance. Native injury visuals, medical-bed behavior, player control, death and deletion must be observed in the game before release claims.

## Original managed validation

On the installed native build, the full Release native suite passed 715 tests with zero failures/skips, including eight new Injury fixtures. Log: `/tmp/wildfire-responder-feasibility/injury-full-tests.log`. No Unity or game process was launched for this proof.
