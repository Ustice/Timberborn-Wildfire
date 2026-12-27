# Settlement frame comparison

Compare two uninterrupted replays from the same disposable copy source. The control contains one recorder assembly and its manifest in the local Wildfire slot. It keeps empty top-level folders because Documents can recreate them during staging. The audit checks the entire tree and rejects links and every file except the recorder and manifest. The treatment uses the same recorder source and the standard game adapter with development command access disabled. Each recorder build embeds the location of its own disposable copy. No Harmony patches are required.

Check the `graphics` field alongside `display`. Timberborn can render at a lower scale while reporting the same window size. Paired runs must match the logged Metal device, display resolution, fullscreen mode, resolution scale, VSync count and frame limit. A blank limit is recorded as an empty string. The audit rejects changes during sampling. Two logs without native graphics readings can still be compared, with `graphics` set to null. Keep the quality preset and camera fixed separately.

This is a local Mac harness. It uses the shared QA lock, normal Steam launch and the pinned Folktails save at day 452. The optional Hats, Camera Bookmarks and Wildfire Asset Preview flags must already exist on this machine. The harness journals their initial values, disables them while holding the lock and restores the values before returning the original mod. The archive check rejects any extra enabled mod. The launcher never sends a command to an existing Timberborn process. Keep saves, logs and traces private.

Set `WILDFIRE_QA_BRANCH=experimental` on both launches to pin the Steam build. The control must load the exact save with Frame Recorder alone and finish recording. The Wildfire run still requires all compatibility checks. For each pinned run, the comparison checks the Steam receipt against the launch journal, opened save, active mod, manifest, game version and recorded Wildfire probe count where applicable. Both runs must use the same branch, build, Mac depot and managed assemblies. This also applies to two recorder calibrations or two startup runs. Older pairs without either receipt still use the game version from both logs.

[Recording checks](recording.py) require one start and one completion with the exact tick and frame totals. A speed sweep uses 96 native ticks per speed. [Frame analysis](compare.py) checks the clock and joins measured intervals to fire steps.

Run the following commands in order. Use the intended Mac compute and effects bundles for the Wildfire run. The same private bundle overrides as the season trials are supported. Leave unrelated environment flags unset.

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

When membership changes, settlement timings and field paths are recorded, `fieldPaths` groups single-step frames by layout change, owner change and field path. A replacement counts once under `multiple`. Compare `+Crop` and `-Crop` separately. Only completion of a simulation kernel identifies a solver step. Cold wetness and material edits can also read back changes. Each group reports the sample count and median frame, total stage and settle times in milliseconds, including frames with collections. The settle stage includes the check for hot targets. These elapsed times cannot isolate CPU work from GPU waits.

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

The local comparison runs for 240 native ticks at speed 1. It checks identical source hashes, display, game version, opening clock and work status at shared ticks. The recorder captures the actual start of the loaded world, including any native migration. Comparisons use the standard fire cadence. A load failure or missing fire dispatch invalidates the trial. Keep save paths, inputs and raw traces private.

For a separate diagnostic run, use `bun scripts/qa/baseline/play.ts wildfire local-trace`. This records stage times, net heap changes, and the families entering or leaving the observed set. It compares native create and delete notifications to the two settled observations. It leaves plant streaming disabled. The report includes median stage times for all steps and net managed heap changes for single-step intervals where neither the frame nor the recorded lifecycle reported a collection. The heap estimate is process-wide, can be negative, and does not count allocations. Keep these measurements separate from normal runs because tracing adds work.

The [capture trace](../../../src/Wildfire.Timberborn/Qa/NativeCaptureTrace.cs) counts each material owner once. The [replay check](../field/body_counts.py) requires `native_bodies_reused + native_bodies_built = native_admitted_bodies = member_count` at every step. Older traces without the admitted count remain readable. They counted probes of excluded tree remnants, which inflated all 20 rebuilds in the day 452 replay by 56 each.

Each refreshed body must have been built during a retained walk. A rebuilt projection reports zero refreshes even when it built new bodies. On rebuilds, `rebuildTreePairs` and `rebuildCropPairs` count lifecycle readings matched to verified owners after the opening sample. Each family needs its own standing plant checks. The combined count cannot exceed the retained prefix plus directly rechecked bodies on that step. The audit checks even steps that share a frame and excludes those frames from both cost breakdowns.

Use `WildfireAuditFieldDeltas=true bun scripts/qa/baseline/play.ts wildfire local-trace` to check the settled field and both immutable views against all five GPU planes. The recorder checks the opening publication and one publication per dispatch through all 144 fire steps, starting from the loaded tick. It reports three kinds of coverage.

- `handoffs` counts cold transfers checked against a complete scan.
- `stock` counts building updates that kept their occupied slots without requesting transfers.
- `growth` counts single tree updates that requested new slots.

For both local plans the runtime checks bindings, fuel, contributors and handoff requests against a full rebuild. A simultaneous stock and plant change needs full planning and earns neither count. Zero means the run did not cover that path. The extra GPU reads affect every step, even when all three counts are zero. The frame comparison rejects these recordings, including older trials identified by their verification messages.

To audit the same settlement against fresh projections, run `bun scripts/qa/baseline/play.ts wildfire local-verify`. This checks 30 native ticks at speed 1 and requires independently verified layout reuse. It includes extra native reads and GPU synchronization. Never use its frames for a performance comparison.

## All three speeds with a released Mac build

[Compare complete native ticks](frame-windows.md) with both the callback
stopwatch and the Unity frame clock. This includes the 0.1.0.64 replay
and a scheduling experiment that moved a skip to a later frame.

Start a new Folktails settlement on Plains at Easy difficulty without gameplay mods or tutorial. Save before unpausing. Pin that private save with the same two environment variables as above. Verify the playtest ZIP against its published SHA-256 and set `WILDFIRE_QA_PACKAGE` to the extracted Wildfire directory containing `manifest.json`.

```sh
bun scripts/qa/baseline/play.ts control speeds
bun scripts/qa/baseline/play.ts wildfire speeds
python3 -B scripts/qa/baseline/compare.py CONTROL_TRIAL WILDFIRE_TRIAL
```

Leave the camera and controls alone. The recorder runs the first 96 native ticks at the first speed, the next 96 at the second, and the final 96 at the third. Each interval ending on a transition counts toward the previous speed. A missed transition invalidates the pair. Compare the same segment across runs since the three segments cover different parts of the day. This measures the opening minutes after loading a save with a stationary camera. It cannot establish how motion looks during camera pans or in a developed colony.

Both `speeds` and `phases` record adult, child and bot counts while paused and at each late tick. The comparison checks all 289 samples, even when the opening and closing totals match. The report shows the opening, changes and final counts in `population`. Pairs recorded before these counts were available report `null`. Mixing the two protocols fails, including when using `--previous`. Matching counts alone cannot establish that the same individuals did the same work.

The treatment copies the player package and adds the same recorder used in the control. The audit verifies all player file hashes against the local package receipt and checks the active Wildfire version in the game log against that manifest. Release builds omit detailed dispatch logging, so this comparison uses the runtime and GPU summaries. The reader also checks the log for projection or field audits when marker files are missing. Use a separate single-speed trace for detailed step timings.

### Opening comparison on macOS Experimental 1.1.2.9

One paired run of 0.1.0.8 on an M2 Pro at 1920×1080 with VSync, 13 residents and no fire alerts. Each row covers 96 native ticks. Counts include the opening tick. Frame times measure intervals between Unity updates.

| Speed | Control p99 (ms) | Wildfire p99 (ms) | Control ≥50 ms | Wildfire ≥50 ms |
| --- | ---: | ---: | ---: | ---: |
| 1 | 26.32 | 117.02 | 1 | 58 |
| 2 | 26.29 | 116.81 | 0 | 58 |
| 3 | 26.12 | 127.39 | 0 | 57 |

All 172 intervals due for a fire step exceeded 50 ms with Wildfire. The median was 116.38 ms against 24.41 ms at those same ticks in the control. One collection was recorded, during a 365.71 ms interval. The roughly 16.7 ms median at each speed conceals the recurring stalls. Use the paired tick counts, p99 and slow frames to check fixes. Repeat on other hardware before generalizing.

A separate normal-speed diagnostic replay of the same opening had zero ignitions. All 144 fire-step frames took at least 50 ms, including 139 with a reused layout. Median dispatch time was 66.28 ms within a median step frame of 117.16 ms. Native environment reads took 19.70 ms, body checks 19.19 ms and terrain verification 10.16 ms. These are individual medians. The remaining frame time includes work outside the dispatch timer and cannot be assigned to a specific subsystem from this trace.

### Frequency of long frames on a quiet opening

For each speed, `longFrames` counts intervals of at least 50 ms. `perSecond` measures how often they occur. `elapsedPercent` is the share of total time spent in those intervals, including the first 50 ms. `scheduled` counts intervals containing at least one scheduled fire step, using the equivalent clock ticks in the control. `withCollection` counts intervals with a recorded collection. These counts can overlap.

On Experimental 1.1.2.9 the 0.1.0.14 Mac package and a fresh recorder-only control each ran 288 ticks from the same paused Easy Folktails opening on Plains. The mod ran first. Both used 1920×1080 with vertical sync and a fixed camera. No fires were reported.

| Speed | Control ≥50 ms | Wildfire ≥50 ms | Wildfire ≥50 ms per second | Share of elapsed time | Coincided with fire steps |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1 | 1 | 54 | 0.95 | 6.83% | 53 |
| 2 | 0 | 49 | 1.70 | 11.20% | 49 |
| 3 | 0 | 43 | 2.24 | 14.61% | 43 |

Across 172 matched ticks due for a fire step, the median interval was 65.48 ms with Wildfire and 17.56 ms in the control. All 172 took longer with Wildfire. The median of paired differences was 39.14 ms. Only one of the 146 long frames coincided with a collection. This locates the recurring pauses in the schedule but cannot distinguish native capture, planning, GPU work and frame pacing. The ordinary median frame at each speed was about 16.7 ms on both sides.

### Quiet field in the Mac packages

These paired Plains openings each covered 96 native ticks per speed at 1920×1080 with vertical sync. The recorder measured 172 frames containing scheduled fire steps, including startup. The control median for the corresponding ticks was 24.41 ms.

| Playtest | Step median (ms) | Step p95 (ms) | Steps ≥50 ms | Steps ≥100 ms |
| --- | ---: | ---: | ---: | ---: |
| 0.1.0.11 | 66.61 | 92.92 | 160 | 6 |
| 0.1.0.12 | 66.77 | 109.60 | 171 | 15 |

The median across all frames was about 16.7 ms at each speed in both builds. Neither run had a recorded collection. The later build did less background scanning and stopped submitting empty effects, but the step stalls persisted and the slowest frames were more frequent in this run. Repeat alternating builds before attributing the difference to a specific change.

### Checking the terrain and ash changes

For the same 240-tick diagnostic replay at normal speed, the terrain and soil indices were reusable on 143 of 144 steps. The first step established both comparisons. A second change allowed native crop growth to reuse the clean ash requests while the published transport plane remained identical.

| Diagnostic build | Environment median (ms) | Terrain check median (ms) | Step frame median (ms) | Step frames ≥100 ms |
| --- | ---: | ---: | ---: | ---: |
| Original | 19.70 | 10.16 | 117.16 | 140 |
| Terrain and soil | 11.42 | 0.74 | 100.70 | 102 |
| Terrain, soil and ash | 11.43 | 0.75 | 80.83 | 10 |

Each row represents one uninterrupted replay. The final run still had 144 step frames ≥50 ms, including six that rebuilt the layout. Native body checks took a median 20.48 ms. Compare the packaged version separately before attributing any change to player builds.

### Reading live fields on a quiet map

Two further diagnostic replays used the same Plains opening, requested speed 1 and the normal fire clock. The first read soil and liquid directly into fresh arrays when the sites matched. The second also reused immutable safety views across uninterrupted rests. Each row covers 144 fire steps in 240 native ticks, including the opening step.

| Build | Environment median (ms) | Completion callbacks median (ms) | Step frame median (ms) | Step frames ≥100 ms |
| --- | ---: | ---: | ---: | ---: |
| Earlier terrain, soil and ash changes | 11.43 | 6.005 | 80.83 | 10 |
| Direct live readings | 6.32 | 6.055 | 78.14 | 18 |
| Direct readings and safety view reuse | 6.12 | 0.013 | 67.46 | 10 |

The combined run had 118 rests. All 144 step frames still exceeded 50 ms. The longest took 333 ms and the run included one collection. Native body checks remained expensive at 22.22 ms median. Completion callbacks include construction safety and other listeners. These runs show lower typical cost and no clear improvement in the longest stalls. They do not measure the cost of fighting a fire.

### Material scans between steps

Two more speed 1 replays of the same opening measured the CPU work spread over rendered frames. The diagnostic `frameScan` counters accumulate from initialization through the last accepted plan. Time includes owner checks and calls that have no cells left to visit. The cell count covers only the dense pass.

| Scan policy | Dense cells checked | Cumulative scan time (ms) | Step frame median (ms) |
| --- | ---: | ---: | ---: |
| Restart at each publication | 309,460,992 | 4,062 | 67.40 |
| Carry across uninterrupted rest | 51,707,904 | 657 | 66.84 |

These totals cover 240 native ticks and 144 fire steps with no ignitions in each run. The saving is mostly between steps. The mod still spends time reading native entities and reconciling the world on step frames.

A third replay also suspended the fire renderer. The diagnostic recorded one `wildfire_visuals_idle` and no resumption through 240 ticks. The step frame median remained 66.84 ms. Frames without native ticks stayed near the display interval in both runs. Skipping two full-grid shader dispatches on a quiet map reduces submitted work. This comparison shows no measurable gain in typical frame time on this Mac.

### Overlapping field and body reads

A 240-tick Plains diagnostic run with 144 fire steps put the median worker time at 5.39 ms. Field time outside the body checks fell from 6.58 to 0.97 ms compared with the earlier serial run. Median body time was 22.19 and 22.12 ms respectively. Median advancement fell from 39.37 to 33.60 ms, but the step frame median went from 66.68 to 61.71 ms and the number of frames reaching 50 ms increased from 114 to 134. These are separate runs on the same opening. They support an overlap saving inside capture and do not establish smoother play.

On Steam Experimental 1.1.2.9 a separate 30-tick verification run with the assembly check enabled used the serial path for the first fire step and the field worker for the next 17. Each result passed an independent complete comparison. Keep this run out of frame timing.

### Checking retained bodies and bushes

Three diagnostic replays of the same opening used 240 native ticks, 144 fire steps and no ignitions. Times are medians in milliseconds.

| Change | Membership | Plan | Advance | Step frame | Step frames ≥50 ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| Quiet renderer | 4.50 | 3.44 | 46.25 | 66.84 | 141 |
| Reuse verified material support | 1.93 | 0.73 | 39.63 | 66.65 | 138 |
| Also pair bush observations | 1.93 | 0.64 | 39.37 | 66.68 | 114 |

The last replay paired 4,658 plant checks per step at the median, up from 4,338. The slowest frame still took 350 ms. These single runs show less work during membership and planning but do not establish a separate speedup from bushes. An independent 30-tick replay checked 16 reused layouts, 17 reused native projections and three incremental updates across 18 fire steps.

### New plants during a quiet opening

Three diagnostic replays used the same paused Easy Folktails start on Plains, each for 240 game ticks and 144 fire steps at speed 1. The game added different plants on each run. Each membership change added one tree or crop. The projection and registry column measures those two stages together on the first such change. The other timings are medians across changes. All times are milliseconds.

| Build | Changes | First projection and registry | Field time outside body checks | Plan after membership | Frame with change |
| --- | ---: | ---: | ---: | ---: | ---: |
| Before | 9 | 46.99 | 5.71 | 21.33 | 116.24 |
| Overlap field reads and planning, merge ordered bindings | 7 | 49.11 | 0.94 | 12.70 | 100.75 |
| Also keep the initial projections | 5 | 7.66 | 0.94 | 12.63 | 107.27 |

At load, the simulator and each captured body now share the same immutable projection. The first addition can therefore keep unchanged cells. The field worker finishes before the game thread assembles the complete observation. During planning the damage worker can start at 4,096 retained bodies, which includes this opening with 5,195 bodies. Timing within the worker overlaps the other stages. Process heap changes in these intervals include all threads.

The smaller first rebuild did not eliminate long frames. The median frame with a fire step and no membership change after startup was 49.89 ms before and 50.09 ms in the final run. These short replays measure a quiet settlement. Use the packaged speed sweep separately to check player-visible performance.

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

| Recorded opening | Intervals | Added / removed owners | Missed lifetime events for those changes | Quiet intervals | Quiet plant refreshes | Quiet building refreshes |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Fresh Plains | 563 | 14 / 0 | 0 | 548 | 85 in 79 intervals | 0 |
| Established district | 710 | 42 / 42 | 0 | 647 | 5 in 5 intervals | 102 in 95 intervals |

Use lifetime events as evidence about membership. Test growth, stock and
placement separately against full reads before depending on notifications
for those facts. Neither run proves coverage on other saves.

## Reading native lists

For the ordinary clock, run `bun scripts/qa/baseline/play.ts wildfire` without trial flags. Under `fuel.costs.all`, the `bodies` timer covers live object projection including identity and history checks. The `environment` timer measures field capture outside body checks. When present, `fieldWorker` measures the water and soil work that can overlap those checks, including any early moisture planning. Serial reads report zero worker time. Do not add worker time to the frame total. All three measurements fall inside `capture`, which includes the recheck. Separate medians are not additive. Older logs without either detailed timer still work.

New diagnostic recordings split `bodies` into `bodyWalk` and `bodyAssembly`.
The walk includes live checks and ordering any rebuilt list. Assembly
combines the checked bodies with the settled fields after the worker joins.
The report subtracts the walk from the body time on each step before taking
medians. `bodyVerify` and `environmentVerify` measure the final checks inside
the reread. All four times come from the existing capture clocks.

Within `bodyWalk`, `bindings` spans launch through both joins.
`bindingLive` covers game thread checks, including Unity object validity
and tree growth. `walkOutsideBindings` covers the rest of the walk,
including fallback checks. Serial steps have zero binding times.
Discarded results still count as work in new recordings.

`bindingTail` starts when live checks finish and ends when both tasks
have returned. Detailed logs give the start and end of each managed read
in milliseconds from launch, followed by `worker` or `caller`. For example,
`native_left=0.210,3.501,worker` describes the first half of the list.
Both ranges are `-` on a serial step. The [native timing reader](native_read_costs.py)
checks all dispatches, including those that share a frame. Only intervals
with a single dispatch contribute to the layout medians.

Within `bindingLive`, `bindingLiveOverlap` counts time when at least one
worker was in a managed read. Of that time, `bindingLiveBoth` counts time
when both were in a read. For example, during live checks from 1 to 5 ms,
reads from 0 to 4 and 3 to 7 overlap 4 ms of live checks and share 1 ms.
The reader clips the ranges and splits each tail before computing medians.

- `bindingTailRead` counts wall time inside either read. Overlap counts once.
  `bindingTailInline` is the part spent reading on the calling thread.
- `bindingTailGap` counts gaps before or between reads within the tail.
- `bindingTailReturn` covers the rest after the last read. If both reads
  finished before live checks ended, this covers the entire tail.

A task can be descheduled inside a read. These intervals cannot establish
CPU usage, the reason for a delay or the cost of running serially.
`bindingWorker` remains the longer of the two range durations, including
simple buildings and plants. Older logs can have just this timer or omit
the range stamps. Never add it to live time or the tail.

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

A 360-tick private Plains trial alternated ordinary soil queries with
direct array reads on Mac Experimental 1.1.2.9 at 3×. After warmup we
used steps 9–212 with reused layout and projection, no rebuilt body records,
no growth plan and no recorded collection. Times below are medians.

| Soil reader | Steps | Body checks | Field worker | Minimum overlap | Capture including recheck |
| --- | ---: | ---: | ---: | ---: | ---: |
| Ordinary | 80 | 5.07 ms | 4.47 ms | 4.18 ms | 6.78 ms |
| Direct | 82 | 5.07 ms | 3.87 ms | 3.60 ms | 6.79 ms |

Faster soil reads left much of the same work on the game thread.
Across **all** 102 complete periods per arm, including changes, 91
ordinary and 98 direct periods contained a frame of at least 25 ms.
We dropped the direct array access. Measure both sides together before
drawing conclusions from a faster worker.

For the independent correctness run, launch the season or factory observer with `WildfireVerifyProjection=true`. Each matching list revision is checked against a full ordered reference walk. The final counts include all verified hits within completed dispatches, including repeated reads during auditing. Zero hits are possible on runtimes that cannot access the list revision. An unchanged list says nothing about mutable fields on its members.

The comparison includes resident coverage and, where available, `residentFollowupMs`. This timer includes positions, field sampling, decisions, native effects and alerts. Its duration can include garbage collection. A new build also counts `exposure.settledSteps` for steps where resident sampling reused the current simulation result. Older archives omit this count. Separate verification builds compare each projected cell against GPU readbacks and must stay out of performance comparisons.

## Standing tree observations on Plains

On macOS Experimental 1.1.2.9, the 0.1.0.31 package still recorded 16 of 172 scheduled frames at or above 50 ms on the fresh Easy Folktails opening. The first scheduled frame took 156 ms. The recorder-only control had no scheduled frames that long. The game ran at 1920×1080 with vertical sync.

Two private 600-tick trials at 3× alternated the prior and candidate paths in a repeating ABBA sequence. We compared single-step frames after startup that retained the projection and layout. Reusing just the growth value reduced median body checks from 9.74 to 9.07 ms. Staging the matching tree observation during the visit reduced them from 9.53 to 8.19 ms in the second trial (174 prior, 172 candidate). Median frame times in that trial were 33.14 and 33.17 ms. New arrivals still produced long frames. This measures a reduction in body-check cost. It does not establish smoother motion.

For the independent check use the same opening with `wildfire local-verify`. A private run extended to 72 ticks verified 43 dispatches, 179,990 matched tree readings and seven plant refreshes. To stress fallback separately, after the managed workers joined we temporarily rejected every eighth body index with an accepted tree and cleared its pairing by making an unpaired read. The serial path restored 13,832 readings across 26 audited dispatches. Neither alternating paths nor forced misses are enabled in the player build.

### Rechecking support when plants change

On Experimental 1.1.2.9 a private 900-tick Plains run at speed 3 alternated complete and incremental checks in repeating ABBA order, with independent counters for updates and membership changes. Both paths looked up the changed tree. The complete path also rebuilt the settlement eligibility list and checked the tree against it. Compare the sum of membership and planning time because the incremental check happens earlier in the step.

| Single-step frames after startup | Frames | Median membership + planning | Median frame | Frames ≥50 ms |
| --- | ---: | ---: | ---: | ---: |
| Tree growth, full | 32 | 7.21 ms | 49.82 ms | 16 |
| Tree growth, incremental | 32 | 4.54 ms | 42.06 ms | 2 |
| Membership change, full | 8 | 19.60 ms | 66.83 ms | 8 |
| Membership change, incremental | 10 | 17.56 ms | 60.19 ms | 9 |

These events involved different plants in one run. Frame times include outside work and display scheduling. The shorter internal times support keeping the change. The remaining slow frames still warrant testing with the normal player package.

A full projection audit checked 117 dispatches, including three membership changes and 15 plant refreshes, without taking the local growth shortcut. The separate field audit checked 181 settled updates and compared all 17 local growth plans against complete rebuilds. Both runs used the same fresh Plains opening.

### Rechecking native ownership on Plains

A private trace alternated the 0.1.0.34 owner check and the declaration-based
check in ABBA order over 420 native ticks at 3×. The fresh Folktails opening
used the same compute and effects bundles. The table excludes startup and
uses single-dispatch frames. Update time sums dispatch and follow-up work
on the game thread. It excludes drawing and waiting for the next frame.

| Type | Original / revised frames | Median update time | Median frame time |
| --- | ---: | ---: | ---: |
| Steady | 105 / 106 | 18.52 → 16.84 ms | 33.12 → 33.29 ms |
| Tree growth | 16 / 11 | 21.45 → 19.89 ms | 32.84 → 33.10 ms |

The identity merge and membership check together took a median 1.99 ms
on steady updates and under 0.01 ms with reuse. The two groups experienced
different events. The saving did not translate into a shorter median frame.
Six of the nine membership changes still took at least 50 ms on screen.
An independent projection run compared 20 observations including four
patches with full native reads. It forced full membership validation even
when the identity order matched.

### A new plant in an established projection

A 940-tick Plains trace at 3× alternated the 0.1.0.35 and revised paths in
ABBA order across membership changes. Twelve trees and two crops appeared.
Each group had seven single-dispatch frames. Median native capture fell
from 16.99 to 14.79 ms. This includes the extra time staging tree readings
on the first visit. Median frame time was 50.82 and 49.72 ms respectively.
Four original and one revised frame took at least 50 ms. These are different
events in a small sample, so use the regular speed sweep to assess skipping.

An independent full projection run checked 115 dispatches including shutdown.
It verified 111 reused layouts, four membership changes and 15 patches.
The audit also compared the paired body and inventory arrays with separately
sorted captures.

### Removals and replacements in a working district

A private 790-tick Folktails replay at 3× alternated the 0.1.0.36 and revised
plant checks in ABBA order for changes that broke the registry prefix.
The revised checks stop at the first different entity. Each measured frame
contained one dispatch. Excluding the initial dispatch left 14 earlier and
16 revised samples. No collection occurred in those frames.

| Median time | Earlier | Revised |
| --- | ---: | ---: |
| Native body capture | 13.37 ms | 11.69 ms |
| Entire capture | 17.22 ms | 14.61 ms |
| Simulation advance | 34.11 ms | 31.89 ms |
| Frame | 50.51 ms | 50.08 ms |

The two groups encountered different changes. Eleven earlier and ten revised
frames still reached 50 ms. The cheaper capture does not resolve skipping.
An independent 195-tick projection audit of this district checked 117
dispatches, including 20 rebuilt projections. The normal player build has
neither the timing switch nor the independent audit.

### Crop and berry checks alongside the game thread

A 520-tick Folktails replay at 3× alternated the 0.1.0.37 and revised checks
in ABBA order. Of 156 dispatches per setting, 134 earlier and 136 revised
frames had one dispatch, no collection and a reused layout. The revised
path accepted a median of 1,041 of 1,045 field candidates.

| Median time | Earlier | Revised |
| --- | ---: | ---: |
| Native body capture | 8.45 ms | 7.89 ms |
| Entire capture | 9.64 ms | 9.15 ms |
| Simulation advance | 12.49 ms | 11.85 ms |
| Frame | 33.65 ms | 33.65 ms |

This saved capture time without a measurable change to typical frame time.
A separate 195-tick verification run checked 118 projections against serial
reads, including 20 rebuilds. Both runs used private diagnostic builds.

### Plant placement on a fresh map

On macOS Experimental 1.1.2.9 a fresh Plains Easy Folktails opening ran for
520 native ticks at 3×. A private build alternated the 0.1.0.38 and revised
placement checks in ABBA order. Of 156 dispatches per setting, 151 earlier
and 153 revised frames contained a single dispatch after startup with a
reused projection and layout. Neither group recorded a collection.

| Median time | Earlier | Revised |
| --- | ---: | ---: |
| Slower plant worker | 4.23 ms | 4.55 ms |
| Native body capture | 8.22 ms | 7.50 ms |
| Entire capture | 10.56 ms | 9.89 ms |
| Frame | 41.18 ms | 40.62 ms |

Worker time overlaps the game thread. Both paths still missed the
16.7 ms frame budget. A separate audit of a developed Folktails district
compared the revised checks with full serial readings over 196 native ticks.
It verified 119 dispatches including shutdown, with 99 reused layouts and
26 patches. The timing switch and audit stay out of the playtest.

### Moisture commands and workplace safety

Two private builds on macOS Experimental 1.1.2.9 alternated serial and
concurrent work in ABBA order on a fresh Plains Easy Folktails map. Each
ran for 520 native ticks at 3× with 156 dispatches per setting. The table
uses frames with one dispatch, a reused layout and a reused projection
after startup. Neither run recorded a collection.

| Work under test | Serial / concurrent samples | Median stage, ms | Median dispatch, ms | Median frame, ms |
| --- | ---: | ---: | ---: | ---: |
| Final checks and moisture commands | 151 / 152 | 2.29 / 1.19 | 15.85 / 14.84 | 33.46 / 33.47 |
| Workplace safety after dispatch | 153 / 149 | 2.21 / 1.32 | 14.97 / 13.97 | 33.47 / 33.45 |

The second build already ran moisture planning concurrently. Compare
settings within a row. For the first row add each step's `reread_ms`
and `verify_ms` before taking the median because the worker finishes
during the native checks. The second row uses `closure_ms`. Both changes
reduced elapsed time on the dispatch path. The typical frame still missed
the 16.7 ms deadline.

A separate projection audit ran the combined changes in a developed
day 452 Folktails district for 196 native ticks. All 117 dispatches
matched the serial moisture commands and live owner checks. The replay
included 70 moisture commands, 23 fuel handoffs and up to seven retired
owners. These measurements used private diagnostics.

### First-use compilation and fire feedback

A fresh Plains Easy Folktails opening on macOS Experimental 1.1.2.9 ran
for 30 native ticks at 1× in each of three separate private processes.
There were 18 scheduled updates in each run and no recorded collections.

| Private build | First dispatch | First delivery | First scheduled frame | Median of next 17 |
| --- | ---: | ---: | ---: | ---: |
| 0.1.0.40 code | 100.35 ms | 26.80 ms | 166.92 ms | 33.52 ms |
| Revised feedback | 95.98 ms | 23.30 ms | 162.06 ms | 33.12 ms |
| Revised feedback and load preparation | 62.52 ms | 21.74 ms | 117.35 ms | 32.84 ms |

The last run spent 80.48 ms preparing 576 methods at load. The diagnostic
build includes methods omitted by the player build. One run of each variant
can separate the first spike from the recurring pauses but cannot establish
a typical improvement. Keep any probes that compile extra methods out of
the measured interval.

A separate .NET 10 Release measurement used the player configuration,
null sinks, 64 warmup calls and per-thread allocation counters around
repeated calls to the delta consumer. For 300 batches of 4,096 simultaneous
ignitions, mean allocated bytes per call fell from 788,824 to 180,713.
For 20,000 empty updates the figures were 1,232 and 448 bytes. These are
isolated managed allocations and exclude the solver, native work and Unity.

### Recurring skips before the first fire

We compared the extracted 0.1.0.41 Mac package against a recorder-only
control on the same paused Plains Easy Folktails opening. Each run covered
288 native ticks on Experimental 1.1.2.9 at 1920×1080 with VSync. Neither
run recorded a collection. There were no fire alerts.

Only four of the 172 frames due for a fire step reached 50 ms with
Wildfire. **All 172 reached 25 ms**, compared with two at the same ticks
in the control. The median frame at those ticks was 33.44 ms with Wildfire
and 16.72 ms in the control. Across the other 116 matched native ticks the
median paired difference was 0.02 ms.

| Speed | Control ≥25 ms at scheduled ticks | Wildfire ≥25 ms at scheduled ticks | Wildfire occurrences per second |
| --- | ---: | ---: | ---: |
| 1 | 1/57 | 57/57 | 1.00 |
| 2 | 1/58 | 58/58 | 2.01 |
| 3 | 0/57 | 57/57 | 2.97 |

For each speed, `scheduledFrames.n` counts frames containing at least one
scheduled step. `over25` within that group includes exactly 25 ms.
`over25PerSecond` divides the count by the full wall time at that speed.
Use this alongside the 50 ms counts to catch repeated skips around 33 ms.
These are intervals between updates. They include display pacing and
cannot identify which part of the dispatch consumed the frame budget.

### How much work can fit in a tick?

Use the same pinned, paused local save as the speed comparison. These
two recorder-only runs inject delays and cannot serve as vanilla controls.
Neither loads Wildfire gameplay.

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
from the table. The audit checks actual times against each enclosing
frame and rejects missing slices. A window starts with the tick frame
and ends just before the next tick frame. `over25` counts first frames
of at least 25 ms. `anyOver25` counts windows containing any such frame,
including stalls after the initial tick.

One Plains Easy Folktails opening on Mac Experimental 1.1.2.9, 1920×1080,
VSync on. Counts below use `anyOver25` across all three speeds.

| Added time | One block | Spread across frames |
| --- | ---: | ---: |
| 0 ms | 1/36 | 1/36 |
| 2 ms | 1/35 | 4/35 |
| 4 ms | 10/36 | 5/36 |
| 6 ms | 23/35 | 7/35 |
| 8 ms | 28/36 | 7/36 |
| 10 ms | 34/35 | 4/35 |
| 12 ms | 36/36 | 6/36 |
| 14 ms | 36/36 | 5/36 |

The spread run had one recorded collection on its first tick at zero
added delay. The single-block run had none. At 1×, 2× and 3× respectively
the single-block run had 59, 58 and 52 affected windows out of 95 each.
The spread run had 30, 9 and 0. The identical 2 ms condition also
varied between runs. These timings suggest testing short slices of
independent work. They do not establish that a native reading remains
valid until the next tick or that splitting real dispatches is safe.

### Can a tree reading from an earlier frame be reused?

A private diagnostic build sampled standing trees in short passes between
dispatches on the same Plains opening at 3×. The game thread read
liveness, template and leftover status, death, growth progress and fuel
height agreement. It checked elapsed time every 32 bodies and yielded
after roughly 1.4 ms. The normal settled walk still read every tree and
alone supplied gameplay. This experiment added work to measure staleness.

Across 520 native ticks and 312 dispatches, all 1,307,540 earlier readings
had a settled comparison. The median dispatch used three preview passes
totaling 3.21 ms. No sampled liveness, template or death checks changed.
Growth progress changed 132,462 times. In 39 dispatches a total of 43
trees changed whether their growth matched their recorded fuel height.
Even a tree that keeps its identity and survives the whole interval
can add a layer of fuel. Keep the growth clock check at the settled tick.

### Comparing settled readings on Plains

Two private traces on the same Easy Folktails opening at 3× on Mac
Experimental 1.1.2.9 alternated comparison paths in groups of four steps.
For each trace we excluded the first eight steps, changed projections or
layouts, growth handoffs and collections recorded during planning. Times
below are medians in milliseconds. Compare paths within each trace.

| Trace | Path | Steps | Field worker | Capture | Dispatch |
| --- | --- | ---: | ---: | ---: | ---: |
| 400 native ticks | Combined field read | 102 | 6.89 | 10.46 | 14.57 |
| 400 native ticks | Separate water and soil workers | 98 | 3.62 | 11.86 | 15.95 |
| 360 native ticks | Original comparisons | 88 | 6.22 | 9.08 | 12.72 |
| 360 native ticks | Match wet sites and exact tree readings | 92 | 5.32 | 8.25 | 12.17 |

The separate workers moved the baseline comparison onto the game thread
after both readers joined. Their longest worker time fell, but the whole
dispatch slowed. We kept the combined worker. In the second trace the
game thread still read growth and death at the settled tick. Its live
plant pass went from 5.14 to 4.11 ms. That pass overlaps the field
worker, so the two savings cannot be added. These are diagnostic
dispatch timings. Measure visible skips separately with the speed sweep.

After removing the trial switches, a 30-tick `wildfire local-verify`
run completed 18 dispatches with 75,355 checked standing tree readings,
four plant refreshes and 17 reused layouts checked against fresh captures.

The extracted 0.1.0.43 Mac playtest still reached 25 ms on all 172
scheduled frames in the three-speed sweep. Its median scheduled interval
was 33.39 ms against 16.72 ms in the recorder-only control. Five reached
50 ms, including the first at 125.94 ms. The shorter capture in the
diagnostic trace did not fix the visible skip.

The other 116 matched ticks also deserve a separate measurement. Their
median paired difference from the same recorder-only run was +7.87 ms
in 0.1.0.40, +0.02 ms in 0.1.0.41 and +7.20 ms in 0.1.0.43. None of
those intervals contained a recorded collection. These are single runs
and the timing shift appears on ticks without a scheduled fire step.
Repeat the same package before attributing this variation to a change in
the projection reader.

### Where does the extra time fall in the native tick?

Use the same save, package and settings as the three-speed comparison.
Run the two arms close together and reverse their order on a repeat.

```sh
bun scripts/qa/baseline/play.ts control phases
bun scripts/qa/baseline/play.ts wildfire phases
python3 -B scripts/qa/baseline/phases.py CONTROL_TRIAL WILDFIRE_TRIAL
```

These runs add one observer to both arms. It samples the regular singleton
pass, the recorder's late tick and the callback that would schedule parallel
work. It launches no jobs. The next update reads Timberborn's
`Ticker.LengthOfLastTickInSeconds` for the enclosing bucket pass. Each
of the 288 native ticks must fall in a separate update interval with
ordered timestamps. The bucket duration must fit inside that interval
and be long enough to contain all three callbacks.

`phases.paired` reports the median of Wildfire minus control at matching
native ticks, grouped by speed and whether a fire step was due. Compare
`total` (the update interval), `buckets` (native tick processing) and
`regularToScheduling` (the span between observer callbacks). These times
overlap. The observer does not time Wildfire exclusively. Its position
relative to other late singletons can vary with registration order.

For Unity recordings, compare [whole fire periods](frame-windows.md#did-a-skip-move-to-the-next-native-tick)
before crediting a drop in slow scheduled windows. A skip can move into
the intervening native tick.

With 0.1.0.43 on the same Plains opening, all 172 scheduled intervals
reached 25 ms with Wildfire and none did in the recorder-only control.
The table shows median paired differences in milliseconds.

| Speed | Scheduled ticks | Update interval | Native buckets | Regular to scheduling | Regular to scheduling on other ticks |
| --- | ---: | ---: | ---: | ---: | ---: |
| 1× | 57 | +16.92 | +16.00 | +14.28 | +0.23 |
| 2× | 58 | +16.88 | +13.84 | +14.05 | +0.16 |
| 3× | 57 | +16.84 | +12.89 | +13.51 | +0.09 |

The 116 other ticks had a median paired update difference of +0.30 ms.
An earlier pair in reverse order, before adding the native bucket timer,
gave −0.48 ms on those ticks and +8.66 ms on scheduled ticks. In that
pair even the control reached 25 ms on 67 scheduled ticks. The earlier
+7.20 ms between steps did not repeat. The recurring cost inside the
singleton pass on scheduled ticks did. Focus on the work done during
the late tick, including any wait for workers, before attributing the
skips to display pacing.

### Checking retained bodies

In a private 1× Plains trace we alternated the original collection lookups
and direct reads of the same immutable rows in ABBA order. Both paths
checked material support and looked for tree remnants. After the first
eight dispatches, each path had 56 steps with reused projection and
layout, no plant refresh or growth plan and no collection during planning.
Median membership time fell from 0.654 to 0.066 ms. Median dispatch time
fell from 12.47 to 11.81 ms. This measures the two loops together and
does not establish a change in visible skipping.

After removing the trial switch, an independent 30-tick replay checked
18 dispatches including shutdown, 15 reused observations and four patches
against full reads.

### Looking up bodies and inventory declarations

A separate private trace on the same Plains opening compared the 0.1.0.44
collection lookups with direct access to the same immutable arrays. At
3×, 480 native ticks produced 288 fire steps. We alternated paths in
ABBA order, omitted eight startup steps and used the same steady criteria
as above. Times are medians in milliseconds.

| Lookup | Steps | Lifecycle observation | Capture | Dispatch |
| --- | ---: | ---: | ---: | ---: |
| Collections | 119 | 1.232 | 9.127 | 10.952 |
| Arrays | 120 | 0.696 | 8.328 | 10.215 |

The lifecycle observation includes matching the retained bodies to their
inventory declarations and checking who is present. It falls within
capture, which falls within dispatch. These times exclude display pacing.
An independent 30-tick replay of the revised build verified all 18
dispatches against full observations, including four patches.

### Separating worker waits from simulation time

On the fresh Plains Easy Folktails opening without a fire, the recorder
and extracted Mac 0.1.0.46 each recorded 288 native ticks. Of the 172
intervals with a scheduled fire step, 2 reached 25 ms in the control
and all 172 did with Wildfire. The median paired difference on the
116 intervening ticks was +0.25 ms. Each row shows median scheduled
intervals and the paired change between singleton callbacks.

| Speed | Ticks | Recorder (ms) | Wildfire (ms) | Regular to scheduling difference (ms) |
| --- | ---: | ---: | ---: | ---: |
| 1× | 57 | 16.46 | 33.40 | +12.44 |
| 2× | 58 | 16.49 | 33.36 | +11.58 |
| 3× | 57 | 16.50 | 33.35 | +11.38 |

A separate instrumented 1× replay at the same revision timed the game
thread immediately around each final wait in `SettledFieldWorker`.
We summed the five waits per dispatch for water and soil, two plant
ranges, moisture planning and owner validation. Worker execution runs
alongside other checks. Adding the full worker times would double-count
that overlap.

Of 144 dispatches, we excluded eight for startup. The 109 steady steps
used the same criteria as the retained body comparison. Median dispatch
was 12.49 ms, including 8.88 ms in capture. Median summed wait was
0.41 ms. This does not measure CPU contention.

Ten of the other 27 dispatches took at least 25 ms. Seven added one
tree, two added one crop, and one refreshed two plants. None recorded
a collection during planning. Track single additions separately from
steady capture when testing changes. These are dispatch times from a
development trace and cannot be paired to the public build's frames.

For the same 109 steady dispatches we measured the time outside capture
by subtracting each step’s `capture_ms` from its `dispatch_ms` before
taking the median. The remainder was 3.48 ms (90th percentile 5.89 ms).
Only 21 of 109 remainders fit a 3 ms target. Inside capture, the interval
from starting body checks through joining the field reader took 6.85 ms
at the median. The water and soil job took 6.00 ms and the body checks
took 6.77 ms with the plant waits included. These overlap.

Subtracting just that shared interval left a median 5.43 ms of dispatch
work. None of the 109 remainders fit 3 ms. These are timings from the
original run. Moving the reads could change contention and other costs.
A scheduling experiment should measure the rest of the dispatch too,
including the final checks and publication of closures.

### Staging newly arrived plants

In a private 3× Plains comparison, 900 native ticks gave 540 dispatches.
We alternated the 0.1.0.46 path and a prototype in ABBA order on membership
changes. The prototype checked each contributor against a single target
lookup, used bits for common slot IDs and split the staged presence check
with the same worker used for building closures. Each arm observed 11
single plant additions. The original arm included ten trees and one crop,
the other nine trees and two crops. Neither group recorded a collection
in those frames.

| Median (ms) | Original | Prototype |
| --- | ---: | ---: |
| Handoff including index completion | 5.28 | 4.72 |
| Final history and presence checks | 2.45 | 1.39 |
| Planning including both checks | 12.12 | 10.37 |
| Entire dispatch | 30.78 | 30.22 |

Both groups still had eight frames at or above 50 ms. The timings cover
different additions and say little about regular skipping on steady ticks.
After removing the trial switch and moving the slot checks into the owner
table, a separate 165-tick audit checked 100 dispatches including shutdown.
It covered four tree additions, 96 reused layouts and 15 patches.

Repeating the three-speed comparison with the extracted 0.1.0.47
package and the same recorder control still gave 172 of 172 scheduled
intervals at or above 25 ms. The median paired difference was +16.93 ms
on scheduled ticks and +0.24 ms between steps. Six scheduled intervals
reached 50 ms. Faster rebuild checks alone did not resolve the recurring
skip before the first fire.

### Padded water rows

On the same Plains opening at 3×, a private 360-tick build alternated
the 0.1.0.48 reader and the padded row reader in ABBA order. Of 216
dispatches, exclude the first eight, collections, growth, plant refreshes
and intervals without one step reusing projection and layout. This left
89 original and 83 revised samples, including 69 complete adjacent pairs.

The field worker went from 5.97 to 2.99 ms at the median and was faster
in 68 pairs. Most of that work overlapped body checks. Median capture
went from 8.53 to 8.26 ms and frame time from 33.45 to 33.40 ms.
A separate BAAB trial with the revised reader found no case for caching
plant classifications. Body checks were faster in 32 of 71 pairs and
the median paired difference was +0.06 ms. We dropped that prototype.

With the switches removed, a 165-tick audit including shutdown checked
all 100 dispatches against independent reads. All reused water and soil
geometry. Four rebuilt membership and 96 compared reused projections.

### Testing the terrain comparison on Plains

On Experimental 1.1.2.9, two private runs on the same fresh Easy Folktails
opening at 3× each recorded 216 dispatches in 360 ticks. We used the same
steady criteria as for padded water rows.

In the first run we alternated two and four plant workers. The slower
worker finished 1.31 ms earlier at the median across 72 adjacent pairs.
The game thread took about 4.7 ms to check the live plants either way.
Median time until both sides finished changed by just −0.02 ms. We kept
two workers.

The second run rotated three terrain comparisons in ABC then CBA order.
The two timing windows cover environment capture outside body checks
and the final terrain check. We added those durations within each step.
All samples below reused both the surface indices and the voxel image.

| Comparator | Steady steps | Median combined time | Frames ≥25 ms |
| --- | ---: | ---: | ---: |
| Original byte comparison | 55 | 1.15 ms | 55 |
| Four 64-bit words at a time | 66 | 0.34 ms | 61 |
| Unity MemCmp | 56 | 0.14 ms | 52 |

In all 41 complete triplets the managed word comparison beat the original
in those two windows. Median paired saving was 0.82 ms. The extra saving
from pinning buffers for Unity did not produce a clear frame advantage.
The mod uses managed reads and checks every trailing byte. Most scheduled
frames still missed a refresh.

In a separate 30-tick verification build we flipped one bit in the
last byte of each cached copy, leaving the live game untouched. The
column count change forced a surface rebuild at step 2. The column and
voxel changes forced both fallbacks at step 5. Each check returned to
reuse on the next step. Independent reads passed for all 18 dispatches,
including shutdown. The fault injection and timing switches were removed.

### December 18 · Checking the skip before the first fire

We loaded the same paused Plains Easy Folktails opening twice on
Experimental 1.1.2.9 at 1920×1080 with VSync. The first run used only
Frame Recorder. The second used the same recorder with the extracted
0.1.0.59 Mac package. Each speed covered 96 game ticks. Neither colony
had a fire. The table counts update intervals lasting at least 25 ms
on ticks when a fire step was due. In the control these are the same
tick numbers. The last column gives the median paired change between
the regular and scheduling callbacks.

| Speed | Scheduled ticks | Recorder | Wildfire | Added time (ms) |
| --- | ---: | ---: | ---: | ---: |
| 1× | 57 | 12 | 56 | 12.43 |
| 2× | 58 | 17 | 55 | 11.86 |
| 3× | 57 | 18 | 57 | 11.70 |

Across all updates, 83 of 6,218 intervals reached 25 ms with the recorder
alone and 174 of 6,110 did with Wildfire. The median at each speed was
about 16.7 ms in both runs. On scheduled ticks the median with Wildfire
was about 33.4 ms at every speed. Six intervals reached 50 ms with
Wildfire and one did in the control. Neither recorder saw a collection
during the sample. This establishes a recurring cost on this opening,
even with no incident or detailed dispatch tracing.

A separate private 3× trial alternated the current path with a compact
table of live tree bindings and three plant workers in place of two.
We kept the Unity liveness and block checks on the game thread. Across
72 adjacent steady pairs, the median reduction was 1.21 ms for the
slowest worker, 0.54 ms through the join and 0.28 ms for the complete
dispatch. After eight startup steps all 104 scheduled intervals in each
arm still reached 25 ms. We dropped the extra table and worker.

### Moving tree observations off the game thread

Two private 360-tick trials used the same pre-fire Plains opening at 3×
with step timing enabled. For the first two thirds of the native order,
the game thread copied growth and death for eligible standing trees into
a reusable array. A worker checked fuel height and prepared the lifecycle
observations while the game thread handled the last third. Unity checks
and clock reads stayed on the game thread. A separate 30-tick audit
matched all 18 projections against fresh reads, nine on each path.

We alternated the player path and this prototype, including the compact
table and third plant worker above. Across 73 adjacent steady pairs the
median savings were 0.67 ms until all plant checks finished and 0.36 ms
for the whole dispatch. After the first eight steps, 103 of 104 scheduled
intervals reached 25 ms on each path. One reached 50 ms on the player
path and four on the prototype. Even subtracting the entire plant check
interval left a median 6.18 ms of other dispatch work on the steady
player path. This subtraction measures time outside that interval.
A field worker also runs during the interval, so removing plant checks
would leave some of that work to finish.

In the second trial both paths used the compact table and three plant
workers. Only the transfer of tree observations varied. Across 73 steady
pairs this saved a median 0.31 ms in the live pass and 0.28 ms in the
whole dispatch. Of 104 scheduled intervals per path after startup,
103 reached 25 ms with inline observations and 104 with the transfer.
Neither trial showed smoother frame delivery. We removed the prototype.

### Overlapping water commands with body checks

On the same pre-fire Plains opening at 3× we compared planning after
capture with planning directly on the field worker. Each 360-tick trial
alternated in groups of four. The prototype tried early planning on every
eligible read. In the second trial we reversed the order and used the
release rule, which waits one step after a material handoff. The field
worker now includes the cost of preparing the commands. Do not add
its time to the capture that already includes it.

| Order (A is later planning) | Adjacent steady pairs | Median final validation saving (ms) | Median dispatch saving (ms) | Dispatch faster in (pairs) |
| --- | ---: | ---: | ---: | ---: |
| ABBA | 74 | 0.93 | 0.84 | 52 |
| BAAB | 71 | 0.91 | 0.64 | 49 |

Final validation includes any moisture planning still outstanding
(`reread_ms`). Moving that work earlier can
increase capture time. The dispatch column includes both costs.

In the second run the game used early commands in 73 of 108 assigned
steps. Its median steady dispatch was 10.49 ms against 11.17 ms.
Frame delivery remained the issue. After the first eight steps in that
run, 104 of 104 scheduled intervals with earlier planning reached 25 ms
against 103 of 104 with later planning. Four and three respectively
reached 50 ms. This measures a saving inside dispatch on this map.
It does not demonstrate smoother motion.

A separate projection audit finished 62 native ticks and checked 39
dispatches including shutdown. All 39 matched fresh native reads. The
worker supplied early commands on 25 steps. Seven steps refreshed a
plant. The audit compared the ordered water commands against a serial
calculation before allowing the game to apply them.

### When a single plant joins the settlement

Three separate 3× replays began from the same pre-fire Plains opening.
Each comparison alternated one change in groups of four as new plants
appeared. The game grew different trees and crops at different times.
Each row reports medians in milliseconds within one run, including the
first occurrence of each path. No collection was recorded in these
samples. A is the earlier code for that row and B includes the change.

| Change | Order | Plants A / B | Stage A → B | Whole dispatch A → B | Frame A → B |
| --- | --- | ---: | ---: | ---: | ---: |
| Insert the new owner into validated history | ABBA | 11 / 10 | 1.54 → 0.09 | 31.31 → 29.32 | 55.99 → 50.09 |
| Use the live registry's proof of no harvested slots | BAAB | 10 / 9 | 1.94 → 0.68 | 29.17 → 28.70 | 49.98 → 50.20 |
| Check fuel ownership alongside field comparison | ABBA | 9 / 9 | 2.68 → 1.44 | 28.31 → 27.01 | 50.05 → 49.97 |

The first run covered 940 native ticks. The timed history work includes
accounting profiles and definition witnesses. The whole membership
check fell from 4.58 to 3.11 ms. The second run covered 850 ticks. Its
stage includes remnant checks and projection. All those registries were
version 1. In the second comparison all three crops landed in B.

The third run covered 940 ticks. The stage includes checking owner
permissions and finding changed cells. Other work overlaps this stage.
The larger handoff interval, including the owner index, went from 4.61
to 4.47 ms. All three crops landed in A. After the last addition a
317 ms interval with a collection contained no native tick. The next
interval contained two steps. Neither interval entered the table.

The comparisons support shorter internal work. They cannot establish
a combined saving by adding the columns, and the median frame on a
plant addition was still about 50 ms. These changes do not resolve
the more frequent skips between additions.

A separate verification build covered 202 native ticks and 121 fire
steps. The five single arrivals matched the full accounting rebuild
on every owner, definition, natural progress row and credit. The audit
checked the other 116 observations against independent native captures.
It also repeated the version check with a full slot scan 122 times and
compared worker results against serial checks 237 times, including the
reference plans. Those counts include multiple checks of the same
world. Keep this run out of performance comparisons.

### Temporary storage for water and soil

On a fresh pre-fire Plains Easy Folktails start at 3×, a 95-tick probe
found thousands of changed readings on both fields. Reusing the preceding step’s
water or soil would miss changes even when the sites stay the same.

Two private 360-tick replays each alternated the combined layout and
a candidate in ABBA order. Each arm kept its own sizing history. Each
run had 216 dispatches. Exclude the first eight, intervals without a
single step, changed projections or layouts, plant refreshes and growth
handoffs. No collections were recorded. Values below are medians.

| Candidate | Combined / candidate steps | New array payload (bytes) | Net capture heap (bytes) | Dispatch (ms) | Frame (ms) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Separate contamination and overflow from levels | 87 / 89 | 411,496 → 338,032 | 536,576 → 475,136 | 10.10 → 9.99 | 33.38 → 33.35 |
| Also reuse occupied block offsets | 87 / 88 | 411,496 → 207,072 | 487,424 → 286,720 | 10.73 → 10.61 | 33.42 → 33.40 |

Payload counts the elements of newly allocated reading and offset arrays
at their storage widths. It excludes headers, previously shared arrays
and other game data. Net heap change spans all threads. In the second
run both measures fell in all 73 complete adjacent pairs. Even then, 85
of 88 candidate intervals reached 25 ms. These results establish lower
temporary storage on this opening. They cannot establish fewer collections
or smoother motion. New floods, widespread badwater and dense fields can
change how much storage either layout needs.

A verification build without the comparison switch ran for 103 native
ticks. All 63 dispatches including shutdown reused soil and water sites.
The independent reader checked the ordered soil and water samples and
terrain voxels on every refresh. The run included a membership change
but no transition between wet and dry cells. Tests cover draining,
flooding, signed zeros and independent expansion of shared layouts.
