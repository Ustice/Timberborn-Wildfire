# Native component checks

[BrigadeSettingsBench](BrigadeSettingsBench.cs) uses Timberborn’s duplication initializer for new buildings and its duplicator for existing ones. It checks brigade permission, Fire Bell tank backup, the Misting Tower reserve and the Warden Station water target. The Warden check failed on Mac 0.1.0.138 when a new station kept the default target of one instead of five. The test also pastes the maximum and then the default into an existing station. It runs on isolated components without an inventory or haulers.

Run `bun scripts/qa/native/check.ts` on the development Mac with Timberborn and Unity closed. The check needs a licensed Unity editor and the installed Timberborn 1.1.2.9 managed assemblies. Optional paths are `WILDFIRE_UNITY_EXECUTABLE` and `TIMBERBORN_MANAGED`. Each run writes a new directory under `artifacts/grove/native-*`. After all three phases and the independent audit pass, it keeps the logs, evidence and assembly hashes in `SHA256.txt` and removes its temporary `build` directory. Failed runs keep that directory for diagnosis. It never launches the game, deploys a mod or opens a settlement.

By default the bench builds the project from source. To exercise a trusted extracted player build instead, set `WILDFIRE_QA_PACKAGE` to the folder containing `manifest.json`. The bench validates the folder, compiles against both supplied DLLs and checks the build copies byte for byte before opening Unity. Each editor process checks where both assemblies actually loaded. Unset the variable to return to source builds.

For a numbered playtest, use the bench at the matching commit. Set `WILDFIRE_PLAYTEST_BUILD` to the fourth component of the manifest version alongside `WILDFIRE_QA_PACKAGE`. The package check verifies that version before launching Unity.

## Building damage

With a Mac package, the first editor process uses Metal. It imports the packaged Fire Bell and Warden station, loads the char shader from the effects bundle and exercises the real structure closure service. The fixture supplies the registry, status toggles and one 1024-square stand-in atlas. The original game textures and environment shader stay in the game.

Compare the `before`, `damaged` and `restored` PNGs in the bench directory. The camera, lighting and model stay fixed. Wood should darken while the bell, tank, metal trim and level gauge keep their original finishes. The check also covers an inactive cutaway copy, an unfinished copy, a hot undamaged building, a cancelled request, removal and interference from other property blocks. It cannot establish a native building’s appearance at night or how its own shader handles per-slot overrides.

[ClosureBench](ClosureBench.cs) replaces a building’s warning component while Timberborn clears its heat alert. The existing fire block must stay in place and neither component should receive a repair warning. The [registration checks](../../../tests/Wildfire.Timberborn.Tests/NativeStatusRegistrationTests.cs) exercise the native notifications that occur even before the first icon appears.

## Selected stock

[ConstructionBench](ConstructionBench.cs) checks that the entity, harvest stack, construction site and inventory share the host’s Unity lifetime. An inventory on the same GameObject with a different component cache must fail the worker ownership check.

[InventoryRoleBench](InventoryRoleBench.cs) binds each supported owner to a real Unity host with a supplied Timberborn component cache. It compares retained roles with full discovery for missing, replaced, renamed and restored inventories. Adding an unclaimed inventory must invalidate a previously good reading. A broken owner must still fail when the inventory is missing from both the component list and the owner property. No stock or recipes are initialized.

The storage fixture starts with a paid construction inventory and two empty goods inventories. It delivers sunflower oil, reserves it, fills a second inventory and removes both units. It also checks that selecting another object releases the subscription. No fire step is needed.

The tank check binds native stockpile inventories to three oil or biofuel tanks and a water control. It uses a Unity instance name for the saved material and the ordinary template for the panel. A reserved unit still warns but cannot be consumed. After release of the reservation, a complete fuel debit emits one flare at the paying cell and clears the warning. The fixture supplies fire deltas and checks receipts separately from compute and rendering.

## Gatherer Flags after a fire

The Unity flag check puts a bush in Timberborn's gathering range. A living bush or one with berries gets a turn between automatic ash pickups. An empty dead bush makes the native plant search report no work, so the worker checks for more ash first. Reserving the berries for another worker also skips the plant turn until the claim is released. The [settlement trial](../season/README.md#find-and-collect-ash-at-the-gatherer-flag) checks actual trips and the idle warning with an empty plant list.

The [ash walk check](AshWalkBench.cs) reloads the executor on the way to contaminated ash and again while carrying it. It also removes the deposit on load or supplies a zero receipt before the first worker tick. In both cases the same worker must release the reservation and start a fresh trip. Expect one path to the next deposit, one path back and one unit in the flag. Mac .221 started the new outbound path twice in both interruptions. The fixture uses a native walker and a single storage slot. It keeps the worker, employer and inventory in place and supplies the field and simulator receipts.

## Workshop sparks

The first session checks a finished workshop using native recipe, inventory, worker and pause components. The recipe has no inputs or products, and the worker ignores working hours to isolate fuel and staffing. A separate registry check visits eight workshops and 2,011 plants, then harvests trees and deletes a workshop. These checks cover eligibility and inspection order. They do not simulate production or ignite a live building.

## Burn review

The first session registers both native station ranges. Four proposed sparks straddle the two ranges, including one on their shared boundary and one exactly one level above it. The check pauses a bell, removes and restores a station entrance, retires the station and targets the bell itself. The burn and grove observers separately compare the in-game dialog with entrance distances when those scenarios run.

## Fire response checks

The first editor session installs a diagonal path using the game’s Walker. A tiny corner crossing must stop the mover before it advances. After the cell clears, the identical path must allow movement. A second walker advances along a path before the starting tile catches fire. The remaining walk must stay usable until fire appears ahead of the worker. A separate check uses supplied leg distances to rank clean intakes, reject a blocked delivery and measure a shared shoreline once. The workplace check supplies an open, paused and reopened state while the component remains enabled. These isolate the actual movement callback, ranking and pause checks. They do not establish native pathfinding or dispatch for a complete settlement.

The [volunteer check](VolunteerBench.cs) gives two workers the same employer and district. When the first worker already has a bucket of water, the invitation check skips that worker. A work refusal then makes the second worker unavailable. The stored unit must remain intact, and the first worker becomes eligible again when the fixture empties the bucket. The same bench then stages a fetch and a delivery at one workplace. The panel query must count both and prefer the delivery. Reassigning the carrier before the old roster updates must count that trip at neither workplace. If that worker takes a new trip, opting out at the previous workplace must leave the new trip alone. On revocation, the last returning worker stays visible until the executor stops. The [bell panel](ApproachLocatorBench.cs) must keep the return visible while the keeper is missing, traveling, off duty or disconnected and while the bell is closed for heat or damage. Both the trip and the volunteer button must clear when the runner leaves. Inspecting the roster must leave both buckets unchanged.

The same bench stages three empty walks home at one bell and a fourth worker with a full bucket. It calls the workers’ post-initialization hooks before any movement. The fourth worker must wait until Timberborn releases a runner. Another bell cannot claim one of those three workers. The panel checks use the same hooks to add and release their runner.

[The tank trip](BucketWalkBench.Tank.cs) checks that revoking tank permission withdraws the live offer. A second set of jobs simulates an opted-in trial with a destination beyond walking range. After the bell regains permission the volunteer can decline that walk and take the tank trip in the same decision. The trial stays open until disarmed.

The same trial checks the same workplace query and the selected beaver's status before and after loading both the empty trip and the paid delivery. A cancelled empty trip shows a return until the worker stops. A recalled carrier waiting with a full bucket shows that water on the beaver and clears the workplace count. These editor checks read the game components. Use the [workplace review](../bell/README.md#follow-a-worker-from-the-workplace) for the rendered panel and its button.

The [point trial](BucketWalkBench.Point.cs) sends a second volunteer to a marked destination and back with no water. On the next trip, ending the shift partway there must turn the worker back immediately. The trial must leave another worker’s full bucket and return assignment alone.

The [interrupted throw check](BucketWalkBench.Assignment.cs) walks a loaded volunteer to the fire. With the bell still authorizing the trip, the worker ends a shift, refuses work, changes employer or changes district between preparation and application. Each case must reject both the prepared throw and a fresh one, then leave the full bucket and original destination available for recovery.

The [shore survey](BucketWalkBench.Recruitment.cs) checks how much water is available to the next workplace after one volunteer accepts. For tank backup, the coverage planner must see exactly one expected withdrawal while an offer is open, on the walk and immediately after loading the walk. With a capacity of 30, a second worker can use the tank at 17 unreserved units and must wait at 16. After pickup, 16 is enough again, including on reload.

The [gear check](GearBench.cs) uses Timberborn’s behavior manager to exercise every active Warden phase. After an interruption the old phase must stop granting protection. An active tank return restores it, but a regular bucket, idle tank or dead worker cannot. There is no renderer or camera in the check.

The [spray check](SprayBench.cs) puts a loaded Warden at a verified stop. Interrupting the executor leaves the old phase intact. The coordinator must receive no spray from that stale intent, and a callback with a lost owner must fail before consuming any water. After the first target runs out of fuel, the working Warden can aim again from the same stop without resetting the deadline. A second worker fires foam and then water at the relative offsets of two oaks in the day 216 grove. The Walker must start no path between shots. The Warden must still prepare the second spray and spend the one remaining water. The fixture supplies the field and invokes the receipt directly. It checks native inventory and actor transitions, separate from GPU input admission.

## Rebuilding empty storage

The first editor process applies 32 combinations of selected good (water, logs, gears or unset), hauler priority and storage mode (Accept, Empty, Obtain or Supply). A second process loads the native save into fresh components and reads each setting back. Python checks the saved fields independently so that compensating errors in the two directions cannot pass. The test supplies a synthetic inventory and an emptying status toggle. It does not simulate building deletion, path access or construction.

## Standing timber after a fire

A real worker should still need to cut a burned tree. Calling DecreaseYield for fire damage triggers Cuttable's harvest callback immediately. The [alternative trial](../salvage/README.md) used that behavior to drop a log and attracted workers into a burning stand. Here a mature two-log pine loses one log silently on exhaustion. Previously reserved work keeps its original offer for this experiment. An immature pine supplies nothing.

### Three editor processes

1. Build synthetic entities backed by Unity game objects and the installed components. Exercise native mortality, the optional standing salvage adapter, Cuttable.Awake and YielderRemover.ReserveForRemoval. Serialize each named reservation and tree.
2. In a fresh editor load both entities, restore yield before native reservation reconciliation and call CompleteReservation. Require one cut, the right cargo, zero loose inventory, an overridable stump and a released reservation. Save again.
3. In a third editor reload the stump and carrier. Require zero cuts on load and the same cargo. An independent Python check compares all six world entries by identity, including the named cuttable reference.

| Mature pine | Saved standing logs | Logs in hands after pickup and reload |
| --- | ---: | ---: |
| Unburned | 2 | 2 |
| Burned before reservation | 1 | 1 |
| Burned after reservation | 2 | 2 |

The check supplies a small component cache, inventory, growth timer and goods catalog. It invokes the installed game methods on the Unity runtime. The editor's JSON library needs the game's string writer. The [managed tests](../../../tests/Wildfire.Timberborn.Tests/NativePlantWorldTests.cs) exercise the native stream reader and writer with the game's JSON library.

This isolates stock conservation. A [separate settlement test](../forest/README.md#standing-timber) checks loading, a worker’s route and delivery at the flag. The after-reservation rule also leaves a potential balance exploit if a job is abandoned. The rule is experimental. The ordinary forest launch and public damage action do not enable it. The field project can compile it for an isolated pond study with `-p:StandingSalvage=true`.

## Fire Bell tank backup

The [bell panel check](ApproachLocatorBench.cs) closes a stocked tank with heat, closes the bell as well and changes the tank warning to damage as it cools. It checks the camera target and confirms that another open tank, reservations, unrelated blockers and revoked backup change the hint. Opening another tank between render and click cancels the camera move.

[TankPickupBench](TankPickupBench.cs) gives two workers one spare unit above half capacity. It checks priority for existing reservations, replenishment and no foam. [BucketWalkBench](BucketWalkBench.Tank.cs) uses a full public district tank, a keeper and a volunteer. The first process checks legacy defaults, revocation and an authorized departure without any reservation. With the tank full and withdrawals off, only a usable clean shore should produce an offer. A cancelled pickup keeps one paid unit in the bucket when the tank has no room. In a second layout the test opens return space and gives a volunteer both a tank with 16 units and a more distant pond. On clean water at 0.5 m, the worker waits for the native water task and spends 0.2 m from the pond. At 0.125 m or with contamination the pond stays untouched and the tank drops to 15. Each trip ends with one throw. The second reloads the empty trip, tests a competing reservation and revoked permission on separate copies, then walks a third copy to the tank and throws one paid bucket. The third reloads after pickup and checks both recall with recovery and delivery after opting out. The bench supplies navigation and an employer. Use the [settlement trial](../../../docs/TEST_PLAN.md#fire-bell-drinking-water) for native arbitration and competition with a real shore.

[The five-workplace replay](BucketWalkBench.Recruitment.cs) keeps four employees on native walking jobs. Check that a fifth workplace can answer the bell with three calls available, a single bucket left in the river or a single tank trip. Repeating a survey at the same field revision must keep the same workplaces armed. Advance the field and expect only one call to change hands. At the tank, a busy coworker starts a tile away. Verify the second employee gets a new survey before leaving. Each run checks one pickup and a successful throw while the other workers keep their jobs.

[The two-worker replay](BucketWalkBench.cs) leaves the first worker on a native walking job. Check the range warning with the worker beyond 16 tiles, then admit a coworker while the first worker stays busy. On shore, the coworker joins after the offer and starts a tile away. For a dry bank, a change of starting point must reject a shared tank trip until the volunteer returns to the surveyed point. In both runs one worker leaves with an empty bucket. The original job must still be running.

[The catwalk check](BucketWalkBench.Catwalk.cs) supplies connected floors three levels above a pond and a fire, with no ground route. A lid prevents pickup. With the lid removed, a Folktails volunteer takes one bucket from 0.5 m of water. The worker pours from the pickup point in both the uninterrupted and reloaded run, leaving 0.3 m. A new obstruction above the fire sends the full bucket back to a second bell. The target has the three-cell footprint of a pine with only the trunk burning. In 0.1.0.96 the empty-column version passed but the crown blocked dispatch when the test supplied all three cells. Both crews must accept the tree itself and reject a separate roof above it. The native graph receives the path tiles directly. Check a built platform and the spray visuals separately in a settlement.

[The second bell check](BucketWalkBench.Storage.cs) uses no tank. A volunteer draws one bucket from shore with the home bell full and two units at another bell. The harness reloads after pickup, recalls the volunteer and reloads again on the way back. One copy returns the water to the second bell. Another removes that bell from service. The worker tries to return the water while the home bell is still full. Opening a slot in the same tick must leave the worker available for other jobs, with the bucket still assigned. Four native ticks later the recovery behavior must offer the walk home and release the worker to normal job selection afterward. Both check selected duty, native inventory and the absence of early reservations. The receiving bell must show one pin and find the carrier without recruiting them. After delivery, selection must clear even before the next pin refresh. The bench also checks burn reviews with a tank or second bell selected for ignition.

[The shore check](BucketWalkBench.Shore.cs) reloads the volunteer at the bank and tests both worker and water update orders. A dry pond can still supply the last bucket if the intake has enough credit. With no credit or a lost return tank the volunteer must walk home empty. Recall the worker before saving or just after loading. A second save before the worker moves must keep the crew slot and drop the pickup. Check the combined water in the pond and intake. Demolishing the tank after pickup must still allow one throw. The [live district reload](../season/README.md#reload-while-all-four-tanks-refuse-water) checks the rest of the world and the walk back.

The same bench moves a volunteer away after arrival but before the next water update. Leaving the bank must leave the water in the pond. Leaving the fire before a throw must leave a full bucket assigned for return.

## How much water makes a bucket?

[ShoreInputBench](ShoreInputBench.cs) compares the ordered intakes that can reach a bank against a full terrain scan. It checks all four edges of the 16-tile range, fractional starting positions and map edges. Two intakes share one bank at the limit. Pending withdrawals and contamination exclude only the affected input. Flooding excludes both until the bank dries. It includes dry credit, competing buckets, a cleared slot and a stacked reservoir over a removed ledge. The reported times cover input discovery only. [WaterBench](WaterBench.cs) also verifies that the credit service finds the same source at its exact height after creation and reload. A refused intake must stay registered until deletion to prevent a second claim on its column. On the same half-meter pond, the Fire Bell survey should accept the working intake, reject it after refusal, keep rejecting the occupied tile after deletion and find the original bank again once the tile clears. The final survey runs Timberborn’s block validator against a one-tile intake blueprint. Throughout the survey the pond must retain its water and no new intake may appear.

The first editor runs two synthetic clean intakes through the real WardenEquipment pickup, WaterChangeService, UpdateWaterChangesTask and metered credit scheduler. A shallow column gives up its entire 0.125 m and still cannot fund a bucket. On the second column, the intake asks for the shortfall plus one relative float step to account for native depth subtraction. Starting from 1 m, one settled demand supplies about 0.2000001 m. The carrier still has no goods at this point.

The harness saves the actual column depth separately because these component saves omit the water map. The next editor restores this depth and both entities. A contaminated map snapshot blocks pickup. A clean snapshot permits exactly one fill. The last editor reloads one Water, checks conservation and confirms the small remainder cannot supply a second bucket. The Python audit also checks each saved depth, inventory and credit at native float precision.

A branch of the same test registers another intake at the coordinate during the next credit. Both native inputs receive the same receipt. Wildfire refuses the ambiguous credit even after the other intake leaves and after a cold reload. This protects the Wildfire pickup path only. It does not repair duplicate credit in other game systems.

The fixture supplies the component cache, goods, one scheduler slot, load list and column snapshots. Only the intake and carrier are serialized here. The equivalent column depth is supplied on restart. The [managed removal tests](../../../tests/Wildfire.Timberborn.Tests/NativeWaterRemovalTaskTests.cs) cover pressure, vertical selection and mixed grades separately. There is no settlement, walking, parallel fluid tick or suppression in this test. The normal mod does not place this intake.

## Rejecting an unsafe route

WalkBench supplies a four-unit route and calls the real Walker.GoTo. The native StartedNewPath callback runs after the follower has its path but before the walker publishes its destination. Wildfire pauses the late mover there, then stops the walker after GoTo returns. The check covers the real model transform reset, a subsequent stationary late tick and an unrelated pause that Wildfire must leave alone. The managed fault test separately starts a follower with a live path before inducing animation failure. Neither test decides which routes are safe or finds a path through a settlement.

## Who gets the next job?

[WorkBench](WorkBench.cs) runs Timberborn’s worker selection loop with the real Fire Bell job and controlled recruitment and routine work. Change the gathering priority during an alarm. A refusal must reach the chosen job or its fallback in the same decision, ahead of the native idle walk. Acceptance must transfer control to the volunteer and leave the next worker’s routine order intact. Cancel another alarm and check the full list, including a job after the idle walk. Separate checks remove and insert jobs while the bell is first. These checks stop at job selection.

Managed tests cover the actual ash and fertilizer jobs. The [morning brigade replay](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#workplace-priority-during-a-morning-alarm) checks the order in a running settlement.

## Interrupting a loaded delivery

CarryBench starts with an existing Water good in native hands and reserves one space in a depot. The initial and demolition fixtures enable admissions on their private emergency sessions to bind the native walker in Awake. Every reload leaves admissions disabled so a saved owner must restore its own guard. The bench supplies the initial delivery owner and pauses that walk through Wildfire's checked executor swap. The installed BehaviorManager ticks the emergency with synthetic clock values, then saves its own behavior, executor and elapsed time. Native GoodCarrier and GoodReserver save the cargo and named depot reservation separately.

A second Unity process reloads the pair and runs the native post-load capacity check. It supplies completed travel and invokes `CarryRootBehavior.CompleteDelivery`. A third process checks for empty hands, zero outstanding reservations and exactly one Water at the depot.

- Disable the depot and verify the original claim survives. Destroy its host and verify the worker can reserve one space elsewhere.
- Omit the depot on reload and supply the native no-room outcome with `EmptyHands`. The worker recovers its observed load, reserves an eligible replacement and delivers after another reload.
- Declined and stale candidates leave hands and both inventory counters unchanged. An injected eligibility failure after mutation blocks saves.

The [settlement replay](../../../docs/reference/carry-emergency-prototype.md#reload-after-demolition) exercises the actual district picker, post-load cleanup, hazard map and walk.

## Can a bucket change hands?

RelayBench reloads the one paid Water from the clean intake, passes it to a second private inventory and saves. A fresh editor checks that worker and passes it to a third. The sender reserves space on the target before each handoff. Missing and repeated reservations fail. The same unit in WardenEquipment leaves the adult's base walking speed at 2.7. Moving it to GoodCarrier changes the result to 1.35. The bench checks the supplied speeds against the installed adult blueprint and uses neutral bonuses. A private bucket bypasses the ordinary hand penalty.

BrigadeBench starts a separate 30-Water tank and three empty workers. After 15 rounds it saves 15 in supply, three in buckets and 12 delivered. From that checkpoint one crew finishes, another keeps ten back and a third returns all three buckets to the tank. A third editor reloads all three outcomes. The Python audit checks identities, stock and the full transfer history. Each round processes the receiver first, freeing capacity before the next worker can pass. These are supplied meetings with no elapsed walking time. They isolate accounting from the cost of reaching each other.

## Paying for pond arrivals

PondBench compares the freshly walked paths with crew.csv. A separate tank starts with 30 Water. Another worker claims eight. With 20 protected, the first two deliveries succeed and a third is refused. This exercises the payment code shared with the field probe, the real WaterService and a single-column native water task. Both a one-tick handoff and runners finish with 28 stock and 0.4 depth. Releasing the unrelated claim leaves all 28 free. A separate full-release check verifies the original 30-for-six conversion.

## Running versus passing

CourseBench puts three GameObjects at one supply. The installed Walker.GoTo, WalkerSpeedManager, WalkerMover and PathFollower advance their transforms every 0.6 game seconds. WalkRig supplies dry, straight paths of speed multiplier one and an animation sink. The destination test uses the native stopping radius, so a worker can stop a fraction of a tile short. Compare with the [earlier continuous sketch](../../../docs/research/grove/buckets.html), which used five units per trip and rounded only at discharge.

All trips here carry one Water. The bucket variant calls the production pickup and checked return paths. The hands control moves the same good through native GoodCarrier by direct assignment. A supplied scheduler permits one action per worker per tick, at most one tank pickup and one discharge per tick. At both exchanges the relay waits for adjacent stations and transfers in one or two ticks. The experiment covers all lengths from 5 through 59 with three equal integer legs plus two handoff tiles. The independent audit reconstructs the stock and timing from actual positions and individual actions. No settlement path planner, animation playback, water discharge to terrain or incident is running.

Two consecutive runs matched all 114 movement histories and all 3,420 delivery times. At 23 tiles the equipment crew tied on the first delivery at tick 16. Runners emptied the last bucket at tick 288 versus 306 for the one-tick relay. Ordinary hands moved more slowly but runners still finished first, 428 versus 466. The relay delivered a steadier stream with smaller gaps. Any gameplay advantage from that cadence still needs a use for the water.

## An upper fire beside a narrow path

The corner trial supplies a single connected path and an isolated ledge to
Timberborn’s terrain graph. Both factions must reject the ledge and choose the
one connected tile diagonally below the crown. A loaded volunteer then follows
the native path and spends one water at the destination. The second editor
process repeats the delivery from a save taken in motion. The fixture supplies
the floors, field and initial cargo. It does not model road flow fields or
district traffic.

## Reaching a fire through a pond access path

[The recruitment test](BucketWalkBench.Recruitment.cs) rotates calls through five workplaces. When the shore has enough water for just one bucket, the four other workplaces must leave a full backup tank alone. The volunteer who answers draws from the pond and all 30 units in the tank stay unreserved.

The same test sends the bell to five full district tanks on a supplied graph. Tainted smoke blocks a leg of each trip to the first four tanks. The next survey must find the side road after the field advances. Repeating either survey while paused must leave its decision intact and all five tanks at 30 unreserved. The volunteer must walk to the side road, take one Water there and throw once from the final stop.

[VolunteerRouteBench](VolunteerRouteBench.cs) places tainted smoke above the direct route. Two safe walks through a bank can reach the same stop. Closing either walk must prevent the offer. Closing only the walk from the bank should locate the new hazard. A second graph gives the volunteer an open road to the preferred stop but blocks it from the only bank. Check for a throw from the other side of the same fire. Opening a second bank should restore preference for the original stop. Four nearer but unusable water tiles must leave the safe detour available. Four eligible footings use up the first preview. A paused repeat must stay there. After the field advances the fifth bank must be reachable, even if the first four dry up. Occupying that last intake before the second survey must prevent the offer. If a blocked and an open column share the same bank, the volunteer can still throw from that bank using the open column. These tests supply candidate banks and exercise navigation and selection. They do not create intake entities or withdraw water.

## Warden launch and refill

The first editor run uses the station and tank as live endpoints for the
shared post supply check. A stock callback claims the last capacity slot.
A capacity callback cancels pickup on the next attempt. After both
interruptions the worker must be able to book a fresh pair and start the
ordinary Warden walk.

The [Warden walk fixture](WardenWalkBench.cs) puts the worker east of a fire
and the station west of it. An empty tank requires a reservation and a trip
to the station before spraying from the west. A worker carrying water can
spray from the east. With the bridge removed, both banks still have a clear
shot. The worker must leave existing reservations alone, release any new
reservation if the station is unreachable and still use a retained tank.

Block the station door with dense smoke after the walker stops and before
the executor handles arrival. An empty Warden must release the reservation.
A recalled Warden must keep the water. Both must reach safe ground.

A separate gap between the worker and the nearest ledge makes a different
ledge quicker to reach. Every successful trip requires gear on the walk,
physical arrival, a single water input and an empty tank after its receipt.
The bench supplies the fire and receipt.

The crossing has one spray stop and two lanes. Check the direct walk in
clear air, a retained load around thin contaminated smoke and a refill
around dense clean smoke. With both lanes blocked no water may be claimed.
Repeat with one or both ends of the side lane shortened. Verify the bends
on the way to spray and in reverse when recalled after a refill. Disconnect
the middle and check that a failed launch leaves all water available.
The second editor resumes a save partway along the side lane, then repeats
the load with smoke on the worker’s own tile. Expect one spray on the
first branch and a full return to storage on the second. The Python audit
checks that the saved destination was the spray stop, not a bend.

The westbound trip saves during the walk to refill, after refill, with a
prepared shot and just after discharge. Each restart restores the position,
executor, inventories and reservation through the game serializers. The bench
reinstates the same employment and executor ownership. It supplies the field
and lets the game find the path again. It does not restore a complete Walker
or a settlement.

Each of the three saves before discharge also runs through two interruptions.
In one, the station closes. In the other, the worker changes employer while
both stations stay open at the same coordinates. The worker must cancel the
spray and return to the original station. Check for one unreserved water at
each open post, the original water even at the closed post, an empty pack
and gear off on arrival. The last save must return without replaying the spray. The Python audit reads all four receipts independently.

The [refill checks](WardenWalkBench.Refill.cs) reload the same reservation three times.

- Trigger a critical need while fetching. During the station callback, one Water is available again while the worker still holds the old inventory reference. Saving must be blocked until the callback finishes. The worker must release the claim once and go idle with an empty pack on the next tick.
- Repeat the interruption and reserve the same Water again between those two ticks. The old trip must leave this new claim intact.
- Before reaching the entrance, replace the fixed transfer with a variable reservation for the same Water. The Warden must withdraw empty and leave the replacement intact.

The fixture supplies the critical need and the replacement claims. The [settlement replay](../../../docs/qa/native-injury-managed-proof.md#injury-during-a-reserved-refill) checks the native employment change and another worker’s access to the same station.

Interrupt the return with a critical need just after the worker sprays,
then repeat from the last save. Restock the station and clear the need.
The same worker must keep the new reservation, refill, walk to the firing
position and spray exactly once more. On Mac .220 the old return cancelled
the new reservation on the first tick after dispatch.

The [Gatherer Flag check](AshFlagBench.cs) uses a native block map, a living plant and a flag with its two-grade ash output. It checks protected soil without loose ash, switching between automatic work and plant and ash priorities, and cleanup of tainted soil. A supplied empty receipt releases reserved capacity only for the matching grade. A one-unit receipt keeps the space reserved until the native carrier deposits it. The check supplies arrival and receipts. Use the settlement trial for actual walks and simulator collection.

The [large fire check](ApproachLocatorBench.cs) puts 32 flames three levels above the road and one farther flame two levels above it. The first survey and a repeat on the same field miss the lower flame. Both crews must find it after the field advances. The Warden walks to the station, refills and sprays once. The volunteer also needs a route past smoke via a fifth tank. The fourth survey must produce an offer without reserving stock. Pickup then costs one Water and the worker completes the throw. These are supplied fires on native terrain graphs.

The [route locator](ApproachLocatorBench.cs) compares a blocked crossing
with a graph missing a connection. It dispatches UI Toolkit submit events
and checks Timberborn’s camera target, cutaway and tile outline. The
outline must ignore clicks and disappear if the player lowers the cutaway.
Tainted smoke overhead and heat at the feet must give different destinations. Changing the hazard
between display and input must refresh the label before any camera move.
Clearing smoke, exhausting the target and disconnecting a route must
leave no misleading destination. The Fire Bell panel also receives the
refused walk on a supplied station. Its button must move Timberborn’s
camera target to the head cell. Removing the obstacle without changing
the status or switching the report to missing water hides the button.
Check actual camera framing in game.
