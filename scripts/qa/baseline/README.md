# Settlement frame comparison

Compare two uninterrupted replays from the same disposable copy source. The control contains one recorder assembly and its manifest in the local Wildfire slot. It keeps empty top-level folders because Documents can recreate them during staging. The audit checks the entire tree and rejects links and every file except the recorder and manifest. The treatment uses the same recorder source and the standard game adapter with development command access disabled. Each recorder build embeds the location of its own disposable copy. No Harmony patches are required.

A matching window size can hide different rendering loads. Compare `display` and `graphics`. Paired runs must match the logged Metal device, resolution, fullscreen mode, scale, VSync and frame limit. The recorder also checks the live window size, URP render scale, VSync and frame target throughout measurement. Pair older recordings without `renderScale` only with each other. Their launch settings cannot establish the actual scale. A blank launch limit stays an empty string. Keep the quality preset and camera fixed separately.

With VSync off or an explicit Unity target, the recorder also logs `graphics.targetFrameRate` after warmup (`-1` for the default). It can differ from the launch limit. The recorder checks both VSync and the target on every sampled update. An explicit reading requires a matching reading from the other run. Older pairs can lack these readings. With no graphics readings at all, `graphics` is null.

This is a local Mac harness. It uses the shared QA lock, normal Steam launch and the pinned Folktails save at day 452. The optional Hats, Camera Bookmarks and Wildfire Asset Preview flags must already exist on this machine. The harness journals their initial values, disables them while holding the lock and restores the values before returning the original mod. The archive check rejects any extra enabled mod. The launcher never sends a command to an existing Timberborn process. Keep saves, logs and traces private.

Set `WILDFIRE_QA_BRANCH=experimental` on both launches to pin the Steam build. The control must load the exact save with Frame Recorder alone and finish recording. The Wildfire run still requires all compatibility checks. For each pinned run, the comparison checks the Steam receipt against the launch journal, opened save, active mod, manifest, game version and recorded Wildfire probe count where applicable. Both runs must use the same branch, build, Mac depot and managed assemblies. This also applies to two recorder calibrations or two startup runs. Older pairs without either receipt still use the game version from both logs.

[Recording checks](recording.py) require one start and one completion with the exact tick and frame totals. A speed sweep uses 96 native ticks per speed. [Frame analysis](compare.py) checks the clock and joins measured intervals to fire steps.

Local Wildfire runs build both DLLs from this checkout. The temporary mod keeps a zero build number. Its description and the staging log identify the checkout, including tracked changes marked `-dirty`. Use a packaged sweep below to measure a numbered playtest.

For a matched set of shaders, set `WILDFIRE_QA_BUNDLES` to the extracted Mac package’s `ComputeShaders` directory. The log prints the source and digest of all four bundles. Without this setting, local runs use installed shaders and accept `WILDFIRE_QA_COMPUTE` and `WILDFIRE_QA_EFFECTS` for individual experiments. Leave all three unset for package trials.

Run the following commands in order.

```sh
bun scripts/qa/baseline/play.ts control
bun scripts/qa/baseline/play.ts wildfire
python3 -B scripts/qa/baseline/compare.py CONTROL_TRIAL WILDFIRE_TRIAL
python3 -B -m unittest discover -s scripts/qa/baseline
```

Check that only Frame Recorder or only Wildfire is selected in the respective mod prompts. The recorder pauses during the opening frames, requests speed 3, and samples the intervals between successive singleton updates in memory. The final sample at native tick 1,185 precedes the file write and quit. No checkpoint, screenshot or change to a beaver is requested. VSync, display size, source hash, loaded mods, the clock and working hours are checked. The audit verifies that dispatch times fit inside their measured intervals.

The [frame clock](frame_clock.py) aligns fire steps with native ticks, including the partial interval restored from a save. The full comparison includes every recorded interval, even if a collection occurred or multiple ticks completed. For matched samples, tick numbers are paired only when both intervals contain exactly one complete native tick. The normal fire clock advances three times in five native ticks. At tick `n` the expected step count is `floor(3n/5)`. In the control this marks the corresponding time without introducing any simulated fire. The hourly view uses the native tick visible at the end of the interval, starting with tick 417 for day 453 and stopping before tick 1,185.

For verbose recordings, [check the dispatch clock](dispatch.py) before comparing either whole frames or alternating groups of steps. The completion and step profile messages both publish the same timer. Every tick and duration must agree. The sum of dispatches must fit inside the frame, allowing half a microsecond of rounding per dispatch. The comparison and [crossover analysis](crossover.py) use those checked durations.

The [fuel report](material_report.py) groups intervals containing exactly one fire step by whether they reused the layout. For each group, `costs` gives wall intervals including collections. Capture combines the first native read and its recheck. Planning combines membership and material planning. Each stage pair is summed within a step before taking the median. These pairs exclude other work and cannot be added to reconstruct the median wall interval.

When the trace includes body refresh counts, `projectionCosts` groups those same intervals by the native read. A `match` keeps every captured body. A `refresh` replaces body facts in existing slots. A `rebuild` repeats admission and can still retain checked bodies. These groups describe the work of reading Timberborn. The material planner separately decides whether to reuse the fuel layout. Count each frame once when comparing the two views.

For diagnostic recordings, `stageTotalMedianMs` sums consecutive stages on each fire step before taking the median for each layout group. Rebuilds have extra stages. Using the opening step’s stage names for every step can omit most of the rebuild work.

On a rebuild, `index` covers preparation through starting the owner index worker or preparing the index inline. `reconcile` measures material planning. `index_wait` measures the game thread joining the worker after planning, including any time spent waiting for it to finish. Inline work has zero join time and heap change. `index_check` measures validation of the completed index. Inline validation runs before planning. Parallel validation runs after the join. These are consecutive wall times. They do not measure worker CPU time.

Older traces can have a combined `handoff` stage. For comparisons, add `index`, `reconcile`, `index_wait` and `index_check` within each new step and compare with `index` plus `handoff` in the earlier step. Earlier inline work included validation in `index`.

When membership changes, settlement timings and field paths are recorded, `fieldPaths` groups single-step frames by layout change, owner change and field path. A replacement counts once under `multiple`. Compare `+Crop` and `-Crop` separately. Only completion of a simulation kernel identifies a solver step. Cold wetness and material edits can also read back changes. Material groups split by `transfer` so a fast `initialUpload` does not mask a `deltaReadback` on the same kind of owner change. A trace without either marker reports `unknown`. Each group reports the sample count and median frame, total stage and settle times in milliseconds, including frames with collections. The settle stage includes the check for hot targets. These elapsed times cannot isolate CPU work from GPU waits.

In traces with lifecycle counters, `collectionWindows` separates frames where either counter advanced from those where both did. The recorder watches `GC.MaxGeneration` over the entire frame. The runtime watches generation zero during lifecycle preparation, which covers only part of dispatch. The counters can describe different windows and generations. The peak shows the longest single-step frame with a collection reading and how much of that frame fell outside dispatch. Overlap alone cannot identify what triggered a collection or how long it took.

Treat the difference as the cost of enabling this build in this colony. It includes the game's response to the mod, interactions with frame pacing and normal logging. It does not distinguish GPU work from CPU work or establish active-fire performance.

The `all` summary and each complete speed segment report `nativeTicksPerSecond`.
This divides completed Timberborn ticks by unrounded wall time, including frames
with no ticks and frames with multiple ticks. Compare the same speed and source.
At a capped speed, similar throughput can hide a difference in frame stalls.
Check the frame percentiles and long frames alongside it. Subsets such as
scheduled frames exclude elapsed time and therefore omit this rate.

## Normal speed on a private settlement

Use a pre-Wildfire settlement without other mod dependencies. Set `WILDFIRE_BASELINE_SOURCE` to the original local save path and `WILDFIRE_BASELINE_SHA256` to its SHA-256 for both commands. The recorder only launches a disposable copy. Set the same compute and effect bundle overrides as above for the Wildfire run.

```sh
bun scripts/qa/baseline/play.ts control local
bun scripts/qa/baseline/play.ts wildfire local
python3 -B scripts/qa/baseline/compare.py CONTROL_TRIAL WILDFIRE_TRIAL
```

The local comparison runs for 240 native ticks at speed 1. The recorder checks active speed throughout the run. The comparison checks identical source hashes, display, game version, opening clock and work status at shared ticks. It also compares adult, child and bot counts at the opening and every late tick (241 samples). The recorder captures the actual start of the loaded world, including any native migration. Comparisons use the standard fire cadence. A load failure or missing fire dispatch invalidates the trial. Keep save paths, inputs and raw traces private.

For a separate diagnostic run, use `bun scripts/qa/baseline/play.ts wildfire local-trace`. This records stage times, net heap changes, and the families entering or leaving the observed set. It compares native create and delete notifications to the two settled observations. It leaves plant streaming disabled. The report includes median stage times for all steps and net managed heap changes for single-step intervals where neither the frame nor the recorded lifecycle reported a collection. The heap estimate is process-wide, can be negative, and does not count allocations. Keep these measurements separate from normal runs because tracing adds work.

The [capture trace](../../../src/Wildfire.Timberborn/Qa/NativeCaptureTrace.cs) counts each material owner once. The [replay check](../field/body_counts.py) requires `native_bodies_reused + native_bodies_built = native_admitted_bodies = member_count` at every step. Older traces without the admitted count remain readable. They counted probes of excluded tree remnants, which inflated all 20 rebuilds in the day 452 replay by 56 each.

On mixed rebuilds, `native_confirmed_bodies` counts ordinary bindings and
previously admitted stumps confirmed after planning. It cannot exceed the
number of reused bodies and must be zero outside a mixed rebuild. Through
.331 this counter included only ordinary bindings.

Each refreshed body must have been built during a retained walk. A rebuilt projection reports zero refreshes even when it built new bodies. On rebuilds, `rebuildTreePairs` and `rebuildCropPairs` count lifecycle readings matched to verified owners after the opening sample. Each family needs its own standing plant checks. The combined count cannot exceed the retained prefix plus directly rechecked bodies on that step. The audit checks even steps that share a frame and excludes those frames from both cost breakdowns.

Use `WildfireAuditFieldDeltas=true bun scripts/qa/baseline/play.ts wildfire local-trace` to check the settled field and both immutable views against all five GPU planes. The recorder checks the opening publication and one publication per dispatch through all 144 fire steps, starting from the loaded tick. It reports three kinds of coverage.

- `handoffs` counts cold transfers checked against a complete scan.
- `stock` counts building updates that kept their occupied slots without requesting transfers.
- `growth` counts steps where one or more trees each requested at least one new slot.

For both local plans the runtime checks bindings, fuel, contributors and handoff requests against a full rebuild. Growth alongside restocking counts once under `growth` when every building keeps its slots. A fallback to full planning earns neither count. Zero means the run did not cover that path. The extra GPU reads affect every step, even when all three counts are zero. The frame comparison rejects these recordings, including older trials identified by their verification messages.

To audit the same settlement against fresh projections, run `bun scripts/qa/baseline/play.ts wildfire local-verify`. This checks 30 native ticks at speed 1 and requires independently verified layout reuse. Append a tick count to stop at a specific point in the local trace (1–240). For example, use `wildfire local-verify 240` to audit the whole trace through later harvests. It includes extra native reads and GPU synchronization. Never use its frames for a performance comparison.

## All three speeds with a released Mac build

Use [complete native tick windows](frame-windows.md) to compare the callback
stopwatch with the Unity frame clock. Use the same colony for both recordings.
A fresh opening tests the cost before ignition. A populated settlement tests
the effect of work, supply trips and changing water.

For a fresh opening, start a Folktails settlement on Plains at Easy difficulty without gameplay mods or tutorial and save before unpausing. For either colony, pin the save with `WILDFIRE_BASELINE_SOURCE` and `WILDFIRE_BASELINE_SHA256`. Verify the playtest ZIP against its published SHA-256 and set `WILDFIRE_QA_PACKAGE` to the extracted Wildfire directory containing `manifest.json`.

```sh
bun scripts/qa/baseline/play.ts control speeds
bun scripts/qa/baseline/play.ts wildfire speeds
python3 -B scripts/qa/baseline/compare.py CONTROL_TRIAL WILDFIRE_TRIAL
```

Leave the camera and controls alone. The recorder runs the first 96 native ticks at the first speed, the next 96 at the second, and the final 96 at the third. Each interval ending on a transition counts toward the previous speed. A missed transition invalidates the pair. Compare the same segment across runs since the three segments cover different parts of the day. This measures the opening minutes after loading a save with a stationary camera. It cannot establish how motion looks during camera pans or in a developed colony.

Speed sweeps use the same population check across all 289 samples. Both single-speed and sweep reports show the opening, changes and final counts in `population`. Pairs recorded before these counts were available report `null`. Mixing the two protocols fails, including when using `--previous`. Matching counts alone cannot establish that the same individuals did the same work.

The treatment copies the player package and adds the same recorder used in the control. The audit verifies all player file hashes against the local package receipt and checks the active Wildfire version in the game log against that manifest. Release builds omit detailed dispatch logging, so this comparison uses the runtime and GPU summaries. The reader also checks the log for projection or field audits when marker files are missing. Use a separate single-speed trace for detailed step timings.

For each speed, `longFrames` counts intervals of at least 50 ms. `perSecond` measures how often they occur. `elapsedPercent` is the share of total time spent in those intervals, including the first 50 ms. `scheduled` counts intervals containing at least one scheduled fire step, using the equivalent clock ticks in the control. `withCollection` counts intervals with a recorded collection. These counts can overlap.

For each speed, `scheduledFrames.n` counts frames containing at least one
scheduled step. `over25` within that group includes exactly 25 ms.
`over25PerSecond` divides the count by the full wall time at that speed.
Use this alongside the 50 ms counts to catch repeated skips around 33 ms.
These are intervals between updates. They include display pacing and
cannot identify which part of the dispatch consumed the frame budget.

### Resume a colony with Wildfire data

For a quiet save that already has a Wildfire snapshot, pin the same source,
checksum and extracted package as above. Record the Wildfire side only.
Loading without the mod could remove buildings, goods or jobs from the comparison.

```sh
bun scripts/qa/baseline/play.ts wildfire speeds
python3 -B scripts/qa/baseline/resumed_sweep.py WILDFIRE_TRIAL
```

The report reads the saved step and partial second from the copy, checks
the opening and closing GPU ticks and uses that clock for both callback
and Unity frame groups. Use `speeds` for frame pacing alone, `phases` to
add tick costs or `presentation` to include CPU and GPU frame timings.
Add `--previous EARLIER_WILDFIRE_TRIAL` to compare two builds.
Both runs must match on recording mode, save, game, display,
work schedule and population. `changeFromPrevious` pairs the same ticks
and counts complete fire periods at each speed. Negative timing changes
mean the later build took less time. To estimate Wildfire’s share
of the cost, use the paired test on a save both configurations can load intact.

### Query several replays together

Build a private SQLite file from matching 288-tick recordings with Steam
receipts and population counts. Use the same mode throughout an index
(`speeds`, `phases` or `presentation`). Use Python 3.11+
with SQLite serialization. The output must be a new file.

```sh
python3 -B scripts/qa/baseline/sweep_index.py artifacts/farm.sqlite TRIAL_A TRIAL_B --resumed
sqlite3 artifacts/farm.sqlite "SELECT tick, min(peak_ms), max(peak_ms)
  FROM steady WHERE due AND version <> 'control' GROUP BY tick
  HAVING min(peak_ms) >= 42 ORDER BY tick"
```

This finds scheduled ticks with a frame of at least 42 ms in every player run.
Omit `--resumed` for a fresh fire clock. Add `--control RECORDER_TRIAL` for
a matched recorder-only run. The control uses the same clock for comparison.
On a modded save it can lose buildings or jobs even if population matches.
Check older recordings for unreported graphics overrides before comparing.

`runs` identifies each trial and package. `population` holds the shared
schedule and counts. `ticks` records the callback gap for all 288 ticks.
Phase costs stay NULL for plain speed runs. When the end callback records
a frame number, it must agree with the Unity tick frame.
`frames` keeps individual intervals within 287 complete tick windows,
with missing CPU measurements stored as NULL. In `windows` and `steady`,
`first_slow_offset` gives the first Unity interval of at least 25 ms,
counting from zero on the tick frame. NULL means none crossed that threshold.
`steady` shows ticks 3–95 at each speed, excluding warmup and speed
transitions. `collections` includes callback gaps between ticks. Rebuild
from the original recordings when adding runs. Keep trial data and the index local.

For presentation recordings, join `steady` with `presentation` using
`(run,tick)`. The end-of-frame callback splits the tick’s CPU frame into
`to_end_ms` and `after_end_ms`. Compare those with the gap between
Present calls (`present_gap_ms`). GPU, render and wait times can overlap.
See [frame windows](frame-windows.md) for timing limits.

### Where does the extra time fall in the native tick?

Use the same save, package and settings as the three-speed comparison.
Run the two arms close together and reverse their order on a repeat.

```sh
bun scripts/qa/baseline/play.ts control phases
bun scripts/qa/baseline/play.ts wildfire phases
python3 -B scripts/qa/baseline/phases.py CONTROL_TRIAL WILDFIRE_TRIAL
```

For a separate comparison with Unity render and GPU timing, use
[the presentation sweep](frame-windows.md#unity-present-calls) on both arms.

Both arms sample the regular singleton
pass, the recorder's late tick and the callback that would schedule parallel
work. The recorder launches no jobs. The next update reads Timberborn's
`Ticker.LengthOfLastTickInSeconds` for the enclosing bucket pass. Each
of the 288 native ticks must fall in a separate update interval with
ordered timestamps. The bucket duration must fit inside that interval
and be long enough to contain all three callbacks. If several ticks land in
one update, only the last bucket duration is available. The recorder rejects
the run and logs the tick range, callback gap in milliseconds and collection
count for that interval and, when available, the preceding one. It also
reports the longest completed interval before rejection, how many updates
ago it ended and its collection count. That interval may be unrelated to
catch-up. A collection alone does not establish the cause of a stall.

`phases.paired` reports the median of Wildfire minus control at matching
native ticks, grouped by speed and whether a fire step was due. Compare
`total` (the update interval), `buckets` (native tick processing) and
`regularToScheduling` (the span between observer callbacks). These times
overlap. The observer does not time Wildfire exclusively. Its position
relative to other late singletons can vary with registration order.

Current recordings split `after` at the recorder’s Unity `LateUpdate` and
`WaitForEndOfFrame` callbacks on the tick frame. `schedulingToLateUpdate`,
`lateUpdateToEndOfFrame` and `endOfFrameToUpdate` add up to `after` on each
tick. The last span runs until the next recorder update and includes any
waiting between frames. These are elapsed times. They cannot distinguish
CPU work, GPU waits or display presentation. Compare older five-column
`phases.tsv` recordings with each other.

For Unity recordings, compare [whole fire periods](frame-windows.md#did-a-skip-move-to-the-next-native-tick)
before crediting a drop in slow scheduled windows. A skip can move into
the intervening native tick.

Add `--previous PREVIOUS_WILDFIRE_TRIAL` to compare two builds against
the same control. See [phase costs](phase-cost.md) for the meaning of the
paired differences and slow frame counts.

### How much work can fit in a tick?

Use the same pinned, paused save as the speed comparison. The recorder
adds synthetic work without loading Wildfire. Keep these trials separate
from ordinary controls.

To compare within one launch, run `bun scripts/qa/baseline/play.ts control budget-pairs`
and then `python3 -B scripts/qa/baseline/budget.py TRIAL`. Each block of
16 ticks tests eight delays in both directions. Each mirrored pair spends
the same total time at once or in 2 ms slices. The order for each delay
reverses in the next block. Pairs spanning a speed boundary are omitted.
A pair counts as `excluded` if population or work status differs, or if
the collection counter advances in either window (see `collectionTicks`).

For each speed and delay, `singleOnly`, `spreadOnly` and `both` count pairs
with a Unity frame of at least 25 ms anywhere in the respective windows.
Positive `medianPeakSavingMs` favors slicing. The 0 and 2 ms pairs do
identical work. Check those for timing noise before attributing differences
to scheduling. The experiment measures frame budget only. Real native
reads must still agree at the same simulation step.

To repeat the **same ticks** across two launches instead, run

```sh
bun scripts/qa/baseline/play.ts control budget
bun scripts/qa/baseline/play.ts control spread
python3 -B scripts/qa/baseline/budget.py BUDGET_TRIAL SPREAD_TRIAL
```

The same population check applies to these calibration pairs.
Both runs add the same 0–14 ms of synthetic work at each native tick.
The first spends it all in the late tick. The second spends at most
2 ms there and the rest in 2 ms slices on consecutive updates. The
boundary ticks at 96, 192 and 288 run unsliced in both and are excluded
from the comparison. The audit checks actual times against each enclosing
frame and rejects missing slices. A window starts with the tick frame
and ends just before the next tick frame. `over25` counts first frames
of at least 25 ms. `anyOver25` counts windows containing any such frame,
including stalls after the initial tick.

## First update

Run two short trials to isolate loading from the first scheduled fire step. Each stops at 30 native ticks. The cold build disables reuse of the initial layout. The prime run uses normal loading. Both must read the live colony and plan the first material handoff without relying on a prior field scan or stationary step. Use the same quiet opening for both runs. A membership change that forces a full rebuild invalidates this comparison. Neither trial requests an ignition.

    bun scripts/qa/baseline/play.ts wildfire cold
    bun scripts/qa/baseline/play.ts wildfire prime
    python3 -B scripts/qa/baseline/startup.py COLD_TRIAL PRIME_TRIAL

## Preparing fuel maps between steps

Use `bun scripts/qa/baseline/play.ts wildfire slices` for the full 1,185-tick recorder window with incremental copying enabled. Compare against the same recorder-only control as a normal build. This trial and the short startup experiment are mutually exclusive. A separate season or factory audit can opt in with both `WildfireVerifyProjection=true` and `WildfireSliceRegistry=true`.

Each rendered update can copy up to 512 existing entity or cell entries. Only a fire step or an independent capture can finish an incomplete copy and apply the actual changes. The preparation report counts rows available before a replacement. It counts each replacement once, distinguishing stock or terrain edits from full layout rebuilds. A fully copied map still needs live validation, damage, eligibility and handoff. Slice timings include the opening paused frames before the first step. The peak is the maximum recorded slice, including any coincident stall.

For a second full-window trial run `bun scripts/qa/baseline/play.ts wildfire paired`. It keeps the same 512-record preparation limit and changes the dispatcher interval to 1.2 seconds. With the stock native clock, the window then has 592 steps, one per two ticks. The comparison uses the actual dispatcher schedule for matching the recorder control and checks every tick. This changes the pace of step-based gameplay. Keep these trials on disposable copies.

For a held-wind factory replay, set WildfireVerifyProjection, WildfireSliceRegistry and WildfirePairedTicks to true for the paired run. Keep the first two flags and omit WildfirePairedTicks for the normal comparison. Check actual game ticks at each saved fire step separately because the two clocks differ.

After both factory runs, compare their seven saves with the command below. This requires all 48 dispatches in each trial, checks the saved clock against the native time and compares heat, flames and transport at equal fire steps. Field differences can also come from the extra time for native work.

    python3 -B scripts/qa/season/factory.py cadence NORMAL_FACTORY PAIRED_FACTORY

## Resident exposure

When the replay records resident exposure, the comparison reports `fuel.exposure` over the same fire steps as the timing sample. It rejects missing, duplicate or unavailable readings within that series. Historical captures without this series omit the section. The counts add observations over time. A resident missed twice contributes two skips. Check `boundedSkips`, `partialSteps` and `positionSkips` separately from the number of affected residents. A quiet colony can have zero exposures and still miss observations.

## Change notifications

Use `bun scripts/qa/baseline/play.ts wildfire watch` on the same disposable input, then compare to the recorder-only control with the normal command. The clock stays at one second. The experiment has two independent parts.

- The listener records initialized and deleted entity references. After the first sample, it checks those sets against the previous and current fuel owners in GUID order. A replacement with the same ID counts as both a departure and an arrival. The listener cannot change the fuel map. It only reports coverage.
- The plant experiment shares watched bindings with a second pass when the original list changes. Callbacks increment a revision. Only a successfully checked walk accepts the captured revision. Changes after that observation stay pending. A hit still checks placement, component identity, current yields, enablement and lifecycle readings. An extra rotating cohort receives a full check.

The comparison rejects missing counters, impossible totals, another seed in the middle of a run and shortcuts outside rechecked bodies. Counts are per object and direction within a fire step. Events on objects that never enter the fuel list still count. A construction site becoming eligible, for example, need not be a newly initialized entity. Do not infer that the listener covers stock, growth, harvest or placement changes from this test.

For a separate independent audit use `WildfireStreamPlants=true WildfireVerifyProjection=true` with a season or factory trial. Each shortcut checks against a fresh reading. `rechecked_streamed_plants` counts hits during the second pass alone. The ordinary plant counter also includes visits during a first pass that subsequently failed. Do not add those counts to estimate distinct plants.

### What a lifetime listener misses

`membership.withoutLifetimeEvents` counts intervals after the opening with
zero entity creation or deletion events. Each reported family shows how
many of these intervals still refreshed existing material and the total
number of rows refreshed. A row can recur in multiple intervals. Omitted
families lack instrumentation in older runs. Full rebuilds can change
other rows, so these counts are a lower bound on outstanding work.

Use lifetime events as evidence of membership. Deliveries, growth and
movement can change material without creating or deleting an entity.
A paired check found 48 changes to tree fuel height without corresponding
notifications. In a separate trial, 43 trees crossed a fuel height threshold
between a preview reading and the settled tick. Read growth at the settled
tick even when the tree has kept its identity.

## Reading native lists

For the ordinary clock, run `bun scripts/qa/baseline/play.ts wildfire` without trial flags. Under `fuel.costs.all`, the `bodies` timer covers live object projection including identity and history checks. The `environment` timer measures field capture outside body checks. When present, `fieldWorker` measures the water and soil work that can overlap those checks, including any early moisture planning. Serial reads report zero worker time. Do not add worker time to the frame total. All three measurements fall inside `capture`, which includes the recheck. Separate medians are not additive. Older logs without either detailed timer still work.

New diagnostic recordings split `bodies` into `bodyWalk` and `bodyAssembly`.
The walk includes live checks and ordering any rebuilt list. Assembly
combines the checked bodies with the settled fields after the worker joins.
The report subtracts the walk from the body time on each step before taking
medians. `bodyVerify` and `environmentVerify` measure the final checks inside
the reread. All four times come from the existing capture clocks.

Within `bodyWalk`, `bindings` spans launch through the last join.
`bindingLive` covers game thread checks, including Unity object validity
and tree growth. `walkOutsideBindings` covers the rest of the walk,
including fallback checks. Serial steps have zero binding times.
Discarded results still count as work in new recordings.

`bindingTail` starts when live checks finish and ends when all tasks
have returned. Detailed logs give the start and end of each managed read
in milliseconds from launch, followed by `worker` or `caller`. For example,
`native_left=0.210,3.501,worker` describes the first range of the list.
On hosts with at least eight logical processors, reads of 4,096 or more slots
split into thirds. These include `native_middle` alongside `native_left`
and `native_right`. Serial steps report `-` for left and right.
The [native timing reader](native_read_costs.py)
checks all dispatches, including those that share a frame. Only intervals
with a single dispatch contribute to the layout medians.

Within `bindingLive`, `bindingLiveOverlap` counts time when at least one
worker was in a managed read. Of that time, `bindingLiveBoth` counts time
when at least two were in a read. For example, during live checks from 1 to 5 ms,
reads from 0 to 4 and 3 to 7 overlap 4 ms of live checks and share 1 ms.
The reader clips the ranges and splits each tail before computing medians.

- `bindingTailRead` counts wall time inside any range. Overlap counts once.
  `bindingTailInline` is the part spent reading on the calling thread.
- `bindingTailGap` counts gaps before or between reads within the tail.
- `bindingTailReturn` covers the rest after the last read. If all reads
  finished before live checks ended, this covers the entire tail.

A task can be descheduled inside a read. These intervals cannot establish
CPU usage, the reason for a delay or the cost of running serially.
`bindingWorker` remains the longest range duration, including
simple buildings and plants. Older logs can have just this timer or omit
the range stamps. Never add it to live time or the tail.

Check `membership.serialRechecks` when a single rebuild stalls. It counts
steps and surviving bodies rechecked with no binding ranges. `peakTick`
identifies the first fire step with the most such bodies (`peakBodies`).
This includes small settlements where serial work is expected. A range
that ran on the caller still counts as a range. Older logs without range
stamps omit this summary.

The membership report counts `rebuildTreePairs` across intervals after
the opening sample. A pair means the lifecycle reader could use a standing
tree observation made in this same dispatch while rebuilding the native
projection. A checked tree can miss this count if its owner moved without
a confirmed match or the staged inventory declarations differ. The older
`native_paired_plants` counter covers only complete projection reuse and
stays zero on rebuilds. Older recordings omit the new count.

With both inner timers, `fieldOverlapMin` estimates how much of the field
worker ran during the body checks. The worker starts and finishes inside
the [native walk](../../../src/Wildfire.Timberborn/Runtime/TimberbornNativeProjection.cs).
At most `environment` milliseconds of the worker can fall outside the
body checks. The report subtracts that time from the worker duration on
each step, clamps negative differences to zero, then takes the median.
This gives a lower bound to the precision of the timers. It cannot
measure contention, time spent waiting for the worker or time saved.

For the independent correctness run, launch the season or factory observer with `WildfireVerifyProjection=true`. Each matching list revision is checked against a full ordered reference walk. The final counts include all verified hits within completed dispatches, including repeated reads during auditing. Zero hits are possible on runtimes that cannot access the list revision. An unchanged list says nothing about mutable fields on its members.

The comparison includes resident coverage and, where available, `residentFollowupMs`. This timer includes positions, field sampling, decisions, native effects and alerts. Its duration can include garbage collection. A new build also counts `exposure.settledSteps` for steps where resident sampling reused the current simulation result. Older archives omit this count. Separate verification builds compare each projected cell against GPU readbacks and must stay out of performance comparisons.

### Checking a faster reader

Compare each proposed shortcut against an independent full reading. Test
stock changes, disabled and replaced inventories, renamed components and
changed construction costs. Each change must invalidate the old reading.
Use the [settlement observer](../season/README.md#check-water-alongside-body-events)
to exercise water and body changes together.

Use the [stock](../../../tests/Wildfire.Timberborn.Tests/NativePhysicalInventoryCaptureTests.cs)
and [water](../../../tests/Wildfire.Timberborn.Tests/NativeFieldValuesTests.cs)
fixtures to measure allocations separately. Exercise contamination and overflow
alone and together. A faster worker can overlap the same main thread work,
and an allocation saving alone cannot establish a change in frame rate.
