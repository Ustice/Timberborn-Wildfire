# What a flood should do to a fire

The first experiment should put a burning object under an elevated water channel. Fill the channel, then release water onto the object. Only water that reaches the object should cool it. A shallow trickle and complete immersion should produce different outcomes.

## Evidence from the Mac build

Static inspection of Steam build 26732583, using the installed managed assemblies and blueprints. These findings describe code paths. We have yet to measure tick timing, rendering, or suppression in play.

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
