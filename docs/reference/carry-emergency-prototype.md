# Loaded carrying emergency prototype

This development experiment is disabled by default. `--wildfire-enable-carry-emergency` enables new admissions for the reviewed installed native build. An already-saved active executor still restores its ownership when the switch is absent. Natural ignition and the existing unsupported civilian exposure path are unchanged. This is not release-complete civilian fire safety.

## Implemented boundary

One exact job is supported: a living outdoor adult already walking a native CarryRootBehavior delivery, using its own WalkToAccessibleExecutor, with existing carried goods and a matching native destination capacity reservation, no source stock reservation, no critical need and no player control. Production/consumption cargo, pickup trips, stationary work, needs jobs, children and arbitrary mod executors are not admitted. The original GoodCarrier and GoodReserver retain all goods, cargo accounting type and reservations. There is no second ledger, reservation reconstruction, consumption or cargo deletion.

The compatibility adapter checks approved native binary hashes, exact method/field signatures and unique same-entity executor names. Native IExecutor names use Type.Name, so the persistent class is named WildfireCarryEmergencyExecutor. The executor stays registered on each adult so BehaviorManager can resolve saved owners by name.

Only opted-in adults bind `CarryEmergencyWalk` during Awake. With admissions off, loading an existing emergency verifies the executor identity and attaches the same path guard before post-load. That guard pauses a refreshed route until the first owned tick can replan. Ordinary adults skip the movement bindings and the Walker.StartedNewPath subscription. Entity deletion removes the subscription.

A standard TickableComponent runs before the native late BehaviorManager. Admission reads the actual remaining PathFollower path using reviewed `_pathCorners` and `_nextCornerIndex`, prepending the current transform; recomputing a safe alternative is not evidence that the current installed route is safe.

A native NavMeshObserver can refresh a path after our ordinary interceptor. StartedNewPath may also claim an **existing exact** native delivery, but never a new native Carry.Decide launch: ProcessBehaviors has no running executor while deciding that launch. The reviewed WalkToAccessibleExecutor.Tick does not call FindPath or raise this event. Callback admission rechecks the full native owner/cargo/lifetime predicate before swapping to the registered emergency executor, then disables the late mover without clearing the path. FindPath continues only its path/destination bookkeeping. The next ordinary tick stops/replans coherently. This callback does not admit arbitrary executors or recursively admit our own escape/delivery launch.

Owned movement uses [the shared native stop boundary](native-owned-walker-stop.md). New or refreshed escape/delivery paths are checked from the real transform against installed path corners. Rejection pauses the late mover while retaining the path until FindPath returns. Actual position and safe refuge are checked separately from native Stopped. The prototype reuses FireSafetyField's cached observations and safety policy; it adds no third GPU readback and does not claim civilian balance is established by the warden thresholds.

At a safe outdoor refuge, an emergency keeps its existing reservation. If the reservation is gone, the carrier can search at most once per 0.1 game hour. It shares the [district storage search](../../src/Wildfire.Timberborn/Resources/DistrictDeliverySites.cs) with ash gatherers. The carrier checks Timberborn's preferred store first, then other stores in distance order until one has a safe approach. If every route is unsafe, the carrier keeps the goods in hand. Under the shared inventory guard, GoodReserver reserves exactly the carried amount. A changed owner or quantity during the reservation invalidates saves. No good is created or moved by the reservation. Native hands and the replacement capacity are saved independently.

When delivery is blocked, safe footing can still leave the carrier breathing smoke from an adjacent tile. An outdoor carrier can look for a [nearby waiting place](../../src/Wildfire.Timberborn/FireSafety/FireSafetyField.WaitingSpot.cs) once per fire observation. The same search serves workers waiting outside a response post. The carrier uses the existing escape walk and keeps the cargo and reservation. On arrival, delivery gets the first chance to resume.

Delivery can resume only after the current native capacity reservation matches and a fresh native WalkToAccessibleExecutor.Launch installs an accepted route, or reports Success with physical arrival at a real target access. Only then is manager ownership returned to native carrying. Native Carry.Decide is never invoked directly, and the old walk is never ticked against an escape destination. A rejected path is not accepted merely because native Launch reports Success.

## Lifecycle and limits

The [emergency state](../../src/Wildfire.Timberborn/Beavers/Emergency/CarryEmergencyState.cs)
derives its phase from the reason. Version 1 saves still contain both numbers
and elapsed hours. Loading rejects an unknown reason, a phase mismatch or an
inactive executor. BehaviorManager saves the CarryRootBehavior reference and
executor name. GoodCarrier and GoodReserver save the cargo and reservation.
After entity loading, the first owned tick verifies ownership, stops and
replans from the current world. A saved destination cannot authorize movement.

The process switch affects new admissions only. Current jobs continue recovery using available observations even when ordinary Wildfire dispatch is disabled. Death releases to native root priority, leaving death goods/reservation semantics native. Explicit player control wins over this development emergency; it gets a coherently stopped walker, with native goods untouched. Save guards reject in-flight or indeterminate transitions even if the affected entity was deleted. Unexpected post-launch failure always pauses late movement irrespective of logical phase; it clears native destination/path only while exact emergency behavior/executor ownership remains. If ownership already changed, retaining the foreign path avoids turning cancellation into apparent native arrival. A nested path exception unwinding through the enclosing transition gets one cleanup attempt, including when cleanup fails. The guard records the original cause and any stop failure, blocks saves and prevents automatic retry. Because the poison guard is session-wide, every other active emergency also pauses its late mover at the next ordinary interceptor tick; it retains native ownership and reservations without retrying the failed transition.

Prolonged Holding can block eating and drinking. A disabled destination with an outstanding reservation, an unsafe route, or a district with no reachable storage can still strand the beaver. This remains a **release blocker**. A loose-good fallback would need its own stock accounting and save proof. Never clear hands to resolve a failed delivery.

## Loose-goods recovery boundary

A read-only installed-code audit found that `RecoveredGoodStackSpawner.AddAwaitingGoods` only queues amounts for a later update; the spawner has no native save contract. Enqueueing therefore cannot authorize clearing hands or releasing the original reservation. `RecoveredGoodStackFactory.Create` synchronously creates a finished native stack, but its initialization always calls `Inventory.GiveProduced`. Native carrying uses `GiveExisting` for the Available/Unavailable cargo admitted by this emergency prototype; only Uncountable cargo takes the produced path. The stack helper cannot be adopted without preserving that classification.

The next proof must retain the exact created stack identity, establish valid safe-ground placement and correct native stock accounting, and pair the transfer with reservation/hand/ownership changes under the existing resource guard. Native `EmptyHands` changes its value before notifying subscribers, so a later callback failure remains an indeterminate handoff, not rollback. No stack creation, queued-save loss, downstream statistics or complete cargo recovery was executed by this audit. Exact native IL, binary hashes and the read-only report are in `/tmp/wildfire-loose-goods-authority/`.

## Evidence and validation

Native `GoTo` resets the stop flag and installs the destination synchronously.
Neither elapsed time nor path length proves arrival. An interrupted transfer
must pause late movement even when the manager has changed owners.

Focused tests cover invalid/successful route receipts, lost reservation/refuge rejection, corrupt save state, in-flight save, partial transition failure after a logical release, failed cleanup preserving the original cause, and rejection of an unknown native binary. The native field test uses isolated uninitialized managed fixtures to prove actual approved field swaps, foreign owner/behavior rejection, no callback admission at a new behavior decision, duplicate executor name rejection and correct remaining-path suffix. An additional installed-native fixture proves failure after handing ownership back pauses the mover while preserving foreign destination/path and native Stopped=false; an owned failure still invokes coherent native stop. The nested-callback regression proves one cleanup attempt even when animation cleanup throws, without preventing another actor from pausing after the shared fault. It does not construct a game entity or execute navigation.

## Misting Tower return trip on Mac Experimental 1.1.2.9

On December 21 we replayed a day 80 settlement with an operator carrying
four water and holding four spaces at the tower. A private observer
introduced contaminated smoke on the crossing after pickup. We sampled
position, stock and reservations at each fire step. The starting save
and wind matched. The prototype runs used private builds to enable
admissions, leaving the shipped setting off.

| Operator behavior | First step with four water in the tank | Unsafe samples before delivery |
| --- | ---: | ---: |
| Mac .161, ordinary carrier | 9 | 1 |
| Prototype with immediate escape | 29 | 0 |
| Private variant waiting on safe ground | 14 | 0 |

The operator in the immediate escape trial repeatedly walked away from
a safe tile as the route opened and closed. In the waiting variant the
operator kept the load and waited in place when the obstruction was ahead.
All three trials kept the reservation until delivery. The first two took
an extra checkpoint at step 4 and the waiting variant at step 2, so these
times describe individual trips.

We loaded the waiting checkpoint on unmodified .161 without adding
more smoke. The saved executor resumed in Holding with the four water
and matching capacity. The operator delivered on step 10 after reload.
The ending save showed four water, empty hands and no outstanding
reservation for the tower.

The [paired street check](../../scripts/qa/season/README.md#folktails-misting-tower)
runs with the ordinary player package. The following trials start from
a saved emergency. Ordinary play still cannot initiate one.

### Loss of a delivery reservation

Start from the waiting checkpoint with four water. Heat the approach to
the nearest tank and leave another open. Remove the tower reservation
at step 1, then repeat by deleting the tower. Timberborn retains the
inventory reference after demolition. A worker can replace that claim
only after the host disappears and the fixed transfer matches the load.
A disabled store still owns its claim.

In both cases the carrier booked the second tank by step 4, delivered
four water once at step 9 and emptied its hands. With both routes blocked
and the claim cleared, the step 32 save still held all four water.

### Reload after demolition

Save at step 3 before replacement. When the game can reserve a tank on
load, the carrier respects that reservation and waits for a safe route.
In the replay the native loader booked the nearer tank and the worker
delivered once at step 21.

Repeat with all tanks full. Timberborn's `GoodCarrierCapacityReserver`
empties hands on load if no store can take the goods. The [load observer](../../src/Wildfire.Timberborn/Beavers/Emergency/CarryEmergencyLoad.cs)
can restore a single observed delivery to the same living owner before
play resumes. An emergency phase alone cannot supply cargo. Check the
paused save for the original four water of type `Unavailable` and no
reservation. Free four spaces at step 4. The worker booked them by step 6,
delivered at step 11 and started gathering ash. Check the worker as well
as the tank. Another worker filled the tank in the failing control.

### Thirst while waiting for the road to reopen

We kept the original reservation and set the operator's starting
thirst points to 0.008. We heated the crossing and added contaminated
smoke for 42 steps. Each run used the same save and 58 wind readings.

| Outcome | Saved emergency on .161 | Private return to storage |
| --- | --- | --- |
| Thirst became critical | Step 14 | Step 14 |
| Left the waiting spot | Step 49 | Step 15 |
| Delivered four water | Step 58 at the tower | Step 18 at a water tank |
| Thirst recovered | Still critical at step 58 | Step 18 |

The private build tried returning the water to district storage only
when a critical need coincided with a blocked tower delivery. Six spaces
in the tank were already reserved. The operator reserved the last four.
In a repeat with stock events enabled we saw a single deposit of four
followed by three one-unit withdrawals for drinking. Sampling only the net change would hide most
of the delivery.

**The return to storage did not keep the worker safe.** After drinking,
the beaver walked toward a Gatherer Flag empty-handed. In both private
runs the beaver occupied unsafe tiles at steps 22 and 23. The repeat identified
`WaitInsideIdlyWorkplaceBehavior` and `WalkInsideExecutor`. Check the
next workplace trip separately from the delivery. A test ending with
empty hands would have missed the crossing.

In a separate [Injury and reload trial](../qa/native-injury-managed-proof.md#injury-while-holding-a-tower-delivery),
the tower reservation survived a change of employer and then unemployment
during `Holding`. The original tower received the water once the road
cleared. That trial never required a substitute destination.

### Save during escape

On Mac .276 we heated the path under an already waiting operator. We saved
between fire updates while the operator was moving away from the hazard.
Check the saved phase and reason are both `Escaping`. Sampling only on fire
updates can miss the start of the walk.

In a new process, before resuming, the position, destination, executor,
elapsed time, four water and four reserved spaces matched. The restart
received no further heat pulses. Both branches returned to native delivery
on safe ground and credited the tower exactly once. This covered heat and
smoke in air cells. Direct flame contact remains untested.

Keep new admissions disabled. Check persistent blockage, hunger,
loss of the last refuge, death and player control before general use.

## Steam 1.1.2.9 component evidence

The [three-process Unity check](../../scripts/qa/native/README.md) verifies native behavior serialization, executor identity, outstanding delivery capacity, hands and one eventual depot credit across reloads. The separate walk test exercises route rejection inside the native callback and the late mover after a clean stop. Both use supplied components. A second branch omits the depot on load and confirms that hands retain the cargo. An eligible substitute supplied by the test gets one reservation, survives another reload and receives exactly one Water. No eligible candidate and stale eligibility both leave the stock alone. A fault injected after reservation blocks saving. The settlement tests above cover district selection, demolition and native cleanup when storage is full.
