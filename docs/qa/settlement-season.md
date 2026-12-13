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

## Reading a working settlement more cheaply

Field study 105 replayed the full 50 × 50 input before and after the native observation and stock changes. Each timing window covers the 461 completed drought dispatches from tick 38 through 498. The baseline is a fresh run of the seeded control, separate from the earlier restart study.

| Drought | Before | After |
| --- | ---: | ---: |
| Median dispatch | 92.92 ms | 70.51 ms |
| 95th percentile | 184.51 ms | 158.72 ms |
| Median capture plus recheck | 51.81 ms | 31.14 ms |
| Under 80 ms | 22 | 345 |
| Layout rebuilds | 80 | 47 |

The last run repeated the roll of 57 and matched all 82,500 packed cells and transport words at the following dawn. One intermediate restart with only template classification and reflection caching differed in two cold birch cells at dawn. Its transport words still matched. That makes exact equality a result for a particular comparison, not a promise of deterministic Timberborn growth across launches.

A separate diagnostic restart compared all 395 reused native projections with fresh captures before the stock change. Positive counts of an existing good in a building can now change between steps without rebuilding material. Losing the last item, changing goods or changing an inventory declaration still invalidates that layout. An amount change during planning still fails the final check. Rebuild diagnostics give the first differing input only.

## Midgame badtide

We then loaded a separate unedited Folktails settlement with 92 adults and 8 children on a 128 × 128 × 33 grid. This run used the stock and observation changes above. The first 250 dispatches covered the end of temperate weather. The next 461 covered the first day of a two-day badtide. The native observer recorded 711 consecutive dispatches and the expected fractional phase at both day boundaries. The sample at tick 480 had 38 eligible dead plants, a roll of 40 and an ordinary chance of 1/64. No cell started burning. Wetness still changed 352 times across 116 badtide dispatches.

| Before the terrain change | End of temperate weather | First badtide day |
| --- | ---: | ---: |
| Median dispatch | 239.76 ms | 419.94 ms |
| 95th percentile | 569.11 ms | 582.46 ms |
| Median capture plus recheck | 110.53 ms | 112.29 ms |
| Layout rebuilds | 60 / 250 | 319 / 461 |

Plant yield was the first mismatch on 116 badtide steps, inventory on 75, environment on 58, membership on 44, harvest on 13, presence on 8 and lifecycle on 5. This does not establish that the badtide caused the yield differences. The weather windows differ in duration, time of day and settlement activity. The next diagnostic distinguishes a disabled yield from a quantity change while continuing to invalidate both.

The rebuild path was constructing dictionaries and initial moisture and contamination arrays it never used. Terrain now goes directly into the one-byte material grid. Positive water still checks for solid overlap, keeps soil under shallow water, and distinguishes water and badwater above soil. Initial fields are applied only when forming a new world.

Repeated opening and day-453 saves gave another consistency lead. By the first dawn, the 1,610 saved entities with growth or living-resource components matched by template and coordinates, but eight had different IDs across the runs (five oaks, two wheat and one pine per run). The ignition registry sorts by native GUID before selecting its window of 64 sources. At tick 480 both runs registered 2,019 sources, sampled 64 and rolled 40. The latter sample had 39 eligible dead plants and 23 inactive candidates instead of 38 and 24. The earlier identity differences offer a possible explanation. Proving the exact cause needs the sampled locations at the opportunity. Do not infer identical candidate lists from equal rolls or matching dawn fields.

With the direct grid, median dispatches were 242.25 ms before the badtide and 412.93 ms during it (95th percentile 567.95 and 576.75 ms). Across 461 badtide dispatches, total dispatch time went from 186.4 to 178.4 seconds and generation-zero collections measured during preparation fell from 122 to 79. Only 117 ticks had a rebuild with the same first cause in both runs. Across those, median planning went from 196.78 to 187.50 ms. These are observations from one pair of playtests with different native activity. The change alone is insufficient for large colonies.

Opening and first dawn agreed across all 540,672 packed cells and transport words. At the next dawn three packed cells differed in material, with no wetness, heat, burning or transport differences. The colonies had also diverged to 101 versus 103 beavers, 1,177 versus 1,175 stored water, and 1,726 versus 1,727 entities with growth or living-resource components.

All three material differences were in one vertical column, at layers 5 through 7. The native save at that location had a dead pine with zero log yield in the first run and a pine with 0.0255 growth progress in the second. The corresponding fire field went from zero fuel in the first run to eight units in each occupied layer in the second. This localizes the discrepancy to a genuine difference in native tree state. It does not explain why the settlement diverged.
