# A firebreak in a pine grove

[Interactive replay](https://ustice.github.io/Timberborn-Wildfire/) · [Native trial](../../../scripts/qa/field/README.md) · [Earlier model](https://ustice.github.io/Timberborn-Wildfire/initial/index.html#timing)

The display can change quality without changing which trees burn. The physical model remains sensitive to resolution near ignition. Keep the gameplay grid fixed while evaluating interventions.

## The experiment

Two 14 × 6 patches from a copied save use uniform fuel and a single spark at one second. The patchy stand has 28 trees before the strip, five in it and 26 beyond. The continuous row has 16, four and 27. The [48 trials](results.csv) cross two layouts, eight interventions and three physics resolutions. Water depth stays fixed after application. Clearing removes trees without debris. These trials omit embers, terrain, growth, hauling and water costs.

- In both layouts, a gap or full immersion held. Dry fire spread through all trees even in still air.
- In the continuous row, all three grids protected the 27 downwind pines with shallow water starting at four seconds. All lost those trees with an eight-second start.
- In the patchy stand, the same four-second start cost 14, 0.0202 and zero fuel units beyond the strip at two, three and four cells per tile. A pine holds 14 units.
- The [27 timing runs](sensitivity.csv) include a five-second start where both coarser grids lost the whole continuous row beyond the strip and the finest grid lost none. This rules out claiming a universal safe response time.

## Consistency

Trees take heat from the mean air temperature in their crowns. The shader removes the absorbed heat and the next exchange period delivers that dose. The last dose can remain in transit. Canopy radiation is empirical. These checks do not establish global energy conservation.

The probe uses four cells per tile, 24 pressure iterations and four 25 ms steps per exchange. The renderer resamples the result by volume overlap. On Metal, all 2,400 steps in the five-second case matched the no-display tree state and incoming dose with two, three and four display cells per tile. The [120 sampled totals](display.csv) had absolute smoke and heat errors below 0.0000003. Other devices remain untested.

## Reproduction

Follow the [air study setup](../air/README.md) with separate AIR_OUTPUT directories for Wildfire.Playground.GroveStudy.Run, Wildfire.Playground.GroveStudy.Sensitivity and Wildfire.Playground.GroveChecks.Run. From this directory run python3 replay.py with the first directory and python3 sensitivity.py with the second. Copy display.csv from the third. Replay samples every half second and can miss brief peaks.

## Drainage and cooling

[32 fixed-grid pulses](pulse.csv) isolate water residence time. Run Wildfire.Playground.GrovePulse.Run and pass its pulse.csv to python3 pulse.py. Zero-duration controls must spend all 378 units beyond the strip. Each other run starts water at four or eight seconds, holds it at a quarter tile or a full tile, then drains it instantly. All runs end at 60 seconds. The reported first return is the absolute time of the first positive strip burn rate after a quiet step at or after drainage. This may be the first ignition of a previously protected tree.

At four seconds, a full tile held for eight seconds left the whole strip quiet at drainage. The first flame appeared at 12.275 seconds and all 378 units beyond the strip burned. Holding for 16 seconds still allowed a brief ignition at 20.25 seconds but cost only 1.8417 units within the strip and none beyond it. Local flame status alone cannot establish containment. Core tests isolate the effect of neighboring radiation with two burning trees and no gas input.

These are controlled trials with abrupt drainage. The in-game pulse remained enclosed and did not drain during the comparison. Do not translate these times into sluice settings without a native test.

## Pine maturity and mortality

[Local inputs](pines.csv) · [60 seconds](growth.csv) · [120 seconds](growth120.csv)

Run python3 pine_inputs.py on the disposable fixture archive. It extracts local positions, growth and death flags only. A missing Growable entry is treated as mature and a missing death flag as living. These assumptions about omitted save fields need comparison against live objects. Copy pines.csv to AIR_OUTPUT and run Wildfire.Playground.GrovePineStudy.Run in Unity. Each stand receives the same wind and one ignition with no water. The fixed-grid study crosses uniform versus growth-scaled initial fuel with dry versus living-tree moisture.

Linear fuel scaling and 0.4 initial moisture for living pines are experimental choices. Neither modifies Timberborn growth. In the patchy stand, all 59 pines are classified as living, including 25 immature trees. Size alone and moisture alone each delayed spread. Together they left 11 untouched through 120 solver seconds. In the connected stand, 46 of 47 pines were classified as dead. The smaller initial fuel supply fell from 658 to 467.00384 units. All 47 ignited in every run. Two stands cannot establish general protection or balance.

## Timing and surviving fuel

[Try seven schedules](https://ustice.github.io/Timberborn-Wildfire/forest.html). Put pines.csv in AIR_OUTPUT and run Wildfire.Playground.GroveOutcomeStudy.Run. Pass the resulting outcomes.csv to python3 outcomes.py here. The script checks all 49,973 samples for completeness and fuel bounds and compares the dry endpoint to the previous study. Two runs on the same Mac produced byte-identical CSVs.

Every second, status is classified from burn rate and remaining fuel. A spent pine is a fuel outcome only. The model does not yet assign native death or harvest yields. In the patchy stand a full column flooded from seconds 8 to 20 delayed the first sampled flame in column eight from 27 to 33 seconds, but 58 pines exhausted their fuel instead of 47. A flood from 24 to 36 seconds prevented a crossing. Thirty pines exhausted their fuel. Report these as examples of a balance risk. None of them establishes a general intervention policy.

### What explains the extra spread?

Column 11 contains two small pines at rows two and three with 1.970 and 5.034 initial units (rounded). In the dry control the first sampled burns occur at 36 and 37 seconds. With water from seconds 8 to 20 both first appear burning at 45 seconds. The mature trees just east first burn at 47 seconds in the flooded trial and remain intact in the control. Synchronization is a hypothesis, not a causal result.

We tested the simpler explanation of lower starting moisture by preconditioning every pine or just the pines beyond the strip. For each case, zero to 12 seconds of no-contact, no-heat fuel updates precede the same dry ignition. Air and wind start unchanged. None of the twelve trials reproduced the increased loss. Each ended with 47 spent trees. This does not exclude heat-driven drying during spread.

Run Wildfire.Playground.GroveOutcomeStudy.Drying and Wildfire.Playground.GroveOutcomeStudy.DownwindDrying using pines.csv in AIR_OUTPUT. Pass each raw CSV to python3 drying.py to regenerate [whole stand](drying.csv) and [downwind](downwind.csv) summaries. Moisture refers to the preconditioned trees.

## Release timing and drainage

Run Wildfire.Playground.GroveResponseStudy.Run with pines.csv and living.csv copied to AIR_OUTPUT. Run python3 response.py with the resulting raw response.csv path to regenerate the compact table in this directory. Keep the raw output outside the source directory. It contains 200 samples of each of the 59 trees for each of 16 Unity runs.

The mean treatment repeats the five-trunk average measured during the native 24-second channel test. Depth starts after the selected step and is held for each 24-step interval. The outlet opens after 12 seconds. The instant treatment discards water immediately at that point. The hold treatment maintains the last pre-opening depth. Only the strip receives water. All runs use the same air and ignition. Blank first crossing times mean no fuel was spent beyond the strip by 120 seconds.

The mean treatment puts the 15-second crossing at 40.8 seconds, one game tick later than the manual test in Timberborn. Both lose 50 trees. The passive trigger at 20.4 seconds and the timed release at 24 seconds lose 28 and 30 trees respectively in both environments. These comparisons do not establish that time-averaging, another grove, or another wind would give equivalent results.

## Open grove performance

Run Wildfire.Playground.GroveCost.Run with pines.csv and living.csv in AIR_OUTPUT. The reference uses the original still scene with diagnostics and no interior walls. The open variant omits both the wall map and the per-cell conservation ledger. Boundary conditions, pressure iterations, solver resolution and exchange timing are unchanged. Use the full scene kernels when there are interior solids or a mass-balance test needs the ledger. Rebuild the field bundle before loading the optimized probe.

Each 24-step burst includes six blocking heat exchanges. Burst order alternates. The stopwatch excludes checkpoint downloads and comparison. The 15-second pulse uses the mean channel depth and crosses the watered strip. The check compares the entire serialized simulation state every burst, including velocity, pressure, gas, tree state and incoming heat. On the development Mac all 200 matched. Air buffers alone fell from 7,077,888 to 5,111,808 bytes. This excludes rendering, the tree exchange, CPU memory and graphics driver overhead.

Run python3 scripts/qa/field/check_cost.py with the generated perf.csv. After the first ten pairs, median reference time was 11.332 ms and open time was 7.588 ms on Metal. The 95th percentiles were 17.495 and 11.835 ms. These editor timings do not predict frame rate.

For native validation append the original save path and the reference and optimized hold directories to the same command. Each held the water from 15 seconds through the end. The two game processes matched all 200 aggregate samples and all 28 original death events, including timing and tile. Only the reference game grew an extra pine. The probe models the original roster, so these are not identical game worlds. The native simulation stopwatch measured 22.477 ms and 18.145 ms medians after ten warmup ticks, with 95th percentiles of 31.327 ms and 22.110 ms. These are two separate launches on one Mac, excluding rendering and native entity work.

## Multiple independent groves

The GroveVolume.Batch experiment gives each patch its own gas and fuel, with one buffer for the heat transferred back to the CPU. No heat, smoke or wind crosses patch edges. This only models separate sites. A contiguous forest still needs boundary exchange or a larger volume. A single patch should keep its dedicated path.

Run Wildfire.Playground.GroveBatchStudy.Run with pines.csv in AIR_OUTPUT. It varies wind and ignition times, then waters alternating patches at 15 seconds. It also checks that bad input for the last patch fails before advancing any patch. Each trial advances 1,200 steps. All 150 full snapshots matched the separate baseline at intervals of 120 steps. The patch count includes only active volumes, with 4.875 MiB of air buffers per patch. Eight simultaneous patches use 39 MiB before tree exchange and rendering.

The checked-in batch.csv holds 300 four-step pairs per count on Metal. Run python3 batch.py to summarize after excluding the first 20 pairs. Independent and shared readbacks alternate order. At one patch the medians were 1.679 and 1.834 ms. Two patches took 2.434 and 2.230 ms, four took 5.257 and 4.581 ms, and eight took 11.724 and 9.539 ms. At eight, p95 was 16.293 and 16.466 ms. These editor timings include CPU stepping and synchronous GPU exchange. They exclude the world, rendering and snapshot downloads. Each timed burst is one paced tick or one sixth of an accelerated tick.

## Signed wind

The optional WIND_GROVE variant prescribes equal horizontal face velocity at opposite edges, with an open roof. The older fixed-wind solver keeps its own boundary conditions. A field with a signed vector cannot use the dry checkpoint format, which has no wind-mode tag. Rebuild the field bundle when changing compute variants. GroveWindStudy.Run starts one pine, compares smoke center of mass to still air after four solver seconds and checks both axes and two diagonals. At 0.85 input, downwind displacement ranged from 1.267 to 1.333 tiles. Maximum lateral error was 0.0241 tile on Metal. These are short tests of transport, not wind calibration.

GroveWindFilm.Run renders 880 solver steps in one volume. Run sh docs/research/grove/encode-wind.sh by absolute script path from the AIR_OUTPUT directory containing gusts.rgba. The video runs at 20 frames per second with two solver steps per frame. The trial starts still, then applies vectors (1.15,0), (-1.15,0.32), (0.15,-0.95), and finally (0,0) at 2.5, 7.5, 12.5 and 16 seconds. The plume uses the simulated density and temperature. The flame is illustrative and driven by burn rate. The box ends at 12 tiles of height.

## Native wind baseline

The first directional run occupied 720 game seconds in a disposable settlement. The five wind samples changed at 0, 123, 301.2, 460.2 and 666 seconds. The spark began at six seconds. Only tile 67 burned and exhausted its fuel at 103.2 seconds. We verified that death in the save. The Unity replay matched all 1,200 reported ticks, including burning counts, both fuel totals to six decimals and death events. Native timing here is not a performance benchmark. A separate editor render ran during part of the capture.

For the original directional solver run GroveWindWindows.Run, then use python3 windows.py with its raw windows.csv. The committed summary covers fixed 300-second windows. The fifteen native windows change only the recorded weather, starting 30 seconds apart. The initial fuel and air are identical. Five windows starting at 240–360 seconds reached 44–46 pines. Seven to nine were still burning when the measurement ended. The others ignited only the first pine. The fixed positive wind at 0.85 reached 19 pines under directional boundaries and 48 with the earlier model. Both the horizontal boundary flux and the lateral drag changed. The measured native timing therefore cannot be compared directly to earlier fixed-wind outcomes.

## Directional solver controls

GroveWindFactors.Run varies the incoming boundary velocity, outgoing velocity plus pressure boundary, and damping of the Z velocity independently for a fixed positive X wind of 0.85. It imports disposable copies of Atmosphere.compute under unique asset paths and removes each after use. All eight combinations use identical initial pines, weather, and pressure iterations. The 400 one-second samples in factors.csv came from two byte-identical runs. With lateral drag set to 1.5, all four combinations reached 19 pines. With the earlier 0.22 coefficient they reached 48, 47, 59 and 59. These are counts at 50 solver seconds. The old settings still had active fires then. This identifies solver sensitivity without establishing which model is best for gameplay.

The windows.py script also builds weather-data.js for the mobile viewer. It uses the input vector changes from wind.csv and the number of burning trees at every sample in the raw weather windows.

## Ignition site sweep

Run GroveSweep.Run in a fresh AIR_OUTPUT with pines.csv, wind.csv, windows.csv and water-curve.csv. The runner requires a new output file. It tries all 59 locations against 15 weather windows, resetting fuel and air for every case. The dry runs for tile 67 must match windows.csv. Where a pine in the strip burns at a tick boundary the runner repeats that case with two opening schedules and verifies the trigger time before writing the group. Without a trigger the two policies would do nothing, so the control is reused. All samples end at 300 game seconds, including fires still active.

The water curve uses mean trunk depths. Run scripts/qa/field/water_curve.py with the 15-second hold game.log to rebuild it. The 12-second schedule uses native readings from living.csv. The 72-second case uses native retention for 120 game ticks and then reuses the observed fractional drainage. The later outlet is an approximation. In these editor tests the first release draws one six-tile pulse, with no inventory check or delivery delay. Timberborn takes over those responsibilities only in the separate tank trials.

Run python3 sweep.py with a path to the resulting sweep.csv. Add --partial to check a flushed snapshot while the run is active. The viewer data can only be written after all cases pass. Trigger tick is the one-based game tick after which water is supplied. Ignitions count any fuel loss and the dead tiles are simulated exhaustion. A recorded benefit at the cutoff can still be a delay. Distinguish outcomes where both fires have ended from those still burning.

[Explore the 885 cases](https://ustice.github.io/Timberborn-Wildfire/trials.html). The full matrix contains 1,157 solver runs. Of 136 triggers, 75 came from starting on one of the five strip pines. Of 810 outside starts, 130 spread beyond the first tree by five minutes in the dry run. Of those, only 61 reached the sensor. Both outlet settings reduced deaths at five minutes for 57 of those 61 and tied the remaining four. All 57 of the improvements still had at least one active fire in the comparison. The longer hold beat the shorter one on 26 outside starts at the cutoff.

The first sweep used 97c331e7 combustion. The viewer reuses the dry outcome when the sensor never fired. Clicks select precomputed rows, and each query string encodes the pine, wind offset in seconds and outlet plan. The timing chart compares dry losses with the selected wet plan, defaulting to 72 seconds for the dry selection.

### Following fires past the cutoff

Run GroveFollowup.Run with the original sweep.csv, pines.csv, wind.csv and water-curve.csv in a new AIR_OUTPUT. Then run python3 -B docs/research/grove/follow.py with the raw follow.csv. Every five-minute record must match the original trigger, count, six-place fuel total and lost tile set. The script requires all 61 outside starts where the strip caught and three treatments each. The next observation is the end of the uninterrupted weather trace. The last observation is 720 seconds into each replay, cycling the input to the beginning. Across 183 runs, 37 had additional losses after the wrap. These overlapping trials are a sensitivity test on one grove and one record.

At the end of uninterrupted wind, the 12-second hold reduced losses in 51 cases, tied nine and increased losses once. At least one fire was still burning in 29 comparisons. The 72-second hold improved 57, tied four and had 22 active comparisons. At 12 minutes all were out. The short hold improved 43, tied 17 and increased losses once. The longer hold improved 57 and tied four. At tile 101 with offset 240 the short hold reduced lost pines from 26 to 23 at five minutes. At eight minutes it increased losses from 34 to 36. Both additional losses occurred before the wind repeated.

GroveCooling tracks an upper estimate of emitted heat still airborne, with no credit for escape or absorption. It adds the largest remaining tree heat and undelivered dose, and requires no flames and a margin below ignition. The estimator applies only to a newly initialized isolated volume after its one and only spark. A new ignition, incoming heat, a loaded volume or smoke consequences require different handling. The audit downloaded the full field once at the proposed stop and continued all 183 fires through 12 minutes. No measured air heat exceeded the estimate. No fuel was spent after the proposed stop, which would have skipped 96,110 of 219,600 exchanges in that workload. The test does not establish frame-rate gains.

### Skipping cold exchanges in an isolated replay

GroveSweep.Trimmed uses the same inputs as GroveSweep.Run. It checks GroveCooling at every exchange and only stops after the spark. The 885 starts and 272 paid variants produced a sweep.csv identical byte for byte to the full five-minute run, including all 1,157 lost tree lists and six-place fuel totals. The trimmed run skipped 250,711 of 578,500 exchanges (43.3%). The estimate applies to the isolated replay only. A live settlement can receive more heat or still have visible smoke.

### Matching native water at each tree

Run GroveTraceReplay.Run with a fresh AIR_OUTPUT containing pines.csv, water-curve.csv, wind.csv, weather-start, spark-tile and trees.csv from a complete trace-pines run. It uses the recorded depth at each trunk. The mean water curve is required by the shared reader but never applied. Every four solver steps, the verifier checks every serialized tree field, including the heat packet for the next exchange.

With starting tile 101 and weather offset 240, all 47,200 readings per run matched in the blocked, 12-second and 72-second cases. Using the actual water depths resolves the endpoint fuel discrepancy in this comparison. This does not establish cross-platform determinism or resolve the separate depth differences on a native wet reload. To generate the viewer’s flame intervals, run scripts/qa/field/trace_map.py with the three native trace folders in that order.

### Timing of the wind transition

GroveShift.Run uses the standard recorded wind inputs plus trunks.csv. Regenerate trunk depths with scripts/qa/field/trunks.py and the blocked, short and long field trace directories. Each depth is sampled under an original pine. Move only the transition at 220.2 seconds, preserving the later change at 426 seconds. No new weather samples are synthesized. The earliest shift is after the trigger. The fixed water traces isolate the effect of weather on the fire model.

Run python3 -B docs/research/grove/shift.py with the raw shift.csv to verify the baseline against the live data and write viewer inputs. The second study repeated all 45 initial cases exactly and included every tick across the interval from 190.2 to 205.2 seconds. All 39 long holds lost 28 pines by eight minutes. At 203.4 and 204 seconds the dry run lost 34 both times, while the short hold lost 31 and 36. With no intervening switch until 426 seconds the short hold still had three burning at the endpoint. These 117 runs test timing in a single grove, not a distribution of likely outcomes.

## Pressure cost in a directional grove

GrovePressure.Run takes pines.csv and wind.csv in AIR_OUTPUT. It compares the six general boundary checks to direct neighbor lookups in the directional, obstacle-free variant. Both solve the same 24 pressure iterations per step. The independent positive-X and solid-wall scenes keep their general pressure boundaries. A temporary shader selects the general stencil for comparison and is removed after the test.

Each timed block advances 16 steps, or four game ticks in the paced trial. Order alternates. Readback of the usual four heat transfers is included. Full checkpoints are compared outside the timer. Both 200-block runs matched at every checkpoint. Skip the first ten pairs in each CSV. The two medians went from 6.16 to 5.32 ms and 6.37 to 5.55 ms on Metal. The specialized shader won 188 of 190 pairs each time. All 400 measurements in the separate wind factor study reproduced exactly. These timings do not include rendering, game logic or the cost of running many groves. A branchless prototype changed pressure values within 16 steps and was discarded.

## Runners and relays

The route diagram in buckets.html shows six deliveries from a single tap. The sliders change an analytical model. We compared every arrival with the C# schedule in BucketRoute.cs at all 1,674 combinations of path length (6–36), staff (1–6) and handoff time (0–2 in quarter ticks). All whole-tick arrival times agreed. Runners completed the last pour earlier in 1,206 settings, relays in 150, with 318 ties. These are counts over the controls, not probabilities. Five workers benefit from a quick relay when only the sixth bucket would need a second trip.

The game tests use just the default three workers, 23 tiles and one-tick passes. See [bucket arrivals](../../../scripts/qa/field/README.md#compare-bucket-arrivals) for the disposable setup. Run GroveTraceReplay.Spill with the same input files as GroveTraceReplay.Run. The first replay must match every game observation. Then repeat using only channel depths, only depths at pines beyond the walls and neither. The masks change the cooling inputs without redistributing water. To rebuild bucket-data.js pass the initial save and four directories to scripts/qa/field/bucket_replay.py in order of runners game, runners replay, relay game, relay replay.

In the 23-tile comparison both schedules triggered at 108.6 seconds. The relay got there at 126.0 seconds, the runners at 126.6. Spilling outside the walls wet four original pines for the relay and ten for the runners. Both runs had 18 dead and three burning at five minutes. At eight minutes the runners lost 21, the relay 28. The replays reproduced all 94,400 observations. Turning off only the cooling beyond the channel raised the runner losses to 28. Relay losses stayed at 28. With no water the identical wind and spark cost 34. All of this is one incident in a disposable settlement.

## Where does the smoke land?

Use the tile 101, weather-start 240 tree traces for low and high wall runner deliveries and a no-release control. For each, stage trees.csv, spark-tile, wind.csv, weather-start, pines.csv and water-curve.csv as for GroveTraceReplay.Run. Run Wildfire.Playground.GroveAshStudy.Run in Unity with AIR_OUTPUT pointing at that directory and -logFile set to run.log there. Keep the three outputs separate. Run `python3 docs/research/grove/ash.py low high dry` with those paths to regenerate [the map](https://ustice.github.io/Timberborn-Wildfire/ash.html).

One smoke unit per fuel unit. Each substep transfers a fraction of smoke to the flat ground under it. That fraction is 0.24 times the solver time step (0.025 s), divided by one plus cell height in tiles. This is a prototype coefficient. Wind, heat and water still follow the original solver. A passive tag rides the same upwind flux, so smoke with different origins can mix. Both tracers account for material leaving the box through the sides and top. The study keeps the remaining smoke airborne at the end of the recording. It cannot use the thermal early exit. No soil or water contamination is changed.

On Metal all four tag partitions (first pine, remaining pines, all, none) reproduced all 47,200 native tree observations per plan. Across three plans the worst mass discrepancy was below 0.0001 units sampled every ten ticks. At all 16 map times over 128 tiles the complementary tags summed to the total within 0.000005 per tile. These are repeat observations of three fires. The tag is artificial. This does not establish a toxicity threshold.

| At 480 game seconds | Emitted | In air | Settled | Escaped | Settled from pine 101 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Low walls | 204.40 | 4.77 | 64.77 | 134.85 | 4.585 |
| High walls | 257.32 | 5.29 | 78.22 | 173.80 | 4.588 |
| No release | 296.91 | 6.16 | 91.93 | 198.82 | 4.596 |

The low-wall release reduced total deposition by about 30% compared with no release. The first pine had already emitted most of its smoke before water arrived. Its contribution to deposits changed by less than 0.3%. About 73% of that deposited tag fell outside the first pine's tile in each case. We need larger or connected regions to judge the fate of the escaped smoke.

### Save an active plume

GroveResumeChecks.Run in the Unity editor tests an optional fourth local checkpoint format. It stores one source fraction per tile, the active airborne tag field, and the four cumulative column totals. The old gas field and inactive tag buffer are overwritten before use. Existing untagged snapshots keep their original encoding. Loading a tagged checkpoint requires the settling shader.

A mixed-source fire saved at step 312 matched an uninterrupted run byte for byte at 88 points through step 2400, including a change of wind and a flood. The tagged payload grew from 2,361,824 to 2,788,320 bytes. The two original wind modes also matched at all 88 points. The test rejects missing shaders, impossible fractions, invalid tree presence and tags larger than their carriers. This is a solver round trip, separate from saving a Timberborn settlement.

### Measure the cost of settling

Stage pines.csv, water-curve.csv and wind.csv in AIR_OUTPUT and run Wildfire.Playground.GroveAshCost.Run. The benchmark rotates dispatch order between an unmodified fire, settling with clean smoke, and settling with one tagged source. It excludes reading the map or rendering. A block contains 16 solver substeps and four synchronous heat readbacks. Each of 200 blocks must match the control exactly on all 59 trees' fuel, heat, moisture, rate and next dose.

[Initial Metal measurements](ash-cost.csv) used the same tag transport code in both settling cases. Discarding the first eight blocks and pairing each with its own control gave a median overhead of 12.3% with clean sources and 11.3% with a tagged pine. The unmodified median was 14.9 ms per block in this run. Machine load varies across sessions, so compare within a run.

## The limits of the flat patch

Run `python3 docs/research/grove/relief.py original.timber low high pool` with the disposable starting archive and directories containing the final native deposits.csv. The [local terrain sample](relief.csv) compares topmost solid voxels with all 677 cuttable objects in the source map before extracting only local tile positions. All agreed. The selected patch holds 90 pines. The flat experiment tracks 59 interior pines rooted at elevation three. The other 31 stand on the outer ring or at another height.

Of 128 columns, 95 have a top surface at three, 17 at four, nine at two and seven have no solid ground. The 33 off-plane columns receive 8.55% of the low-wall ash projection, 7.06% with high walls and 6.21% in the clean pool. The stored amounts are a planar study, unsuitable for directly mutating native terrain. Both omitted fuel and the missing vertical geometry can also change outcomes.

## One pool, two water qualities

[Replay the root observations](https://ustice.github.io/Timberborn-Wildfire/soil.html). Both native trials used the same disposable starting archive. A 0.8 tile pulse went into one enclosed tile at the beginning. The 47,200 tree rows matched exactly. The thermal model uses contact depth and only samples living status for initialization. Natural death during the fire does not erase the standing wood or change the solver’s moisture mid-fire.

The clean trial lost 29 trees, all from fire. With badwater, Timberborn flagged 55 root sites and 54 original pines were already dead when observed before a fire update. The mod killed one additional pine. The identities and 55 deaths were checked against the exported native save. Of 29 exhausted pines, 28 were already dead. A cause cannot be assigned just by looking at the final fuel level.

Both native deposit maps matched all 2,048 pairs from the separate replays. The whole sampled plume in the badwater case carried a tag because the soil flags reached every emitting tree in time. The tag is a model assumption, with no native toxicity change from the smoke. To export the viewer, run scripts/qa/field/soil_maps.py with the starting archive, clean and badwater game directories, matching editor directories in the same order and docs/research/grove/soil-data.js.

### Defer the two airborne tag buffers

The optional ash system now starts at 33,284 GPU buffer bytes when all sources are clean. It adds 786,432 bytes at the first tag, bringing the total to 819,716. This only counts buffers added by the ash system. The atmosphere, trees and renderer are separate. Previously clean smoke cost the same as a mixed plume. After activation, both tag buffers stay live even when every source turns clean. A loaded checkpoint can skip them only when both the sources and the airborne tag field are zero. Checkpoint format and size stay unchanged.

A separate shader kernel for clean smoke changed an escaped mass value by one low bit after 60 steps. Switching paths inside the same kernel kept the full checkpoint identical at all 160 exchange boundaries, including a clean reload, late tag activation, clearing the source and restoring an airborne tag. The existing three 88-point save tests passed. Replaying the changing soil masks produced the original ash histories and maps byte for byte.

[First run](ash-deferred.csv) and [repeat](ash-deferred-repeat.csv) gave median paired overheads of 9.1% and 8.7% for clean smoke, 13.5% and 13.6% with a tag. The small savings apply to clean regions. The tagged cases measured a slightly larger overhead than in the initial session. Absolute times varied substantially across sessions.

### Put the ground back under the smoke

Run Wildfire.Playground.GroveReliefStudy.Run with pines.csv, relief.csv and wind.csv in AIR_OUTPUT. The [history](heights.csv) uses the dry 240 s weather window, the same 59 trees and the same tagged spark on tile 101. Each row covers another ten exchanges. The editor also exports landings.csv and relief-trees.csv.

| Ground | Fuel spent | Exhausted | Ash on land | Below missing land |
| --- | ---: | ---: | ---: | ---: |
| Original flat | 296.907 | 34 | 91.934 | 0 |
| Floor field, all zero | 296.907 | 34 | 91.934 | 0 |
| Raise floor three tiles, leave solver fixed | 296.878 | 34 | 75.046 | 0 |
| Raise roof and thermal reference too | 296.907 | 34 | 91.934 | 0 |
| Sampled terrain with raised roof | 296.820 | 34 | 92.731 | 0.808 |

Simply lifting the grove changed how much smoke left the domain. Preserve the 12 tiles of air above the original stand and anchor thermal variation at that elevation. The zero and translated controls then matched the original at all 47,200 tree observations, including pending heat, all 80 display samples and all 2,048 deposit pairs. Every ten exchanges the study also checks for gas in rock, velocity across vertical faces, negative mass and drift over 0.001 in either mass balance.

The host patch has 95 columns at height three, 17 at four, nine at two and seven with no land. Model those seven with a diagnostic catch at the lower limit. Nothing caught there enters ground inventory. This test holds fuel constant to isolate topography. It omits caves, dynamic earthworks and the other trees. The display samples the original 12-tile vertical range, clipping air below it. Raising the roof increased atmospheric buffer storage from 5,111,808 to 6,390,272 bytes including the 512-byte floor field.

The terrain checkpoint stores the reference elevation and 128 surface heights alongside the larger gas, velocity and pressure fields. GroveResumeChecks.Run now covers five configurations. All 88 samples after restart matched in each, including terrain alone (2,951,777 bytes) and terrain with mixed ash (3,476,577 bytes). Heights outside the experimental range are rejected before allocation. The test mutates the input array, changes wind and adds then removes a water barrier. This covers solver continuation only. The native terrain trial still exports post-fire ground and damage.

### Cache the cliff tests

Each of the 24 pressure iterations tested the same static heights. The terrain variant now reads one packed word per horizontal subcell containing the height under it and its four immediate neighbors. A height of 31 represents a reflecting side of the box. This increases the 15-tile atmospheric allocation by 8,192 bytes to 6,398,464. The checkpoint omits the derived data.

GrovePressure.Terrain uses the same inputs as GroveReliefStudy.Run. It compares the general stencil against the cached version in alternating order, including the first pine's smoke tag. The [first run](pressure-terrain.csv) and [repeat](pressure-terrain-repeat.csv) each matched the full checkpoint byte for byte at all 200 boundaries. After dropping the first eight paired bursts, the median paired reductions were 33.5% and 33.4%. Each burst times 16 solver steps with four tree exchanges, excluding checkpoints. Median elapsed time divided by four fell from 2.92 to 1.98 ms both times in Unity batch mode on Metal. The complete five-case study also reproduced the original histories, deposit maps and tree records byte for byte. Gameplay rendering and native interfaces add their own costs.

For the [terrain comparison](terrain.html), run scripts/qa/field/relief_maps.py with the starting archive, terrain game directory, editor study directory and terrain-data.js output path. The view pairs the flat field with the terrain replay after verifying it against the native trial. Flame and loss markers use the native log and trace. Seven missing columns have zero deposited mass on land.

### Can a fire climb the ridge?

Seven more original pines occupy the shelf one tile above the 59-tree grove. For [this stand](ridge.csv), direct radiation between adjacent trees scales with the vertical overlap of their two-tile crowns. A one-tile rise halves it. Crowns two or more levels apart can still exchange heat through the moving air. These are model choices. Native growth sets the fuel at the start, including five immature pines on the shelf.

Stage ridge.csv, relief.csv and wind.csv in AIR_OUTPUT. GroveRidgeStudy.Run compares the whole 66-tree stand on the actual terrain with the same trees moved to a flat plane. Both runs have the same wind starting at 240 s and the same atmospheric roof and thermal reference. The first pine is tagged. Each run produces 52,800 tree observations and 2,048 ground samples. GroveRidgeStudy.Direct repeats all six with the air contribution removed.

| First pine | Flat losses | Terrain losses | On shelf, terrain run |
| --- | ---: | ---: | ---: |
| 101, inside the grove | 37 | 37 | 3 |
| 21, edge of shelf | 38 | 1 | 1 |
| 22, foot of shelf | 54 | 36 | 0 |

All six fires were out after 480 game seconds. In the [direct-only controls](ridge-direct.csv) each spark exhausted only the first pine. Disabling the air removes wind along with convection, so that comparison cannot isolate either one. These three deliberately chosen starts are a sensitivity check, not an estimate of a typical slope effect.

### What does one pre-fire harvest buy?

Run GroveRidgeWindows.Run with ridge.csv, relief.csv and wind.csv. Each of the 15 overlapping windows resets the air and 66 pines and runs for five game minutes. Compare two starts on real and level terrain. For the lower start, also remove one or two mature trees including their logs. [All 120 results](clearings.csv) count cut trees separately. Use scripts/qa/field/clearings.py with the window output, GroveRidgeStudy.Run output and ridge-data.js path. This checks all event streams, compares the four uncut 240 s cases to the first five minutes of the longer runs and exports the interactive timelines.

The upper spark never spread on the ridge. On the lower level it spread in six windows with an intact grove and six with the northern neighbor removed. Removing the eastern neighbor stopped spread in every window, as did both two-tree cuts. In the nine windows where the intact grove already held, preemptive clearing left fewer living trees. All six spreading fires in the intact grove remained active at the cutoff. A level-ground approximation even reversed the result for the lower start at 390 s. The flat run stopped at one pine while the terrain run ignited 39.

GroveRidgeStudy.Clearings uses the 240 s window and the original 480-second duration. It starts with the full grove then removes the selected fuel before the first step. The eastern cut, corner cut and line cut each resulted in one burned-out pine. The northern cut resulted in 11. The ash and tree traces from these four longer runs serve as comparisons for the native logging trials.

## Beyond the ridge

A single volume can now cover adjoining patches. There is no internal air wall, pressure reset or fuel margin at the old seam. The exchange still uses four air cells per tile, four solver steps and 24 pressure iterations. The extent includes the empty outer margin. Each side needs complete four-tile exchange groups. The terrain solver allows a maximum floor of nine tiles. Independent GroveVolume.Batch entries remain separate experiments.

Use `python3 forest.py starting.timber` to regenerate forest.csv. It cross-checks the original 66 pines and 128 elevations and exports no entity IDs. Stage forest.csv and wind.csv in AIR_OUTPUT. Run Wildfire.Playground.GroveForestStudy.Run and `python3 beyond.py "$AIR_OUTPUT"`. Run GroveForestStudy.Replay in a separate directory for the full-size exchange traces. All runs use the same eight game minutes of recorded wind, initial growth, fire clock and dry ground contact. Newly seeded pines, shrubs, buildings, overhangs and the water system are outside this comparison.

| Configuration | Size | Pines before cuts | Lower spark | Cut east | Cut north | Upper spark |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| Ridge | 16 × 8 | 66 | 36 | 1 | 11 | 1 |
| Repeat edge heights | 24 × 12 | 66 | 36 | 1 | 11 | 1 |
| Actual terrain | 24 × 12 | 66 | 36 | 1 | 11 | 1 |
| Include old air margin | 24 × 12 | 90 | 42 | 1 | 17 | 1 |
| Larger forest | 24 × 12 | 124 | 48 | 1 | 23 | 1 |
| Move boundaries again | 32 × 16 | 124 | 48 | 1 | 23 | 1 |
| Full pine stand | 32 × 16 | 140 | 48 | 1 | 23 | 1 |

Counts are newly killed pines. None of the 20 previously dead pines in the largest stand burned out. Within each scenario, the original losses matched by tile across all seven configurations. Timing still matters. At ridge coordinates (10,2), the lower spark first consumed fuel at step 1694 on the ridge and step 1134 in the full forest. The difference is 84 game seconds. A small window can misrepresent the time available for intervention even when its final losses agree.

The full atmospheric buffers use 25,593,856 bytes. That excludes ash, transfer, rendering and native data. GroveResumeChecks.Run covers both a deeper 16 × 12 volume and a wider 24 × 12 volume with tracer, matching at 88 boundaries each. The original 16 × 8 records retain their format. GroveChecks.Run verifies every displayed cell on a synthetic 32 × 16 × 12 field at two, three and four display cells per tile. All six original flat and raised ridge histories and ash traces matched their earlier files byte for byte.

### Race for the eastern pine

Run GroveForestStudy.Pickup with forest.csv, wind.csv and a headerless pickup.csv in AIR_OUTPUT. Put one pickup tick on each line. We used 100, 113, 120, 140, 141 and 142. A tick represents four fire steps, or 0.6 game seconds. The tick 120 branch matches the native pickup observed at the beginning of host tick 121. The uncut control uses GroveForestStudy.Replay.

At tick 141 the target still held all its fuel. At tick 142 it had lost less than 0.001 of 14 units. The experiment rejects any damaged harvest, so the loss count jumps from one to 48 across the two trials. This discontinuity is a consequence of the work rule. The native clock page compares two schedules well apart from each other.

### Compare forecasts on the same stand

GroveForestStudy.Windows replays nine overlapping 480-second windows from the same 720-second recording. Start times are 0 through 240 in increments of 30 game seconds. Each window starts with fresh air and the original stand, with no cut, an eastern cut or a northern cut. In the first eight windows, only the spark pine lost fuel under all three plans. In the last window the respective death counts were 48, one and 23. These are overlapping samples from one site and cannot estimate the probability of spread.

The final two windows have identical readings at ignition and 90 seconds later. They differ in when the eastward wind strengthens, 85.2 versus 55.2 seconds after ignition. The in-game planner now shows the first wind change. In the northern drill the native lumberjack collected both logs in 202.8 game seconds and returned them to the flag. The archive preserved 24 scars. The replay matched 111,200 tree observations and 8,192 ash pairs. The other 20 dead pines predated the trial.

### Wait before lighting the same pine

Resetting a weather window changes how long the trees have been drying. GroveForestStudy.Ignitions starts all trials at second 210 of the same recording. Stage forest.csv, wind.csv and delays.csv with one host tick count per line. We tried 0, 10, 20, 30, 40 and 50 ticks. The spark comes six seconds after the chosen delay. Every run continues for 474 game seconds after the spark.

| Extra wait in game seconds | No cut | East | North | Still burning after north cut |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 1 | 1 | 1 | 0 |
| 6 | 1 | 1 | 1 | 0 |
| 12 | 1 | 1 | 1 | 0 |
| 18 | 48 | 1 | 80 | 12 |
| 24 | 48 | 1 | 82 | 10 |
| 30 | 48 | 1 | 85 | 8 |

The first three result columns count new deaths at the cutoff. An additional six pines that were dead before the test burned out in each of the last three northern runs. The zero wait traces match the 210-second window byte for byte.

For a 30-second wait, the spark lands at exactly the same point in the wind recording as the earlier reset at second 240. The northern cut flipped from 23 to 85 new deaths. To isolate the cause, run GroveForestStudy.Conditioning on the same inputs. One control advances the tree model 200 times with no external heat before starting the air. The other advances the air for 200 steps but holds the cool living pines at their exact initial moisture using 0.012 contact. Dead trees stay dry. Remove contact at the end of preparation. Check all four cases with `python3 ignition.py WINDOWS IGNITIONS CONDITIONING`.

Starting moisture at the spark was 0.393 in both fresh cases and 0.359 in both dried cases. For each of the three cuts, fresh fuel gave identical sets of losses and active trees with either air history. The two dried cases also agreed. This points to fuel moisture as the reason for the reversal on this site. The model uses an experimental drying rate. The finding needs tests under other conditions before it can guide balance.

## Tainted ash and soil barriers

The [barrier study](barrier.html) uses the installed 1.1.2.9 soil simulator. The material costs come from the two faction blueprints that block contamination. Costs exclude labor, science and placement requirements. The Iron Teeth barrier also stops moisture, which this dry test never exercises.

Run from the repo root with TIMBERBORN_MANAGED set to the game's Managed directory.

```sh
out=$(mktemp -d)
WILDFIRE_SOIL_TRACE="$out" dotnet test tests/Wildfire.Timberborn.Tests --filter FullyQualifiedName~NativeSoilCycleTests
python3 -B docs/research/grove/barrier.py "$out" "$TIMBERBORN_MANAGED" "$out/barrier-data.js"
cmp "$out/barrier-data.js" docs/research/grove/barrier-data.js
```

The test supplies one tree-ash entry at the center of a flat, dry 17 × 17 patch. Native ceiling lookup, Wildfire source mapping, native preparation and counting, the Wildfire source step and native level updates run in order. The snapshot at removal goes through the game's packed singleton serializer. A second simulator loads those values and runs independently through tick 280. Both arrays must match exactly at every step from cleanup onward.

On open ground, sustained strengths 1, 2 and 3 peaked at 13, 61 and 137 positive soil levels. With full strength, removing the source after 15 ticks limited the peak to 49 at tick 19. Four barriers immediately north, south, east and west still allowed 133 affected tiles. A complete eight-tile ring enclosed the source. The page preserves every positive sample when reducing the levels to eight-bit colors.

These are task tests on supplied columns. No terrain redraw, live worker, tree response, construction or parallel execution is inferred. In particular a trace amount of tagged smoke should not automatically create the strongest source. A deposition-to-strength rule still needs tuning. The earlier badwater field trial recorded airborne tags without writing tainted ash to native soil.

## Native walker race

Run `bun scripts/qa/native/check.ts` twice. Pass the two printed output directories to `python3 -B docs/research/grove/brigade.py`. It requires byte-identical CSVs and reruns the [component checks](../../../scripts/qa/native/README.md) for stock and travel before writing the replay. The page uses the 23-tile tracks, tables for all 19 lengths and three branches of the separate no-travel restart test. Opening `brigade.html` locally requires no game assets.

## What can two buckets change?

[Reproduce the coupled trials](../../../scripts/qa/field/README.md#send-the-measured-crews-to-the-pond). The compiler for delivery-data.js checks every input arrival against its native inventory and movement trace, matches pond and root snapshots, and checks both control fires against the original game data. The map distinguishes 20 initially dead pines from new deaths. At eight minutes two single-bucket scenarios were still burning with 45 new deaths. The extended replay holds the last wind until minute 16 and reproduces every earlier tree and ash sample before reaching 47 new deaths.

## Move the outlet

The [outlet replay](outlets.html) keeps the 23-tile runner schedule fixed while varying the receiving cell, order size and response. Start with the native course folder and the 46-case reference output from the delivery experiment above. Use fresh output directories for WATER and FIRE.

1. Run `python3 -B docs/research/grove/outlets.py prepare NATIVE WATER`. Each row of plans.csv prefixes the arrival ticks with a zero-based outlet and a colon. The south row runs from left to right, followed by the north row.
2. Set WILDFIRE_POND_TRACE to the absolute WATER directory for `dotnet test tests/Wildfire.Timberborn.Tests --filter FullyQualifiedName~NativePondTests`. This saves the raw native moisture of each initially living pine as well as the transitions consumed by the fire. Moisture values describe native reach, not a fraction of water stored.
3. Run `python3 -B docs/research/grove/outlets.py inputs WATER FIRE`. With the game and editor idle and QA lock free, repeat the graphics-enabled Unity batch run using AIR_OUTPUT set to FIRE, method `Wildfire.Playground.GroveForestStudy.FollowDryPond` and log FIRE/run.log. All six cells and every root must dry before the last recorded wind sample. The second eight minutes use that final wind vector.
4. Run `python3 -B docs/research/grove/outlets.py audit NATIVE WATER FIRE REFERENCE OUTPUT.js`. Compare OUTPUT.js with outlets-data.js. The audit checks every water step, 3,460,320 root readings, six earlier corner trials including their tree and ash histories, and the 16-minute outcomes. The map shows moist living trees only. The peak counts all initially live positions, including any subsequently lost to fire.

For a single early bucket, the near left outlet reached 48 roots and the near middle reached 57. The adjacent pine to the east of the spark received moisture only in the latter of these two runs. It briefly caught fire, survived and stopped burning before the next pine ignited. The same middle outlet with a 30-second delay lost more trees than the dry control. These results hold travel time fixed and use binary root uptake. They do not establish a universal planting or firefighting rule.

## Shift the forecast

The [forecast comparison](pond-winds.html) pairs the dry control with five measured water schedules. Run `python3 -B docs/research/grove/pond_winds.py prepare WATER RUN` using the WATER folder from the outlet trial. Start Unity with the same precautions and graphics settings, AIR_OUTPUT set to RUN, log at RUN/run.log and method `Wildfire.Playground.GroveForestStudy.PondWindows`.

Run `python3 -B docs/research/grove/pond_winds.py audit WATER RUN FIRE WINDOWS OUTPUT.js` with FIRE from the previous experiment and WINDOWS from the original GroveForestStudy.Windows runs. Compare OUTPUT.js with pond-winds-data.js. The audit checks all nine eight-minute dry references and the five 16-minute wet runs at offset 240 byte for byte. The other 40 wet runs use the same input water histories, shifted wind and the same original fuel. None of the 54 runs was still burning at minute 16.

The direction, strength and time to the next wind change are distinct inputs for a player forecast. The last two windows start in the same wind, but the fastest wind starts 30 seconds sooner relative to ignition in the last window. These windows overlap substantially and are unsuitable for estimating the probability of a major fire.

## Root supply and active restarts

The [uptake table](outlets.html#roots-test) uses the same WATER and FIRE directories as the six outlets. Run `python3 -B docs/research/grove/uptake.py prepare WATER RUN`. The raw native reading is a remaining irrigation range. In this sensitivity study only, divide it by 1, 2, 4 or 8 and clamp to one. A fifth case uses the old rule of full uptake for any positive reading. Timberborn still handles growth and mortality inputs. Core receives only a normalized supply. Surface contact continues to cool the trunk independently.

Launch a fresh graphics-enabled Unity batch as above using AIR_OUTPUT set to RUN, method `Wildfire.Playground.GroveForestStudy.FollowDryPond` and RUN/run.log. After it exits, use a **new** editor process with the same directory and method `Wildfire.Playground.GroveForestStudy.ResumeDryPond`, logging to RUN/resume.log. Run `python3 -B docs/research/grove/uptake.py audit WATER RUN FIRE OUTPUT.js` and compare OUTPUT.js with uptake-data.js.

All nine binary controls reproduced the earlier 16-minute trees and deposits byte for byte. Three unfinished controls at eight minutes saved a 13,904,365-byte state each. Each restored without changes, then matched all 112,000 tree samples and 8,192 ground samples of the uninterrupted second half. The whole final state also matched. This proves cold GPU restoration on this Mac. The new launcher path to continue a spent, dry order in a disposable Timberborn settlement remains untested in the game.

## A fixed outlet at the spark

[Compare the two destinations](splash.html). Use a fresh absolute WILDFIRE_SPLASH_TRACE path with `dotnet test tests/Wildfire.Timberborn.Tests --filter FullyQualifiedName~NativeSplashTests`. Copy wind.csv and forest.csv into that directory. Run GroveForestStudy.FollowDryPond with graphics as above, using the trace directory for AIR_OUTPUT and run.log. Run `python3 -B docs/research/grove/splash.py NATIVE TRACE OUTPUT.js` using the native course directory and this trace directory. Compare OUTPUT.js with splash-data.js.

Each of the 36 schedules matches a pond order. The fixed outlet at tile 110 has no pond walls or special cooling bonus. Native water and soil run through all 1,600 exchanges, including the half after the last recorded wind. A water addition is queued in the dispatch replay at tick t, reaches native water at t+1 and affects the next exchange ending at t+2. The audit cross-checks measured arrivals, the full water prefix for smaller orders, delayed starts, paired single buckets and every contact under every pine. Some larger orders reach the boundary of the 32 × 16 patch, so evaporation and drainage cannot be separated from these totals.

All 36 direct orders lost the first pine and kept the other 119 living pines. The control without water lost 48. Holding the destination fixed avoids conflating a change of aim with a faster or slower route. Actual worker access, the safety of a delivery, a player-built outlet and travel time to the new destination still need settlement tests.

## Response time and water effects

The [response clock](splash.html#late) uses one bucket and the original near-tree outlet. Supply a fresh absolute directory as WILDFIRE_SPLASH_TIMING when running NativeSplashTests, with WILDFIRE_SPLASH_TRACE unset. Copy wind.csv and forest.csv into this directory. Let TIMING be that path, TRACE the output of the previous experiment and DRY the start-240/dry directory of the nine forecasts.

Run `python3 -B docs/research/grove/splash_timing.py prepare TIMING TRACE DRY`, then call GroveForestStudy.FollowDryPond in the same graphics-enabled batch configuration with TIMING for AIR_OUTPUT and TIMING/run.log. Finally run `python3 -B docs/research/grove/splash_timing.py audit TIMING TRACE DRY OUTPUT.js`. Compare with response-data.js. Three repeats, one dry control and six runs separating surface contact from root uptake accompany the delay comparison. The 25 runs include 18 delay settings, of which three are the repeats.

At delays of 69, 72 and 75 seconds, losses were 1, 2 and 37. All fires were out before the first eight minutes ended. The control with surface contact alone held losses to one at the tested 0, 30 and 60 seconds. Root uptake alone resulted in 1, 22 and 2 deaths. The latter experiment suppresses one input to combustion while preserving the full water history that produced the native moisture measurements. It does not simulate a different hydrology.

## Capture cost and previous game saves

The [checkpoint measurements](checkpoint.html) use a fixed active 32 × 16 forest. Copy the private fire-3200.bin file from plan13-cap0 into a fresh AIR_OUTPUT folder. Run GroveCaptureStudy.Run or GroveCaptureStudy.LoadSeries in separate graphics-enabled Unity batch sessions with the usual idle checks and run.log. Each process warms up three times and verifies all 25 measured repetitions against the same checkpoint. Run captures with the original GroveCheckpoint and GroveFallout files from 317c2e99, then the current files. Compare loads with 00367941 and current. The capture harness supplies 8,744 bytes of synthetic identity data. The load harness waits for a one-element GPU read after restoring each volume.

The [raw measurements](checkpoint.csv) cover nine runs. checkpoint.py regenerates them from the local experiment directories. Each capture used to stage 491,520 gas vectors, velocities, pressures and tags plus 8,192 column vectors. The new capture uses blocks of 32,768 elements. The loader uses 131,072 elements for velocity and pressure and retains the full gas and tag arrays to validate that the tagged fraction fits the smoke mass. The table counts the payload of these arrays only. This Unity build reported zero from the managed thread allocation counter. No total process allocation or peak memory claim follows from the calculation.

As an independent compatibility check, use `python3 -B scripts/qa/field/archive_replay.py prepare FIRST LAST OUTPUT` with the late northern burn and its completed in-game continuation. With the editor and game idle and the QA lock free, run GroveForestStudy.ReplayArchive in a new graphics-enabled editor with AIR_OUTPUT set to OUTPUT. The solver must reproduce the old checkpoint including the original identity prefix. Run the Python command again with audit instead of prepare. The audit also matches all 750 subsequent host exchanges and 15 ground snapshots against the actual second game process. Keep all raw archives and owner data private.
