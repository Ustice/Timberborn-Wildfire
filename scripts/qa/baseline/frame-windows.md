# Measuring a skip across a whole native tick

Use the [paired phase replay](README.md) and inspect `frameWindows` in
the JSON from `phases.py`. Both runs must have the new recorder or both
must predate it. For one experiment at the normal three-in-five cadence
with at most one native tick per frame, run
`python3 -B scripts/qa/baseline/frame_windows.py TRIAL TICKS`.

For a trial folder, the standalone reader checks the opening save against
its recorded digest and uses the saved fire phase. On a recorder-only run
this marks when Wildfire would have stepped on the same save. A fresh world
or a pair of bare timing tables starts at phase zero. Keep the opening save
and its `local-source` file together for resumed trials. Use
[`resumed_sweep.py`](resumed_sweep.py) for full package and recording checks.

The recorder writes two files after sampling. The stopwatch in
`native.tsv` measures time between callbacks. A callback can move later
in one frame and earlier in the next. In `unity.tsv` each row holds the
Unity frame number, the frame of the last native tick and
`Time.unscaledDeltaTime` in microseconds. Frame F+1 reports Unity’s
delta for frame F. Neither clock measures monitor presentation.

For each native tick, take the longest interval from its frame up to
the start of the next tick's frame. This catches work moved to a later
frame. The callback calculation uses the gaps enclosing the same tick
sequence. Omit the final tick because it lacks a following boundary.
The speed report also omits ticks 96 and 192, where speed changes partway
through the window. That leaves 95 complete windows at each speed.

`betweenStepPacing` helps spot differences between launches of the same
build. It uses only ticks without a scheduled fire step. Within each speed,
`medianOpeningGapMs` measures the median callback gap enclosing each such
tick in positions 3–10. In positions 11–95, `laterOver25` counts complete
windows with a Unity interval of at least 25 ms. Compare runs at the same
speed and keep the scheduled results separate. A long opening gap alone
doesn't identify the cause of a stall.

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

Of the `nextFrameFirstOver25` windows, `nextFrameFirstWithSlowTickGap`
counts those where the callback gap containing the tick also lasted at
least 25 ms. Use the first gap, even if a later one is longer. A skip
reported on the following frame can overlap a long tick callback gap.
Neither clock identifies which operation caused it.

`intervalsOver25` counts every long frame, including repeat occurrences
within a window. `excess25Ms` sums the time above 25 ms across those
frames. It measures severity at that threshold. A long frame later in
the window can have other causes.

## When almost every window reaches 25 ms

At 60 Hz, a 33 ms interval and a 50 ms interval both count toward
`over25`. Use `unity.severe60Hz` to count windows reaching the midpoint
between them (2.5 refresh intervals, about 41.67 ms). A 49.9 ms interval
counts even though it misses the literal 50 ms threshold.

In a build comparison, `severity60Hz` pairs the same ticks within each
speed. `previousOnly` and `currentOnly` count crossings of that midpoint.
`splitToSingle` counts the subset where two intervals of 1.5 to under
2.5 refreshes became one of 2.5 to under 3.5, with no other long intervals
in either window. `singleToSplit` counts the reverse. The peak can rise
even when total delay stays similar. These bands describe Unity timing
against a fixed 60 Hz reference. Check collection gaps separately.

## Comparing the clocks before a tick

At each callback, subtract accumulated Unity delta time from elapsed
stopwatch time. The starting offset is arbitrary. For each tick take
the median difference over the four preceding frames. Skip samples
that would include another tick.

`scheduledByPriorShift` compares consecutive scheduled ticks at one
speed. A change above 5 ms is labeled `later`, below −5 ms `earlier`.
Those labels describe the difference between clocks. Unity delta time
can diverge from CPU frame duration even when Update stays in place.

A presentation sweep also measures Update directly from each aligned
CPU frame start. In each group, `medianUpdateShiftMs` reports how far
that offset moved over the same pairs. `updatePairs` counts pairs with
four complete CPU readings on both sides. In a Mac replay, the `later`
group at 1× showed a +6.315 ms median clock shift while the measured
Update shift was −0.027 ms. Check both before attributing a hitch to
callback timing.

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

The same day 452 opening had 93 slow scheduled windows and 125 slow
periods in one player build. Two runs of the next build had 162 and 118
slow periods. The difference between repeats exceeded the apparent
improvement. Compare repeats and reverse the order of the runs.

## When a slow frame follows a tick

In presentation sweeps, each `scheduled` and `between` summary includes
`firstOver25` when both clocks cover at least one complete window. The CPU
clock measures consecutive frame starts. The Unity clock uses the game's
unscaled delta. Both use the frame containing the native tick as frame zero.
Delayed CPU readings can leave a partial final window. Exclude that window
from this comparison only.

For each of the `count` complete windows, find the first interval of at least
25 ms on each clock. The six counts are mutually exclusive.

- `neither`, `cpuOnly` and `unityOnly` cover windows where at most one clock reached 25 ms.
- `sameFrame`, `cpuFirst` and `unityFirst` compare the frame numbers when both did.
- `medianFramesAfterCpu` measures the separation in frames for `cpuFirst` alone.

Check `openingSix` under `callbacks` and `unity` even without presentation
timings. It gives the inclusive quartiles of the first six intervals summed
per tick. At 60 Hz, alternating totals of 100 and 116 ms have the same
median as a steady 108 ms. The quartiles distinguish them. Each clock
omits windows shorter than six intervals independently. Callbacks start
with the gap enclosing the tick, which can begin one frame earlier than
the first Unity interval.

To see whether a delay persists, check `elapsed60Hz`. It compares the
first two and first six intervals starting at the tick frame. Each row
includes only windows covering that many intervals on both clocks.
Check `count` before comparing rows. Short windows can drop out at six.

At 60 Hz, `both`, `cpuOnly` and `unityOnly` count totals at least half
a refresh beyond the expected time (41.67 ms for two, 108.33 ms for six).
The comparison uses unrounded totals. `medianCpuMs` and `medianUnityMs`
show elapsed time on the same sample. A CPU delay can persist even when
Unity reports steady deltas.

A long Unity interval can occur many frames after the first long CPU frame.
The comparison establishes order within a tick window. It cannot tie both
intervals to one cause or establish display timing. Use the player package
for pacing and a separate diagnostic run to locate costs. Instrumentation
can change when a skip appears.

In a separate scheduling experiment, delaying dispatch by two Unity
frames moved the longest interval by two frames in 58 of 71 slow windows.
It also let entities advance before sampling. Preserve the settled boundary
when testing alternatives. Compare [phase costs and spacing](phase-cost.md)
over complete windows before crediting a faster callback.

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

If comparing two readers of the same data, alternate which goes first.
A second pass can benefit from work in the first even when its code would
be slower on its own. Keep projection verification and additional logging
in a separate trial.

## Unity Present calls

Use the same private save and settings as the three-speed phase test.
Run this separately because collecting engine timings can affect the result.

```sh
bun scripts/qa/baseline/play.ts control presentation
bun scripts/qa/baseline/play.ts wildfire presentation
python3 -B scripts/qa/baseline/phases.py CONTROL_TRIAL WILDFIRE_TRIAL
```

On Mac the recorder can read Unity’s [frame timing manager](https://docs.unity3d.com/6000.0/Documentation/Manual/frame-timing-manager.html).
The readings arrive several frames late. The report checks consecutive
CPU frame timestamps against recorded durations, then verifies that each
recorder update falls inside the corresponding frame. An unavailable GPU
duration, missing reading or incompatible clock makes this comparison invalid.

The Mac player sometimes reports 999,999,999 Hz for timestamps in
nanoseconds. A one Hz error moves an Update by 0.21 ms after 210,000
seconds of uptime. The analysis uses 1 GHz for this reading only when
**every** consecutive frame start difference in nanoseconds agrees
exactly with the corresponding CPU duration. This check uses no recorder
timestamps. The same rate then applies to Update and end-of-frame
callbacks, which must still fall inside their recorded CPU frames.

In `presentation`, group native ticks by speed and whether a fire step was
due. Omit the first two startup ticks, speed changes and incomplete final tick.
Wait, render thread and GPU medians describe the **tick frame**. These
measurements overlap. Adding them would double count time.

`medianPresentGapMs` and `presentGapOver25` use the interval between the
Present calls bracketing the end-of-frame callback. `earlierFramePresent`
counts how often the first call after that callback belongs to an earlier
frame. Rendering may still be processing queued work. A long interval
can include work from several frames. It cannot establish when pixels
appeared on screen or which operation caused a pause.

Compare `cpuFrameOver25` (the tick’s CPU frame) with `presentGapOver25`.
Both count intervals of at least 25 ms. Only `bothOver25` counts ticks
where the two coincide.

### Where did the extra time go?

For presentation sweeps, start with `frameWindows.cpuFramePairs`. It
compares the recorder with Wildfire at every matched tick, grouped by
speed and whether a fire step was due. A callback can get shorter while
the frame still takes 33 ms. Check whether time after the callback grew.

`frameWindows.cpuFrameCrossings` narrows the comparison to ticks where
only the run named by `slowIn` reached 25 ms on the CPU frame. An empty
list means no crossings. Both runs can still be slow. With `--previous`,
look under `changeFromPrevious` for both comparisons between builds,
including on resumed saves.

Read `medianChangeMs` as current minus previous at matching ticks.
`startToEndCallback` and `endCallbackToNextFrame` split the CPU frame
at the recorder’s end-of-frame callback. `regularToScheduling` falls
within the first part. Each median is independent.

Compare Unity’s main-thread Present wait on the preceding frame
(`priorFrameWait`) and the tick frame (`tickFrameWait`). A longer wait
can accompany a longer tail even when GPU time (`gpuFrame`) falls.
Unity gives no start time for the wait, so subtracting it
from the tail would assume where it occurred. Use `presentGap` to check
whether the interval between Present calls around the callback also grew.
Those calls may belong to earlier frames. None measures time on screen.

### Does the next Present call make up the delay?

Read `presentPairs` alongside the single-gap counts. For each tick, add
the gap around the end callback and the very next gap in call order.
Both gaps must finish before the next regular singleton, even at a speed
change. A missing call or boundary excludes the pair only. Compare
`count` with the full group size before interpreting `medianMs`.

`firstOver25` counts complete pairs whose first gap reached 25 ms.
For those pairs, `medianGapAfterLongMs` describes the second gap and
`medianPairStartingLongMs` describes the total. The report takes the
median after adding each pair. Empty groups have null medians.

For example, a 27 ms gap followed by 7 ms takes roughly as long as two
evenly spaced calls at 60 Hz. A 27 ms gap followed by 17 ms leaves the
calls about 11 ms behind that pace. Check the matching recorder-only
run for the usual spacing. Neither pattern establishes display timing.
