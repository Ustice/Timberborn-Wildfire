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
collection count covers that interval. Use the overall peak and Unity
windows as well, since long frames can fall between ticks.

## Fresh Plains before ignition

Three downloaded Mac builds ran on the same Easy Folktails opening with
13 residents, Timberborn Experimental 1.1.2.9, VSync and 1920×1080.
They share one recorder-only control. No scheduled control window
reached 25 ms. Each cell counts affected windows over all windows
in that range of measured extra time, pooling the three speeds.

| Build | Under 7 ms | 7 to under 8 ms | 8 ms or more |
| --- | ---: | ---: | ---: |
| 0.1.0.67 | 1 / 7 | 5 / 14 | 150 / 150 |
| 0.1.0.68 | 17 / 33 | 22 / 24 | 113 / 114 |
| 0.1.0.71 | 5 / 22 | 12 / 24 | 123 / 125 |

On 0.1.0.71, 40, 50 and 50 of the 57 scheduled windows reached
25 ms at 1×, 2× and 3× respectively. Six reached 50 ms. No collection
was recorded. These are separate runs. Background load and work from
other singletons can lengthen both the measured phase and the frame.
The table suggests testing costs well below 7 ms on this machine.
It cannot predict the effect of saving a particular millisecond.

## Testing earlier collection of plant readings

Four private 360-tick runs on the same opening at 3× tried to assemble
the lifecycle observations while checking native bodies. Each compared
one variant with the ordinary path in the same colony. The
[paired method](frame-windows.md#comparing-whole-fire-steps) used
steps 9–212, including membership changes. Positive values mean the
candidate took less time at the paired median.

| Where the observations were collected | Dispatch saving | Faster pairs | Periods ≥25 ms, ordinary → candidate |
| --- | ---: | ---: | ---: |
| Alongside growth readings | 0.38 ms | 61 / 102 | 99 → 97 |
| Also stage simple bodies and skip a second visit to matched trees | 0.47 ms | 61 / 102 | 86 → 78 |
| Only after both readers agreed | −0.01 ms | 51 / 102 | 100 → 99 |
| Stage trees early and discard rejected readings | 0.34 ms | 60 / 102 | 100 → 100 |

The final variant saved 0.50 ms when assembling the lifecycle snapshot.
Part of that work moved into the preceding checks. Each arm still had
a median peak Unity interval of about 33.36 ms. We dropped the extra
storage and invalidation path. Future experiments should measure the
whole frame window, including the frames after the native tick.

## Comparing two downloaded builds

Pass `--previous EARLIER_WILDFIRE_TRIAL` to the same command. Both
Wildfire recordings must pass the comparison against the same control.
`changeFromPrevious` pairs each complete window with its counterpart
in the earlier recording. A negative median change means less time
in the current recording. `faster` counts shorter singleton intervals.
`medianPeakChangeMs` compares the longest Unity frame in each window.
Both measures subtract before taking the median. The report separates
scheduled windows from the windows between steps at each speed.

Two 288-tick Mac Experimental 1.1.2.9 replays used the downloaded
0.1.0.72 ZIP at 1920×1080 with VSync, without stage tracing. Each
comparison uses the same opening and recorder-only control as the earlier
build. The counts include frames after the scheduled tick.

| Colony | Earlier build | Paired median singleton change | Shorter intervals | Scheduled windows ≥25 ms, earlier → .72 | Between steps ≥25 ms, earlier → .72 |
| --- | --- | ---: | ---: | ---: | ---: |
| Plains Easy, 13 residents | .71 | −0.22 ms | 91/171 | 140 → 166 | 5 → 25 |
| Working district, 100 residents | .68 | −1.15 ms | 138/171 | 148 → 144 | 1 → 3 |

In both colonies the paired median peak frame changed by less than
0.04 ms. In the working district, 20 scheduled windows improved past
the threshold and 16 crossed it in the other direction. On Plains,
55, 55 and 56 of the 57 scheduled windows reached 25 ms at the three
speeds. Even below 7 ms of added singleton time, 17 of 18 did. No
collection occurred there. The increase between steps as well as on
scheduled ticks makes it especially important to repeat comparisons
under similar load. These runs show regular skipping before ignition.
They cannot isolate a regression or establish smoother play.

## Restocking in a working district

On Mac Experimental 1.1.2.9 a day 452 colony with 100 beavers ran for
288 native ticks at 1920×1080 with VSync. In the recorder-only run 2 of
171 scheduled windows reached 25 ms. With the downloaded .130 kit 170
did. Between scheduled steps each run had one such window. The paired
median extra time from the regular callback to scheduling was 12.12,
9.74 and 8.79 ms at the three speeds, all below 0.05 ms between steps.

Two separate normal-speed `local-trace` runs measured building stock
changes. Exclude the first six fire steps and pair steps by tick and
the counts of refreshed buildings, plants, piles and newly captured
bodies. Both runs used the same source, compute and effects bundles.
The second had extra timers around the native reads. These are stage
measurements on diagnostic builds.

| 19 matching stock changes | Full planning | Check affected slots first | Faster pairs |
| --- | ---: | ---: | ---: |
| Median material planning | 2.53 ms | 0.58 ms | 19 |
| Median world advance including capture | 9.90 ms | 7.83 ms | 17 |

The second run retained all active slots on 22 of 23 building refresh
steps after startup. In a separate `WildfireAuditFieldDeltas=true` run
all 25 local stock plans matched complete rebuilds and 145 field
publications passed. Steps without stock changes still spend several
milliseconds reading the settlement. Measure frame pacing separately.

## Which steps take longest in the same district?

The downloaded Mac .233 kit and a fresh recorder-only control each ran
288 ticks from the same day 452 save on Experimental 1.1.2.9, at
1920×1080 with VSync. At 1×, 2× and 3× the median paired increase from
the regular callback to scheduling was 10.64, 9.28 and 8.48 ms on fire
steps and at most 0.04 ms between steps. In 133 of 171 scheduled windows
a frame reached 25 ms with Wildfire, compared with 33 in the control.
On the tick frame itself the counts were 129 and 6.

A separate normal-speed diagnostic replay of the same source recorded
the material layout decision on 144 fire steps. Match by fire step
number to the downloaded kit, skipping the first six steps and the
speed transition. Both earlier .130 diagnostic runs gave the same
layout decisions. Individual changes to settlement members varied.

| Layout in the diagnostic replay | Steps | Median callback span in .233 | Spans ≥20 ms | Median native capture in diagnostic | Median planning in diagnostic |
| --- | ---: | ---: | ---: | ---: | ---: |
| Reused | 121 | 9.20 ms | 1 | 5.12 ms | <0.01 ms |
| Rebuilt | 16 | 27.13 ms | 15 | 8.53 ms | 5.88 ms |

The 16 rebuilds followed eight membership changes, four harvest changes
and four inventory changes. One of the corresponding .233 intervals
included a collection. The player build records no layout labels, so
this comparison identifies steps to investigate. It cannot attribute
each long interval to a rebuild. Even on the 121 reused steps, reading
native bodies took a median 4.46 ms inside capture.

## A second district replay with population checks

The public Mac .247 kit and a fresh recorder-only control repeated the
quiet day 452 opening on the same game build and display settings.
All 289 observations on each side recorded 92 adults, eight children
and zero bots. Both ran 96 native ticks at each speed. Each pair of
numbers below lists the control first. The added time is the median
paired difference from the regular callback to scheduling on fire steps.

| Speed | Native ticks/s, both | Callback p99 (ms) | Callback peak (ms) | Added time (ms) | Scheduled tick frames ≥25 ms out of 57 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1× | 1.683 | 25.49 / 33.41 | 77.75 / 111.42 | 10.77 | 1 / 42 |
| 2× | 2.921 | 25.12 / 34.12 | 53.33 / 200.22 | 9.37 | 0 / 38 |
| 3× | 4.174 | 25.34 / 26.93 | 57.31 / 34.38 | 8.55 | 2 / 30 |

The 200.22 ms callback interval at tick 180 included one collection.
The regular-to-scheduling span was 179.13 ms, compared with 0.18 ms
in the control. Unity measured 183.27 ms on that tick frame. In the
older .233 pair the single collection coincided with the peak at
tick 177 instead. Neither control recorded a collection. These
observations cannot separate collection time from other work.

Of the 110 slow scheduled tick frames in .247, 109 had no collection
in the corresponding tick interval. Using the same diagnostic labels
and exclusions as above, all 16 rebuild positions and 72 of 121 reuse
positions reached 25 ms. Only one reuse position had a callback span
of at least 20 ms. Measure routine native capture costs alongside
allocation pressure. Fixing the largest stall alone would leave the
frequent short skips unexplained. The older pair lacks population
samples, so these independent comparisons cannot establish a change
between releases.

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

In the [two Plains pairs](frame-windows.md#repeating-the-plains-opening-with-01077),
the 95 windows covered 57, 28.5 and 19 seconds at the three speeds.
These are the rates of slow frames per second across the whole interval.

| Opening before ignition | 1× | 2× | 3× |
| --- | ---: | ---: | ---: |
| Recorder 1 | 0.86 | 1.61 | 2.37 |
| Wildfire 0.1.0.77, first run | 1.09 | 1.96 | 2.89 |
| Recorder 2 | 0.09 | 0.04 | 0.05 |
| Wildfire 0.1.0.77, second run | 0.93 | 1.82 | 2.53 |

The typical time between slow frames in both Wildfire runs was about
1.2 s, 0.6 s and 0.4 s respectively. The first control had similar
spacing. The second had just one slow frame at each higher speed.
At 3× the longest stretch below 25 ms lasted 1.35 and 0.97 seconds
with Wildfire, compared with 0.57 and 16.17 seconds in the controls.
Use the paired callback measurements as well. Spacing alone cannot
identify which part of a tick caused a pause.
