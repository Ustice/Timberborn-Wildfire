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
