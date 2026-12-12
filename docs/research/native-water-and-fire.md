# What a flood should do to a fire

The first experiment should put a burning object under an elevated water channel. Fill the channel, then release water onto the object. Only water that reaches the object should cool it. A shallow trickle and complete immersion should produce different outcomes.

## Evidence from the Mac build

On 2026-12-11 we recorded [65 ticks](channel.trace) in Timberborn 1.1.2.9 (Steam build 26732583, Unity 6000.5.11f1). We used an isolated probe in a disposable copy of a 100 × 50 Folktails settlement, with the old Wildfire runtime removed. The experiment tests water observation. It does not simulate fire or measure fire suppression.

**Read depth near active objects even when `AnyColumnChanged` is false.** It fired on ticks 3, 18, 42 and 58, when the chamber split or merged. It stayed false when water was added and drained in place.

| Tick | Water state at the test site | Lower cell submerged | Column change |
| --- | --- | ---: | --- |
| 10 | 0.25 clean water above the divider | 0% | No |
| 18 | Divider removed, depth 0.2472 | 24.7% | Yes |
| 26 | Depth 1.2945 after refill | 100% | No |
| 34 | Drained | 0% | No |
| 50 | 0.75 badwater above the divider | 0% | No |
| 58 | Divider removed, depth 0.7472 | 74.7% | Yes |

At each probe tick the prior parallel tick was finished and a new parallel tick was not starting. Queries at the floor of every nonempty column interval agreed with the full array on depth and contamination in 329,841 comparisons. This is a candidate sampling point for this build. Use `MapIndexService.Indices2D` to skip padded borders.

**Column depth is not local immersion.** At tick 58 both positions reported the same column depth. Only the lower cell reported contact and contamination. The [existing initial projection](../../src/Wildfire.Timberborn/Mapping/TimberbornInitialEnvironmentProjection.cs) already computes fractional overlap but assigns maximum initial wetness to every positive overlap. Preserve the fraction for dynamic exchange.

We replayed the captured wind through the installed `WindParticleController` and `ParticlesRunner` into a Unity particle system. The force multipliers matched on all 65 ticks. The trace contains only one wind vector. This verifies the mapping for that vector, not visible particle motion.

### Repeat the measurement

The [research probe](../../scripts/qa/channel/ChannelProbe.cs) builds with `dotnet build scripts/qa/channel`. It is independent of the shipped mod. Use only in a development mod with a disposable save named `QA-Wildfire85-Disposable`. Load the copy and unpause. The site needs a dry, clear five-cell cross centered on (15, 20) with floor 4 and room for five vertical cells. It creates invisible water obstacles and injects water. Discard the world afterward. The recorded run used the same stimuli with a temporary auto-loader and auto-pause, omitted from the reusable version.

Extract lines beginning with `W85 ` from Player.log for a single run. Each row records the relative tick, finished and starting flags, column change, comparison and mismatch counts, two six-field samples (floor, ceiling, depth, contamination, underwater, floor found) at z=4 and z=6, then wind X, Y and strength.

Open [the Unity project](../../src/Wildfire.Unity/UnityBatchmodeProject) and choose **Wildfire → Channel replay → Open trace**. Select [channel.trace](channel.trace). The default example is synthetic. Playback runs at five samples per second for inspection. Use Step or the slider for individual ticks. Switch between the vertical section and a 3D cutaway. Both read the same samples. Two near walls are hidden. The five-cell walls and horizontal divider follow the probe geometry. The tree is an illustrative size reference outside the chamber. There was no tree at this site in the save. We captured water and wind, not the full terrain, tree inventory, combustion or an animated waterfall.

The existing Unity test project already imports the same shader and can run without the game. The official modding project is better suited to asset inspection. Lab currently exposes status but lacks a live region capture command. We kept the numeric replay self-contained. The save exporter provides a static snapshot and previously mistook the final field (previous depth) for elevation. It now uses the fourth field for floor and the first for current depth. Unlike the trace, its packed wetness cannot recover fractional depth or timing.

For six PNG checkpoints, set `WILDFIRE_CHANNEL_TRACE` and `WILDFIRE_RENDER_DIR` to absolute paths to the trace and an existing output directory. Use `-batchmode -quit -projectPath <project> -executeMethod Wildfire.Playground.ChannelPreview.Capture` with graphics enabled.

For headless checks set `WILDFIRE_CHANNEL_TRACE` to the absolute trace path and run the editor with `-batchmode -nographics -quit -projectPath <project> -executeMethod Wildfire.Playground.ChannelChecks.Verify`. Run `scripts/qa/channel/check-wind.sh` for the separate native particle comparison. Both passed in editor 6000.3.6f1.

### Compatibility boundary

The existing water-credit integration checks 12 assembly hashes. All 12 differ on this installation. The isolated probe uses public water services and does not validate harvesting, resource credits or saving with the old runtime. Recheck those behaviors before accepting a new game build.

### Water contact

In Timberborn.WaterSystem, `ThreadSafeWaterMap.CellIsUnderwater` compares the cell's vertical coordinate against `CeiledWaterHeight`. For positive depth, that height is the ceiling of floor plus depth. A cell at height 4 above a floor at 4 returns true at both 0.05 and 1.0 depth. The existing [ash contact provider](../../src/Wildfire.Timberborn/Ash/TimberbornAshWaterContactProvider.cs) uses that boolean for contact.

For the experiment, resolve the water column containing each exposed cell. Within that column, estimate the fraction of a unit cell submerged as `clamp(floor + depth - cellZ, 0, 1)`. Reject cells outside its floor and ceiling. Keep contamination alongside the depth sample. Two stacked columns at the same horizontal position can have entirely different contents. For a single building with many exposed cells, aggregate surface contact before updating its shared fuel and temperature. Check that subdividing a surface does not multiply its cooling.

### When to refresh

`WaterSimulator.Update` clears `AnyColumnChanged` before processing modifications. Its setters include obstacle updates, clearing columns and loading. `ThreadSafeWaterMap` copies this flag. The rendering assembly's `ColumnChangeTracker` retains booleans across frames. Neither tells us which cells got wet as water flowed through unchanged geometry.

Start with direct observations near active fires after the parallel tick completes. Compare against a full read on a small fixture. Measure the cost before adding a cache. The [initial environment capture](../../src/Wildfire.Timberborn/Runtime/TimberbornInitialEnvironmentCaptureProvider.cs) already checks tick completion and distinguishes soil and water columns.

### Wind and fire presentation

`WindParticleController` uses the negative of the second wind component for world Z, consistent with [Wildfire's wind adapter](../../src/Wildfire.Timberborn/Runtime/TimberbornWindProvider.cs). Use native wind as the ambient input. Compare the direction of the plume with workshop particles in an unobstructed scene before tuning local airflow.

The Folktails campfire blueprint binds its Fire attachment to `Buildings/Wellbeing/Campfire/CampfireFire`. Compare close flames with that reference at ordinary and accelerated game speeds. The atmosphere should control the larger plume. Check visually for double smoke if using native particles.

## Minimal comparison

| Condition | Observation that would reveal a problem |
| --- | --- |
| Filled elevated channel, dry ground | Water above suppresses a fire below through a solid floor |
| Rising water in fixed geometry | The fire misses first contact until a structure changes |
| Shallow flow versus immersion | Both produce identical immediate suppression |
| Drain and refill with contaminated water | Stale depth or contamination survives the change |
| Remove the water while fuel remains hot | Cooling continues indefinitely without a water source |

Record native depth, floor, ceiling, contamination, tick, object temperature, fuel and applied cooling. Keep this first comparison read-only with respect to native water. It cannot establish a budget for evaporation or bucket consumption.
