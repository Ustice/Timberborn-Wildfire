# Native injury and interruption of a Warden

The managed tests exercise the installed needs and the [direct flame adapter](../../src/Wildfire.Timberborn/Beavers/BeaverFlameInjuries.cs). In normal play, sustained contact with fueled flames can cause Injury. The Warden replays below inject the effect at a chosen moment so the interruption is repeatable. The [paired factory replay](../../scripts/qa/season/README.md#wet-fur-and-direct-contact) exercises the contact rule itself.

Run the managed tests with the installed Timberborn build.

```sh
dotnet test tests/Wildfire.Timberborn.Tests/Wildfire.Timberborn.Tests.csproj \
  --configuration Release --filter 'FullyQualifiedName~NativeInjury|FullyQualifiedName~NativeFlameDelivery'
```

The fixture reads `StreamingAssets/Modding/Blueprints.zip` beside the configured managed assembly directory. It constructs native Blueprint and Need data using the installed Injury limits and critical and work refusal specs. It uses the copy of NeedSpec created by the native Blueprint constructor so `HasSpec<CriticalNeedSpec>()` runs against the actual blueprint. This leaves native random injury selection untested. The delivery tests supply the registry, component cache and alive flags explicitly. No Unity scene or full actor lifecycle runs.

## What executes

- Native `NeedManager.ApplyEffect(in InstantEffect)`, `Need.Apply`, and native clamping. Negative effects add to existing injury. Points stay within the installed [-1,0] limits. Positive effects use native treatment polarity. The direct flame adapter applies −0.25 once the dose reaches six. Other fractional test inputs probe clamping and callback behavior.
- Actual `NeedManager.Save` and `Load`, using native EntitySaver/EntityLoader, SerializedEntity, ObjectSaver and SerializedNeedValueSerializer. Restoring saved points then adding injury preserves preexisting injury. This tests component serialization in memory, not the whole game save pipeline.
- Missing Injury silently does nothing. Disabled Injury remains registered but changes no points. The adapter skips missing Injury and leaves disabled needs to native handling. The paired replay checks actual points after delivery.
- A saturated need emits no second critical-state transition. Therefore event count alone cannot establish whether an effect call completed.
- A throwing critical-state subscriber leaves the newly mutated points and suppresses later listeners. Repeating the effect adds more injury without replaying the missing state transition. Loading also sets points before emitting callbacks, and emits critical-state callbacks even if already critical; load can fail after restoring points.
- Actual `WorkRefuser.OnNeedChangedCriticalState` → `UpdateRefuseWork` → `Worker.Unemploy` → `Workplace.UnassignWorker`. Even a fractional negative Injury value triggers work refusal with the current blueprint. The worker's workplace reference is cleared and the workplace assignment list emptied before employer/worker notifications. Successful order is workplace-unassigned, worker-unemployed, refusal-changed, injury-active. Healing clears refusal but does not re-employ the old job.
- A throwing workplace-unassigned subscriber leaves injury, refusal and unemployment mutated, while worker-unemployed and injury-active listeners are skipped. Repeating injury does not repair that event chain.

## From contact to native delivery

[NativeFlameDeliveryTests](../../tests/Wildfire.Timberborn.Tests/NativeFlameDeliveryTests.cs) starts with the resident IDs copied from the fire field. After step 3 the tests save and reload two unfinished doses through the native singleton serializer. The dry resident incurs Injury at step 4 and the resident with positive Wet Fur wellbeing at step 5. Disabled Wet Fur grants no protection even with stored points.

A callback on the first resident can injure the second before delivery. The second resident keeps that injury. A throwing callback leaves the first resident’s points changed, stops delivery and reports an incomplete operation to the dispatch guard. Retrying the effect could double the injury. In a stage trace build, failing both the log and its fallback warning still allows both effects to finish.

## Recovery without treatment

The installed Injury blueprint gives an enabled beaver +0.10 Injury points per day. The managed test starts at −0.25 and calls the native manager’s single-need update with an hour per update. The first update consumes the recent-effect flag. After 24 more hours the resident is at −0.15. After another 48 hours the need is clear, with exactly one critical transition in each direction. No treatment effect is applied in the fixture. We observed bed use in the settlement, so this passive result comes from the managed test.

The installed medical beds for both base factions specify +0.015 Injury points per hour of use. The need update suppresses its passive change when an effect has just been applied. Do not add the two rates together. Badwater contamination has a daily delta of zero. The local definitions classify Injury as StateWithAlert and badwater contamination as Alert. These examples support the distinction between self-resolving and persistent conditions. They do not establish a universal color rule for all alerts.

## Boundaries still requiring Unity/Timberborn

The employment fixture calls real managed listeners, but it does not construct a live employee, attach every game/mod subscriber, run BehaviorManager, advance navigation, or populate a colony inventory. It therefore does not prove reservation or carried-goods conservation across the full native unemployment lifecycle, nor the next tick of Warden/Ash/Carry executors.

Native `Worker.Employed` uses BaseComponent liveness for its workplace. That path reaches cached Unity GameObject state; earlier isolated native experiments established that fabricating a GameObject outside Unity triggers engine-only Object initialization. We do not work around that with a fake truthy object. The WorkRefuser/Unemploy path itself is executable using plain native references and lists, so this proof stops after those real callbacks.

Source expectations to verify rather than count as managed gameplay proof:

- A critical need can end the Warden executor before the worker reaches safety. The live interruption below confirms water retention. The [refill interruption](#injury-during-a-reserved-refill) also checks release of the station reservation. Retreat still needs a separate arrival observation.
- Ash cancels before collection on lost employment. Once it has a receipt and carried ash, it still returns/deposits without minting or losing units, even while no longer employed.
- CarryEmergency rejects new critical-need admissions. An already owned escape preserves cargo; its critical-needs Holding limitation is unresolved. If injury arrives before a new emergency claim, admission ordering can prevent rescue. Do not clear Injury or grant immunity based on job type to hide that gap.

## Controlled interruption in the game

Run `bun scripts/qa/season/iron.ts injury-standard <archived-stock-dawn>` with the same private compute and effects bundles used for the stocked grove. This mode triggers on a healthy Warden approaching the fire with water. Use `front-standard` instead to interrupt the Warden while preparing a spray. It applies one native Injury effect of −0.25 and follows that resident by ID even after reassignment. Only the observer applies Injury on the basis of a work phase. A failed observation ends the trial without retrying the effect.

The audit checks the synchronous need change, station and equipment counts with reservations, the subsequent interruption, the replacement responder’s spray receipts and saved Injury points and equipment. Review the native alert in the screenshot separately.

At each incident checkpoint after the injury, compare the observed station water and reserved stock with the save. In this single-station trial, a refill requires the replacement worker assigned to that station, an empty tank and a fixed, non-consuming claim on one Water. No other actor can hold that station’s stock. This check covers the replacement’s reservation. The injured worker already held water when the effect was applied.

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

The December 25 replay on Mac .271 also recorded which executor Timberborn was running and whether Wildfire counted the resident as wearing protective gear. At step 601 the injury ended employment immediately. The Warden executor still owned the trip when the callback returned. By step 602 the gear was off, although the equipment still held one water. The return assignment identified a Warden tank at all five subsequent fire checkpoints and at dawn.

After reload, the gear flag stayed off through treatment and recovery at 1108. Only the return walk at 1109–1111 counted as wearing the gear. At 1112 the small tank went from zero to one, equipment emptied and the gear came off. This checks the gear flag used by the flame adapter. The observer applied the Injury directly. No flame dose can be inferred from this walk.

The oldest injury save predates the return job for former Wardens. The worker gained that assignment on reload. For trials that recorded the recovery phase, the audit requires the assignment at every post-injury checkpoint and at dawn. Older logs without gear readings still establish treatment and water delivery. They cannot establish when gear protected the worker.

The three Mac builds produced identical traces of 97 positions on approach. The first native walk to treatment covered 2.103 tiles in one tick. A second .239 run recorded the path start and movement callbacks at those same endpoints. The first corner’s speed multiplier was 1.402, falling to 1 by the second callback. At the initial rate the resident could cover 2.385 tiles in 0.6 seconds. This explains how the gap could exceed the separate spray-site trial’s two-tile limit. The endpoints establish neither the exact path between them nor a safe escape from flames.

### Injury during a reserved refill

On December 26 a private observer reloaded the Mac .271 step 607 save from the approach trial. The first patient still had one Water. Their replacement was fetching with an empty pack, holding a fixed claim on one of the four Water at the station. The observer applied a single native Injury of −0.25 to the replacement before the first walk update.

Employment ended during the call. The station still had three available Water and the worker still owned the refill. At the release callback all four Water were available again. The executor had switched to Returning, but the worker’s reservation still referenced the station inside that callback. The next observation showed a clear reservation. The executor went idle one native tick later. The [Unity refill checks](../../scripts/qa/native/WardenWalkBench.Refill.cs) exercise save exclusion in that interval.

The interrupted worker never loaded water. Later stock claims appeared while the worker was off duty, including during a native indoor walk. The station had no reserved stock at those observations. A check that forbids all subsequent reservations would reject ordinary activity.

A third worker made six sprays. Inventory events showed four single-unit pickups, a delivery of five, two more pickups and a delivery of two. The station finished with five Water. The first patient retained the original unit through dawn. All 376 fire steps ran, with rendered samples missing at 808 and 958. This trial used a controlled Injury and cannot establish how much heat the replacement encountered.

### Two injured gatherers at one flag

On December 26 the [ash interruption replay](../../scripts/qa/season/README.md#interrupt-two-gatherers-at-one-flag) started from the day 217 Iron Teeth cleanup save on Mac .271. The flag had one job. At step 998 its worker carried one grade-seven contaminated ash with one output slot reserved. One controlled native Injury of −0.25 ended employment immediately. The worker kept the delivery job, load and slot.

At step 1000 a replacement approached the same deposit. Both workers now held identical reservations. The observer applied the same Injury once to the replacement. The callback left both slots booked. By step 1002 the replacement had abandoned the empty trip and released one slot. The first worker still held the other.

At 1009 the original worker had delivered exactly one unit. All eleven fire steps ran. Field ash and contamination matched the opening save at every checkpoint. A third worker had booked a new trip to the same deposit. The first worker had a Water stock claim at a Small Tank under a native needs behavior. The replacement was in a Medical Bed running its effect executor. Counting reservations at the flag alone cannot tell whether the old job ended.

A private observer also reloaded the step 1000 save immediately after the second Injury. Both patients kept their need points, jobs, slots and cargo state on opening. No further Injury was applied. The first observed cancellation was at 1001 on reload and 1002 in the uninterrupted run. The same third worker had the new booking at 1009 in both runs. The replacement was receiving treatment at the same bed, with slightly different Injury points (−0.24466 on reload and −0.24479 uninterrupted). Both deliveries conserved the ash. Exact recovery timing remains unverified.

This establishes one interrupted delivery and one cancellation with usable storage. The trial did not measure a fire dose, prove recovery of the first patient or test a blocked return while injured.

### Injury followed by demolition

On Mac .272 the [destination replay](../../scripts/qa/season/README.md#remove-the-injured-gatherers-flag) used that same loaded gatherer. At step 998, while paused, the observer applied a single −0.25 Injury and then removed the flag without opening another warehouse. Employment ended on Injury. Capacity was released only when the flag disappeared. The worker kept one contaminated ash, the return job and the original position through both callbacks.

At 1003 the worker had put the unit down as a native recovered pile at the original tile, (64, 56, 16). The same thing happened on reload from the paused demolition save. Both runs had the same pile location, worker position and walk toward the same medical bed. The worker's Injury points differed slightly (−0.249089 and −0.248958 respectively). Ownership matched despite the small timing difference.

A district worker had already booked the pile and one slot at the district center. At 1012 the patient was physically at the bed with its effect running. The district worker carried one available unit. The loose pile and its stock claim had gone, and the original output slot remained booked.

Reloading the step 1012 save preserved the patient's Injury points and bed, the hauler's position, the available unit and the fixed destination claim. Five more fire steps left the hauler on the return path in the first trial. A repeat waited for empty hands. At 1020 the center's booked output held exactly one contaminated ash. The hauler had no ash claim. The patient was still receiving treatment in the same bed, with Injury points improving from −0.246198 to −0.239974. Ground ash strength and grade stayed unchanged at the checkpoints.

The gatherer had no direct delivery destination. The district could still collect a recovered pile. The trial covers that handoff, including two reloads. A blocked pile site and the patient's eventual discharge remain separate cases.

### Injury during native district delivery

The [hauler trial](../../scripts/qa/season/README.md#interrupt-the-district-hauler) used the same step 1012 save as the ordinary delivery on Mac .272. At 1013 the worker was outside, moving under the original `CarryRootBehavior` and `WalkToAccessibleExecutor`. The source reservation was gone. The center had one reserved space for the one unit in hand.

A single −0.25 Injury triggered a critical need and ended employment immediately. The callback left the native walk, available cargo and fixed output reservation intact. At 1014 both position and elapsed walk time had advanced. At 1020 the district output held the unit, the reservation was gone and the former worker had booked a kohlrabi.

Reloading the paused Injury checkpoint preserved the worker's position, elapsed walk time, need points and claim. This time the center held the unit at 1019. Both runs left the gatherer in treatment and field ash unchanged. The reload launcher lost two process readings during startup. After restoration we recovered its log by trial ID, verified the archived package and checked the startup probes and installed assemblies against the preceding run. The launcher did not produce a normal startup receipt for this reload.

This is a native control with emergency admissions disabled. It shows why the destination claim must be tracked separately from employment. It does not establish that a critically injured carrier can escape a fire. The [prototype](../reference/carry-emergency-prototype.md) rejects new admissions during a critical need.

### Injury while holding a tower delivery

On Mac Experimental 1.1.2.9 with Wildfire .273, we restored an existing
[emergency delivery](../reference/carry-emergency-prototype.md) with new
admissions disabled. The carrier started employed at a Misting Tower.
By step 14 the same beaver worked at a Gatherer Flag, still holding four
Water and the original reservation for four spaces in the tower.

One native Injury effect (−0.25) immediately ended employment. Saves
before and after the call showed the same executor, cargo, reservation and
elapsed time in `Holding`. At step 17 the reason had changed from
`AwaitingDelivery` to `CriticalNeeds`. We reloaded that checkpoint in a
second process without applying another effect. The saved Injury points,
elapsed time and ownership matched on load.

In both runs we stopped adding heat and contaminated smoke to the road
at step 42. Native delivery resumed at 49. At 56 the tower received
exactly one deposit of four Water, the hands emptied and the reservation
cleared. All sampled positions passed the safety check through step 72.
The beaver was still critical. The two runs diverged during later
wandering, after delivery.

This tests a temporary obstruction. A permanently blocked route could
still keep the carrier from seeking treatment. Track the destination
reservation independently of both the current employer and the injury.

## Remaining controller coverage

Extend the development-only observer on a fresh disposable copy for each case. It should select one stable native EntityId and execute exactly one public NeedManager InstantEffect, with no tick-driven damage. Record pre/post points, need enabled/critical flags, current behavior/executor, worker/workplace IDs, carried good/count, raw stock/capacity reservations and source/destination inventory totals.

The approach and spray-site trials start with water already in the tank. The refill trial starts with an empty tank. Next, interrupt a Warden who is already walking back. Use the native delivery and Holding trials above as controls for injury during an active escape. Keep new admissions disabled in player runs. Inspect immediately after the synchronous call and after the next ordinary behavior tick. Require actual safe-route/arrival receipts, not canceled-walk completion. Save/reload healthy cases in each owned phase and verify points are restored once with native reservation/cargo ownership intact. Test partial failures only in a disposable run whose save is explicitly blocked after the injected failure; inject one temporary throwing subscriber, capture the changed points/job state, and do not retry the dose or overwrite the baseline save.

An empty-handed idle/wander evacuation is separate movement coverage. General injury integration alone does not demonstrate avoidance. Native injury visuals, medical-bed behavior, player control, death and deletion must be observed in the game before release claims.

## Original managed validation

On the installed native build, the full Release native suite passed 715 tests with zero failures/skips, including eight new Injury fixtures. Log: `/tmp/wildfire-responder-feasibility/injury-full-tests.log`. No Unity or game process was launched for this proof.
