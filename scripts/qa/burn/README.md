# Plan a burn

Use the Demolition menu in a normal settlement. Select a tree or drag across
several objects. Review the wind, nearby fuel and how many ignition points
are outside response range, then choose Cancel or Light fire. A wet base is skipped.
New orders smoke for five fire steps before sparking on step six. Check
the saved countdown at steps one, two and five. The fuel should remain
cold and intact. Old orders without a countdown spark on the first step,
or on the second for an order ending in `/smoke`.
The normal fire rules determine what catches and what survives.

For a private tester build, set `WILDFIRE_QA_PACKAGE` to the extracted
Wildfire directory. The observer compiles against both packaged assemblies.
Only BurnObserver.dll is added to the disposable copy. Use the same package
on restart. The review checks the count against the actual Bell entrance,
including when the Bell is paused.

The current grove has **three mature pines and one young pine**. At 21%
growth the young pine has eight fuel at its base and none above, for 80
units across the grove. Earlier results below used 96 units. The
`tree-layers` marker selects the current expectations for a trial, including
the saved growth fraction. A newly spawned tree in the burn area still
fails strict replay comparison.

In the fixed clean grove, expect smoke at tick 1888 and the first fire
alert focused on the pine at tick 1893. Changing the spark tick changes
the deterministic burn rolls. At step 120 the clean grove had 67 ash,
eight smoke units and no burning fuel.

## Reproduce the comparison

Run one command at a time on the development Mac with Steam open and Unity
and Timberborn closed. Accept the usual mod prompt. The launcher uses the
shared QA lock, a checksum-pinned copy of the private settlement, release
assemblies with development QA off, current building data and the installed
Mac shaders. It restores the original mod before checking the local saves.

```sh
WILDFIRE_FIXED_BURN=1 bun scripts/qa/burn/play.ts allow
WILDFIRE_FIXED_BURN=1 bun scripts/qa/burn/play.ts corner
bun scripts/qa/burn/play.ts resume QA-Wildfire-…
WILDFIRE_ROLL_WIND=1 bun scripts/qa/burn/play.ts resume QA-Wildfire-…
WILDFIRE_ROLL_WIND=step-2 bun scripts/qa/burn/play.ts resume QA-Wildfire-…
```

Supply the trial ID from the completed allow run for resume. Without the
environment variable, allow and corner use ordinary weather and staffing.
Use the same parent for all three restarts. The wind trials change only
the next wind change time in a fresh copy, either at confirmation or
after two smoke steps. Timberborn chooses the new wind. A changed
direction should cancel the order on the first step after loading. The
existing wisp can drift, but must clear without igniting the pine.
Check the warning in the first frame and the saved order before and
after the first step. Orders saved before the smoke lead-in keep their
original timing. Two-field orders lack wind data. Five-field orders check
the reviewed wind before striking the spark.
Keep every save and log private.

The fixed comparison postpones the next wind roll past the trial and pauses
the Fire Bell. The observer checks the real tool's selection callback and
native modal events. It bypasses mouse picking. It cancels, saves, confirms,
saves while still paused, then records the countdown, first flame and aftermath
at step 120.
Resume starts a new game process from the confirmed save without touching
the tool. The corner setup deletes just the two side neighbours via the
native entity service in the disposable world. One preparation step settles
material ownership before both tests. This fixture does not measure logging
labor or harvested wood.

## December 13, wind before ignition

The steady reload lit the selected base at step 1. By step 45 all four
pines were dead with 20 fuel remaining. At step 80 the fire was out and
65 ash units remained. With the next wind update due immediately, the
game turned the wind and reduced its strength from 37% to 15%. The
warning appeared on step 1. We saw no fire on the selected pine through
step 120, and all four trees kept all 96 fuel. See the
[paired screenshots](../../../docs/research/grove/breeze143.html).

The steady reload matched the uninterrupted burn on clocks, heat, flame
and transport at eight checkpoints. The strict whole-field check failed
at step 120. Two cells matched a new distant birch in the uninterrupted
run and three matched a new distant pine on reload. Water matched in
all five cells. The diagnostic requires the complete tree profile over
previously vacant space and leaves the exact comparison in place.

Run `python3 -B -m unittest discover -s scripts/qa/burn` for the portable
checks on wind evidence, archive edits and attribution of cold cells.

## December 12, Timberborn 1.1.2.9 on Mac

The same pine received one conditional spark at the base. All crowns
were cold on the first step. The initial wind strength rounded to 37%.

| After 120 steps | Four pines | Two diagonal pines |
| --- | ---: | ---: |
| Adjacent fuel tiles at review | 3 | 1 |
| Downwind subset | 1 | 0 |
| New dead pines | 4 | 0 |
| Fuel spent in grove | 96 | 8 |
| Ash remaining across the field | 65 | 8 |
| Clean ash washed out | 3 | 0 |

The diagonal neighbour kept all 24 fuel units. The selected pine remained
alive with zero base fuel and eight units at each upper level. Death and
fuel depletion are distinct. The two absent neighbours were removed before
the burn. No test here establishes a general firebreak width or net profit.

A cold restart of the four-pine order matched all 165,000 fire cells and
165,000 transport entries at the first and final checks. With ordinary
weather and an active bell, the first step matched but the final run differed
in 17 fire cells and 111 transport entries. Both wind and native worker
timing varied. The fixed comparison isolates simulation replay under those
controls. No claim of identical whole settlements follows.

The first fixed run exposed an obsolete three-assembly check at step 59,
when ash reached water. Timberborn aborted the copied settlement. The fix
uses the shared release profiles before registering washout. The next run
and its restart both completed with three units removed and no added
contamination. These were clean deposits. A live contaminated dose on this
game version remains a separate test.

## Follow ash into soil and water

Compare the steady four-pine control above with each of these on the same build.

```sh
WILDFIRE_BURN_SOURCE=roots bun scripts/qa/burn/play.ts allow
WILDFIRE_BURN_SOURCE=whole bun scripts/qa/burn/play.ts allow
```

These are deliberately synthetic fuel inputs. On the steady copy, `soil.py`
changes only bits 25–27 of the existing four pine bases or all twelve pine
cells. It verifies the uncompressed archive members. Native soil, water,
smoke, ash, fuel quantity and the order are untouched. The whole-tree case
is an extreme. Normal terrain import samples soil at the surface. Neither
test establishes how often ordinary play produces a contaminated crown.

The checker compares the first smoke, native western soil and water, the
settled ash field, the confirmed water dose and the number of location
warnings. It excludes x ≥ 40 because the eastern badwater already exists.
It reads both native layers. A positive water dose measures clean volume
converted at the instant of contact. Water keeps moving between snapshots.
A peak is the highest saved concentration in this region at one checkpoint.

### Five-step ignition, dry grove

On the same steady wind, clean and whole-tree trials both produce 85 smoke
and 63 ash at step 58, then eight smoke and 67 ash at step 120. The whole-tree
trial starts with a contaminated wisp. At step 58, 16 smoke and 49 ash units
carry contamination. By step 120 the residual smoke is clean and 63 ash
units are contaminated. The synthetic grades are temporary. Between steps
25 and 45 the saved upper pine grades fell from seven to zero. Both trials
kept western water clean. These checks precede any deliberate water release.

### Growth-aware grove on Experimental, December 16

The dry grove loses 80 units of wood. At step 58 the field holds 52 smoke
and 43 ash. At step 120 three smoke units remain. The roots-only trial
has 23 contaminated ash units at both checkpoints. Releasing water at
step 100 would now overlap a burning crown. To isolate washout, introduce
three units of clean water beside the grove at step 160.

```sh
WILDFIRE_RIVER_STEP=160 bun scripts/qa/burn/play.ts allow
WILDFIRE_RIVER_STEP=160 WILDFIRE_BURN_SOURCE=whole bun scripts/qa/burn/play.ts allow
```

The observer saves the dry field before releasing water. The audit checks
the wet base and native water at steps 162, 165 and 172, then the final
water and ash at step 180. It compares the dose with the loss of ash,
the saved washout cursor and warning clock, and the water concentrations.
Shallow water can saturate before accepting the full 0.02 per unit.

### Earlier slower-heat study, December 16

Before sapling layers, the same grove produced two smoke units on its
first step (heat 3). All three dry controls lost 96 fuel and four pines.
At step 58 the field held 84 smoke and 52 ash. By step 120 the smoke had
cleared and 45 ash remained, with 0, 25 and 45 contaminated units for
clean, roots and whole respectively. A step-100 release removed 23 units
in 19 receipts. Only whole-tree ash polluted the water and raised a
location warning. These archived observations use their original checks.

### Earlier river study, December 12–13

The audit identifies this older compute bundle by its digest and retains
the original checks for these archives.

To regenerate the study data, pass the three private trial directories in
clean, roots and whole order to `python3 -B scripts/qa/burn/map.py`. Only
reviewed local tile categories and numeric totals from stdout go to the
board. Diagnostics go to stderr. Keep the underlying files private.

The initial whole-tree trial and its cold restart matched in all 165,000
transport entries at each checkpoint. Both killed four pines and converted
0.50 water units. The strict final fire check failed on eight cold cells.
The uninterrupted save had a new Oak at (68, 7, 2), while the restart had
a new Birch at (2, 29, 12) and Pine at (49, 1, 3). Those native trees
accounted for all eight different fuel cells. The restarted settlement had
also advanced one extra native tick by step 25. The original dispatcher
accumulated frame time and discarded its remainder on load.

After tying fire dispatch to the native tick and persisting its fractional
interval, both whole-tree runs advanced exactly 200 native ticks over 120
fire steps. The paused order stored 0.2 seconds and restored it. Time,
heat, burning levels and transport matched across the full grid at the
queued order and steps 1, 25, 45, 58, 59, 80 and 120. Both produced a
single runoff warning at the same river location, 25 removals and 0.50
converted volume. Water concentrations differed slightly at step 58.

The strict check still reports three different cold cells. Timberborn grew
a blueberry bush at (53, 0, 2) only on replay and a birch at (7, 46, 16)
only in the uninterrupted run. The checker reports native plant differences
and keeps the full-field failure visible. The fire clock fix does not
synchronize the host's plant spawning.

## Water moving into a burning stand

Run the steady dry control above, then these independent copies.

```sh
WILDFIRE_RIVER_STEP=4 bun scripts/qa/burn/play.ts allow
WILDFIRE_RIVER_STEP=5 bun scripts/qa/burn/play.ts allow
WILDFIRE_RIVER_STEP=25 bun scripts/qa/burn/play.ts allow
WILDFIRE_RIVER_STEP=30 bun scripts/qa/burn/play.ts allow
WILDFIRE_RIVER_STEP=5 WILDFIRE_SMALL_PULSE=1 bun scripts/qa/burn/play.ts allow
python3 -B scripts/qa/burn/flow.py "$dry" "$early" "$late" "$small"
```

Use step 4 to check the spark itself. For the layer comparison, pass the
dry, step 5, step 25 and small pulse trials to `flow.py`.

With the five-step smoke lead-in, the step 4 release reaches the base
on step 6 and blocks ignition. The order clears without a fire alert.
A step 5 release lets the base catch on step 6 and puts it out on step 7.
The smaller pulse leaves a film below the 0.01 uptake threshold on step 7,
so the flame lasts until step 8. All three trials keep all 80 fuel units
and all four pines alive through step 120.

The observer adds 3 units of depth (0.5 for the pulse) to one dry native
column east of the ignition after the indicated fire step. It leaves the
trees, terrain, wetness and fire alone. This measures the response to
liquid contact independently of construction, pumping or storage costs.
The checker reads actual saved column depth at the ignition elevation,
wetness per height, fuel, flame, native tree identity, mortality and
flooding stress. In-frame water samples may precede completion of the
native tick, so exact depths can differ from the following saved column.

The step 25 and 30 trials both have two burning bases at step 25.
Releasing water then put both out by step 27 and saved all four pines
with 79 of 80 fuel units. Waiting until step 30 let fire climb above
the water. At step 120 a single layer was still burning above a wet trunk.
By step 180 the fire was out. The three mature pines died and the young
pine survived. The stand retained 23 fuel units, including wood on dead trees.

In older recordings with immediate ignition, the step 25 release already
left fire above the water. The original 24-unit fuel check still applies
to those layered groves.

Earlier trials used four full-height fuel columns. Before live contact, the early flood
reached the trunk by step 7 while the fire cell still had zero wetness.
The four trees died. With live contact on 33698c75 the early fire was
out by step 7. The late release left fire above four wet bases at step
37. The dry, early, late and smaller early runs respectively left 0, 95,
16 and 95 of 96 fuel units at step 120. All 12 watered pines were still
alive then. The smaller pulse left three wet bases in the fire model even
after the ignition column emptied and native flood stress cleared.
The gate continuation below now checks passive drying. A damaged
canopy can still look intact. Timing here is a controlled comparison on this map,
not a general water budget.

## Comparing update work

After auditing each completed whole-tree contamination trial, run
`python3 -B scripts/qa/burn/timing.py "$before" "$inventory" "$sparse"`.
This requires all 120 dispatch and follow-up pairs between the paused
order and final save. Median and nearest-rank p95 include preparation,
dispatch, delivery, ash synchronization, ash effects, beaver processing
and completed events. Capture, reread and planning are nested diagnostics.
These figures exclude other game work and cannot be converted into FPS.

| Build | Median ms | p95 ms | Capture + reread median ms | Planning median ms |
|---|---:|---:|---:|---:|
| 13231f1e | 138.5 | 230.5 | 61.3 | 13.4 |
| 66c9cb96 | 130.3 | 224.2 | 49.5 | 13.9 |
| b8c6c580 | 117.8 | 214.0 | 51.9 | 6.9 |
| 33698c75 with flood contact | 118.3 | 214.8 | 51.9 | 6.7 |

One run per build, 100 × 50 × 33 field. Reusing checked inventory
declarations reduced repeat reads. Exact sparse owner checks and deferring
movement indexing reduced planning. A separate retained planning buffer
prototype measured 120.7 ms median and 213.4 ms p95 while holding about
3 MB more memory, so it was discarded. The remaining hitch is substantial.

All four runs agreed on the fire clock, heat, burning levels and transport
across 165,000 cells at the paused order and steps 1, 25, 45, 58, 59, 80
and 120. Cold packed fields differed in up to five cells. Each run had
25 washouts, 0.50 pollution volume and 82 units of settled ash.

## A finite pond behind a native floodgate

Run `WILDFIRE_GATE=open bun scripts/qa/burn/play.ts allow` and repeat with
`closed`, `late`, `half` or `pulse`. In a fresh copy the observer validates
the native placements, creates three finished levees and a finished
Folktails floodgate, sets its height to 1 and adds 0.9 depth to the single
empty tile behind it. This bypasses construction labor and supply. The
pond and its walls are in the confirmation save. A resume reuses them.
After confirmation the observer only calls the native height control.
No water is added, removed or aimed at a tree. Actual position, flow
and persistence are checked in the settlement saves.

The closed pond kept 0.822 depth at step 120. All four pines died. The
gate ran out of modeled fuel but stayed in place and held back water.
Lowering to 0 at step 5 left 95 of 96 pine and 9 of 9 gate fuel units.
Waiting until step 25 left 16 and 3. Setting height 0.5 or immediately
raising again on step 6 also saved 95 pine units. Neither retained a
half-filled pond in this very small reservoir. The height control does
not meter an exact dose. These comparisons used the native API in
Timberborn 1.1.2.9, steady wind and a paused Fire Bell.

### Selection and continuations

Use `WILDFIRE_GATE_PANEL=1 WILDFIRE_GATE=late bun scripts/qa/burn/play.ts allow`
to select the pine and gate in turn. Reload with
`WILDFIRE_GATE_CONTINUE=1 bun scripts/qa/burn/play.ts resume QA-Wildfire-…`.
This loads the late trial at step 45 or the pulse trial at step 120, without
a second order, construction, filling or gate command. Use
`python3 -B scripts/qa/burn/gate_board.py "$open" "$closed" "$late" "$half" "$pulse"`
for board totals only.

In the late trial the selected pine read 11/24 at step 37 with a wet base
and flames overhead. The gate read 3/9 at step 101. The original status
reported a closed gate when its height was zero. The revised status names
the damage and leaves gate position to the native control.

With 11 cells burning at step 45, reloading used to restart ash removal
at the first eligible cell. Three transport cells differed by step 58
and four by step 59. After persisting the last washed index (21124 here),
heat, flame, transport, washout position and local fuel matched the
uninterrupted run at steps 58, 59, 80 and 120. Of the 52 ash units removed,
16 were removed before the save and 36 after. Five cold cells differed
elsewhere at the final checkpoint. The comparison makes no claim of whole
settlement determinism.

The short pulse continuation loaded a wet pre-cursor save and ran a
further 288 fire steps. Native day progress moved from tick 4697 to 4696
on load. Timberborn converts the saved day fraction back to an integer
tick. The probe allows that exact truncation and reports it. Fire tick
2007 and phase 0.8, the complete packed field and the water column
matched before unpausing. After 24, 72 and 120 further fire steps the
base measured two, one and zero wetness bands. The trees kept 95 fuel.

## Native automation

Run `WILDFIRE_GATE=sensor bun scripts/qa/burn/play.ts allow` and repeat with
`sensor-sill` and `unwired`. Place a Heat Sensor two tiles south of the
ignition. Leave its default comparison (exposed heat ≥ 6) intact. The
floodgate has ordinary height 1. Only the first two cases connect the
native input. The observer leaves the gate alone after setup. Check the
output and input at every fire step and verify the settings and water in
the saves. The instrument samples the last settled field.

On Experimental 1.1.2.9 with layered trees, both connected gates received
one signal spanning steps 12 and 13. Both fires were out by step 13.

| Connection | On height | Pond depth at step 120 (start 0.90) | Pine fuel left | Live pines |
| --- | ---: | ---: | ---: | ---: |
| Disconnected | 0 | 0.82 | 0/80 | 0/4 |
| Fully lowered | 0 | 0 | 79/80 | 4/4 |
| Partly lowered | 0.85 | 0.38 | 79/80 | 4/4 |

Restart either connected run with
`WILDFIRE_GATE_CONTINUE=1 bun scripts/qa/burn/play.ts resume QA-Wildfire-…`.
The step 12 save has an active signal and moving water. Verify the paused
circuit and field exactly. Compare steps 13, 14, 15, 17 and 25 with the
uninterrupted run. The native day clock lost one tick on both loads through
fractional day truncation. Require identical elapsed ticks, fire phase,
heat, flame, transport, gate connection and local fuel. Report distant
cold pine births separately. Keep pond and root wet/dry agreement and
depth differences below 0.000001 through step 17 and 0.00001 at step 25.
Largest observed differences were 0.00000193 fully lowered and 0.00000016
partly lowered.

For the art and controls, run `bun scripts/qa/automation/play.ts Folktails`
and repeat with `IronTeeth`. Review the toolbar, native comparison panel and
lamps alongside the Depth Sensor, Power Meter and Timer. The Iron Teeth fixture
starts beside an active fire. The Folktails fixture starts cold. Set
`WILDFIRE_QA_PACKAGE` to use the exact player assemblies and bundles.
Both sensor pairs sit on a flat terrace. Check the 25 highlighted tiles
centered on the selected instrument. The neighboring sensor must not add
an extra strip. Compare the smoke and other screenshots to check that the
highlight moves by one tile when selection changes.

### Independent air signals

Run `WILDFIRE_GATE=air-early bun scripts/qa/burn/play.ts allow`. Two adjacent
Air Quality Sensors monitor the same fire. Smoke ≥ 3 and a Depth Sensor feed
a native AND Relay controlling the floodgate. Smoke contamination > 0 feeds
a separate Indicator. The gate stands at 1 m when the relay is Off.

| WILDFIRE_GATE | Depth above floor | Gate height when On |
| --- | ---: | ---: |
| air-low | > 0.50 m | 0 m |
| air-sill | > 0.50 m | 0.50 m |
| air-notch | > 0.50 m | 0.85 m |
| air-early | > 0.80 m | 0.85 m |
| air-high | > 1.00 m | 0 m |

The depth test controls the signal. Water keeps moving after it switches
off. Compare first wet step and final pond depth separately. The high
setting blocks the release. Repeat with `WILDFIRE_BURN_SOURCE=roots` or
`whole` to seed contamination in the bottom or all three pine layers on the
disposable copy. Check both readings, output, gate input and alarm at every
fire step and corroborate wiring and signals in the checkpoint saves.
Screen captures can land a frame later than a signal transition.

Use `WILDFIRE_GATE_CONTINUE=1 bun scripts/qa/burn/play.ts resume QA-Wildfire-…`
on an air-high trial to reload at step 4. Compare all 77 signal samples
through step 80, allowing under 1 mm of depth drift. At seven checkpoints,
also compare heat, flame, transport, local fuel, clocks and wiring.

## Volunteer water access

Use the private four-pine settlement and the usual guarded launch above. Run
one trial at a time. The keeper stays at work and the lumberjack flag already
accepts volunteers. The observer never selects the worker or chooses a route.

```sh
WILDFIRE_STAFFED=empty bun scripts/qa/burn/play.ts allow
WILDFIRE_STAFFED=pond bun scripts/qa/burn/play.ts allow
WILDFIRE_STAFFED=shallow bun scripts/qa/burn/play.ts allow
WILDFIRE_STAFFED=last WILDFIRE_CREW_FILM=1 bun scripts/qa/burn/play.ts allow
WILDFIRE_CREW_STEP=5 bun scripts/qa/burn/play.ts resume QA-Wildfire-…
WILDFIRE_CREW_STEP=7 bun scripts/qa/burn/play.ts resume QA-Wildfire-…
WILDFIRE_CREW_STEP=9 bun scripts/qa/burn/play.ts resume QA-Wildfire-…
WILDFIRE_CREW_STEP=10 bun scripts/qa/burn/play.ts resume QA-Wildfire-…
WILDFIRE_CREW_STEP=9 WILDFIRE_RECALL=1 bun scripts/qa/burn/play.ts resume QA-Wildfire-…
```

Each version digs one tile at (25,14). Empty starts dry, shallow adds
0.10 m, last adds 0.21 m and pond adds 0.90 m. River leaves terrain intact.
Replay a completed pond or last trial. Steps 5 through 10 sample the
walk to the pond, the withdrawal, the loaded approach and the walk home.
Use the phase in the actual checkpoint when repeating a cancellation.
The recall option withdraws workplace consent while paused after loading.

### One remaining bucket, December 12

A 0.10 m pond used to strand the volunteer at a dry intake until the
target became unsafe. After the supply check, the volunteer chose the
river immediately. The first throw reached the tree at step 15 and a
second pine was burning. All four died. With 0.21 m the intake drew
0.200000033 m on step 7 and the pond was dry by step 8. The bucket
arrived at step 10. All four trees survived with 95 of 96 fuel remaining.

Before receipt persistence, reloading the deeper pond after withdrawal
lost the pending credit and restarted recruitment. Three pines died.
After the fix the 0.90 m run ended at 0.6225492 m with one application.
The step 5 and 7 restarts delivered on step 10. The step 10 restart
walked home without another delivery. The day clock lost a tick in the
step 5 and 10 replays. A remote pine and birch accounted for five cold
cells on the step 7 replay. A remote pine accounted for three on the
step 10 replay. The audit reports only newly grown distant trees over
previously empty space separately. All heat, flame, local fuel, water
bands and transport must match. The 0.21 m step 7 replay matched the
uninterrupted field and transport exactly at the final comparison.

For the cancellation control, load step 7 of the last-bucket trial with
`WILDFIRE_RECALL=1`. The first run left a stale return assignment on an
empty bucket. With the fix the worker went idle, the original intake held
0.200000033 m through the end, the pond dried up and nobody threw water.
A loaded bucket still needs its return assignment.

### Earlier full-quantum requests

On Dec 12 the two filmed runs first delivered at fire steps 15 and 11.
The river trip switched to a reachable side of the same tree. By then fire
had spread. The empty case lost all four trees. The pond saved all four
and 95 of 96 fuel units. Both pond resumes applied once on step 11, with
identical final packed cells, transport, intake credit and pond depth.
Timberborn's day clock truncated by one tick on the step 10 load. Fire phase
was unchanged. The recall case returned one Water to its bound tank.
The audit checks the actual private saves. These timings depend on native
workplace arbitration and the settlement layout.

Prefix an initial launch with `WILDFIRE_CREW_FILM=1` to buffer up to 112
cropped game frames from step 4, then use
`python3 -B scripts/qa/burn/film.py TRIAL_FOLDER`. The silent MP4 uses
measured frame times. Capture overhead makes these runs unsuitable for
performance comparisons. Keep the trial private and review any media before
publication.
