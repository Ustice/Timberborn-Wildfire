# Forest drill

[Tool guide and evidence limits](TOOLS.md)

The Mac launcher checks for Timberborn, Unity and running Mac apps in
Steam libraries before staging and again before launch. Steam itself can
stay open. These checks cannot tell whether someone is using a different
app. Leave the computer alone if the owner is using it. Restoration still
works while another Steam game is open once Timberborn and Unity close.

The [Mac session check](mac-session.ts) requires at least 16 GiB available
on both the worktree and home volumes for a new trial or Unity bench.
This leaves room for temporary builds, recordings and system activity.
Each process query times out after five seconds. While waiting for the game
to exit, the launcher retries up to twice after a failed query. A positive
reading resets the retry count. Only a fresh negative reading confirms exit.
Preflight and restoration still require their own successful checks.
If the game state is unknown, preserve the lock and backup until both
Timberborn and Unity are confirmed closed. [Recovery](#recovery-and-evidence)
can return the original mod even when free space is below the launch threshold.

After staging, the Mac launcher waits 12 seconds for Documents sync.
While Timberborn is closed it can move verified sync copies into the
private trial's `sync-before-launch` folder. Empty directory mirrors must
match staged directories. Numbered files, complete directory copies and
restored Wildfire symbols must match the original backup byte for byte.
The launcher checks lock ownership, the backup and the rest of the staged
tree before moving anything. Unrecognized changes stop the launch. The full
inventory must match again before launch, at shutdown and in the archive.
Changes after launch still invalidate the trial.

## Play Forest Watch

On the development Mac, leave Steam running, quit Timberborn and the Unity editor, then open [Play Forest Watch.command](Play%20Forest%20Watch.command) in Finder. The equivalent terminal command is `bun scripts/qa/forest/play.ts watch`. Keep the terminal open and accept the usual mod prompt. The launcher selects a disposable copy automatically. Use only that trial. Do not manually save or load a settlement during the drill.

* **Allow one bucket** gives a staffed lumberjack flag one chance to help. At the tank, one unit may leave only if at least 120 unreserved water will remain.
* **Keep all water** disables the emergency job. Workers can still use the tank for ordinary tasks. The panel reports available inventory separately from firefighting spending.

Choose **Start trial**. Preparation lasts 192 game seconds (about a minute at 3×). The spark comes six game seconds into the next eight minutes. The worker moves under native control, with a marker over their head while on duty. The normal speed controls work. The review pauses at the end. **Finish review** exits the game, restores the original mod and checks the results. Relaunch to try the other policy.

The launcher uses local inputs outside Git. The standard scene has one flag and a fixed spark and wind sequence. The worker chooses a tank and a neighboring pouring position when accepting the job. Work accepted before the alarm, shift changes and the worker’s other needs can affect response time. The trial screens Timberborn paths for burning columns. It does not yet check smoke or heat ahead of flames. The separate checkpoint trial below supports one loaded outbound leg.

For a film, use `bun scripts/qa/forest/play.ts watch film` and allow the bucket. Keep the camera still at 3×. This records 200 frames (roughly 700 MB at 1080p) during the first two fire minutes. After the review, run `bun scripts/qa/forest/watch-film.ts TRIAL_FOLDER NEW_OUTPUT_FOLDER` with FFmpeg installed. The encoder checks the job and requires all frames.

## Watch a full shift

Open [Full Shift.command](Full%20Shift.command) or run `bun scripts/qa/forest/play.ts watch shift`. Choose **Stay on watch** or **First fire only**. Either policy allows one bucket per covered fire and protects 120 available water in each tank. The first flag pauses while the worker carries water. The other flag can answer after that bucket is physically returned. Both flags go back to work before the next emergency.

The fixture lights three pines at 6, 180 and 240 game seconds. The alarm sees combustion in the grove. It can ring again after a quiet observation. Neighboring trees catching during a fire share the same alarm. A loaded worker checks the target on the way out and returns the water if the fire has already gone out. Individual workers and routes remain under native control.

After the launcher finishes, open [Resume Shift.command](Resume%20Shift.command) or run `bun scripts/qa/forest/play.ts watch resume-shift` to continue a fresh copy of the last verified shift. The save is taken 33 game seconds into the trial during the first return. The shift records the standing order with the active worker. The checker matches the saved state, native cargo and workplace observations, fire and ash, and checks the later trips independently.

Use `python3 -B scripts/qa/field/check_full_shift.py CONTROL REPLAY` for a recorded pair. The checker verifies each later trip and requires identical fire and ash samples until a measured change in water contact. It reports every differing sample afterward. Use `--strict` to reject any change in pour times. Later native work assignments can differ. In the first three-fire restart, the other flag responded to the last fire and poured 1.2 seconds earlier, so strict comparison failed.

To rebuild the [shift comparison](../../../docs/research/grove/full-shift.html), run `python3 -B scripts/qa/field/shift_board.py STAY_CONTROL STAY_REPLAY FIRST_ONLY docs/research/grove/full-shift-data.js` from the repository root. Check the three frames at steps 440, 1340 and 1700 plus the end screen in each original trial before publishing.

These are scheduled ignitions in one test valley. The watch can handle one active request at a time. Simultaneous fires, arbitrary checkpoints and unrestricted player saves are outside the evidence here.

## When another order claims the water first

Open [Reserve Watch.command](Reserve%20Watch.command) or run `bun scripts/qa/forest/play.ts watch reserve`. Choose **Protect 120** or **Protect 20** to set the minimum available at each tank after a withdrawal. Both runs begin with a worker heading toward the larger tank. At 30 game seconds the drill reserves all but 20 available water there for six seconds. No water is consumed by that order.

At pickup the worker checks the same policy again. The alarm allows one fresh route search from the worker’s current position. If no eligible tank has a safe route to the fire and back to the flag, the worker goes home empty and resumes ordinary jobs. To compare two completed sessions, run `python3 -B scripts/qa/field/check_demand.py HIGH_FOLDER LOW_FOLDER OUTPUT.js`. The comparison checks the starting settlement, wind, inventory claim, worker travel, water contact and return to logging.

## Two staffed flags

Open [Two Flags.command](Two%20Flags.command) or run `bun scripts/qa/forest/play.ts watch busy`. This copies the same dry settlement and adds a second lumberjack flag on the northern road. The game handles staffing. The trial marks two trees outside the fire area before ignition. Choose whether either flag can lend a worker. Preparation takes 261 game seconds.

Watch for the gold log marker and the green water marker. Neither worker is ordered to drop goods. The alarm stays open until a worker can take the new job through Timberborn’s normal work decisions. A successful response closes both offers. The worker returns to the original flag. After the response, the trial marks two more pines and checks the logs in each receiving inventory.

The automatic controls are `bun scripts/qa/forest/play.ts pair` for one initial tree and `bun scripts/qa/forest/play.ts busy` for two. The two-tree audit requires a real overlap between hauling logs and carrying water. If both workers have already finished hauling, the comparison is inconclusive. To compare completed runs, use `python3 -B scripts/qa/field/flag_paths.py ONE_TREE_FOLDER TWO_TREE_FOLDER OUTPUT.js`. The export contains local positions, cargo and fire timings only. The two-flag scene has no checkpoint support.

## When a flag closes

Open [Backup Watch.command](Backup%20Watch.command) or run `bun scripts/qa/forest/play.ts watch backup`. Two staffed flags share one alarm. Choose **Send backup** or **Stand down**. The trial pauses the first responder’s flag at 33 game seconds and reopens it at 51. This is an injected interruption on the disposable copy. Timberborn handles dismissal and hiring.

In both policies the carrier walks the unused water back to the tank. The tank holds a return slot until the actual deposit. If backup is allowed and the pine is still burning, the other flag can then offer the job. Its worker must choose a viable route and recheck the 120-unit reserve before taking water. Other deliveries still change tank stock. A trip that has already poured cannot reopen the alarm.

Run `bun scripts/qa/forest/play.ts interrupt` for the single-flag cancellation or `bun scripts/qa/forest/play.ts backup` for automatic replacement. The local checks reconcile the worker’s hands, employment, reservation, tank stock event and the later timber deposits. The job can go to a newly hired worker. These tests cover a paused flag while carrying water.

### Resume a two-flag response

**Backup Watch** records a checkpoint 33 game seconds into the fire, after the first flag pauses and before the bucket returns. Finish the original trial and let the launcher restore the installation. Then open [Resume Backup.command](Resume%20Backup.command) or run `bun scripts/qa/forest/play.ts watch resume-backup`. It opens a fresh copy of the latest verified two-flag checkpoint, with the original choice already made. Choose **Continue trip** to watch the worker return the water. Both flags can resume ordinary work.

The two-flag checkpoint has its own checksum file. It cannot be used as a single-worker trip. The launcher validates the original trial, then checks the continuation against that run. Repeat the comparison with `python3 -B scripts/qa/field/check_backup_resume.py CONTROL_FOLDER REPLAY_FOLDER`. This experiment covers one interruption at a fixed time. Other trip phases and arbitrary settlement saves remain separate work.

The checker compares every post-load return sample against the distance the worker walked in that interval. It requires the same initial position, refund tick, backup events, fire and ash. Add `--strict-motion` to also require less than 0.01 tiles of drift. The first backup replay missed that tighter bound by reaching 0.134 tiles. Timing of subsequent ordinary jobs can differ.

To regenerate the [restart comparison](../../../docs/research/grove/restart.html), run `python3 -B scripts/qa/field/restart_board.py SEND_CONTROL SEND_REPLAY HOLD_CONTROL HOLD_REPLAY docs/research/grove/restart-data.js` from the repository root. Capture timing covers the fire save callback. Simulation timings cover four fire steps each. Inspect the four replay screenshots separately before publishing.

## Returning water during a storage outage

Open [Storage Watch.command](Storage%20Watch.command) or run `bun scripts/qa/forest/play.ts watch outage` and choose **Start drill**. Use `bun scripts/qa/forest/play.ts outage` for an automatic run. This single-flag trial recalls the bucket after 48 loaded steps. The source inventory goes offline on the return trip. The small tank is full. After six game seconds the fixture consumes one unit there, opening space for a deposit. The 120-unit withdrawal rule still applies. A tank below the reserve can receive water.

The audit checks the initial walk, release of the disabled tank’s reservation, a stationary wait with the bucket still in hand, a new reservation, movement to the second entrance, the stock transfer and the later timber delivery. The inventory is enabled again at step 480. This covers an outage in the disposable trial. Demolition and saving during a storage search are separate cases.

Run `bun scripts/qa/forest/play.ts watch outage-delivery` to leave the alarm active during the same outage. The loaded worker should continue if the path and pour are safe. Drop `watch` for the automatic trial. After both interactive sessions, `python3 -B scripts/qa/field/check_outage.py RECALL_FOLDER DELIVERY_FOLDER` compares the two local trial directories. It checks identical starting settlements, wind and all tree samples before water contact, then reports each trip and outcome.

If a worker also replenished the small tank, `python3 -B scripts/qa/field/check_haul.py DELIVERY_FOLDER` checks a separate haul against the stock event and the carrier at the entrance. It reports whether the lumberjack or another worker did the hauling. This extra job depends on Timberborn’s assignments. The first recorded delivery has only the carrier trace after step 480. The repeat includes the stock event.

## Removing a tank during the return walk

Run `bun scripts/qa/forest/play.ts watch demolition` for the same return drill with a permanent change **inside the disposable copy**. The launcher targets the generated trial save by name. The probe checks that the reserved source is the medium Folktails tank at (25,18,4) before asking Timberborn to delete it at step 240. The smaller tank stays in place. Its vacancy at step 280 is simulated consumption, as in the temporary outage. The native game handles the demolition debris. We read the native recovered stacks on the four former tank tiles and check their sum against the stock at deletion. The water already in the worker’s hands stays separate. The probe never adds the tank contents or the returning water to a stockpile remotely.

## Pre-fire logging

This local Mac playtest runs in Timberborn with a disposable Folktails settlement. From the wildfire-next checkout, with Steam running and Timberborn and the Unity editor closed, run

```sh
bun scripts/qa/forest/play.ts
```

Accept Timberborn’s usual mod prompt. The drill loads a private copy automatically. Leave the terminal open. Choose no cut, east or north on the paused panel, then start the trial. The exclamation mark shows the spark. If you mark a tree, Timberborn selects a lumberjack and the fire clock waits for the two logs to leave the ground. The spark comes six game seconds into an eight-minute weather replay. The normal speed controls still work. Finish review closes the game, saves the trial results locally and returns the original mod. Quitting the game earlier also restores the installation and leaves an incomplete trial.

The default weather starts 240 seconds into the recording. Pass a different offset from 0 to 240 in 30-second increments to try another forecast. For example, `bun scripts/qa/forest/play.ts 210` moves the start 30 seconds earlier. Each invocation uses a separate copy. There is no general save picker or Workshop build.

## Controlled burn

Run `bun scripts/qa/forest/play.ts burn` to choose when to light the pine. Both timings use the same recorded forecast, starting at second 210. After harvesting you can light at 6 or 36 game seconds. Heat, air and drying advance during the wait. The trial ends 474 game seconds after ignition in both cases. If the fire is still active the panel says so. A cold trial writes aftermath.timber with damage and ash. If the forest is still burning, incident.timber includes the air, heat, moisture, fuel, drifting and settled ash, tree identities and harvest choice.

To continue a late active burn, run `bun scripts/qa/forest/play.ts follow QA-Wildfire-…` with the trial folder name. This starts a separate copy and checks the harvested stump before continuing. The weather recording has ended, so the next 450 game seconds hold its last wind sample constant. The drill closes automatically. This continuation is specific to the 36-second choice in this fixture.

For verification run GroveForestStudy.Ignitions with 0 and 50 on separate lines in delays.csv. Pass its wait-0 or wait-50 directory to check_forest.py. GroveForestStudy.FollowBurn runs the uninterrupted northern cut with the same extra wind. Compare both sessions with `python3 -B scripts/qa/field/check_follow.py artifacts/grove/drills/input/forest.timber BURN_DIRECTORY FOLLOW_DIRECTORY IGNITIONS_OUTPUT FOLLOW_OUTPUT`. The [mobile study](https://ustice.github.io/Timberborn-Wildfire/burn.html) also shows intermediate delays.

## Irrigation

Run `bun scripts/qa/forest/play.ts pond` to plan against an empty riverbed. The launcher needs Python 3. It makes a new copy with no initial water, outflows or soil moisture. The springs are still open. The pond and its temporary water barriers are preplaced. A 160-unit reserve holds the water back. A 120-unit reserve lets the tank spend 30 units on the pond. Water delivery is instantaneous. Timberborn handles flow, soil transport and each pine’s dry state.

Use `bun scripts/qa/forest/play.ts pond isolated` to repeat the decision without the three upstream springs. This is a synthetic dry start. It does not advance the calendar into drought. Add `film` after `isolated` or `river` for 275 screenshots, roughly 900 MB per trial at 1080p. The paired video tool is `bun scripts/qa/field/pond-film.ts FILLED_TRIAL HELD_TRIAL NEW_DIRECTORY`. It uses ffmpeg and rsvg-convert.

The pond trial enables experimental moisture uptake for living pines. At every host tick, roots.csv records changes in the pine’s dry state and the moisture reading at its base. The other drills retain their original drying rule. To reproduce the pond fire, place roots.csv beside forest.csv and wind.csv under AIR_OUTPUT, then run GroveForestStudy.Reservoir in Unity. Check the results with `python3 -B scripts/qa/field/check_pond.py COPIED_SAVE TRIAL_DIRECTORY EDITOR_OUTPUT`. The verifier compares the native inventory debit, dry states, deaths, fuel and ash. The original dry copy is in the trial’s copy directory.

## Pond crew replay

Run `bun scripts/qa/forest/play.ts crew` for the development panel on the same isolated riverbed. Add an offset in seconds from 0 through 240 in steps of 30 to shift the forecast. Try `crew 210` and `crew 240` (default). Both start in the same breeze, but the stronger wind arrives 30 seconds earlier in the latter run. The panel shows wind at ignition and the next change. The launcher verifies all 800 applied wind vectors. The disposable copy should start paused. Pick runners or a brigade, a delay after the first flame, a maximum order and the amount of water to protect. Choose one of six outlet tiles. The P marker follows the outlet. The near row faces the spark. The default requests two units at the near left immediately via runners with 120 protected. Zero water is the control.

The travel times come from [recorded native walkers](../native/README.md#running-versus-passing). No workers are assigned in the settlement. Every arrival rechecks free stock, spends one Water at the designated tank and queues 0.2 clean water at the pond. It stops on the first refusal. The launcher verifies the receipts against the alarm, chosen schedule, receiving tile and current reservations after restoring the original mod. An active fire retains the plume, fallout and fuel.

When the crew finishes and the pond, roots and tree bases are dry, the launcher records checksums and prints a `follow` command if any trees are still burning. Use it to continue from minute eight in a new disposable copy. This mode keeps the last wind vector through minute 16. It does not dispatch a second crew or rebuild the temporary banks. The continuation stops on renewed water contact or wet roots. The launcher verifies all 800 wind and fire observations and rejects any further tank order. Wet pond restarts are unsupported.

### In-game restart check

Choose runners, first flame, one bucket, protect 120, near left, forecast 240. In the live Mac run the first payment reduced the tank from 177 to 176. The fire reached 45 new deaths with two active flames at minute eight. A separate game process reloaded the private archive, spent no additional water and finished with 47 new deaths. The second half keeps the last wind constant. This checks one dry restart with recorded worker timings.

Run `python3 -B scripts/qa/field/check_crew_resume.py FIRST SECOND FOLLOW/plan0/none` using the two trial folders and the uninterrupted [Unity comparison](../field/README.md#send-the-measured-crews-to-the-pond). Every row matched exactly across 224,000 tree readings and 16,384 ash samples.

## Standing timber

Run `bun scripts/qa/forest/play.ts salvage` to fill the isolated pond and leave one log on the single exhausted mature pine. This mode enables the partial yield adapter. The launcher seals the trial only after checking the weather, original tree, remaining wood, absence of harvest callbacks, lack of fallen logs and restored installation. Then use the printed `recover QA-Wildfire-…` command. A fresh game session loads a second copy of the saved aftermath with the same adapter, restores the scar and marks the tree through Timberborn’s cutting area. Only an observed cut, one log in transit and one log at the flag can finish the check.

In the tested run the log first appeared in hands at tick 313 and at the flag at tick 337. Times include the wait for working hours. This fixed fixture starts with no existing cutting area, loose logs, carried timber or flag stock. Only previously unreserved, mature two-log pines are eligible. A job reserved before the fire keeps its offer for now.

## Fixture and scope

The Mac mini has two private inputs under the ignored directory `artifacts/grove/drills/input`. Keep forest.timber local. The launcher accepts only the identified test archive. Build field with the Unity editor’s Wildfire.Playground.FieldBundle.Build and AIR_OUTPUT set to that input directory if the shaders change. The launcher compiles FieldProbe for one new save name. It needs Bun, .NET 10, the Mac Steam installation with the experimental saves folder and the existing Wildfire development mod enabled.

This is a fixed 32 × 16 stand with an initial roster of 120 living and 20 dead pines. It uses the original growth, terrain and measured weather. New saplings, other species, worker injury and carried log fires are outside this test. The ash tag identifies the starting pine. It does not poison the soil. Preparation time is unlimited up to the fixture timeout. The [timed order study](https://ustice.github.io/Timberborn-Wildfire/clock.html) covers what happens when the fire does not wait.

## Recovery and evidence

Each run lives in its own QA-Wildfire folder under `artifacts/grove/drills`. The terminal prints the path before starting. It includes the copied settlement, build, game log, screenshots, per-tick traces and the final aftermath.timber or incident.timber when completed. The shared build-deploy lock records the launcher PID, name and hashes of both installations. The original mod is moved intact to the trial folder while Timberborn runs. It must match the recorded hash on return. Avoid editing the installation or launching other saves during the drill.

If the launcher was forcibly stopped, quit Timberborn and Unity, confirm the launcher is gone and run `bun scripts/qa/forest/play.ts restore QA-Wildfire-…` from the same worktree, using the full trial folder name. Recovery refuses a foreign lock or changed installation.

Generate the matching editor replay with GroveForestStudy.Windows and the forest.csv and wind.csv inputs. To verify a completed run use `python3 -B scripts/qa/field/check_forest.py artifacts/grove/drills/input/forest.timber TRIAL_DIRECTORY EDITOR_OUTPUT/start-240`, substituting the chosen offset. Run the launcher tests with `bun test tests/forest-session.test.ts`.

### Replaying a recording after cleanup

A closed trial can keep `recorded-assemblies.json` beside `probe` instead of
old DLLs. The receipt contains the trial name (`trial`), the original inventory
hash (`staged`) and a map from DLL filenames in `Scripts` to their SHA-256
hashes (`assemblies`). Keep the original journal, saves and observations.

`requireArchivedProbe` checks the remaining files and the recorded hashes
against the launcher's complete inventory. It returns the missing assembly
hashes for replay comparisons. Python audits use `player_receipt`. If a DLL
is present, its actual bytes count. A receipt identifies the build but
cannot recreate it. Keep complete files for package inspection
(`inspectArchivedProbe`), installation, recovery and release checks.

## Rendering

Rebuild the field bundle for GPU selection of smoke and flame billboards. Older bundles keep the mesh renderer. The compact path preserves the original transparency order, includes both ends of the interpolation interval, and keeps the original particle seeds and elevations. It does not skip fire, air or transport steps.

Run Wildfire.Playground.GroveCardChecks.Run for the synthetic scenes. Run Wildfire.Playground.GroveCardChecks.Profile with forest.csv and wind.csv in AIR_OUTPUT for the 140-pine replay. The profile compares each of 800 display lists with a CPU reference and checks seven frames at three interpolation positions. The original geometry payload is vertex stride times vertex count plus four bytes per index. The compact payload includes three selection buffers and one indirect draw argument buffer. Both paths also need smoke history, tree rates and the solver.

Each offscreen timing is eight renders at 640 × 400 followed by a one-pixel blocking readback, divided by eight. The compact path includes selection each time. The harness alternates order, discards two warm-up pairs per scene and records 20 pairs. Compare the times as editor samples only. Frame rate in Timberborn includes other work.

### Fixed outlet at the first tree

In the crew replay, **At the spark** directs the whole order to the tile marked !. No pond banks are placed. The replay uses the same measured 23-tile arrival times for both destinations, regardless of terrain or worker safety. A bucket adds clean water to the surface. Only contact with the resulting flow and the tree’s own root response affect fuel. Delivery continues at the same tile even if the original pine dies. The reported irrigation volume for this option covers the target cell only. This control is experimental and still needs live verification on a disposable copy.

## One autonomous runner

Run `bun scripts/qa/forest/play.ts runner` for a copied settlement with one staffed Folktails lumberjack flag. The host advances 320 ticks to the next shift before the recorded weather and fire begin. The original fuel stays fixed during preparation. A workplace offer at the first flame waits for a free native decision. While armed, the offer goes before the flag’s idle and fallback work. The first version left the offer last and nobody took it within two game minutes. Accepting the offer restores normal job priority on the next observation.

At acceptance the flag considers district stockpiles with more than 120 free water. The worker needs native paths from their current access to the tap, on to a same-level cardinal neighbor of the burning pine, then back to the flag. Each path segment must clear every currently burning column. Shortest estimated time to pour wins, counting loaded distance twice. The shorter return breaks ties, then stable coordinate order. The worker checks the reserve again at pickup, carries one Water in native hands and pours 0.2 tile volumes at the burning pine. The game handles the water, path and movement penalty. After the worker returns to the flag, the test marks an ordinary two-log pine outside the fire volume. The trace must show the same worker carrying those logs to the flag.

Run `python3 -B scripts/qa/field/worker_paths.py RUNNER RECOVERY OUTPUT.js` to rebuild the [two worker paths](https://ustice.github.io/Timberborn-Wildfire/worker.html). RECOVERY is the independent burned timber trial above. The checker reconciles movement, cargo, tank counts, tree contact and flag stock. It publishes local positions and amounts only.

Run `bun scripts/qa/forest/play.ts recall` for a separate routing and cancellation test. This automatic drill lowers the per-tank floor to 20 so both taps can compete. It recalls the worker 12 host ticks after pickup. The worker must carry the same water back to its reserved slot at the selected tap, return to the flag and deliver two logs. The tree must stay dry. With a normal delivery the slot is released at the pour.

Open [Retreat Watch.command](Retreat%20Watch.command) or run `bun scripts/qa/forest/play.ts watch detour` for a second spark on the route back. Use `bun scripts/qa/forest/play.ts watch front` for the same late pickup with just one ignition. Choose **Allow one bucket** or **Keep all water** and start the trial. If the worker sets out, the panel follows the water from pickup through retreat, return and the next timber delivery. The second spark is part of the fixture. Fire and navigation decide the worker’s response.

Run `bun scripts/qa/forest/play.ts front` to delay pickup until step 560, with the normal reserve. The fixture does not order a retreat. The trace must show the loaded worker turning back on the first burning observation at the selected stand, while still away from it, then returning the water and resuming work. Every sampled position from pickup through return must be outside burning tiles. This samples once per host tick and cannot rule out contact between readings.

Run `bun scripts/qa/forest/play.ts detour` for the same delayed pickup with a second ignition on tile 262 at step 628. The return path from the front trial crosses this tree. The worker must use a native waypoint and carry the bucket back without entering a burning tile at any sample. Compare completed folders with `python3 -B scripts/qa/field/detour_paths.py FRONT DETOUR PACED OUTPUT.js`. Use the original single-tick detour from 6f1ee8d3 for DETOUR and the current four-batch version for PACED. This checks that all prior tree observations, weather and loaded approaches match and that the new route avoids the burning tile.

This harness checks the loaded walk for new flame and recalls a bucket if the target goes out. A return path through flames triggers a search for a single bend within two tiles of the obstruction. The worker stops in place while checking at most six candidates per host tick. Both segments are checked again before moving. If none works the worker waits with the bucket. Extended isolation, loss of the original tank or job, and saving during a trip are still unsupported. Do not save during a trip. Its executor is only compiled into the disposable launch. A single successful job does not establish reliable availability across different shifts, paths or needs.

To rebuild the [recall comparison](https://ustice.github.io/Timberborn-Wildfire/dispatch.html), run `python3 -B scripts/qa/field/dispatch_paths.py DELIVERY RECALL FRONT HELD OUTPUT.js` with completed local folders for **Allow one bucket**, automatic recall, delayed pickup and **Keep all water**. This checks all three worker histories and their selected routes, all four wind traces, every pre-contact tree observation and the full dry control against both returns. Only local coordinates, inventory counts, event times and tree tiles go into the replay. The game log and save stay local.

### Reload a loaded walk

Open [Resume Forest Watch.command](Resume%20Forest%20Watch.command) on the development Mac to open a fresh copy of the most recent verified loaded checkpoint. Choose **Continue trip** in the game, then **Finish review** at the end. The terminal command is `bun scripts/qa/forest/play.ts watch resume`. If no checkpoint is present, create one with the automatic trial below.

The [motion comparison](https://ustice.github.io/Timberborn-Wildfire/loaded.html) uses `python3 -B scripts/qa/field/loaded_walk.py CONTROL AUTOMATIC PANEL OUTPUT.js`. It requires both reloaded movement traces to agree and exports the distance from the uninterrupted worker only. The first pair of reloads differed from the original walk by up to 0.55 tiles. The strict motion check failed. Tree state, ash and delivery timing matched.

Run `bun scripts/qa/forest/play.ts save-bucket` for a delivery that saves at step 220 and continues to the end. The native save must capture one bucket in the runner’s hands, a capacity reservation for that unit, an active workplace offer and the same walking destination. The checkpoint is for this fixed exercise only. Keep the original result folder intact.

Run `bun scripts/qa/forest/play.ts resume-bucket QA-Wildfire-…` using the completed control folder name. The launcher checks the local seal, copies the checkpoint and verifies the remainder in a fresh process. No worker is dispatched on reload. Only a loaded outbound walk at this checkpoint is supported. The game owns movement and the return reservation, while the mod restores the order and active fire.

The comparison checks the initial worker position, bucket history, timing of the pour and return, timber delivery, tree readings, weather and ash deposits. It reports motion drift separately. Run `python3 -B scripts/qa/field/check_bucket.py CONTROL REPLAY --strict-motion` to require the two walks to match within 0.01 tiles at every recorded tick.

### Reload after losing a job

Run `bun scripts/qa/forest/play.ts save-return` to pause one workplace and capture the walk back to storage. Use `bun scripts/qa/forest/play.ts resume-return QA-Wildfire-…` with that completed trial. The automatic launcher uses a separate seal so **Resume Forest Watch** still selects an outbound trip.

The checkpoint is taken on the first tick of the return. The worker must have lost the job, kept one water and retained the capacity reservation. The saved walk goes to the source tank. A closed flag may have no usable entrance. On reload the original worker completes the return before the trial reopens the flag. Native hiring and timber delivery are verified separately. `python3 -B scripts/qa/field/check_return.py CONTROL REPLAY` reports timing differences as well as checking the carrier, actual transfer, next timber job, fire and ash.

## When the mod folder changes during a trial

The Mac launcher temporarily installs a probe that automatically opens a
disposable settlement. After staging it waits briefly and checks the files
again before opening Steam. It checks again after the game exits. Reject
evidence from a changed installation, even when recovery succeeds.

During the December 12 pond trials, numbered copies of old DLLs and
blueprints appeared beside the probe. Timberborn loaded incompatible types.
The recovery check now recognizes numbered siblings only if the files match
the verified original installation byte for byte. It also recognizes the
two original Wildfire symbol files beside their corresponding DLLs. The
remaining tree must have the exact staged hash. The complete folder goes
into the private trial archive. Any unrecognized file or change still
blocks automatic recovery and leaves the lock and backup in place.
