# One ordinary drought

On December 12 we compared a pre-Wildfire Folktails settlement before and after settlement seeding. The [observer](../../scripts/qa/season/README.md) loaded disposable copies of the same unedited 50 × 50 map with 21 beavers. The development install supplied the Mac shaders. Release code ran with development QA disabled plus a separate observer. No weather override, fire preset, clock jump, scripted job, injected water or ignition was used.

| Calendar | Fire steps including phase | Tank water | Pump water |
|---|---:|---:|---:|
| Cycle 4 day 18, late evening | 0 | 104 | 15 |
| Day 19, drought begins | 37.8 | 104 | 15 |
| Cycle 5 day 1, drought ends | 498.6 | 110 | 0 |
| Day 2, next morning | 959.4 | 92 | 5 |

These are stored amounts at each checkpoint. Workers kept consuming, moving and producing goods. Both runs agreed on these amounts and the fractional fire clock. The final fields differed in two cold cells occupied by a new birch in one run. All transport words agreed. Birth timing also varied. Native settlements are not identical replays.

At step 480 both runs sampled 64 of 800 registered sources. Eight dead plants passed the checks. The single drought roll needed a value below 4 out of 64. The original build rolled 11 and the new one rolled 57. Neither started a fire. The check at step 960 in the original quit sequence was outside the saved observation window.

The adapter previously used seed zero for every new field. With a dry eligible workshop and exclusively temperate checks, the compiled Core policy first selects a source at opportunity 93 with that seed. That example describes the deterministic sequence, not a waiting period or an estimate of typical incident frequency. The fix varies the seed at first adoption and leaves saved seeds intact. Other seeded effects, including GPU fuel loss and transport, use the same field seed.

## Restart and performance

Two separate relaunches on the updated adapter loaded the drought-start checkpoints. Both preserved their own seed, opportunity telemetry, fractional phase and 461 consecutive completed dispatches through the next day boundary. Comparing each replay to its own control, all 82,500 packed cells and transport words agreed on loading and at the following dawn. These were quiet fields. This does not exercise an active incident or prove equality between checkpoints.

The median dispatch over those 461 ticks was 95.92 ms for the original and 95.46 ms for the seeded control. The corresponding 95th percentiles were 191.80 and 188.67 ms. The engine maintained the intended fire clock at the normal 3× setting on this small map. The cost of each dispatch is still substantial, especially for a quiet field. The figures measure the adapter's dispatch timer on this Mac with the observer and diagnostic logging, not graphics frame time or isolated GPU time.

In the seeded control, reading the native world and rechecking it after planning took a combined median of 54.58 ms. The 379 dispatches that reused the material layout had a median of 94.52 ms. The 82 that rebuilt it had a median of 183.80 ms. These timings overlap. The next performance work should measure why a layout rebuild was required, then compare incremental observations with the complete capture before dropping any validation.

Three targeted shader checks executed in Unity, covering conditional ignition, both fuel rolls with the seed's high bit set, and gradual fuel depletion. The high-bit fixture compares the first GPU step against Core's hash at all 64 positions. It catches signed truncation that a successful save round trip alone would miss.
