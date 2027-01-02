# Settlement watch

For a [numbered Mac playtest](../../../docs/TEST_PLAN.md), set
`WILDFIRE_PLAYTEST_BUILD` to the last component of the version you
intend to test. For example, use `export WILDFIRE_PLAYTEST_BUILD=154`
for 0.1.0.154. Update this value when switching packages. A validation
error expecting 0.1.0.2 can mean the variable is unset.

The [replay build rules](recovery-build.ts) select either the packaged
player mod or a local build for each `watchRecovery` run. They also say
when the launcher may compare a pinned compute shader with an older
settlement. Without a permitted pin the staged shader must match the
parent. Individual trials can additionally require the same player package.

## Follow a player burn through dawn

Set `WILDFIRE_QA_PACKAGE` to the extracted Mac build and
`WILDFIRE_QA_BRANCH=experimental`. Run
`bun scripts/qa/season/cooling.ts ARCHIVED_TRIAL ft` with the pinned
Folktails Waterfalls start, or use `it` with the Iron Teeth paused reload
that also contains the manual continuation. The second pair, `ft-spread`
and `it-spread`, both use paused reloads with a manual continuation.
[The fixture list](cooling-inputs.json) pins each source, seed, expected
clock offset and any manual comparison. Pass the private trial name.
Each launch uses a fresh copy of the mid-fire save.

The private observer reads the entire settled field after every fire step
and retains only cells with flame, heat, smoke or ash. Keep the trace local.
This work adds overhead, so use separate runs for performance measurements.
The audit compares the opening grid, each dispatch time and the final
observation against the dawn save. It also checks every affected cell
against the manual continuations at step 85 for `it`, 60 for `ft-spread`
and 58 for `it-spread`. The spread report counts game updates from the
paused opening to 2, 10 and 50 simultaneous fueled flames. Zero means
the threshold was already met. Flashes on spent fuel do not count.
Each replay must finish with ash and at least 60 consecutive steps clear of flames, heat
and smoke.

### Replaying an older build’s save

After running a settlement on the new package, use
`bun scripts/qa/season/cooling.ts OLD_TRIAL it-spread --upgrade NEW_TRIAL`.
Use the archived trial names. The older trial supplies the opening and
manual continuation. The newer trial pins the rebuilt compute bundle
and all player file hashes. A fresh private observer watches the replay.
This mode also works with `it` or `ft-spread`. Keep the map unchanged
so the active field can be compared with the earlier manual save.

### How much forest did the Warden save?

Run the same `it-spread` command with one additional argument, first
`paused` and then `active`. Both receive the same finished station, path
and 20 units of water while the clock is stopped. The native job scheduler
chooses the worker. Repeat with `paused-gap` and `active-gap` to remove the
two dead pines at (71,79) and (71,81) from each copy before the first step.
Use `paused-ring` and `active-ring` to also clear (69,80) and (70,81).
That leaves no pine immediately beside the burning tree at (70,80).
These are prepared scenarios. They do not measure construction time.
For an upgraded kit, put the station choice last, as in
`it-spread --upgrade NEW_TRIAL active`. Use the same kit for both runs.

To test a Warden already at work, pair `paused-watch` with `active-watch`.
Both copies clear only the source pine’s heat and flame after setup. The
game runs for 50 updates, then the observer saves at fire step 40 and
relights that same partly burned pine at 41. The active worker must be
waiting inside with all 20 water still in the station and make the first
delivery personally. Compare times from the new spark. The original
mid-fire opening gives the worker less time and uses different fire rolls.

Use `python3 -B scripts/qa/season/cooling.py --posts PAUSED_FOLDER ACTIVE_FOLDER SOURCE`
for each pair. Supply the original paused `package.timber` as SOURCE.
The new buildings affect the field, so only the unmodified replay uses
the manual continuation for field equality. Match the Steam build, active
mods and player package. Wind must agree through the last step with heat,
flame or smoke in either run. Later weather over cold ash can differ.
Early pairs without wind recordings are flagged as unverified for wind.
The two fields must agree through the step before the first confirmed spray
and diverge at its target on that step. Check station and carried water
against successful sprays. Compare the game update when a new tile first
burns with the first delivery. For each spray, check whether another layer
on that tile is still burning and how many fire steps pass before the
exact target burns again. `None` means the event was absent through dawn.
Compare the original pines that showed a burned remnant and finished
with no logs. Natural drought deaths alone do not count.

To isolate delivery timing in the original `paused` and `active` pair, run
`python3 -B scripts/qa/season/waterfalls_timing.py /path/to/Wildfire PAUSED_FOLDER ACTIVE_FOLDER`
on an idle Mac with licensed Unity. Both recordings need `wind.tsv`. Use
the active run’s `post-field.timber` after the road enters the fire field
on the first dispatch. The earlier `equipped.timber` gives a different heat
field. The two recorded schedules must reproduce every hot cell through
fire step 60. The 128 other seeds exclude the recorded seed. Case zero uses
no water. Other numbered cases deliver once at that many steps after the
checkpoint. The recorded schedule skips targets that have gone cold.
Spread here counts a flame in any new cell, including above the ignition.
The editor cannot establish whether a worker could reach the target in time.

## Drinking water during a fire

Use the extracted Mac test package with `WILDFIRE_QA_PACKAGE` and pin its
`WILDFIRE_GROVE_SHADER_SHA256`. Run `bun scripts/qa/season/bell-backup.ts dry off`
and then `dry on` for the archived empty crossing. Repeat with `wet off` and
`wet on` for the prepared pond. Each pair starts at ignition and changes only
the Fire Bell permission in a temporary copy. The wet and dry settlements
come from different runs. Compare on against off within a pair.

The observer checks native inventory changes against worker histories and
saved stock. A tank pickup needs a matching one-unit debit and at least 15
unreserved units remaining in the small tank. Other workers can still drink
or haul water. An empty pond does not rule out other natural sources.

Each unused bucket must immediately credit one unit to a district tank or
the Fire Bell return rack, including after a reload. The rack cannot supply
emergency pickups. Each intermediate save has a marker in the inventory
event stream. At that marker the replay checks every tank, the rack and
which volunteers carry a bound unit of water. A rendered duty sample can
fall on either side of a save at the same fire tick.

The `bell-watch` value identifies the evidence available. Current runs use
`checkpoints`. Archived `stores` runs check receipts and opening and closing
stock. Tank-only runs (`1`) report unmatched returns as unverified.
Keep the private saves, ledger and traces out of the release.

For each pair run `python3 -B scripts/qa/season/bell_cost.py OFF_FOLDER ON_FOLDER`
with the two completed trial directories. This compares the shipped files and
save contents, checks wind at every checkpoint, and matches tree deaths by
identity. Duty time adds up the observed fire steps each volunteer's executor
owned the job. Two simultaneous workers count twice. Idle time with a bucket
awaiting storage does not count. This estimates time away from work. It
cannot tell us how many goods a workplace would have produced.

**Distinct volunteers** covers the entire incident. **Peak fetching or
delivering** uses the last observed state of each worker on each fire step.
Waiting for a fill and waiting to throw both count. The observer visits
workers in entity order, so one bucket can appear on its new carrier before
the previous carrier appears empty. Count after both updates. This measure
can miss a short trip that starts and ends within a step.

The [crew check](bell_crew.py) uses the same step boundary. An empty walk
home takes one of the three places. An independent return of unused water
costs labor and leaves the place free for a replacement. On reload, match
each opening worker's phase, cargo, executor ownership and return assignment
to the checkpoint. Check every subsequent pickup and delivery for a return
assignment. The bucket must be empty while fetching and full while delivering.
A pre-.94 save can omit the bell for an empty walk. The filter replay
exempts that walk alone from the crew count.

In the Mac 0.1.0.1 playtest on Experimental 1.1.2.9, each run covered 431
steps from the same pine ignition to dawn. The dry pair lost the same 71
oaks and 10 birches. Their standing logs fell from 58 to 40 in both runs.
The first two throws arrived at steps 17 and 113. With backup, two tank
throws followed at 133 and 261 and the third tank bucket went back into
storage. The last step with flames moved from 364 to 337. Summed duty time
rose from 306 to 408 volunteer-steps. The crew returned every unused bucket.

In the wet pair the first shore throw arrived at step 12. Neither setting
cost any tank water or living trees. The two pairs shared a fire seed and
wind but had different background workers. One playthrough of each setting
does not establish average effectiveness.

### Auditing a prototype bucket handoff

Ordinary runs reject a bucket that appears without a shore or tank pickup.
For a private uphill relay experiment started at ignition, the district
observer records positions and clearance when one pack loses a bucket
and another immediately gains it. This is independent of the route
planner. A volunteer can stand inside a workplace footprint even if the
native pathfinder accepts that position.

From the season Python directory, pass the witnessed exchanges to the
archive verifier in transfer order. Use the prepared input for that run.
The field revision restarts at each load. Always use the opening tick
from the archive being analyzed, including a mid-fire restart.

```python
from bell_backup import verify
from bell_lift import witnessed_lifts
from check import Reading

log = (folder / "game.log").read_text().partition("SEASON finished day=81")[0]
moves = witnessed_lifts(log, opening_tick=Reading(folder / "opening.timber").tick)
flow = verify(folder, source, handoffs=moves)
```

Both volunteers must stand within a quarter tile of their posts on dry,
clear ground. The posts must share an edge in plan view and differ by
one level. Their actual separation must also fit the prototype's reach
(squared distance at most 2.5). Missing or obstructed exchanges fail.
The sender must lose one bucket immediately before the receiver gets it.
Both duty transitions must occur on the recorded step, in either observation
order. A transferred bucket keeps its original water source. Only a later
consumption with an application at the burning cell counts as a throw.
The verifier compares each volunteer’s full sequence of fills, transfers,
throws and deposits. Two buckets with swapped outcomes fail even when
the totals agree. After a throw the receiver must release the old return
plan and be observed waiting with a new one before accepting another
bucket. Use `bell_cost.outcome(folder, source, handoffs=moves)` to check
the same evidence against tree deaths, standing logs and time on duty.
The normal launch command supplies no handoffs and still rejects the
prototype trace. Keep these runs separate from package validation.

For the three-volunteer experiment use `witnessed_line(log, opening_tick=...)`
in place of `witnessed_lifts`. The first bucket goes up one level. The next
goes from the rear to the middle and then up to the same volunteer on a
later step. During the level pass, the observer also records the previous
recipient’s position and duty. Check that all three occupy adjacent posts
in a straight line at that moment. A pair of separate meetings would
give the same inventory history. Keep the stock, duty and application
checks above. For a recalled middle worker use the uphill check and
confirm the second carrier passed directly to the upper worker.

For a two-pass shore relay, take a checkpoint just after the first
handoff, while both full buckets are still on the way to the fire.
Compare the saved crew, assignments, inventories, wind, field and clocks
against the opening save of the replay. Use the same package in both runs.
Derive the two opening owners from saved single-unit water inventories.
The first carrier must still be walking home empty.

Use `verify_water` with `saved_shore` set to those two owners and
`handoffs` from the replay alone. The parent needs its own full water
audit from ignition. Pass the resulting flows and duty observations to
`bell_lift.verify_loaded_relay(opening_tick, original, replay, original_rows, replay_rows)`.
Only the second exchange should recur. The receiver must pay for both
throws at the same steps and cells without new pickups. The check also
rejects a fourth volunteer even if that worker turns back empty. Check
the opening bell panel against all three workers, including the one
walking home. This comparison is specific to that checkpoint.

### Closing the last tank during an alarm

Run `bun scripts/qa/season/bell-backup.ts wet off` and repeat with
`wet filters`. Use the same extracted player build. Compare the two
archive directories with `python3 -B scripts/qa/season/bell_cost.py OFF FILTERS`.
The second run clears each tank’s Water filter on fire step 5 and
restores it on step 18. Both runs keep drinking water backup off.
Match the step 10 save to each worker’s last reported phase and check
the stock events through dawn. A volunteer must be able to try again.

On Experimental 1.1.2.9, package `36633477f627` gave identical fire
cells through step 11. Two volunteers were on the way to the bank when
the filters closed. Both turned back empty. After the filters reopened
both volunteered again.

| Day 80 crossing | Water accepted throughout | Filters closed briefly |
| --- | ---: | ---: |
| First throw, in fire steps | 12 | 28 |
| Peak flaming cells | 1 | 12 |
| Last step with flames | 11 | 97 |
| Previously dead pines damaged | 1 | 7 |
| Buckets filled at the shore | 2 | 7 |
| Buckets thrown / returned by dawn | 1 / 1 | 1 / 6 |

No living tree was lost in either run. The delayed run also exposed
12 unsuccessful trips to return unused buckets. They cost 82 steps
of volunteer time summed across workers. Several workers headed for
storage as soon as one space opened.

With incoming buckets counted (`f7d9b524`, package `0125428672ed`),
the same delayed trial had two unsuccessful return walks costing 15
steps. Total duty time fell from 340 to 260 volunteer-steps. All 82,500
packed fire cells matched at each of the 432 observations. The first 100
steps of crew activity, seven shore pickups and one throw also matched.

The first deposit came later (step 286 instead of 107). The last of the
six unused buckets was back by step 292 instead of 299. Another hauler
can still take a spot. The two colonies also had different child counts
at dawn. Treat this as one paired observation of volunteer time.

### Walking through a turn while the fire changes

A repeat with both builds on Experimental 1.1.2.9 sampled the volunteers’
positions during the first 100 fire steps. In the earlier build, three
loaded volunteers kept circling the same turn near (29, 26, 3) until
their two-hour duties expired. Keeping the remaining path when safe
let them keep moving through the turn across fire updates. The native
[walk test](../native/WalkBench.cs) checks both sides of that decision.

| Filters closed on steps 5–17 | Earlier walk, `0125428672ed` | Keep safe progress, `5a3e907f2e9b` |
| --- | ---: | ---: |
| Shore buckets filled | 7 | 10 |
| Thrown / returned | 1 / 6 | 7 / 3 |
| Last unused bucket deposited | 293 | 101 |
| Total volunteer-steps | 268 | 216 |
| Last step with flames | 97 | 92 |
| Flaming cells summed across steps | 443 | 426 |
| Smoke level summed over cells and steps | 5,558 | 5,115 |

Both runs used the same starting settlement and wind, with tank draws
disabled. The first throw was on step 28 in both. Flame, heat, fuel and
water matched through step 45. The terrain flag differed in one cell on
each of steps 42 and 43. The first extra throw landed on step 46.
Both fires peaked at 12 cells and damaged seven already dead pines.
Neither killed a living tree. The clearest benefit here was delivering
water and getting back to work. The crew also spent six more units of
water fighting the fire. These are individual runs, and stock movements
and volunteer availability can vary even on the same build.

### Reload while two shore buckets are in transit

Run `bun scripts/qa/season/bell-backup.ts dry off` and use its archived
trial name in `bun scripts/qa/season/bell-backup.ts dry off QA-Wildfire-…`.
Use the same player package for both runs. The second run loads step 10
with two full buckets and one volunteer still fetching. The audit checks
the Fire Bell's explanation when smoke stops the throws, every unit of
water through dawn and a saved carrier producing at the original workplace
after returning the bucket. Tank backup stays off.

From 0.1.0.92 the audit requires a single restored warning and a camera
target on an opening flame before the first fire update. Inspect the first
screenshots after unpausing as well. A startup log alone cannot show
whether the red warning was visible over the settlement.

### Reload just after the first throw

Run `bun scripts/qa/season/bell-backup.ts dry off QA-Wildfire-… after-throw`
on a dry crossing from the same package. Check the parent first.
The [step 40 check](bell_after_throw.py) needs one volunteer who just threw
water and is walking home empty, one delivering and one independently
depositing a spare bucket. Mac Experimental .310 produced this combination.
An earlier replacement can change the first throw and leave three workers
fetching at step 40 instead. Use the step 10 test above for that run.
The bell should show one delivery and one return on the step 40 reload,
leaving room for one new runner. The deposit costs labor but takes no crew slot.

Check that the empty walker finishes the return and either volunteers
again or resumes production at the original workplace. In the latter case
the step 50 save must show the worker inside that building running its
production behavior and three other active runners serving the same bell.
An idle worker, an empty bucket or a full roster alone cannot prove recovery.

Check the loaded warning's camera registration against the burning field
before the next fire step. Inspect the opening capture separately for
visibility. Follow the two saved buckets through a paid throw and a
deposit, check that the depositor resumes production, and reconcile
every new pickup and all remaining duty through dawn. The check does
not require later throws to land on identical steps across replays.

### Reload while all four tanks refuse water

Append the archived trial name to the filtered command
`bun scripts/qa/season/bell-backup.ts wet filters QA-Wildfire-…`.
The observer starts from the step 10 save and restores the filters on
step 18. It checks both packages and reports any changes to the two
Wildfire assemblies. All assets, the manifest and the shader must match.
The initial field, clock, crew and return destinations must survive
the reload. Check each pickup, throw and return through dawn.

Check each worker’s saved destination. A bell can take unused water even
while the four tanks refuse it. A volunteer with that return plan can
still pick up water and throw it. A volunteer waiting at the pond with
a closed tank selected must turn back empty. Verify the walk all the way
to the workplace, including a worker who had already started back before
the save. If a replacement sets out during the closure, check the shore
intake and bell return inventory in the next checkpoint.

In the `5a3e907f2e9b` save one worker was still going to the pond.
The other was already walking back empty. Reloading the same build
ended the second worker’s duty immediately at the pond. A stale tank
assignment made the executor look for a delivery plan it no longer had.
Reloading with `e94a8c7f4c8f` dropped that assignment and kept the walk.
On step 15 the worker was back inside the workplace, within 0.01 tiles
of the original departure position. The saved navigation origin points
to the entrance, so compare the worker’s actual positions at departure
and stand-down. Both reloads recorded the same nine shore fills,
seven paid throws and two returns through dawn, with no tank draws.

## Recording an incident

Set `WILDFIRE_SEASON_VIEWS=1` for checkpoint pictures, the first six Fire Bell
panel changes and the full district sequence. The default still records the
step-six district comparison, returns with unused water, saves, field traces
and panel text. For dense incident footage, `WildfireIncidentFilm=true` captures
the action and all fire checkpoints even without season views.
Compare timing runs with matching capture settings. The three compiled
assemblies live in the archived probe's Scripts directory. The build folder retains
the corresponding symbols and dependency descriptions.


This private Mac observer watches a copy of a pre-Wildfire Diorama settlement cross a drought and the first temperate day. The game chooses the weather, ignition opportunities, jobs and resources. The observer runs at 3×, drops to 1× for the last 1% of each day to avoid stepping past dawn, can record quarterly views with `WILDFIRE_SEASON_VIEWS=1`, and pauses to save at day boundaries. It never changes the simulation tick or the settlement.

For a staffed district at the first burning pine, prefix the protected and volunteers
commands for `incident.ts` with `WILDFIRE_BELL_WATCH=1`. Keep the default fire cadence.
The observer selects the Fire Bell, records changes to the actual panel, saves up to six
panel views and holds 1× through the first 100 fire steps after the opening pause.
The district audit checks the update clock, the zero-consent warning or the first call
and participation count, and reconciles pickups, applications and returns with dawn.
Combine the watch with `WILDFIRE_HOLD_WIND=1` to match each loaded return to its
observed position and the packed fire field. The count within throw distance only
describes geometry. Standing safely, targeting and committing a pour have separate checks.
These copies begin with a flame already present. They cannot measure warning before ignition.

For an uninterrupted approach from dawn, run `WILDFIRE_DISTRICT_POND=path bun scripts/qa/season/incident.ts prepared DAY_80_PARENT` with the evaporation compute bundle. Repeat with `path-empty` on the same build. Both copies advance the fire clock to 30 steps before the natural pine opportunity and carry the original incident wind through dawn. The observer builds the bell, opts in the 13 workplaces and digs the same pit while the colony is still quiet. It checks water depth and safe footing one step before ignition. Use `python3 -B scripts/qa/season/district.py DRY_FOLDER WET_FOLDER` to check matching inputs, keeper, bell placement, district permissions, ignition and water receipts. The apparatus supplies finished construction and initial pond water. The settlement chooses the workers and routes.

To test a shorter route, add `WILDFIRE_HILL_BRIDGE=1` to the filled `prepared` command. The observer saves the finished layout before the day starts. The audit checks the tower and crossing together, including the pine and four carrots they displace.

With that bridge in place, use `WILDFIRE_DISTRICT_POND=crossing` for a basin just past the bridge landing at (35,26,3). Repeat with `crossing-empty`. This keeps the route to the bank on the settlement side of the ignition. Compare only paired copies with the same excavation and the same build. The older `path` basin lies across the burning stand.

#### Selected brigade workers

With the private day 80 crossing archived, set `WILDFIRE_QA_BRANCH=experimental`, `WILDFIRE_QA_PACKAGE` to the extracted player folder and `WILDFIRE_GROVE_SHADER_SHA256` to the compute bundle digest. Run `bun scripts/qa/season/brigade-panel.ts before` against 0.1.0.6 and repeat with `after` against the updated kit. The observer selects the keeper and two volunteers in a paused copy, then follows the loaded volunteer through an unused water return. The audit compares the UI with the saved jobs and equipment. Inspect the five private screenshots for wrapping, bucket markings and restoration of the cargo row. Use `markers` to select the loaded worker via the Fire Bell. The observer verifies two empty pails and one full pail, separation on shared paths, click transparency and the camera target on the visible model. Look at the sixth screenshot for the overlapping pair at the bank. Check the selected worker marker at pickup and return, and its absence on the keeper and after release. Use `find` for older builds that centered the camera on the entity root. This cancellation case does not prove a successful throw.

For a selected worker the observer measures the marker against the model
when the main camera renders the screenshot. The earlier panel callback
could read both positions before the worker moved. On Mac 0.1.0.60 that
check passed while the return screenshot showed the pin over another
beaver. The render check measured a gap of 137 UI units on the same
replay. Projecting after character movement reduced it to 1.87 units,
within the five-unit tolerance. This replay keeps the worker away from
the screen edge at each checkpoint, where clamping would also shift a pin.

Use `reserve` in place of `markers` to check the tank count on the same paused
copy. The trial enables tank backup, checks all four open district tanks and
turns backup off again before following the loaded volunteer. Check the bell
screenshot for wrapping. The return and final saves must still have backup off.

Run `bun scripts/qa/season/bell-resume.ts CROSSING_TRIAL` on the completed wet crossing with its matching compute bundle. This uses a copy of the step-10 save with one volunteer walking to the pond, one waiting for water and one carrying a bucket. On the original bundle that worker is ready to throw. On the gradual heat build the worker is still approaching the pine. In the latter case both the uninterrupted run and restart must contain the fire with one paid throw and no further flames through dawn. The observer leaves all assignments intact. It compares the actual saved trips, goods, return destinations and intake ownership on loading, follows the original bucket through consumption and checks the field on every paid throw through dawn. Worker timing may differ on replay.

To check a loaded worker losing the target, use `bun scripts/qa/season/bell-resume.ts CROSSING_TRIAL --spread` on the pinned gradual heat crossing. Set `WILDFIRE_QA_PACKAGE` to the extracted Wildfire folder and `WILDFIRE_GROVE_SHADER_SHA256` to the hash of its Mac compute bundle. The separate comparison starts from the ignition save. A private copy changes only the simulator seed, after natural ignition and before the volunteers join. Rewriting the later step-10 save gives a different fire.

The check follows the actual duty transitions and compares the step-10 save, a snapshot of the newly wet pine beside a remaining flame, and both paid impacts. Look for two different workers, the second already loaded before the first pour, and the same approach and return destination across the first impact. The second worker may have changed aim before that save. Preserve it privately to test reload on either side of the change. A different arrival order or a single successful throw is inconclusive for this particular check.

For an isolated GPU comparison, run `bun scripts/qa/season/bucket.ts WET_TRIAL prepared` using that same shader bundle and the ordinary clock. This replays the saved ignition and recorded pour destinations with three wetness penalties, each with and without clearing the target's heat before the fire step. It skips a destination if it has gone cold. The audit checks the baseline against 122 native frames for fuel and flame. It restricts heat and delivery comparisons to steps 0–60, excluding the later spread into cells affected by settlement work and drying. If a changed site heats up within the comparison window, the audit rejects that run.

Use `bun scripts/qa/season/bucket.ts WET_CROSSING_TRIAL heat` for the combustion sweep on the original bundle. Each base heat and fuel weight pair runs once without pours and once with the recorded schedule, skipping cold targets. Both default repeats must match the corresponding full 122-frame replay byte for byte. Compare against the native field through step 60 inclusive, with the same exclusion for changed sites. Report the first later disagreement separately. Replay holds the initial basin and wind fixed, so removing pours here differs from draining a pond in a live colony.

With Steam running and the game and Unity closed, use the guarded launcher. Confirm the usual Mods dialog when it appears.

```sh
bun scripts/qa/season/play.ts diorama
bun scripts/qa/season/play.ts resume QA-Wildfire-<completed-trial-id>
```

The first run requires the pinned private input in ExperimentalSaves and the Mac development mod. The second verifies the first run and loads its exact drought-start checkpoint into a new disposable settlement. It finishes at the next day boundary. Both return the staged install and save copy to their original locations before auditing. Never publish the trial directory.

The audit checks the game calendar, fractional fire time, every completed dispatch, a real drought roll, inventory movement, water coverage and the saved fields. Restore checks distinguish the immediate loaded field from subsequent differences in cold material. The fixture expects no fire. A changed roll or an actual incident needs investigation before changing the baseline. The historical zero-seed control is accepted only as a replay source or with the explicit offline `--allow-legacy` flag.

The game may tick during shutdown. The audit stops at the observer's final save, before the quit autosave. These measurements cover one small map. They do not establish seasonal incident rates or large-map performance.

## Broader checks

Set `WILDFIRE_STOCK_WATCH=1` on the midgame run to inspect four buildings while paused before the first checkpoint. The observer checks resin in storage, a badwater tank, two risks in one factory and a clean water tank in order. It compares localized quantities, then reviews two dry wheat plants one tile apart. Only the one touching the flour warehouse should show an explosive stock warning. Both dialogs are canceled. The check saves six private screenshots, moves no goods and orders no fires. Review wrapping and available space in each image.

To test the extracted build, set `WILDFIRE_QA_PACKAGE` to its Wildfire folder and run the ordinary `midgame` watch. The pinned settlement has eight fuel workshops. The audit requires all eight in the 64-owner check, even if none are operating. Each sampled owner must either lack fuel material or have one recorded outcome. The counts for eligible, inactive, wet and spent or hot sources must add up to the observed total. The audit still expects the normal badtide roll.

Run `python3 -B scripts/qa/season/tree_growth.py TRIAL` on a completed, quiet
`midgame` watch. It runs the ordinary colony checks, reads the native living
trees at all three checkpoints, and compares their growth with actual fuel
and owner slots. Continuing trees must gain at least one new layer across
the colony while retaining every previously active slot. Use the unburned
fixture because this audit also checks the full fuel of exposed layers.

The player omits per-step log messages. The private season observer subscribes to completed fire steps and records their native update numbers in `player-dispatch.tsv` at the last checkpoint. The midgame and Iron Teeth audits compare these pairs to the saved clock and check the player files against their hashes. This route cannot report development-only step timings.

Run `bun scripts/qa/season/play.ts midgame` to watch the end of the temperate season and the first badtide day in a 128 × 128 colony. This requires a second pinned private input. The check records the weather flag, fire clock, water, population and actual ignition opportunity. A badtide must keep the ordinary roll probability.

Population counts living adults and children. A save can still contain dead
beavers awaiting removal. Only historical exposure traces that sampled the
whole registry include their positions.

Use `python3 -B scripts/qa/season/midgame.py NEW_FOLDER --compare OLD_FOLDER` for aligned saved fields and timings. When packed cells differ, the comparison also lists up to eight affected owner locations and the native blocks present at the same base coordinates in each save. A cut remnant can still exist after its fire ownership ends. This is diagnostic context only. A cell can appear at two locations if its owner moved, and changes without an identifiable owner have no location in that list.

Before launching either trial on Experimental, set
`WILDFIRE_QA_BRANCH=experimental` and point `WILDFIRE_QA_PACKAGE` at the
extracted Wildfire folder for that run. The comparison requires the Steam
build receipt recorded at launch.

For an adapter refactor, run
`python3 -B scripts/qa/season/compare_import.py CONTROL_FOLDER CANDIDATE_FOLDER`
on two archived ordinary midgame runs of the same player kit. Only the
Timberborn adapter may differ in the kit. Each run uses its own observer.
The candidate must start without building the legacy damage registry.

The check compares initialization, the opening Wildfire save, all dispatch
times, the ignition roll and the fire and transport fields at each boundary.
At the last save it allows a single pine sapling in place of a cut stump
when the native identities, location, growth and yield explain the change.
It does not require the same population or water inventory at the last dawn.
Pair it with the [legacy Fire Bell check](../bell/README.md#compare-an-adapter-change-on-the-legacy-save)
before changing the two startup paths.

Each reporting window includes the first layout difference and the check immediately following a membership change. A membership change at the end of the window has no successor in that report. On older builds, `Presence` could mean the next check rebuilt the whole world to incorporate an identity that had just been admitted. Another `Membership` can be a new change. These categories report the first mismatch and cannot identify every change during a check. Keep verification runs separate from timing runs.

Run `bun scripts/qa/season/play.ts midgame-paced` to test a threefold response window on the same pre-mod colony. The private build starts the fire clock at zero. It accumulates 0.2 fire seconds per native update while sampling and rolling for ignition at the ordinary interval. Fire step 160 uses opportunity time 480, reached on native update 800 in both builds. The auditor checks every dispatch against its native update, the exact fractional clock in all three checkpoints, the weather, roll and result. `--compare` aligns the saves by elapsed settlement time. Fewer steps change water contact, smoke, fuel and cooling opportunities between checkpoints. Check the field differences and the time per step separately from total cost.

This mode requires an ignition interval divisible by three. It does not migrate prior saves. The existing private district trials begin at a nonzero step and retain their earlier timing rules. No release build enables either clock experiment.

For a slower cross-check, prefix a run with `WildfireVerifyProjection=true`. This compiles a second complete native projection on each reuse and compares it with the optimized observation. Every reused material layout also gets an independent membership plan and full world rebuild. The diagnostic compares bindings, terrain, visible and hidden contributors, harvest sets and planned handoffs before allowing a dispatch. Check the compared counts against the corresponding reuse counts in the audit before using this as evidence. With that flag set, the shared launcher checks every completed dispatch after restoring the installation. These launcher totals include shutdown. The season audit separately reports only the measured windows. The ordinary release build excludes this comparison. Use separate runs for timing.

The profiler pairs each completed dispatch with its native observation by tick. The first changed layout input explains why reuse stopped. Other inputs could have changed on the same step. A reused projection still reads live facts twice, and a new projection can produce an unchanged material layout.

This fixture expects one ordinary roll with no ignition. The opening fields, elapsed settlement time, seeds and rolls must agree. The comparison reports later differences in packed material, wetness, heat or burning, and transport separately. A single cell can change more than one field. The trial is observational, so investigate differences alongside changes in the native colony.

A reused layout may still require a local change. Count the steps with changes separately from the number of refreshed buildings, standing plant inventories and terrain baselines. One step can change multiple buildings and the waterline together. A new owner or an unsupported change discards the local plan and forces a full rebuild.

### Lose a marked obstacle during demolition

With a pinned player package, run `bun scripts/qa/season/thorns.ts MIDGAME_TRIAL`
on the day 452 copy, then `bun scripts/qa/season/thorns.ts FIRST_TRIAL resume`.
The first run substitutes three Thorns beside a road. The observer removes one
during approach and another during work. Both runs check the interrupted job,
the worker reservation and soil barriers against the untouched third plant.
This isolates native deletion. It does not ignite the obstacles.

### Check new trees and bushes in a farm replay

Use two completed recordings of the private 256×256 farm at fire step 44068.
Start each from the same save with
`bun scripts/qa/baseline/play.ts wildfire local-verify 64` or use 240 for both.
Run the ordinary projection and session checks first.

```sh
python3 -B scripts/qa/season/farm_growth.py REFERENCE CANDIDATE
python3 -B scripts/qa/season/farm_growth.py REFERENCE CANDIDATE --ticks 240
```

Either run can grow new trees or blueberry bushes. The check reconciles each
run’s dispatches with its own saved arrivals and removals, including the
completed Hauling Post in the longer trial. Both runs must retire the same
owners. A plant unique to one run must occupy a single vacant cell in the
other and inherit that cell’s wetness. The checker then applies only recorded
soil exchanges for that plant. Each must match its target, prior cell state
and scheduled sweep, moving one wetness band toward the measured soil band.
Older recordings without site data still require unchanged wetness.

The comparison checks all material, transport, companion, slot and target
planes after accounting for those plants and matching new owners by species
and position. Original bindings must stay intact.

At the same native tick, every original plant must have the same saved
`Growable` data, including whether the component is still present. New
plants can start growing at different times. The short run can save at
tick 64 or 65 with the corresponding fire phase. If those ticks differ,
the checker reports that it skipped the growth comparison.
The long run must reach tick 240 and fire step 44212. Wind can differ between
runs. Use a held wind for plume comparisons.

### Check whether native events cover the settlement read

On an isolated copy of the ordinary midgame replay, enable `WildfireObserveChanges=true WildfireStageTrace=true`. Leave the worker and projection verification off. Use `python3 -B scripts/qa/season/changes.py TRIAL 711`. An isolated `wildfire local-trace` baseline can also enable `WildfireObserveChanges=true`. Supply the actual number of observations to the checker. Keep this extra instrumentation out of player timing comparisons.

The first read attaches listeners. On subsequent observations the probe counts stable IDs, arrivals and departures separately. A retained ID is dirty when any watched event fired since the previous read. A material or lifecycle difference takes priority over growth alone. Counts represent body-intervals, not distinct entities or numbers of events. The full read stays authoritative. Coinciding events cannot establish that every change to an object has a matching notification. In particular, establishment of a new entity, silent growth, component replacement, water and terrain require independent coverage.

Before each authoritative walk, the probe drains the same `ChangeInbox` used for terrain edits, with entity IDs as keys instead of coordinates. Each instance has one consumer. Callbacks only mark keys. Readers must resolve current objects on the settled game thread and keep a full recovery path if a batch fails. No Unity references go into the inbox.

The probe also polls growth on previously short trees that have no pending event. `crossings` counts changed fuel heights. An unresolved clock adds an `unbound` candidate for inspection. `uncovered` counts retained material changes outside this combined shortlist. The separate revision counters still measure what callbacks alone missed. Arrivals and removals require independent membership tracking. Keep the full checks for fractional growth, silent resets, owner and component identity, save data and all other state.

Two private 390-tick Folktails runs at 3× each produced 233 follow-up intervals.

| Settlement | Changed retained readings | Missed by events | Combined candidates | Uncovered | Median growth polls per interval |
| --- | ---: | ---: | ---: | ---: | ---: |
| Plains opening | 45 | 33 | 46 | 0 | 1,426 |
| Established district | 349 | 6 | 358 | 0 | 458 |

All 39 extra detections were tree height changes. Fractional growth alone changed 222,152 times. The preliminary sampling took a median 2.97 and 0.65 ms respectively, before reading the candidates or checking membership. These measurements do not establish a net speedup or guarantee coverage of other colonies.

### Check water alongside body events

Use the same observation build and run
`python3 -B scripts/qa/season/water_changes.py TRIAL 711` for the midgame replay.
For other trials substitute the actual step count. The checker requires one
water record per body observation, in order, with no missing fire ticks.

After the normal plan joins, the probe reads soil at the heights due for
drying. It walks every native water column and keeps contacts for fuel that
will occupy a cell after transfers. It checks exact levels, ordered
contacts and the resulting commands against the ordinary reader.
A missing soil lookup fails the trial. A full serial plan is checked too.

On unchanged terrain and surface geometry the probe checks the identity
and count of exposed water and badwater cells against the prior baseline.
Open soil still gets wet even though it keeps its soil classification.
The probe checks its decision against the entire new baseline.
`quiet` counts comparable steps without additions, removals or candidates
from notifications and tree polls. A quiet step can still have a changing
waterline or moisture commands. These counts may overlap.

Timings exclude the initial step. `median_read_plan_us` includes constructing
the sparse plan, unlike `median_read_us`. Both exclude verification, body
work, terrain validation and applying effects. The full reader goes first,
so the timings include any benefit of warm caches. The game always uses
the ordinary plan. Keep these figures separate from player frame times.

### Isolate the cost of measurement

The Gatherer Flag range survey runs only in diagnostic builds. Its time
(`qa_gatherer_ms`) falls inside `ash_effects_ms`. For single steps, `frames.py`
reports the survey separately and subtracts it once from measured fire time.
It leaves the full frame and unprofiled remainder intact. Older traces lack
the separate timer and retain their original totals.

Start from the ordinary midgame replay and set `WildfireFrameTrace=true` in every case.
Keep optional simulation flags and the compute and effects bundles identical. For a fully
instrumented control add `WildfireStageTrace=true`. Remove that flag for the second run,
which retains per-step messages but skips the stage timers and heap probes. For the third
run add `WildfireQuietTrace=true` with no stage or verification flag. The quiet mode omits
routine messages and their argument evaluation. It keeps startup, save, event and failure
logs. The season observer starts one recording before the first tick and saves
the tick, game update and elapsed dispatch time together at the last frame.
Each completed step needs one matching game update. A second recording, a
missing update or more than 4,096 steps fails the trial. A standalone fire
system outside a recording has no game updates to pair.
The frame sampler, collection counter, observer and some internal clocks are still active.
This measures a group of probes. It cannot separate string formatting from Unity logging.

Run `frames.py TRIAL 0 711` and `midgame.py TRIAL --compare CONTROL` on each copy.
In the quiet run the paired dispatch and frame files replace the per-tick log records.
The full clock, dispatch, save, weather and ignition checks still apply. There is no
per-stage, lifecycle or delta report for that run. Restrict this experiment to the
midgame observer. Other observers may rely on the detailed logs.

Use `workday.py TRIAL` to compare the final hour before dawn, the first two
hours of day 453, the rest of the working day and the night shift break.
It uses the pinned settlement’s 16-hour schedule and normal fire cadence.
The full replay also includes the preceding afternoon and the opening step.

### Try event-driven plant reads

Use `WildfireStreamPlants=true` with `WildfireVerifyProjection=true` for the independent audit. For a separate timing run use `WildfireStreamPlants=true WildfireStageTrace=true WildfireFrameTrace=true`. Leave `WildfireObserveChanges` off. The observation probe and the candidate read path are mutually exclusive. Both are absent from ordinary builds.

The candidate only handles ordinary, known, unharvested trees or crops with a living resource component, a cut binding and no material inventory. Native ownership, position, the active remnant model, growth and death are still read live. Callbacks flag the binding for a full check on the next walk. One of 16 cohorts receives the full check on each guarded walk even when quiet. The verification build checks **every** shortcut against a live body read as well as running the existing independent projection and lifecycle audits.

Run `rest.py TRIAL 0 711 --verify` for the midgame audit and omit `--verify` for timing. Use the corresponding tick window for other settlements. The paired and reused counts include only completed projection walks. Hits on a walk that fell back to a new body list are reported separately. A nonzero fallback count does not establish that the shortcut reached publication.

### Compare damage planning on a worker

Use two fresh copies of the ordinary midgame replay with the same compute and effects bundles. Set `WildfireFrameTrace=true WildfireStageTrace=true` for both and add `WildfireDamageWorker=true` only to the second. Use a settlement below 8,192 retained bodies for this comparison. At or above that count, guarded rebuilds already use a worker on multicore machines. The flag forces a job even on small settlements and adds timing checks. It is available for a drill with stage tracing or independent projection verification and for a private baseline local trace. Use `rest.py TRIAL 0 711` on each timed trial. The worker trial should report a job for each guarded layout rebuild. The runtime rejects a job that executes on the calling thread. No game object or field buffer is given to the worker. The guarded dispatch prevents writes to the previous damage registrations while the worker reads them.

Sum `project_us`, `registry_us`, `index_us`, `handoff_us`, `damage_us` and `consumer_us` within each single-step rebuild before taking medians. Older traces include index work in `consumer_us`. Exclude requested captures and recorded collections. In the worker run the damage stage counts the remaining wait after handoff planning. With three or more logical processors a new owner index can run concurrently too. In that case the index stage includes scheduling, and the handoff stage includes joining the index and checking current damage. Compare the combined time. The profile's `worker_ms` measures the job itself and `overlap_ms` measures its intersection with material planning. Adding either to the step total would double count time. Net heap samples are process-wide and can cross stages. Compare the whole update as well as these parts.

### Check fuel across the first badtide

Run `python3 -B scripts/qa/season/badtide.py FOLDER` on a completed midgame trial. It checks the native terrain and liquid columns against the saved fire field at each checkpoint. A dry top counts only if it belongs to the same object as the wet cell immediately below. The last line contains aggregate counts and a 64 × 64 map. Each hexadecimal digit describes a 2 × 2 patch with flags for water (1), submerged fuel (2), a dry top on the same object (4) and contact on a previously dry cell of the same object (8). Keep private archives and the full command output out of the public board.

The `liquid` counts cover only cells where water supplies the material.
Native owners and exposed soil take precedence. The audit compares every
saved liquid class with the current depth, floor and contamination in
the native save, including places that have drained. It ignores overflow
and previous depth for this comparison. Full saturation of submerged
fuel is specific to these quiet checkpoints.

For this pinned colony, compare the native water at each dawn with the fuel
that was above water at the preceding checkpoint. A fully saturated cell
can still be above water. Each new contact must retain its native owner
and material slot. If water stops below a previously dry floor, the floor
must also stay dry and keep its slot, even on another building. The audit
allows a crop that was already underwater to be replaced between saves.

On day 454 of the Mac .241 replay, badwater reached **81** additional fuel cells.

| Moisture at day 453 | Newly submerged fuel | Report |
| --- | --- | --- |
| Dry | 65 platform cells and 7 vertical power shaft cells | `reached`, `changed` and map flag 8 |
| Already damp or saturated | 5 platform cells and 4 triple floodgate cells | `damp_contacts` |

Of the 72 dry cells, 55 had dry fuel on another object directly above.
Those 55 are separate from the 214 dry tops on the same object as the
submerged fuel below them. Six dam cells left the water, so the total
submerged count rose from 296 to 371.

The downloaded Mac 0.1.0.64 package completed 711 fire steps through
the first badtide day on Experimental 1.1.2.9. The three saves contained
663, 663 and 783 exposed badwater cells. All matched, with no exposed
clean-water baseline cells in this sample. At the final checkpoint,
371 fuel cells were submerged. Of those, 72 had been dry under the same
owner at the preceding checkpoint, and 214 had a dry cell immediately
above on that same object. The stock warnings and the ordinary ignition
check at step 480 also passed. No fire started in this run.

`WildfireVerifyProjection=true` also compares packed ground columns with an independent read of each voxel using native coordinates. It checks soil and water order against full sorts. A timing run must leave this off.

### Compare the cost of two paced runs

Run `python3 -B scripts/qa/season/cost.py BEFORE_FOLDER AFTER_FOLDER` on two completed `midgame-paced` trials. The comparison requires the same private source, Mac shader, initial field, clock and ignition sequence, then checks the dispatch and planning records by tick. It excludes runs with independent rebuild checks enabled. The last line gives aggregate timings for the whole window, the 83 checks before dawn and the 154 checks in the badtide. The histogram groups elapsed milliseconds into half-open 100 ms intervals and ends with 800 ms or more. Long checks are strictly greater than 500 ms. These are synchronous mod dispatch measurements. Rendering, ordinary native updates and later effects take additional time.

The lines above the JSON split each run by layout reuse and whether the generation-zero collection counter advanced during lifecycle preparation. Timings in those groups cover the entire dispatch. A collection can coincide with a rebuild even if earlier work created the allocation pressure. The counter does not measure pause duration or attribute allocations to Wildfire.

With `WildfireVerifyProjection=true`, closure checks also compare the ordered structure list against a full history read. Reused material descriptions and direct definition checks are verified against fresh compilations and witness captures. Use these runs for correctness only.

### Follow one drought ignition

Use `bun scripts/qa/season/incident.ts start QA-Wildfire-<completed-season-id>` on the pinned private day-80 checkpoint. The script moves only the saved fire tick to 13,410 in a new copy. This places the calendar just before the first passing drought roll for this seed. Everything else, including the substep phase, stays as saved. Do not use this trial to estimate fire frequency. A fresh start can draw different native wind before ignition.

Use `bun scripts/qa/season/incident.ts resume QA-Wildfire-<completed-start-id>` to load the exact burning checkpoint. Prefix either command with `WILDFIRE_QA_COMPUTE=/absolute/path/to/bundle-directory` to stage a locally built Mac compute bundle and its manifest in the probe. Without it the installed shader is used. Check the printed bundle hash before comparing builds.

Run `python3 -B scripts/qa/season/incident.py compare START_FOLDER RESUME_FOLDER` for two runs of the same build. It requires the same 21 readings from ignition through step 20, checks the dispatch sequence to dawn, and compares the entire packed and transport fields at ignition, ten steps later and after forty steps. Later changes are reported separately because native wind and settlement activity can diverge. A missed rendered frame inside the measured window disqualifies a comparison even when all simulation steps ran. Keep saves, screenshots and logs private.

The separate `cooling OLD_START_FOLDER NEW_RESUME_FOLDER` audit covers the original buried-rock regression. It checks the exact two late heat changes in that wind, all packed and transport words through step 40 and the two buried cells at every later checkpoint. It cannot be used as a substitute for the ordinary same-build comparison. All three season audits use Bun to check the archived probe against the original staged inventory, including directory names.

Use `bun scripts/qa/season/incident.ts pine QA-Wildfire-<completed-season-id>` on the same day-80 parent to observe the next passing drought roll. The clock starts at 16,290. This is an independent trial, with no fire carried over from the birch. The audit expects roll 3 of 64 on opportunity 34 and a dead pine at cell 11,184. Use `resume` with either completed incident parent. These expected targets only affect validation. The game chooses the target.

### Compare a district with and without volunteers

Run `bun scripts/qa/season/incident.ts standby QA-Wildfire-<completed-season-id>` with the same day-80 parent. On the private copy the observer asks native placement to validate a Fire Bell at a path within 16 tiles of the expected incident. It places a finished building before the roll and sets its workplace priority to Very High. The building skips construction costs for the comparison. The game hires and moves the keeper. The trial makes no worker selections or inventory changes.

Run `volunteers` and `protected` separately, both with the completed standby trial as their parent. Both reload the same ignition checkpoint with the bell in place. The former enables all 13 participating workplaces. The latter leaves them protected. Run `python3 -B scripts/qa/season/district.py PROTECTED_FOLDER VOLUNTEERS_FOLDER` on the two completed trials. Use the same bundle for both. Check individual trips, failures and return cargo before attributing a difference to firefighting. The weather and native activity can diverge after loading.

For the private response timing comparison prefix **both** paired launches with `WildfireTripTiming=true`. This flag needs a drill build. It divides the increment reaching the fire clock by three, retaining the checkpoint phase. It affects the entire fire simulation including smoke and water applications. Travel, weather and working hours still follow the native clock. The audit checks every checkpoint against that increment and rejects mixed clocks. Compare at equal fire steps before the first wind change, and report the later dawn separately. This trial cannot establish a new default pace or the frequency of future ignitions.

To separate wind changes from participation on the pinned burning district, prefix both runs with `WILDFIRE_HOLD_WIND=1`. Use the same pond option in both. The script checks the input digest and delays the next wind draw from day 80.24241 to 81.25 in each private copy. It checks every archive member against the source, then verifies the wind vector, strength and next draw at load and every checkpoint through dawn. Native work and water use may still diverge. This trial cannot measure typical weather or ignition frequency.

The held-wind observer also records changed packed cells after each sampled step in the private trial folder. With a trace on both sides, `district.py` rebuilds every sampled step, checks its flame count and compares the full packed field to each corresponding saved checkpoint. If the final tick coincides with midnight, the game saves before rendering that frame. The final state comes directly from the dawn save. A missing interior step invalidates the trace. It follows each delivered bucket at its actual target, including the same location in the control. A later flare-up can include the effects of other pours. Results at the slower clock cover 144 steps through dawn. Compare them to a control using that same clock.

### Compare two banks

On the same standby checkpoint, prefix separate `volunteers` runs with `WILDFIRE_DISTRICT_POND=path-empty` and `WILDFIRE_DISTRICT_POND=path`. Compare with `python3 -B scripts/qa/season/district.py DRY_FOLDER FILLED_FOLDER`. The private observer excavates one voxel beside the hillside path at (37,20,3) and requests 0.9 clean volume in the filled run. Native water arrives after setup. Neither cost nor transport from storage is modeled. Both arms use normal worker scheduling.

At the lower bank (32,27,2) use `empty` and `filled`, or `stairs-empty` and `stairs` for a finished staircase on both copies. The staircase skips construction. Compare matching terrain only. The audit checks excavation, depth, stair placement, the two early saved shore assignments and which intake each worker used. A trial without a usable route can pass the audit. Check the number of fills and committed applications. Moisture can change local fire behavior before a bucket arrives, and later wind can diverge.

### Compare a break in the Lakes grove

Use the [paired Folktails openings](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-15--planning-a-firebreak-on-lakes) immediately before ignition. Supply the intact step 123 save first and the builders’ step 117 save second.

```sh
python3 -B scripts/qa/season/firebreak.py /path/to/Wildfire STAND.timber GAP.timber
```

On the idle QA Mac this uses the extracted player assemblies and compute bundle. It creates a private temporary directory with the input fields and results. The originals stay untouched. Check the selected pine at (98, 138, 3) in both previews. The script also tests copies of the intact field with the slots at (99, 138), (98, 139) or both replaced by the corresponding vacant cells. It checks for an exact match between the fire metrics of the two ways to clear both trees.

Each branch gets the same 32 extra seeds and the original seed separately. Run 60 steps with the wind and starting tick of each opening in turn. Count spread on the first flame in another map column. No workers, regrowth or weather changes run in the editor. Never distribute the sources, working directory or logs.

### Compare clearing and raised terrain

Run `python3 -B scripts/qa/season/ridge.py /path/to/Wildfire` on the idle QA Mac with the extracted package. This uses the editor and needs no private save. It projects a dry stand of three-cell pines, checks the burn review and lights the same base cell in each layout. The strip spans the grid. Width counts strip columns and height counts added terrain layers. The `KeepPine` case leaves a single mature pine in the flat one-column clearing, directly in line with the spark. Each layout gets the same 16 seeds and four steady winds for 120 steps.

Count a crossing at the first flame beyond the strip (x ≥ 7 for the intact control). The median includes only fires that crossed. `CrownFirst` counts trials in which the first flame in column 6 appeared above the base before any base caught there. A simultaneous ignition counts as a tie. Measure fuel loss on the same 28 pines at x ≥ 8. The smoke column counts trials with smoke at any height at x = 8 before a crossing, including trials without one. Check how many fires were still active at the cutoff.

Check half wind carefully. On Mac .284 a fire in the intact stand stayed on the first tree at 50% wind even though it spread at both 49% and 51%. Rounding the wind adjustment once restored spread in all eight paired seeds at 50%, including on the day 216 Iron Teeth field. At full wind compare the flat clearing with the lone pine and a one-level rise. Watch for smoke crossing a three-level rise without flame. Use the Lakes comparison for an isolated spark in a settlement.

### Compare water timing across random seeds

On an idle Mac with licensed Unity, use an extracted player package and completed private trials. The script runs the package DLLs and compute bundle in the editor without installing the mod or starting Timberborn.

```sh
python3 -B scripts/qa/season/containment.py /path/to/Wildfire pine WET_CROSSING EMPTY_CROSSING
python3 -B scripts/qa/season/containment.py /path/to/Wildfire pine WET_CROSSING EMPTY_CROSSING --follow-up
python3 -B scripts/qa/season/containment.py /path/to/Wildfire oaks NEIGHBOUR_REPLAY
python3 -B scripts/qa/season/primer.py /path/to/Wildfire PRIMED_TRIAL PLAIN_TRIAL
```

For the pine, use the prepared day 80 pair with a paid throw at step 13 on the filled side and no pours through 60 on the empty side. Both must have the same fire, air, wind and seed at ignition. For the oaks, use the step 637 restart where the Warden sprays a neighbour at 654 and makes five applications through 716. The validation seed must reproduce the two pine hot fields through step 60 or the oak counts, peak heat and three saved hot fields through step 140. Hot fields include the complete packed cells wherever heat or flame is present.

The other 128 seeds repeat each delivery schedule against the same starting snapshot and held wind. A scheduled hit requires a burning cell with fuel. The editor does not run workers or update terrain, plants or weather. Keep the printed temporary directory private because it contains a saved field. The [measured outcomes](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-15--timing-a-bucket-and-replaying-five-warden-shots) describe suppression once water reaches a target.

With `--follow-up`, verify all three approaches in the step 10 save and keep the step 13 throw. Model extra volunteers already standing on the same path at specific times. Use a bucket only when the footing is safe and there is still a burning cell with fuel in reach. Compare every opportunity against the matching shorter schedule. An unused opportunity must leave all outcome metrics unchanged. The throw times are assumptions. The editor cannot establish when the beavers arrive.

With `--response-window` in place of `--follow-up`, repeat the same delivery gaps after an opening hit at step 9, 11, 13, 15 or 17. Both methods verify the original pair. For each start, opportunity two comes 3 or 12 steps later. The three-opportunity schedules add shots at offsets 3 and 7, 3 and 13, or 12 and 22 from first water. The latter two intervals come from the first three shots in the recorded five-oak trials. Every extra opportunity still uses the same safety and reach checks on the same path. No Warden, volunteer, inventory or actor decision runs in this comparison.

To measure zoom during a live five-oak fire, set `WILDFIRE_FIRE_ZOOM=1` on a separate `WILDFIRE_WARDEN_PAIR=plain` run. The observer holds the same target for the near, normal, distant and returning views. It reads the camera fader without changing the volume.

For a fresh matched pair, run `iron.ts stocked-standard PARENT_ID` twice from the same stock dawn with the same build and shader. Set `WILDFIRE_WARDEN_PAIR=plain` for one run and `WILDFIRE_WARDEN_PAIR=primed` for the other. Leave both foam and haze overrides unset. Both arms run at normal speed through fire age 100 with the same checkpoints. The primed station receives one finished cartridge. Neither arm takes the extra equipment saves or foam screenshot. Run `primer.py` as above, primed first. The check compares the loaded worker's position, native walk destination, approach and duty time at step 600, three steps after ignition, as well as the opening hit. Keep the regular step 607 save for the field check. Both arms must have an unbroken trace through age 100. A matched checkpoint cannot prove identical movement on every tick. The replay measures the observed shot schedules.

Plain water may require a sixth spray when the first oak catches again. Verify both hits on the first oak against the burning and newly wet cells. The station must run out, fetch five water and issue a sixth tank. Both stations must have five water again at dawn. The four-tank replay keeps the first four plain deliveries even when the full schedule includes a refill.

Set `WILDFIRE_QA_PACKAGE` for both arms to test the same extracted kit. The season observer compiles against its two assemblies. The archive check compares every player file against the local kit receipt and allows only the extra observer. Omit the variable in both arms for a development comparison. Physical positions just before the opening foam and water impacts are reported separately from the station access. The transient Retargeting label can disappear between frames, so count the committed sprays and verify the loaded worker between them.

For the archived [one-cartridge comparison](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-15--what-does-one-foam-cartridge-buy), use the day 216 grove pair that ignites five oaks at 597. Supply the run with one cartridge first, then the plain-water run with the temporary Warden haze. Match the Warden, field, weather, first target and oak identities. Check the water draw and wet impacts before replay. Each hot field must match through step 697 wherever sampled. The only permitted gap is step 638. The plain worker saw extra smoke on the approach, so compare fixed impacts only. Check the complete simulated air and fire fields again at step 607. A third schedule drops the fifth plain trip. A fourth drops only the primed follow-up and holds the other four hits fixed. Each reduced schedule must first diverge on the recorded seed at its omitted shot.

### The next working day

Use `bun scripts/qa/season/play.ts aftermath QA-Wildfire-<completed-volunteers-id>` on a default-speed district trial. Keep the same compute bundle. The launcher checks the parent trial and copies its first dawn. The observer reloads that copy and waits for the next dawn without changing participation or fire time. The audit compares the loaded field, transport, damage records, dead resource identities, colony counts and each Fire Bell intake’s location and ownership record with the parent save. It checks every dispatch and reports subsequent changes separately. Tree deaths need both a native fire receipt and a corresponding change in the save. A dead tree may still have wood.

New district runs also record a private census of the native cutting yield at load and at dawn. The district comparison checks each census against the corresponding tree identities. It reports current logs on the same trees with confirmed fire deaths separately from other damaged trees. A disabled sapling has no usable logs even if its blueprint declares a mature yield. A native standing yield does not prove that a worker can reach, cut or deliver it. Keep these files with the disposable trial.

### Iron Teeth in drought

Run `bun scripts/qa/season/iron.ts start` with the private compute bundle and the pinned local Iron Teeth autosave available. Then use `WildfireVerifyProjection=true bun scripts/qa/season/iron.ts resume QA-Wildfire-<completed-start-id>` to check the first dawn through a fresh launch and compare reused projections against full capture. Both runs use the private threefold travel window. The observer neither starts a fire nor issues worker orders.

For offline verification run `python3 -B scripts/qa/season/iron.py START_FOLDER`, then `python3 -B scripts/qa/season/iron.py RESTART_FOLDER START_FOLDER`. The checks follow three breeding pods, a shared path, a covered tank and a platform, and compare the complete Wildfire snapshot at reload. The fixture requires workers to leave scrap after taking the last logs. A different hauling order can make that check inconclusive. Inspect the final goods before diagnosing a regression. Keep all saves, logs and probe archives private.

### Stacked terrain and the Warden

Use `bun scripts/qa/season/iron.ts MODE QA-Wildfire-<completed-start-id>` with the pinned Iron Teeth start and matching compute bundle. Each incident mode copies a dawn, changes only the WF2 fire tick and verifies all archive members. It reaches the seed’s first passing drought roll on update 250. Earlier opportunities were skipped. No particular source or weather is forced.

- `fire` uses the first dawn. `dry` uses the next dawn. Both keep existing workplaces.
- `station` uses the later dawn. On the disposable copy it trades exactly nine kohlrabi for a finished empty Warden station with very high workplace priority. No worker assignment, free water or route override. `standard` repeats that setup with the normal fire clock.
- `return` takes the completed **station** ID instead. It reloads the step 4010 save with one Warden returning from the oak. It leaves the workplace and charge untouched.

Compare the two slow runs with `python3 -B scripts/qa/season/ironfire.py compare DRY_FOLDER STATION_FOLDER START_FOLDER/end.timber`. For normal speed use `python3 -B scripts/qa/season/ironfire.py audit STANDARD_FOLDER START_FOLDER/end.timber`. The observer must see the ignition window and every checkpoint. Normal speed may process multiple steps per render, so the audit reports missing samples separately from dispatches. To verify the return use `python3 -B scripts/qa/season/restock.py audit RETURN_FOLDER STATION_FOLDER`. These are private fixtures. Only share reviewed game crops and aggregate readings.

For the day 216 pine comparison, pair `aligned` with `standard` at the original station, or `near` with `near-standard` at the field edge. The two slower modes group three seconds of passive drying per step. The original `station` mode retains the historical drying schedule for the oak test. The field approach replaces a ruin and three extra kohlrabi with three platforms and six paths before placing the empty station. No trees are cleared. The observer reads a separate instance of the real station fragment on status transitions without selecting a building.

Run `python3 -B scripts/qa/season/pine.py START_FOLDER/end.timber SLOW_FOLDER NORMAL_FOLDER` for each layout. Both saves must show the same packed and transport fields at ignition, with matching opportunity counters, the same pine and a stocked station. The check uses native burn transitions for duration and reports water applications and remaining fuel separately. Different layouts change the material field, so compare the clocks within each layout.

### Five oaks beside the path

Use the same private day 216 parent as the pine study. With `iron.ts`, pair `grove-standard` and `stocked-standard` for the normal fire clock or `grove` and `stocked` for the matched slow experiment. The slow `grove-control` omits the station. The copies postpone the next native wind draw to day 217.25. Normal cadence uses three times the source fire tick to match elapsed time. The observer accepts the five-oak plan through the native mod service at the last fire step before update 125. The mod checks the preview, queues the orders and revalidates them on dispatch. The observer never commands the worker or grants inventory.

Time each spray by the fire step that committed it. In a packaged run, the two field samples around the receipt must be consecutive and the dispatch must appear in the player trace. The station panel can update a step later. Use it to check the number of plain water deliveries.

Stocked runs select the station and set the live panel slider to five before the first delivery. Check `reserve.png` and the saved target against actual stock. Run `python3 -B scripts/qa/season/grove.py audit FOLDER START_FOLDER/end.timber`. For a second-trip replay pass `reload` and the completed stocked slow trial ID to iron.ts. It requires the step 209 save with one charge carried and three at the station. Verify offline with `python3 -B scripts/qa/season/grove.py reload RELOAD_FOLDER STOCKED_FOLDER`. This save reopens at update 174 of the day instead of 175. The foam and smoke trials can also reopen one native update early. Check the calendar, drought, water stocks, population, fire clock, seed and fields at load. Use the reopened native clock to predict the number of dispatches to dawn. See the [settlement results](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#five-oaks-and-the-station-reserve).

### Five oaks with contaminated fuel

Set `WILDFIRE_QA_PACKAGE` to the extracted Wildfire folder to check a standard-clock burn with the shipped assemblies and bundles. Supply `WILDFIRE_GROVE_SHADER_SHA256` when the parent used a different compute bundle. The tainted and reversed trials compare the dialog’s uncovered count to distances from the five oaks to open Warden Stations. Unset the package for the slower development clock.

Pair `stocked-standard` and `tainted-standard` against the same day 216 parent. The second copy sets the three fuel layers of each test oak to `TaintedSource`. Native soil, water, smoke and ash are untouched at the start. Check the contaminated fuel warning and the actual smoke contamination band at all five ignition cells. Dense clean smoke can trigger the same worker response. Older trials with `tainted-oaks` set to `5` keep their original imported soil grade. The live soil sweep may clear that grade before ignition, so the same emission check applies. To compare a rebuilt shader on this pinned start, supply both `WILDFIRE_QA_COMPUTE` and `WILDFIRE_GROVE_SHADER_SHA256` with the expected Mac bundle digest. Only fresh five-charge burn comparisons allow an override. A mid-fire reload still requires the original bundle.

For the [cleanup comparison](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#cleanup-before-the-water-returns), use a completed five-charge tainted oak trial with mixed ash at dawn. Keep the same compute bundle throughout. The last two runs use the first cleanup trial as their parent.

```sh
WildfireStageTrace=true bun scripts/qa/season/ash.ts TAINTED_TRIAL_ID cleanup
WildfireStageTrace=true bun scripts/qa/season/ash.ts TAINTED_TRIAL_ID cleanup-control
WildfireStageTrace=true bun scripts/qa/season/ash.ts CLEANUP_TRIAL_ID cleanup-return
WildfireStageTrace=true bun scripts/qa/season/ash.ts CLEANUP_TRIAL_ID cleanup-range
```

Run the paired audit with `python3 -B scripts/qa/season/cleanup.py compare CLEANUP_FOLDER CONTROL_FOLDER`. It compares native soil and water contamination from identical opening saves. The first two day-long runs change only the existing flag priority. The audit reconciles the opening ash against worker receipts, actual water doses and the final saved field. The reload checks the carrier, reservation, grade and flag stock across the first delivery. The range run continues from the first day's closing save with the same priority. It checks the exact sites remaining outside the 16-tile radius even with room in the bin. Stage tracing records positive transactions only for the ash balance. Omit it from performance comparisons.

Run `python3 -B scripts/qa/season/plume.py CLEAN_FOLDER POLLUTED_FOLDER START_FOLDER/end.timber`. This verifies the exact material changes, both dispatch histories and the matching shader. Compare saved field amounts separately from contamination. Pay attention to the first change in the Warden’s route or timing. Subsequent differences can include choices made by workers in response to hazards. Native field differences count array entries, which can include multiple layers.

### Reversing the wind in the burn dialog

Use the separate day 216 dawn pinned as `STOCK_DAWN` in `grove.py`. It comes from a fresh import with clean log stock at the two lumberjack flags. Run `iron.ts tainted-standard PARENT_ID` and `iron.ts reversed-standard PARENT_ID` with the same binaries. Both trials pause at step 596, capture the live confirmation and invoke its confirm action. Only the second changes the signs of the two native wind components. For the December 13 comparison the private bundle directory was supplied through `WILDFIRE_QA_COMPUTE` with `WILDFIRE_GROVE_SHADER_SHA256=6e0ec032405018602b0f83981624fc5b8ae66a487777b7d6ce6c897d5746b9ea`.

Run `python3 -B scripts/qa/season/windshift.py FARM_FOLDER FOREST_FOLDER DAWN_FOLDER/end.timber`. The audit checks the dialog text, reconstructs the ten-tile census independently from the ignition save and follows those same plants at +40, +100 and +200. These species, positions and checkpoint times belong to this fixture. Keep the saves and logs private.

To replay a Warden stuck spraying one oak, use a tainted grove with two consecutive hits on the last oak and a third trip underway at step 637. Run `WildfireStageTrace=true bun scripts/qa/season/iron.ts relit-standard PARENT_ID` with the original compute bundle and no digest override. For paired builds, run `python3 -B scripts/qa/season/relit.py compare CONTROL_FOLDER REPLAY_FOLDER PARENT_FOLDER`. This checks the identical starting copy, matching early observations, the first spray, re-ignition, a decision to try the adjacent oak and the next paid spray. A control that never repeats the shot cannot verify this case.

For the Warden regression, compare the original farm-facing trial with a fresh `tainted-standard` run on the same dawn and shader. Use `python3 -B scripts/qa/season/approach.py ORIGINAL_FOLDER REPLAY_FOLDER DAWN_FOLDER/end.timber`. The observer records physical position, requested approach and navigation access during preparation. The check requires a water receipt for both entrance offsets observed in the original. This is a fixture-specific replay and needs both old interruptions to reproduce the comparison.

### A keeper with no brigade

With `WILDFIRE_QA_BRANCH=experimental`, `WILDFIRE_QA_PACKAGE` pointing to the extracted Mac player build and `WILDFIRE_GROVE_SHADER_SHA256` pinned to its compute bundle, run `bun scripts/qa/season/bell-review.ts STANDBY_ID`. Use the archived day 80 standby trial with the original pine already burning.

Before opening the burn review, the observer visits the bell through
**Check posts**, then allows a staffed pump to volunteer and enables
tank backup. **On watch** should select the same bell. Each visit starts
with no selection and checks the post in the camera viewport.

On a paused copy, review a second tree while all workplaces are protected. Cancel and allow brigade duty at the forester. Open a fresh review. The observer withdraws that permission just before confirming. Check the saved order queue before accepting another review. Only this last confirmation should queue a spark. Inspect the alert for the new flame and check that the keeper stayed at the bell throughout.

### Does the brigade have workers?

Run `bun scripts/qa/season/bell-review.ts STANDBY_ID staff` on the same
paused copy. The forester has no employees. Permitting brigade duty there
should warn of missing staff. Move permission to the water pump with
one assigned adult. The warning should clear. Pause the pump while the
review is open and confirm. Check the saved queue before reviewing again.

On Mac 0.1.0.49 both reviews were identical and the paused pump still
counted for the confirmed order. The revised build left the queue empty.
The next review warned about missing staff. Confirming that warning lit
the birch and the fire alert also called for staff. The same keeper stayed
at the bell throughout.

### Can the brigade fill a bucket?

Run `bun scripts/qa/season/bell-review.ts STANDBY_ID water` on the same
paused settlement. First allow only the lumberjack outside the bell’s
16-tile range. Switch permission to the nearer pump before confirming.
The distance warning should clear and the stale order must leave the queue
empty. The bell has space for returns. The only nearby pickups are tanks. The observer
switches tank backup off during the first pump review and back on during
the second. Only the middle pump review should warn about water. Neither
stale confirmation should queue a spark. Accept the last review without
changing permission and check that the birch catches on the next step.

### Where can an unused bucket go?

Run `bun scripts/qa/season/bell-review.ts STANDBY_ID storage` with the
same package and parent. The staffed water pump permits brigade duty throughout.
While the first review is open, the observer moves three existing water
from the least full tank into the bell on the paused copy. With no more
room at the bell, clear all four Water filters and confirm the review. No order should be queued. Reopen the same review four times.

| Tank settings | Warn about unused buckets |
| --- | --- |
| No filter, backup off | Yes |
| No filter, drinking water backup permitted | No |
| Only a full tank accepts Water, backup off | No |
| Clear that last filter again, backup off | Yes |

Confirm the final review. The birch should catch and the fire alert
should identify the storage problem. All paused saves should agree
on the same keeper, fire field, clock and 111 stored water across tanks and bell.

On Mac Experimental 1.1.2.9 the previous build queued the stale order.
The native tank still listed Water as a possible input even after the
filter was cleared. Checking its current limit fixed the burn review,
the fire warning and admission of a shore trip. Package `c654b067cf0c`
passed the storage replay. The native bucket test separately clears the
filter while an offer is pending and checks that nobody starts the trip.

### The end of a Warden shift

Set `WILDFIRE_QA_BRANCH=experimental` and `WILDFIRE_QA_PACKAGE` to the extracted Mac player build. Use the private Iron Teeth archive containing the pinned day 216 `fire-797.timber`. Run `bun scripts/qa/season/warden-shift.ts ARCHIVED_TRIAL MODE` once per mode. The launcher stages a new copy each time.

- `watch` opens and cancels the same oak review before and after the shift. The opening save has an assigned Warden away from the station. Check the mounted panel and burn review against the worker’s saved building. At shift end the off-duty warning should replace the travel warning. Verify the five water and clock. Pin `WILDFIRE_GROVE_SHADER_SHA256` when comparing a newer package to the original save.
- `late` and `late-empty` review and light the oak 26 fire steps into the same shift trial. Pin the player compute bundle for both. The second copy withholds the five water after recording the staffed watch. Run `python3 -B scripts/qa/season/warden-shift.py compare STOCKED_FOLDER EMPTY_FOLDER SOURCE/fire-797.timber` to check both player packages, clock, worker, position and starting field. Check that the first difference in the active field coincides with the paid spray, and that the empty station receives its delivery only after closing.
- `posts` adds the Fire risk controls to the `empty` trial. While paused, visit the stocked station through **On watch**. Withhold its five water and use **Check posts** to return to it. Both buttons must center the station within 5% of the viewport center. Check the empty panel and continue through the normal oak fire.
- `day` confirms the review while the Warden is on shift. Pin the package compute bundle with `WILDFIRE_GROVE_SHADER_SHA256` for both `day` and `empty`. Check the pack transfer and paid spray at the selected oak.
- `late-extra` repeats `late-empty` and changes the settlement workday from 16 to 17 hours at fire age 3 through the native working hours manager. Pin the same player bundle. Run the late comparison above with `late-extra` first and `late-empty` second. Check the workday in both final saves, equal delivery times and the first field difference on the spray between the two closing times.
- `late-reopen` makes the same workday change at fire age 12, six steps after the Warden goes off duty. Use the same pinned bundle and compare against `late-empty`. Require the station to show the off-duty Warden with five water already delivered before changing the hours. Follow the same worker through the second closing time. If a trip starts, check the pack and paid spray even if the Warden finishes after hours. If the Warden stays idle, the five water and the active fire fields must match the control.
- `empty` repeats `day` after withholding the five stored water on a paused, disposable copy. Check the same crew and field, empty station and pack, warnings at the station, review and alarm, then district delivery and a paid spray. The observer adds no goods and issues no worker orders. Run the same `compare` command as for the late shift, with `day` first and `empty` second. Both Wardens must spray before closing. Check that the clock, starting task and position match, and the first active field difference occurs at the earlier spray.
- `tank` runs the same supply interruption as `empty` and follows the selected Warden to the fire, back to the station and out of the gear. Pin the extracted package with `WILDFIRE_GROVE_SHADER_SHA256`. Compare the three `tank-*.png` captures and the live stock changes. The 0.1.0.35 panel showed empty cargo through all three stages. With the new panel, expect one spray, an empty tank, then ordinary cargo. This case uses water alone.
- `idle` keeps the daytime clock running until the renderer suspends. For a new package, set `WILDFIRE_GROVE_SHADER_SHA256` to the verified package compute bundle digest. Continuation trials still require the parent shader. Verify no heat, flame or plume throughout the wait. Landed ash can decrease. Pausing freezes the shader clock and saving invalidates the settled read, so take no intermediate save. At the second fire step, read the flame draw count once and require visible instances. This synchronizing read is private to the observer. Exclude the trial from timing comparisons. In the 0.1.0.12 trial the renderer suspended after 26 steps. The GPU reported one flame instance two steps after confirmation. The Warden loaded one unit at step 3 and extinguished the oak at step 9, after the shift ended. The field was still out at step 60.
- `standby` allows 12 normal fire steps before lighting the oak. Inspect the worker's saved behavior and position, check the same worker and five water, then follow the paid spray and compare when the base goes out. A call accepted before the shift ends can finish after hours.
- `resume` uses the archived standby trial with the pinned `before-alarm.timber` as its parent. Require the same worker waiting inside the same station, unchanged fire and air, then the same payment checks. Check the load and discharge separately from any refill before shift end. On the same packaged build the active field records, water transfers, final clock and fire and air planes must match uninterrupted play.
- In `day` and `night`, hide level 16 before ignition. Check the text of the notification under the pointer, click it, lower the view again and click **Show fire**. Both clicks must uncover the burning oak. Check `revealed.png` for the flame at the center of the screen. An alert delivery log alone cannot show whether another message replaced the warning.
- `night` waits for the worker’s own working hours to end, then confirms the second review. Pin the player compute bundle as for `day`. Check that the review and fire warning both identify an off-duty Warden and no sortie starts.

Both ignitions run for 60 fire steps. Compare the total sprays, burning cells and fuel left at the oak. The two times of day have different ignition ticks and the settlement keeps changing. This checks dispatch and warnings. Isolating the effect of a single spray requires a separate experiment.

For builds with the narrow gap warning, the audit also follows touching fuel from the oak in each paused save. It checks both the linked tile count and the distinct tiles with fuel across a one-tile gap against the actual dialog.

With the watch-aware fire warnings, each ignition also has to send one warning focused on the reviewed oak at its first burning step. The daytime alert must name the Warden on duty. The nighttime alert must say that nobody is on watch. Both messages describe the same in-range location.

#### Scavenging while the Warden responds

A private observer extended the day 216 `tank` trial on Mac Experimental
0.1.0.66. The change under test lets a standing ruin keep its material
layout when only the remaining scrap amount changes. Emptying the column
must still remove its owner.

On separate paused copies, leave the existing staff and jobs alone.
Make room at the full Scavenger Flag before the first tick. In the first
copy take six scrap out of storage and leave the last unit at (47, 64, 16).
In the second, move fourteen from the flag back to that column by restoring
its original native yield of fifteen. Both runs still withhold the five
station water from the ordinary supply trial. Make no stock or yield
changes from the observer after starting the clock.

In each run the Warden sprayed at step 20 and the scavenger took one
scrap at step 36. Save on the first frame after the yield decrease,
when the worker is carrying one scrap and has a matching capacity
reservation at the flag. Continue to step 60 and replay the same interval
from the pickup save without a second ignition.

| Initial yield | Final yield | Flag at pickup | Flag after delivery |
| ---: | ---: | ---: | ---: |
| 1 | Column gone | 14 | 15 |
| 15 | 14 | 6 | 7 |

Both reloads matched all 24 remaining active field records, final clock,
damage ledger and owned grid, including slot and owner assignments.
Compare the grid against its uninterrupted counterpart at each checkpoint.
At pickup the native column can already be gone while the last completed
fire step still names it. Check removal after the next reconciliation.
Check the specific cargo and reservation on reload and count scrap on
delivery. The worker can already be carrying another good by the end.
These are gameplay checks. The player kit does not report layout reuse.

### Two fires in one workday

Use the clean `STOCK_DAWN` parent with `bun scripts/qa/season/iron.ts two-standard PARENT_ID` and then `five-standard` against that same parent. Supply the same Mac bundle and its SHA-256 as in the wind comparison. The private observer splits the five oaks into two orders 40 normal fire steps apart. It sets the reserve from the station panel. The rest of the day runs through the native scheduler. Run `python3 -B scripts/qa/season/repeat.py compare TWO_FOLDER FIVE_FOLDER PARENT_FOLDER/end.timber` to check the source, bundle, dispatches, both plans, first ignition fields, trace at saves, water applications and refills. This fixture requires a clear step before each order and one committed spray per oak.

If the two-unit Warden is fetching two units at the second ignition and the station is empty, run `bun scripts/qa/season/iron.ts refill-standard TWO_ID` with that same bundle and no hash override. Verify with `python3 -B scripts/qa/season/repeat.py reload RELOAD_FOLDER TWO_FOLDER`. The worker must retain both reservations. Review `delivery.png` for the selected station, warning, incoming count and stock. An empty inventory may be omitted by native serialization. Keep the trial directory private.

The [delivery check](station_supplies.py) follows both ends of each trip.
Before pickup, the worker needs empty hands and a fixed stock claim backed
by the source inventory. After pickup, the reserved space must match the
load on that worker. Any remaining claim on the source fails the check.

For the [day 217 smoke crossing](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-21--foam-on-the-near-side-of-the-smoke),
use `python3 -B scripts/qa/season/station_supplies.py haulers TRIAL [RESUME]`
or replace `haulers` with `warden` for a paused Hauling Post. Use the
private step-five fallback recordings. The older .155 control booked
both goods later. The optional continuation must start from the exact
`moving.timber` with the same package. The check follows the four foam
cartridges at the depot, then 11 water in transit with a hauler or
seven with the same Warden, through final delivery. The three saves
establish carrier, stock and reservation state at the checkpoints.
Use the observer trace to compare route safety and arrival times.

### When the bell rings twice

Use the pinned burning district from the bank comparison. Set `WildfireTripTiming=true`, `WILDFIRE_HOLD_WIND=1`, `WILDFIRE_DISTRICT_POND=path` and the same private compute bundle. Run `bun scripts/qa/season/incident.ts volunteers STANDBY_ID` on a fresh copy each time.

- Leave both bell variables unset for the single-fire control. Run `python3 -B scripts/qa/season/recall.py CONTROL_FOLDER` afterward.
- Set `WILDFIRE_BELL_REPEAT=2` or `40` for early or late recall. This schedules one planned burn on a second dead pine after the first clear field. Use the fixed tree at (35, 20, 4) for both arms. The older tree at (34, 22, 4) can stay wet from the first response. Keep the original site for archived GPU bucket replays only. Inspect the bell panel and the captured frame if all three volunteers are returning.
- For the tank comparison only, use `WILDFIRE_BELL_REPEAT=2 WILDFIRE_BELL_SPACE=1`. Just after the step 40 save the observer spends ten unreserved units in each of four small tanks. This is a private demand experiment. It changes stock as well as capacity.

Run `python3 -B scripts/qa/season/recall.py compare EARLY_FOLDER LATE_FOLDER SPARE_FOLDER`. The last line contains aggregate counts for the field study. Before comparing outcomes, read the differences at load, second ignition and the pre-debit checkpoint. Check trip starts against the pickup, application and return records. Check the worker's saved workplace behavior separately from employment. Neither measures productivity.

### Isolated bucket timing and placement

Choose a completed early call on the paced path-pond district whose first second-fire pour reached the ignition pine. Start from the private copy at that second ignition. Set `WildfireTripTiming=true` and point `WILDFIRE_QA_COMPUTE` at the original bundle. Run `bun scripts/qa/season/bucket.ts EARLY_ID`. For the second run change the bundle and set `WILDFIRE_BUCKET_SHADER` to its exact SHA-256. The launcher checks the parent probe, save copy and shader. It opens a paused copy in Timberborn. Each run writes about 270 MiB in its private trial directory for a first response on step ten.

The observer decodes the complete field from the parent and clones the production compute shader for each schedule. The simulator gets the settlement wind and no further host changes. The original schedule skips a target if it is no longer lit. The nearby search permits two horizontal tiles and one level of vertical offset from the original destination. The unrestricted search considers all flames. Both prefer unvisited columns, more remaining fuel, lower heat, then shorter distance to the recorded destination. Neither tests pathfinding or a worker’s physical reach. The timing sweep sends one bucket to the same ignition cell with no subsequent pours.

Run `python3 -B scripts/qa/season/bucket.py compare EARLY_FOLDER ORIGINAL_FOLDER ALTERNATE_FOLDER`. The original schedule must reproduce every packed cell through step 121 except for moisture readings at cold sites. The check rejects heat or fire at any of those sites in either set of replays. It also checks the copy, schedule, dose count for single pours, target state and local redirect bounds. Use the final JSON line as a local file with `python3 -B scripts/qa/season/bucket_map.py ORIGINAL_FOLDER ALTERNATE_FOLDER SUMMARY_FILE` for the ten-step hill map. It exports fuel presence and flame intervals deduplicated by horizontal tile. Keep trial folders and raw inputs private.

### Full tanks on watch

Use the [warehouse bank test](#warehouse-water-supply) to check a crew working with full tanks. The older `python3 -B scripts/qa/season/recall.py watch LATE_FOLDER` is for archived runs where a full tank prevented departures. That comparison requires the first fire to clear at step 20 and all four tanks to be full at steps 40 and 60. Use the ordinary `recall.py LATE_FOLDER` audit for a new second fire. It follows the observed first clearance rather than assuming a fixed start time.

### Follow the first carrier over the pile

Add `WILDFIRE_HILL_BRIDGE=1` to a paced, held-wind, path-pond volunteer trial with `WILDFIRE_BELL_REPEAT=2`. The observer clears four carrots and places finished native paths, platforms, stairs and a suspension bridge. It records crossings over the pile at deck height. Run `python3 -B scripts/qa/season/bridge.py BRIDGE_FOLDER` to match the first carrier on each call to that trip’s crossing. For a comparison pass ROAD_FOLDER before BRIDGE_FOLDER. Both runs must use the same production assemblies, compute bundle, starting copy and tank treatment. Compare the first call directly. The second starts relative to clearance and may differ in time, heat and worker positions.

For one fire, omit `WILDFIRE_BELL_REPEAT` in both runs. Use `python3 -B scripts/qa/season/bridge.py ROAD_FOLDER BRIDGE_FOLDER` to compare the same start and check 144 samples at deck and head height against the intermediate saves. Review the printed heat and smoke hazards before drawing conclusions about route safety.

### Separate bell coverage from volunteer routes

Add `WILDFIRE_BELL_HAZE=1` to the **single** fire bridge run. A private reader adds dense smoke to the observed field around the first fire during steps 1–3 and at the bell entrance during steps 1–9. The GPU state stays untouched. Use `python3 -B scripts/qa/season/bell_haze.py BEFORE_FOLDER AFTER_FOLDER` with the previous and revised English panels. The original crew waits for the door to clear at step 10. The revised crew must wait through step 3, depart at step 4 and deliver before the door clears. This check depends on native work timing in the day 80 copy. Inspect other timings before treating a difference as a regression.

### Follow a seedling to maturity

Use the archived day 219 Iron Teeth dawn with the same private compute bundle. Run `bun scripts/qa/season/crop.ts PARENT_ID harvest` and repeat with `harvest-control`. Each audit tracks the same plant for three full days, including the first observed mature frame and a removal checkpoint if it disappears. A ripe plant still standing at dawn is a valid outcome. Run `python3 -B scripts/qa/season/crop.py compare MARKED_FOLDER CONTROL_FOLDER` after both individual audits. The timestamp records the observed frame at 3×. It measures time to maturity, not delivered food.

### Check the fertilizer brush while paused

Use `bun scripts/qa/season/crop.ts PARENT_ID brush` on the day 219 parent. The observer supplies two growing plants, one mature plant, a repeated plant and a gatherer flag to the native tool callbacks. It checks the first and repeated selections and then exercises removal twice. Inspect the four pictures for the preview and notifications. This bypasses pointer picking and the alternate input binding.

### Follow food through the farms and warehouses

With the day 219 parent, run `bun scripts/qa/season/crop.ts PARENT_ID food` and repeat with `food-control` using the same build. These cover four days, including the day after the original harvest comparison. Run `python3 -B scripts/qa/season/crop.py compare FOOD_FOLDER FOOD_CONTROL_FOLDER` on the private archives. The last line contains dawn counts and a small plot map. Each digit gives the first dawn without that original plant. Zero means still present at the end. F marks a farmhouse. Use `python3 -B scripts/qa/season/test_food.py` for the small accounting checks.

Track production, direct consumption at farms, pickups, warehouse deliveries and warehouse consumption separately. At a snapshot, pickups minus deliveries are still in transit. The auditor checks the native stock after every change and matches the saved inventories. This fixture starts with no kohlrabi in transit and no farm stock. If a new transfer route appears, investigate its source before counting it as a delivery. A missing plant alone cannot establish warehouse output.

### Four plots by the Iron Teeth farmhouses

From the day 219 parent used for food, run `bun scripts/qa/season/crop.ts PARENT_ID plots` and repeat with `plots-control`. For a fresh pair using another compute build, set `WILDFIRE_GROVE_SHADER_SHA256` to its digest for both runs. The original input stays pinned. Compare with `python3 -B scripts/qa/season/plots.py compare MARKED_FOLDER CONTROL_FOLDER`. Keep the game language set to English for the panel checks.

The observer selects a farm and watches the four original kohlrabi immediately beside it over two days. The first copy gets four ordinary one-unit orders. Both start with one unit at the flag. The audit follows ash at each change in plant stage or soil strength and reconciles the recorded state to the saves. Ash can leave a cell after harvest, so the last dawn alone cannot prove delivery. The food ledger counts both farms. Removal time is the first observed absence of each original plant, not a receipt at a particular farmhouse.

### Sowing a marked field

Use the archived Iron Teeth inputs pinned in `crop.ts`. Set `WILDFIRE_QA_BRANCH=experimental`, `WILDFIRE_QA_PACKAGE` and `WILDFIRE_GROVE_SHADER_SHA256`. Run each separately on the same package.

- `bun scripts/qa/season/crop.ts DAWN_ID sowing` starts from the end of the two-day four-plot trial. At dawn on day 221, the observer marks three of four empty kohlrabi plots and saves when a farmer picks up ash.
- `bun scripts/qa/season/crop.ts DELIVERY_ID sowing-resume` uses the archived .193 pickup checkpoint. It leaves the marks alone and checks the farmer, satchel and destination across reload.
- `bun scripts/qa/season/crop.ts DELIVERY_ID sowing-repaint` removes and replaces that farmer’s mark while paused. Save again before unpausing. The old job must now name cell `-1`. This colony has no warehouse accepting ash. Three steps later the farmer should be harvesting with the dose still in the satchel. By the end it should be empty.
- `bun scripts/qa/season/crop.ts CANCELLED_ID sowing-cancelled` uses the pinned `marked.timber` saved while paused after the mark was replaced. Leave the marks alone this time. The same farmer must still have destination `-1` at both paused checkpoints and carry one dose into a different planting job three steps later. The observer numbers that farmer zero and follows each satchel through native stock changes. The first planting and soil dose on that bed can appear together only if the worker spent the saved unit on an existing plant. Another farmer must pick up a new dose for the replacement mark.

For 60 fire steps, let Timberborn choose every planting job. Look for both a dose before planting and a later visit to an existing plant. With no cancellation, the first carrier must treat the saved seedbed before planting. The unmarked plot gets planted without ash. Compare the printed transitions by absolute step. The audit counts ash across the field, stock and workers. It checks that the delivery and the job after cancellation belong to the same farmer. The native planting plan must cover all four beds even when fertilizer orders change.

The final save must show one clean unit of worked soil on each treated plot and none on the control. Loose ash gives the same growth bonus but can be gathered. The observer checks all four plots together and logs only changes. Each dose must have settled after the preceding observed step and by the first reading that shows it. Keep the source saves private.

### Warehouse closes during a fertilizer return

Use the archived day 220 Iron Teeth `returning.timber` from cancelling the fourth plot with a dose already in the farmer's satchel. The farmer has reserved one space in the empty Medium Warehouse. Set `WILDFIRE_QA_BRANCH=experimental`, `WILDFIRE_QA_PACKAGE` and `WILDFIRE_GROVE_SHADER_SHA256`. Run `bun scripts/qa/season/crop.ts PARENT_ID satchel-return`.

The observer clears the warehouse filter before unpausing and restores it after 12 field updates. Check that the same farmer owns the return walk and its one fixed, non-consuming storage reservation. While the warehouse is closed, the farmer must release that booking and reserve output for a two-kohlrabi harvest. After reopening, the farmer books storage again and delivers one dose. The three treated plots stay treated and the cancelled plot stays bare of ash. A gatherer can pick up ash elsewhere during this interval, so the audit balances the whole field, inventories and carried goods at each checkpoint.

Use `satchel-blocked` with the same parent to close the building as well
as its filter before the first tick. Both modes watch native capacity changes
from reopening through delivery. Expect one reservation and one release.
A cancellation followed by another reservation between saves can otherwise
leave the same inventory totals. Older filter trials without capacity events
check saved reservations only. The audit reports this limitation.

### Smoke on the way to a crop

Run `bun scripts/qa/season/crop.ts PARENT_ID route` with the same day 219 parent and compute bundle. This pauses the colony. The source is the gatherer flag access where we observed pickup. Timberborn supplies the navigation mesh and path corners. A separate empty field gets one patch of smoke at head height halfway to the kohlrabi. The probe checks light, toxic and dense smoke, then moves the smoke away. It tries pairs of waypoints on either side and checks each complete journey without resetting exposure. The Python audit verifies segment crossings from the corner files and compares the saved entities and fire state. No walker is assigned this route. The probe only tests whether a path exists.

### Follow the worker around smoke

Use the same day 219 parent with `crop.ts PARENT_ID delivery` and `crop.ts PARENT_ID detour`. Each uses an ordinary fertilizer designation. The observer copies the transport readback. Only the detour copy adds one stationary smoke cell to that observation. The GPU field, route choice, hunger, staffing, goods movement and application run normally. Run `crop.ts DETOUR_ID resume` on the archived crossing (the two pinned saves cover the old and new order formats). Compare the matching build with `python3 -B scripts/qa/season/smoke_route.py CLEAR_FOLDER DETOUR_FOLDER RESUME_FOLDER`.

The audit uses Walker’s installed corners to connect observed positions, including path refreshes. A single game tick can span multiple tiles. A straight line between consecutive frame samples is insufficient evidence. The stationary plume tests walking and recovery.

### Smoke moving onto an active delivery

Use the same day 219 source for `delivery`, `light`, `drift`, `sweep` and `barrier`. For `drift-resume` use the pinned crossing from the drift trial. The private transport observation changes once per field update. These repeatable tests isolate the routing decision from wind physics. They do not change the saved air or the compute simulation.

Run `python3 -B scripts/qa/season/smoke_route.py CLEAR DRIFT DRIFT_RESUME LIGHT SWEEP` with the five matching archives. Verify the same build, carrier, application step and plant growth. Check the colony clock separately since the fire step can span more than one settlement tick. The planner counter covers native path searches during route selection only. It is compiled exclusively for private crop trials. The barrier audit runs with the trial and verifies cargo and the pending order during the closure. Inspect the numbered order screenshots for the selected plant’s feedback.

### Standing timber in a settlement

Use the same pinned standby ID as for the soap chain. For this instrumented run, point the compute and effects overrides at the private ComputeShaders folder. Pin `WILDFIRE_GROVE_SHADER_SHA256` for the first run and leave verbose step records enabled. The observer adds no buildings, goods, forced ignition, weather or worker orders.

```sh
bun scripts/qa/season/timber.ts STANDBY_ID
bun scripts/qa/season/timber.ts BURN_ID end
```

Use `wood-1` through `wood-4` instead of `end` to reload an earlier checkpoint with partial wood. The audit compares the source and opening runtime, checks live log counts against the save and tracks losses by tree and damage tick. A fire that misses mature trees cannot establish the effect. The named remainder check targets Timberborn 1.1.2.9.

### Folktails soap and Clean Fur

Use the pinned private day 80 standby copy. Set `WILDFIRE_QA_PACKAGE` to the verified, extracted Wildfire folder. Set `WILDFIRE_GROVE_SHADER_SHA256` to the expected SHA-256 of its `ComputeShaders/wildfire_compute_mac`. Unset `WILDFIRE_QA_COMPUTE` and `WILDFIRE_QA_EFFECTS`. All four launches use the same package plus a private observer compiled against the packaged assemblies.

```sh
bun scripts/qa/season/soap.ts STANDBY_ID chain
bun scripts/qa/season/soap.ts CHAIN_ID supply
bun scripts/qa/season/soap.ts CHAIN_ID paid
bun scripts/qa/season/soap.ts SUPPLY_ID paid
```

The chain clears five pines and leaves the native drought roll enabled. It adds a crossing basin, a high-priority Fire Bell with 13 participating workplaces, finished workshops, a wheel, paths, a Shower and one sunflower seed. The observer places ten band-five ash units on four road cells near the flag. Workers must gather, press oil, haul goods and make soap while responding to the fire.

The supply replay resumes `milled.timber` without adding any goods or buildings. The gatherer still has empty hands and one place reserved at the flag. A separate worker carries ash to the Herbalist. Check that both keep their jobs, positions, elapsed times and exact reservations across the reload. If the schedule changes, check the saved jobs before attributing a missing checkpoint to a reload bug. Follow the ash into production and check that the workshop retains the badwater. Each paid replay starts during that run’s first soapy visit. Before the first tick, the observer checks the saved visitor’s soap status and bubbles. The one-bar `resume` trial checks the opposite case when soap arrived after the wash began. Verify the same resident keeps Clean Fur without spending another bar. Inspect `suds.png` locally.

For shorter instrumented checks use `mill` to start with gathered ash, `batch` to start with ash and pressed oil, or `paid` on either result. Run `bun scripts/qa/season/soap.ts STANDBY_ID` with the original standby shader for the paused registration check.

Use `soap.ts ARCHIVED_STANDBY_ID herbalist` with the player package and compute digest for a paused stock check. The observer places an Herbalist on the copy, fills the Soap recipe inventory, checks each row on hover, withdraws stock, reselects the building and switches to Antidote.

To check the entire wash, use `soap.ts ARCHIVED_STANDBY_ID visitors` with the player package and its compute digest. The observer gives the dish one bar. It checks the visible bubbles during two actual visits, the stock and the needs of both beavers.

For a visual comparison, run `soap.ts ARCHIVED_SUPPLY_ID suds` with a pinned player package, compute digest and the archived paid wash. This captures up to 44 frames at normal speed. Check the bar count, retained badwater and the visitor’s needs on exit. The visual replay uses the same paid save across versions. Use the separate `paid` mode to enforce an identical package on both sides of a reload.

The paused observer checks that the Gristmill retains both flours, the Herbalist retains antidote, the two recipes resolve, and the Shower still offers Wet Fur. A mock native effect gives one of 21 residents Clean Fur. Compare the two saves after removing that single need entry. The fire snapshot and entities must match. This proves registration and wellbeing isolation. It does not test production, safe ash processing, actual shower visits, consumption, bubbles, or balance.

For the historical single-bar experiment only, the private probe replaces the recipe with one oil and one ash. Set `WILDFIRE_QA_COMPUTE` to the current private Mac compute directory. Pin its expected digest in `WILDFIRE_GROVE_SHADER_SHA256` for the fresh run. Use the resulting trial as the parent of the restart.

```sh
WildfireStageTrace=true bun scripts/qa/season/soap.ts STANDBY_ID field
WildfireStageTrace=true bun scripts/qa/season/soap.ts FIELD_TRIAL_ID gathered
```

The first run supplies the Herbalist with one oil, sets an existing Gatherer Flag to contaminated ash, and places one band-five deposit on the adjacent path through the simulator. The restart reads the saved flag inventory and uses the same shader. It adds no goods. Both runs track the ingredient transfer, soap production, carrier, exact dish reservation, delivery and use. Delivery can fall during a shower or between visits. Older workshop and transit replays still use their private placeholder ingredient. See the [Folktails result](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#folktails-from-gatherer-flag-to-shower).

### Measure the pauses between game updates

Set `WildfireFrameTrace=true` on the guarded launcher for a short run ending at a day boundary.
The private observer buffers up to 120,000 updates and writes `frames.tsv` once at the end.
For a complete day-219 farm control, run the following command after shutdown.

```sh
python3 -B scripts/qa/season/frames.py "$trial" 1904 2365
```

Supply the opening and closing saved fire ticks for other trials. The reader requires one sample per
Unity frame, zero initial revisions, complete tick coverage and enough elapsed time for the enclosed
dispatches. Save and screenshot flags mark the interval immediately after the request. A capture may
also have later costs. GC counts indicate collections somewhere in the process. The layout comparison excludes captures
and intervals containing multiple steps, so a collection cannot be counted against two steps.
The histogram groups intervals using each threshold as an inclusive lower bound. These are wall-clock
gaps between observer updates, independent of display presentation. Keep traces, saves and logs private.

### Find the cost of a fuel map rebuild

Add `WildfireStageTrace=true` alongside `WildfireFrameTrace=true` on the farm control.
The same `frames.py` command reports median wall time for each stage in milliseconds.
It groups steps by whether the fuel map was rebuilt, dropping intervals with captures, multiple
steps or a recorded collection. The groups can contain different numbers of samples across runs.
Each median is independent. Compare totals from the dispatch timer directly.

The update means are additive within a row. On recent traces, `objects` counts the native
registry and body checks. `other_reads` includes the balance of capture and the final recheck.
The separate `flames` row uses only ticks with a positive incident sample. It overlaps the
two layout groups. Never add that row to their totals. A missing observation does not
establish that a fire was out. The flame dispatch detail is nested inside the step.
Submission measures the call to dispatch the full shader. Readback includes any wait
for queued GPU work, the delta counter, fetching the changes and converting them.
Neither timer measures kernel execution alone.

The project enables these private stage probes only for a drill without `WildfireVerifyProjection`.
That verification build runs extra plans and is unsuitable for timing. The Mac game runtime
returned zero for the managed thread allocation counter even while making new objects.
The static material summary groups updates containing one step and no capture.
It reports intervals with water changes alone, water and other handoffs together,
other handoffs alone, and steps without any handoff. The last group is split by
whether a reused layout required a fresh baseline. A water request is one unowned
cell entering or leaving liquid or switching between clean and contaminated liquid.
A request involving a native owner belongs to the other handoffs. These counts
describe planned changes. They do not measure volume, flood contact, or successful
GPU writes. Older recordings omit this summary.

Alongside elapsed time the probe reports changes in the process-wide managed heap using
`GC.GetTotalMemory(false)`. This never requests a collection. Compare the medians from
isolated steps within the same layout and native reuse group. Deltas may be negative.
They include other threads and heap accounting granularity. They cannot establish
allocation volume or the memory retained after collection. Earlier traces without
heap samples still report stage timing.

For two traced farm controls, run `python3 -B scripts/qa/season/paired_steps.py BASELINE CANDIDATE`.
It runs the farm comparison first, then keeps matching fire ticks with the same layout change
reason and one isolated step in each replay. Each difference is candidate minus baseline in
milliseconds. A negative value means that the candidate was faster. This subset helps compare
routine work and leaves out some of the longest pauses. Always check the full interval report too.

### Check the field shared by closure, ash, safety and planning

Run a complete colony trial with `WildfireVerifyProjection=true`. After the normal scenario
audit, run `python3 -B scripts/qa/season/settled.py TRIAL OPENING_TICK CLOSING_TICK`.
Add `--residents` to compare resident cells every step. With step logging enabled,
the audit also checks that every living resident received a settled reading without skips.
For a farm control the ticks are 1904 and 2365. Each plan has the previous tick number.
This build compares every plan with a fresh complete read at the end of planning.
It checks shared ash transport and both safety planes against their independent GPU
readers. A step can have no safety query or several, so the report counts distinct ticks.
A queued input, independent capture or changed parameter can force a fresh plan.

The reviewed five-oak burn slows to ordinary speed for up to four fire steps before
each later checkpoint. The observer samples after the game update. At 3× it can go
straight from 796 to 798 even when dispatch 797 completed. Keep the exact checkpoint
requirement and discard a run missing any required save. Check the printed dispatch
coverage and missing rendered samples separately.

### Smoke in the oak fire and update spacing

For a fresh day 216 tainted-standard run, use the pinned compute bundle above. Set `WILDFIRE_QA_EFFECTS` to a private directory containing a rebuilt Mac effects bundle and manifest. Check both printed digests. Enable `WildfireStageTrace=true WildfireFrameTrace=true` and leave projection comparison off. After the final checkpoint run `python3 -B scripts/qa/season/breathing.py TRIAL_DIRECTORY`. The stage-traced controller checks the same adult at first exposure, ten steps later and at dawn. It compares 600 consecutive late ticks of native worker speed and bonus with that worker’s smoke actions. The restart and earlier single-worker recordings cover 192 ticks. The auditor also reconciles each tagged worker’s recovery and checks the exact remaining dose over the last 35 clear steps. At steps 597 and 607 a nearby flame must leave the choking worker without a direct contact dose or a native Injury. A run with stage tracing alone uses `--worker-only` to omit frame timing. With both flags the audit also pairs observer intervals with flame counts. Timing comparisons need a quiet machine and the same save, observer, game speed and graphics settings. Use a separate projection verification run for `settled.py`.

Both the fresh burn and the step 607 restart reconcile [smoke dose](smoke_dose.py) across the whole colony. Use a diagnostic build with per-step exposure and dispatch counters. Start with the saved dose, count one unit for an ordinary delivery and two for toxic smoke, then subtract one per recorded decay. Count deliveries below the coughing threshold too. A cooldown adds nothing. These small trials must have zero sampling and dispatch budget skips.

Each checkpoint must retain every tracked ID and match the expected total dose, including children. Compare population only when the save and fire step share a native update. At the next dawn an extra native tick can remove a body without a fire step. A saved position can also differ from a worker’s position at sampling. Keep the individual speed and recovery checks alongside the totals. An aggregate balance alone cannot tell which resident breathed the smoke.

To follow a choking resident through reload, run `WildfireVerifyProjection=true bun scripts/qa/season/iron.ts smoke-standard TAINTED_TRIAL_NAME` with the same compute and effects bundles. Leave `WILDFIRE_GROVE_SHADER_SHA256` unset so the controller checks the parent bundle directly. This uses the step 607 checkpoint. The private watch targets the saved adult from the first native tick. The audit checks dose, cooldown, the first eligible decision, relief, five deliveries, station refill and the next dawn. Each delivery needs a fresh observation of the Warden standing at the planned spray position for that target. Navigation access can differ inside a building footprint.

For a packaged restart use the exact extracted kit that created the tainted checkpoint. Set `WILDFIRE_QA_BRANCH=experimental` and `WILDFIRE_QA_PACKAGE` to the extracted Wildfire folder, leave projection verification off and run `bun scripts/qa/season/iron.ts smoke-standard TAINTED_TRIAL_NAME`. The private observer reads the last exposure and cumulative counters at each completed step into `SMOKE_STEP`. Only the restart of a named resident enables these observations. Keep the package and diagnostic traces separate. The audit requires uninterrupted steps and independent worker readings in both cases. This test measures recovery and delivery. Use a separate capture for frame timing.

### Stationary fields

Use the same compute bundle, settlement, observer and speed on both sides of a timing comparison. After a traced run use `python3 -B scripts/qa/season/rest.py TRIAL_DIRECTORY OPENING_TICK CLOSING_TICK`. The farm window starts at 1904 and ends at 2365. The tainted oaks start at 522 and end at 982. This checks every dispatch for exactly one execution path, even when the observer misses a rendered frame. It also rejects resting steps with active incident readings or fire deltas.

Cold edits are a separate execution path. They still dispatch the input kernel and deliver its exact wetness deltas. The audit checks the published count, checks material cells against planned requests, rejects active incident readings and requires the full grid kernel to be absent on those steps in a timing run. Material steps can include wetness. The wetness step count covers only steps without a material handoff, while the delta count includes both paths.

Repeat with `WildfireVerifyProjection=true` and pass `--verify` to the audit. This build forces the full shader even on stationary predictions and repeats all native checks. Compare verification counts separately from timing. Use `frames.py` for update intervals, `farm_cost.py` for final fields on the unmarked farm and `breathing.py` for worker exposure during the oak fire.

### Smoke from construction

Run `bun scripts/qa/season/play.ts demolition` on the pinned Folktails copy. This creates two adjacent finished charges and a nearby air quality sensor through the native construction factory. Timberborn triggers the second charge. The observer takes ten checkpoints. Use `WildfireIncidentFilm=true` for pictures. The audit checks every cell for heat, flames, ash and contamination and verifies that the sensor detects the smoke and clears.

Use `bun scripts/qa/season/play.ts demolition-resume QA-Wildfire-<completed-trial-id>` to load a copy of the first smoky checkpoint with one charge still pending. The audit compares the fire field, transported material, remaining charge count and instrument reading with the uninterrupted run through the last shared step. The native save, observations and game log stay in the private trial directory.

### A smoke patch after the Warden fills up

Use the archived day 216 stock dawn with `WILDFIRE_WARDEN_HAZE=1 bun scripts/qa/season/iron.ts stocked-standard PARENT_ID`. Pin the compute build as for the other fresh grove runs. The first loaded trip must start with a clear route. For eight revisions the private observer adds dense smoke at head height on one tile near the middle of the native route. This changes the safety and incident readings only. A checkpoint during those revisions must show clear saved air there and three additional smoke units in the observation.

The grove audit requires a direct plan, a detour away from the new obstruction and a second detour on the way back. It checks the first water debit and receipt and traces the same beaver to the station against both the preceding and current hazards. The worker’s departure time and target can vary. An ordinary trip that misses the obstruction does not demonstrate a detour. Keep this opt-in probe separate from balance measurements.

### Checking filtered GPU results

Use the held-wind factory trial below with `WildfireAuditFieldDeltas=true WildfireStageTrace=true` and a compute bundle containing `SimulateChangedFields`. The private observer compares the five settled planes with fresh GPU reads at opening and after every step. The factory and Iron Teeth grove controllers record the audit request. Run the same check with `iron.ts tainted-standard` to include the Warden’s paid throws and the return to cold fields. The checker requires one `wildfire_field_updates_verified` at each tick (0–48 in the factory and 522–982 in the standard grove), at least one replay, and agreement between fire records and published deltas. With `ApplyChangedFields`, steps running both input and simulation kernels must also replay successfully. A cold material edit uses its own receipt and can report `patched=False`. Compare all seven checkpoints to the previous bundle. For timing, repeat without `WildfireAuditFieldDeltas` to remove the independent reads.

### Uninterrupted factory timing

Use `hold-live` in place of `hold` with the same parent and bundle settings. The colony runs at normal speed without creating the opening or intermediate saves. The existing safety observation supplies flame counts and peak smoke at steps 6 and 12 in a 13×13×8 region around the factories. The controller checks all 48 dispatches, the ten inventory effects and the final save. Use `factory.py compare-fire` with a held trial to compare the final clock, wind, field and damage. Neither intermediate fields nor individual worker timing are compared.

With stage timing enabled, `wildfire_field_published` counts full GPU reads inside publication and the commands waiting for the next step. This excludes reads during planning, independent verification and saves. The decoder’s `patched` flag only says a replay was attempted.

### Held-wind factory timing

For a fresh comparison with the same archived settlement, set `WILDFIRE_GROVE_SHADER_SHA256` to the exact expected compute bundle hash for `bun scripts/qa/season/factory.ts PARENT_ID hold`. Restarts always require the parent shader. Use `WildfireFrameTrace=true` with either `WildfireQuietTrace=true` or `WildfireStageTrace=true` in separate runs. Run `python3 scripts/qa/season/frames.py TRIAL_DIRECTORY 0 48` to separate capture requests, ordinary intervals and updates containing fire work. These are Unity update intervals, not display frame times.

The stage trace separates post-step work into three intervals. `settle` covers field readback or rest reuse, validation and finding hot targets. `owners` checks retained owners and builds the requested closures. `closure` covers native synchronization and any pending blast delivery. Sum all three to compare with the single closure interval in older traces. The delta counter and changed-cell readback are already part of `dispatch` and can include waiting for submitted work.

For a separate panel check set `WILDFIRE_SPARK_WATCH=1` on a fresh `hold` run. At step three the observer freezes time, selects native entities and checks nine hint states against the localized text. It temporarily removes four grilled potatoes and five loaves to make room for one batch in each workshop. It pauses and resumes the Bakery and returns the goods before advancing. The final selection checks that a partly wet lodge shows the localized dry fuel warning with no spark advice. To inspect a numbered build, supply the extracted folder in `WILDFIRE_QA_PACKAGE` and the matching compute digest in `WILDFIRE_GROVE_SHADER_SHA256`. A plain hold without the panel check still uses the development build. Check `SPARK complete` and the private `spark-*.png` captures. The observer changes employment and takes screenshots, so exclude this run from timing comparisons.

Run `python3 scripts/qa/season/factory.py compare-fire BEFORE_DIRECTORY AFTER_DIRECTORY` for two held-wind trials at the ordinary cadence. It verifies the input world independently of ZIP timestamps, reruns the inventory and smoke audit and compares the clock, wind, packed fire and transport planes and damage at seven checkpoints. Only records with both damage and hit tick zero are grouped by family, so native spawns can receive fresh IDs. This is a gameplay comparison, not a byte-for-byte save comparison.

### Wet Fur and direct contact

Set `WILDFIRE_CONTACT_WATCH=1 WildfireStageTrace=true` for the held factory trial and again for `hold-resume` from that trial. The observer selects two healthy adults with different native Wet Fur readings. On each of steps 3 through 5 it substitutes the first fueled flame for both sampled positions. That cell can change between steps. Only the input positions are substituted. Native Injury and its effects on employment are real. The audit expects the probe, the uninsulated residents in either order, then any native Injury for that step. The dry resident should incur Injury at step 4 and the wet one at 5. The restored trial starts at step 4 with both unfinished doses. The observer independently reads the actual packed field, so exclude these runs from performance comparisons.

The audit checks the interrupted doses at step 3, native save contents after injury, and no second injury during continued contact. The step 3 restart must reproduce the same two outcomes. The unmodified factory trial is a separate control for ordinary movement.

### A station closed by heat

Run `bun scripts/qa/season/warden-shift.ts PARENT closure-before` with 0.1.0.47
and `closure` with the updated player package. Use the same day 216 save
as the daytime shift check and pin the compute bundle in both runs. The
observer selects the station and heats its footprint once. It never pauses
the building, changes employment or removes water. Compare the panel with
native blocking and the independently recorded field. Watch through cooling
and the return to duty. Keep the saves, captures and logs private.

On Mac Experimental 1.1.2.9 the peak heat inside the station fell from
10 to 7, 5 and then 3. The native blocker dismissed the Warden for the
first three steps while the workplace stayed enabled. With 0.1.0.47 the
post still reported itself operational and suggested checking employment
priority. With 0.1.0.48 the panel explained the heat closure, cleared it
at step four and showed the same Warden back on watch. The station kept
five water. All 20 sampled fields matched across builds. This test added
heat directly. The separate Unity coverage check exercises persistent
damage, a blocked bell and an overlapping staffed post.

We repeated the heat trial with the downloaded 0.1.0.71 Mac package.
The panel reported closure for steps 1–3. At step 4 the station opened,
briefly showed a vacant post, then took back the same worker. The five
water stayed in storage. On a separate copy with the station emptied,
district workers supplied it by step 14. The selected Warden showed
one spray on approach, an empty tank after spraying at step 20 and
ordinary cargo again at step 24. The station held five water again
at step 31. At step 60 the oak had 13 fuel left and no flame.

### Two sprays from one Warden tank

Set `WILDFIRE_WARDEN_FOAM=1` on a fresh `iron.ts stocked-standard PARENT_ID` with the pinned shader and no artificial smoke. The private observer checks that the Grease Factory still offers Grease and adds one finished cartridge to the empty station. Normal jobs deliver the water. The fresh run and both reloads compare station stock and the loaded tank through every water shot. Foam must leave the tank full. Each empty tank must match a committed water shot on the same fire step. The fresh run also checks the first wet cell, a bubble capture and the refill at dawn. The instant between shots can be brief. Finishing a native tick to save can move the worker from retargeting to the next approach.

Set `WILDFIRE_FOAM_PANEL=1` alongside `WILDFIRE_WARDEN_FOAM=1` to select the first loaded Warden. The observer checks the same worker and hidden freight line across both commitments. The audit requires the two-spray, one-spray and empty labels in the corresponding intervals and a screenshot of each state. Leave this off for matched timing runs.

For separate continuations run `iron.ts primed-standard TRIAL_ID` and `iron.ts second-standard TRIAL_ID` with the same bundles and without the fresh trial environment variables. They use the two private saves made during the original trip. Each checks that the same Warden owns the running job at the same station. The paused reload must preserve the worker’s position, native walk, elapsed time, target and tank. Then check the remaining fires and discharges.

The observer keeps normal game speed for the first 100 fire steps after ignition or resuming a burning grove in these foam trials. It records cell changes on restart without overriding wind. For each foam or water shot the audit matches the Warden’s commitment to the completed dispatch. It requires flame and remaining fuel at the exact target one step earlier, then wetness and no flame at impact. A missing adjacent sample fails the check, even when an earlier frame showed fire. Older restarts without a cell trace need to be replayed from the original checkpoints.

Set `WILDFIRE_WARDEN_FOAM=batch` instead to test production. On the private day 216 copy this clears a strip of kohlrabi for a path, Large Power Wheel and Grease Factory. The trial places ten contaminated ash at an existing Gatherer Flag and selects the recipe. It gives no foam or water. Hiring, power, deliveries, production and station decisions belong to the settlement. The planned burn comes later at step 704 to allow time to produce and deliver the batch. This setup changes the workforce and the time of ignition, so avoid using it to claim a speedup against the single-cartridge trial.

When that production trial ends at step 982 with a single spent oak still showing flame, use `WildfireStageTrace=true WildfireAuditFieldDeltas=true bun scripts/qa/season/iron.ts burnout-standard PARENT_ID` to follow the next full day. Keep the original shader and omit the comparison hash. The [burnout check](burnout.py) requires the loaded field to match at dawn, the spent flame to disappear on the first simulation step and the staffed Warden to stay on watch. It reports when heat and smoke last appeared. The timber check compares the saved fire ledger and in-game log yields on load, then checks damage by native identity where spent oaks have been replaced. No new burn is requested.

## Oil tank debit and reload

With the extracted Mac player package and matching shader digest pinned, run
`bun scripts/qa/season/tank.ts <archived-midgame-trial>` on the same day 452
source as the midgame watch. A temporary copy replaces one full badwater tank
with one unit of sunflower oil. The observer checks the selected tank warning,
confirms the planned burn review, saves at the first debit and runs four more
fire steps. Use `bun scripts/qa/season/tank.ts <new-tank-trial> resume` with the
same package. The audit requires the original six heat inputs in the paid save,
an empty tank and matching fields, owners and clock at the end of both runs.

### Burned plant materials

Set `WILDFIRE_QA_BRANCH=experimental` and `WILDFIRE_QA_PACKAGE` to the extracted Mac build. Run `bun scripts/qa/season/plant-surfaces.ts ARCHIVED_TRIAL` with the pinned unmodified Iron Teeth Waterfalls dawn from `it-spread`. This reloads a paused copy. Compare the saved Wildfire and pine state, material slots and grove screenshots. The comparison counts separate material copies across hidden and active stages. A saved tree can have damage without losing all its timber.

The ordinary `it-spread` continuation without a station also records the slots after the dawn save. The observer reads shared materials and property blocks. Asking Unity for a writable material would create a copy during measurement.

For the Folktails factory fire use the archived day 453 checkpoint.
Run `bun scripts/qa/season/plant-surfaces.ts PARENT_ID scar-day` and
repeat with `scar-night`. These change only the clock on a disposable
copy. Use `scar` to keep dawn. The observer saves the ordinary street
with alerts, hides the interface for five camera views and restores it.
It also samples the original faction texture and a burned building's
override to check that only six timber and thatch tiles changed.
Compare builds at the same lighting with
`python3 -B scripts/qa/season/scar.py compare FIRST_DIR SECOND_DIR`.
The verifier checks the world, build, camera positions, resolution,
interface state and the package files outside the visual bundles.

### Industrial fire through dawn

Use the same pinned day 452 input as the factory timing check with an extracted player package and matching shader digest. Run `bun scripts/qa/season/factory.ts PARENT_ID day` for ordinary weather or `day-held` to postpone the next wind change to day fraction 0.75. Only the private observer supplies the initial spark. The settlement then runs at 3× until just before dawn without intermediate saves. Inspect the district images and the warning at the first flame. The check independently compares dispatch timing and the active field at dawn, requires loss of a factory by identity, and looks for at least 60 clear fire steps with ash remaining at dawn. Do not infer frame timing from this instrumented replay.

Use `paper` in place of `day` for the same settlement with the spark moved to a warehouse containing 745 paper. Both modes check the first warning on an English installation, including the camera target and absence of local coverage. A nearby building should share the previous building warning for 30 fire steps. The paper scenario checks the district even if it is still burning at dawn. It cannot pass the factory cooling check by substituting an ongoing fire.

For a weather comparison, run `paper` once and `paper-held` twice. The latter defers the next native wind change until after dawn on disposable copies. Compare each pair with `python3 -B scripts/qa/season/district_weather.py TRIAL_DIR_A TRIAL_DIR_B`. This checks the pinned input, exact player package, opening fields and dispatch times. The observer samples native wind at every completed fire step. It records active rows, so an absent cell has no flame, heat, smoke or ash but its cold material is unknown. The horizontal count merges floors and excludes flashes without fuel. Equal wind does not freeze the colony.

Run the same command with three bell configurations on the held warehouse copy.
Each finishes a high-priority bell, opens one job by reducing the five-hauler post
to four, and allows the bell to draw spare drinking water. The colony chooses
the keeper and volunteers. The observer saves the setup before ignition.

- `paper-watch` leaves brigade duty off at every workplace.
- `paper-staff` enables all 58 eligible workplaces at the same bell.
- `paper-isolated` enables the same workplaces but places the bell at a different
  entrance. Verify the panel and first alert explain the missing district link.

In both connected trials the first warning should say the fire began before
the keeper reached the bell. Check that the keeper arrives after the warning.
The disconnected trial should still explain the missing path.

For the connected pair, leave the bell selected. Compare the real panel
with district membership, entrance, operational state and heat and damage
flags. When heat reaches the bell, the keeper can lose the job without a
change in the road connection. The panel must explain the closure even if
the dispatcher's internal status now reports a vacancy. If the bell cools
and reopens, the keeper line should return. Watch the workplace counts and
actual bucket trips separately. A workplace with someone on shift may still
have no worker free to answer the call.

Use `district_weather.py` on the first two runs from the same kit. Compare
the first throw with the first change in the active field, then check peak,
cumulative and remaining burning tiles. The observer checks tank and bucket
events against both saves, including reservations. A change in total tank stock
includes ordinary settlement traffic. Only a paired debit and pickup can count
as brigade use. Keep the isolated case separate because moving the bell also
changes the fuel layout.

### Harvest during a burn

Use a pinned Experimental player kit and compute bundle as above. These
replays require private archived inputs. Use the day 452 Folktails
midgame parent for the oaks and wheat, and the day 221 Iron Teeth
`food-control` parent with `ripe.timber` for the farmers.

```sh
bun scripts/qa/season/harvest.ts "$MIDGAME" harvest-control
bun scripts/qa/season/harvest.ts "$MIDGAME" harvest-burn
bun scripts/qa/season/harvest.ts "$OAK_BURN_TRIAL" harvest-resume
bun scripts/qa/season/harvest.ts "$FOOD_CONTROL" farm-control
bun scripts/qa/season/harvest.ts "$FOOD_CONTROL" farm-burn
bun scripts/qa/season/harvest.ts "$FARM_BURN_TRIAL" farm-resume
bun scripts/qa/season/harvest.ts "$MIDGAME" grain-spark
bun scripts/qa/season/harvest.ts "$MIDGAME" grain-dry
```

Each burn invokes the production terminal actions while paused, with
workers already assigned. Kohlrabi has no fuel in this fixture. Forcing
its final damage tests the adapter alone. Pass the ID of each burn
trial to its resume command to restart from the exact post-damage
save. The audit requires one applied loss of two units per damaged
crop or one applied death and stump pair for the oak. A restart checks
the original burn receipts and rejects any repeated burn or payment to
a worker who lost the claim. Check that the worker loses both the exhausted offer and its
delivery reservation. The native offer must match a single fixed reservation
at that workplace’s output. An oak offering eight logs can have a two-log
pickup. Compare the slot to the worker’s reserved amount. A neighbor should
still collect the full amount. On a paused reload, compare the fire state,
entity identities, jobs, cargo, yields and inventories. Watering and character
poses can refresh during loading.

The wheat pair makes room for six wheat in the farmhouse and waits for
a real worker to claim a crop. Both send the same conditional spark.
Only `grain-dry` clears the cell's moisture first, in a separate
command. No damage or job is scripted. A disabled native yielder can
offer zero while retaining material. Use `IsYieldRemoved` or the
plant's disappearance for the depletion checkpoint. Follow the original
plant’s completion event and the same farmer’s hands. In the dry trial the
farmer gets no wheat and immediately reserves a different live plant for the
same farm. In the damp control the original harvest pays three wheat and
the farmer has released the claim at that checkpoint. Compare both saved
checkpoints with the fire clock and field history. Flames must reach the
dry plant between reservation and depletion. A replacement can occupy the
same tile by the time of the depletion save. Check the original plant’s
cuts, loose goods, reservation and payout through the last observation.

### Warehouse water supply

The basin variants excavate one empty ground tile beside the road. They use
the same bell, jobs, brigade permissions and held wind. Read the native
water map on step 3 because the opening save can precede the fill.

| Mode | Starting water in the large tank | Prepared basin | Tank backup |
| --- | ---: | ---: | --- |
| `paper-pond` | 1199 | 0.9 m | on |
| `paper-bank` | 1199 | 0.9 m | off |
| `paper-ready` | 1195 | 0.8 m | on |
| `paper-room` | 1159 | 0.8 m | on |
| `paper-dry` | 1159 | empty | on |

The first two supply water directly in the fixture. The next two pay four
units at the native conversion rate. The last two simulate additional
district consumption so that both start with the same stock. The hauler
with the last slot reserved keeps it. Compare `paper-dry` with `paper-room`
for the effect of a nearby bank, `paper-ready` with `paper-room` for the
effect of tank space and `paper-pond` with `paper-bank` for permission.
Use `district_weather.py` with two runs from the same package.

Use `paper-dry-survey` and `paper-room-survey` for the selected Fire Bell.
At step 3, after the water has settled, the observer submits the actual
**Find a nearby bank** button. Compare the two `district-006.png` images.
The dry trial should leave the camera in place and explain how to prepare a
bank. With water the camera should move to one of two dry neighbors of the
pond and show a blue pin. The message and marker should disappear. Check
actual worker intake visits and water receipts independently. The camera
chooses a bank near the bell, while volunteers route from their workplaces.

The full-storage regression uses `paper-bank`. Confirm actual stock of
1200 at the first departure, zero tank debits for the crew, observed
shore pickups and a matching disposition for every bucket. A filled
pond alone does not establish that a worker used it.

Use `paper-bank-markers` to select a fetching volunteer within ten tiles
of the basin. This keeps the game at 3× until a volunteer approaches
the water. Slowing down at the first assignment can change which worker
gets there in time. If the target goes out and the selected beaver brings
the water back, that trip cannot establish an empty return after a throw.
The audit checks the visible bucket at pickup, delivery and empty return
against the worker's actual model, then checks that the marker disappears.
For a pre-marker build use `paper-bank-panel` to check only the panel and rig.
The observer changes to normal speed for that trip and resumes 3× after
release. Check the four `duty-*.png` screenshots alongside the panel
text, bucket state, water ledger and application receipt for that worker.
This variant exercises a successful throw. The `brigade-panel.ts markers`
replay covers a cancelled delivery after reload. Use ordinary `paper-bank`
for timing comparisons because the panel run moves the camera.
[Check the rendered pails](../bell/README.md#check-the-actual-bucket-drawings)
from the archived frames as a separate visual comparison.

### Warehouse floodgate

With the same pinned kit and original day 452 archive, use the warehouse
`factory.ts` command above with each of these modes. All preserve
the entrance road, build the same three levees, single floodgate and Heat
Sensor, and fill a one-tile reservoir once. The default fill is 0.9 m. The
default exposed heat threshold is 6. There is no Fire Bell or manual
intervention after ignition.

- `paper-closed` leaves the output disconnected.
- `paper-gate` connects the output to lower the gate from 1 m to zero.
- `paper-sill` sets the connected height to 0.85 m instead.
- `paper-trickle`, `paper-unit` and `paper-double` use the same connected
  gate as `paper-gate` but start with 0.05, 0.2 and 0.4 m respectively.
  Check where each pulse stops and whether the first wet sample coincides
  with the end of the fire. These are test fills. No tank pays for them.

Compare pairs with `python3 -B scripts/qa/season/district_weather.py LEFT_FOLDER RIGHT_FOLDER`.
Read the water depths separately from the signal. A command alone cannot
prove a release. Compare the sensor with the exposed peak in its own
five-tile cube. Native automation can still be reading the preceding
field when the fire step completes. Record every dispatch, including
those that share a rendered frame.

For a delayed response, compare `paper-open-9`, `paper-open-12` and
`paper-open-15` with `paper-gate`. Each numbered run leaves the sensor
unwired and uses the native height command to open the gate once, after
the named fire step. The audit checks command timing, height, wiring and
arrival at the outlet, road and warehouse. Check the first flame beyond
the original tile as well as the first spread beyond the building.
Elapsed seconds include the observer and screenshots. Compare by fire
step with the same package and wind.

For a save during the first release use `paper-flow`, then pass that
trial ID to `bun scripts/qa/season/warehouse.ts ID flow`. The checkpoint
is taken outside the dispatch callback. Check the saved wire, gate,
active signal and water before unpausing. Check each hauler’s cargo and
stock or capacity reservations against the paused save. A reservation
doesn’t add another unit to the inventory. Compare the remaining fire
steps against the uninterrupted run.

On day 452 the Bakery at (50, 44, 5) can leave one clean ash unit on
its roof even without the warehouse fire. Check the roof against the
opening fuel, the falling ash and the Bakery’s saved work. A successful
release must leave the warehouse clear and the district undamaged at dawn.

### Following the same warehouse district through recovery

With a pinned player package, run `bun scripts/qa/season/warehouse.ts PARENT`
on the archive ID from a completed `paper-dry` or `paper-bank` observation.
The copy reopens at dawn on day 453. The observer leaves the crew, weather,
fuel, water and damage alone. Check the complete runtime snapshot, per-entity
mod components and native inventory before unpausing. Watch each fire step
through the next dawn. The last 60 must be free of flame, flashes, smoke
and heat. The two cases start with very different damage totals.

Use `bun scripts/qa/season/warehouse.ts COOLED shaft` with the **new**
day 454 archive ID from the dry case. The observer checks the warning on a distant shaft before trying the
recovery action on a loaded vertical shaft and then a reachable span.
Inspect the refusal, order and completed site. The latter must rejoin
both native neighbors. Keep copies and trial reports private.

Pass the finished shaft trial ID to `bun scripts/qa/season/warehouse.ts BUILT reopen`.
The observer reloads day 455 in a new process. After one fire step the paid span
should still connect its neighbors, carry its own fuel and have no rebuild prompt.
The neighboring damaged shafts should still be exhausted.

To follow the same district from the dry warehouse fire to a fertilized
carrot, keep the player package fixed throughout. Run these trials in order
using the archive IDs from the preceding steps.

```sh
bun scripts/qa/season/warehouse.ts BUILT carrot
bun scripts/qa/season/warehouse.ts BUILT carrot-control
bun scripts/qa/season/warehouse.ts MARKED carrot-resume
python3 -B scripts/qa/season/warehouse_farm.py compare FIRE COOLED BUILT MARKED CONTROL RESUMED
```

The Python command takes folders. FIRE is the completed dry warehouse fire,
COOLED is the following dawn and BUILT is the paid shaft replacement.
Both carrot trials repeat the connection check before selecting the same
growing carrot on day 455. Only MARKED uses the fertilizer tool. RESUMED
starts with the farmer already carrying the ash. Check the saved job and
the amount in the flag, then compare crop growth through day 456. Workers
can replace stock during the trial. Include soil, both flags, gatherers'
hands and fertilizer satchels when counting ash. Balance each checkpoint
against the same district's post-fire stock. Check that the unit on the
upper shaft joins the two below during reconstruction. In each farm run
watch both flags through the end of the shift. A full flag must never
show “Nothing to do in range” in these trials.

Compare elapsed ticks from the pickup and the paused opening. A saved
fraction just below a tick boundary can reopen one native tick earlier.
Require the same Wildfire clock at load and application, the same ash
field at application and the full dispatch schedule through dawn. Only
allow a growth difference when the opening clock actually shifted, bounded
by one tick of the control crop with the maximum fertilizer bonus.

### Rebuilding the paper district

Start from the marked carrot trial at dawn on day 456. Keep the same compute
bundle. Use a player package with workshop recovery and keep it fixed across
each pair. Each run starts a new process on a copy.

```sh
bun scripts/qa/season/mill.ts MARKED mill
bun scripts/qa/season/mill.ts MILL_RUN mill-resume
bun scripts/qa/season/mill.ts MARKED press
bun scripts/qa/season/mill.ts PRESS_RUN press-resume
```

Check the cost, power warning and button in each original `before.png`.
The mill uses a fixed recipe. Reload after the first delivery and check for
fresh paper by dawn. The press has Books selected and needs metal from
across the settlement. Its first run stops after one day of deliveries.
Reload that dawn and follow the site through completion, allowing up to
four more days. Check that the old batch disappears, the replacement
reconnects to the same neighbors and only that site loses its damage record.

Continue from the day 459 archive of `press-resume`. The district has a
staffed press with paper and no power. Keep the same compute bundle.

```sh
bun scripts/qa/season/mill.ts PRESS_DAWN engine-wire
bun scripts/qa/season/mill.ts PRESS_DAWN engine
bun scripts/qa/season/mill.ts ENGINE_RUN engine-resume
```

The first command makes a separate, paused copy. Connect the existing
Weather Station to the damaged Geothermal Engine while its signal is off.
Check the warning in `wired.png`. A stale request must fail without touching
the engine, the station or its gate connections. Only disconnecting that
new wire should allow the order. The second command starts fresh without
that temporary wire. Check the price and power warning in `before.png`,
then follow payment, power output and Book production through reload.

### Find and collect ash at the Gatherer Flag

For the no-priority comparison run `bun scripts/qa/season/ash.ts GROVE ordinary-before`
on 0.1.0.7 and `bun scripts/qa/season/ash.ts GROVE ordinary` on the updated
package. Use the same unedited day 218 save, with the player folder in
`WILDFIRE_QA_PACKAGE` and its compute digest in `WILDFIRE_GROVE_SHADER_SHA256`.
Compare settled ash cells, native berry production and receipts at the flag.
One kohlrabi tile may become bare before the first return. Run
`bun scripts/qa/season/ash.ts ORDINARY_TRIAL ordinary-return` with the
same updated package to reload the worker mid-delivery.

Run `bun scripts/qa/season/ash.ts GROVE stumps` on the day 218 archive to
check whether demolition creates ash. Use Mac .141 or later for the
panel checks. While paused, the observer selects a stump over one loose
unit, a stump on bare soil and a living kohlrabi with a growth bonus.
Only the first should show a goods row for ash. The observer then waits for a suspended
deposit to land, deletes three dead oak stumps through the native entity
service, then saves again before the first pickup. Compare every cell’s
ash and contamination, including the empty tile where the stump still
had fuel. This skips the builder trip and does not test the rendering.

Run `bun scripts/qa/season/ash.ts GROVE ash-only` to reproduce a flag with
no priority and no plants. In the disposable copy the observer clears the
flag’s plant cache once. The settlement keeps its plants, and a later range
refresh can restore them to the flag. Check the native warning on every
phase or warning change through the final deposit. The terrain outline
includes the farther ground tile at (70, 53, 16) and excludes the airborne
unit at (65, 54, 17). Check the two camera targets against that outline.

With a pinned player package, run `bun scripts/qa/season/ash.ts GROVE survey`
and `bun scripts/qa/season/ash.ts GROVE berries` against the same unedited
Iron Teeth day 218 archive. The first gives the flag fertile ash priority.
The control prioritizes contaminated ash in an area with none. Compare
the locator screenshots and both deposits. The first simulation step clears
an upper ash cell above an oak, so count worker receipts from the settled
field. Check berries through native output events since haulers can take
them away before dawn. Use `bun scripts/qa/season/ash.ts SURVEY survey-return`
with the survey archive to reload the saved carrier before delivery.

Run `bun scripts/qa/season/ash.ts GROVE capacity` on a disposable copy.
The observer fills the flag with 20 fertile ash, shortens the shift, then
reopens it. Check the saved working hours against the panel and native clock.
The same flag must have no inbound booking at any full checkpoint. After
the suspended ash settles below the oak, each pile must keep its amount
and grade through the break. Once a slot opens, exactly one clean deposit must
lose one unit and the flag must refill. Compare stock-1.png (ash only)
with stock-5.png (mixed grades and berries). For the last checkpoint the
observer pauses the clock, swaps two units for contaminated ash and adds
three berries. The audit checks both grades in the ash output and all
three berries in the regular output at the same fire step as stock-4.

Use `WILDFIRE_TRAFFIC=1 bun scripts/qa/season/ash.ts GROVE capacity`
with a pinned player package to check where the pickup happened.
Only one worker may be observed gathering ash, and only after stock-3
through stock-4. That worker must visit the exact tile that lost ash,
including its elevation. Archives without traffic still check the
deposits and inventories but cannot establish who visited the pile.

Run `bun scripts/qa/season/ash.ts GROVE mismatch` with the same parent
to check hauling. The disposable flag starts with 20 contaminated ash,
prioritizing fertile ash. The observer empties the nearby Medium Warehouse
of its 64 kohlrabies and sets it to accept fertile ash. After 55 steps it
changes only the warehouse filter. Compare the two screenshots and saves.
All 20 contaminated units must reach storage and the flag must start
bringing in fertile ash without any change in priority.
The full flag and warehouse checks count both grades across all stores
and carriers. A reservation alone adds nothing. A second copy left in a
hauler’s hands fails the check even if the destination stock is correct.

Run `bun scripts/qa/season/ash.ts GROVE clearance` with a pinned package.
The observer pauses gathering, clears one dead oak on bare soil and holds
a platform preview over one unit of fertile ash. It then places the unfinished platform on that tile. Compare
the hover, placement and later saves. Only the source and one nearby tile
on the same level should change, with 41 units still on the ground.
Repeat with `stacked` to leave the oak in place. The unit must now join the
nearby matching pile and keep its next decay date. Both runs use the
same parent.

Run `bun scripts/qa/season/ash.ts GROVE pair` with the same grove save
to resume the neighboring flag and prioritize fertile ash at both.
The workers choose their own destinations. Inspect the outbound and
pending checkpoints for trips to a single remaining unit. The observer
checks the adult picking animation during harvest and while waiting for
the last unit. It must stop before the return trip. Count actual
loss from the field against native hands and inventory. Check that each
gatherer owns the saved behavior and executor and has exactly one fixed,
non-consuming slot at its flag. Hands must be empty until pickup and hold
one uncountable unit on return. Reload each
checkpoint with the pair archive ID and `pair-outbound` or `pair-pending`
on the same package.

For a strict comparison, use the two trial folders and the original
grove save. The check follows each worker over the shared fire steps.
A checkpoint can finish a native tick after the last observer sample.
For that boundary the original save supplies the final phase and cell.

```sh
python3 -B scripts/qa/season/ash_team.py compare PAIR_FOLDER RESTART_FOLDER GROVE_FOLDER/end.timber
```

### Save while ash is due to decay

Use the pinned Iron Teeth day 220 checkpoint from the marked plots trial
and the same player package in both runs. Set `WILDFIRE_QA_PACKAGE`,
`WILDFIRE_QA_BRANCH=experimental` and `WILDFIRE_GROVE_SHADER_SHA256`
before launching.

```sh
bun scripts/qa/season/ash-dawn.ts PLOTS_ID queue
bun scripts/qa/season/ash-dawn.ts QUEUE_ID resume
python3 -B scripts/qa/season/ash_dawn.py compare QUEUE_FOLDER RESUME_FOLDER
```

The first run advances the day fraction on a temporary copy and ages
two loose piles to just before their first loss. It adds clean and
contaminated ash on either side of a previously fertilized plot. Compare
`night.png` with `field.png` at dawn. Look for a brown square of worked
soil above two irregular patches, pale on the left and green on the right.

The observer pauses when both removals are queued, saves and continues
for five fire steps. The second run loads that save. Check the full
Wildfire state, field orders and time at both checkpoints, as well as the
individual piles. A second batch on reload fails even if the resulting
amounts look right.

To check the **last** unit, start with the settled save from the queue
trial. The fixture leaves one dose on each side of the farm and one in
the marked soil. It puts all three on the eve of expiry without editing
the game's soil contamination levels.

```sh
bun scripts/qa/season/ash-dawn.ts QUEUE_ID last
bun scripts/qa/season/ash-dawn.ts LAST_ID last-resume
python3 -B scripts/qa/season/ash_expiry.py compare LAST_FOLDER LAST_RESUME_FOLDER
```

The settlement should lose exactly three units at dawn. The audit
counts loose and worked ash, stock, carried goods and fertilizer
satchels. Reservations add nothing. The number of other plots treated
by step 90 can vary even on two runs of the same build.

The observer checks the growth multiplier and saves the first step
after removal, then steps 5, 30 and 90. The comparison checks the native
soil layer at the original contaminated pile, the field order and a
freshly worked dose on the marked tile. The beaver can arrive at
different times after a reload.

### Save during runoff above another river

Use the Iron Teeth Smoke Fan builders checkpoint on day 216. The sealed
December 20 save can start a new comparison on a later build. Other
builders checkpoints require their original package. Keep the same player
package and Steam build for both runoff runs. Set `WILDFIRE_QA_BRANCH=experimental`,
`WILDFIRE_QA_PACKAGE` and `WILDFIRE_GROVE_SHADER_SHA256` for each run.
The check looks for three flooded tiles on level
14 with clean water on level 2 below them. The first two share a pool.
The third is separate. Leave the pumps and builders running.

```sh
bun scripts/qa/season/runoff.ts BUILDERS_ID start
bun scripts/qa/season/runoff.ts START_ID resume
python3 -B scripts/qa/season/runoff.py compare START_FOLDER RESUME_FOLDER
```

Only the first run adds ash. Save after the first contaminated dose,
then follow a clean deposit and another contaminated dose. Compare
the saved ash, native water in both layers, washout order, contamination
volume and the number of new runoff warnings across reload. The paused
save must preserve depth, overflow and concentration in all six columns.
After flow resumes, allow rounding below 0.00001 per reading and
per column’s contamination volume. These three
deposits are the only ash in this fixture. Check the full packed field for
stray ash or contamination and compare each surviving deposit’s history.
The audit uses the saved fire interval remainder to check every completion against
the expected game update. The original .137 pair retains only the saves
and logs for this comparison, so it cannot verify individual callbacks.

### Interrupt two gatherers at one flag

With the extracted player package and its compute bundle pinned, run
`bun scripts/qa/season/ash-loss.ts CLEANUP_ID injury` on the day 217
cleanup archive with carrying save hash `def773d90512`.

The [observer](AshInjuryWatch.cs) applies one native Injury to the loaded
worker and saves `injured`. Once a replacement books the same output,
`overlap` captures both claims. The observer injures the replacement
once before pickup and saves `interrupted` before resuming. In both
saves the replacement must own the approach to the original deposit.
The audit checks the cell, walk target and exact contamination grade.
Two different deposits can produce identical output reservations.
At `released`
the original carrier must still own the slot and the unit. At `after`
the flag must have exactly one unit and neither patient may own ash.
Other workers may already have started new trips.

Run `python3 -B scripts/qa/season/ash_loss.py TRIAL_FOLDER CARRYING_SAVE`
to recheck the six checkpoints, both workers, field ash and fire clock
offline. See the [Mac .271 result](../../../docs/qa/native-injury-managed-proof.md#two-injured-gatherers-at-one-flag).

### Remove the injured gatherer's flag

Reuse the same cleanup archive and packaged observer setup. Substitute
the trial ID printed at each launch into the next command.

```sh
bun scripts/qa/season/ash-loss.ts CLEANUP_ID injury-remove
bun scripts/qa/season/ash-loss.ts REMOVAL_ID injury-reload
bun scripts/qa/season/ash-loss.ts RELOAD_ID injury-delivery
```

The first run applies one Injury, removes the flag while paused and
follows the unit to the carrier's tile. The second opens the paused
`deleted` save. It checks the pile at `after`, then the district worker's
pickup and the original patient's medical bed at `treatment`. Only the
first run applies an effect. The third loads `treatment` and waits for
the district worker to empty their hands. The [haul audit](ash_haul.py)
checks the pile, both reservations and the booked district output.

Recheck a run with `python3 -B scripts/qa/season/ash_loss.py TRIAL_FOLDER INPUT_SAVE`.
Use the parent trial's `carrying.timber`, `deleted.timber` or
`treatment.timber`, respectively.

### Interrupt the district hauler

Use the same `RELOAD_ID` as the ordinary district delivery. The gatherer
is in treatment and a different resident is carrying the recovered unit.
Run the first command on that archive and the second on its new trial ID.

```sh
bun scripts/qa/season/ash-loss.ts RELOAD_ID injury-hauler
bun scripts/qa/season/ash-loss.ts HAULER_ID injury-hauler-reload
```

The [observer](AshHaulerWatch.cs) verifies the live native walk, saves
`walking`, applies one Injury and immediately saves `injured`. The second
trial starts at `injured` and applies no effect. Both save `resumed` on the
next observed fire step and `after` when the worker empties their hands.
Use `ash_loss.py` as above with `treatment.timber` and `injured.timber`
respectively. The [audit](ash_haul.py) follows the booked district output
even when the worker no longer has a workplace. Keep emergency admissions
disabled for this native control.

### Demolish a flag before the gatherer returns

Use the extracted Mac package and pin its compute bundle as for the
survey. Use the original survey with carrying save hash `a6383e95a0f8`.

```sh
bun scripts/qa/season/ash-loss.ts SURVEY_ID keep
bun scripts/qa/season/ash-loss.ts SURVEY_ID remove
bun scripts/qa/season/ash-loss.ts OLD_STRANDED_ID reload
bun scripts/qa/season/ash-loss.ts RECOVERY_ID pile
```

The first two use the same one-unit return walk. The second deletes
only the reserved flag through the native entity service. `reload` uses
the retained 0.1.0.2 removal trial with the worker holding unreserved
cargo. The old game clears their hands on load. The observer must find
the unit before attempting a paused save. Use the successful recovery
or removal trial for `pile`. Confirm the pile identity, grade and count
survive and all field ash remains unchanged. Keep every archive private.

On reload, require the same fire tick, phase, seed, cells and air. The
native day clock can round down by one update except in injury replays,
which require an exact match. Measure paused demolition against the
reopened clock.

At each carrying checkpoint, verify the same gatherer is running the
return job with the original cell, target and contamination value. The
unit must be uncountable. A booked destination needs exactly one fixed,
non-consuming capacity reservation and no stock reservation. Check that
the reservation disappears on demolition and on reload of a withdrawn
warehouse filter.

For a contaminated load, use the day 217 cleanup archive with carrying
save hash `def773d90512`. Use that archive for each of these trials.

- `remove` saves the instant the flag disappears. Run `immediate` on
  that trial to load before any new work tick. Only the obsolete flag
  reference may disappear from the job.
- `blocked` changes a nearby warehouse filter to the carried grade.
  Its 106 kohlrabis still prevent storage. Expect a pile.
- `redirect` first consumes those vegetables on the private copy.
  Expect the carrier to deliver to the cleared warehouse.
- `smoke` opens a second warehouse. After the worker books storage, the
  trial adds dense smoke over that warehouse’s entrances in the safety
  observation only. Timberborn must still prefer the blocked warehouse
  while the gatherer reserves the other one. Check the same unit in hand
  at both reservations and in the second warehouse after delivery.
- `withdraw` starts like `redirect`. At revision 3 the observer checks
  the new reservation and switches the filter back to kohlrabi.
  The live carrier must abandon the invalid reservation and set down
  one unit. Use `resume` on this run to reload at the filter change.
  Check that the native reservation clears and the ash stays in hand
  through the paused save. Use `pile` to check the final deposit.

All of these tests count ash across every inventory, carrier and field
cell. Only the warehouse experiments alter the food supply.

### Bakery accident and response

Use an extracted Mac playtest with the matching compute digest and
English localization. Start from the day 452 Folktails factory opening
with digest `a5ace7e2251d`. The runner verifies a temporary copy in
which only the fire tick advances. The calendar and seed stay fixed.

```sh
bun scripts/qa/season/bakery.ts FACTORY_DAY_ID working
bun scripts/qa/season/bakery.ts FACTORY_DAY_ID full
bun scripts/qa/season/bakery.ts FACTORY_DAY_ID paused
bun scripts/qa/season/bakery.ts WORKING_ID dry
bun scripts/qa/season/bakery.ts WORKING_ID water
bun scripts/qa/season/bakery.ts WATER_ID recovery
bun scripts/qa/season/bakery.ts RECOVERY_ID production
```

The first three runs reach a known successful settlement roll. The
observer makes room for one batch of bread except in the full control.
Check the selected warning before the roll. The audit checks for one
named warning at ignition and matches camera bindings to the locations
of sent warnings in order. The controls should still allow an accident
elsewhere in the settlement.

Use the same working trial for both restarts. They reopen the checkpoint
on the first flame. Only the water trial adds one unit of clean native
water beside the fire five steps later. This measures water contact
and the survival of the original building. It does not time a brigade
or charge a tank. Keep the copies and traces private.

Recovery starts from the rescued Bakery. Both district warehouses are
full. Inspect `recovery.png` before the order. The observer checks the cost,
the unpowered workshop warning and the salvage button. It then sets very high
workplace priority and requests a rebuild through the selected panel. Compare
the paused saves on either side of the order. Every remaining loaf and unit
of flour must appear in a single native pile. Paid construction materials
must stay out of the pile. Production reloads the empty construction site and
waits for ordinary builders and the first bread.

### Badtide soil and controlled burns

Run `python3 -B scripts/qa/season/badtide_roots.py FOLDER` on a completed ordinary
midgame watch. It matches a standing tree to its base cell and native entity at all
three checkpoints. It reports how many newly contaminated trees now have contaminated
fuel, and how many of those have a dry base. Soil can still change during the last
refresh interval. The counts describe one checkpoint.

For the older save with clean fuel on contaminated ground, set `WILDFIRE_QA_PACKAGE`
to the extracted player mod and run `bun scripts/qa/season/badtide-burn.ts TRIAL`.
Use the archived .109 midgame trial ID. This launches a disposable copy of its last
checkpoint, lets the colony run through one soil refresh, and uses the production
burn review and confirmation for a dry oak. The test checks its identity, contamination
warning, fuel loss and settled contaminated ash. It never seeds soil or ash.

Use the same .109 trial with `bun scripts/qa/season/badtide-burn.ts TRIAL bank`
for the day 453 badtide. Set `WILDFIRE_QA_BRANCH` to the installed Steam
branch and use the extracted player package. This replay adds one unit of
fertile ash to each of two dry tiles. Leave the channel, soil and weather
alone. Keep the bank pile selected while the channel floods. Only after
saving the result does the observer add toxic smoke to the bank. It sends
hover events to the visible goods row before and after each change.
Run `python3 -B scripts/qa/season/ash_bank.py FOLDER` to recheck the saved
fields, native soil and water, fire steps and English hover text offline.

For a complete batch on the archived .113 midgame settlement, use
`bun scripts/qa/season/badtide-burn.ts TRIAL soap`. It places a finished
flag and Herbalist, sets work priorities and recipes and orders two burns.
All inputs must come from the settlement. The audit checks the trees, the
flag, the mill and the Herbalist's soap and badwater inventories.

Use `bun scripts/qa/season/badtide-burn.ts TRIAL resume` with the archived
.113 soap trial. Its pinned delivery save has two burning oaks and a
gatherer carrying ash. The observer only watches. Check the restored fields,
gathering priority, cargo, reservation, handoff and finished batch. Both
commands require the extracted player package as above. Keep saves private.

### Idle beavers on dangerous ground

Set `WILDFIRE_QA_PACKAGE` to the extracted player mod and run
`bun scripts/qa/season/idle-fire.ts /path/to/private-copy.timber`.
Use a settlement with at least one off-duty beaver already exposed.
The observer follows the opening population for 270 fire steps at triple speed.
It makes no changes to the field, work assignments or native decisions.
Compare first clear positions, later exposure and unsafe waits on the same
input across builds. Each resident gets a row at load and after every
committed fire step, including steps in the same frame. The audit checks the
rows against the player clock. It distinguishes building entry and missing
residents from outdoor hazards. Route warnings check feet and head. The air
check uses the player build's same-floor neighborhood, including smoke next
door and steam. A safe outdoor waiting position needs both checks to pass.
The counts after load are samples, so one native wait can contribute several.
They describe conditions at the beaver, not accumulated dose or injury.
Older five-column traces report route hazards only.
The two checkpoints also report survival, worsening native Injury and
whether the originally exposed wanderers kept their workplaces. Compare by
opening identity so births cannot hide losses. Older replays retain their
frame-based summaries.
Keep all saves and traces private.

### Traffic during an active fire

Set `WILDFIRE_TRAFFIC=1` on a player-package settlement trial that uses
`watchRecovery`, for example the warehouse `paper-open-15` or `farm-burn`
trial. The observer records the opening group from the first committed fire
step. It keeps the previous published field for one step and checks each
outdoor beaver's current tile at foot and head height in both fields.
This works even when the beaver changes levels or moves several tiles
between readings. It reads the current path endpoint without requesting
a route. It never changes a destination.

The observer writes the dispatch and traffic files when the trial exits,
including after a short ash trip that finishes before dawn. A checkpoint
alone does not flush the trace.

The traffic audit runs after the scenario checks. To repeat just the count
run `python3 -B scripts/qa/season/traffic.py TRIAL_FOLDER`. An entry requires
a move from clear ground to a different tile that was hazardous at both
samples. Unknown previous readings, building exits and danger that developed
underfoot stay out of this count. The total is a lower bound. Between samples
a worker may pass through danger or change tasks. The endpoint column shows
the current path's last corner and a dash means no active path. Keep the
trace private. Use uninstrumented runs for performance comparisons.

New trials pass `--complete` to require a previous reading at every
outdoor position after the first step. Omit it on older archives that
only sampled adjacent tiles. The Misting Tower and Smoke Fan comparisons
also check traffic against the independent street readings. In `entries`
and `outletEntries`, `existing` counts moves from clear ground into an
existing hazard. The `recovered` subset had no prior reading in the
traffic trace. The street record supplies that reading. The `new` count
covers moves where the destination became hazardous between samples.
The order of arrival and hazard onset in that interval is unknown.

For the same survey, `exposure` and `outletExposure` count distinct
exposed `residents` and explain the remaining hazardous samples.
`sameTile` means the last sample placed that resident on the same tile
when it was clear. `continuing` means the resident was already in danger,
even if they moved. `unknown` covers a missing previous survey or outdoor
position, including exits from buildings. The tower’s survey just before
dosing supplies the previous field for the first step. We exclude that
survey from the totals. If the trial started without a previous resident
position, the first exposure still counts as `unknown`.

Add `existing`, `new`, `sameTile`, `continuing` and `unknown` once each
to count all hazardous samples, including heat and flames. The
`roadExposed` and `outletExposed` totals count only smoke and tainted smoke.

Use `WILDFIRE_TRAFFIC=bypass` to ask whether a nearby obstacle on a
beaver’s remaining path could be avoided. The private observer also writes
`bypass.tsv`. Only walkers starting clear with a blocked tile within three
tiles of their position qualify. For a clear endpoint on the navigation
mesh, try a fresh path and up to eight bends one or two tiles beside the
obstruction. Check every leg at foot and head height. Allow up to four
extra tiles of walking. These probes make native path queries and leave
the actual walk and task alone.

The audit matches a probe only to that resident’s next sample and the
exact tile entered. A successful query is a candidate at that instant.
The field can change before arrival. A failed search rules out only the
tested paths. The observer cannot establish whether a replacement path
would preserve special entrance or transport behavior.

### Folktails misting tower

Use a player kit with placement warnings for the tower and fan setup
trials. The observer moves one native preview from the street to an
unusable position and back. It reads the range validator directly,
independently of other placement rules. Check for `AIR_PREVIEW` in
the private game log. The same ghost turns through all four orientations.
Check the six spray tiles relative to the tower entrance and the outlet
arrow relative to the fan. Inspect the Water group in `water.png` after
the paid spray and the Power group in `power.png` after the wheel starts.
The tower moves one level above its ground.
The fan moves behind its two-block-high neighbor in the wheel trial.

To check obstruction after construction, run these with the same opening
trials used for the respective setup cases. Inspect the native status row
in the private `tower.png` and `wheel.png` images. At each warning check
the observer also compares Timberborn’s highlighted tiles with the selected
building’s range. It reads the markers without forcing a redraw. The
`run-near` and `stop-near` trials check that the adjacent fan’s tiles stay
out of the selection.

- `mist.ts <trial> raised` bridges all six spray cells over a trench.
  The operator must be inside for 15 readings without drawing or reserving
  water. The test restores ground under one path while the tower remains
  selected. Check the warning clears and the saved tank fills to four.
- `fan.ts <trial> blocked` places a second fan in front of the first.
  The powered fan must have a warning and no marked outlet. The test
  replaces the obstruction with a path. Check for a clear status row and
  a marker on the final air cell without reselecting the fan.
  After deselection, inspect `power.png` for the fan alongside the native
  tools. The observer opens the group containing the actual fan button.

Use the pinned package, compute bundle and day 80 opening with
`mist.ts <trial> reserve` to check both refilling and spraying. Run
`reload` from the paid checkpoint. Run `reserved` and `limited` from
that same reload to compare zero and one available water. Start with
a fresh setup. A platform now links the six spray tiles to the levee road
on the west side. Earlier checkpoints end in a carrot field.

The paid checkpoint records a single water debit. The audit checks each
path for ash under spent droplets and compares new deposits with the ash
increase on the street. These saves have less than two smoke bands above
each path. The first update after loading must preserve all six droplet
counts. The second expires the cloud. Neither update can spend more water.
In the quiet reload, match each hazardous path to the last band of
contaminated smoke above it. Those paths must clear on the first update.
Compare the six ash piles and wetness at both heights with the closing
save. The operator must still be inside the same tower without another
delivery booked. The two .125 recordings predate path and dispatch traces.

For fresh sprays during shift changes and repeated plume trials, check each
path independently. A path can spend at most one droplet per step and cannot
recover droplets until the next paid spray.

Use `mist.ts <reserve-trial> shift-light` and `shift` on the same
`paid.timber` checkpoint. These modes shorten working hours on a copy,
restore them at sample 12 and wait for the operator to get back inside.
The selected tower should show the off-duty operator, then explain the
return trip until the operator is back inside. Both notices should clear
after arrival. The trials add grade-five smoke at samples 0 and 6 and again on the operator’s
return. Each addition covers the same cells. The lighter pulse adds three
bands and the heavier one adds four. The audit checks the saved droplets,
shift, arrival, fresh spray and water balance. Compare the first two smoke
totals within each run. The third pulse may arrive in different weather.

To test heat without injecting more smoke, run `mist.ts <reload-trial> hold`
and `mist.ts <reload-trial> refill` from that same `reserve` → `reload` chain.
The protected tower must stay staffed through all 19 readings and keep
all three water. The other lets the operator spend them. The empty tank
must show space reserved for four water by the time the operator leaves.
That reservation must last through pickup and the return trip. Check that
the tower shows the incoming amount alongside the reserve warning during
the return. After delivery only the reserve warning should remain. Run
`mist.py compare` with the two trial directories. The comparison checks
source, package, weather and the first 18 updates on the six tiles.
It reports peak heat, updates at or above the spray threshold, and the
sum of heat and wetness across the foot and head cells.

Run `mist.ts <refill-trial> carry` to reload the operator in transit with
four water. The observer raises the reserve after pickup and lowers it
after another heat pulse. At pickup and reload the operator must be
outside with only a fixed delivery of four water booked to the tower.
The held, full and spray checkpoints require the original operator inside
without cargo or reservations. The audit follows each spray’s six droplet counters,
checks that the empty tank stays empty until delivery, and compares
heat, peak heat and wetness at both heights on the six street tiles
with each checkpoint. The saved fire phase must agree with elapsed
game time and every dispatch must fall on its expected native update.
The paused reload must preserve both clocks. Count the fire steps until
the tank refills and compare with the uninterrupted trip. A different
return time alone doesn’t mean the load was lost.

To check a route that changes **after pickup**, start both
`mist.ts <refill-trial> return-clear` and
`mist.ts <refill-trial> return-smoke` from that same loaded save.
Run them separately and compare the trial directories with
`python3 -B scripts/qa/season/mist.py compare CLEAR_TRIAL SMOKE_TRIAL`.
The second run adds contaminated smoke at head height over the crossing
for ten fire steps. The observer leaves paths, reservations and hours alone.
The comparison checks the operator, stock, capacity and wind. It reports
the delivery step and the number of unsafe position samples before delivery.
A zero count cannot rule out exposure between samples. New recordings
check five open cells per injection for ten steps, since the sixth cell
is solid. They require contaminated smoke over the crossing before
delivery and report the largest sum of smoke in contaminated cells as
`taintedPeak`. This measures the crossing. It cannot tell how much
smoke the operator inhaled. Older pairs have only total smoke readings.

To test a working road, run `mist.ts <reload-trial> builders`. This adds
20 logs to the empty eastern pile and orders a high priority dam west
of the tower. The checkpoint must contain a carrier with logs reserved
for that dam. Other construction orders can compete for the same logs.
Set `WILDFIRE_TRAFFIC=1` and use the builders trial as the parent for
`reserved`, `limited` and `open`. These leave zero, one or all three units
of water available. The open trial makes no tank reservations.

Compare any two different budgets. The arrivals count needs both ends of
the haul and a carrier on the street between them. A carrier can turn south
into the log pile between samples. Count the logs that reached the dam
from its saved construction inventory. For the full street in the open
trial, run `python3 -B scripts/qa/season/mist.py panel <open-dir>` to verify
the selected tower showed the ash warning once and eventually cleared it.

Use `python3 -B scripts/qa/season/mist.py compare <reserved-dir> <limited-dir>`.
Both the mist and fan comparisons require the same game build, consecutive
fire steps and identical recorded wind from reload to the last sample.
Wind may change during a trial if it changes the same way in both runs.

Each open source cell gets the same six pulses two steps apart. The first
three add three smoke bands each. The last three add two each, replacing
what dissipates in still air. Adding three each time overflowed the control
on pulse six. Any overflow still invalidates the test. Watch the recovery
through step 24 after the last dose at step 10. Compare
the sum of head-height smoke, possible six-tile crossings in each direction
at one tile per step, and peak and final ash. Smoke can drop ash on its own.
These crossing counts describe opportunities. Set `WILDFIRE_TRAFFIC=1` on
both runs to also count observed trips and smoke exposure during the final
24 completed fire steps. The opening reading is excluded. A trip must visit
all six tiles in sequence, with pauses allowed. A zero count over this short
window cannot establish that a route was impassable.

To check operator travel, run `manual` and `automatic` from the same
`builders` checkpoint with `WILDFIRE_TRAFFIC=1`. Both add an Air Quality
Sensor beside the street, set to smoke contamination of at least one.
Only `automatic` connects its output to the tower. Allow four readings for
the workplace to settle. Each plume adds three bands to the same open
cells at steps 0, 2 and 4, then 12, 14 and 16. Compare through step 32
with `mist.py compare`. Check signal, operator presence, paid sprays and
ash separately. A sensor can switch on before a worker arrives, and a
full ash pile can prevent further settling even with a worker present.

To test the walk to work, keep `WILDFIRE_TRAFFIC=1` and run
`mist.ts <builders-trial> recall`. This pauses the tower at load and
reopens it on step 1 while contaminated smoke covers the crossing.
The second plume starts at step 20 so the operator has time to arrive.
The audit follows the same worker from a visible warning through the
walk and a paid spray. It rejects hazardous samples on the walk, a
warning that persists after arrival or an operator change. The different
plume timing excludes this trial from the sensor comparison.

To test whether the tower can recover, start `sweep` and `clogged`
from the same `manual` trial with all six paths full. The starting
save includes a gatherer carrying contaminated ash. Only `clogged`
pauses all three Gatherer Flags. Both let the settlement run for 60
fire steps, save and add four bands of grade-five smoke above each
path. Use `mist.py compare` on the two directories. Check the balance
of loose, carried and stored ash before the new plume. The audit checks
each saved flag’s pause state and matches carried ash to the gatherer’s
return job and reserved space. In the paused trial the district must
keep the interrupted delivery through the final save.

Follow the last water and the hazards on all six paths through 71 readings.
The audit separates natural fallout at sample 61 from deposits by the
tower at 63 and checks which paths spent droplets. At 63 each remaining
band of contaminated smoke should correspond to one hazardous path.
The street should be clear again at 64.
Starting with Mac .140, `sweep` also selects a path. The replay checks the
three readings against the corresponding saved piles and requires the
captures. Inspect the goods row in the three `path-*.png` captures at
the start, after gathering and after the next spray. The observer compares
the displayed amount to the field.

For both buildings, `observed.east` and `observed.west` require every
tile. A beaver can move several tiles between samples. The separate
`observed.spans` counts include those complete trips and also runs of
samples moving in one direction along the same row and level, reaching
or passing both ends with at least one interior observation. These are
possible crossings. A detour between samples can go unseen. Never add the
two counts or infer exposure on skipped tiles.

#### A tower and a Fire Bell on the same hill

Use the pinned player package and shader as above. Start with the archived
day 80 dry crossing trial that contains the staffed district's `built.timber`.
The observer enables tank backup, clears four pines, adds one finished
tower facing the existing path and gives the job high priority. Ordinary
workers fill it. The fire starts from a natural spark.

```sh
bun scripts/qa/season/hill.ts DRY_TRIAL_ID setup
bun scripts/qa/season/hill.ts SETUP_ID hold
bun scripts/qa/season/hill.ts SETUP_ID spray
python3 -B scripts/qa/season/hill.py compare HOLD_DIRECTORY SPRAY_DIRECTORY
```

Use the same setup ID for both continuations. One raises the district
reserve to 200 before the first step. The other leaves it at zero.
The audit checks the wind and colony and reconciles bucket trips with the
final save. It matches each tower refill and spray to that step’s inventory
events, including a delivery followed immediately by a spray. It tracks
the six paths separately so a droplet spent on one cannot reappear on another.
Read heat and smoke as sums over the six path cells and the air directly
above them across 80 steps. Ash is the peak stock on the path. None of
these measurements counts individual beavers affected by smoke.

For spray, hold, tank and route runs the launcher requests `hill-stores`.
The observer records the Fire Bell rack alongside the four tanks. Each
returned bucket needs an immediate one-unit credit, including repeat
trips by the same volunteer. The rack can receive water but cannot supply
an emergency pickup. The report counts only matched credits as `returned`.
Older `dry-on` archives omit the rack. Their unmatched bucket debits
appear under `unverified`. A change in saved rack stock alone cannot
identify which volunteer delivered the water.

For a separate supply interruption, run `bun scripts/qa/season/hill.ts SETUP_ID tank`.
It starts from a private copy of that same alarm and sets contamination
to 0.2 in clean, wet columns. It preserves depths, stock and pending trips.
The volunteers must use tank backup. The audit checks the unreserved half
of each tank immediately after each bucket pickup. A natural badtide would
spread over time.

The hillside audit counts runners after each fire step. With every clean
bank closed, only one volunteer can fetch emergency water at a time. The
clean control allows three runners. An empty walk home still takes a place.
A separate trip to deposit unused water frees it. These runs can finish
mid-trip, so the last observed jobs must match the workers, phases and
bucket assignments in the save.

To follow the tower operator through the first refill on .149 or later,
use the same setup with either open or contaminated banks.

```sh
WILDFIRE_TRAFFIC=1 bun scripts/qa/season/hill.ts SETUP_ID route
WILDFIRE_TRAFFIC=1 bun scripts/qa/season/hill.ts SETUP_ID route-tank
```

Each run covers 160 fire steps at speed 2. The selected tower must show
**No safe route to water** while empty and staffed. The audit follows
the assigned operator by roster index, checks for clear ground at each
observed carry step, verifies a delivery and checks that the warning
clears. It also checks the brigade's water sources and returns.

Run `bun scripts/qa/season/hill.ts SPRAY_ID recall` or use a `hold` trial
as the parent. Start with four full tanks, space for at least one bucket
at the Fire Bell and unused water still in buckets. The observer withdraws
workplace permission on reload and leaves the tower settings alone.
The audit pairs each bucket debit with a one-unit credit in the same
ordered record. It requires at least one deposit at the bell and rejects
any fresh pickup or throw.

At step 80, volunteers can still carry the excess only if the bell and
all four tanks are full. For example, five volunteers with two spaces at
the bell must have returned at least two buckets. Each remaining bucket
must still belong to its original carrier.

If any volunteers are still waiting, run
`bun scripts/qa/season/hill.ts RECALL_ID settle`. This loads the saved
district with volunteer duty still off. The observer
leaves storage and water use to the colony for another 240 fire steps.
Every remaining bucket must have a matching deposit by the end.
Both commands check the opening stocks before launching Timberborn.

For both runs the observer records volunteer state on every committed
fire step. The audit compares `return-steps.txt` against the player clock
and checks the reported changes of duty against water receipts. Every
opening bucket must appear on its carrier at the first step. A worker
can report at most one change per step, in clock order. After recall a
saved carrier can wait for space or run a return-only trip. A Warden’s
tank and an empty walk back to work cannot account for that bucket.
Tower samples still follow rendered updates. Older archives without the
return clock can verify deposits but may miss a brief change of duty.

The [save check](district.py) distinguishes an active trip from a pending
return. An active trip needs the same beaver’s `BorrowedDutyBehavior` and
`BorrowedDutyExecutor` in the native behavior manager, with
`ReturnToBehavior` off. A beaver can keep an assigned bucket while waiting
at a workplace. The return assignment alone does not make that beaver an
active firefighter. Both hillside checks compare the observed duty phase
with the running executor. A worker waiting for space keeps the bucket
assignment while idle. After a deposit the end save must contain that
same worker with no brigade executor.

### Iron Teeth smoke fan

With the local player package and shader pinned, run `fan.ts <trial> wheel`
on the sealed day 216 opening to save a powered crossing. Use its archived
trial ID as the parent for `run` and `stop` (contaminated smoke), then
`run-clean` and `stop-clean`. The stop cases pause only the fan.
Pausing the wheel can send its workers onto the road under test. Both runs
must keep the same crew assigned to the wheel. Their movements may differ.

For street and vertical plume runs, keep `player-dispatch.tsv`. Check each
completion against the opening fire phase, including steps before the
first smoke reading. The last sample must match the last dispatch and
the saved settlement time and fire phase. On a warehouse reload, check
the remaining steps again from the phase saved during the pulse.

For vertical airflow, run `fan.ts <wheel-trial> updraft` to select **Blow
smoke upward** and save while paused. Run `reload-updraft` and `reload-level`
from that same updraft trial. Only the level control switches back. Compare
the two trial directories with `python3 -B fan.py compare <up> <level>`.
The observer checks the selected outlet, motor and saved setting. Four
identical pulses must produce less smoke at inlet height and more above
it across 32 matching fire ticks, including drift up to four tiles away.
These sums describe local smoke readings over time, not individual exposure.

For a working route, run `fan.ts <wheel-trial> builders` before the
comparison. A high priority dam beside the crossing draws builders from
the north. The observer waits for logs bound for that site and saves
before the first delivery. Use this new trial as the parent for both
branches and set `WILDFIRE_TRAFFIC=1`. Check the saved logs delivered
alongside worker samples on the crossing and both outlet tiles.

For a sustained plume, use `run-wide` and `stop-wide` from the same
`builders` checkpoint. Each even sample through 20 adds five bands of
grade-five smoke to each of three adjacent cells at head height, two
tiles west of the fan line. Observe ten more steps without new smoke.
The observer rejects any dose that would overwrite a different grade or
overflow a cell. The comparison requires observed traffic on both parts
of the route and actual street exposure in the paused control.

For a fire instead of injected smoke, use `run-fire` and `stop-fire`
with the same builders checkpoint and traffic setting. Both copies
replace the kohlrabi at (68,58,16) with an empty Small Warehouse. Start
one dry fire at maximum heat and flame, leaving the building's fuel and
flammability intact. Compare with the same command below. Check the
source's fuel, flame and emitted smoke history, alongside heat and smoke
on the route. At this day 216 crossing the powered fan must reduce total
head-height smoke in the first two cells of its stream across 31 readings.
That reduction alone says nothing about how many builders breathe smoke.

Use `run-near` and `stop-near` on that same builders checkpoint to test
one tile closer to the warehouse. Both trials pause the original fan
and add another beside it on the same shaft. The new fan blows across
the street to the discharge, where the tank cuts its reach to three
tiles. The parked fan keeps its partial stroke and the new fan starts at
zero. Compare this pair separately. The shorter stream can miss the plume.
The bend readings still measure
the builders’ route, even though the outlet has moved one tile west.

Inspect `wheel.png` for the selected fan's flow arrow at the end of the
air stream. The range fill should stay on the road even if the arrow
reaches over the canal. Check that the arrow disappears in `fan.png`.
The observer checks the marker's target and deselection. Only the images
can establish visibility and direction.

Use `python3 -B scripts/qa/season/fan.py compare <run-dir> <stop-dir>` for
each pair. The audit checks the same starting save, packaged files, outlet
length at each step and wind. For the narrow injected plume it also checks
six equal doses of five smoke bands at (68,58,17).
This source is two tiles west of the crossing. The day 216 gust moves smoke
east before the fan can sample it. Both runs must record smoke in the
first two cells of the air stream after transport. The stopped
control must actually obstruct the crossing. Compare steps with any blocked
tile on the crossing (blocked) and on the next two path tiles (outlet).
East and west count possible starts across four tiles at one tile per fire step.
The wheel crew would approach from the north and turn east. Compare
`toWheel` and `fromWheel` over that five-tile bend as well. Smoke displaced
from the crossing can block the approach.

Set `WILDFIRE_TRAFFIC=1` on both runs of a pair to add actual beaver
movement. The `observed` counts cover the 31 fan samples. A trip requires
one outdoor beaver seen on all four tiles in order. Waiting on a tile is
fine. A missed tile can hide a trip, so zero trips is inconclusive.
Compare smoke exposure against total beaver samples separately on the road
and the two outlet tiles. Keep this trace private.

For partial power use `share` with the same opening. A 500 HP Numbercruncher
and 50 HP fan share a Large Power Wheel. The trial pauses the wheel after
the first fractional movement and saves after four stopped observations.
Use this trial as parent for `resume`. It checks the saved fraction with
power off before resuming the wheel. Check that both consumers share the
wheel's network and account for all demand. Use actual output, which depends
on how many of the four workers are inside and their movement bonuses.
Wait for all four workers inside and eight steady readings before dosing.
Reject a change of crew size or supply during a stroke. Supply smoke from the same upwind tile as the crossing test.
A gust can lift smoke over the fan, so allow up to six five-band doses
at five-step intervals. Stop dosing on the first fractional movement.
Check the wheel's output against the total network supply, both consumers'
combined demand and the fan's actual share rounded to thousandths.
At 315 HP supplied against 550 HP demand, the fan runs at 573
thousandths of rated power. Its first stroke leaves 146 thousandths.
A second stroke at the same power leaves 292.

The [saved drive check](fan_drive.py) follows the same wheel, fan and
Numbercruncher through the pause. It checks the order of startup, stroke
and hold, then matches every fire completion in `player-dispatch.tsv` to
the saved tick and fractional fire time. Use the recorded update numbers
because reloading the native day fraction can round down by one update.
The opening observation counts toward the four held readings on resume.
The stopped wheel must have released
its crew. After restart, four workers must be assigned, inside and
running the wheel's own job. New workers can supply a different amount
of power. For a street without the Numbercruncher, keep checking
assignments only. That fan can reach full power before everyone arrives.

For a sensor-controlled fan, run `wire` on the day 216 opening. This
connects a native Air Quality Sensor beside the bend, waits for all four
wheel workers and the 500 HP load, and saves with a delivery underway.
Set `WILDFIRE_TRAFFIC=1` and restart that checkpoint for each branch.

* `fixed-wide` disconnects the sensor and runs the fan continuously.
* `auto-wide` keeps the default smoke threshold of three.
* `taint-wide` switches the same sensor to smoke contamination of at
  least one.

Compare each sensor branch with `fixed-wide` using `fan.py compare`.
Two plumes each deliver four five-band pulses across three cells at
two-step intervals. Inspect signal, shaft demand, power and route hazards
separately. The sensor must switch on for both plumes and off between
them. The [circuit check](fan_circuit.py) compares the connected fan’s
50 HP demand with the signal at every sample. Both sensor modes must
report grade five while smoke is present and zero in clean air. The
disconnected control must draw 50 HP throughout. Keep the same sensor
across each run. Paired runs must agree on supply, weather and the saved
starting conditions. `offDuringHazard` counts hazardous street readings
that coincide with zero fan power.

For the shared wheel tests here and in the warehouse, compare the
sensor peak with the previous step's fan strip. The sensor covers
the first five tiles. Eight smoke bands across the two inlet tiles
require a peak of at least four, even though three would also start
the fan.

Check the fan's fraction on every step using the **previous** street
reading and **current** power. The fraction holds while the fan is off or the
strip is empty. An open stroke adds twice the power in thousandths and
keeps the remainder after whole bands move. These tests require smoke in
the first two cells and fewer than seven bands downstream whenever a
powered fan has smoke. This leaves space in the third cell. A plume at
the outlet alone needs individual cell readings to establish a stroke.

#### Warehouse fire on a shared wheel

Use the same `wire` checkpoint with four wheel workers, builders on
the way to the dam, and the same pinned player package in each run.
Keep `WILDFIRE_TRAFFIC=1`. Run `fan.ts WIRE_TRIAL_ID MODE` once per mode.
These runs ignite the same dry warehouse and inject no smoke.

* `fixed-fire` disconnects the input and leaves the fan running.
* `auto-fire` keeps the saved smoke threshold of three.
* `high-fire` sets the threshold to seven. This control requires a
  plume that reaches the sensor without reaching seven.

Run `python3 -B scripts/qa/season/fan.py compare AUTO_FOLDER FIXED_FOLDER`,
then compare the same automatic run with HIGH_FOLDER. The audit matches
wheel supply, ignition history and settlement time as well as the
package, wind and starting save. Compare Numbercruncher cycle progress
alongside science points because the progress resets after production.
Check the road and outlet separately. A powered fan can move smoke
without making a hot tile safe.

To replay a save with the fan already moving smoke, use the same
`wire` checkpoint and traffic setting. Run `fan.ts WIRE_TRIAL_ID pulse-fire`,
then `fan.ts PULSE_TRIAL_ID reload-fire`. The first run saves at sample 8
and continues to sample 30. The second loads that save, leaving the
warehouse fire and wiring in place. To recheck the archived pair, run
`python3 -B scripts/qa/season/fan_reload.py RELOAD_FOLDER PULSE_FOLDER/pulse.timber`.

The comparison requires a burning warehouse, an active sensor and a
partly powered fan with a nonzero fraction saved. It checks every air
cell along the fan, the street and bend hazards, the fire, sensor,
power and credit on every remaining step. At samples 8 and 30 the audit
also reads the saved warehouse fire and plume, recalculates risk at
each crossing and outlet tile, and checks the heat and smoke counts
against the observer. Reconstruct the sensor’s smoke and contamination
peaks independently from the 125 cells within two tiles on each axis.
Compare both readings with the saved instrument and check the signal
using its selected metric. The same sensor must drive the fan through
the checkpoint and both endings. The clock, wind, final fields,
wheel crew, deliveries and production must agree. At the checkpoint
and both endings, require a loaded log trip reserved for the same dam
and an active Numbercruncher cycle. In this short interval delivered
logs, build hours and cycle progress must increase. Compare both
endings for those values, logs in transit and settlement science
points. When the sensor switches the fan off, all four workers must
still be working inside the wheel at the final save. Both branches
start from the same identities. The final `OWNED` records must match exactly,
including material bindings, pending inputs and consequence history.
Compare worker exposure separately. Residents can take different paths.

#### A Smoke Fan on a Warden route

Use the archived day 216 Iron Teeth trial with `fire-797.timber` used
by `warden-shift.ts`. Pin the extracted player folder with
`WILDFIRE_QA_PACKAGE` and its Mac compute bundle digest with
`WILDFIRE_GROVE_SHADER_SHA256`. The original comparison used
`WILDFIRE_QA_BRANCH=experimental` and `WILDFIRE_PLAYTEST_BUILD=138`.
Keep the same package through setup and both continuations.

Run `bun scripts/qa/season/vent.ts PARENT_ID MODE` once per launch.
Wait for the original mod to be restored between launches.

| Start from the archived day | Continue from that setup ID twice | Fan placement |
| --- | --- | --- |
| `build` | `stop`, `run` | Seven tiles along the street |
| `across` | `across-stop`, `across-run` | Two tiles across to open ground |

Setup lowers wind strength on a private copy and saves once the wheel
powers the fan. Both continuations reload that save. The control pauses
only the fan. The observer ignites an oak and adds four identical smoke
pulses. It records the Warden every game tick and samples the street,
station and equipment for 48 fire steps.

Run `python3 -B scripts/qa/season/vent.py compare STOP_DIR RUN_DIR`
per layout. This checks the package, save, weather, power during the
pulses, tank debit, spray target and return to idle. Smoke counts cover
the seven street tiles and, for the crosswise pair, the outlet beside
the street. For the [observed return](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-20--a-smoke-fan-on-a-warden-route),
`python3 -B scripts/qa/season/vent.py contact ACROSS_RUN_DIR` checks
whether smoke arrived after the Warden reached the outlet and whether
the next movement tick ended in clear air. This last check requires
that specific encounter.

For two nearby ignitions at the end of the workday, continue the
`across` checkpoint with `across-water` and `across-foam`. Both start
with one station water. The latter adds one finished cartridge. The
second oak catches six fire steps after the first request. Use
`vent.py compare WATER_DIR FOAM_DIR` to check both wet impacts, station
and equipment stock, the full-power plume and the drop in power. The
smoke counts cover the first 16 readings. Later, smoke from an
uncontrolled tree can mix with the test plume.
