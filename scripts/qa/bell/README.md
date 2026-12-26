# Staffed Fire Bell

On the development Mac, quit Timberborn and Unity and leave Steam running. Run each command separately. Accept the usual mod prompt. The test loads only its named disposable save and quits automatically.

- `bun scripts/qa/bell/play.ts observe` leaves the bell and workplace alone.
- `bun scripts/qa/bell/play.ts pause` pauses the flag as soon as the volunteer carries a full bucket toward the pine.
- `bun scripts/qa/bell/play.ts steady` runs the pause case with the next weather roll postponed to day four. The launcher verifies every uncompressed save entry against the original with that one edit.
- `bun scripts/qa/bell/play.ts resume QA-Wildfire-…` takes the completed pause or steady trial ID printed by the launcher. It restarts from a copy of the loaded return and compares with the uninterrupted finish.

The trials use the private, checksum-pinned [staffed settlement with one burning pine](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/firebell-mobilization-live.md). They load the ordinary release assemblies with development QA disabled, the current source data, the development installation's Mac shader bundles and a separate observer assembly. Forest Watch and its experimental solver are absent. The observer selects the bell, records local screenshots, controls the clock and takes a native end save after 25 field revisions. The game chooses the volunteer, route and target.

## Compare an adapter change on the legacy save

Before launching either trial on Experimental, set
`WILDFIRE_QA_BRANCH=experimental` and point `WILDFIRE_QA_PACKAGE` at the
extracted Wildfire folder for that run. The comparison requires the Steam
build receipt recorded at launch.

Run `python3 -B scripts/qa/bell/compare_legacy.py CONTROL_FOLDER CANDIDATE_FOLDER`
on two completed `observe` trials. Use the same player kit with only
`Scripts/Wildfire.Timberborn.dll` replaced for the second run. Each trial
keeps its own observer with the trial ID embedded.

The comparison runs offline. It checks both archives, the opening save,
game build, enabled mods and remaining player files. It then compares
the legacy import, damage registration, volunteer transitions, saved fire
state and water balance. Keep both trial folders private. Use `check.py`
for a restart from a checkpoint.

This comparison requires the initial damage registry to stay fixed. A
second registration after startup can mean that a tree grew during play.
Inspect the native entities and saved damage records before attributing a
difference to loading. The comparison still rejects that run.

## Follow a worker from the workplace

Run `WILDFIRE_WORKPLACE_REVIEW=1 bun scripts/qa/bell/play.ts shore-fire`
for a shore response with the lumberjack flag selected. The observer
checks that the flag shows no runner before departure. It checks the
count while fetching, activates **Show volunteer** and verifies the
same worker and a full bucket during delivery. It selects the flag
again to check the count during the empty return and the disappearance
of the button after work resumes. The observer saves four local flag
views for visual review. Use this mode alone with `observe` or `shore-fire`.

The launcher shares Forest Watch's exclusive lock, verified restoration and interrupted-run recovery command. The terminal prints the private trial folder under ignored artifacts. After restoring the mod, the launcher runs `python3 -B scripts/qa/bell/check.py TRIAL_FOLDER` to compare the recorded phases, resumed job, flag, pine and both tanks with the saves. This check is intentionally specific to the fixture and checkpoint. Missing a transient phase during sampling also fails the check. Inspect the trial locally before drawing conclusions. Keep all saves and logs private.

## Reload comparison on Timberborn 1.1.2.9

The controller paused the flag on the way to the fire. At fire tick 846 the native save held one Water in the original volunteer’s equipment, a return order for the medium tank and no delivery order. The control continued to tick 866. A fresh game process loaded the exact checkpoint and ran the remaining 20 fire steps. On reload the worker released the saved route, kept the bucket through a needs break and took a new route to the same tank. In each case the small tank stayed at 18 and the medium tank went from 279 to 280. The intake kept its identity and credit. The worker had no bucket or return order left at the end.

With normal weather the two final wind vectors differed. Four packed fire cells and ten transport cells differed. With the next wind change postponed past the trial, all 115,000 cells in each field matched. The check requires exact field equality in steady mode. Under normal weather it reports differences and checks the worker, inventory, fire outcome and intake independently. This comparison aligns fire steps. The host clock and other beaver jobs can advance differently across runs.

To audit a completed restart locally use `python3 -B scripts/qa/bell/check.py RESTART_FOLDER CONTROL_FOLDER`. Use the paired folders from the launcher. A restart may complete recovery without an observable needs break.

## Inspect volunteer equipment

Prefix each command above with `WILDFIRE_GEAR_REVIEW=1` to follow the volunteer
with a close camera. The observer leaves the beaver unselected, samples the
native pail and water renderers in sustained phases, checks their bounds and
saves local frames. The checker requires an empty outbound bucket, a full
approach and an empty return in the ordinary case. Pausing the flag requires
a full return, including after restart. All runs require the hidden idle state.
Brief phases can pass between samples. Inspect the frames separately for hand
contact and clipping. On a delivery the observer also requires one throw, a
tilted pail, visible geometry across the gap and an impact near the pine. It
ignores collapsed triangles and checks that the splash disappears. Paused
workplace and restarted returns must have zero throws.

## Record the final approach

```sh
WILDFIRE_POUR_FILM=1 bun scripts/qa/bell/play.ts observe
python3 -B scripts/qa/bell/film.py TRIAL_FOLDER
```

The film option includes the gear checks. It holds the camera between the
approach and the pine at normal game speed, then returns to the trial speed.
The private observer buffers at most 112 cropped frames and defers JPEG
encoding until the final save. This costs roughly 302 MiB of raw RGB data at
the cap, plus Unity overhead. Keep it out of performance trials. The encoder
requires ffmpeg, checks the trial and the recorded impact, and writes a silent
30 fps MP4 using observed frame times. It refuses to replace an existing clip.
Review the frames before publishing media. Never publish trial folders, saves
or logs.

In the December 12 Mac trials, both the filmed approach and the regular gear
run showed one throw. Both left the pine out with all eight fuel units and
the medium tank at 279. The interrupted return and its cold restart each
showed zero throws and left the tank at 280. All 115,000 cells in each field
matched at step 866 in steady wind. The animation follows the simulation
commit, so the flames start to fade before the visible droplets arrive. These
runs cover a level approach from one direction with a single volunteer.

## Inspect the Fire Bell in motion

```sh
WILDFIRE_BELL_CAMERA=1 bun scripts/qa/bell/play.ts observe
python3 -B scripts/qa/bell/film.py OBSERVE_FOLDER
WILDFIRE_BELL_CAMERA=1 bun scripts/qa/bell/play.ts pause
```

The observer opens the Water menu before play and checks the building’s
actual sprite. The bell camera checks both swing directions on the imported
model, the fixed axle, striker and pull. It records a cropped, silent clip
of the ordinary response starting at the eighth fire step after loading.
Use the bell camera separately from the volunteer camera.

In the December 12 Mac trials the bell came to rest after the volunteer
extinguished the pine. Pausing the donor flag left the fire burning, the
water returned and the bell still swinging after the volunteer went idle.
The keeper stayed at work in both cases. Audio is still open.

## Test a player package

Set `WILDFIRE_QA_PACKAGE` to the extracted Wildfire directory and leave
`WILDFIRE_QA_COMPUTE` and `WILDFIRE_QA_EFFECTS` unset. The observer builds
against the packaged assemblies. Each audit compares the archived files with
the package hashes, allowing only the private observer DLL as an extra file.
Use the same package for each restart.

## Shore brigade without tanks

Use the same pinned settlement and bundles as above. The launcher removes only
the two unreferenced tanks from a disposable copy and postpones one wind roll.
Run each command with the game closed. Keep the ID printed by the second run.

```sh
bun scripts/qa/bell/play.ts shore-fire
bun scripts/qa/bell/play.ts shore
bun scripts/qa/bell/play.ts resume SHORE_ID
bun scripts/qa/bell/play.ts salvage SHORE_ID
```

On Mac Experimental 1.1.2.9 the first volunteer put out the pine at step 10
and resumed work at step 12. Pausing the workplace after pickup instead left
one Water on the worker at save time. Both uninterrupted and restored returns
ended at tick 866 with one Water in the bell, none on the worker, the same
intake credit and identical fire and transport fields. The salvage run loads
the stocked bell and deletes it through the native entity service on the
copy. Exactly one Water appeared in recovered goods.


## Follow a successful delivery across a reload

Use the same Mac player package for both launches. The first trial starts
without the legacy field or either tank and lights one pine. Start the
second from its loaded approach, leaving the workplace active.

```sh
bun scripts/qa/bell/play.ts delivery
bun scripts/qa/bell/play.ts resume DELIVERY_ID
```

Check the warning against the staged English text and the burning cell.
The observer selects the flag, then the bell, and uses **Show volunteer**.
It checks the selected worker's bucket, water, marker, duty text and
ordinary cargo row during collection, delivery, the empty return and
release. On reload it selects the saved runner again. Inspect the local
screenshots for clipping and marker placement. The closing save must
show the same worker back at the flag and no extra water in the bell.

On Experimental 1.1.2.9 the 0.1.0.83 kit issued the warning at step 1.
The volunteer left at 3, carried water at 9, put out the pine at 13
and ended duty at 15, including after restarting at 9. At 25 the
uninterrupted run had one extra newly sprouted birch, 33 tiles away
on the map’s Y axis. Its base was the only different fuel cell.
The delivery comparison reports these births separately and requires a
new native sapling on a previously empty, cold, dry tile outside the
incident. Transport must match exactly. The ordinary paused return trial still
requires identical fields under steady wind.

With the revised warning on the same kit, selecting the staffed bell
showed the runner collecting water and **Show volunteer** selected the
lumberjack. Both branches finished with identical fire and transport
fields, the same water intake credit and the same native job. The
bucket marker and duty line cleared when the volunteer was released.
The ordinary cargo row reappeared.

## Lose the only return destination

Use the ID printed by `shore` above, then use the new ID printed by `remove`.

```sh
bun scripts/qa/bell/play.ts remove SHORE_ID
bun scripts/qa/bell/play.ts held REMOVE_ID
```

The first replay removes the empty bell while the selected volunteer is
returning. The second loads that save with no bell or tank. After six fire
steps the observer places a finished, empty bell across the path from the
rubble. It never assigns a worker or moves water. Check the holding and
returning messages against the same volunteer, then compare the panel with
the job Timberborn assigned after the deposit.

On Mac Experimental with playtest 0.1.0.39, the volunteer kept one Water
through demolition and reload, found the replacement and deposited it once.
Timberborn hired that beaver as the new keeper. The panel showed the keeper
role once the bucket was empty. The test also accepts an ordinary worker
with the brigade row hidden. Intake credit stayed unchanged.

## Check current saves separately

The original pinned pine uses Wildfire's legacy fire field. To exercise the
same return with current material ownership, run these commands in order.

```sh
bun scripts/qa/bell/play.ts fresh
bun scripts/qa/bell/play.ts resume FRESH_ID
bun scripts/qa/bell/play.ts remove FRESH_ID
bun scripts/qa/bell/play.ts held REMOVE_ID
```

On a disposable shore copy, `fresh` omits only the legacy WildfireRuntime
singleton in addition to the tank and wind changes above. It keeps the
district, bell, workers and fuel sources. The observer checks that the pine
starts cold and requests one conditional ignition. Check for new-world
initialization, then saved-world initialization on reload.

Set `WILDFIRE_BELL_INCOMING=1` for the `resume` and `held` commands
to inspect the receiving bell. While the volunteer has a loaded return
route, the observer selects that bell, checks the incoming count and a
single blue pin, then uses **Show volunteer** to find the same beaver.
The `resume` branch also checks that the button, pin and incoming count
clear after one Water arrives. Keep the local captures private.

This extra UI review pauses the game twice. In two fresh comparisons
Timberborn grew a distant pine on only one side, once in the control
and once in the restart. The review reports raw differences before
checking them. For this review of a fresh start only, a cold, empty
tile may gain the exact fuel bits of a new distant pine or birch in
the native save. Its water must match the checkpoint in both runs.
All transport cells still have to agree. Leave the option off to run
the original exact comparison.

On Mac Experimental 1.1.2.9 with playtest 0.1.0.39 the worker had a paid
bucket at step 9. Both runs ended at step 25 with one Water in the bell,
unchanged intake credit and identical fire and transport values across all
165,000 cells. Separately, removing the empty bell at step 9 left the same
worker holding the Water at step 15. After a restart, a replacement placed
at step 21 received that Water by step 29. The worker became its keeper.

### A selected volunteer with nowhere to return water

Check `held.png` and `held-side.png` from both `remove` and `held`.
Both views show the same paused moment. A pine can hide the volunteer
in the first view even when the bucket pin passes the pixel check.
The side view lets us check the position of the pin above the beaver.
The launcher checks the files after exit because Unity can still be
writing them when the camera moves. Older recordings have one view.

With the only bell gone, the worker can leave the
brigade and still have one Water in equipment. In an archived 0.1.0.42
reload the panel described the water but the visible beaver had no bucket
marker. The development replay showed one blue bucket after demolition
and again on reload. The panel explained how to make room for the return.
At step 30 the replacement held one Water, the marker was gone and the
same beaver's panel showed the keeper role.

The pin follows selection. It does not put a former runner back on the
crew or force a carrying animation during another job. The audit checks
the saved owner, return intent, water balance, visible pin and deposit.

### Check the actual bucket drawings

The optional screenshot comparison uses FFmpeg to read the private
1920×1080 PNGs at the Mac reference UI scale. Pass the folder from the
matching trial. Run the normal save, actor and panel checks separately.

```sh
python3 -B scripts/qa/season/bucket_pixels.py delivery PAPER_BANK_MARKERS_FOLDER
python3 -B scripts/qa/season/bucket_pixels.py cancel RESERVE_FOLDER
python3 -B scripts/qa/season/bucket_pixels.py held REMOVE_OR_HELD_FOLDER
python3 -B scripts/qa/season/bucket_pixels.py resume RESUME_FOLDER
```

The comparison groups the solid gold, blue and dark pixels of each
marker. It checks the size and the center of the pail to distinguish a
filled bucket from an empty outline. Changes to the palette, UI scale
or renderer may need a new reference. The frames alone cannot establish
worker identity, water payment or how the animation looks in motion.

The archived 0.1.0.41 delivery showed empty, full, empty and then no
bucket. On 0.1.0.31 a cancelled delivery kept its blue fill on the
return trip. The bell view showed two distinct empty buckets and one
full bucket. Neither the keeper nor the released volunteer had a pin.
The missing marker in the 0.1.0.42 held-water case failed this check.
Both development captures for the 0.1.0.45 fix passed.

When checking a pan, put three volunteers on the same path near a
side of the screen. The pins should move inward as a group and separate
again when the camera moves back. At two UI units from the left edge,
the former layout placed the centers at −35, 2 and 39. The bounded
layout puts them at 16, 53 and 90. The layout tests cover both sides,
a distant worker and a selected beaver before the overlay has a width.
These coordinates describe the layout. Check the rendered frame for
obstruction by other panels separately.

On Mac 0.1.0.46 a paused camera pan placed a fetching volunteer at
0.29% of the viewport width. The pin stopped at the left edge and the
image check still recognized the complete empty bucket. The three-worker
bell view separately showed two empty buckets and one full bucket.
Cancellation kept the full bucket visible until return. The keeper and
released volunteer had no marker. In the shore delivery trial the same
volunteer showed empty, full, empty and then no pin. The brigade made
two shore throws and drew no tank water during that trial.

The standard `resume` trial selects the original volunteer. Timberborn can
interrupt the walk while the worker keeps the filled bucket. After six
stable frames the observer checks the selected beaver, translated status
and pin against the inventory. A holding frame is optional because the
worker can resume immediately. The loaded return and deposit are required.

On macOS 0.1.0.47 and 0.1.0.71 the shore volunteer held the bucket after reload, walked
back with it and lost the pin and duty row after depositing it. Both the
continuous and resumed runs ended with one Water at the bell, no tanks,
matching intake credit and identical fire and transport cells. Removing
the bell and reloading without storage preserved the full pin. The same
beaver returned one Water to a replacement and became its keeper.
On 0.1.0.71 the separate salvage replay recovered exactly one Water
when the stocked bell was demolished.
