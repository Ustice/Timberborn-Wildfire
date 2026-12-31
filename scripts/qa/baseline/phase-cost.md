# When did the extra work coincide with a long frame?

Run the [phase comparison](README.md) on two recorder trials from the same opening.

```sh
python3 -B scripts/qa/baseline/phases.py CONTROL_TRIAL WILDFIRE_TRIAL
```

For recordings with Unity timestamps, `frameWindows.scheduledByAddedMs`
pairs complete windows by tick. It includes 57 scheduled ticks per speed
and excludes speed changes. A window includes the tick frame and later
frames before the next tick. A long frame anywhere in that window counts
once, even when the tick frame itself finished quickly.

The cost is the difference in elapsed time from the regular singleton
callback to the scheduling callback at the same tick in the two runs.
Each `fromMs` starts a one-millisecond interval. For example, 7 includes
7.0 through just under 8.0 ms. Negative differences stay in the report.
The four counts say whether a frame reached 25 ms only in the control,
only with Wildfire, in both runs or in neither.

For each speed, `phases.peakTicks` selects each run's longest callback
interval containing a tick, breaking ties at the first occurrence. It
shows both runs at the selected tick, once if they coincide. The
collection count covers that interval. A long frame can also fall between ticks.

Use `collectionGaps` in the phase and resumed sweep reports to find every
increase in the garbage collection counter, including gaps between ticks.
Each run numbers its callback intervals from one. Equal `fromTick` and
`toTick` mean no native tick advanced. `scheduledSteps` follows the saved
fire clock. `gapMs` measures the whole interval. It cannot tell us how
long the collection took or which code allocated the memory.

For the longest Unity frames, check `frameWindows.peakWindows`. At each speed it
selects each run’s longest Unity frame across the 95 complete windows
and shows both runs at the same native tick. Ties go to the first
occurrence. `frameOffset` counts frames from the tick frame (zero) to
the peak. Compare `peakMs` with the tick frame duration (`tickFrameMs`)
and the callback interval enclosing the tick (`tickGapMs`). A delayed
peak alone cannot tell you when the work started.

Compare [complete fire periods](frame-windows.md#did-a-skip-move-to-the-next-native-tick)
to catch stalls that move between scheduled ticks. For a single diagnostic
run that alternates two implementations, use the
[paired experiment](frame-windows.md#comparing-whole-fire-steps).

## Comparing two downloaded builds

Pass `--previous EARLIER_WILDFIRE_TRIAL` to the same command. Both
Wildfire recordings must pass the comparison against the same control.
`changeFromPrevious` pairs each complete window with its counterpart
in the earlier recording. A negative median change means less time
in the current recording. `faster` counts shorter singleton intervals.
`medianPeakChangeMs` compares the longest Unity frame in each window.
Both measures subtract before taking the median. The report separates
scheduled windows from the windows between steps at each speed.

Run `WildfireAuditFieldDeltas=true` separately to check a change in stock
handling against a full rebuild. These checks add work. Use the quiet
player package for the timing comparison.

## A second district replay with population checks

The public Mac .247 kit and a recorder-only control used the same quiet
day 452 opening on the same game build and display settings.
All 289 observations on each side recorded 92 adults, eight children
and zero bots. Both ran 96 native ticks at each speed. Each pair of
numbers below lists the control first. The added time is the median
paired difference from the regular callback to scheduling on fire steps.

| Speed | Native ticks/s, both | Callback p99 (ms) | Callback peak (ms) | Added time (ms) | Scheduled tick frames ≥25 ms out of 57 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1× | 1.683 | 25.49 / 33.41 | 77.75 / 111.42 | 10.77 | 1 / 42 |
| 2× | 2.921 | 25.12 / 34.12 | 53.33 / 200.22 | 9.37 | 0 / 38 |
| 3× | 4.174 | 25.34 / 26.93 | 57.31 / 34.38 | 8.55 | 2 / 30 |

In the .247 run, the 200.22 ms callback interval at tick 180 included
a collection. The regular-to-scheduling span took 179.13 ms and Unity
measured 183.27 ms on the tick frame. Of the 110 slow scheduled tick
frames, 109 had no collection in the corresponding interval. Investigate
both the rare peaks and the regular cost of native capture.

## Settled cell storage

The .249 Mac candidate used the player assemblies from `80597600` with
the .248 resources. A fresh recorder-only control and the candidate
repeated the same day 452 opening. The population stayed at 92 adults,
eight children and no bots on all 289 readings in each run. The first
number in each pair is the control.

| Speed | Native ticks/s | Added regular-to-scheduling median (ms) | Scheduled tick frames ≥25 ms out of 57 |
| --- | ---: | ---: | ---: |
| 1× | 1.683 / 1.683 | 10.24 | 2 / 39 |
| 2× | 2.920 / 2.920 | 8.76 | 1 / 38 |
| 3× | 4.177 / 4.176 | 8.25 | 2 / 31 |

Against the archived .247 player on the same source, the median paired
change in the scheduling span was −0.48 ms across the 171 complete
scheduled windows. Their median change in peak Unity frame time was
only −0.03 ms. A collection again coincided with the largest callback
interval at native tick 180 (183.15 ms). Of 108 slow scheduled tick
frames, 107 had no collection in the corresponding interval. This
single comparison cannot establish a frame rate improvement from
[storing the channels inline](../../../docs/reference/resident-air-and-profiling.md).
Routine native capture remains a profiling priority.

## How often would a player notice a skip?

The `pacing` entry at each speed in `frameWindows.control` and
`frameWindows.wildfire` follows every Unity frame in order across the 95
complete windows, including those between fire steps. It counts each
interval of at least 25 ms separately. `medianStartGapMs` measures the
time between the starts of consecutive slow frames. It is null with
fewer than two. `longestUnder25Ms` includes uninterrupted stretches at
the start and end of each speed. Changing speeds starts a new sample.

Equal simulation throughput can hide visible skips. Compare the control
and Wildfire at the same speed and inspect how often the longest interval
falls in the frame after the tick. Spacing alone cannot locate the cause.

At high frame rates a recurring skip can stay below 25 ms. Check
`steadyPacing` on both runs. It omits the first two ticks after startup
and each speed change, leaving windows 3–95 at each speed. It reports
`intervalsOver25` on that same sample for comparison.

`betweenMedianMs` is the median Unity frame interval across all frames
in windows without a scheduled fire step. Each interval at least 1.5 times
that median counts toward `spikes`. The subset in scheduled windows is
`scheduledSpikes`, including frames after the tick. `medianSpikeGapMs`
measures time between spike starts. Each run sets its own reference,
so check the absolute times too. A consistently slower run can have
fewer spikes.
