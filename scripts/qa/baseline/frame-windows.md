# Measuring a skip across a whole native tick

Use the [paired phase replay](README.md) and inspect `frameWindows` in
the JSON from `phases.py`. Both runs must have the new recorder or both
must predate it. For one experiment at the normal three-in-five cadence
with at most one native tick per frame, run
`python3 -B scripts/qa/baseline/frame_windows.py TRIAL TICKS`.

The recorder writes two files after sampling. The stopwatch in
`native.tsv` measures time between callbacks. A callback can move later
in one frame and earlier in the next. In `unity.tsv` each row holds the
Unity frame number, the frame of the last native tick and
`Time.unscaledDeltaTime` in microseconds. Frame F+1 reports the time
since frame F started. Neither clock measures monitor presentation.

For each native tick, take the longest interval from its frame up to
the start of the next tick's frame. This catches work moved to a later
frame. The callback calculation uses the gaps enclosing the same tick
sequence. Omit the final tick because it lacks a following boundary.
The speed report also omits ticks 96 and 192, where speed changes partway
through the window. That leaves 95 complete windows at each speed.

Within `unity`, `over25` counts each window with at least one frame
lasting 25 ms or more. The first long frame determines its group.

| Field | Which windows count |
| --- | --- |
| `tickFrameOver25` | The tick frame ran long. |
| `laterOnlyOver25` | The tick frame finished under 25 ms and a later frame ran long. |
| `nextFrameFirstOver25` | The first long frame came immediately after the tick frame. |
| `nextFrameOver25` | The next frame ran long, even if the tick frame also ran long. |

Only the first two counts add up to `over25`. A one-frame window has
no next frame. The next tick starts its own window.

`intervalsOver25` counts every long frame, including repeat occurrences
within a window. `excess25Ms` sums the time above 25 ms across those
frames. It measures severity at that threshold. A long frame later in
the window can have other causes.

## Where the callback landed before the tick

In the paired report, `scheduledByPriorShift` compares consecutive
scheduled ticks at the same speed. Subtract elapsed Unity frame time
from elapsed stopwatch time to track how the recorder callback moves
within the frame. The starting offset is arbitrary. For each tick,
take the median offset of the four frames immediately before it.
Skip the comparison if either sample would include a native tick.
This keeps the current tick’s own duration out of the grouping.

Each speed has at most 56 comparisons. Group shifts larger than 5 ms
in either direction separately from smaller changes. Each group includes
the same Unity measurements as a complete speed segment. Check `over25`
before interpreting a low `tickFrameOver25` count.

In one Mac .270 replay at 3×, all 56 comparisons stayed within 5 ms.
Only five tick frames ran long. In the other 51 windows the next frame
ran long. A second run of the same package had 31 affected windows
among the 56 comparisons, all on the tick frame. Both matched the same
recorder-only control on the clock, display and 289 population readings.

When comparing builds with `phases.py --previous`, the
`changeFromPrevious` report pairs windows by tick. If both windows
ran long, `tickToLaterOver25` counts a change from a slow tick frame
to a slow frame later in the window. `laterToTickOver25` counts the
reverse. Neither counts as a gained or lost slow window. These counts
describe timing and cannot identify which work caused the delay.

On the same day 452 colony, Mac .264 had a long tick frame after
61 of 62 later shifts and 14 of 62 earlier shifts. The matched
recorder alone shifted that far only twice. On .262 all 168 player
comparisons stayed within 5 ms, yet 61 tick frames still ran long.
The shift helps distinguish runs with similar simulation costs.
It cannot establish the cause of a stall or a version regression.

## Did a skip move to the next native tick?

Use `frameWindows.firePeriods` to compare the recorder alone with Wildfire.
With `--previous`, `changeFromPrevious.firePeriods` compares the two Wildfire
builds. Each period starts at a scheduled tick and ends just before the
next scheduled tick at the same speed. That leaves 56 complete periods
per speed. Across the sweep, 111 of 168 include an intervening native tick.

A period counts once if any Unity interval reaches 25 ms. The first such
interval determines whether the skip fell in the scheduled window or the
intervening one. When both recordings had a skip, `scheduledToBetweenOver25`
and `betweenToScheduledOver25` count changes in that placement.
`previousOnlyOver25` and `currentOnlyOver25` count periods affected on just
one side. For the recorder comparison, the recorder is the previous side.

The day 452 replays show why the distinction matters. These counts use
the same 168 starting ticks in both columns.

| Mac run | Scheduled windows ≥25 ms | Whole periods ≥25 ms |
| --- | ---: | ---: |
| Recorder alone | 0 | 0 |
| .269 | 93 | 125 |
| .270 first | 162 | 162 |
| .270 repeat | 105 | 118 |

The three slow frames in the recorder run were all in the first native
tick window, before the first scheduled tick.

In the repeat, 12 periods had their first skip in the scheduled window
where .269 had it in the intervening window. Five moved the other way.
The two runs of .270 differed by 44 affected periods. This variability
precludes attributing the seven-period difference between .269 and the
repeat to a code change. Use the individual frame counts to check for
multiple skips within a period.

## When a slow frame follows a tick

The day 452 replay on 0.1.0.261 matched all 289 population readings
(92 adults and eight children), the native clock and the recorder code
against recorder-only Timberborn. Both runs used Mac Experimental
1.1.2.9 at 1920×1080 with VSync. The table groups each speed’s 57
scheduled windows by the first Unity interval to reach 25 ms.

| Speed | Tick frame | Next frame | Later | None | Control with any slow frame |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1× | 15 | 12 | 0 | 30 | 0 |
| 2× | 14 | 35 | 0 | 8 | 0 |
| 3× | 0 | 48 | 0 | 9 | 0 |

In all 35 next-frame cases at 2× the callback gap enclosing the tick
already exceeded 25 ms. The median callback gaps were 30.97 and
19.35 ms. The median Unity intervals were 16.68 and 33.32 ms.
The clocks put the long interval on different sides of the same
boundary. A late Unity interval alone cannot identify which frame
started the expensive work.

A separate replay with stage timings reused the native layout on
those same 35 ticks. On 34 of them the long interval now appeared
on the tick frame. Use the player package for frame pacing and a
separate diagnostic run to locate costs. The extra instrumentation
can affect the timing under investigation.

## Plains before ignition

Two fresh runs used the same Easy Folktails opening with 13 residents
on Mac Experimental 1.1.2.9 at 1920×1080 with VSync. The control ran
Frame Recorder alone. The second used the downloaded 0.1.0.64 package
with the same recorder. Each row counts windows with at least one Unity
interval of 25 ms or more. The last column gives the median paired change
in time between the regular and scheduling callbacks on scheduled ticks,
including the speed boundaries in that timing.

| Speed | Control on scheduled ticks | Wildfire on scheduled ticks | Control between steps | Wildfire between steps | Added time |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1× | 0/57 | 56/57 | 2/38 | 12/38 | 11.43 ms |
| 2× | 0/57 | 57/57 | 0/38 | 3/38 | 10.52 ms |
| 3× | 0/57 | 57/57 | 0/38 | 0/38 | 10.41 ms |

Neither recorded a collection. The clocks agreed on total elapsed time
to within 5 ms over 105 seconds in each run. Control timings differ
across runs. This pair measures one opening on this machine.

## Moving a whole dispatch

A private 3× build alternated immediate work with the same dispatch
requested two Unity frames later in ABBA order. It finished outstanding
native parallel work before taking the later reading. All 104 delayed
steps ran at the intended offset. After eight warmup steps, 360 native
ticks gave the following complete scheduled windows.

| Placement | Windows | Median peak callback gap | Median peak Unity interval | Unity ≥25 ms |
| --- | ---: | ---: | ---: | ---: |
| Late tick | 103 | 32.52 ms | 33.35 ms | 73 |
| Two frames later | 104 | 25.46 ms | 33.33 ms | 71 |

In 58 of the 71 affected delayed windows the longest Unity interval
started two frames after the tick. The callback gap suggested a larger
gain than the frame clock showed. The private change also let entities
advance before sampling. We discarded it and kept the player's original
settled boundary.

## Splitting a synthetic delay

A separate recorder-only replay on the same opening used 11 ms of
synthetic work on ticks when a Wildfire step would have been due. The
private recorder alternated one 11 ms block with 4 ms in the late tick
and two subsequent slices of 4 and 3 ms, in ABBA order. Other ticks had
no added delay. We verified the start and end of each slice against its
callback interval and the sum against the intended cost. No collection
occurred. Omit the first eight step opportunities and speed boundaries.

| Added work | Complete windows | Unity ≥25 ms | Median peak Unity interval |
| --- | ---: | ---: | ---: |
| 11 ms together | 82 | 82 | 33.35 ms |
| 4, 4 and 3 ms | 81 | 69 | 33.32 ms |
| None, on ticks between steps | 108 | 26 | 17.47 ms |

In 48 of the 69 affected split windows, the longest interval began
two frames after the tick. These short slices still produced frequent
skips under this load. This measures the scheduling cost of a delay.
It excludes reading native data, checking that it is still valid and
applying any effects. The standard [budget comparison](budget.py)
now includes Unity peaks for each speed and target when both recordings
have the new clock. Its spread mode uses 2 ms slices.

## What can fit in a quiet step?

These are private diagnostic builds on the same fresh opening at 3×.
They retain the regular game and fire clocks. All shortcuts described
here were removed before pushing. A step with a short frame can leave
much more work for the following step.

### Moving growth to the two existing plant readers

On this stock installation we checked the concrete growth timer and
day cycle for 4,186 trees at startup. We alternated the normal and
worker versions in ABBA order for 360 native ticks. Both versions
checked Unity object validity on the game thread and joined before
allowing other work to change the colony. The worker version also
read the clock and death flag and staged the tree observation.

After the first eight steps we found 69 adjacent pairs with reused
projection and layout, no plant refresh, no growth plan and no
collection. The median paired change in dispatch time was **+0.845 ms**.
Only 11 pairs got faster. All 103 normal and 104 worker windows reached
25 ms. We kept the growth clock on the game thread.

### Removing stages to measure the limit

In 600 native ticks we tried a shorter path on alternate fire steps
after eight warmup steps. We required the same registered entities,
a previously reconciled stationary field and no queued simulation inputs.
Each successful trial kept the simulation step and published its field.
All three omitted the native material check. We rotated through the
three variants and then reversed their order.

| Work retained on the short path | Steps | Median dispatch | Unity ≥25 ms |
| --- | ---: | ---: | ---: |
| Full soil and water capture, moisture exchange and owner checks for workplace closure | 44 | 7.52 ms | 40 |
| Owner checks for workplace closure | 43 | 2.58 ms | 17 |
| Field publication alone within the closure pass | 40 | 0.38 ms | 1 |

The first variant consumed the terrain cache without confirming it.
All 43 measurable following steps reread 65,536 columns and reached
50 ms. Only two of the 83 steps following the other variants reached
50 ms. One collection occurred in the run. The ordinary steps include
fallbacks and this extra work, so they cannot serve as an independent
control.

Two earlier prototypes also exposed dependencies. Requesting a planning
snapshot twice consumed the settled field on the first request and forced
a fresh GPU read on the second. Omitting the entire closure pass left
ash without a settled transport field. Keep one planning callback and
publish the field even when no workplaces need to close.

### Reading water at occupied cells

A second reader checked water depth at the heights occupied by registered
fuel. Only the cells due for passive drying needed soil. It used the
native padded column stride, clipped each reading to its floor and
ceiling, and preserved water command order before appending passive
exchanges. The normal reader supplied every input to the game.

On Plains, 195 of 240 steps qualified for a comparison with the previous
layout. All 195 produced **empty** moisture lists. Even then the normal
reader found 29 material handoffs, including 25 single plant growth
plans. Stable membership and matching moisture alone cannot authorize
skipping the material check.

We then replayed the established 100-resident district through a
badtide. This time we sampled after the complete plan, using the
prior registry with the live water and soil. For every step we compared
the ordered commands to the actual plan and, when ownership changed,
to a second plan without the change. All 711 comparisons matched on
both readings. There were 540 commands on 159 steps, including 172
commands on 56 steps with a handoff. Median time for the extra reader
was 0.53 ms. The three independent save checks passed. This covers
ordinary flood contact and drying in one district. It leaves pending
water deliveries, replacement at a wet cell and changes to the
unowned water baseline unproven.

### Cost with live moisture and field publication

A final 360-tick Plains run used the occupied-cell reader in place of
the material walk and full environment capture on selected quiet steps.
We kept field publication and omitted owner checks when no target was
hot. The same eligibility rules applied. We tried steps 1 and 6 in
each group of eight after warmup so that each had ordinary neighbors.
No collection occurred.

| Relative fire step | Steps | Median dispatch | Median peak Unity interval | Unity ≥25 ms |
| --- | ---: | ---: | ---: | ---: |
| Preceding | 45 | 9.80 ms | 33.37 ms | 45 |
| Short | 45 | 1.84 ms | 17.28 ms | 10 |
| Following | 45 | 10.12 ms | 33.39 ms | 45 |

None of the 45 following steps rescanned terrain columns. One reached
97 ms. Selection favored settled steps, and this experiment omitted
real checks. These measurements establish a useful time target only.
A candidate for players still needs to detect growth, harvest, inventory
and placement changes, maintain exposed water and terrain, and prove
that workplace access stays correct when a building changes.

## Reusing entity lookups

Two private 3× runs on the same opening alternated ordinary and revised
lookups in ABBA order. Each ran for 360 native ticks with no recorded
collection. We excluded the first eight steps and paired adjacent steps
with reused projection and layout, no plant refresh and no tree growth
plan. The first version looked up IDs in the owner list again. Across
72 pairs it added a median 0.026 ms per dispatch. We dropped that version.

With the ID and entity stored together, the median paired saving across
74 pairs was 0.68 ms in workplace closure and 0.92 ms in the whole
dispatch. Closure was faster in 72 pairs and dispatch in 60. The median
peak Unity interval remained 33.36 ms. After warmup, 101 of 103 ordinary
windows and 100 of 104 revised windows reached 25 ms. These timings
include diagnostics. The [quiet step experiment](#what-can-fit-in-a-quiet-step)
omitted checks that this change preserves.

An independent verification replay checked 61 dispatches including
shutdown. All 311,785 owner slots across 60 uses of the table agreed
with fresh registry lookups. Four passes repopulated it. Plant readers
matched the prior revision on 55 passes. A separate in-game registry
invalidated its revision on addition, replacement, removal, reinsertion
and clearing. The audit used an isolated dictionary for these mutations
and left the settlement untouched.

## Comparing whole fire steps

For a single-speed local trace with a repeating ABBA or BAAB experiment,
run `python3 -B scripts/qa/baseline/crossover.py TRIAL TICKS`. The outer
group contains steps 1 and 4 of each four. The inner group contains
steps 2 and 3. Set the allocation before running the game. A regular
trace without an experiment gives a check for timing differences by
position alone. The script cannot tell which code ran in either group.

At normal cadence, three fire steps occupy five game ticks. After eight
warmup steps the report uses multiples of twelve fire steps. This gives
both groups the same number of short and long intervals. It includes
all fallbacks and all frames until the next scheduled tick, even when
the intervening tick has no Wildfire dispatch. The dispatch timer
excludes subsequent delivery. Unity peaks cover the whole interval.
The collection count covers the entire recording.

For a trace starting from a saved Wildfire incident, add `--resume`.
Use a local trial counter starting at one for the first dispatch after
loading, even when the settlement has already run thousands of fire
steps. The tool reads the saved simulation tick and partial fire interval
from the pinned copy. It checks each native update and each logged fire
step against that clock before comparing the complete periods. The
ordinary control and speed sweeps still require pre-Wildfire openings.

### Testing a cheaper check for changes

On Mac Experimental 1.1.2.9 at 3×, we replayed the same 13-resident
opening before any fire. In three private runs we checked predictions
against a full read in the same tick. We tried reading existing plant
objects, then storing direct references grouped by what each reader
needs, then including ruins and checking whether the native positioned
blocks had been replaced. The last version checked model validity,
growth and death on the game thread. Workers compared membership of
component lists, placement, yields, empty stacks and water. We still
read the remaining buildings in full.

In that third run 171 of 216 steps met the initial conditions. The
check accepted 138. None needed a material change or a different
moisture command. It flagged a height change on all 25 steps that needed a material
transfer, including 21 with a single-tree growth plan.
Checking an unchanged list was cheaper, but rebuilding the lists cost
5.27 ms at the median across 38 rebuilds.

A fourth run updated individual entries on small changes, split the
placement check across two workers and actually took the shorter path
on a match. In the outer group, 66 steps used it, 17 tried and fell
back, and 19 went directly to the full path. Both groups kept the
workplace check. No collection occurred.

| Steps 9–212 | Median dispatch | Mean dispatch | Periods ≥25 ms | Periods ≥50 ms |
| --- | ---: | ---: | ---: | ---: |
| Inner, ordinary | 9.30 ms | 10.40 ms | 100/102 | 6/102 |
| Outer, try reuse | 4.75 ms | 8.15 ms | 86/102 | 11/102 |

The median peak Unity interval was about 33.36 ms in both groups.
Eight of the 17 fallbacks reached 50 ms on their scheduled tick.
Other long frames also occurred between steps. This run gives us
a reason to avoid inspecting the whole settlement twice on a miss.
It does not establish a reliable improvement in playback. We removed
the shortcut. It also lacked the full ownership and role checks
required for arbitrary native changes.

### A working colony entering a badtide

We kept the full reader authoritative in a 100-resident colony.
In 711 steps only 129 passed the combined check. None of those
needed different moisture commands or a material transfer. Among
passes, we still had to check a median of 1,031 other objects in
full. Median time for the check was 7.53 ms and the full capture
that followed took 8.15 ms. A change in one building can force both
reads for the entire district. Reuse needs to work per object or group.

The water comparison also ran separately after each full plan. It
traversed liquid in native column order, matched each occupied cell
to the planned baseline, checked the count of exposed liquid cells
and sampled soil for the current drying group. Open soil keeps its
own material even when covered by water. The input lists agreed on
all 711 steps, including 540 commands over 159 nonempty lists. The
saved fields had 663 exposed badwater cells at opening and 783 at
the end. Water reached 72 previously dry fuel cells with the same
owner. This run did not exercise a transfer that changes the required
moisture commands. Keep the existing calculation for incoming fuel.

### Checking individual ruins alongside plants

In a private 360-tick run on the same Plains opening we alternated
the ordinary reader with a prototype that also checked simple objects
in the two plant workers. The game thread still checked block validity
and template names. The prototype saw 537 candidates per step. There
was no collection. These numbers precede the scrap layout change below.

| Steps 9–212 at 3× | Median dispatch | Mean dispatch | Periods ≥25 ms | Periods ≥50 ms |
| --- | ---: | ---: | ---: | ---: |
| Inner, ordinary | 9.41 ms | 10.98 ms | 101/102 | 6/102 |
| Outer, include simple objects | 8.28 ms | 9.50 ms | 101/102 | 5/102 |

Median capture time fell from 7.36 to 6.31 ms. The median peak Unity
interval stayed around 33.36 ms. This saves CPU time but the brief skips
remain.

Two separate verification runs exercised changes on a disposable copy.
The recorder debited one unit of native scrap from a single ruin at
game tick 10. At tick 21 it debited five ruins, including the first one
again. This uses the native yield API directly, without simulating the
worker journey. The fire steps at 6 and 13 each saw the exact owner and
amount changes. At first both steps rebuilt the layout for a yield
amount change. With inert amounts separated from layout, 536 and 532
simple checks still passed. Only one and five body readings respectively
needed replacement. Both steps retained the layout and agreed with
independent full captures. Across the second run, including two steps
during shutdown, 17,178 accepted simple checks matched serial readings.
Full verification runs are unsuitable for timing comparisons.

The native yield and owned ruin tests cover rebinding, changes during
planning, save and restore, and rejection of depletion, disabled yields,
different declarations and non-inert goods from the new shortcut.

### Do faster readers actually prevent skips?

In each twelve-step block, `crossover.py` pairs the first six steps
with the last six. Six fire steps span ten game ticks, so the paired
steps have the same tick spacing and opposite assignments. Each arm
runs first in three pairs. The game continues between readings, so a
harvest or growth change can still affect only one of them.

`paired.medianOuterMinusInnerMs` measures dispatch time within pairs.
A negative value favors the outer arm. `dispatchFramesOver25` counts
long intervals starting on the scheduled Unity frame. The paired
threshold counts use the whole period through the frame preceding the
next scheduled tick, including any intervening tick. A pair with a
long interval in both periods contributes to neither exclusive count.

These Mac Experimental runs used the same Plains opening at 3× before
ignition, with 102 pairs per run and no collections. The outer arm
tried the change. Each of the last three runs compared against the
ordinary two plant readers with water and soil together.

| Change | Median paired dispatch difference | Faster pairs | ≥25 ms only with change | ≥25 ms only without |
| --- | ---: | ---: | ---: | ---: |
| Include simple objects in the plant readers | −1.233 ms | 71 | 1 | 1 |
| Read water and soil separately in parallel | −0.235 ms | 56 | 0 | 3 |
| Split water and soil and add a third plant reader | −0.662 ms | 63 | 2 | 4 |
| Also cache the kind of live check and expected block geometry | −0.748 ms | 59 | 3 | 2 |

The first change shipped in 0.1.0.66. We discarded the other three.
In the third run the median time of the slower plant reader fell from
4.63 to 3.50 ms and the field worker fell from 4.73 to 3.58 ms.
Live game-thread checks alone still took 4.05 ms, before finishing
the material walk and applying results. The median peak Unity interval
remained about 33.4 ms in both arms of all four runs. Extra workers
alone have little room to improve this part of the frame.

In a separate sweep with the downloaded 0.1.0.66 kit and no stage
tracing, 39, 49 and 53 of 57 scheduled windows at 1×, 2× and 3×
respectively reached 25 ms. The recorder alone had zero at each speed.
These counts exclude speed boundaries. The two runs had different
background loads and neither clock measures monitor presentation.

### Growth and moving water

A worker can calculate wetting and drying during the material walk.
Previously any material transfer invalidated that preview and suppressed
the next one. On Plains we tried keeping it for a single dry arrival
and allowing another preview after a single change. At 3× all 12
single-tree growth steps in the trial arm used the preview. The median
time in final validation and moisture planning was 0.465 ms there and
0.955 ms on the ten corresponding growth steps in the ordinary arm.
These are different growth events. Across all 102 pairs the median
dispatch difference was −0.248 ms. A Unity interval of at least 25 ms
occurred in 94 trial periods and 91 ordinary periods.

The final rule checks the cells that changed, independent of batch
size. We tested it in a separate 100-resident settlement crossing into
a badtide. A private observer recomputed each plan with the entire
material transfer and compared the ordered commands before publication.
All 711 fire steps agreed, including 540 commands on 159 steps.

- 533 steps used a preview without a material transfer.
- 75 kept a preview through a transfer. Of these, 37 involved owners
  and 38 changed only the underlying field. The largest batch had 64 cells.
- 103 used the ordinary calculation alongside final validation.

On this trace, 111 of the accepted previews would previously have been
rejected or skipped because of the current or preceding transfer.
The independent comparison adds work. Use these counts for correctness
and coverage only. The timing trial did not show smoother playback.

### Testing which changes need live growth readings

We repeated the event audit with an independent clock reader on Mac
Experimental 1.1.2.9. The private build read each previously short tree
without a queued event twice, alternating the order in groups of four.
One reader looked up the entity and its growth component each time.
The other kept the component link, checking registry revision, entity
identity and liveness, component membership and shared owner cache.
Both read current growth. Each step required identical fractions and
identical sets of candidate IDs before the ordinary settlement check.
Neither reader directed gameplay.

| Observations after startup | Plains at 3× | Established district through a badtide |
| --- | ---: | ---: |
| Intervals | 233 | 710 |
| Owners arriving / leaving | 11 / 0 | 43 / 43 |
| Inventory changes | 0 | 1,061 |
| Yield changes | 12 | 194 |
| Harvest transitions | 0 | 24 |
| Lifecycle changes | 0 | 25 |
| Fuel height changes | 33 | 15 |
| Changes missed by notifications alone | 33 | 15 |
| Changes missed after polling short trees | 0 | 0 |
| Growth readings compared | 332,363 | 328,205 |
| Median first pass, lookup | 3.774 ms | 0.726 ms |
| Median first pass, retained link | 2.523 ms | 0.507 ms |

Each retained body contributes its first material difference per interval.
All 48 silent changes were height transitions. Neither run exercised a
placement change on a retained body. A tree already at full fuel height
could still reset without a notification. Keep the live checks.

The second pass benefited from the first. On Plains, the linked reader
was faster on 117 of 117 turns when it ran second and only 6 of 116 when
it ran first. The timing rows above use only the first reader on each
turn and exclude listener setup. They measure candidate selection alone.
The comparison included extra diagnostics and background work, so these
numbers cannot establish frame savings.

### Rechecking deliveries and harvesting

Inventory changes accounted for 1,061 of 1,319 retained changes during
the badtide trial. The full walk already knows which bodies it replaced.
We carried those positions into the next layout comparison and kept a
live check on every owner's lifecycle state. This does not depend on
a notification arriving.

In a separate 390-tick replay at 3× in an established district, 139
steps could use the immediate predecessor. They replaced 303 readings.
Of those, 32 required material updates across 27 steps. A private build
compared both layout decisions, baseline refreshes and ordered material
updates on each step and ran both support checks. All agreed.

| Median time on eligible steps | Previous | Incremental |
| --- | ---: | ---: |
| Layout comparison | 0.745 ms | 0.196 ms |
| Support validation | 0.822 ms | 0.019 ms |
| Both, measured per step | 1.581 ms | 0.215 ms |

We alternated which method ran first in ABBA order. The combined
time fell in all 139 pairs. The median paired saving was 1.357 ms.
Both measurements exclude the initial walk, constructing the changed
bodies and the rest of the dispatch. The run does not measure a change
in the number of visible skips.

### Comparing the downloaded packages

We repeated the 288-tick speed sweep on two saves with Frame Recorder
alone and with each of the two published Mac Experimental packages.
Each run used Timberborn 1.1.2.9 at 1920×1080 with VSync. Each row
includes 57 complete scheduled windows per speed. The final column
is the median difference from the matching recorder-only tick between
the regular and scheduling callbacks, pooled across the 171 windows.
There was no stage tracing.

| Settlement | Package | Windows ≥25 ms at 1× / 2× / 3× | Long tick frames | Later only | Windows ≥50 ms | Added time |
| --- | --- | --- | ---: | ---: | ---: | ---: |
| Plains Easy, 13 residents | Recorder | 0 / 0 / 0 | 0 | 0 | 0 | — |
| Plains Easy | 0.1.0.67 | 54 / 50 / 52 | 155 | 1 | 8 | 9.13 ms |
| Plains Easy | 0.1.0.68 | 53 / 48 / 51 | 123 | 29 | 2 | 8.93 ms |
| Established district, 100 residents | Recorder | 2 / 0 / 0 | 0 | 2 | 1 | — |
| Established district | 0.1.0.67 | 57 / 57 / 57 | 171 | 0 | 15 | 12.88 ms |
| Established district | 0.1.0.68 | 48 / 50 / 50 | 148 | 0 | 15 | 11.18 ms |

The larger difference occurred in the working district. The longest
frame there in each Wildfire run coincided with its only recorded
collection, at 194 and 183 ms respectively. The recorder alone and
all three Plains runs recorded zero collections. Collection timing
cannot explain the recurring skips.

On Plains the count of long tick frames fell by 32, but the number
of affected windows fell by only four. Counting just the frame with
the dispatch would overstate the improvement. A single run per
configuration with varying background load cannot separate the
effect of the package from other variation.

### Checking completed buildings alongside plants

In a dense Iron Teeth settlement we found 7,936 finished buildings
whose only inventory held construction materials. In a private build,
two workers checked those buildings in the same pass as plants and
ruins. Unity object checks stayed on the game thread. The other arm
used the previous serial checks for those buildings.

The [paired comparison](#do-faster-readers-actually-prevent-skips)
ran for 180 native ticks at 3× on Mac Experimental 1.1.2.9. Of the
108 fire steps, 9 through 104 formed 48 pairs. We kept all fallbacks
and collections in these timings.

| Median | Serial | With workers |
| --- | ---: | ---: |
| Reading native bodies | 38.12 ms | 25.78 ms |
| Complete fire dispatch | 96.02 ms | 83.95 ms |
| Longest Unity interval until the next scheduled step | 144.38 ms | 116.74 ms |

Dispatch took less time in 44 of 48 pairs. The median paired saving
was 12.58 ms. All 48 periods in each arm still included a frame of
at least 50 ms. This instrumented run measures the change on one
particularly dense settlement. It gives no estimate for a fresh start.

In a separate 60-tick replay we checked every accepted site against
the serial reader and repeated inventory discovery. All 277,760
comparisons agreed. The Unity bench also changes stock, disables
the inventory, replaces the site's inventory, renames it and changes
the construction cost. Each change must reject the old reading.

The production implementation then passed an independent 30-tick
settlement audit. It repeated 134,946 successful simple object checks
serially over 18 fire steps, including two steps that reused the layout.
The audit includes ruins as well as completed buildings. Use these
counts for coverage only.

### Dense district with the downloaded packages

We repeated the 288-tick speed sweep in the same Iron Teeth district
with Mac Experimental 1.1.2.9, VSync and 1920×1080. Each row covers
171 scheduled windows across the three speeds, excluding the boundaries.

| Package | Median peak Unity interval | Windows ≥100 ms | Collections |
| --- | ---: | ---: | ---: |
| Recorder alone | 50.06 ms | 0 | 0 |
| 0.1.0.68 | 144.01 ms | 171 | 5 |
| 0.1.0.69 | 116.74 ms | 165 | 5 |

Comparing the same ticks between packages, the regular to scheduling
interval was shorter in 160 of 171 pairs. The median paired saving was
11.89 ms. The median paired decrease in peak Unity interval was 16.69 ms.
These are separate runs with varying background load. Even the recorder
alone shows long frames in this settlement.

### Harvest and replanting

In steps 9–104 of the dense building experiment, 88 steps changed
membership. In 83 of those, only crops arrived or left. The observation
counted 265 arrivals and departures in all. The median step had about
12,470 live bodies. A small number of changes repeatedly triggered
a full rebuild of the historical records.

A private 120-tick replay at 3× built both membership plans from each
observation, alternating which ran first in groups of four. The older
planner reconstructed history for departures or multiple arrivals.
The candidate copied unchanged runs of owners, progress and definitions.
It also checked each retiring damage key at its expected position.

All 67 plan comparisons agreed on owner identity, accounting profiles,
native definitions, natural progress, credits, first activation and
damage by target, including last-hit ticks. These plans admitted 88
owners and retired 115. The comparison covered 835,994 damage records
counting repeated observations.

Of the 67 calls, six admitted a single owner without a departure and
one kept the same membership. Those seven do not compare against the
old full history builder. In the remaining 60 pairs, median planning
time fell from 5.63 to 3.10 ms. The median paired saving was 2.43 ms
and all 60 pairs were faster. These timings cover membership planning
alone. Both versions ran during the trial, so the frame times cannot
tell us whether players see fewer pauses.

### Rechecking workplace access

On the dense Iron Teeth save, a private prototype compared fresh lookups
with verified building and blocker references on every request. All
379,236 comparisons agreed over 44 passes. The initial fill took 16.65 ms
against 6.27 ms for fresh lookups. Later reads benefited from going
second, so we timed the final implementation with one path per step.

A 180-tick replay at 3× on Mac Experimental 1.1.2.9 alternated the paths
in groups of four. We paired steps 9–104 by clock phase as above. Each
optimized pass reused 8,619 links. Median closure time fell from 12.26
to 9.22 ms and was lower in all 48 pairs. Complete dispatch was faster
in 33 pairs, with a median paired saving of 2.24 ms.

Both arms still had a frame of at least 50 ms in every period. The
optimized arm had a 444 ms frame. Step 40 recorded a collection and
spent 320 ms rechecking native bodies and 11 ms on closure. Including
that step, mean dispatch rose from 77.76 to 79.44 ms. This shows a
repeatable saving in closure checks but does not establish fewer
visible pauses or any benefit on a fresh map.

[Compare paired frame windows by added processing time](phase-cost.md)

### Deliveries during harvest and flooding

We ran the dense Iron Teeth settlement for 180 native ticks at 3× on
Mac Experimental 1.1.2.9. On alternate arms of the paired comparison,
a stock change could keep its previous material definition when the
declarations, goods and placement still matched. The registry also
skipped a search for piles exposing water when every occupied cell
had a selected owner. Both arms read the new quantities and updated
the water map.

Across steps 9–104 the candidate reused 602 stock definitions and
avoided 1,093,279 cell visits. None of these steps had an exposed
pile. The registry tests separately move a covering building off
scrap and flood the cell before or after the move.

In 40 pairs both steps changed membership. Median registry time
fell from 5.74 to 4.44 ms. It fell in 38 pairs. The median time for capture
rose by 1.13 ms. Across capture, projection and registry together, the
median paired saving was 0.65 ms and the median paired decrease
in process heap growth was about 623 kB. Heap readings include
work on other threads.

Across all 48 pairs dispatch was faster in 27, with a median paired
saving of 0.88 ms. Both arms had a median peak interval of 117 ms
and at least one interval of 50 ms or longer in every period.
The candidate included a 461 ms frame during a collection. Mean
dispatch rose from 75.77 to 81.51 ms. This measured a saving in
registry work. It did not show smoother play.

A separate verification replay completed 18 fire steps, including 15
with changes to the set of owners. It compared cached definitions with
fresh compilations, checked the exposed cell count against the resolved
map and compared staged material with a full rebuild. The verification
work is excluded from the timings.

### Following surviving owners after a harvest

A crop leaving the native list can shift thousands of later positions.
An experiment tracked the last matching position and looked ahead by at
most six bodies before trying the original position. Every candidate
still needed the same entity reference and a live check. We retained
the mapping for one synchronous walk.

In the dense Iron Teeth colony at 3×, 180 native ticks yielded 48
[paired comparisons](#do-faster-readers-actually-prevent-skips).
The prototype matched 70,648 displaced rows across its 48 steps.
The largest single shift affected 9,209 rows.

| Median time | Original position only | Also check nearby positions |
| --- | ---: | ---: |
| Read native bodies | 25.14 ms | 23.50 ms |
| Verify native bodies | 1.59 ms | 0.96 ms |
| Complete dispatch | 75.17 ms | 72.70 ms |
| Longest frame before the next scheduled step | 116.72 ms | 116.71 ms |

Dispatch was faster in 35 pairs, with a median paired saving of
1.95 ms. Both groups still had a frame of at least 50 ms in every
period. Three collections occurred during the recording.

We checked the resulting implementation in a separate replay over
18 fire steps, 16 with membership changes. On 15 steps it recognized
25,808 displaced bodies in total. We repeated classification and live
material checks independently for each and confirmed the corresponding
slot at final validation. All agreed with the full reader.

In a separate experiment we tried pruning obsolete moisture commands
from a plan made before harvest. Although 47 of 48 experimental steps
could use that plan, the median paired saving at final validation was
0.002 ms. In a 100-resident Folktails replay through a badtide, all 711
plans matched the serial calculation, including 540 commands. None
needed pruning. We retained the original fallback and added tests for
a wet arrival and removal of a drying owner during the same step.

### Comparing water and body changes on the same steps

On Mac Experimental 1.1.2.9 the [paired observer](../season/README.md#check-water-alongside-body-events)
read native water columns and only the soil cells due for drying after each
accepted plan. It passed these readings through the same moisture rules as
the complete field. We checked the input values and the resulting command
order, including fuel moving to wet cells. The full plan drove the game.

In a district of 100 residents crossing into a badtide, all 711 steps agreed.
The comparison covered 132,299 soil samples, 368,186 wet contacts and 540
commands on 159 steps. Three incoming fuel cells were wet. No step had a
pending water command. The transfer test covers a queued bucket separately.
The exposed liquid comparison agreed on all 709 comparable steps, including
62 changes. Steps 1 and 251 lacked a matching prior baseline or terrain
reference and are excluded from that comparison.

The candidate list combined inventory and lifecycle events with live growth
checks. Notifications alone missed 15 changes. Short tree checks caught all
15. Even with no candidates and unchanged membership, 8 of 163 comparable
steps changed exposed water and 27 needed moisture commands. Those sets
overlapped on five steps. Skipping all work when the event queue is empty
would change the simulation.

After startup, reading the reduced inputs and planning took a median
0.519 ms in that district. This is a second read with warm caches.
The ordinary field worker can overlap body checks and also captures
fields used outside wetting and drying. These measurements establish
coverage for these replays. They cannot establish frame savings.

On a fresh Plains Easy Folktails start at 3× we compared 234 steps
before ignition. All 58,606 soil samples agreed. There were no wet
fuel cells or moisture commands. None of 233 comparable steps changed
the exposed liquid baseline. The median reduced read and plan took
1.750 ms. Of 45 changes to retained objects, events missed 33 and the
tree checks caught all 33. There were 186 comparable steps without
membership changes or candidates. This opening alone would have
hidden the need to check water independently.

An earlier Plains trial failed its installed file inventory check after
empty numbered folders appeared. We excluded it and repeated the replay
with a longer wait for Documents to settle before launch. Both accepted
replays passed the original installation and archive checks.

### Rechecking owners after a late change

In a 100-resident Folktails settlement at 3× through the start of a
badtide, 34 of 711 Wildfire steps reached a rebuild after the workers
had already checked the same members against the same registry. A
private timing build alternated reuse and the previous path in ABBA
order over those opportunities. Reusing the checks avoided 65,501
repeated owner checks across 17 rebuilds.

| Reason | Previous / reuse samples | Median capture (ms) | Median whole step (ms) |
| --- | ---: | ---: | ---: |
| Harvest | 13 / 9 | 15.806 → 10.762 | 30.652 → 25.001 |
| Inventory | 4 / 8 | 14.909 → 11.252 | 29.410 → 24.767 |

The samples cover different events and include profiling overhead.
These are times for affected Wildfire steps. They do not measure
continuous skipping or frame rates. In a separate pre-fire Plains
Easy trial, a soil reader saved 0.710 ms median across 102 adjacent
pairs but both paths had the same median peak frame of 33.365 ms.
We left that prototype out.

A separate verification replay compared all 112 steps to independent
native reads. It resolved 34,067 reused owners again across nine
rebuilds with no discrepancies. For the tenth case we deliberately
invalidated the captured registry revision in the private test build.
The fallback discarded the prior checks and the entire checked prefix
before rebuilding. Neither the timing switch nor the injected mismatch
is part of the playtest build.

### Smaller maps after reload

A settlement with fewer than 4,096 material bodies used to perform
serial owner checks even when it had hundreds of trees. The reviewed
Mac build now allows the existing workers to check bindings, plan
moisture changes early and verify native presence from 768 bodies or
owners. Unity object checks and all game writes stay on the game thread.

Three private Mac Experimental 1.1.2.9 recordings at 3× alternated the
old and new paths within each replay. We used 1920×1080 with VSync and
240 native ticks. We ran `crossover.py TRIAL 240 --resume` with the
parallel path in the outer arm. Each row compares 66 complete periods
per arm after eight warmup steps. A period includes every frame before
the next scheduled fire step.

| Opening size and initial bodies | Median dispatch (ms) | Pairs faster | Periods with a frame ≥25 ms | Periods with a frame ≥50 ms |
| --- | ---: | ---: | ---: | ---: |
| 100×50, 911 | 8.549 → 4.298 | 57/66 | 32 → 14 | 1 → 0 |
| 50×50, 1,069 | 10.104 → 7.712 | 55/66 | 63 → 39 | 4 → 1 |
| 128×128, 2,364 | 10.052 → 6.220 | 63/66 | 64 → 55 | 1 → 2 |

The 50×50 save started 0.2 seconds into its fire interval. The first
two dispatches occurred on native ticks 2 and 3. Assuming an empty clock
would have assigned the second dispatch to tick 4. The 128×128 trial
included a collection and a 150 ms frame on the parallel path. Its
median peak frame remained near 33 ms. These trials measure a change
in smaller settlements. The larger Plains opening already qualified.

Separate full audits on the 100×50 and 128×128 copies checked 151 fire
steps including shutdown, five changes of membership and five patches.
The parallel plant checks ran on 150 steps. All comparisons passed.

### Repeating the Plains opening with 0.1.0.77

Two consecutive pairs used the same Plains Easy Folktails opening with
13 residents before ignition. Each pair ran the recorder alone first,
then the recorder with all 82 files from the public Mac Experimental ZIP.
Both used Timberborn 1.1.2.9 at 1920×1080 with VSync. Each 288-tick run
included 57 complete scheduled windows and 38 other windows at each
speed. The control uses the same clock to identify when fire would run.

| Run | Scheduled windows ≥25 ms at 1× / 2× / 3× | Other windows ≥25 ms | Median scheduled tick processing | Median scheduled peak frame |
| --- | --- | ---: | ---: | ---: |
| Recorder 1 | 28 / 28 / 26 | 56/114 | 6.16 ms | 17.69 ms |
| Wildfire 1 | 55 / 51 / 53 | 4/114 | 15.38 ms | 33.36 ms |
| Recorder 2 | 1 / 0 / 1 | 3/114 | 6.22 ms | 17.61 ms |
| Wildfire 2 | 45 / 51 / 48 | 3/114 | 15.00 ms | 33.35 ms |

The [timing between skips](phase-cost.md#how-often-would-a-player-notice-a-skip)
varied across controls. The first had more slow frames despite similar native
tick processing times. We kept both controls. Subtracting total counts
alone would give very different answers. Between the regular and
scheduling callbacks the median additional time at matching scheduled
ticks was 9.46 ms in the first pair and 9.18 ms in the second. On other
ticks it was 0.17 and 0.12 ms. No run recorded a collection.

The repeatable problem is concentrated on the scheduled ticks, even
without a fire or volunteers. This opening already used worker checks
before the smaller map change. The next test should measure whether
moving work out of the scheduled callback reduces slow frames across
the entire interval, including the frames that receive that work.

## Checking mixed inventory stock

The [stock comparison](../../../tests/Wildfire.Timberborn.Tests/NativePhysicalInventoryCaptureTests.cs)
used to allocate a set for every inventory with multiple goods. Paid
construction accounted for 189 of the 218 mixed inventories in the day
452 opening. A standalone Mono probe rebuilt the positive rows of each
nonempty block inventory in a Timberborn `GoodRegistry`, preserving
native order. It compared unchanged stock once per inventory using
the installed managed assemblies and Release builds before and after
removing the set (parent `06d96898`).

| Opening | Inventories | Mixed | Median time per pass | Managed bytes per pass |
| --- | ---: | ---: | ---: | ---: |
| Folktails day 452 | 549 | 218 | 0.136 → 0.093 ms | 42,272 → 0 |
| Dense Iron Teeth | 7,023 | 1,609 | 1.284 → 0.889 ms | 309,344 → 0 |

Each value is the median of four process medians per build, with
interleaved builds, 100 warmup passes and 500 measured passes per
process. Only the equality check ran inside the measurement. These
counts include inventories that live projection may skip. The probe
cannot establish a frame rate change or explain the periodic stutter.

## Memory used by intermittent contamination

Current captures allocate contamination and overflow independently.
The [water tests](../../../tests/Wildfire.Timberborn.Tests/NativeFieldValuesTests.cs)
check a contaminated pool with no overflow and isolated pulses of both.
When both appear at once, each can need its own directory. The figures
below describe the earlier paired storage.

A separate .NET 10 test measured managed bytes allocated per water
refresh with 65,536 sites. Each trial warmed up eight refreshes, then
averaged 80 using `GC.GetAllocatedBytesForCurrentThread`. Depth was
0.4 at the last N sites. On alternate refreshes the last M sites also
recorded a pair of floats for contamination and overflow. The test
checked every reading outside the measured region.

| N depths | M extra readings every other refresh | 0.1.0.77 | Deferred allocation |
| ---: | ---: | ---: | ---: |
| 0 | 0 | 32,960 B | 192 B |
| 0 | 1 | 573,748 B | 18,704 B |
| 16,384 | 0 | 69,800 B | 69,824 B |
| 16,384 | 16,384 | 610,588 B | 350,524 B |
| 65,536 | 65,536 | 786,608 B | 542,972 B |

The tradeoff shows up when a clean map gets widespread contamination.
The full-map pulse itself went from 786,608 to 823,672 B because it
outgrew the small starting buffer. The following clean step used
262,272 B. The [allocation test](../../../tests/Wildfire.Timberborn.Tests/NativeFieldValuesTests.cs)
guards the isolated case. These figures describe temporary storage in
one component. The Plains runs above had no collections, so this result
does not explain the regular skips.

### Rechecking Plains with the 0.1.0.83 download

The same 13-resident Easy Folktails opening ran for 288 native ticks on
Mac Experimental 1.1.2.9 at 1920×1080 with VSync. The recorder ran alone
first, then with the 82 files from the public ZIP. Wildfire started at
step zero with 5,195 owners on a 256×256×33 field. Neither run recorded
a collection. Each row covers 57 complete scheduled windows and 38
intervening windows at one speed. The control uses the same schedule.

| Speed | Scheduled windows ≥25 ms, recorder / Wildfire | Intervening windows ≥25 ms, recorder / Wildfire | Added time on scheduled ticks | Added time between steps |
| --- | ---: | ---: | ---: | ---: |
| 1× | 4 / 55 | 4 / 7 | 9.38 ms | 0.16 ms |
| 2× | 2 / 56 | 2 / 4 | 9.28 ms | 0.20 ms |
| 3× | 0 / 52 | 0 / 3 | 8.86 ms | 0.14 ms |

Added time is the median difference between the regular and scheduling
callbacks at matching native ticks. On Wildfire, 162 of the 163 affected
scheduled windows already ran long on the tick frame. Nine scheduled
windows reached 50 ms. At 3× the entire sample averaged 2.89 Unity
intervals of at least 25 ms per second.

Across all three speeds, the recorder alone measured 14 of 6,285 Unity
frame intervals at or above 25 ms (0.22%). With Wildfire it measured
187 of 6,094 (3.07%). Of those 187, 176 were under 40 ms, 11 reached
50 ms and two of those reached 100 ms. The control had one interval
over 50 ms and none over 100 ms. Each run lasted about 105 seconds.
These counts include every interval between consecutive recorded frames,
excluding the first row whose start precedes recording. They measure
Unity timing. Display presentation and input latency were unmeasured.

Against the second 0.1.0.77 run above, 92 of 171 scheduled callback
intervals were shorter, with a paired median change of −0.19 ms. The
median change in peak frame time was +0.01 ms. The two controls had
different native tick costs. These results confirm the repeated hitch
before ignition. They give no evidence of smoother playback on this
opening from the intervening changes to building checks and active fires.
