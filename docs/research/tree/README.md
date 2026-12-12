# First flame

[Replay the experiment](https://ustice.github.io/Timberborn-Wildfire/). At 9.5 seconds the shallow tree burns at 37% while the immersed one has stopped. By 10 seconds both are out. **Duration of contact matters.** In these provisional units, sustained shallow flow nearly matches the fuel saved by a late flood. Test shorter pulses before choosing suppression building throughput.

## Controls and accounting

[TreeFuel](../../../src/Wildfire.Core/Combustion/TreeFuel.cs) is the same engine-independent code in .NET and the Unity laboratory. External heat starts the tree at one second. Combustion feeds heat back into the fuel, moisture reduces burning and water removes heat. Moisture evaporates even after cooling. For #43, compare the exhausted tree at 18 seconds (heat 0.193, no fuel) with the immersed tree (heat zero, 6.704 fuel). The dry unit test checks further cooling. Losing the flame must not instantly remove stored heat.

The [trial](../../../src/Wildfire.Unity/UnityBatchmodeProject/Assets/Editor/TreeTrial.cs) holds [native samples](../channel.trace) 1, 11, 21 and 31 at selected times. The tree occupies the bottom tile at z=4. Both observed intervals are checked at that height. A partition keeps sample 11's water two levels above it. At 6 seconds switch to 0.246 depth, at 9 to 1.293, at 12 back to dry. Controls omit selected transitions. The artificial gust starts at 4 seconds. Timing is illustrative. The water patch marks lower contact only.

One consumed fuel unit enters the air as one smoke unit. After transport each column deposits a height-dependent fraction to its flat floor. The ash centroid moved from the source at x=6 to x=9.21 by 18 seconds. The largest absolute balance discrepancy in the [table](tree.csv) was below 0.000001 units, consistent with single precision flux and accumulation rounding. The budget includes escaped material.

A single uniformly contaminated source permits an exact proportional tracer. Multiply each smoke, ash and escaped mass by 0.65. This checks accounting only. It cannot validate mixing multiple sources, contamination uptake from water, ash washing away or harvesting (#83). Gas receives heat from fuel but cannot yet ignite neighbors.

## Image and cost

The installed campfire's Flames emitter uses about 50 births per second, 3–4 second lifetimes, size taper and a progression from yellow through orange to red. The original procedural particles follow that cadence. Their trajectories, tree, lighting, volume rendering and water marker are illustrative. This does not demonstrate a visual match in Timberborn. The extinguished and exhausted trees both retain a dark silhouette. Check visibility among buildings and native light response before finalizing art. Pause and 2× operate on recorded frames. They do not test game scheduling.

M2 Pro, Metal, Unity 6000.3.6f1. The 64 × 48 × 32 [air study](../air/README.md) uses 24 pressure iterations. Median step across 180 half-second windows was 0.577 ms with one synchronous fence per 20 steps and no rendering. The first window includes startup. One view uses 6.75 MiB simulation buffers, 8 KiB ground ash, 0.75 MiB packed field and 0.949 MiB image. Excludes CPU mirrors, capture texture and driver overhead. Paired 576 × 432 capture averaged 9.42–12.37 ms per output frame across three runs including two steps, both renders, synchronous readbacks and raw writes. These are standalone wall times.

## Reproduce

Use the [air study setup](../air/README.md) with Wildfire.Playground.TreeStudy.Run or Wildfire.Playground.TreeStudy.Capture for all six raw clips (2.2 GB). Run python3 verify.py with the generated CSV path. From the capture directory run bash with the path to encode.sh. For the dashboard put the six videos and previews under tree/ next to index.html. Run readings.py alongside the selected tree.csv and serve both tree.csv and readings.js under tree/. Each scenario begins with a fresh GPU volume. A second capture matched all recorded fields except elapsed time. The 240 air study rows also matched the earlier baseline excluding timing after adding variable emission.
