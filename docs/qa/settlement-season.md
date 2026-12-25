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

### Reusing temporary material sets, December 13

We tried clearing and refilling four temporary sets per owned session for fresh eligibility, contributing owners, known slots and selected slots. Both replays covered the same day 219 opening, 461 dispatches and 30 layout rebuilds on the Mac. The private comparison used `scripts/qa/season/paired_steps.py` and `frames.py` with ticks 1904 to 2365.

| Measure | Prior build | Temporary sets |
| --- | ---: | ---: |
| Total dispatch | 45.04 s | 45.59 s |
| Routine planning median, isolated without collection | 9.24 ms | 8.84 ms |
| Median gap on game updates with fire work | 127.92 ms | 122.65 ms |
| Gaps at least 200 ms with fire work | 18/460 | 21/459 |
| Of those, intervals with a collection | 16 | 19 |

The candidate was faster on 143 of 407 matched routine dispatches. Its median paired cost rose by 0.66 ms. At dawn, two target numbers differed, but all 4,725 occupied cells matched their owners, including 13 new plants. The other four simulation planes matched exactly. One comparison cannot establish the effect on collection frequency. We dropped the added state because it showed no clear benefit for the long pauses.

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

## Workshop inspections

On December 15 we replayed 100 inspection opportunities against each of four fixed owner lists from the earlier trials. We used the entity IDs and source kinds, registered in reverse order. The earlier build sampled one mixed list. A tree or blueberry bush occupied a place even when alive. Whole industrial districts often went unchecked.

| Fixed list | Workshops | Checks including any workshop before → after | Checks to visit every owner before → after |
|---|---:|---:|---:|
| Folktails day 453, 2,019 owners | 8 | 23 → 100 | 32 → 36 |
| Same day, second run | 8 | 22 → 100 | 32 → 36 |
| Iron Teeth, 212 owners | 1 | 30 → 100 | 4 → 4 |
| Folktails pine, 799 owners | 0 | 0 → 0 | 13 → 13 |

The eight workshops were three Grills, three Bakeries and two Smelters. Eight reserved places cover this district while leaving at least 56 for vegetation when available. Unused places go to the other group. The drought pine still appears in check 34 of the small forest. Mixed settlements can see different future fires after upgrading. In the Iron Teeth list, check 25 still includes the oak but no longer includes the nearby pine. A saved ignition already in the queue is unaffected.

To separate inspections from accident rates we gave only workshops dry, active fuel and held the weather at drought for all 100 checks with seed 2041634612. Four rolls passed before and after. In these mixed lists the old sample missed workshops on all four. The new sample selected one each time. Wetting all workshops prevented all four. This artificial control says nothing about how many workshops were actually operating, how often this weather occurs or whether a spark would spread.

The [Unity fixture](../../scripts/qa/native/IgnitionBench.cs) also reproduced a null recipe exception in the native fuel getter. A finished workshop without a recipe can now be inspected safely. The fixture checks an unfueled recipe, an empty fuel supply, a partially used charge, pause and worker removal. Confirm industrial accidents, irrigation and the changed Iron Teeth sample in a running settlement before drawing balance conclusions.

### December 15 · Where a spark starts

Across 42 archived runs that recorded a successful vegetation spark, the camera bound the same tile twice. The ordinary flame warning came first. The cause message then replaced it during the completed-step callback. The [alert tests](../../tests/Wildfire.Timberborn.Tests/TimberbornPlayerFireAlertTests.cs) pass real deltas through the consumer and check that a confirmed origin gets one message, nearby spread stays quiet and a different structure in danger keeps camera priority. The Unity fixture checks name substitution in the installed localization service.

On December 21 we rechecked five completed Mac [Bakery trials](../../scripts/qa/season/README.md#bakery-accident-and-response) from .4 and .5. At step 21,600 the warning named the Bakery in three working runs and a pine in the paused and full controls. In a separate .138 Misting Tower reserve run the warning named a pine at step 16,320. Each spark produced one warning and one camera binding at the ignition tile. The [Bakery audit](../../scripts/qa/season/bakery.py) now checks the bindings against the sent warnings in order. These logs establish the click target. They do not show a player clicking it.

In the day 452 Folktails opening, five of eight fueled workshop footprints started somewhere other than the placement anchor. The Grill at (66, 42, 5) had moisture 15 at the anchor and 14 at the first fueled cell (65, 41, 5). Both were damp. This example establishes a coordinate mismatch without changing that workshop’s eligibility. The [native index test](../../tests/Wildfire.Timberborn.Tests/NativeNaturalIgnitionSourceTests.cs) checks a spent corner, reversed cell order, stacked soil and raised floors. A future in-game check should irrigate just one side of a rotated workshop and compare the spark hint with the first fueled cell.

## Local material changes

Field study 106 uses the earlier direct terrain build as its timing reference. On the first diagnostic launch, the end checkpoint fell one native tick beyond midnight (fire tick 711 plus 0.6). The observer correctly rejected it. Within the dispatch window, 100 first differences were changes to yield availability, compared with three changes to the amount. We used that run for diagnosis only. The observer now switches from 3× to 1× for the final 1% of each day. The original exact phase and deadline checks still apply.

A plant’s declared primary yield contributes to initial capacity. Actual quantities and availability govern current eligibility. Losing access to a yield does not by itself imply that the body has been removed. Every step still requires fresh eligibility and supported retained state, checks native readings again after planning, and plans from the simulator’s actual active and archived material.

The first working version kept the same layout through yield changes, updated contributors on affected building footprints, and allowed the terrain beneath them to change. It completed 711 steps with exact boundaries. During the badtide it staged local changes on 108 steps and rebuilt on 207, down from 314. Median dispatch fell from 412.93 to 352.36 ms and total dispatch time from 178.39 to 165.53 seconds. Three cells at the next dawn again belonged to the single pine column where the saves differed on harvest and replanting. The comparison showed no heat, wetness, burning or transport differences.

That version still rebuilt 91 times with lifecycle as the first difference. The next change lets a tree or crop die in place if its current state is supported. An unsupported death, a change to a leftover or a declaration mismatch cannot use this path. Neither a dead plant nor a disabled yield receives permission to refill spent fuel.

### What a quiet day can establish

A separate, offline check called Core’s `NaturalIgnition.Evaluate` with default parameters, one always-eligible dry dead plant and each native settlement seed. For each opportunity from one onward it evaluated both weather flags with the tick set to the opportunity number times the interval. In the small colony the first passing ordinary roll was opportunity 80 and the first passing drought roll was 28. In the midgame colony those values were 45 and 46. Neither short watch could have triggered natural ignition under either flag. A matching weather flag and roll test the integration. They provide no evidence for or against a comfortable incident rate.

For context, a synthetic sample of 16,384 seeds (indices 1 through 16,384 multiplied by 2,654,435,761 modulo 2³²) had first-hit medians of 45 checks with only ordinary weather and 11 with only drought. The sample assumes an eligible candidate at every check with no queued player action or fire already in progress. Actual weather, workers, wetness, native membership, source sampling and suppression can all change what happens. This is a scheduling estimate for tests. No hazard settings changed.

### One observation, two independent plans

The verification build ran the same 100-beaver source for 711 steps. All 560 reused layouts were compared against fresh membership and world staging before dispatch. The verifier checked bindings, detached and harvested sets, every terrain definition, visible and hidden contributors and all handoff requests. Of those 560, 141 had local changes (85 building updates and 89 terrain refreshes, including overlaps). All 184 reused native observations also matched independent native captures. No comparison failed. The diagnostic run is excluded from performance numbers.

Comparing separate launches is a different test. Against the direct terrain control, this verification run agreed at opening and the first dawn. At the second dawn three material cells again differed in that pine column. Wetness, heat, burning and all 540,672 transport words matched. The control had 103 beavers and the diagnostic run had 102.

### Timed replay with the independent rebuild disabled

| First badtide day, 461 steps | Direct terrain | Local updates |
| --- | ---: | ---: |
| Full rebuilds | 314 | 124 |
| Steps with local changes | 0 | 116 |
| Median dispatch | 412.93 ms | 245.40 ms |
| 95th percentile | 576.75 ms | 554.59 ms |
| Total dispatch time | 178.39 s | 141.89 s |

Median dispatch fell by 40.6% and aggregate dispatch time by 20.5%. The total covers the timed dispatch inside the game and excludes the wait for the next step. One pair of runs does not isolate the effect of background activity or divergent native actions. The same-state diagnostic above is the stronger test of material correctness.

In the two timed runs all 540,672 packed cells and transport words agreed at opening and both dawns. The native fire check still rolled 40. The control sampled 39 eligible plants against 37 on this replay. The control ended with 103 beavers and 1,175 units of inventory water, the replay with 102 and 1,176. The new build completed 313 of 461 badtide steps under 300 ms, up from 138. Its 116 local steps covered 56 building changes and 84 terrain refreshes. Remaining rebuilds were attributed first to membership (48), inventory (33), presence (26) and harvest (17).

## A successful drought roll in a working settlement

[Study 107](../research/grove/incident.html) follows the 50 × 50 Folktails settlement. We changed the saved fire tick from 37 to 13,410 on a disposable copy of the day-80 checkpoint. The QA script verifies every uncompressed archive member against the source, allowing only that clock change. The fire phase remained 8,000,000. This deliberately samples a passing roll. The preceding 27 opportunities and their settlement history did not occur in this trial.

At fire tick 13,440 the game sampled 64 of 800 registrations. Nine lacked material, 47 were inactive, four were wet and four dead plants qualified. A roll of 2 passed the unmodified drought threshold of 4 out of 64. Wildfire chose a dead birch on cell 10,337. We gave no ignition, water or worker commands. The only burning cell was the birch from 13,440 through 13,452. Smoke cleared at 13,456. This isolated tree tells us little about the response time available in a dense forest.

### Two cells still warm at dawn

With the installed shader, two buried cells (5,336 and 5,337) still had one heat band at tick 13,871. Solid terrain cannot pass heat to its neighbors. Without a contributing neighbor, averaging and rounding can return the same band indefinitely. The focused Unity test reproduced this with buried rock and failed against the original shader. The fix takes one band away only when heat would otherwise stick, there is no incoming heat and the receiver is fuel-free solid terrain.

Repeating the start with a rebuilt Mac shader gave the same roll, tree and 13 burning steps. The maximum heat reached zero at 13,460 and stayed zero in the remaining observations including the dawn save. Three units of ash remained at dawn, compared with four in the first run. Timberborn had drawn different winds before the fire (strength 0.027 versus 0.368 at ignition). These starts alone cannot isolate the cause of the ash difference.

### Checking a burning save

A fresh process loaded the rebuilt shader’s ignition save and dispatched the next 431 steps without a second roll. At all 21 readings from ignition through step 20, burning count, first burning cell, peak heat, smoke total and ash total matched. All 82,500 packed values and 82,500 transport words were identical between runs at each of seven paired saves (steps 0, 10, 40, 100, 200, 350 and dawn). This comparison covers the fire field. Native wind differed by step 200 and the two dawns had different child counts (six and five). Both ended with 110 water in inventories. Workers kept moving goods throughout, so the change in inventory is not a firefighting cost.

We rejected a preliminary replay. The observer missed the first step at 3×, and extra directories appeared in the staged installation. The accepted replay used ordinary speed through step 20. The offline audit now checks the archived probe against the exact staged inventory as well as checking the field, dispatch and calendar. The two earlier settlement studies passed that additional check.

Finally, the new build loaded the original shader’s ignition save under the stronger wind. We saw the same 13 burning steps and all four ash units. The 21 live samples differed only in peak heat at steps 19 and 20. The two earlier saves were identical across both fields. At every checkpoint from step 40 through dawn, exactly the two buried cells changed from 4,112 to 4,096. All transport words matched. The ash difference between the two starts disappeared when we used the same burning save. This check does not isolate wind from every other native input.

The incident is evidence for [cooling](https://github.com/Ustice/Timberborn-Wildfire/issues/43) and [drought ignition](https://github.com/Ustice/Timberborn-Wildfire/issues/35). The next gameplay question is whether a crew can interrupt a spreading incident in an operating district before it reaches a workplace. A single dead sapling cannot answer that.

### The pine by the path

[The other incident](../research/grove/pine107.html) starts with another independent copy of that same day-80 settlement. We moved the fire clock to 16,290. At 16,320, roll 3 passed the unchanged drought threshold. The game chose a dead pine at 11,184 from seven eligible dead plants. Its lowest cell held eight fuel units despite the tree having reached only about 22% growth. The birch was at similar growth with two fuel units. Check the species and growth mapping before drawing balance conclusions. Weather, terrain and nearby fuel differed too.

A neighboring pine at 11,134 caught at step 5. The step-40 save contained 88 burning cells. The largest observed count was 194 at step 72. A rendered frame missed step 45, so the recording uses step 46 instead. All 461 dispatches ran. The last observed flame was at step 399. At dawn all heat, smoke and fire were gone, 1,037 ash units remained, and the settlement still counted 16 adults and five children.

The dispatcher recorded five entries into coughing and five recoveries, 91 heat observations, 56 nearby flame contacts and no applied heat actions. These are event counts. The 82 unsupported decisions are an aggregate across actions. The worker speed actuator explicitly returns unsupported for heat. The proximity test is a visual proxy, so making every contact a burn would be premature. Volunteer retreat and carried-goods emergency movement use separate paths. A useful next comparison would trace contact, route choice, retreat and recovery in this settlement with a Fire Bell, against the same burning checkpoint without one.

### A staffed district around the pine

[Compare the first 20 steps](../research/grove/district108.html). On a fresh day-80 copy with the same clock adjustment, native placement accepted a west-facing Fire Bell at (38,15,4). The fixture supplied the finished bell and set Very High priority, skipping its build time and cost. The native keeper arrived at 16,301. The roll at 16,320 selected the same dead pine. Five runs reloaded **one** burning save with the same keeper, field and starting wind. Only the participating workplaces and the tested build varied at launch. Native jobs and weather continued independently.

| Routes | Fire clock | Opted in | Filled / poured / returned | First pour | Peak observed, step | Burning at dawn |
| --- | --- | ---: | --- | ---: | --- | ---: |
| No crew | Default | 0 | 0 / 0 / 0 | — | 219, 66 | 0 |
| Original | Default | 13 | 6 / 0 / 6 | — | 219, 66 | 0 |
| Follow a safe edge | Default | 13 | 7 / 1 / 6 | 117 | 219, 66 | 0 |
| No crew | One third | 0 | 0 / 0 / 0 | — | 211, 76 | 92 |
| Follow a safe edge | One third | 13 | 12 / 9 / 3 | 9 | 222, 72 | 52 |

The first three volunteers originally abandoned pickup at step 10 when the approach became unsafe. Retargeting keeps the bell, intake, deadline and return commitment. The one default-speed pour landed at (41,14,6), after both the peak and a change in wind. The runs do not isolate the routing change as its cause. Every fill reconciled with a pour or a return. No borrowed water remained at dawn. Native production and consumption mean that a tank balance alone cannot measure firefighting.

At one third speed, volunteers poured on steps 9, 11, 19, 22, 28, 31, 33, 41 and 42. At step 10 the root of the original pine held seven fuel, one heat and two water with no flame. At the same speed without volunteers it held six fuel, two heat and no water and was burning. The step-10 wind matched. At step 11 there were two burning cells with volunteers and four without. Both reached 21 at step 17. By step 40 the root was spent in both and wind differed. Dawn came after 144 fire steps instead of 431. Keep default pacing pending better evidence.

The default-speed reroute save recorded damage after ignition on 110 tree, 103 crop and one structure target. The 13 pines were already dead. All 78 oaks and 19 birches retained their identities and had no native death flag at dawn. The lowest three grid cells starting at each tree had zero fuel. Check the difference between damage capacity from log yield and the fuel available to burn before treating a damage record as a death, a harvest loss or a repair bill.

### What comes back after the fire?

The 97 standing trees exposed a mortality bug. The old unit fixture supplied a blueprint on its yield descriptor. Actual settlement formation and restore choose native yields for trees, so the death check fell back to the accounting value of all the logs. An oak could exhaust its three 15-unit cells without reaching 96. Five regression cases failed before the fix. The compiled and restored targets now retain a separate mortality threshold from their validated body definition. Existing damage records keep their units. The fix does not retroactively kill trees on load.

A sixth run used the same staffed ignition save, default speed and 13 participating workplaces. The crew returned all six buckets full. The fire again peaked at 219 cells at step 66. Weather and later spread varied. Wildfire recorded 95 damaged trees, including 13 already-dead pines. Each of the 71 oaks and 11 birches killed by the fire had a native death receipt and changed to dead in the dawn save. Oak damage at death was 12–14, birch damage was one. This measures mortality, not lost logs. The actual partial yield reduction path remains disabled.

The first attempt to open that dawn failed during presentation restore. The 13 dead immature pines had never enabled their cutting yield. The game reloaded saplings while the mod required active stumps. The corrected presentation path recognized all 13 without any new cut or death. For future burns that same condition skips the cut entirely. The successful reload exercised the existing save, so a fresh burn with that last change remains a separate check.

The opening save matched all 82,500 material and transport entries, 1,073 damage records, dead resource identities and saved tree cutting yields. Ten dead trees had different native watering data on load. No full-world identity claim follows. Over the next 461 dispatches the game missed a temperate roll of 52 against 1/64. At the next dawn all 82 trees were still dead. Two other trees acquired a death flag without a fire receipt. Water inventory moved from 115 to 102. One adult entity disappeared. The source already recorded an old-age death with a pending body removal.

### Standing wood across a burning restart

A seventh run exercised fresh burns after the sapling change. [Compare the three hillside views](../research/grove/district108.html#wood). The observer read the native Cuttable yielder on all 566 oaks, birches and pines at ignition and at dawn. The original dead pine received char and its disabled, unremoved yield still offered zero logs. The log census rejected missing owners, duplicates and a synthetic positive amount on a disabled yielder.

The wind and spread varied again. All six filled buckets returned unused. The largest observed count was 245 at step 390. The first dawn still had 197 burning cells. Damage records since ignition covered 260 tree, 142 crop, 18 structure and six stockpile targets. A record need not mean destruction. Of the 173 newly dead trees, all had matching death receipts. Only 34 offered wood initially. One oak went from eight logs to zero, one pine from two to zero. The other 32 retained 116 logs between them. All 139 zero-yield trees stayed at zero. This measures standing native yield. No worker was ordered to cut these trees.

The active fire reloaded with all material and transport entries, 1,073 damage records and the full live cutting state of all 566 trees intact. After 461 further fire steps no flames remained. Fourteen more oaks died from fire, all without available logs. The 173 prior fire deaths remained dead. Among those trees two oaks went from eight logs each to zero and one birch from one to zero. All three acquired the native removed-yield state. No other existing tree changed yield, one new tree had zero logs, and the mod issued no new burned-leftover action. Standing logs on the original 173 fell from 116 to 99. Across the colony the change was 779 to 762.

Lumberjack Flag output inventories gained 16 logs and a staircase construction inventory gained one. No other template and inventory category had a net log change. This is evidence of autonomous salvage at settlement scale. The two inventories do not establish individual delivery paths. A useful follow-up is whether the player can protect wood by placing a water source nearer a working district. Measure live yields and actual stock separately from mortality and fire counts.

### A collection point on the path

[Compare the two basins at step 26 and follow both deliveries](../research/grove/bank109.html). The day-80 volunteers reloaded the same staffed burning checkpoint at the ordinary fire rate. Setup excavated one terrain voxel on a private copy and optionally requested 0.9 clean water from the game. The basin starts dry until native water updates. This tests access during an incident and skips construction and water delivery costs.

The lower pond at (32,27,2) exposed a bad route. A worker fetching from step 5 still had the bank (31,27,3) saved at step 40 and returned empty at step 43. The last reason was actor ineligibility. A bank check at that coordinate identified LargePile.Folktails. A route into a building can pass the navigation check. Excluding buildings with BuildingAccessible prevented that assignment. The new audit rejects the original trial. With or without a finished staircase at (32,29,3) the repaired bell sent nobody to this pond. Six fills returned full in each run.

The next pair moved the basin to (37,20,3) beside the hillside path. We verified identical input saves, keeper, bell, workplaces, initial field and wind. The simulation recorded all 431 steps in each run. These two trials precede the change to shared intake routing.

| Observation | Empty | Filled |
| --- | ---: | ---: |
| First application step | 136 | 29 |
| Fills / applied / returned full | 6 / 1 / 5 | 10 / 5 / 5 |
| Burning cells at step 40 | 40 | 38 |
| Peak cells (step) | 218 (66) | 220 (93) |
| Confirmed tree deaths | 79 | 97 |
| Standing logs on those trees, before → after | 56 → 56 | 122 → 122 |

The same worker filled at the path at step 26 and applied at (34,22,4) on step 29, then filled at the south bank on step 36 and applied at (37,21,4) on step 37. The water column went from 0.8941357 at step 10 to 0.4747884 at step 40. Two native units of 0.2 account for 0.4 of that change. Each receipt links the saved intake to a physically present worker and a committed application. Arrival and commit can occur within a single observation interval. The other three pours were elsewhere.

Packed field differences appeared by step 10 before either crew applied water. Wind matched through the step-40 checkpoint and differed by step 100. Different trees died. No conclusion about total timber saved follows from the different standing yields. To isolate firefighting compare volunteers with protected workplaces on identical wet terrain with the same wind through dawn.

The dry copy also exposed three workers choosing the same river cell (19,18,2) with 0.5683743 available initially, below the 0.6 needed for three buckets. The third went home empty at step 13. Counting other offers and inbound empty trips split the same three workers between that intake and (17,15,2) on replay. They filled at steps 9, 11 and 13. Job start times also differed. The new rule only estimates what is available when choosing a route.

The replay completed 431 steps. Seven buckets filled and all seven returned full. The change solved a wasted trip in the first wave. Reaching a moving fire in time remains open.

### Matched wind and the hidden water intake

The follow-up kept the filled path pond, the 13 workplaces and the same burning input. The private copy delayed the next wind draw until 81.25. The control left the 13 workplaces protected. A second copy enabled volunteers. The rest of the settlement continued to run. We compare fire steps and saved states only. A long wait in the game’s Mods screen before the control loaded rules out a wall-clock comparison.

The first comparison exposed three terrain flags at step 10, exactly at the three volunteer intakes. No applications had occurred. The first flame count difference was at 25, before either pour. The binary owned snapshot identified the native material as `NaturalWaterIntake(Clone)`. Checking for a blueprint name on the block missed it. The regression audit rejects both builds. A new intake now stays in the native entity list with its identity validated, and the game still tracks its water. The fire field omits its passive footprint. A previously saved material binding follows the original capture path to avoid silently changing a restored field.

After the component check the full packed and transport fields matched at step 10. The first difference in burning cell count coincided with a successful delivery at step 29. At step 40 all 82,500 packed words matched again, with four transport differences. At step 100 the one packed difference was at a carrot present in only one save. The control had no intake entities and did not exercise the changed branch.

The responding district filled seven buckets. Five returned full. The same worker delivered at steps 29 and 37 at the two earlier locations. Of 432 matched readings, only step 29 differed in flame count, 19 without volunteers and 18 with them. The totals were 13,776 and 13,775 burning cell-steps including ignition. Both peaked at 218 cells at step 66 and last showed flame at step 334. The same 71 oaks and 11 birches died from fire, with 59 standing logs remaining on 17 trees in each copy. This pair demonstrates the weak effect of two late buckets in this fire. It does not establish a general suppression rate.

### Restarting with intake records

The new district save reloaded with all five native intake locations and ownership records unchanged. Its fire and transport fields, 1,068 damage records and dead resource identities matched the source. The next 461 steps produced no new tree deaths attributed to fire. The same 82 trees stayed dead with 59 standing logs. All standing logs and stock totals were unchanged. A surviving yield is not a guarantee of salvage.

A save from the earlier steady-wind build reloaded under the repaired build with seven existing intake records and all 1,076 damage records unchanged. It also completed 461 more steps with all 82 fire deaths still recorded and 59 standing logs on those trees. The older intake material owners remain as saved. This is compatibility evidence for that checkpoint, not a retroactive fix to the saved terrain.

### Four buckets on the hillside

[Watch the paired districts](../research/grove/hillside111.html). In the same pinned Folktails settlement, the private timing build gave the workers three times as much movement between fire steps. The wind schedule, ignition, fire rules, bell keeper, available workplaces, terrain and fire clock matched. One group kept workplaces protected. Another opted all 13 workplaces into volunteering. Both had the filled path pond. A third group enabled volunteers but left the excavation dry. Neither the clock nor the setup is a player default.

| By the next dawn | Fills / pours / returns | First pour | Peak burning cells | Burning at dawn | New fire deaths among trees |
| --- | --- | --- | --- | --- | --- |
| Protected, filled | 0 / 0 / 0 | — | 218 | 26 | 82 |
| Volunteers, filled | 6 / 4 / 2 | 9 | 3 | 0 | 0 |
| Volunteers, empty | 13 / 11 / 2 | 9 | 220 | 27 | 82 |

The private observer now records changes to packed cells. The audit reconstructs each rendered fire step and checks it against the live burning count and the corresponding saved checkpoints. With the slower clock the game saves step 144 at midnight before rendering it. The terminal reading comes from that file. None of the 144 rendered readings were missing. A worker may already be walking away in the frame that reports a fill or pour. We check the preceding ready position on that same trip when available. Negative controls displaced the ready position and failed both reach checks.

At step 9 a river bucket hit (34,23,4). At 10 pond water reached (34,24,4). At 11 a second river bucket landed at (35,24,4). At 20 a worker returned with pond water and extinguished (35,25,4). All four had been burning on the preceding step, all four stopped on delivery and none burned again. In that order their fuel at dawn was 7, 8, 7 and 7. In the protected district all four reached zero. These are fuel levels in individual cells. The initial pine was already dead. The difference in living trees was the same 71 oaks and 11 birches surviving elsewhere on the hill.

With the pit empty, the first and third targets also received water at steps 9 and 11. At 10 the second pine was still burning. The crew's third pour came at 19. The final outcome is consistent with a short opportunity for containment. The pond also influences nearby soil and the game schedules work independently. The comparison cannot establish the effect of one particular pour in isolation. At the default clock the corresponding filled-pond pair had 82 fire deaths in both districts. Further testing should keep the time to ignition separate from time available to respond, and check other workplaces and both factions before choosing a default.

A second filled-pond volunteer run repeated all four delivery steps and positions. Its 144 summaries matched the first on burning count, maximum heat, smoke, ash and first burning index. All 82 trees again survived. The replay had five fills and one returned bucket, compared with six and two. The sequence of successful applications repeated despite changes in native activity. A matching summary is not an assertion that every field or worker matched. The videos show the first run, pairing each step from 1 to 79 with its counterpart in the other districts.

### The first check after admitting an owner

[Explore the dispatches](../research/grove/nextcheck.html). The previous check could already have staged a new body. Its historical presence list still described the earlier owners. Comparing those inputs between steps triggered another complete rebuild. We now compare fresh presence against the committed owner history, validating live and retired identities in sorted order. The within-step reread stays exact. Independent restores still check the required identities. We also avoid validating current-world eligibility twice on reuse and sorting declarations already in body order.

The diagnostic run covered 711 steps. All 584 reused layouts agreed with independent full staging of the same state, including 145 with local changes. All 174 reused observations matched independent captures. No diagnostic times contribute to this comparison.

Two further launches used the same Mac, pre-mod source, installed shader and ordinary clock. We exported the previous source at `5c81a24d` and compared it with `f8792874`. The observer, native calendar boundaries and game update numbers agreed. The table covers the first badtide day only.

| Measure | Previous | Current |
| --- | ---: | ---: |
| Full rebuilds in 461 checks | 112 | 92 |
| Membership / inventory / harvest / historical presence as first difference | 45 / 32 / 15 / 20 | 46 / 29 / 17 / 0 |
| Reuses immediately following a membership difference | 5 of 45 | 31 of 46 |
| Median dispatch immediately after that difference | 422.59 ms | 244.34 ms |
| Median dispatch overall | 245.81 ms | 243.83 ms |
| 95th percentile | 556.93 ms | 553.18 ms |
| Checks over 500 ms | 35 | 38 |
| Total dispatch time | 139.66 s | 134.61 s |

Nineteen previous presence rebuilds immediately followed a membership difference. The other followed an inventory difference at step 469. These labels capture only the first reason for rebuilding. The changes in other categories and native work preclude attributing the entire time difference to the 20 avoided presence rebuilds. Median planning on reused layouts fell from 24.98 to 16.74 ms. The median combined native observation and reread still took about 115 ms. Long pauses remain.

At opening and both dawns, all 540,672 packed cells and transport words agreed between the timed builds. The two colonies ended with 103 and 102 beavers respectively, both with 1,176 water in inventories. At native update 800 both builds rolled 40, while the eligible dead vegetation count was 39 and 38.

### One ignition clock at two simulation speeds

The private `midgame-paced` run began at zero on another copy of the same colony. All 237 dispatches occurred on the predicted native updates, compared with 711 at ordinary speed. At native update 800, fire steps 160 and 480 both used ordinary ignition time 480. Both sampled 64 of 2,019 sources, rolled 40 at 1/64 and started no fire. The paced run counted 39 eligible dead plants and one wet candidate, against 38 and two. Displacing update 800 by one and changing the logged roll independently both failed the audit.

At the first dawn 20 cells differed in wetness alone. At the second dawn 10 differed in wetness and three in material. Neither checkpoint differed in heat, burning or transport. Ending population was 100 instead of 102. Both had 1,176 inventory water. The runs do not isolate the source of each field difference.

The badtide day took 154 dispatches instead of 461. Total dispatch time fell from 134.61 to 54.55 seconds. Rebuilds took a larger share of the checks (69 of 154 versus 92 of 461). Median dispatch rose from 243.83 to 390.73 ms and the 95th percentile from 553.18 to 571.36 ms. This is one opportunity and one quiet day. The experiment keeps the initial hazard schedule aligned, but neither tests a spreading fire nor establishes a production cadence or a save migration.

### Iron Teeth on a working path

We loaded a disposable copy of an existing 128 × 128 Iron Teeth settlement in Timberborn 1.1.2.9 on macOS. The [observer and save audit](../../scripts/qa/season/README.md#iron-teeth-in-drought) used the experimental slower fire clock, ordinary weather and native jobs. The first attempt stopped at inventory discovery. Three breeding pods each had two berries and two water. The adapter now recognizes their native inventory by reference and leaves processed nutrients and cycle progress to the game.

The next attempts found valid overlaps the resolver had refused. A tank shared space with an overhang. A gear pile shared a cell with a platform. A separate pile of three logs and 20 scrap metal sat on a path. The first working build admitted 2,382 owners. After workers took the logs, the saved pile still supplied two fuel with only 13 scrap remaining. That error survived an independent restart. Comparing two identical runs alone would have missed it.

The corrected rule gives a recovered pile priority over an inert path only while it holds combustible goods. The audit reads the native goods, looks up the saved target identity and checks the packed fuel independently. On the corrected build, both the uninterrupted run and an independent restart left 12 scrap, zero path fuel and three pods each one cycle further along. The first dawn reloaded with the same complete Wildfire snapshot at step 20 plus 0.4. All 154 dispatches through the following dawn occurred at the expected native updates. At step 160 the drought roll was 30 against a threshold of 4 out of 64. No fire started. The second dawn had zero differences across 540,672 packed cells and their transport values. The restart diagnostic compared 117 reused layouts and 51 reused observations against full work. These are correctness checks. Other tests ran concurrently, so timing is unsuitable for performance comparisons.

A subsequent [bare-ground regression test](../../tests/Wildfire.Timberborn.Tests/RecoveredPathTests.cs) reduced two fuel to one before the logs left. A scrap-only pile used to keep that remaining fuel active. The resolver now reveals the baseline, retains the contributor and restores only the archived one fuel if the same pile regains wood. This extension passed the automated suite after the live trials. It still needs its own native case. No fire or Warden response is implied by the quiet-day trials.

### An oak on stacked terrain

On December 13 we moved the fire tick of a private Iron Teeth day 216 dawn copy to 3950. At step 4000 (settlement update 250) the roll was 1 against a threshold of 4 out of 64. The old adapter read 16 from the bottom of the column and rejected every otherwise eligible source. The [corrected adapter](../../src/Wildfire.Timberborn/Ignition/TimberbornNaturalIgnition.cs) looked up the soil at the exact root height. With the identical input, one dead oak at (48,58,16) qualified. Its roots read zero. The production GPU started the fire. No ignition command was issued by the observer.

| Slow clock trial | First flame | Last burning sample | Oak fuel at dawn | Peak total smoke |
|---|---:|---:|---:|---:|
| No station | 4000 | 4103 (still burning) | 5 | 23 |
| Station on the former kohlrabi patch | 4000 | 4007 | 15 | 17 |

Each run dispatched 153 steps. Neither spread beyond the oak. The station started empty. One worker brought a charge by 3963, collected it at 4004 and applied it at 4008. Smoke cleared by 4013. A new unit reached the station at 4019. Restarting at 4010 preserved the returning worker, destination, empty equipment and empty station. The new unit arrived at 4018 on replay. Across the 93 post-restart steps no second application occurred. Both versions finished with one unit in reserve, 376 total inventory water, and identical packed cells and transport. Exact hauling timing is not deterministic.

**Why the first clock comparison failed.** The same site and normal cadence started at 11850. Step 12000 reached the same drought roll on update 250. A pine at (48,50,16) had also become eligible and won selection, outside the 20-tile range from (66,64,16). The Warden did not respond. The pine stopped burning at 12070. All 460 dispatches were observed. Five rendered samples were missed, outside the ignition window. This is not a same-target response comparison.

The pine began at wetness 2 in both copies. At the check it had 1 on the slow clock and 0 at normal speed. [Passive drying](../../src/Wildfire.Timberborn/Mapping/TimberbornFloodContact.cs) tests each cell every 48 fire steps. Cell 268592 had one scheduled check at 3969 versus three at 11889, 11937 and 11985. The private `aligned` build processes three groups of cold fuel per slow step, preserving flood, queued water and handoff exclusions. Production still runs one group per second. [Reproduction commands](../../scripts/qa/season/README.md#stacked-terrain-and-the-warden).


### Matching the pine at ignition

On the same site we compared the normal build to the aligned clock. Both selected the pine on update 250, with two eligible dead trees and eight wet rejections in the sample of 64. All 540,672 packed cells and the transport field matched at ignition. The historical slow build had differed in 16 wetness values. With no Warden in range, the pine burned for 46 slow steps or 70 normal steps, consuming all eight fuel in both. The schedules agree at this check. They still allow different weather, heat and fluid histories between checks.

Moving the station exposed a confound. Removing two oaks for a path changed the registered source count from 212 to 210. The same roll picked a different oak at (47,55,16). We excluded that run from pine comparisons.

A field approach left all trees intact. We replaced one ruin and three kohlrabi with three platforms and six path tiles, plus the nine crops under the completed station. The entrance at (67,56,16) is just inside the 20-tile radius. The original entrance at (66,64,16) is outside. We set the workplace priority to very high and left stocking, worker choice and routes to the game. Each layout matched its own full snapshot of packed cells and transport across clocks at ignition. The layouts have different material fields.

| Station distance | Fire cadence | First spray after ignition | Pine fuel left at dawn | Refilled after ignition |
|---|---|---:|---:|---:|
| 22.8 tiles | normal | none | 0 | already stocked |
| 22.8 tiles | experimental | none | 0 | already stocked |
| 19.9 tiles | normal | 43 steps (about 43 game seconds) | 5 | 93 steps |
| 19.9 tiles | experimental | 12 steps (36 game seconds) | 7 | 27 steps |

Both closer-site trials recorded a single water application on the pine and finished with one charge in the station. The pine was dead before ignition. Neither fire spread. The [paired audit](../../scripts/qa/season/pine.py) uses burn starts and stops from dispatch and the Warden’s own transitions. The normal trial rendered no separate sample at 12042, the last step before the spray. All 460 dispatches were present. The three other missing rendered samples were 11851, 11855 and 12101. All 153 slow dispatches were sampled. [Reproduction commands](../../scripts/qa/season/README.md#stacked-terrain-and-the-warden).

A separate instance of the station fragment ran inside Timberborn, without changing the selected entity. In a repeated slow trial at the original site, the stocked station displayed “On watch. No active fires.” at 3959, “All active fires are outside this station’s range.” at 4001 and the quiet message again at 4047. The fire ended at 4046. Automated selector tests also cover an in-range fire with blocked approaches.

The clocks match the cold-fuel sample on this date. Native wind still differed at ignition in all four runs. Even at the same speed and site the repeated slow trial had a different wind and a different smoke total one step later. The timing and fuel counts describe these runs only. A controlled comparison of fire speed needs matched wind and a larger incident.

### Five oaks and the station reserve

A private Iron Teeth day 216 trial selected five dry oaks beside a path. We delayed the next wind change to day 217.25. The planned burn service reported five exposed tiles with one downwind. The field peaked at eight burning cells. Three extra cells were a layer below the selected trees. We placed an empty station on the nine-crop site with very high job priority. The worker fetched water from the district. [Reproduction instructions](../../scripts/qa/season/README.md#five-oaks-beside-the-path).

A first attempt at stocking five on the slower clock exposed a loop. After an interrupted trip to one oak the Warden made 24 interrupted trips to another without spraying. A subsequent instrumented run caught the walker reporting success with a navigation coordinate a tile short near the forester and the lumberjack flag. A [later replay](#the-entrance-and-the-spray-position) separated the entrance from the worker’s actual position. The worker now ignores a failed position for 16 fire observations. This temporary history is private to that worker and does not survive reload. Range, route, physical arrival, equipment and dispatch checks still apply.

On the revised slower build the Warden sprayed at ages 7, 14, 18, 22 and 35. A save at age 10 preserved three units in the station, one in equipment and the route to the second oak. At reload, the field, transport, station inventory, active trip and fire phase matched. Day progress reopened at 174/768 instead of 175/768. The native game reconstructs an integer tick from its fractional day on load. We observed the one-update difference and did not change the game clock. The replay sprayed each remaining tree once and refilled to five. The final fire went out one fire step later on replay. Both runs ended at fire tick 327 with 372 inventory water. Exact timing and ash differed.

At normal cadence both layouts had 418 water in inventory and matched all 540,672 packed cells, transport and wind at ignition on update 125. The stocked run used the visible native slider. Both recorded 460 dispatches. The renderer skipped five frames in the one-unit run and three in the five-unit run, outside the published samples. All timings below are measured from ignition.

| Target | Spray ages in fire steps | Last flame out | Fuel left on the five oaks | Total ash at dawn |
|---|---|---|---|---:|
| 1 | 17, 52, 92, 136, 176 | 176 | 7, 8, 6, 14, 11 | 46 |
| 5 | 39, 51, 63, 74, 86 | 86 | 12, 12, 6, 8, 11 | 51 |

Each used five units and replenished to its own target. Both finished with 373 inventory water. The one-unit run had one fewer adult at dawn. The last checkpoint records an old-age death. A faster final spray did not guarantee less ash or a better outcome for each tree. [Compare ten matched moments](../research/grove/reserve117.html).

### Replacing a burned platform

The five-charge Iron Teeth grove trial left three exhausted platforms standing. The next dawn, day 217, is the pinned starting point. The test selects the platform at (66, 53, 15), verifies the live panel and invokes its normal action handler by reflection. This checks the player action after selection. It does not simulate pointer events.

Use `bun scripts/qa/season/platform.ts <mode> <parent-trial-name>` with the matching private archive and compute bundle. Each run copies the source and checks its hash. All three complete days ran at ordinary fire cadence with 461 consecutive steps from 983 through 1443. No supplies were authored or beavers assigned by the observer.

| Mode | Parent | Observed result on Mac |
| --- | --- | --- |
| start | Day 217 grove | Old paid body removed. One new unfinished ID at the same orientation. No inventory refund or other entity change. With the mill paused, 0/6 planks at next dawn. |
| reload | start | Same unpaid order and fire state. Resumed the mill. The tank received seven more planks, the overhang ten, the platform none. |
| priority | start | Resumed the mill and set the site's native builder priority to Very High. First plank at step 1114, all six paid and construction complete at 1176. The tank gained seven and the overhang three. Only the replacement regained fuel. |
| finished | priority | Loaded the save from the completion frame. All three cells still had zero fuel. At step 1177 only the paid replacement had one. |
| supported | Day 217 grove | Placed a validated finished path on top before requesting replacement. Native refusal preserved all 2,866 entities and the complete Wildfire snapshot. |

The completed site, identity, Wildfire snapshot and fire phase matched on mid-day reload. Native day progress moved from 323/768 to 322/768. The next native update reached 323/768 and produced the next fire step. The installed game's DayNightCycle stores fractional progress and converts it to an integer on load. The precise source of the one-tick discrepancy is unresolved. Keep strict clock comparisons at dawn and report mid-day drift separately. No timing offset is applied to the mod.

The [public comparison](../research/grove/deck118.html) uses cropped native panels. The normal build has no observer. Folktails single platforms share the template policy and still need a live trial. Partial repair, larger platforms and replacing loaded supports remain outside this test.

### Harvesting the grove's own ash

Day 218 opened with 41 clean ash units on 36 cells. The original burn used the planned burn tool with delayed wind. These follow-up days used unedited copies of the high-priority platform trial at ordinary cadence. Both ran 461 consecutive fire steps. The audit counts dispatches through the dawn save and ignores any development tick during shutdown. Only wait messages from the selected flag explain a blocked route or depleted range. The only new order selected fertile ash at the already working Gatherer Flag at (59, 65, 16).

The control spent the day at zero deliveries after an unsafe route refusal. An unsuccessful route check before launching a walk never deferred the target, leaving it first on every subsequent decision. The new retry delay belongs to the individual worker and covers route rejection, failed launch and failed walks. It lasts through 60 field revisions. Checking the next candidate still requires plant protection, safe navigation, physical arrival, a capacity reservation and a simulator receipt.

The replay removed one unit from (67, 52, 16). A kohlrabi plant was there at dawn, absent during the return and replaced by a different, newly growing plant by deposit. At step 1481 the field held 40 units, one was carried and the flag held none. At 1495 and again at 1904 the field held 40 and the flag held one. The native goods row omits this separate inventory. The Wildfire counter showed 1/20 after delivery.

Use `bun scripts/qa/season/ash.ts <priority-trial>` for that day and `bun scripts/qa/season/ash.ts <harvest-trial> return` for the pinned mid-trip reload. The return replay matched the complete fire state, executor, carrier and reservation and deposited one unit at the same step without a second withdrawal. The old archived control can be checked with `python3 -B scripts/qa/season/ash.py <control-folder> <day-218-save> --blocked`. The [public comparison](../research/grove/deck118.html#ash) stops at storage. Following the same ash to a fertilizer designation and testing tainted deposits are separate work.

### The next planting

Two copies of day 219 continued the Iron Teeth grove after the first ash delivery. Use `bun scripts/qa/season/crop.ts <harvest-trial> mark` and `control`, then `python3 -B scripts/qa/season/crop.py compare <mark-folder> <control-folder>`. Each took 461 consecutive fire steps. The observer places one normal designation through the service at (67, 52, 16) in the marked copy. It does not exercise drag selection. No jobs, resources, plant growth or weather were edited.

The same new kohlrabi started at 29.8609436% growth. A Farmhouse employee picked up the flag's ash at step 1910. At 1920 the order cleared, the satchel emptied and the cell held one clean unit. At dawn, progress was 64.26896% compared with 63.1942749% without the order. Of 92 matching kohlrabi identities with growth progress in both saves, only this plant differed. The transport arrays differed at the marked cell alone. The gatherer collected two more units in both copies. Field plus flag counted 39 + 2 and 38 + 3 respectively.

Use `bun scripts/qa/season/crop.ts <mark-trial> restart` or `cancel` to copy the loaded satchel checkpoint. In the original build a loaded worker ended the interrupted movement, then searched only district inventory. With zero flag stock the order was still pending after 96 fire updates. The revised worker can use their own enabled, unreserved unit against a freshly claimed order. The original intent still expires. Physical arrival, live work, current plant and simulator acceptance remain mandatory. The application finished at 1920 again. The native day clock reloaded one tick earlier and growth was 0.309905231 compared with 0.3099103. Cancelling through the selected panel's handler left the unit in the worker's satchel with no pending order or soil change after 96 steps. No automatic refund is assumed.

[Public day comparison and plant panels](../research/grove/crop120.html). This measures a growth rate benefit, not yield. The contaminated-soil label has automated coverage. This trial only contained clean ash.

### Smoke over five oaks

The day 216 five-charge trial now has a contaminated copy. Only the three contamination bits on each of 15 owned oak blocks differ from the clean start. No initial native soil or water was changed. We held the same wind and advanced the fire clock as in the reserve trial. The polluted input archives for the old and revised shader runs matched byte for byte. The observer submitted the ordinary plan. The Warden acted autonomously.

The old GPU diffusion rule took the larger of smoke pressure and contamination difference. A thin polluted cloud could send smoke to several empty neighbors even at zero wind. Before any water arrived, the first step after ignition read 50 instead of 40 bands. The new rule exchanges pollutant between adjacent clouds without adding smoke. Each face exchanges one eighth of the smaller cloud's amount, with a single rounding step for the retained concentration. Smoke transport still uses the existing discrete model. This does not establish mass conservation.

| Polluted grove | Original shader | Revised shader |
| --- | ---: | ---: |
| Smoke bands at +10 | 243 | 113 |
| Smoke bands at +40 | 16,750 | 75 |
| Map columns containing smoke at +40 | 532 | 28 |
| Highest observed smoke sum | 87,377 | 181 |
| Ash bands at +100 | 20,854 | 45 |
| Ash bands at dawn | 1,418 | 45 |

Each total sums the 0–7 bands across 540,672 cells. Observations can skip frames. The map checkpoints are exact saves. The old and new Mac bundles start with SHA-256 prefixes `37324f50` and `e601e77e`. [Interactive smoke and ash maps](../research/grove/plume121.html) sum the 33 layers over each tile. The comparison shows the combined effects of changing the shader and the colony responding to its output.

On the revised build the clean and contaminated runs agreed on every shared incident reading from ignition at 597 through 615. The first clean spray at 616 changed that. The clean worker sprayed at ages 19, 31, 42, 53 and 65. The polluted worker sprayed at 21, 43, 62 and 141, repeatedly withdrew and left one root with zero fuel. In the earlier clean run the worker tried two interrupted routes before the first spray at age 39. Do not attribute the difference in trip timing solely to contamination.

At +10 both revised saves still matched on all fire cells and smoke and ash amounts. All 20 polluted ash bands carried contamination. Native soil contamination was higher in 46 array entries by more than 0.0001. Eight kohlrabi already showed native contamination damage. At +100 the soil difference reached 115 entries and remained there through dawn. Native water contamination arrays matched exactly at all eight saves. This site does not exercise channel washout.

We compared kohlrabi by persistent ID and position, excluding plants dead in the original input. At +200 there were 94 such plants still present in both copies. All 94 were alive in the clean grove. In the polluted grove 31 had died and every one had native contamination damage at 1.0. By dawn the death counts were 2 and 34 respectively, with the same 31 full contamination readings. The native drought timer on one plant differed by about 0.00000005 on initial reload. By ignition 91 plants had different drought progress. Compare inputs before reload and avoid assigning all later mortality to smoke.

The 30 licensed Unity tests matching smoke, contamination, ash or atmospheric fields passed on Metal, as did the ordinary .NET suite (2,855 passes, 60 shader skips with execution disabled) and 116 script tests. No Windows validation yet. For the next field test, check the warning window before the first irreversible loss, including intermediate contamination levels and what a player can do about it.

### A wind reversal before lighting five oaks

On a fresh import, two lumberjack flags with only clean log stock had been classified as unknown fuel. The revised import changed four material words to storage and preserved the fire and atmospheric fields. Existing owned saves keep their material history. This separate day 216 dawn drew 83% wind strength. With the previous shader (`e601e77e`) the farm-facing burn reached 25,974 smoke bands at +60. The same input archive on `6e0ec032` read 34. The two workers made different trips. In isolation, twelve seven-band puffs in unlit air grew to 276 bands in a single step. Restricting each source to one destination left the expected 72 after decay. This test covers the reproduced wind and checks concentration, not physical mass conservation.

[Compare the warnings, crops and trees](../research/grove/wind122.html). On the revised shader we replayed two private copies, reversing only the two wind components in one. Both held wind through the next dawn, advanced the fire tick to the normal cadence and set the five oak fuel profiles to maximum contamination. Both used the same native assemblies, five-charge station, ignition at 597 and 460 dispatches. The observer paused one step before ignition and confirmed the real dialog. An independent census of living plants in the ten-tile footprint matched both warnings.

| Wind toward | Crops downwind | Trees downwind | Crops with damage at +40 | Confirmed crop deaths at +200 | Tree deaths at +200 | Spray ages through dawn |
| --- | ---: | ---: | ---: | ---: | ---: | --- |
| Farm | 48/48 | 51/107 | 16 | 16/48 | 28/107 | 22, 44, 65 |
| Forest | 0/48 | 68/107 | 0 | 0/46 | 15/107 | 16, 35, 44, 64, 74, 123, 218 |

At +100 the same 16 damaged kohlrabi were alive in the first run. At +200 every observed death in both runs had native contamination progress of 1. Two mature kohlrabi on the forest-facing run were absent at +200. Both died in the farm-facing run, leaving a comparison of 14 versus zero deaths among the 46 shared identities. All 107 trees remained identifiable. The wind warning reports exposure. More trees were downwind in the second trial but fewer died. Response timing, ash deposition, ordinary work and drought can all affect the outcome. The last sampled flame was at +250 and +217 respectively. Both stations were back to five charges and the field was free of flames and smoke at dawn.

### The entrance and the spray position

The two wind trials logged 11 and nine interrupted approaches respectively. Each interruption reported success with a navigation coordinate one tile away from the planned approach. On this game version `Navigator.CurrentAccessOrPosition()` uses an occupied building’s single available access when possible. The native walk can finish on a different tile inside the building footprint.

During a replay of the farm-facing trial, the observer checked physical position, requested approach and access during preparation. At step 625 both physical and requested coordinates were (65.5, 16, 57.5). Navigation reported (64.5, 16, 57.5). At 660 both were (63.5, 16, 56.5) and navigation returned (63.5, 16, 57.5). Both offsets matched the earlier failures. Water was applied on the next step in each case.

The Warden now checks physical position for arrival, preparation and delivery. Native access coordinates remain appropriate for station interactions. No extra reach, retry, inventory grant or new save state. Five sprays at +18, +29, +40, +52 and +64 replaced three at +22, +44 and +65. The first flame-free readings were +64 and +251 respectively. No later sampled flames appeared. Remaining fuel at the five ignition cells was 13, 12, 11, 14 and 12 on replay, compared with 0, 12, 10, 13 and 0 originally. At +200 both had 16 dead kohlrabi and 28 dead trees nearby. This replay tests arrival, not a deterministic time saving across colonies. The wind comparison above retains its original matched pair.

All 62 licensed Unity shader tests passed on Metal. The 2,449 native adapter tests passed again after the Warden correction. The live mod used the same arrival code with an unused reach helper subsequently removed. The observer checks and limitations are in [the trial instructions](../../scripts/qa/season/README.md#reversing-the-wind-in-the-burn-dialog).

### Rechecking the wind guard with Wardens

Two new copies of the day 216 five-oak test on December 13 differed only in wind direction at the start. Both used the same assemblies and compute bundle. Both reviews led to five planned sparks. The wind stayed steady between confirmation and ignition. Across 460 steps in each run, every ash, safety and material plan check passed.

* Toward the farm, 48 of 48 crops and 51 of 107 trees were downwind. The Warden made five applications with no interrupted approaches. The last sampled flame was at +58. At +200 we found 16 dead crops and 28 dead trees.
* Away from the farm, no crops and 68 of 107 trees were downwind. We recorded eight applications and the last sampled flame at +121. At +200 we found 15 dead trees. All 46 crops we could still identify were alive. The two missing identities have unknown outcomes.

Both stations had five charges at dawn. Reversing the wind protected the observed crop in this example even though the second fire lasted longer. This experiment changes the wind **before** review. The [four-pine test](../../scripts/qa/burn/README.md) changes it **after** confirmation.

### A working colony during the first badtide day

[Compare the checks](../research/grove/cost123.html) across two private copies of the same unedited 100-beaver colony. Timberborn 1.1.2.9 on Mac, shader `6e0ec032`, builds `71adfbf2` and `ad676ee7`. Both used the experimental clock with five native updates per fire step. Day 452 began at 351/768 in this sample. The first 83 checks led up to the badtide. The next 154 covered day 453 through dawn on day 454. No interventions. The only ignition opportunity came on native update 800 and rolled 40 against a one-in-64 chance. Neither copy caught fire.

| Period | Build | Checks | Total s | Median ms | p95 ms | Over 500 ms | Full rebuilds | Median full plan ms | Median closure ms |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| All | Before | 237 | 78.49 | 250.94 | 569.92 | 30 | 90 | 185.65 | 24.53 |
| All | After | 237 | 70.32 | 237.39 | 514.08 | 24 | 75 | 157.89 | 12.36 |
| Before badtide | Before | 83 | 25.47 | 239.12 | 559.59 | 9 | 21 | 184.92 | 24.68 |
| Before badtide | After | 83 | 23.69 | 226.38 | 527.61 | 8 | 17 | 162.48 | 12.32 |
| Badtide | Before | 154 | 53.02 | 255.57 | 571.13 | 21 | 69 | 185.88 | 24.48 |
| Badtide | After | 154 | 46.63 | 241.17 | 513.49 | 16 | 58 | 157.44 | 12.41 |

Each row measures the synchronous dispatch in the native profiler. The totals exclude the rest of Timberborn, rendering and follow-up effects. Use [the paired timing check](../../scripts/qa/season/README.md#compare-the-cost-of-two-paced-runs) for the source and shader checks, clock boundaries and histogram bins. This is a single pair on a slower clock. We still need measurements with active fire and normal timing.

All 540,672 packed cells and their atmospheric readings agreed at the opening and both dawns. No cells started burning. At the final dawn there were 94 adults in each copy but seven young in the first and nine in the second. Stored water was 1,179 and 1,177 respectively. The paired runs do not isolate the contribution of each change. Inventory rebuilds fell from 29 to 11. Membership changes accounted for 48 of the remaining 75 full rebuilds. Native capture and reread still took a median 115.33 ms during the badtide.

The closure pass now checks current owners without reconstructing the entire history. Unchanged definitions can reuse material descriptions. Standing crops and trees can refresh their local stock. A harvested tree with a partial pickup can retain its material as long as the same goods remain. Emptying the stack must still detach it.

Separate verification runs compared the closure list to the full history and reused definitions to fresh captures. With the standing plant changes, 151 reused layouts agreed with independent full rebuilds, including 44 with local changes. Three plant updates occurred in the badtide. All 27 reused native projections agreed with full reads. The subsequent partial pickup change was tested separately with projection verification enabled, including a final pickup after some fuel had burned. The timed runs kept independent verification off. The full adapter suite passed 2,457 tests and the scripts passed 117.

Every check over 500 ms in the revised run combined a full rebuild with an increase in `GC.CollectionCount(0)` during lifecycle preparation. The table measures the entire dispatch, including work outside that interval.

| Layout | Collection during preparation | Checks before / after | Median ms before / after | Over 500 ms before / after |
| --- | --- | ---: | ---: | ---: |
| Rebuilt | No | 61 / 51 | 406.51 / 374.20 | 1 / 0 |
| Rebuilt | Yes | 29 / 24 | 567.88 / 513.89 | 29 / 24 |
| Reused | No | 138 / 148 | 238.28 / 226.01 | 0 / 0 |
| Reused | Yes | 9 / 14 | 390.41 / 371.35 | 0 / 0 |

The revised run still had 38 checks with a collection, the same count as the baseline. This identifies a useful place to measure allocation volume next. It cannot tell us which code triggered a collection or how long collection itself took.

### A second fire during a Warden delivery

[Follow the three oaks and both station inventories](../research/grove/second124.html). On Timberborn 1.1.2.9 for Mac, the same clean day 216 dawn (`STOCK_DAWN`) and private shader `6e0ec032` ran with ordinary fire timing and fixed wind. The observer prepared the same empty station, selected its target on the native slider, and accepted two planned burns at steps 597 and 637. Timberborn chose the worker, source, paths and assignments. The first two oaks stopped burning before the next three ignited. Both copies dispatched all 460 steps through dawn.

| Reserve target | First fire out after | Stored at second ignition | Incoming | Second fire sprays at | Stored at last spray | Next dawn |
| ---: | ---: | ---: | ---: | --- | ---: | ---: |
| 2 | 32 | 0 | 2 | +23, +34, +85 | 1 | 2 |
| 5 | 27 | 3 | 2 | +17, +28, +40 | 2 | 5 |

The first ignition matched across all 540,672 packed cells and their transport readings. At the second, one packed word and one transport reading differed. The two-unit Warden ran dry after the second spray, returned with unused water on an unsafe approach, then tried again. Each of the ten spray receipts across both trials coincided with its target changing from burning to out. The comparison follows the three root cells in the live trace. The five-unit trial missed the rendered sample at +61, after all three were out. These are two workdays with different worker schedules. The observed times do not establish a general speedup.

**A delivery across a restart.** The two-unit save at 637 had no serialized inventory for the empty station. Its assigned worker held two matching reservations for Water, one for source stock and one for station capacity. The earlier status flag was set only at job assignment. The panel now derives that job from the worker’s native reservation and counts incoming water separately from stock. It checks the station radius without planning a route. After reloading we saw the correct warning and both units incoming in the selected building panel. The worker applied three sprays, the last at +94. The station returned to two units with no pending delivery. At dawn both copies held 372 water. Every atmospheric reading agreed. One packed cell (269121) had 11 fuel remaining after reload and 10 in the uninterrupted run.

**Why keep the immediate refill?** An experimental Warden waited one settlement hour after a spray before leaving for more water if any unreserved water remained. In the first replay the last spray on the first fire landed only two steps before the second ignition. The Warden was still returning, so that trial could not test the wait. In a second replay we matched the 13-step gap observed with the five-unit target. The first fire ended at 628, the station showed watch duty at 633 and the second burn began at 641. The Warden had three units and no incoming delivery. Sprays landed at +15, +27 and +40. The earlier first spray did not change the last one. The tank was then empty, compared with two units remaining under immediate refill. Both reached five by dawn. Other worker choices and the first fire differed. Keep the simpler immediate refill for now. The experimental behavior and its observer are preserved at `e4a838c2` and removed from the gameplay build at `dff942d`.

The final build passed 2,458 native adapter tests, 117 script tests and typechecking. The [trial instructions](../../scripts/qa/season/README.md#two-fires-in-one-workday) describe the scope of the independent checks. This covers one day of repeated Iron Teeth demand. Folktails recovery between calls, sustained water scarcity and season-long demand remain open.

### When the bell rings twice

[Compare three replays on the hillside](../research/grove/bell125.html). Each started at the same drought ignition on Timberborn 1.1.2.9 for Mac with 21 beavers, 13 participating workplaces, a private path pond, a steady wind, the experimental one-third fire clock and compute bundle `6e0ec032`. A planned burn on a different dead pine tested a second call. The timings are elapsed fire steps since the first pine ignited. The workers used native schedules throughout.

All three first fires went out at step 20 after pours at 9, 10, 11 and 20. Four volunteers shared the three places on the crew. Two worked at the district center, one at the farmhouse and one at the pump. In a separate single-fire run two unused buckets went back to storage by step 25. At 40 all four had resumed native workplace behavior with their original employers. This included waiting inside. It establishes handoff, not production.

| Second call | Water held at ignition | Trips started | Pours | Trees killed by dawn |
| --- | ---: | ---: | ---: | ---: |
| Step 22 | 116/120 | 6 | 5 | 82 |
| Step 60 | 120/120 | 0 | 0 | 75 |
| Step 22 with extra demand at 40 | 116/120 | 18 | 12 | 82 |

The counts of trips and pours exclude the first fire. All three second fires were still burning at dawn. The late fire had 38 fewer steps to spread. All four volunteers were back in their workplaces at that ignition. The keeper reported no return storage. A shore pickup needs a safe destination for an unused bucket, even if the colony has abundant water.

In the extra demand copy the observer spent ten unreserved units per tank once at step 40. Stock fell from 120 to 80. In the other early run the tanks held 119 at that checkpoint. The fields matched at load. One packed fire cell already differed at the second ignition. Just before the intervention, 10 fire cells and four transport cells differed. More trips reached the fire, yet the same 71 oaks and 11 birches died in both early runs. Five fire cells differed at dawn and the transport fields matched. This comparison does not isolate the effect of capacity on tree survival. A useful next test would change the timing or placement of the first pours while holding the water budget fixed.

The [replay checks](../../scripts/qa/season/README.md#when-the-bell-rings-twice) validate worker ownership, saved assignments, pickup and return accounting, native deaths and all 144 observed fire steps. The first responsive panel exposed a stale alarm at the last pour. Gating it on the field revision cleared the alarm but briefly lost the warning at every new revision. The bell now checks its last in-range target directly while all three volunteers return.

**Where the water landed.** The final panel replay showed a steady warning from step 11 until one volunteer became free at 14. The crew was still on its way back when fire cleared at 20. No alarm appeared then. The second call correctly raised the warning at 22. The illustrated frame in the study comes from the earlier panel replay at 23. The panel replays are separate from the three comparison runs. Native job timing varied.

In the extra demand run, nine of the twelve second-fire pours reached tile (33,25), across heights 4 and 5. Two pours left a flame visible on the delivery step. For five pours the same cell was burning again one step later. For another five it took two steps. In the ordinary early run one of five remained lit and the other four relit after one step. These are field observations. They cannot distinguish residual heat from heat transferred by neighboring cells. Test the same number of buckets on separate threatened tiles before changing how much heat one bucket removes.

### Evaporation and the first bucket

[Move the first pour](../research/grove/cooling126.html). We copied the second ignition in the extra-demand trial above and ran 14 schedules on each of two GPU builds. No worker, time-of-day or terrain update accompanied the isolated steps. The original Mac shader (`6e0ec032`) reproduced the original twelve deliveries. At all 122 frames every heat, flame and fuel reading agreed with the live trace. The only packed differences were moisture on 285 cold sites. None had heat or fire anywhere in the 28 replays. Transport and native consequences were outside this check. The [replay tool](../../scripts/qa/season/README.md#isolated-bucket-timing-and-placement) uses cloned compute shaders and independent GPU buffers.

In the original build changing only the destinations of twelve applications from three to six or twelve horizontal tiles gave peak burning cell counts of 221, 221 and 216 respectively. The final count was 44 in each case, the same as a replay without water. Even an unrestricted choice of burning cells with this heuristic failed to contain the fire. This does not rule out other targeting policies.

The first pine had been wet when the second one ignited. Its last wetness band evaporated at step three and the first pine was burning again on that very step. We reproduced immediate ignition with a damp tile surrounded by heat at the dry ignition threshold. The new shader (`0f817b24`) takes one heat band per evaporated moisture band and no longer reinstates the dry sustaining heat floor after a flame has gone out. Intense surrounding heat can still overpower a full dose.

For a single full bucket aimed at the second pine on one of steps 1–10, the old model stayed clear through step 121 only at steps 1–2. The new model stayed clear at 1–6. Twelve redirected applications at the recorded times still failed. In the revised recorded schedule three destinations had already gone out, so only nine applications occurred. Use the single-pour trials to compare timing with a fixed budget.

A separate native settlement run used the new bundle from the start of the first fire and the same private tank intervention. Volunteers put out the first fire at step 20. All three places were still occupied by returning volunteers when the second pine lit at 22. This time the tank debit took stock from 118 to 78 at 40. The second response started pouring nine steps after ignition and made 15 applications. The fire peaked at 219 burning cells and was still active at dawn. We confirmed 71 oak and 11 birch deaths. The change helps early intervention on this hill. It has yet to show a survival benefit in this live comparison.

### A warning before the next call

The late call now checks readiness while the keeper is on watch. At step 27 the selected bell reported a lack of storage. It returned to its normal watch message at 36 and warned again at 37. The copies saved at 40 and 60 each contained 120 water in four small tanks. The alarm switched to the emergency message at 60. No new trip started. This warning tests available capacity in the district. It makes no promise about the safety of the route to any tank.

The new [watch audit](../../scripts/qa/season/recall.py) rejects the old late run for missing advance warning and confirms the 33-step lead in the new one. At dawn, 64 trees had died in the new late run. There were still 195 burning cells one step earlier. The earlier late trial on the previous shader had 75 confirmed deaths at dawn. The observation stops too early to count any of that difference as trees saved.

Validation on the Mac covered 63 licensed Unity shader tests (including evaporation, isolated suppression and overwhelming heat), 413 portable Core tests, 2,460 Timberborn adapter tests, 117 script tests and TypeScript checking. Two fresh settlement runs on the new compute bundle covered both recall intervals. The late trial included the new preparation warning. The first comparison run predates that panel change.

### Where the nine steps went

The intake audit now matches each worker’s departure, first observed loaded bucket and successful pour on the same trip. We reran it on eight completed district trials. In all five early second calls the first successful volunteer used the small pond at (37,20,3). In the live evaporation run, the pine lit at 22, that volunteer left at 23, filled at 30 and poured at 31. Seven of the nine observed intervals elapsed between departure and pickup. That includes any wait at the bank. It does not measure walking speed in isolation.

Another volunteer who left at 25 already had a river bucket at 27 but poured at 33. Optimizing the pickup in isolation would have picked the slower delivery. On this hill a useful next experiment is to change where a participating workplace can reach the uphill path, preserving the same water budget. Compare complete delivery times and what survives.

## Flames, smoke and update spacing

On December 13 the Iron Teeth day 216 tainted burn exposed a failure in the worker response. At step 597 a single adult sampled toxic smoke beside a flame. An unsupported heat decision had discarded the smoke dose. With the fallback the dose was 2, then 4, 6 and 8 at three-step intervals. The [private check](../../scripts/qa/season/breathing.py) read back the native worker multiplier immediately after each write, 0.6, 0.6 and 0.3 against a 1.2 baseline. These readings do not measure sustained productivity. There was one choking cleanup and the same resident had zero dose at dawn. Proximity alone does not establish a burn injury. Five Warden sprays reached the grove. The last sampled flame was at age 63 in both the projection comparison and the separate timing run.

Eight archived runs of this encounter each sent four generic danger notices from steps 597 to 609. Replaying their saved exposure at 597 and 607 with the new Mac player assemblies produced one smoke warning in each case. The replay held the sampled air constant between checkpoints, used the recorded fire locations and simulated successful speed changes. The original fire stayed on screen through the cough at 600. Choking at 606 directed the camera action to the worker’s position. Refreshes at 603 and 609 were silent.

The editor checked camera movement separately with UI Toolkit clicks. The next traced `tainted-standard` settlement run checks the actual game’s warning sequence and focus binding via [breathing.py](../../scripts/qa/season/breathing.py) with `--warnings`. The eight old traces fail that check. Run without this flag to audit historical speed records alone.

The timing run included the revised Mac effects bundle. The Unity GPU probe checked capped exponential rise and decay and equivalent rise over two 60 Hz frames and one 30 Hz frame. We inspected gameplay captures. A still image cannot prove perceptual smoothness.

| Game update | Count | Median interval | Wildfire dispatch | Read and recheck |
|---|---:|---:|---:|---:|
| Between fire steps | 6,522 | 16.67 ms | — | — |
| One step without flames | 388 | 123.87 ms | 86.25 ms | 40.12 ms |
| One step with flames | 64 | 127.95 ms | 93.17 ms | 40.10 ms |

These are medians of individual intervals excluding observer capture requests and multi-step updates. Instrumentation, the observer and overlapping local tests add load. This shows the association with fire steps, not the exact cost in a player build. Measure a quiet repeat before comparing improvements. Staggering check preparation is promising, provided a change between preparation and application invalidates obsolete work.

On the accelerated farm day the revised plant checks and material reuse matched five saved fields across 4,725 active cells after 461 steps with 13 new plants. Wildfire ran faster in 22 of 23 matched isolated rebuilds (median saving 12.48 ms), but only 180 of 397 routine pairs (median 0.36 ms slower). Intervals of 200 ms or longer went from 21/460 to 18/459 and the maximum increased from 333 to 399 ms. Median net process heap growth during single rebuilds without observed collection or capture fell from 40,852 KiB (25 observations) to 31,404 KiB (27 observations). This includes other threads and is not an allocation count.

## Burned pines and the first sound trial

On December 14 we replayed the four-pine Folktails burn on the Mac. A mature pine became a stump at step 51 while an upper cell burned for another step. Correcting stumps alone left a floating flame at step 58. That tree had grown to 21.9% and the game showed a short dead sapling. [Compare the two captures](../research/grove/canopy145.html). The presentation now grounds upper flames belonging to these short trees. At step 120 each replay had four dead pines, 65 ash and no burning cells.

The first tree death took 1,146 ms in the control and 1,164 ms with only the stump adjustment. A GPU texture pass replaced CPU readback and noise evaluation, and already charred textures no longer receive a second bake. The first death then took 267 ms. These are individual instrumented dispatches including other work on that step. The second measured dispatch fell from 338 to 157 ms. Check cold texture creation separately from ongoing fire cadence.

On the accelerated farm, reusing plant component identities while rereading variable facts saved a median 3.22 ms of Wildfire work across 402 matched routine steps. Spreading the static material comparison over intervening frames saved another 1.45 ms across 406 matched routine steps. The latter comparison gave mixed results for playability. Median intervals containing steps rose from 116.86 to 124.15 ms and intervals of at least 200 ms rose from 9/461 to 13/460. The four packed fields matched. Two new plant identifiers differed but mapped to the same species and plots. Keep comparing the live registry and finish unchecked cells at dispatch.

On the Iron Teeth day 216 replay, five contaminated oaks triggered one nearby fire loop. The Environment mixer received ten cough starts and five spray starts, one for each discharge. The fire loop stopped and the tracked adult cleared exposure by dawn. These traces verify scheduling, not audibility or mix. At the median, the game interval was 16.67 ms between steps, 111.89 ms with one step without flames, and 117.53 ms with one step with flames. Six of 456 intervals containing steps took at least 200 ms. No local test suite overlapped the playtest. The observer and diagnostic checks still cost time. The recurring hitch remains open.

## Layered fire sound

On December 15 we used the extracted Mac kit `32869995e07c` to replay 1,322 recorded fields from three earlier trials. The [listener](../../src/Wildfire.Timberborn/Audio/FireAmbience.cs) updates a sparse list of fuel that is still burning. At each observed step its nearest cell and combined strength agreed with rebuilding from the whole field, allowing for float rounding. All 18 saved checkpoints matched the recorded cells. The grove trace omitted steps 524, 638 and 698. Only 638 fell during the fire. The offline preview held the previous observation there.

| Recorded fire | Observations with nearby flames | Wind | Peak roar gain |
| --- | ---: | ---: | ---: |
| Protected pine | 13 | 0.28 | 0 |
| Five oaks with a Warden | 49 | 0.83 | 0.32 |
| Unprotected pine spreading into forest | 364 | 0.28 | 0.76 |

The listener stayed beside the first flames. Each offline mix rose from silence once and returned to silence once. We used the recorded wind at ignition and added the five spray sounds at their recorded commitment steps in the oak review. Playback speed varied between scenarios. A warmed .NET pass through all three traces 50 times allocated zero bytes on the measuring thread for updates and listening. This excludes reading the archive, clip generation and Unity. The editor [audio bench](../../scripts/qa/native/AudioBench.cs) verified all five clip buffers across a wrap, distance settings and silent startup.

Still listen in Timberborn with normal colony sounds. Follow a single tree into a larger fire and back during suppression. Check that camera movement, a pause and speed changes preserve the loops, the Environment slider affects all five sources, and zooming out or leaving the area silences them. Check simultaneous spray and coughing for clipping. The earlier live trial used the single loop.

## When the field is stationary

On December 14 we tested the [stationary field check](../../src/Wildfire.Core/FireSimRest.cs) on the Mac. A zero delta count is insufficient evidence. Ash may still fall and smoke may still move. A separate diagnostic run at `11b9c6f5` forced the actual shader for all 460 steps in the five-oak trial. All 295 stationary predictions agreed with the five resulting planes, material history, pending changes, tick and empty deltas. All 359 shorter native checks in this run also passed independent revalidation. This run preceded the optimization that retains a previous empty material decision. Use the diagnostic run for correctness only.

The untreated farm replay compared the previous split-check build to GPU rest at `7d602fad`, then to the shorter native check at `26874196`. These runs used the same farm dawn and archived farm shader. Both new versions let 428 of 461 steps rest. All 4,725 occupied cells matched including the types and plots of 13 new plants. Two new target numbers differed, and cell, transport, companion and slot words agreed. Median game intervals containing one or more steps fell from 124.15 to 91.20 to 74.44 ms. The 95th percentile went from 174.96 to 179.65 to 177.30 ms. Rebuilds still dominate the slow end.

The [oak comparison](../research/grove/rest146.html) uses the same day 216 Iron Teeth dawn, compute bundle and effects bundle at `602c7a75` and `133fb9f1`. Each row excludes save and screenshot requests and updates containing multiple steps. The two runs used independent native worker schedules.

| Game interval | Earlier count | Earlier median ms | Latest count | Latest median ms |
| --- | ---: | ---: | ---: | ---: |
| Between steps | 6,750 | 16.67 | 7,760 | 16.67 |
| One step without flames | 393 | 111.89 | 390 | 67.56 |
| One step with flames | 61 | 117.53 | 62 | 110.44 |
| Any single step | 454 | 112.01 | 452 | 72.37 |

In the latest run, 299 steps rested and 161 dispatched the shader. 280 decisions reused an empty material plan. All 67 observed steps with flames, heat or smoke used the shader. Flames ended after step 660, smoke remained at 664 and the first subsequent resting step was 666. Wardens sprayed five times. The worker cleared exposure by dawn. Final ash differed by one unit (29 versus 30). Of 452 single-step updates, 144 reached 100 ms, down from 451 of 454. The slowest single-step update lasted 351.54 ms. Sixteen single-step updates in each run rebuilt the material layout, with respective median game intervals of 167.22 and 166.39 ms.

### 100-beaver Folktails settlement at normal cadence

Build `96d8c657` used the same Mac compute bundle as the oak check. The colony started with 92 adults and eight children. The observer accelerated play and slowed at day boundaries. Fire time followed the ordinary native clock. The badtide started on day 453. Fire step 480 made the scheduled check on native update 800 and no ignition occurred. Day 454 opened with 95 adults, nine children and 1,176 stored water. The observer reported changes in cell wetness on 128 steps.

Of 711 fire steps, 498 rested and 213 ran the shader. 365 reused an empty material decision. The median interval between game updates was 16.66 ms between steps and 150.63 ms with exactly one step. Of 710 intervals with at least one step, 133 reached 200 ms. Only 48 of those included a recorded collection. Performance remains a release blocker.

The material layout stayed the same on 619 steps. Of those, 438 still needed a fresh native projection. On 358 of those 438, just one to three body records had to be rebuilt. The median native capture plus verification in that group of 438 was 91.15 ms. The 158 matched plans that qualified for shorter checks took 39.93 ms for capture plus verification. The groups contain different work. Next compare a local refresh of small stock or yield changes to the full read. Keep the full path for changed membership, roles, placement or harvest state and check against fresh captures before trusting it.

### Refreshed native readings on the day 452 Folktails copy

Build `24945b17` ran the full diagnostic path for 711 steps. All 558 reused projections matched full captures, including 381 steps with 863 individual replacements and a maximum of eight replacements in one step. The verification build checked all native facts again at the end of each plan. All 498 predictions of a stationary field held when the shader ran. The other 213 steps ran the same shader. The three saves contained 92 adults and eight children, 92 and nine, then 94 and nine. This run measures correctness. It includes the extra comparisons and is unsuitable for timing.

With the normal shader path, build `dcce67ae` refreshed 821 records over 367 steps. Of 616 steps with the same layout, 61 needed a new native projection, down from 438 of 619. The median update containing a single fire step fell from 150.63 to 110.62 ms (709 and 707 samples). Its p95 fell from 293.42 to 275.32 ms. The maximum rose from 467.75 to 482.12 ms. Among all updates with fire steps, 115 of 709 still reached 200 ms, down from 133 of 710. Of those 115, 83 showed no garbage collection. The 95 rebuilds in the new run had a median dispatch of 235.04 ms.

The same three calendar checkpoints matched the previous build on all 540,672 fire cells and air fields. The colony ended with 100 beavers and 1,178 stored water instead of 104 and 1,176. Rest applied on 491 steps instead of 498. These are two playthroughs of the same save with differing native work, so timings are indicative.

### Smoke-only demolition on the Folktails hillside

Build `dcce67ae` used two adjacent finished dynamites and an air sensor on the pinned day 79 Diorama copy. We triggered only the right-hand charge. Timberborn triggered the other. Two confirmed demolitions registered two inputs. The first puff appeared after the first native deletion. The instrument sampled the common atmosphere with a threshold above zero.

| Fire step | Charges remaining | Airborne smoke levels | Sensor |
| --- | ---: | --- | ---: |
| 1 | 2 | Clear | 0 |
| 2 | 1 | Clear | 0 |
| 3 | 1 | 2 | 0 |
| 4 | 0 | 2 and 1 | 2 |
| 5 | 0 | 1 | 2 |
| 6–10 | 0 | Clear | 0 |

Reloading step 3 kept one charge pending. The second run registered only one new input. Each of the seven subsequent shared checkpoints matched all 82,500 packed fire cells and air fields, remaining charge count and smoke reading. The second run stayed clear through step 13. Neither run showed heat, flame, ash or contamination. The sensor reading is sampled independently of the save. The trial covers the native chain in this wind and terrain. Denser overlapping clouds, other depths, unstable cores and burning Explosives inventory need separate checks.

### Factory inventory and worker cleanup

Run `bun scripts/qa/season/factory.ts QA-Wildfire-<archived-midgame-trial>` with the original pinned day 452 copy and the same compute bundle. The probe requests one ignition in an existing Folktails factory. It adds no stock or smoke. The settlement starts with two factories holding five Explosives each and a third without Explosives.

The first run stopped at step 2. A native blast called worker cleanup while the inventory transaction was still delivering a loss. The guard correctly rejected the nested operation and refused an exception save. We moved native blasts after the inventory transaction and structure synchronization, still inside save exclusion. A failed effect must invalidate that dispatch.

A fresh replay with deferred delivery completed 48 steps and saved six checkpoints. Two factories disappeared. The two stocks of five were absent by step 6. The log recorded ten groups of changes from stored Explosives. Peak smoke measured 6 at steps 3 and 6, 5 at step 12, 1 at step 24 and zero at step 48. No cells burned at steps 24 or 48. The second run retained 100 beavers, so it establishes a successful factory sequence without proving the same worker death occurred. The automated test exercises the nested cleanup boundary directly. Still check a native death during a blast, a warehouse rather than a factory, reservations, and a restart between losses. Check how the game handles the concentration of several losses in one update.

### Factory restart under a changing forecast

Use the archived day 452 trial with `factory.ts <midgame-trial> start`, then `factory.ts <factory-trial> resume`. Repeat with `hold` and `hold-resume` for the control. The latter pair delays the native wind draw from day 452.5132 to 452.75 on a temporary copy. It leaves fire inputs and the original settlement untouched.

We reloaded at step 3 after two of the ten inventory effects. The other eight registered once in both continuations. The restored fire phase, air and fire fields matched on load. Both continuations showed the earlier mid-day offset of one native clock tick. At step 12 one cell 48 columns from the ignition differed. The saved dead oak at (82,42,5) went from six logs at step 6 to empty by step 12 in both saves. Only the uninterrupted fire field still showed material there at 12. It matched again at 24.

The two normal runs both reached step 48 without smoke or flames. Wind strength had changed to 0.567 without reload and 0.194 after reload. The first field was cold. The second still had 218 warm cells, with a maximum heat of 3. The held pair had the same 196 warm cells and peak heat 2. Every sampled heat, flame and transport value agreed under held wind. The comparison checks all transported material, exact restoration, every burning cell and all heat when the wind agrees. It reports differing material cells outside the incident separately. This does not establish indefinite cooling or deterministic host weather.

### Unstable core on the same hillside

Run `WildfireVerifyProjection=true WildfireIncidentFilm=true bun scripts/qa/season/core.ts QA-Wildfire-<Diorama-trial>` with a rebuilt effects bundle. Use the original day 79 archive from the demolition trial. A temporary copy gets one native UnstableCore on the bare shelf. The observer activates it after sample 1. Repeat with the new trial ID and a trailing `resume` to reload sample 2 during excavation. This is a native activation test on a prepared map. It does not establish how often a natural fire reaches a core.

The first attempt reached soil records for ledges that no longer existed. On reload the game also counted a zeroed water slot. Read the live voxels, omit only soil without the matching exposed face and read the columns again on every step. Ignore a water slot only if its bounds, depth, overflow and contamination are all zero. The independent packed terrain audit still checks every voxel.

In the filmed pair the renderer received four cells together once. Excavation removed 19 voxels by step 2 and 82 total by step 3. Heat peaked at 3 and smoke at 6 in the saved readings. Neither remained at step 8. No cell reported sustained fire. The terrain and all 82,500 cell and air pairs matched at every shared checkpoint from 2 through 10. Reload registered no new flash or core input. Both launches passed ten verified dispatches each. The optimized path reused eight layouts in the first and nine in the second.

An earlier pair diverged at step 4. Only the uninterrupted copy sprouted an oak at (14,31,4), which changed three material cells. All heat and air readings matched. Keep the field comparison strict and inspect any difference against the native entities. This test does not establish deterministic plant growth.

The construction control still produced exactly two smoke inputs, no heat, fire, contamination or ash. The adjacent sensor read 2 at steps 4 and 5 and zero at step 6.

### Update intervals during an active factory fire

Short trials now flush the private frame recorder on exit. With `WildfireFrameTrace=true WildfireStageTrace=true` run `factory.ts` in start mode. Use `python3 -B scripts/qa/season/frames.py <trial> 0 48`. The final save occurs after the last observed update. Keep each preceding save interval separate.

On the day 452 settlement, 1,839 ordinary updates without a fire step took a median 16.66 ms. The 48 single-step intervals took 195.01 ms at the median and 317.01 ms at p95. Of the 18 lasting at least 200 ms, only one recorded a collection. The six save intervals were excluded. These are instrumented timings during a factory incident, separate from the longer quiet settlement comparison.

All 15 layout rebuilds spent over 200 ms in Wildfire dispatch. The 33 other steps stayed under 200 ms in dispatch. Without a collection, the median capture and validation reread alone took 68.94 and 42.56 ms during rebuilds, compared with 42.18 and 40.45 ms when the layout was reused. Inspect the second native read and the full layout rebuild before tuning GPU work. Preserve the independent verification path.

### Reading the settlement once during planning

The short validation path is restricted to the sealed compute simulator and the game's registry-backed liveness adapter under a synchronous dispatch capture. A matched stock update and an unsubmitted material handoff are still plans. Neither can execute a native delivery in that scope. Changing the member list now keeps matches from the current read, verifies every block identity and exclusion, and checks new body facts again. Both paths recheck all terrain voxels, the entity list and the settled tick. A first read, a save, an unfamiliar adapter or incomplete evidence still uses the full validation path. Verification builds execute the independent final read as well.

The new registration path calculates damage capacity from the catalog once per matching accounting profile within a rebuild. Check name collisions with different resource amounts, active tree mortality, current placements, and independent damage. Fractional inventory balances are checked against the live ledger and catalog before borrowing history. Natural deliveries still invalidate cached progress. The first footprint shortcut incorrectly rejected an extra slot after harvest. A tree and its remaining wood share the ground coordinate, so a count or order mismatch now falls back to set comparison.

On the Mac, the two day 452 factory trials with the next wind change delayed until 452.75 matched every cell and transport word at steps 0, 1, 3, 6, 12, 24 and 48. Median Wildfire dispatch fell from 145.96 to 122.96 ms, with the 95th percentile falling from 263.95 to 219.19 ms. The newer run recorded 48 game intervals containing a step, including 16 of at least 200 ms. Earlier held-wind trials lacked the frame recorder output, so only the time inside dispatch can be compared directly.

The separate 711-step trial ran the same 100-beaver colony at triple speed into a badtide. Median single-step game intervals fell from 110.62 to 100.85 ms and p95 fell from 275.32 to 217.97 ms. Of 709 updates with fire work, 99 took at least 200 ms, down from 115. Between steps the median stayed at 16.66 ms. Heat, fire, moisture and air matched at all three dawns. Four material cells differed near wheat and pine at the last dawn. Do not assume full settlement determinism.

### Following a factory fire after the wind turns

The normal forecast can leave the incident active at step 48. Keep the original extinction check strict. One verification run passed all 48 independent checks but failed that expectation. At step 24 the field had no flames and 328 warm cells. At step 48 three cells were burning again after a strong westward wind change.

For this specific outcome use `WildfireStageTrace=true bun scripts/qa/season/factory.ts <archived-start-trial> follow` with projection verification off. Add `WildfireIncidentFilm=true` for private camera samples. The observer restores step 48 with no new ignition, checks the opening cells and air against the source, then saves 54, 60, 72 and 96. The inventory check needs the trace build to distinguish Fireworks from Explosives, which share a heat source tag.

Both continuations had 3, 7, 50 and 46 burning cells at those four checkpoints. In the filmed trial the last factory held 50 Fireworks at 60. At 72 it was gone, with 45 Fireworks in piles and five consumed. At 96 there were 37 in piles, five on a beaver and eight consumed. One capacity reservation covered that same cargo. The warehouse held 1,200 throughout. All eight blast records were Fireworks, on steps 61 through 79. The incident was still active when observation ended.

### Timing across ownership, harvest and inventory changes

Use the day 452 factory control with the wind held. Compare archived runs with `python3 -B scripts/qa/season/owned_grid.py <old> <new>` and run the frame report for each trial. Compare clock, forecast, packed cells, air, companion material, slot IDs and queued inputs directly. Numeric target IDs belong to a single save. Check their pairing across every cell, preserve the identities in the original town and only allow newly created oak, wheat or salvage owners to differ by identity. Their kind, position and inventory must match. This check does not compare every field of the native save.

On the Mac the builds through 168beee8, 36a09db2 and c6adba4c took 150.85, 136.31 and 129.64 ms respectively at the median for 48 single-step factory intervals. The 95th percentiles were 251.08, 218.22 and 213.70 ms. Counts at or above 200 ms were 16, 11 and 5. All three had 15 rebuilds. The first and last matched the physical and queued inputs at all seven checkpoints. At step 48, 14 cells had different target numbers. Fourteen salvage piles, three oaks and one wheat plant had new IDs but equivalent placement and stock. The separate verification run performed 48 full audits, including 23 with mixed membership.

The membership check now recognizes an unchanged owner list even when a new material layout is needed. It checks native presence, including absences, and rejects a substituted identity on the reuse path. During guarded native dispatch only, a freshly staged consumer can validate the same immutable accounting history again without constructing a second serialized copy. A new history still requires association validation. The trace now separates handoff planning from that final check. The frame report distinguishes long dispatches from long game updates.

Plant bindings are valid for the current checked component list and yield declarations only. A mixed read verifies each matched entity against the registry before borrowing its evidence. The live growth, death, harvest, decorator links and inventory still matter. The independent reread runs in verification builds and during saves.

On the separate 711-step midgame replay through c6adba4c, the median single-step interval changed from 100.85 to 97.15 ms and p95 from 217.97 to 200.75 ms. Updates containing any fire work that reached 200 ms fell from 99/709 to 51/710. The longest single-step interval grew from 414.69 to 485.18 ms. Three material cells differed on the last morning. The hazard roll matched but the eligible population varied. A single pair of runs cannot establish the cause of every difference.

Build 57a1b702 checks the ordered inventory declarations against physical inventories by role and name, with the existing allowance for an absent dormant natural stack. It computes yield availability, classification and primary yield once per immutable body. It still needs fresh growth, death and harvest evidence.

In a new 711-step replay from the same source, all 711 matched plans completed. Of these, 499 were stationary and 212 ran the shader. The median single-step interval was 95.50 ms, p95 was 196.78 ms and the maximum was 463.71 ms. Of 709 updates with fire work, 21 took at least 200 ms, including 17 coinciding with a collection. At 150 ms the count fell from 135 to 101. Watch both thresholds because many updates still approached 200 ms. All three checkpoints matched the original heat, fire, moisture and transport fields. One material cell differed at the last dawn. The same random roll found 39 dead plants instead of 38 among the sample of 64.

With layout and projection both reused, excluding captures, multi-step intervals and collections, the median recorded process heap increase during the plan stage fell from 2,352 KiB in the previous build to 48 KiB. This measures a net change in the managed heap. It cannot count allocations exactly. The same report still shows roughly 40 MiB of net increase per full rebuild. Prioritize the native read and rebuild allocations before tuning fire speed.

### Iron Teeth after the settlement changes

On 57a1b702, run `iron.ts stocked-standard <archived-stock-dawn>` with the matching bundle. The station started with five water when the five oaks ignited at tick 597. The Warden applied one unit at each of ages 18, 29, 40, 52 and 64, reaching all five original cells. At 64, sampled fire reached zero with peak heat 4 and eight total smoke units. At 68 all three were zero. The station reported full stock and no active fires by age 92. The dawn archive at tick 982 held five reserve units and the five trees retained 13, 12, 11, 14 and 12 fuel. The chart omits age 41 because no frame sampled that step. The simulation dispatched it.

### December 14 · Rebuild cost and cumulative pauses

Runtime through `e1594670` compared with `57a1b702` on the same Mac, at normal speed unless noted. Use the same disposable midgame, held factory and stocked Iron Teeth sources as above, with `WildfireStageTrace=true WildfireFrameTrace=true`. Run `python3 -B scripts/qa/season/frames.py <trial> <opening tick> <closing tick>` with windows 0–711, 0–48 and 522–982. In addition to counts it now sums time beyond each allowance, once per update with fire work. A 230 ms update contributes 30 ms at the 200 ms setting, even if it contains two fire steps. Capture requests are excluded. Both the game and the mod contribute to the measured intervals.

| Replay | Updates with fire work | One step median / p95 (ms) | At least 200 ms | Total past 100 ms (s) |
| --- | --- | --- | --- | --- |
| Badtide | 709 → 711 | 95.50 / 196.78 → 95.99 / 196.10 | 21 → 21 | 15.45 → 14.70 |
| Factory | 48 → 48 | 129.64 / 213.70 → 117.90 / 199.69 | 5 → 2 | 2.35 → 1.96 |
| Wardens | 455 → 455 | 74.67 / 125.11 → 65.37 / 111.83 | 3 → 2 | 2.45 → 1.23 |

The owner checks compare sorted, privately owned evidence directly, while retaining the independent path for unordered data. A material owner now stores its block identity directly. Restoration uses canonical keys from the sealed history, pairs each natural owner with its validated progress and records only nonempty presentation overrides. Structure closure validates every target before delivery. Until the first mutation it can reuse those checks and skip status writes when the damage flag and both native icons already agree. After a possible callback it verifies the target again.

The 100-beaver settlement completed all 711 plans. The simulator rested for 498 steps and ran the shader for 213. Day 452 and 453 fields matched. At day 454 one oak at (78,36,5) accounted for all three changed material cells and the three corresponding companion entries. The earlier native save had a new sapling at 1.18% growth. The later save had a harvested tree holding two logs. Wetness, heat, flames, air transport and pending inputs matched at the end. The ignition roll remained 40 at tick 480. This comparison also raises a balance question about the full three-cell footprint and fuel of a very young oak.

In this replay 17 of 21 long updates coincided with a collection in both builds. The longest single-step interval changed from 463.71 to 384.42 ms, but the median was essentially flat. With no step the median was 16.66 ms in both runs. The median net managed heap increase across measured stages on a material rebuild changed from 40,216 KiB (77 samples) to 32,188 KiB (80). With the layout and native projection both reused it changed from 4,204 KiB (555) to 3,690 KiB (556). These are single-step process measurements without a recorded collection. They do not measure allocated bytes or retained memory. The native read still costs 39.37 ms at the median over 694 single-step intervals without collections. On updates at or above 200 ms the first failed layout check was membership eight times, inventory four times and harvest once. The other eight kept their layouts, all with collections. This rules out focusing exclusively on rebuilds. The next timing target is the repeated scan of live components, especially on steps with no active fire.

With held wind and extra time between steps, the factory replay matched all seven checkpoints via `owned_grid.py`, including pending inputs and live owner correspondence. All ten inventory effects passed. The 15 rebuilds in each run had median net heap changes of 42,248 and 30,836 KiB respectively. Intermediate builds reached 200 ms on 7/48 and 6/48 updates. The final 2/48 includes a 199.69 ms p95 just below the threshold. This is a short test subject to timing variation.

A separate build with `WildfireVerifyProjection=true` audited all 48 plans, including 23 mixed reads. All 25 reused projections were compared against fresh reads, all 33 reused layouts were checked against full rebuilds and the same seven checkpoints matched.

In the Iron Teeth drought, the Warden sprayed the same five oaks in the same order at ages 23, 36, 46, 58 and 70. The first spray arrived five steps later than in the comparison run. The last observed flame shifted from age 63 to 69 and total remaining fuel in those five cells fell from 62 to 58. Stock returned to five by dawn. This is a gameplay comparison with different worker timing. Updates containing fire work that reached 100 ms changed from 151 to 45 out of 455. The maximum barely changed.

[Compare cumulative time and managed memory](../research/grove/heap151.html)

### December 14 · Live settlement reads and plant progress

Runtime through `92d29bc6` compared to `e1594670` on the same Mac. Use the same midgame, stocked Iron Teeth and held factory sources as above. Timing uses `WildfireFrameTrace=true WildfireStageTrace=true`. With `frames.py`, the mean time per stage now accounts for the whole update. The means include single-step updates without a recorded collection or capture. The general timing table keeps collections, excludes captures and counts all updates with fire work for the thresholds.

| Run | One step median / p95 (ms) | ≥100 ms | ≥200 ms | History reused | Mean read, same layout (ms) | Mean read, rebuilt (ms) |
| --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 95.99 / 196.10 | 312/711 | 21/711 | 540 | 42.55 | 54.87 |
| Folktails intermediate | 93.02 / 191.67 | 293/709 | 24/709 | 537 | 39.32 | 49.91 |
| Folktails after | 84.46 / 187.15 | 249/710 | 17/710 | 617 | 34.59 | 45.88 |
| Iron Teeth before | 65.37 / 111.83 | 45/455 | 2/455 | 297 | 20.77 | 30.46 |
| Iron Teeth after | 67.60 / 110.93 | 45/455 | 2/455 | 439 | 20.32 | 29.77 |

The intermediate build `99f71e11` checked native construction costs without recreating a sorted collection and checked simple paths and buildings against exact component lists. It reached 200 ms more often than the previous build even though the median improved. The final build also verifies named yields against each plant’s ordered components, uses the current verified native identity for liveness within a guarded read and reuses plant history across deltas with no new yield or status receipts. New or missing owners, unsupported roles, changed components and callbacks still need their respective checks. A failed delivery invalidates planning history.

Use `WildfireVerifyProjection=true` and `rest.py <trial> 0 711 --verify` on a separate copy. All 711 plans passed a full audit, 551 reused projections matched fresh captures and 617 reused layouts matched complete rebuilds. All 497 stationary predictions were checked by running the shader. This diagnostic build is excluded from the timings. Compared with the earlier timed build, its day 454 save differed in seven material cells across two oak plots and one pine plot. The ignition roll stayed at 40, with two fewer dead vegetation candidates and two more inactive ones. No differences in wetness, heat, flames or transported air at the three checkpoints.

In the new timed badtide run the shader ran 216 times and rested 495 times. The first two checkpoints matched the previous build. At the last dawn all six material differences were at an oak (78,36,5) and a pine (57,87,5). Heat, burning, wetness, air transport and pending inputs matched. At tick 480 the ignition roll stayed at 40, with one more inactive candidate and one fewer wet candidate. These are independent colony runs, not a deterministic worker replay.

Of the 17 updates that reached 200 ms, 15 also recorded a collection. Seven kept the same layout. The maximum increased from 384.42 to 468.01 ms. At tick 449 a membership change coincided with a collection and the damage reconstruction stage took 308 ms. Its median was 14.52 ms across 84 isolated rebuilds without a recorded collection. The trace cannot attribute the pause to garbage collection alone. A useful next test is to preserve unchanged damage records across verified membership changes and compare the full distribution. Cumulative time over 100 ms on updates with fire work fell from 14.70 to 11.85 seconds.

The Iron Teeth Warden made five autonomous sprays at ages 11, 24, 34, 46 and 58. All five original oaks received water in the same order as before. Last sampled flame was age 57 and reserve returned to five by dawn. The first spray came 12 steps earlier, so these are different worker timelines. The median single-step update increased slightly. Both runs had 45 of 455 updates with fire work reaching 100 ms. With a reused layout, mean time outside the measured dispatch changed from 27.30 to 32.34 ms.

The separate held factory run with full verification audited 48 plans, 23 mixed reads and 25 reused projections. All ten inventory effects passed. Comparing with the earlier timed build using `owned_grid.py` matched physical fields, pending inputs and every live owner at seven checkpoints, allowing save-local identities for new stock and plants with the same positions and goods.

[Compare the measured stages and see both colonies](../research/grove/stages152.html)

### December 14 · Verified damage records

Runtime through `1569a3eb` compared with `92d29bc6`. The factory, Folktails midgame and stocked Iron Teeth trials use the same saves and shader as the preceding study. This build keeps pristine records for unchanged, fully verified placements, checks new damage definitions against the catalog and applies the current ledger every time. It sizes the cell lookup for the total footprint.

| Colony | Rebuilds | Damage ms | Damage KiB | All stages KiB | Update median / p95 / max (ms) | ≥100 ms | ≥200 ms | Seconds over 100 ms |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 84 | 14.52 | 2,914 | 31,364 | 84.46 / 187.15 / 468.01 | 249/710 | 17/710 | 11.85 |
| Folktails after | 88 | 7.01 | 656 | 30,542 | 84.24 / 175.37 / 382.54 | 229/709 | 12/709 | 9.83 |
| Iron Teeth before | 20 | 8.86 | 1,522 | 13,374 | 67.60 / 110.93 / 318.19 | 45/455 | 2/455 | 1.12 |
| Iron Teeth after | 19 | 5.20 | 476 | 11,652 | 67.39 / 111.07 / 317.71 | 38/455 | 2/455 | 1.16 |

Use `WildfireFrameTrace=true WildfireStageTrace=true` for the two timed runs. Run `python3 -B scripts/qa/season/frames.py <trial> 0 711` for Folktails and substitute `522 982` for Iron Teeth. The first four measurements cover single-step rebuilds without recorded collections. Time and heap figures are medians. KiB measures the net change in process managed heap during a stage or summed across stages, not bytes allocated solely by the mod. Update timings include collections. Percentiles and maxima use single-step intervals. Thresholds include updates with multiple steps, counted once. All columns exclude requests for a save or screenshot.

The first timed Folktails attempt acquired seven extra empty directory trees during play. The staging check rejected it, restored the original installation and preserved the extras in the private archive. The table uses a fresh run that passed the exact inventory check.

A separate Folktails run with `WildfireVerifyProjection=true` audited all 711 plans. The 557 reused projections matched fresh native captures and 617 reused layouts matched full rebuilds. The shader verified all 500 stationary predictions. Compared with the prior timed run, days 452 and 453 matched. At day 454 only the three cells of the pine at (57,87,5) and their companion records differed. Wetness, heat, flames and air matched at the three checkpoints. Pending inputs matched at the final dawn. This is a different worker timeline.

The timed Folktails replay ran the shader 215 times and rested 496 times. Material, heat, wetness, burning and air matched the preceding build at all three dawns. Companion fields and pending inputs matched at the last dawn. At tick 480 one more sampled candidate was wet and one fewer inactive. The ignition roll was still 40. The mean update during isolated rebuilds fell from 180.79 to 168.43 ms, while the mean with an unchanged layout moved from 90.07 to 88.50 ms.

Use `frames.py` at `feed7ab5` to count the largest measured slice in each isolated update lasting at least 200 ms. This includes separate categories for time outside dispatch and gaps within dispatch. Ten of the twelve long updates recorded collections. Among the eleven single-step pauses the largest slice was never damage preparation, down from three in the previous build. The longest update lasted 382.54 ms and included 183.16 ms in dispatch. No collection was recorded in that interval. The remainder can include Wildfire work outside dispatch and normal host activity.

On the Iron Teeth drought replay the Warden sprayed all five marked oaks at ages 17, 28, 40, 51 and 62. The visit order differed from the previous replay. The last sampled flame was at age 61 and the reserve returned to five by dawn. Updates of at least 100 ms fell from 45 to 38. Cumulative time above 100 ms rose slightly and both runs contained two pauses of at least 200 ms.

The separate 48-step factory audit covered 23 mixed reads and 25 reused projections. All ten inventory effects passed. At seven checkpoints the physical fields, pending inputs and live owners matched the earlier held-wind run, allowing local identities for newly generated stock or plants matching position and contents.

Next priority is the cost on ordinary updates. Across 550 single steps with both the layout and native projection reused and no capture or recorded collection, median history time fell from 4.65 to 2.45 ms. Native reads and final checks together still took 34.48 ms. The body check alone took 20.48 ms, versus 5.33 ms for the initial environment read. Compare `native_bodies_ms`, `native_environment_ms` and the sum of `capture_ms` and `reread_ms` within that group. Measure which live body checks dominate before changing their frequency. A plant can change without a membership change.

[Compare the two settlements](../research/grove/damage153.html)

### December 14 · Owner checks and later updates

Compared runtime `1569a3eb`, plant checks through `23cd3c36` and owner checks through `e2960467` on the preceding two saves. Use the same tracing flags and ranges with `frames.py`. The first observed step in these replays coincides with startup. The new report separates it and adds preparation, delivery, ash, beaver and event timings to dispatch. Unmeasured time includes other mod work, the host and any waiting.

| Colony | One step median / p95 (ms) | Opening / longest later (ms) | Later measured fire median (ms) | ≥100 ms | ≥200 ms | Reuse heap KiB | History reused |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 84.24 / 175.37 | 382.54 / 366.32 | 57.07 | 229/709 | 12/709 | 2,724 | 615 |
| Folktails plant checks | 84.28 / 178.30 | 368.08 / 465.16 | 57.67 | 239/709 | 13/709 | 2,540 | 619 |
| Folktails final | 84.14 / 162.00 | 365.53 / 309.55 | 54.67 | 208/709 | 11/709 | 2,108 | 711 |
| Iron Teeth before | 67.39 / 111.07 | 317.71 / 293.70 | 36.85 | 38/455 | 2/455 | 1,884 | 439 |
| Iron Teeth final | 67.17 / 108.79 | 333.92 / 158.93 | 35.97 | 42/455 | 1/455 | 1,668 | 460 |

Opening and later times use single-step updates including collections. Counts include all updates with fire work. Heap figures are median net process changes across traced dispatch stages with both layout and native projection reused, one step and no recorded collection. As before, exclude all save and screenshot requests. The timeline groups updates by ending step in windows of 30 steps from the start of the replay.

During development, extra timers on the body loop pointed to identity and component comparisons. These timers were removed before measurement. Direct indexing of the native list and sharing unchanged plant observations lowered heap growth on the Folktails trial, but median body check time was 20.48 ms both before and after. The intermediate trial had a 465 ms pause during play. Its final grid differed at one oak, with no difference in heat, wetness or air. The final build also keeps the owner index prepared during a rebuild and checks stumps against current damage instead of recreating three lookup tables on each update.

The separate midgame verification build audited 711 plans. All 558 reused projections and 623 reused layouts matched independent captures and rebuilds, including harvest eligibility and handoff requests. Running the shader confirmed all 499 stationary predictions. Against the prior timed run, the first two dawns matched. At day 454 three material cells and their companion values differed at the pine at (57,87,5). No differences in heat, wetness, burning or transported air at any of the three checkpoints. Pending inputs matched on the final save.

The timed Folktails run also differed only at that pine on the last dawn, including the same three changed companion records, with matching heat, wetness, burning, air and pending inputs. The shader ran 215 times and rested 496 times. The tick 480 roll stayed at 40. One fewer sampled plant was wet and one more inactive. Workers operate independently on each run.

The median net change during membership checks went from 432 KiB to zero across ordinary reused reads. Zero is the resolution of this process-wide measure. It does not prove allocation-free execution. The median combined capture and reread was 29.58 ms on 556 reused reads, previously 34.48 ms on 550. Even the unchanged initial environment read moved from 5.33 to 3.95 ms. Treat individual timing differences as observations, not isolated effects of the code change. Total time past 100 ms on fire updates fell from 9.83 to 7.42 seconds. Nine later single-step updates reached 200 ms and every one recorded a collection. An additional multi-step interval and the first update also reached 200 ms.

In the Iron Teeth replay a Warden sprayed all five oaks in the previous order at ages 16, 26, 39, 50 and 62. Last sampled flame was age 61. The reserve was five at ignition and five again at dawn. The first update took 333.92 ms. None of the 454 later updates with fire work reached 200 ms. The count reaching 100 ms rose from 38 to 42, although total time past 100 ms fell from 1.16 to 1.00 seconds. The worker delivered the first spray a step earlier, and two trees ended with one extra fuel unit each.

The distribution gives a more specific target than the overall median. In the final replay, steps 271–420 contained 124 of the 208 updates reaching 100 ms. In the prior replay this window accounted for 131 of 229. The window was selected after inspecting the data. It is a lead for the next comparison. On the latest run, 94 of those 150 steps reported `refreshed_baseline=True`, compared with 17 across the other 561 steps. Another 43 rebuilt the layout. The shader rested just 17 times in this window. Median plan, dispatch-stage and closure times were 12.8, 14.2 and 10.6 ms, respectively, versus 1.9, 0.3 and 2.9 ms after the window. The comparison checks terrain, soil surface positions and liquid cell coverage including contamination. The trace cannot distinguish which field changed. Next, isolate the changed columns during this period and compare their handoff with a complete scan, keeping flooded buildings and wet fuel in the checks.

 Recheck the release build’s diagnostic volume as well. In the earlier instrumented Folktails trace, the per-step delta summary alone wrote over 3.6 million characters. Preserve failure evidence, live QA instrumentation and all gameplay callbacks.

[Compare pauses during both replays](../research/grove/pauses154.html)

### December 14 · Shallow water and static material

Compared `e2960467` with `01ffc813` using the same two starting saves, bundles and ranges as the previous study. These are separate playthroughs at ordinary speed. Workers, harvests and water levels may diverge. The timed builds use `WildfireFrameTrace=true` and `WildfireStageTrace=true`. The projection checks below ran separately and contribute no timing samples.

| Colony | One step median / p95 (ms) | Opening / longest later (ms) | Later measured fire median (ms) | ≥100 ms | ≥200 ms | Reuse heap KiB | History reused |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 84.14 / 162.00 | 365.53 / 309.55 | 54.67 | 208/709 | 11/709 | 2,108 | 711 |
| Folktails after | 83.75 / 155.11 | 350.88 / 301.24 | 54.32 | 219/710 | 10/710 | 2,092 | 711 |
| Iron Teeth before | 67.17 / 108.79 | 333.92 / 158.93 | 35.97 | 42/455 | 1/455 | 1,668 | 460 |
| Iron Teeth after | 60.46 / 102.82 | 318.32 / 195.21 | 34.61 | 37/455 | 1/455 | 1,664 | 460 |

The median, p95, opening and later columns cover intervals with exactly one fire step, including collections. Counts cover every interval with fire work. Screenshot and save requests are excluded. Heap is the median net change in the process heap across traced stages on single-step updates with both layout and native projection reused, excluding collections. The measured fire time includes dispatch, delivery and follow-up work. Whole update time includes other game work and waiting.

The first diagnostic replay (`99a68ed9`) recorded 111 baseline refreshes within reused layouts. In 62 of them the material plan had no requests. The shallow-water change (`04d83e1b`) cut this to 47 refreshes with no empty plans. Both recorded 616 entries into water and 496 exits over the entire replay. Two of the 711 individual step counts differed. These are unowned grid cells, including during full rebuilds. Flood contact, the amount of water and the application of GPU writes are separate checks.

In the final verification replay, all 711 native audits and paired plans completed. All 567 reused projections and 626 reused layouts agreed with independent captures or rebuilds. The shader confirmed 499 stationary predictions. The first two dawns matched the previous timed build exactly on the compared fields. At the third dawn a single oak had been harvested in one replay, changing three material cells. Heat, burning, wetness, air and pending inputs still matched at the end.

A separate regression test reproduced stale material under a pile with no burnable goods. The refreshed registry now exposes the current water and keeps the pile’s contributor. A deterministic test also compares 120 transitions to a complete restore, covering moves, overlapping footprints, generation changes, terrain changes and removals.

In the timed Folktails replay, 49 refreshes each had water changes. Across all 711 steps, 618 cells entered water and 498 left it. Of the 709 isolated updates, 49 had only water requests (41 at least 100 ms), 13 combined water with other changes and 81 had other changes. Every update in the latter two groups crossed 100 ms. Another 83 crossed that threshold without a material handoff. At the third dawn four material cells differed at an oak and a pine. The other two dawns agreed, and all three agreed on heat, burning, wetness and transport.

For the 85 earlier and 89 new single-step layout rebuilds without collections or captures, median time in the registry stage fell from 11.37 to 4.08 ms and net heap growth there fell from 7,972 to 1,528 KiB. Across the entire rebuild dispatch, median net heap growth fell from 31,108 to 21,040 KiB. The median native capture took longer, rising from 26.91 to 31.39 ms on steps reusing the layout. Fewer refreshes and cheaper rebuilds did not translate into a lower count of 100 ms pauses.

The Iron Teeth Warden sprayed the same five cells at ages 17, 28, 40, 51 and 62. The last sampled flame was at age 61. The station held five units of water both at ignition and at dawn. The median fell but the longest later single-step update rose from 158.93 to 195.21 ms.

The next target is small input batches during a cold spell. Among Folktails updates with a reused layout, no baseline refresh, a single step and no collection or capture, 491 rested and 71 ran the shader. All 71 had queued inputs (median three). Of these 71, 68 reached 100 ms, compared with 11 of 491 rests. Median dispatch and closure stages on the 71 took 12.4 and 11.6 ms respectively, compared with 0.3 and 2.8 ms at rest. Queue size alone cannot establish which inputs are safe to process locally. Verify any shortcut against all GPU fields, emitted deltas, pending inputs and native accounting before relying on it. The native body read alone still cost a median 20.3 ms even on the resting group.

[Compare water changes and pauses](../research/grove/water155.html)

### December 14 · Cold edits and active fire

Compared `01ffc813` with `72a95221` on separate copies of the same Folktails and Iron Teeth saves. Both used the pinned compute and effects bundles and the same tracing flags and windows as the previous study. Neither timing run enabled projection verification. Colony decisions and worker arrivals can differ. Check the runtime change and the observer independently with `rest.py` and `frames.py`.

| Colony | One step median / p95 (ms) | Opening / longest later (ms) | Later measured fire median (ms) | ≥100 ms | ≥200 ms | Reuse heap KiB | History reused |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 83.75 / 155.11 | 350.88 / 301.24 | 54.32 | 219/710 | 10/710 | 2,092 | 711 |
| Folktails after | 83.26 / 133.19 | 334.94 / 383.62 | 54.09 | 107/711 | 10/711 | 2,092 | 711 |
| Iron Teeth before | 60.46 / 102.82 | 318.32 / 195.21 | 34.61 | 37/455 | 1/455 | 1,664 | 460 |
| Iron Teeth after | 50.71 / 95.22 | 301.87 / 178.89 | 33.89 | 23/455 | 1/455 | 1,672 | 460 |

The median, p95, opening and later timings cover updates with one fire step. The threshold counts cover all updates with fire work. Captures are excluded from timings. Heap is the median net change in the process heap across traced stages for one step reusing both layout and native projection, without captures or collections. Counts of execution paths cover every step, including any coinciding with capture requests.

The first diagnostic build (`643272c6`) checked 72 wetness-only predictions against full shader execution. With material handling added, a second diagnostic run executed the full solver on all 711 steps. It checked 497 empty steps, 78 wetness-only batches and 136 material batches. The edits covered 1,323 material cells and 387 wetness deltas. All five planes, the ordered deltas and tick agreed. The diagnostic checked the post-handoff token, active ownership and archive partition. All 711 native audits completed, with 558 reused projections and 624 reused layouts checked against independent captures or rebuilds.

The timed Folktails run had 500 empty steps, 73 wetness-only steps, 136 material steps and 2 full updates (ticks 1 and 251). The previous run had 496 empty and 215 full steps. The first two dawns matched across the compared fields. At the last dawn a wheat plant at (45,60,5) differed by one material cell and its companion field. No heat, burning, wetness or transport difference appeared at any dawn. Final pending inputs agreed. The diagnostic replay instead differed from the earlier timed run at an oak and a pine on the last dawn.

The count of updates reaching 100 ms fell from 219 to 107. The count reaching 200 ms stayed at ten. All nine later pauses in that group coincided with a collection. The median on 497 single-step rests without a collection or capture was still 81.43 ms. On the 73 wetness-only steps it was 84.11 ms. Of 130 single-step material updates without collections or captures, 85 reached 100 ms. The median on those 130 was 117.12 ms.

The Iron Teeth drought replay went from 168 full steps to 77. All 67 incident steps with heat, smoke or flames ran in full. The Warden sprayed all five oaks at ages 17, 30, 40, 52 and 64 in a different order. The last sampled flame was at age 63 and the reserve was five at ignition and at dawn. Among single-step updates with recorded flames and no capture, the median went from 94.16 ms (60 samples) to 84.20 ms (62 samples). The longest went from 128.57 to 178.89 ms. The route, worker schedule and native game time vary. The cold path did not run during these flame samples.

The Folktails factory control delayed the next wind change on a disposable copy. After reloading at step 3, the two runs agreed on fire, transport and all ten inventory effects. The native time differed by one tick. The only changed cell at step 12 was outside the factories and had no heat difference. The compared cells matched again at steps 24 and 48.

The next target is the live settlement read. Even on single-step updates with an unchanged layout and no capture or collection, median capture remained 31.38 ms. A shorter solver path leaves that cost in place. Recheck both native body validation time and allocations on membership changes. The latter matter because every later pause over 200 ms coincided with a collection, though the trace cannot attribute a process-wide collection to one allocation site.

[Compare cold updates and firefighting](../research/grove/cold156.html)

### December 14 · Native ownership and terrain edits

Compared the preceding cold-edit build (`aaf52191`) and `c390f9c8` on disposable copies of the same Folktails and Iron Teeth settlements. Both timed runs used the normal simulation clock, frame tracing and stage tracing. The verification builds ran separately.

| Colony | One step median / p95 (ms) | Opening / longest later (ms) | Later measured fire median (ms) | ≥100 ms | ≥200 ms | Reuse heap KiB | History reused |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 83.26 / 133.19 | 334.94 / 383.62 | 54.09 | 107/711 | 10/711 | 2,092 | 711 |
| Folktails after | 83.96 / 126.39 | 334.41 / 333.49 | 55.28 | 100/709 | 7/709 | 2,116 | 711 |
| Iron Teeth before | 50.71 / 95.22 | 301.87 / 178.89 | 33.89 | 23/455 | 1/455 | 1,672 | 460 |
| Iron Teeth after | 50.68 / 99.55 | 284.03 / 177.05 | 34.45 | 25/455 | 1/455 | 1,650 | 460 |

The interval measures the whole game update. Threshold counts include intervals with multiple fire steps. The timing columns use single steps. Capture requests are excluded. Reuse heap is median net process heap growth during measured stages when both the material layout and native projection were reused. Heap samples exclude collections. The numbers are neither retained memory nor a count of bytes allocated by the mod alone.

A private probe localized a large heap change to excluded blocks. The game's Mono array membership routine boxes a candidate for object equality. Repeated array-backed history searches for tree remnants were particularly expensive. The provider now builds one typed lookup per read. It rechecks the previous ownership answers for intakes and remnants, even when the number of owners is unchanged. Full lifecycle observation still sees the entire current history. The coordinator now applies just the cells in a validated GPU handoff. A move preserves the same material and only displaced owners leaving the active set receive an archive.

In the Folktails replay the median heap delta on steps that rebuilt both the projection and layout went from 20,108 KiB (81 samples) to 12,928 KiB (85 samples). Within those groups, the median capture fell from 7,480 to 2,220 KiB and the dispatch stage from 2,584 to 324 KiB. When only the native projection rebuilt, the total went from 9,676 KiB (57) to 3,540 KiB (30). All six later single-step pauses of at least 200 ms coincided with a collection, down from nine. A pair of runs cannot establish the cause of any collection.

The full diagnostic replay checked 711 native reads, 590 reused projections and 623 reused layouts. All 501 resting steps, 73 wetness edits and 137 material edits agreed with full shader execution. The timed replay took 496 resting steps, 77 wetness edits, 136 material edits and two full steps. Across the timed replays the first two dawns matched. At the last dawn seven material cells differed across two oaks and a pine. Heat, burning, wetness and transport agreed at all three dawns. The final pending inputs agreed. The diagnostic replay differed from the old timed replay at five material cells on the last dawn.

The Iron Teeth Warden sprayed all five oaks at ages 14, 25, 37, 48 and 59. The last sampled flame was at age 58. The reserve was five at ignition and at dawn. The full shader handled all 66 steps with heat, smoke or flames. In the single-step sample with flames the median rose from 84.20 ms (62) to 92.86 ms (57) while the longest dropped from 178.89 to 128.07 ms. Different worker routes and native timing limit direct comparisons. This trial shows no clear improvement during active firefighting.

Terrain captures now keep the ordered solid list and a bounded support bitset. A held-wind factory incident exercised five updates with terrain edits. The median environment read went from 29.94 ms in a private instrumented run just before the terrain change to 9.93 ms with it. These are small samples from different builds. After a reload from step 3 the independent scan verified five terrain refreshes. Fire, heat and transport matched at all five checkpoints and all ten inventory effects occurred exactly once across the reload. Native time differed by one tick. At step 12 one distant cell differed. All compared cells matched again at steps 24 and 48.

The typical Folktails update still needs work. On unchanged layouts the median capture was 32.42 ms, previously 31.38 ms. The new `frames.py` report separates native environment, bodies and later verification. With no recorded collection, capture request, terrain columns read or body refresh, 178 single steps spent a median 21.48 ms reading bodies alone. Another 408 single steps refreshing individual bodies took 21.45 ms in that phase. A faster path must still detect a yield removed without an event and a delivery that changes a fuel slot.

[Compare both settlements](../research/grove/reads157.html)

### December 14 · Settlement read order and partial rebuilds

Timed the same Folktails badtide and Iron Teeth drought on disposable saves with the standard fire clock. The comparison is between `05816b2d` and `0057fe3a`. Frame and stage traces were enabled. No private probe or full verification ran during these two timed replays.

| Colony | One step median / p95 (ms) | Opening / longest later (ms) | Later measured fire median (ms) | ≥100 ms | ≥200 ms | Reuse heap KiB | History reused |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 83.96 / 126.39 | 334.41 / 333.49 | 55.28 | 100/709 | 7/709 | 2,116 | 711 |
| Folktails after | 81.59 / 118.11 | 349.85 / 366.47 | 52.65 | 99/710 | 9/710 | 1,880 | 711 |
| Iron Teeth before | 50.68 / 99.55 | 284.03 / 199.62 | 34.45 | 25/455 | 1/455 | 1,650 | 460 |
| Iron Teeth after | 60.35 / 95.68 | 315.73 / 250.34 | 33.02 | 22/455 | 2/455 | 1,464 | 460 |

Median and p95 refer to intervals containing one fire step. Opening, longest later and threshold counts include intervals containing multiple steps. The new Iron Teeth replay began with two steps in one update. Timings exclude capture requests. Heap is the median net change during measured stages on single steps reusing both the native projection and the material layout, excluding collections. Other work and waiting can affect these process measurements.

A private timing probe put most live body time in plants. The first draft visited bodies in native order and read the Unity name once per check. That helped on a match, but a mismatch late in a pass repeated work. In the held-wind factory trial, the median time checking bodies on the 16 rebuilds without terrain changes rose from 27.98 to 35.65 ms. The final implementation keeps previously checked bodies in the same synchronous dispatch, rechecking their binding before reuse. The world still receives canonical Guid order.

An instrumented factory replay verified 48 full reads and retained 52,739 checks on 14 rebuilds. It counted ten inventory effects. Against the prior build, `owned_grid.py` found matching physical fields, pending inputs and live owner assignments at all seven checkpoints, accounting for new entities with different save-local identifiers. The final code also compares intake references explicitly because two different component specs can compare equal.

The separate 711-step settlement audit repeated the complete reads. All 587 reused projections, 57 partial rebuilds (208,097 checked bodies) and 615 reused layouts matched independent captures or reconstructions. The full shader checked 498 resting steps, 71 wetness changes and 142 material edits. Relative to the previous timed build, the diagnostic run differed in seven material cells at the last dawn across an oak, wheat and a pine. All sampled heat, burning, wetness and transport fields agreed.

At the end of the timed Folktails replay, four material cells differed at wheat and an oak. Heat, burning, wetness and transport matched at all three dawns. Pending inputs agreed. The count of inactive ignition candidates differed by one. The timed build ran 499 resting steps, 76 wetness edits, 134 material edits and two full steps.

Across single steps with no capture request or collection, checking unchanged objects took a median 17.77 ms (182 samples), down from 21.48 ms (178). A refresh took 17.69 ms (405), down from 21.45 ms (408). Rebuilding the object list changed little, from 23.05 to 22.78 ms (115 samples each). Within the same single-step sample on unchanged material layouts, the median whole update fell from 83.66 to 67.92 ms. The median Wildfire dispatch in that group fell from 48.49 to 45.39 ms. Time between updates includes waiting and other game work.

Across the full Folktails replay, 200 ms pauses rose from seven to nine. Seven coincided with collection. The longest later single update was 366.47 ms. One interval contained two fire steps. Timed results remain sensitive to worker timing and collections.

In the Iron Teeth drought, the Warden sprayed all five oaks at ages 15, 26, 37, 49 and 61. The last sampled flame was at 60 and the reserve was five at ignition and dawn. All 67 active steps ran the full shader. With flames, the median single-step interval went from 92.86 ms (57 samples) to 91.03 ms (59 samples). Overall the single-step median rose from 50.68 to 60.35 ms. Median measured fire work on later single steps fell from 34.45 to 33.02 ms, while median time outside those measurements rose from 18.39 to 27.51 ms. Both pauses reaching 200 ms included two steps. No speedup for the whole Iron Teeth replay is established.

In both Folktails runs every single-step material layout rebuild without a collection or capture reached 100 ms (85 of 85). On the new build median plan time was 32.99 ms for membership changes, 34.01 ms for harvests and 28.52 ms for inventory changes. With a reusable layout it was 2.15 ms. The next target is the repeated reconstruction of unchanged owners when a small number of contributors change.

[Compare live object checks and update times](../research/grove/order158.html)

### December 14 · Native membership and material planning

Compared `f97c3df4` and `3e48a556` on copies of the same Folktails and Iron Teeth settlements with the same pinned shaders and effects. Both timing runs used stage and frame tracing. The frame report pairs each interval with the steps it contains. For each isolated step add membership and plan time before computing medians. First-activation checks moved across that boundary.

| Colony | One step median / p95 (ms) | Opening / longest later (ms) | Later measured fire median (ms) | ≥100 ms | ≥200 ms | Reuse heap KiB | History reused |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 81.59 / 118.11 | 349.85 / 366.47 | 52.65 | 99/710 | 9/710 | 1,880 | 711 |
| Folktails after | 82.15 / 117.75 | 351.83 / 233.22 | 52.54 | 100/711 | 5/711 | 1,880 | 711 |
| Iron Teeth before | 60.35 / 95.68 | 315.73 / 250.34 | 33.02 | 22/455 | 2/455 | 1,464 | 460 |
| Iron Teeth after | 50.63 / 95.28 | 283.91 / 200.33 | 32.73 | 22/455 | 2/455 | 1,480 | 460 |

The planner now collects arrival indexes while verifying old identities and shares fresh fuel eligibility only within that observation. Removed objects keep their history. Reusing the owner index requires the exact history and binding snapshots and the new step still checks damage. Tests cover an arrival before and after a retained identity, an ineligible arrival, a replacement at equal count, shuffled histories, duplicates and gaps.

The 711-step Folktails diagnostic run independently reread the world on every step, including 591 reused projections and 56 partial rebuilds. All 621 reused layouts agreed with independent plans. The full shader checked 497 resting steps, 78 wetness changes and 136 material changes. Compared with the previous timed replay, the last dawn differed in three cells belonging to one oak. Heat, burning, wetness, transport and queued inputs matched. The separate timed replay matched all 540,672 packed cells at each of three dawns. Companion data, air and pending inputs agreed at the final dawn.

For single steps without a capture or recorded collection, Folktails median membership plus planning went from 43.25 to 37.30 ms on arrivals or removals (54 samples each), 36.98 to 33.78 ms on harvests (19 and 22) and 31.46 to 26.34 ms on inventory changes (12 each). Across all rebuilds median net process heap growth fell from 12,456 to 9,946 KiB and median dispatch from 92.89 to 89.83 ms. The full interval barely changed, from 117.47 to 117.38 ms. Previously 85 of 85 reached 100 ms, now 87 of 88 did. Net heap growth does not measure total allocations. Four of five intervals reaching 200 ms included a collection. The fifth was the opening update.

In the Iron Teeth drought the Warden sprayed all five oaks at ages 14, 27, 37, 49 and 61. The last sampled flame was at 60. The reserve read five at ignition and dawn. All 67 active samples ran the full simulation. The median interval with recorded flames went from 91.03 to 84.67 ms (59 single steps each). Across all later single steps median measured fire work moved from 33.02 to 32.73 ms while time outside those measurements fell from 27.51 to 18.90 ms. The larger improvement in overall timing cannot be attributed to the code change alone. Longest later in the table includes multiple steps. The longest later single step was 150.64 ms.

The separate held-wind factory replay confirmed ten inventory effects without reloading. Against the existing control, all seven checkpoints agreed on clock, wind, packed cells, air, companion fields, slots, pending inputs and physical owners after accounting for newly assigned identifiers. Flames were gone by step 24 and smoke by step 48.

The next target is the recurring pause even without a layout change. On 619 isolated Folktails steps reusing the layout, median capture cost 29.57 ms of a 45.53 ms median dispatch. Ownership and planning together took 4.44 ms. Reducing full settlement reads has more potential than continuing to tune the rebuild alone.

[Compare settlement changes and pauses](../research/grove/owners159.html)

### December 14 · Reading plant state during fuel checks

Compared `d1771125` with `5943132c` on fresh copies of the same settlements, using the same private effects, compute bundle and tracing options. Only the diagnostic replay enabled independent projection and shader verification. The table shows the first timed pass for each faction. The opening and longest later interval include updates with more than one step. Timing and heap values use the same definitions as the previous study.

| Colony | One step median / p95 (ms) | Opening / longest later (ms) | Later measured fire median (ms) | ≥100 ms | ≥200 ms | Reuse heap KiB | History reused |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 82.15 / 117.75 | 351.83 / 233.22 | 52.54 | 100/711 | 5/711 | 1,880 | 711 |
| Folktails after | 76.65 / 118.10 | 364.71 / 393.98 | 49.40 | 100/709 | 8/709 | 1,912 | 711 |
| Iron Teeth before | 50.63 / 95.28 | 283.91 / 200.33 | 32.73 | 22/455 | 2/455 | 1,480 | 460 |
| Iron Teeth after | 60.13 / 101.51 | 299.79 / 267.36 | 33.55 | 30/455 | 2/455 | 1,500 | 460 |

The projection walk now reads growth, mortality and harvest state when each plant passes its component, stock and yield checks. It keeps the exact declaration objects from the accepted world, including on refresh. A failed walk discards those readings. It still checks mutable links from the crop or tree to the yielder, its owner and its current spec. Rebuilding the list can use the block name already read during classification. No plant state or newly granted fuel eligibility carries forward without a new check.

On the 711-step diagnostic replay, 1,669,073 paired observations on 594 steps passed the independent reread. All 621 reused layouts agreed with full plans. The shader verified 495 stationary steps, 78 wetness updates and 138 material changes. Both the timed and diagnostic replays matched the prior build on 540,672 cells at all three dawns. Final companion fields, air and pending inputs agreed. The inactive candidate count at an ignition check differed by one.

Compare total capture time in `frames.py` because part of the lifecycle read moved inside the body timer. On isolated Folktails steps without collection, capture requests or terrain column rereads, median capture fell from 29.26 to 25.92 ms with an unchanged object list, 29.57 to 25.91 ms on refresh and 36.37 to 31.71 ms on rebuild. On 612 isolated steps with the same material layout, median dispatch fell from 45.53 to 42.00 ms. The number of intervals reaching 100 ms stayed at 100. Seven of the eight reaching 200 ms included collection. Net heap growth for unchanged layouts and reused native projections rose by 32 KiB. The paired observation array costs about this much at 4,145 entries.

The Iron Teeth Warden sprayed all five oaks at ages 13, 23, 36, 47 and 59, in a different order than before. The last flame sample was at 58 and the reserve read five at ignition and dawn. All 66 active samples ran the full simulation. The median single-step update with flames rose from 84.67 ms (59 samples) to 94.54 ms (57). On later single steps overall the median measured fire work rose from 32.73 to 33.55 ms. The median outside those timings rose from 18.90 to 27.05 ms.

A repeat on the same build reached all five oaks again. The last flame sample was again at 58 and the median interval with flames fell back to 84.33 ms (57 samples). The overall one-step median was 62.27 ms. Median measured fire work on later steps was 33.67 ms with 27.54 ms outside those measurements. Of 455 updates, 24 reached 100 ms and one reached 200 ms. Both new runs were slower overall than the prior Iron Teeth run. Time outside the measured fire work varied more than the measured work itself. A speedup for this settlement is unproven.

The held-wind factory comparison found matching physical fields, pending inputs and owner assignments at all seven checkpoints, including independent new oak, wheat and dropped stock identities. Ten inventory effects completed. No flame remained at step 24 and no smoke at 48.

Next measure which recurring allocations can be removed from the live capture without weakening the independently checked world state. Large pauses cluster around collections, but the recurring short pause is present even without collection.

[Compare settlement reads and inspect two moments in the grove](../research/grove/plants160.html)

### December 14 · Memory use on routine settlement updates

Compared `30c07e87` and `7492c216` on separate copies of the same Folktails and Iron Teeth saves with the pinned Mac compute and effects archives. Use the same tracing and frame report as the prior study. Reuse heap is the median net increase in the managed heap during isolated steps reusing both the native projection and material layout. Captures and recorded collections are excluded from this heap sample. Net growth cannot measure total allocation or retained memory.

| Colony | One step median / p95 (ms) | Opening / longest later (ms) | Later measured fire median (ms) | ≥100 ms | ≥200 ms | Reuse heap KiB | History reused |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 76.65 / 118.10 | 364.71 / 393.98 | 49.40 | 100/709 | 8/709 | 1,912 | 711 |
| Folktails after | 67.94 / 117.50 | 299.24 / 364.88 | 49.79 | 101/710 | 6/710 | 1,520 | 711 |
| Iron Teeth before | 60.13 / 101.51 | 299.79 / 267.36 | 33.55 | 30/455 | 2/455 | 1,500 | 460 |
| Iron Teeth after | 63.04 / 100.62 | 317.02 / 182.54 | 33.67 | 29/455 | 1/455 | 1,264 | 460 |

The lifecycle read still compares the stable key, damage amount and last damaged tick for each current row. It shares immutable rows until a change needs a private copy. The presence check similarly compares every historical ID and its current status, querying the registry for any owner outside the live set. Tests include an equal-count replacement, a restored tick with unchanged damage, a removed target, a changed presence reading and the original snapshot after mutation.

On the diagnostic build `81bd369e` all 711 steps matched an independent capture of the damage records. The complete shader checked 500 stationary predictions, 74 wetness changes and 137 material changes. All 621 reused layouts and 592 reused projections passed independent checks. At the last dawn six material cells differed from the prior timed build at an oak and a pine. Heat, flames, wetness, transport and pending inputs agreed. An experiment comparing complete soil and water arrays found no identical fields in any of those 711 steps. We removed the extra comparisons before timing.

On 584 routine Folktails steps, median net heap growth was 1,520 KiB, down from 1,912 KiB across 580 earlier steps. The median for the damage and binding stage fell from 312 to 0 KiB. The median single-step interval fell from 76.65 to 67.94 ms. Median measured fire work on later single steps went from 49.40 to 49.79 ms. Time outside that measurement fell from 27.08 to 21.37 ms. We cannot credit the full interval change to the mod. All five later updates reaching 200 ms coincided with collection. At the third dawn, only three material cells at one pine differed. Heat, burning, wetness, transport and pending inputs matched.

On the Iron Teeth drought replay, median net growth fell from 1,500 to 1,264 KiB on routine steps. The overall single-step median rose from 60.13 to 63.04 ms. With flames, it fell from 94.54 ms across 57 samples to 89.13 ms across 62. The Warden sprayed all five oaks at ages 19, 29, 40, 52 and 64. The last flame sample was at 63. All 67 active samples ran the full simulation. The reserve read five at ignition and dawn. Only the first update reached 200 ms.

The next optimization target is the live field read. The measurements favor separating the stable geometry from rapidly varying water and soil values. Reusing a whole field whenever it happens to match offered no benefit in the diagnostic replay.

On the first attempt, Unity failed to read the compute and diagnostic archive headers after the compatibility probe passed. The staged files had the macOS dataless flag. A managed read retrieved the expected compute hash. The Mac player now reads archives up to 1 MiB into memory before asking Unity to open them. It keeps the normal file loader for larger archives, other platforms and managed I/O failures. The next diagnostic replay loaded both archives successfully. We did not deliberately evict files, so recovery from a second eviction is unproven.

One local .NET test process aborted during garbage collection. A complete rerun with failure tracking passed 2,578 native tests on the final code. The game completed its separate diagnostic replay. No test suite ran during timing.

[Memory and pauses in both settlements](../research/grove/memory161.html)

### December 14 · Shared surface and column coordinates

Compared `0c4fe51f` and `58d7f91f` on copies of the same two settlements with the same Mac compute and effects archives. The implementation is in `d03df5c3`. The second commit adds reporting. Neither timed run overlapped the test suite. Update counts exclude saves and screenshots. Reuse heap is the median net change in managed memory during single steps that reused both the native projection and material layout, excluding collections. It can include other game memory and does not measure total allocation.

| Colony | One step median / p95 (ms) | Opening / longest later (ms) | Later measured fire median (ms) | ≥100 ms | ≥200 ms | Reuse heap KiB | History reused |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 67.94 / 117.50 | 299.24 / 364.88 | 49.79 | 101/710 | 6/710 | 1,520 | 711 |
| Folktails after | 67.89 / 117.28 | 368.11 / 249.78 | 47.49 | 102/710 | 6/710 | 1,128 | 711 |
| Iron Teeth before | 63.04 / 100.62 | 317.02 / 182.54 | 33.67 | 29/455 | 1/455 | 1,264 | 460 |
| Iron Teeth after | 63.27 / 96.66 | 333.60 / 184.00 | 34.12 | 22/455 | 1/455 | 876 | 460 |

Each capture owns fresh floating-point readings. Matching soil coordinates reuse the mapping from native tile order to canonical cell order. Matching water columns reuse tile, floor and ceiling. Tests check reordered input, a replacement with the same number of sites, invalid readings and geometry, very shallow water, signed zero, and snapshots after the source buffers change.

The diagnostic Folktails replay compared all 711 steps against independent terrain and field readings and the full solver. It verified 500 resting predictions, 72 wetness changes and 139 material batches. All 621 reused layouts and 588 reused native projections matched the independent checks. Both diagnostic and timed runs shared soil coordinates on 711 steps and water coordinates on 710. Against the previous timed build the first two dawns matched. At the third dawn three cells and their companion values differed at one pine. Heat, burning, wetness, air transport and pending inputs matched.

In the timed Folktails replay, median capture time on isolated steps reusing the layout went from 26.48 to 22.93 ms. Net heap growth during capture on routine steps went from 1,184 to 752 KiB. The median interval for a single fire step stayed near 68 ms. All five later fire updates reaching 200 ms coincided with collection. One additional 283 ms interval without a fire step also included collection.

Of 709 single-step updates, 101 reached 100 ms. These included every one of 60 membership, 23 harvest and 14 inventory rebuilds, plus four of the 612 updates that kept the layout. One additional multi-step update reached 100 ms. Before the change 89 of 90 rebuilds and 11 of 619 updates that reused the layout reached 100 ms. The next target is the cost of handling an isolated owner change. Excluding collections, the combined membership and planning median was 36.84 ms for membership changes and 4.66 ms when the layout stayed in place. The association alone cannot attribute an entire pause to the rebuild.

Iron Teeth reused soil coordinates on all 460 steps and water coordinates on 457. The Warden sprayed all five oaks at ages 18, 29, 40, 52 and 64. The reserve read five at ignition and dawn. The last flame sample was at age 63. All 67 active samples ran the full solver. With flames present, median update time across 62 isolated samples fell from 89.13 to 84.95 ms. Only the opening update reached 200 ms.

A separate held-wind grove fire matched the reference at steps 0, 1, 3, 6, 12, 24 and 48. The clock, parameters, weather, fields, pending inputs and physical ownership agreed after matching new native identities. Ten inventory effects were verified without reloading. Burning had ended by step 24 and the last smoke cleared by step 48.

[Compare water, memory and pauses](../research/grove/fields162.html)

### December 14 · Rebuilding fuel after local settlement changes

Compared `0c3df531` with `d33260ae` on separate copies of the same Folktails and Iron Teeth saves. Mac compute and effects archives and tracing were unchanged. No test suite ran during timing. Hitches are intervals between game updates, including work outside Wildfire. The table excludes requested captures. Rebuild heap is the median net change in managed memory across single steps that rebuilt the layout and had no recorded collection.

| Colony | One step median / p95 (ms) | Opening / longest later (ms) | Later measured fire median (ms) | ≥100 ms | ≥200 ms | Rebuild heap KiB | History reused |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 67.89 / 117.28 | 368.11 / 249.78 | 47.49 | 102/710 | 6/710 | 9,284 | 711 |
| Folktails after | 82.84 / 117.81 | 350.34 / 349.87 | 53.20 | 108/711 | 5/711 | 7,588 | 711 |
| Folktails repeat | 68.19 / 117.57 | 351.07 / 334.52 | 49.46 | 102/710 | 6/710 | 7,430 | 711 |
| Iron Teeth before | 63.27 / 96.66 | 333.60 / 184.00 | 34.12 | 22/455 | 1/455 | 4,932 | 460 |
| Iron Teeth after | 60.08 / 96.11 | 316.93 / 182.79 | 34.08 | 22/455 | 1/455 | 4,066 | 460 |

The registry now merges bindings for newly allocated slots into the previous immutable snapshot in Guid order. A tree can leave ground stock in a new generation without losing the original tree slots. A hidden or retired owner keeps its durable identity. Terrain and liquid material can be shared when a fresh comparison matches the observation behind the same published registry. The simulation still receives current liquid contact. A changed baseline forces a fresh map even on the step a building disappears. Harvest checks now look up only identities with a harvested slot in the ordered native states.

The verification build ran the full solver for 711 steps and checked 498 rest predictions, 67 wetness edits and 146 material batches. It independently compared 613 reused layouts and 585 reused native projections. Of 98 rebuilds, 84 retained the baseline. The first two dawns matched the earlier timed run. The third differed at three cells and their companion values at a single pine. Heat, flames, wetness, air and pending inputs agreed. The timed replay matched the earlier fields at all three dawns, including the final companion values. At the single hazard check one more candidate was inactive and one fewer was wet.

The original timed Folktails run had 97 single-step rebuilds, all at least 100 ms. The new one had 95, with 94 reaching 100 ms. Of those 95, 91 involved three or fewer requests for cells with a prior or incoming owner. The terrain and liquid baseline stayed in place on 82 rebuilds. In the new replay all 711 updates with fire work covered a single step. Both comparisons count intervals with garbage collection.

Excluding collections, the median for capturing bindings, checking the history association and preparing the consumer fell from 8.35 to 3.81 ms on Folktails rebuilds. Combined membership and planning fell from 34.56 to 33.39 ms. Rebuilds left 18% less net heap growth. Other work took longer. The median live settlement read during a rebuild rose from 29.19 to 33.08 ms and the median dispatch rose from 81.53 to 87.98 ms. The median full game interval during a rebuild went from 113.21 to 117.45 ms. The overall single-step median rose from 67.89 to 82.84 ms. This run does not show an improvement in responsiveness.

A repeat on the same new build matched the earlier fields at all three dawns. The overall median came back to 68.19 ms. Planning during rebuilds took 30.15 ms, with 7,430 KiB median net heap growth. Rebuilds still took 117.43 ms between game updates and 91 of 93 reached 100 ms. This repeat supports lower memory use during rebuilds. It does not show a consistent reduction in hitching.

In the Iron Teeth drought, both builds recorded 20 single-step rebuilds and 12 of those took at least 100 ms. All 20 kept the terrain and water baseline in the new replay. Net heap growth during rebuilds fell from 4,932 to 4,066 KiB. The overall single-step median fell from 63.27 to 60.08 ms. The median while flames were present rose from 84.95 ms across 62 samples to 93.83 ms across 69 samples. The Warden sprayed all five oaks in a different order at ages 26, 37, 49, 60 and 71. The last flame sample was at age 70, up from 63. The reserve read five at ignition and at dawn. All 75 active samples ran the complete solver. The different response timing limits comparisons between the two fires.

Use `scripts/qa/season/frames.py` on the private trial to reproduce the single-step counts. It excludes saves, screenshots and ambiguous multi-step updates. The new test covers interleaved updates, collections, incomplete profiles and older traces. The next target is the repeated live body read. It runs even when fuel stays unchanged and still accounts for most of the cost of capturing a settlement.

[When one tree changes](../research/grove/rebuild163.html)

### December 14 · Two clocks and the settlement read

Compared `51cd5fb2` and `d56c2f62` with the same Mac compute and effect bundles. Each replay starts from a fresh copy. Timed runs exclude concurrent test suites. The earlier Folktails repeat is included to show run-to-run variation. The opening interval includes startup work. Counts use all update intervals enclosing fire steps, excluding requested captures. The single-step percentiles include garbage collection. Rebuild heap measures the median net process heap change during measured stages in single-step rebuilds without a recorded collection. It cannot isolate thread allocations.

| Colony | One step median / p95 (ms) | Opening / longest later (ms) | Later measured fire median (ms) | ≥100 ms | ≥200 ms | Rebuild heap KiB | History reused |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 82.84 / 117.81 | 350.34 / 349.87 | 53.20 | 108/711 | 5/711 | 7,588 | 711 |
| Folktails previous repeat | 68.19 / 117.57 | 351.07 / 334.52 | 49.46 | 102/710 | 6/710 | 7,430 | 711 |
| Folktails after | 67.52 / 101.43 | 352.07 / 349.40 | 48.93 | 94/711 | 6/711 | 7,292 | 711 |
| Folktails worker trial | 67.77 / 101.24 | 351.34 / 234.79 | 48.38 | 87/711 | 5/711 | 7,282 | 711 |
| Iron Teeth before | 60.08 / 96.11 | 316.93 / 182.79 | 34.08 | 22/455 | 1/455 | 4,066 | 460 |
| Iron Teeth after | 51.56 / 95.14 | 284.46 / 182.50 | 29.04 | 19/455 | 1/455 | 3,866 | 460 |

In a separate independent audit, all 711 Folktails steps completed a fresh native check, 629 reused layouts matched full reconstruction and 598 fully reused projections matched fresh capture. The other 113 projections mixed new and previously matched bodies. Those steps confirmed 468,184 ordinary bindings. The diagnostic compared those captures with a new projection and used the full shader on every step, checking 502 quiet predictions, 75 wetness edits and 134 material edits. All 540,672 cells matched the previous replay at all three dawns. Final companion, air and pending data agreed. One ignition sample count differed for wetness, so this does not establish identical native water or plant behavior.

The final native body check on mixed reads fell from 5.80 and 5.63 ms to 2.66 ms in Folktails (122, 119 and 125 observations) and from 2.85 to 1.48 ms in Iron Teeth (21 and 22 observations). These are medians without requested captures or recorded collections. With an unchanged Folktails layout the full read and reread still averaged 29.64 ms. During the Iron Teeth burn five Warden sprays landed at ages 21, 31, 43, 54 and 65. Nine cells flamed at the sampled peak. The median interval with flames was 84.17 ms across 63 samples, previously 93.83 ms across 69 samples. Response timing varied.

The opt-in worker in `238ffe54` ran on a separate managed thread for all 92 guarded rebuilds. Every job overlapped projection and registry work. The worker read captured body facts, declarations, history, damage and the previous service's registrations under the dispatch guard. Median worker time was 7.60 ms, overlap 5.49 ms and remaining wait 2.13 ms. Across single rebuilds without capture or collection, the median of the sum of projection, registry and damage stages fell from 12.67 to 7.64 ms. The corresponding dispatch medians were 77.83 and 72.72 ms. The enclosing update medians were 100.83 and 100.73 ms (93 and 92 intervals). Two executions with different native changes cannot prove a reduction in visible hitching. The worker remains disabled outside explicitly requested experiments.

The worker replay matched the old serial reference at all three dawns, including final companion, air and pending data. The new serial control matched at the first two dawns. Its last checkpoint differed at three material cells belonging to one extra native pine. Air and pending data agreed. Neither run had a heat, wetness or transport difference at these checkpoints.

Local validation covered 2,584 native adapter tests, 475 Core tests, 117 Bun tests, 53 settlement checks, four burn checks, type checking, 379 blueprint checks and a dry deployment plan. The portable suite skipped 63 shader cases. The earlier hosted run failed to acquire a macOS runner before any checks started.

The [clock study](../research/grove/clocks164.html) shows additive average costs per interval without captures, multiple steps or recorded collections. Read includes capture and final reread. Preparation includes the previous snapshot, history, bindings, association, membership, rebuild work, planning and verification. Delivery includes dispatch and closure. The remainder includes other fire work, game work and waits. A zero preparation time assumes no overhead and unchanged other costs. It does not predict worker performance.

### December 14 · Memory and collection intervals

Compared the serial reference `f71cfd1c` with `f446f08c` on copied settlements using identical Mac compute and effects archives, the default one-second cadence and private stage and frame tracing. The damage worker was off in both. No test suite ran during timing. See [the interactive comparison](../research/grove/heap165.html).

The first diagnostic tried substituting a template name for the instance name. That failed on a blueberry bush with Unity’s `(Clone)` suffix. Keeping the instance spelling matters for existing material histories. In `0851e400` the first observation still reads the Unity name. On later guarded reads the live template can confirm the identical string or the original with one clone suffix. Ordinary template identity is authoritative for that comparison. A mod that only renames the Unity object could still cause the independent check to disagree. A per-walk token also replaces the array previously allocated to pass verified plant readings into the lifecycle observation.

A separate Folktails verification run with those changes checked 2,645,613 names against Unity. Every one of the 711 dispatches completed the full native audit, including 620 comparisons with full layout reconstruction and 1,652,207 paired plant readings. It ran the shader on all 711 steps, verifying 496 rest predictions, 76 wetness batches and 139 material batches. The timed and verification runs agreed with the previous serial run at the first two dawns. At the third, a single extra pine in the reference accounted for three changed material cells. Heat, wetness and transport were identical at all three dawns. Final air and pending data matched.

`f40eb2ca` added reusable sets for the four large material indexes. Fresh permission, known identities, selected identities and contributing owners all clear in a finally block, including on a rejected plan. The planner keeps the backing capacity for the session. This trades some resident memory for less repeated allocation. Each material contributor is now visited by index.

| Replay | Routine / capture KiB | Rebuild / handoff KiB | Median / p95 ms | ≥100 ms | ≥200 ms | With GC | ≥200 ms with GC |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 1,128 / 792 | 7,292 / 1,100 | 67.52 / 101.43 | 94/711 | 6 | 6 | 5 |
| Folktails after | 864 / 540 | 6,400 / 300 | 74.28 / 111.66 | 92/711 | 5 | 4 | 4 |
| Iron Teeth before | 876 / 740 | 3,866 / 852 | 51.56 / 95.14 | 19/455 | 1 | 1 | 0 |
| Iron Teeth after | 708 / 584 | 3,236 / 300 | 50.69 / 94.72 | 15/455 | 1 | 0 | 0 |

Net heap growth during measured stages uses single-step update intervals without a capture request or recorded collection. Routine steps reused the fuel layout and native projection. The rebuild column includes all layout rebuilds. Stage medians need not add to the total. Memory is process-wide. This is neither a count of allocated bytes nor a measurement of retained memory after a collection. Time percentiles use single-step intervals including collections. Counts include all intervals with one or more fire steps, excluding requested captures. The observer records the collection count between game updates and cannot time the stop itself.

The Folktails mean read plus recheck on unchanged layouts went from 29.64 to 28.12 ms. The longest later update fell from 349.40 to 228.36 ms. Both had a recorded collection. Both replays had 88 updates of at least 100 ms without a collection. Median fire dispatch moved from 42.90 to 41.81 ms, but the full interval rose from 67.52 to 74.28 ms. Fewer collections during this run do not establish a lasting change in frequency or a fix for the hitch.

Iron Teeth Wardens sprayed at fire ages 17, 30, 40, 52 and 64 with nine burning cells at the sampled peak and the last sampled flame at age 63. The median single-step interval with flames was 84.13 ms across 62 samples, previously 84.17 ms across 63. No collection was recorded during the 455 measured fire intervals, but the first was still 299.95 ms.

After the set reuse change, a held-wind factory replay passed 48 independent full native audits and all ten inventory effects. Physical material and field checks passed at steps 0, 1, 3, 6, 12, 24 and 48 after accounting for new native identities. The original 46 mod files matched their starting hashes after each trial.

Local tests passed for 2,598 native adapter cases, 475 Core cases, 117 Bun cases, 53 settlement checks and four burn checks. Type checking, the 379 blueprint check and the dry deployment plan passed. The portable suite skipped 63 shader tests.

#### Native change notifications and read costs

The installed soil simulators expose per-cell flags for moisture and contamination changes since the last native tick. Their native services consult those arrays when publishing values. These flags are transient. Multiple native ticks can occur between two fire steps. The public services provide cell queries. The water map copies the current columns, using the column-change indicator to decide whether to copy counts. An unchanged column count does not establish unchanged depth. Water simulation reads its registered sources and queued water changes during parallel scheduling. Wildfire already coalesces terrain notifications and listens for cutting and stock changes on specific components.

The `c7e57cc3` probe attached to inventory stock and enablement, yield additions and decreases, cutting, growth completion, death and reversal. Every callback set a flag only. The next observation drained those flags, compared the same retained IDs against the normal complete body and lifecycle readings, subscribed to arrivals and unregistered departed bindings. This was a coverage experiment. It did not skip any validation. The listener was absent from a non-drill build even when the environment flags were set. The native test suite and 55 settlement checks passed.

After the first sample, 710 Folktails comparisons covered 2,944,193 retained body observations, 44 arrivals and 44 departures. Of 1,306 retained body observations with at least one event, 1,297 had a matching material or lifecycle difference. No such difference was missed. All 230,605 partial-growth-only differences were silent. These are repeated observations of the settlement, not counts of unique entities.

In a separate Iron Teeth incident, 461 observations gave 460 comparisons covering 1,082,364 retained body observations, two arrivals and six departures. The probe found 125 notifications by body and interval, 124 material or lifecycle changes and zero misses. All 17,495 partial-growth-only differences were silent. The five Warden sprays landed at fire ages 17, 28, 40, 51 and 62. The replay included nine flaming cells at the sampled peak. The final native update advanced beyond the ordinary timed window. These event counts cover the full sequence, including that last observation.

The next useful split is to maintain membership and dirty owner IDs between settled ticks, read continuously changing fields and partial growth separately, and compare the result against independent full captures. A notification can be unrelated to the specific changed field on a body. Treat event coverage as evidence about this replay only. Preserve native writes at settled boundaries, and take a full read on load, save or invalidation.

The separate timed Folktails run averaged 28.12 ms in native capture plus recheck, 10.33 ms preparing state including the previous snapshot and 3.97 ms in dispatch and closure across 617 unchanged-layout samples. Across 90 rebuilds those means were 37.11, 32.83 and 7.52 ms. For 62 Iron Teeth flame samples the means were 17.31, 12.79 and 25.78 ms. The read includes validation, conversion and comparison of native data. These are not raw memory bandwidth measurements. Timings exclude requested captures and recorded collections. The 28.12 ms read on unchanged Folktails layouts included 4.88 ms in environmental capture, 18.16 ms in the body pass, 1.77 ms elsewhere in the initial capture and 3.32 ms in the recheck (rounded independently). The body pass includes ownership and template checks, mutable stock and yield reads, and the registry traversal.

### December 14 · Event-driven plant readings

Compared the previous settlement timings at `4100d5a7` with the opt-in plant experiment at `35ce2bc1`. Both used the same Mac compute and effect bundles. Each run began from a separate copy. The Folktails window covers 711 steps and Iron Teeth covers steps 523–982. The independent checks ran separately from the timing runs.

The trial listens for changes on eligible plants and reuses the stock, component and yield checks only on a guarded walk of the accepted body list. It checks the identity, placement, template and active remnant model and still reads growth and mortality. A notification or the rotating one-in-sixteen cohort requires a full check. Full discovery applies to new bindings and independent reads. A silent change can still matter before its next audit. The plant experiment stays out of normal builds.

| Replay | Same layout object ms | Rebuilt object ms | Median / p95 ms | ≥100 ms | ≥200 ms | With GC | ≥200 ms with GC |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Folktails before | 18.16 | 22.12 | 74.28 / 111.66 | 92/711 | 5 | 4 | 4 |
| Folktails after | 12.94 | 20.29 | 67.64 / 109.68 | 86/710 | 4 | 3 | 3 |
| Iron Teeth before | 7.50 | 11.31 | 50.69 / 94.72 | 15/455 | 1 | 0 | 0 |
| Iron Teeth after | 6.31 | 9.93 | 50.69 / 83.33 | 9/455 | 1 | 0 | 0 |

Object times are means in milliseconds for the initial body pass, including registry validation. They exclude requested screenshots, multiple steps and intervals with a recorded collection. Single-step median and p95 include collections. Threshold and collection counts cover all intervals containing fire steps except requested screenshots. The flame sample uses an observed positive flame count on the same tick. It overlaps the layout groups. Reproduce the split with `frames.py` and the counters with `rest.py`. See the [season replay notes](../../scripts/qa/season/README.md).

The timed Folktails run reused 1,558,215 of 1,669,061 paired plant readings. Average capture plus recheck on a retained layout fell from 28.12 to 22.96 ms. Of that, the body pass fell from 18.16 to 12.94 ms. Environment capture took 4.63 ms, other initial checks 1.82 ms and final verification 3.56 ms. Preparing state took 10.61 ms and dispatch plus closure 3.92 ms. The 88 cleanly timed rebuild intervals still averaged 111.65 ms overall. Despite fewer 100 ms intervals, total excess time over 100 ms grew from 1.34 to 1.59 seconds. The longest interval included startup at 381.93 ms. All three later single-step intervals at or above 200 ms included a collection.

The first two timed checkpoints matched the earlier fields. On day 454 six packed material cells and their companions differed. At the first base, the control had a dead pine with no logs and the trial had a growing pine. The other base had a growing oak in the control and a dead oak with no logs in the trial. The new comparison reports these base records even when the cut remnant has lost its fire owner. No heat, wetness or transport cells differed. Pending data matched. The ignition sample counted two wet candidates instead of one. The roll and outcome agreed. These runs do not establish identical settlement behavior.

Iron Teeth reused 108,378 of 118,069 paired readings. Five sprays landed at fire ages 19, 29, 42, 53 and 65. Nine cells flamed at the sampled peak. The last recorded flame was at age 64. Water reserve was five at ignition and again at dawn. The median update with sampled flames fell from 84.13 to 79.94 ms. Over 63 such single-step intervals the mean read plus recheck was 14.16 ms, preparation 10.98 ms and dispatch plus closure 24.29 ms. Within that last group the delta readback timer averaged 15.52 ms compared with 15.88 ms across 62 prior samples. The timer covers the counter, GPU synchronization, transfer and conversion. Shader submission averaged 0.016 ms in both. These elapsed times do not isolate kernel execution or memory bandwidth. The response order and timing varied. Each build had one timed replay per settlement.

In a separate Folktails run with independent projection checks and the full shader, 501 quiet predictions, 77 wetness edits and 133 material edits passed. The full read matched on 599 reused projections and 112 mixed captures. All 628 retained layouts matched reconstruction. On completed passes, 1,570,495 of 1,683,124 paired plant readings used the shortcut. Another 109,642 uses occurred on walks that fell back to a rebuild. Every use was compared with the live plant. All 540,672 cells matched the previous timed control at days 452, 453 and 454. Final companion, air and pending data matched.

A separate held-wind factory replay ran 48 steps with the full audit. The trial took 57,827 shortcuts on completed walks and 31,860 on walks that fell back. All ten inventory effects passed. At steps 0, 1, 3, 6, 12, 24 and 48 the fields, companion, slots and pending commands matched the earlier factory control. The physical owner comparison accounted for new identifiers on newly created stacks, wheat and oaks. All 46 original mod files matched their starting hashes after each replay.

Local validation passed for 2,598 native adapter tests, 475 Core tests, 117 Bun tests, 60 settlement checks, four burn checks, type checking, 379 blueprints and a dry deployment. The portable suite skipped 63 licensed shader cases. The Mac playtests used the actual compute bundle. These tests do not cover other platforms or arbitrary mod interactions.

See [Listening to the grove](../research/grove/stream166.html) for the sample sizes and full timing split.

### December 14 · Timing overhead and the workday

Compared three successive copies of the same unmodified 100-beaver Folktails settlement, on the Mac with the same compute and effects bundles. All use the plant experiment and the same 711 steps. The first is the timed plant trial above. The second keeps the messages but drops per-stage timings, heap samples and the associated diagnostic counters. The third uses `WildfireQuietTrace=true` with just frame tracing and plant reuse. Its recorder writes a paired file on exit. The frame sampler, collection count, internal clocks, season observer, safety checks, event logs and normal game logs remain. This is a timing experiment, not a change to how the public package behaves.

| Trial | Wildfire lines | Median / p95 ms | Dispatch median ms | ≥100 ms | ≥200 ms | First two work hours ≥100 ms | After work ≥100 ms |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Stage + logs | 14,487 | 67.64 / 109.68 | 36.43 | 86/710 | 4 | 11/39 | 2/155 |
| Logs | 13,072 | 67.53 / 109.56 | 33.23 | 81/709 | 5 | 10/37 | 3/155 |
| Buffered | 60 | 67.69 / 109.63 | 35.12 | 87/710 | 4 | 11/39 | 1/155 |

Median, p95 and workday windows include only updates with one fire step. Whole-run threshold counts include multiple steps. All exclude requested captures and include collections. Use `frames.py TRIAL 0 711` and `workday.py TRIAL` as described in the [replay notes](../../scripts/qa/season/README.md). The normal cadence gives three fire steps per five native ticks. The save opens 351 ticks into day 452. Day 453 starts on native update 417, which includes step 250. The installed working hours service starts the shift at the beginning of daytime. This colony’s saved working fraction is two thirds of a day, so the first two hours cover native updates 417–480 and after work starts on update 929. The observer slows for the dawn checkpoint. Other differences between runs include harvest order and timing.

The stage comparison retained 13,072 Wildfire lines (6,574,575 message bytes). The buffered mode kept 60 (8,398 bytes), down from 14,487 (6,970,108 bytes) with full tracing. Counts include lines beginning with the Wildfire event prefix, excluding newlines and unrelated Unity output. Removing the probes did not produce a consistent improvement in median or 95th percentile interval. Excess above 100 ms across updates containing fire steps was 1.59, 1.46 and 1.51 seconds respectively. The longest quiet interval with fire work reached 409.86 ms and included a collection. On updates without fire steps, the quiet median was 16.65 ms and the longest interval was 41.72 ms. Timing varied. With one replay per setting, these data argue against logging being the dominant cause of the recurring pauses here. They do not isolate the cost of individual log calls.

In the fully traced replay, 81 of 85 single-step intervals reaching 100 ms included a fuel layout rebuild. Of 89 rebuilds, 83 involved requests touching one to three cells with prior or incoming owners. Ten of the 11 slow single-step intervals in the first two working hours rebuilt after a membership change. The second replay had ten slow intervals in that window, nine involving membership and one inventory. The preceding hour had none in either. The quiet run intentionally lacks rebuild classification. One 2.60 s interval in the second replay contained no fire step and no recorded collection. We do not know its cause. No unmodified-game control was run. The live observer found this settlement playable with brief interruptions, especially at the start of work. This does not establish performance at larger scales or under sustained fire.

The two new replays had matching packed cells and transport across all three saves, and matching final companion fields and pending changes. Compared with the full trace, each had a growing oak where the full trial had a dead oak with zero logs on day 454. That accounted for three changed material cells. One dead vegetation sample replaced an inactive one at the ignition opportunity, with the same roll and result. All 46 installed mod files matched after each trial. Local checks passed for 2,598 native adapter tests and 62 settlement checks. Quiet, normal and stage builds compiled cleanly. Only the quiet drill contained the dispatch recorder. The normal build still contained routine logging and excluded the plant trial even when those environment flags were supplied.

The cost of local changes is a separate opportunity. [Late Game Performance](https://github.com/timbermods/LateGamePerformance/blob/main/TECHNICAL.md) describes abandoning the district list cache in favor of individual building results. [T3MP’s active index](https://github.com/toropippi/Timberborn-More-More-More-Performance-Mod/blob/main/src/T3MP/Runtime/TickFrontier.cs) keeps the original traversal order. [TimberPerf](https://github.com/FezVrasta/timberperf/blob/main/TimberPerf/FrameFixes.cs) delays behavior log formatting. [Performance Plus](https://steamcommunity.com/sharedfiles/filedetails/?id=3830961792) describes selective invalidation of affected path and tree queries. We reviewed these approaches without installing or importing them. Test a small set of changed owners against full reconstruction before replacing broad rebuilds. Preserve ordering, inventory transfers and the current native decision boundary.

### December 14 · Recorder-only control and standalone load

The [native frame recorder](../../scripts/qa/baseline/README.md) built at `2c89f47a` has no assembly reference to Wildfire. A clean Folktails load from the pinned unedited 100-beaver save succeeded with just the recorder. The first attempt to add Wildfire stopped during Fire Bell prefab import. The separate asset preview had loaded materials from both factions, concealing a dependency on Iron Teeth paper and white plaster. We discarded that attempt. At `a9e0e9c2` the Fire Bell uses the Folktails equivalents in both the source mapping and the checked-in model. Decoding the before and after protobufs established equality after substituting those three material slots. The other meshes were also checked for cross-faction atlas names. This verifies asset loading and preserves authored geometry. It does not judge the new surface appearance at close range.

The replacement Wildfire run used the ordinary development branch adapter with development commands disabled, no projection experiments, no extra stage probes and normal logging. The Mac game version was 1.1.2.9. Each run used an independent copy of the same save, the recorder built from the same source with a different trial path and the same 1920 × 1080 display with vertical sync enabled. Both requested game speed 3 and ran until day 454. There were no requested screenshots, saves or speed changes during sampling. The comparison verified staged hashes and enabled mod lists. The shared launcher restored all 46 original mod files and verified the three optional mod settings after the sessions.

| Updates | Build | Count | Median ms | p99 ms | Longest ms | ≥50 ms | ≥100 ms | ≥200 ms |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Full run | Recorder | 16,916 | 16.67 | 17.71 | 74.90 | 1 | 0 | 0 |
| Full run | Wildfire | 14,269 | 16.67 | 84.26 | 251.49 | 713 | 97 | 7 |
| First two working hours | Recorder | 912 | 16.67 | 17.53 | 31.10 | 0 | 0 | 0 |
| First two working hours | Wildfire | 739 | 16.68 | 100.75 | 250.71 | 39 | 11 | 1 |
| After work | Recorder | 3,655 | 16.66 | 17.92 | 18.82 | 0 | 0 | 0 |
| After work | Wildfire | 3,163 | 16.66 | 68.03 | 227.41 | 155 | 4 | 1 |
| Matched fire ticks | Recorder | 711 | 16.79 | 17.69 | 33.79 | 0 | 0 | 0 |
| Matched fire ticks | Wildfire | 711 | 67.86 | 199.82 | 251.49 | 711 | 97 | 7 |
| Matched intervening ticks | Recorder | 474 | 16.79 | 17.77 | 74.90 | 1 | 0 | 0 |
| Matched intervening ticks | Wildfire | 474 | 16.79 | 18.71 | 76.71 | 1 | 0 | 0 |
| No native tick | Recorder | 15,731 | 16.66 | 17.71 | 46.22 | 0 | 0 | 0 |
| No native tick | Wildfire | 13,084 | 16.66 | 18.84 | 74.45 | 1 | 0 | 0 |

All interval counts include collections. Each replay covered 1,185 native ticks. The hourly chart covers only the complete day 453. The other opening and closing intervals count toward the full run. A matched interval must include the same single native tick on both sides. A scheduled fire step occurs when the integer part of three fifths of the tick count advances. This gives the control matching time points without simulating fire. Each of the 711 Wildfire dispatches must fit the measured update interval containing its expected tick. Multi-tick intervals still count in full and time-of-day summaries.

At all 711 scheduled ticks the Wildfire interval was longer than its paired control, with a median difference of 51.20 ms. The median paired difference at the other 474 native ticks was under 0.01 ms. The control contained a single interval above 50 ms, on an intervening tick. All 97 Wildfire intervals at or above 100 ms fell on fire steps. Of those, 94 included one of the 96 fuel layout rebuilds. The other three included a recorded collection. The first two working hours had 11 such intervals, ten involving membership and one inventory. The 39 fire steps during those hours had a median interval of 84.04 ms compared with 16.79 ms at the corresponding control ticks. No ignition occurred. These observations narrow the timing to scheduled work even in a colony without fire. Rebuilds are associated with most of the long pauses, but other fire steps also cost time.

The total elapsed time was 282.13 s with the recorder and 282.81 s with Wildfire. The runs produced 16,916 and 14,269 measured intervals. The all-frame median was 16.67 ms in both. Six of the seven Wildfire intervals at or above 200 ms included a recorded collection. The opening fire step took 250.44 ms without one. The seventh collection fell in a 199.82 ms interval. The control had no recorded collection. Local validation included six comparison checks, 134 Bun tests, type checking and a standalone load with only the recorder and Wildfire in the staged scripts folder.

See [the interactive comparison](../research/grove/baseline168.html). This is a pair of normal settlement replays on one Mac. The population, work decisions, native timing and rendering may diverge after loading. A wall interval measures elapsed time between recorder callbacks. It cannot isolate CPU time, GPU work or presentation latency. The experiment does not cover a sustained burn or larger colonies.

### December 14 · Smaller fuel rebuilds in the 100-beaver settlement

Compared the preceding Wildfire recording with the same normal build settings at `984ba490`. Both used a separate copy of the same unmodified Folktails save on the Mac, with just Wildfire and the recorder. The new run covered 1,185 native ticks in 282.736 seconds and 14,281 intervals. All 711 scheduled steps and all 474 intervening ticks matched the original recorder control. Neither Wildfire run ignited a fire.

When a projection changes, the registry takes the affected cells from the old and new footprints. Each cell already holds all its contributors, including those covered by other structures. Only entries shared with the previous publication can keep their old contributions. New and changed projections add their current slots before resolving overlaps. The ordinary first capture and independent reconstruction still visit all projections.

On a changed entity list, the previous body at the same position can guide a fresh check. This requires the very same native entity, ordinary admission, live bindings and matching current facts. A different position or a failed check falls through to discovery. In the new timing run 281,687 bodies were rechecked directly across 119 mixed captures. A further 197,544 were in prefixes that had already been checked during the same dispatch. A mixed capture can still leave the fuel map unchanged.

| Update group | Build | Count | Median read + recheck ms | Median membership + plan ms | Median interval ms | ≥100 ms | ≥200 ms |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Rebuilt | Prior | 96 | 37.95 | 33.32 | 111.09 | 94 | 5 |
| Rebuilt | Local | 93 | 35.68 | 29.40 | 101.37 | 92 | 4 |
| Reused | Prior | 615 | 28.04 | 5.43 | 67.48 | 3 | 2 |
| Reused | Local | 618 | 27.27 | 4.55 | 67.72 | 4 | 4 |
| First two hours, rebuilt | Prior | 11 | 36.61 | 33.09 | 101.14 | 11 | 1 |
| First two hours, rebuilt | Local | 11 | 33.72 | 29.36 | 100.85 | 11 | 0 |

Each interval contained one scheduled step. Stage pairs are added within each step before taking the median. The interval includes time outside those stages. Across all updates, 97 and 96 reached 100 ms. The cumulative excess over 100 ms fell from 2,011.1 to 1,438.4 ms. The longest interval rose from 251.49 to 263.51 ms. Among all 39 scheduled steps in the first two working hours, 11 and 12 reached 100 ms. The extra one included a collection on a step that reused the map. For all 711 scheduled steps, the medians were 67.86 and 68.27 ms. The original recorder alone measured 16.79 ms. Shorter rebuilds in this pair did little for the frequency of pauses. The workload changed slightly, with 59 versus 57 membership events and 23 versus 22 harvest rebuilds.

A separate held-wind factory fire ran all 48 steps with independent projection checks. It completed ten inventory effects. At steps 0, 1, 3, 6, 12, 24 and 48, cells, air, companion fields, slots and pending changes matched the earlier factory control. The physical ownership comparison allows new identifiers for the same new stack, wheat or oak at the same site with the same stock. There were 32,226 direct rechecks across 19 captures.

In a separate unedited colony replay, all 711 steps ran the full shader. The audit checked 496 quiet predictions, 77 wetness edits and 138 material edits. Independent native checks passed on 592 reused projections and 119 mixed reads, including 279,444 direct rechecks on mixed reads. Against the earlier full-day reference, packed cells and transport matched at days 452 and 453. On day 454 the reference had a dead pine with zero logs at (57, 87, 5), where the trial had a pine without the dead marker. Three of 540,672 material cells differed and the companion fields differed. Heat, burning, wetness, transport and pending inputs matched. The ignition sample counted one fewer dead plant and one more wet candidate with the same roll and no ignition. The two colonies did not end in identical states.

### December 14 · First update after loading

The two normal 711-step runs both reported `FirstRead` on fire tick 1, at native tick 2. The intervals lasted 250.44 and 263.51 ms with no observed collection. In the latter run material planning took 88.56 ms and delivery 25.89 ms. Medians for the 89 later rebuilds without a collection were 23.10 and 0.42 ms. This compares scheduled work before ignition. It does not measure the first appearance of flames.

At `9539d167` the opt-in trial ran one extra full read, layout preparation and recheck before publishing a new fire world. It rejected any requested material handoff. The first real dispatch still read the colony and made its own decision. Both variants ran 30 native ticks with 18 scheduled steps and the same inputs as above. We ran normal then prepared, then prepared then normal.

| Trial in order | Scene load ms | Extra preparation ms | First plan ms | First dispatch ms | Delivery ms | First interval ms | Following 17 median ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Normal | 11,811 | 0 | 89.15 | 179.78 | 23.85 | 240.97 | 84.62 |
| Prepared | 12,277 | 228.27 | 25.00 | 131.22 | 27.44 | 200.30 | 84.10 |
| Prepared | 12,126 | 217.32 | 25.03 | 127.86 | 24.73 | 192.87 | 75.31 |
| Normal | 12,002 | 0 | 92.33 | 186.84 | 24.70 | 249.88 | 84.13 |

The plan is part of dispatch. The game reports total scene load, which includes preparation and other variable work. No opening interval recorded a collection. Among the next 17 steps each normal run had a collection and each prepared run had none. This short sample cannot establish a lasting effect on collections. In both prepared trials the first live read detected a membership change. The load-time pass reduced first-step work, but cost more during loading than it saved on that step. No production build uses the extra pass. A better candidate is retaining immutable results of initial world formation and validating changed bodies at the first settled tick. Delivery and beaver checks also have first-use costs. We did not try running those effects during loading.

All seven native replays restored the 46 installed files. The standalone runs restored the optional mod settings. Local validation passed for 2,599 native adapter tests, 475 Core tests, 134 Bun tests, type checking, 63 season checks and nine comparison checks. The portable suite skipped 63 licensed shader tests. We checked the trial method was present in the requested experimental DLL and absent from the normal DLL.

See the [fuel comparisons](../research/grove/baseline168.html#local) and [opening steps](../research/grove/baseline168.html#startup). The [recorder instructions](../../scripts/qa/baseline/README.md) describe both experiments.

### December 14 · Scheduling fuel work between game ticks

The normal native clock adds 600 ms per settled tick. Each whole second advances fire once. From phase zero the first six steps land on native ticks 2, 4, 5, 7, 9 and 10. The paired trial uses a 1,200 ms interval on the same stock native clock. This changes the pace of every step-based process. Native time continues to advance while the player waits for the next fire step. There is no machine-dependent change to simulation time.

The optional registry experiment starts one private copy of the existing entity and cell dictionaries and advances it by up to 512 records on each rendered update. Published values are immutable. A baseline-only refresh with the exact same maps can transfer unfinished work. A replacement takes the private copy at most once, finishes any remainder and then applies the observed edits. Independent reconciliation and restored bindings invalidate previous work. No ignition, damage, inventory reading, flood contact or other decision is scheduled early. The separate terrain baseline scan remains in place. The fixed row cap bounds the loop count. It cannot guarantee a wall-clock deadline or prevent an allocation or collection.

The [recorder](../../scripts/qa/baseline/README.md) checked the native time, dispatcher and game version across 1,185 ticks of each private 100-beaver Folktails replay on the Mac. The table includes collections. The first row is the preceding normal run. The next two are the sliced run at `994d4a9a` and the paired run at `4daf2692`. Neither experiment is enabled in a regular build. Each arm had a single measured run with no concurrent test suite or ignition.

| Preparation and clock | Frames | Fire steps | Fire median ms | Rebuilds | Rebuild median ms | All ≥50 ms | All ≥100 ms | All ≥200 ms | Longest ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Normal, 3 in 5 | 14,281 | 711 | 68.27 | 93 | 101.37 | 712 | 96 | 8 | 263.51 |
| Sliced, 3 in 5 | 14,294 | 711 | 67.61 | 91 | 101.44 | 714 | 82 | 5 | 250.50 |
| Sliced, 3 in 6 | 14,562 | 592 | 74.90 | 89 | 100.81 | 593 | 90 | 6 | 313.90 |

With ordinary timing the sliced trial had 237 one-tick and 473 two-tick gaps between successive fire steps. The respective medians were 11 and 25 recorded frame intervals. With the paired clock all 591 gaps were two ticks with a median of 25 intervals. The opening copy took 27 batches, including preparation before the first scheduled step. Of the 91 rebuilds, 52 copies were complete in advance, and 1,118,322 of 1,244,669 rows were ready overall. On the paired clock 47 of 89 copies were complete but 1,150,738 of 1,217,413 rows were ready. The fraction of rows prepared and the fraction of complete copies measure different things. Small updates other than rebuilds changed 94 maps in each trial.

The 4,465 batches during the first replay accounted for 276.36 ms, including one 136.98 ms outlier. The largest other batch took 0.42 ms. In the paired replay 4,637 batches accounted for 148.11 ms, with a peak of 0.48 ms. Timing uses elapsed time inside preparation, including coincident stalls. The per-step maximum does not identify the exact frame or establish the cause. Both runs had seven or fewer collections. The sums of time beyond 100 ms per update were 1,317.8 ms and 1,266.0 ms. Fewer opportunities for a pause and a more regular cadence did not reliably shorten individual pauses. A dynamic deadline on this copy loop alone has little room to help. Keep fire timing independent of frame load and focus on the live body capture and remaining planning work.


#### What the comparison skips

In the sliced 3-in-5 run, 620 steps reused the fuel layout including 94 with local replacements. The other 91 needed a new layout. Reuse still requires the current observation. The median combined capture and recheck took 26.90 ms on reuse and 34.66 ms on a rebuild. Among reused steps the separate medians were 17.16 ms for live objects, 4.84 ms for environmental capture and 3.10 ms for environment verification. These medians do not sum to the median total. The terrain refresh visited 16,384 columns once and zero on the next 710 steps. Verification still checked the packed terrain across the grid every step. Water and soil are sampled each time. Motion within the same liquid span and contamination class can leave the static layout intact while the current conditions still reach the fire simulation.

#### Checking the active fire

The [clock comparison](../research/grove/cadence170.html) also shows frames from two private factory copies with steady wind. Both completed all 48 independent native checks and recorded ten inventory effects each. At fire steps 0, 1, 3, 6, 12, 24 and 48, all 540,672 cells agreed on heat, burning and air transport. The normal game tick counts were 0, 2, 5, 10, 20, 40 and 80. The paired counts were 0, 2, 6, 12, 24, 48 and 96. Both had ten burning cells at step 6 and two at 12. By step 24 smoke remained without flames and by step 48 both were clear. This compares equal fire steps under fixed wind. Extra travel, weather changes or suppression between steps can still alter a live outcome. The renderer eases toward its targets each frame. The stills do not establish smoothness in motion.

Local validation passed 2,605 Timberborn adapter tests, 134 script tests, type checking and 75 Python baseline and season tests. After the four runs all 46 original mod files matched their preflight hashes.

### December 14 · Who can tell us the fuel list changed?

The separate [membership and plant trial](../research/grove/changes171.html) measures whether messages can help us find changes. The [recorder commands](../../scripts/qa/baseline/README.md) include the exact comparison and scope. No experimental listener is enabled on an ordinary build.

#### Lessons from other mods

- [ModdableTimberborn’s tracker controller](https://github.com/datvm/TimberbornMods/blob/8f4b283d052aa56b72b28cc98df13adce46cd817/ModdableTimberborn/EntityTracker/EntityTrackerController.cs#L3-L36) distributes entity lifecycle callbacks to multiple trackers. [Timberbot](https://github.com/abix-/TimberbornMods/blob/7b8d5de8d266b2253741bd786580f0f586de2d5e/timberbot/src/TimberbotReadV2.cs#L2152-L2176) maintains lists of buildings and natural resources with those callbacks. Our experiment compares initialized and deleted references against actual changes to admitted fuel owners, including replacements with the same ID. It counts an unrelated event separately from a missed change.
- [TimberPerf](https://github.com/FezVrasta/timberperf/blob/dc90ac725c4f5880766a86ac2f7132f65d7229f4/TimberPerf/GoodsCounts.cs#L17-L117) versions inventory and rule changes. Wildfire gives each reader its own observation of a source revision. The callback advances the revision. Keeping an observation taken before the read prevents an intervening notification from getting cleared when the read completes. Dropping a failed read leaves the earlier observation intact. A different source invalidates even an equal revision.
- [Late Game Performance’s hauling cache](https://github.com/timbermods/LateGamePerformance/blob/99a4950a3121508afaa522629957d9eb9f33fabc/source/HaulCache.cs#L16-L81) illustrates how changes elsewhere in a district can invalidate a broad cache. [Its plant hooks](https://github.com/timbermods/LateGamePerformance/blob/99a4950a3121508afaa522629957d9eb9f33fabc/source/GrownTrees.cs#L334-L377) also cover resets, zeroing and other yield writes. On watched plants we still check current amounts, goods, enablement, component membership, placement, identity and lifecycle state. A rotating sixteenth of the eligible plants receives a full inspection on each walk. This remains experimental because changes to a modded declaration or binding could still be silent.
- [Timberbot’s resumable capture](https://github.com/abix-/TimberbornMods/blob/7b8d5de8d266b2253741bd786580f0f586de2d5e/timberbot/src/TimberbotReadV2.cs#L2507-L2589) can yield between batches. That approach suits diagnostics. A fuel decision must still use the settled colony at the moment of dispatch.

These are source comparisons. No third-party mod was added or tested for compatibility. The independent-reader tests exercise a small C# type inside the adapter. Timberborn Lab, its SDK and the user’s installation do not acquire a new dependency.

#### Colony replay on the Mac

At `b5c2ff85` the recorder ran with only Wildfire enabled on a fresh Folktails copy. Game version 1.1.2.9, display, working hours, 1,185 native ticks and 711 dispatches matched the earlier recorder baseline. The comparison is against the earlier ordinary build used for the local fuel update study. The trial checks event coverage in parallel with the normal membership decision, uses the guarded plant shortcut and does no incremental registry copying. Neither replay had an ignition.

| Counts over 710 intervals after the first sample | Arrivals | Departures |
| --- | ---: | ---: |
| Native lifecycle events, coalesced per reference and direction | 49 | 46 |
| Observed changes on the fuel map | 42 | 42 |
| Fuel changes without the matching event | 0 | 0 |

The fuel list began and ended with 4,147 entries. A change occurred in 55 intervals. Eight more intervals had events outside the set of admitted owners. Of 92 layout rebuilds, the first encountered difference was membership on 55, harvest on 22 and inventory on 14. One was the opening scan. The plant shortcut matched 1,540,132 times on completed walks and 181,974 times during rechecks on 124 steps. The latter counts can include a fallback that keeps the same final fuel layout.

| Median ms, including collections | Earlier | Trial |
| --- | ---: | ---: |
| Capture and verification with layout reuse | 27.27 | 27.30 |
| Capture and verification during rebuild | 35.68 | 35.98 |
| Whole interval with layout reuse | 67.72 | 67.47 |
| Whole interval during rebuild | 101.37 | 100.69 |

Of 14,426 intervals, 87 reached 100 ms, including 84 rebuilds. The earlier 14,281 intervals had 96, including 92 rebuilds. Both runs had 712 intervals of 50 ms or longer. The maximum went from 263.51 to 268.27 ms. The trials include different work and collection counts. The extra protections on plant readings and the comparison probe together leave little evidence of a typical improvement. Keep the experiment disabled. Membership notifications can identify candidate edits. A future implementation should test whether those candidates let us avoid planning unaffected owners and should still cover eligibility changes without native creation or deletion.

#### Factory fire and validation

Two private steady-wind replays with full projection validation ran the normal clock. At `fae9bac5` the recheck used 18,717 plant shortcuts across 16 steps. After additional live yield checks at `6783fd02` the same window used 18,714 across 16 steps. Both independently checked every shortcut, passed all 48 native audits and completed ten inventory effects. Compared with the earlier 3-in-5 factory replay, all 540,672 cells matched on heat, burning and air transport at steps 0, 1, 3, 6, 12, 24 and 48. These are correctness runs. During the second run local tests also ran, so its timing is excluded.

Local validation passed 2,608 Timberborn adapter tests, 134 Bun tests, type checking, 14 recorder tests and 64 settlement checks. The separate native change observation build compiled. The recorder restored the optional mod settings. All 46 original mod files matched their starting hashes after each trial.

### December 14 · Vertical farm coverage

The opening copy of the 100-beaver Folktails recorder settlement had 1,902 tree records over 1,902 distinct horizontal positions. The Iron Teeth Warden input had 168 over 168. This counts records matching the six tree templates in the fuel catalog, including any dead trees or remnants. Neither input puts multiple tree roots at the same horizontal position. The earlier oak on elevated terrain exercises root height alone.

[VerticalTreeFarmTests](../../tests/Wildfire.Timberborn.Tests/VerticalTreeFarmTests.cs) models a 15 × 15 footprint with eight tiers at three-cell spacing. It uses the installed birch footprint of two cells with a layer of solid ground under each tier. The 1,800 trees fill all available positions. It omits paths and supporting structures. Replacing 225 trees in one middle tier checks every owner after a rebuild and binding restore in reversed input order, including the original identities of removed trees. A half-depth flood on two nonadjacent tiers wets exactly 450 root cells. These are adapter checks for isolation across heights. They do not measure late-game frame times, simulate fire spread or establish whether this layout can be built in the game.

For a dense settlement timing comparison, record horizontal map area, fuel owner count, active material cells, occupied soil surfaces and peak tree roots per horizontal position separately. Keep the ordinary fire clock and use a recorder-only control on a copy of the same settlement.

### December 14 · Reading unchanged component lists

The earlier listener experiment suggested checking what was attached to an object separately from what had changed inside it. In the installed Mac game (1.1.2.9), a component cache exposes a read-only view of its managed list. The entity registry exposes a similar view in instantiation order. We observed the same identities many times. Even a tree that changes growth on every tick usually has exactly the same components attached to it.

At `01efb761`, [NativeListSnapshot](../../src/Wildfire.Timberborn/Runtime/NativeListSnapshot.cs) retains the checked reference sequence. A matching list instance, length and revision allow a constant-time membership check. A revision mismatch, replacement list or unavailable revision falls back to ordered reference comparison. Removing and adding at the same position can preserve length. Two lists can share a version number. Neither case alone permits reuse.

This is an adapter optimization. The game still advances at the normal cadence. We read live quantities, component roles, yield declarations, weather, soil and water. No plant subscription, incremental registry preparation or slower clock was selected for the timing trial. Loading and independent capture still establish a new observation. The optional probe compiles a field reader once per closed list type. It checks list identity, replacement, reversal and remove/add operations on a throwaway list before permitting reuse. Unsupported field shapes and platforms without compiled access keep the exact walk. The fast path assumes normal list mutations increment the revision. A third-party mod that writes directly into the backing array could bypass that assumption. We have not tested other platforms or such modifications.

#### Independent incident checks

The held-wind factory replay checked every accepted shortcut against an exact ordered walk. Over 48 completed steps, 574,484 component-list checks and 235 entity-list checks matched. This includes repeated checks while verifying a single step. The independent native audit ran on every step. All ten inventory effects passed. At steps 0, 1, 3, 6, 12, 24 and 48, heat, burning and air transport matched the earlier normal-clock replay across all 540,672 cells. The lists are checked live during the incident. The field comparison covers saved checkpoints.

The independent Iron Teeth replay completed 460 incident steps and one shutdown dispatch. It checked 2,591,999 component lists and 2,306 entity lists. The Warden started with five units of water, sprayed all five original cells at ages 21, 32, 44, 55 and 67, and had five in reserve the next dawn. The field was clear of fire and smoke at age 100.

Our first attempt missed two exact saves. The game dispatched steps 797 and 947, but the observer at triple speed jumped from 796 to 798 and 946 to 948. We rejected that attempt and extended the existing temporary slowdown near grove checkpoints to all grove burns at `1a6b8f90`. The repeat produced the complete set of six required incident saves. These verification runs carry extra instrumentation. They do not measure normal play cost.

#### Matched settlement timing

The same 100-beaver starting colony ran for 1,185 native ticks and 711 scheduled fire steps per build. The comparison used the normal clock and included collection frames. Neither copy ignited. Times below are medians in milliseconds, with one run per build.

| Measure | Earlier reuse | New reuse | Earlier rebuild | New rebuild |
| --- | ---: | ---: | ---: | ---: |
| Steps | 618 | 617 | 93 | 94 |
| Live object reads | 17.42 | 13.01 | 20.01 | 14.70 |
| Whole capture including reread | 27.27 | 22.50 | 35.68 | 29.86 |
| Membership and planning | 4.55 | 4.18 | 29.40 | 29.09 |
| Whole update interval | 67.72 | 67.48 | 101.37 | 100.75 |

Across scheduled intervals, the median went from 68.27 to 67.55 ms, mean from 78.06 to 74.35 ms and p95 from 111.19 to 101.11 ms. The number below 75 ms rose from 398 to 566. Across all 14,281 and 14,478 updates, respectively, 712 reached 50 ms in each run, 96 and 85 reached 100 ms, and 8 and 7 reached 200 ms. The worst update went from 263.51 to 350.59 ms. The latter included collection during an interval with a reused layout, 33.424 ms in dispatch and 293.727 ms in resident follow-up. The preceding follow-up took 3.105 ms. We cannot attribute the entire spike to either the collector or the resident code from those timings. Checking lists reduced object read time. The typical whole interval in each group hardly moved.

### December 14 · Who gets checked for smoke and fire?

The same quiet Folktails replay exposed an unrelated correctness problem. The visual field reader accepts at most 256 requested cells. The caller took the first 256 distinct cells from the entire colony and dropped any resident whose 3 × 3 neighborhood was incomplete. The first step covered just 41 of 100 residents. Across 711 steps, 594 had omissions, with up to 65 residents left out in a single step. We saw 44,924 checks and 26,779 skipped observations. The total counts resident-steps. We did not track which residents missed multiple checks. Stable order and stationary residents could lead to repeated misses, including missed recovery checks.

At `68bf0e81` we deduplicate neighborhoods, sort larger sets by cell index, and split into batches of at most 256. The reader fetches a contiguous span for each batch. Sorting keeps those spans disjoint. Classification sees the union, retains resident order, and computes counts and peaks in one pass. No change to reaction thresholds, cooldowns or the per-step budget for applying responses. The regression fixture uses 30 residents sharing 261 distinct cells. The same two occupants see smoke in one batch and flame in the other in both registry orders. Before the fix both orders failed.

The follow-up Iron Teeth grove replay covered all 460 incident steps through dawn with 9,792 observations, zero reported position skips and zero skips from the batch limit. There were 78 positive observations over 65 steps. The Warden applied all five charges. The camera showed a damaged row of structures beside the grove. The previous yellow paw was a structure status, unrelated to resident injury. The first replacement showed a split timber. We then gave it a red ring to indicate lasting damage. The actor icon is reserved for confirmed burns.

The fresh Folktails replay began with 100 residents and ended with 104. We recorded 71,320 observations, no position or bounded skips, and no unavailable results across all 711 steps. No fire ignited. The earlier copy ended with 103. Totals can differ as the colony develops. The scheduled median was 67.45 ms, mean 72.53 ms and p95 100.79 ms. Of 14,510 updates, 708 reached 50 ms, 61 reached 100 ms, and six reached 200 ms. Collection coincided with five of those six including the 362.58 ms worst interval. These single runs do not isolate the cost of extra reads from the savings of doing less work per resident.

The Release adapter suite passed 2,613 tests. Type checking, 135 Bun tests, 16 baseline checks and 64 season checks passed before the injury fixture. Each completed native run restored all 46 files of the original mod.

#### One Warden interrupted by native Injury

In the [opt-in replay](native-injury-managed-proof.md) on December 14, we deliberately applied one −0.25 Injury effect at step 612 to the healthy Warden approaching the fire. Employment and the station assignment ended inside the call. The Warden executor was still approaching immediately after the call and idle with reason Interrupted at 613. The carried unit stayed in that resident’s equipment. The station held four units before and after the call. Neither inventory had a stock or capacity reservation at that moment.

Another responder took over. Five deliveries reached the original sites at ages 31, 42, 52, 64 and 110. The station had five units again at dawn, with one still held by the injured resident. Injury was −0.237422, −0.2074744, −0.157162413 and −0.0822928548 at the next four checkpoints, then −0.0649230257 at dawn. The reviewed screenshot shows the native yellow injury alert and red split timbers on structures. It does not establish that the alert follows a moving resident overhead. The game removed the resident from work. We still have to confirm a safe route away from the fire, treatment, returning the retained water and continuity across reload. The five deliveries do not imply a successful recovery for the injured worker.

The season suite now passes 66 checks. The private observer compiled and the full incident audit passed. No automatic fire injury was enabled. The original installation matched all 46 files after exit.

### December 14 · The last unit of water

The interrupted Warden had a full tank at dawn and no station job. In a continuation with the earlier code, the native Injury cleared at step 1117 and the water stayed in the equipment until the following dawn. The Warden never ran a return trip. The resident had left the job that normally gives a Warden a reason to empty or reuse that charge.

[The recovery change](native-injury-managed-proof.md#returning-unused-water) gives an idle former Warden access to the existing district return behavior. The worker waits until critical needs clear, chooses reachable storage with capacity and walks there. The destination receives one native unit through the existing transfer checks. We neither count a new water source nor direct the worker to a particular building. We keep the assignment through a save. A hired Warden can still reuse a loaded charge.

Our first prototype made the trip but also tried to attach a Folktails bucket in an Iron Teeth district. The native game reported a missing Water material. We rejected that replay. A new optional flag records the Warden tank on the saved assignment. The active return now uses Warden gear. Both subsequent trials ran without that exception. The wide camera view did not resolve individual equipment well enough for a visual quality verdict.

| Observation | Existing injury save | Fresh injury and reload |
| --- | ---: | ---: |
| Warden loses job on approach | 612 | 613 |
| Interrupted response becomes idle | 613 | 614 |
| Injury at dawn, step 982 | −0.064923 | −0.065522 |
| First healed observation and return walk | 1117 | 1118 |
| First empty equipment observation | 1120 | 1121 |
| Small tank before and after delivery | 0 → 1 | 0 → 1 |

The original day 217 archive had no return assignment. The new build recognized the unused tank during loading. On a fresh run the assignment was already present at the first checkpoint after injury and stayed with the beaver through save and reload. We verified the same resident, native inventory, fire, air and clock at reload. Each continuation observed one confirmed delivery, no further sprays by that beaver, and no water or pending return in their saved equipment at the next dawn. Both pairs also placed the resident on the same medical bed with a native treatment effect at four incident checkpoints, dawn and the opening of the reload. These observations cannot isolate the treatment rate from passive healing. The private proof uses a deliberate Injury, never a new hazard rule. It does not establish a safe route away from a burning cell before the worker can walk again.

Both day 217 continuations passed all 461 dispatch checks with no missing rendered observations. The fresh interruption also passed its 460-step incident audit. The 46 original mod files matched after each completed replay. On `8bca3f71` the hosted checks passed. Local checks included 2,619 adapter tests, 475 portable tests, 135 Bun tests, 70 season tests, type checking, 379 blueprint validations and a deployment dry run. The portable run skipped all 63 opt-in shader tests.

### December 14 · Interrupting a Warden at the spray site

Two Iron Teeth replays used the same stocked grove and the ordinary five-oak fire. The private observer waited for the Applying phase before delivering a single −0.25 native Injury. In each case the target was still burning two tiles away. The responder kept the water, stopped working and walked to treatment. A replacement made five deliveries. The public route diagram follows the first replay, with coordinates rounded to a tenth of a tile.

| Observation | Initial replay | Replay with paired cell reads |
|---|---:|---:|
| Interruption step | 613 | 621 |
| First idle step | 614 | 622 |
| First treatment step | 625 | 634 |
| Native ticks to treatment | 21 | 23 |
| Native positions including the start | 97 | 97 |
| Highest sampled walking risk | 0 | 0 |
| Last spray, steps after ignition | 110 | 120 |

The saved beaver at step 637 was in the bed receiving treatment in each run. The [route audit](../../scripts/qa/season/front.py) checks direct fire at foot and head height and both versions of the fire field along each straight segment. The two trials had clear routes. Neither tests an escape through a blocked route. These trials injected Injury explicitly. The later [direct flame trials](#december-15--direct-flame-and-wet-fur) exercise contact with a live fire.

### December 14 · Sampling the completed field

The old resident reader requested a contiguous span of the GPU visual and transport buffers per batch. The replacement visits only the distinct neighborhood indices in the completed field already available on the CPU. It falls back to sorted GPU batches when that step is unavailable. The radius, thresholds and effects are unchanged.

For a paired comparison use `WildfireVerifyProjection=true bun scripts/qa/season/iron.ts front-standard <archived-stock-dawn>` with the two private bundles. The [settled-field audit](../../scripts/qa/season/settled.py) requires a nonempty comparison on every step. The first diagnostic run failed. At 30 steps the first mismatch was visibility. The shader included a local contribution from hot fuel that save restoration omitted. For example, the restored calculation gave 0.12857 at one tile where the shader gave 0.1368. That failed diagnostic is excluded from the gameplay results above.

After correcting restoration, all 54,002 paired cell checks across 460 steps passed, with at most 165 distinct cells on a step. The comparison includes tick, source, fire, smoke, ash, visibility, steam, atmospheric smoke and both contamination channels, with an absolute tolerance of 0.00001 for floats. There were 9,786 resident observations, zero reported skips and 107 positive observations over 86 steps. These include smoke and other exposures. The paired build does both reads and cannot measure the speedup.

The [proximity audit](../../scripts/qa/season/proximity.py) compares saved physical positions with the packed fire layer and requires the same total count of burning neighbors as the live reader at each checkpoint. Run it on a completed grove archive. The two replays above had 127 resident observations apiece over six checkpoints each. At steps 597 and 607 in each replay, one burning cell appeared in one resident’s 3 × 3 neighborhood. All four involved an adjacent cell. No occupied foot or head cell was burning at any checkpoint. These snapshots cannot exclude contact between saves or establish that nearby heat is harmless. They show why the existing neighborhood count cannot stand in for a direct-contact injury rule.

### December 14 · Repeating the resident timing comparison

One earlier full-coverage build and two runs of 0cb81d8d used the same copied Folktails settlement for 1,185 native ticks apiece. Each ran with Wildfire alone and no paired verification. No fire ignited. Resident follow-up includes position reads, field sampling, dispatch and alerts. All times are milliseconds.

| Observation | Earlier GPU batches | Completed field | Repeat |
|---|---:|---:|---:|
| Resident observations | 71,320 | 71,714 | 71,768 |
| Reported position or batch skips | 0 | 0 | 0 |
| Resident follow-up median | 3.947 | 0.885 | 0.890 |
| Resident follow-up p95 | 5.550 | 0.993 | 0.970 |
| Scheduled interval median | 67.45 | 67.43 | 67.54 |
| Scheduled interval mean | 72.53 | 68.61 | 72.04 |
| Intervals at least 100 ms | 61 | 37 | 63 |
| Intervals at least 200 ms | 6 | 6 | 6 |
| Longest interval | 362.58 | 297.79 | 296.49 |

Both new runs reused the field on all 711 steps. Median resident follow-up fell about 78%. The apparent drop in 100 ms intervals did not repeat. Five of six intervals over 200 ms included garbage collection in each run. The longest intervals in the two new trials were at steps 189 and 540, both with an unchanged layout. The remaining 100 ms delays clustered around fuel layout rebuilds, with 35 of 37 and 61 of 63 coinciding with one. Neither overlap establishes the sole cause.

### December 14 · Reusing the damage map

The fuel plan can change when inventory or harvest state changes. If object identity, footprint and damage rules still match, keep the old immutable ownership index. Each new damage service still has its own accounting state. Comparing local to world cell order initially rejected rotated buildings. The first instrumented trial on a 100-beaver Folktails settlement compared 302,317 resident projections successfully in 711 steps but reused the damage map on only two rebuilds. It predates the rotation fix and does not validate every reuse in the timing runs.

These are four Wildfire-only replays of the same starting save on the Mac. Each covers 1,185 game ticks and 711 scheduled intervals. No fire broke out. The two earlier runs are from the previous table. The two new ones used 36a640d6 and 12bea201 respectively. The second build also changed the worker speed adapter. Neither new run recorded any smoke or heat exposures. Values below are medians in milliseconds unless labeled otherwise.

| Observation | Earlier | Earlier repeat | Reuse | Reuse repeat |
|---|---:|---:|---:|---:|
| Rebuilds | 92 | 92 | 89 | 90 |
| Planning on rebuild | 23.31 | 23.59 | 18.32 | 19.15 |
| Membership and planning on rebuild | 29.78 | 29.76 | 24.73 | 25.82 |
| Interval with rebuild | 97.66 | 100.85 | 84.26 | 93.04 |
| Scheduled interval | 67.43 | 67.54 | 51.68 | 67.54 |
| Intervals at least 100 ms | 37 | 63 | 6 | 30 |
| Intervals at least 200 ms | 6 | 6 | 3 | 5 |
| Longest interval | 297.79 | 296.49 | 249.43 | 243.93 |

On the two new runs the index survived 19/22 and 22/22 harvest changes, 14/14 stock changes each and zero of 52 and 53 membership changes. Each also had one other rebuild. Both runs spent less time on the plan. The improvement in the overall scheduled median disappeared on repeat. Activity and collection timing vary. These intervals measure the observer’s game updates, not the presentation frame rate. Both runs used the completed field on all 711 steps, with 71,788 and 71,271 observations and no reported position or batch skips.

### December 14 · Following smoke between fire updates

The earlier three worker readbacks happened inside the actuator. They missed the next native tick overwriting the worker field. A private late-tick observer now samples the same adult independently. In a tainted Iron Teeth grove replay the bonus and worker field agreed for all 192 consecutive ticks. Starting from a 1.2 multiplier, the worker spent 10 ticks at 0.6, 77 at 0.3, three at 1.2, five at 0.3 and 97 at 1.2. These are multipliers, not measured output. The Warden made five deliveries and the resident’s dose cleared by dawn.

The original single-recovery assertion failed. The exposure record independently shows a clear interval starting at step 652, renewed toxic exposure at 654 and clearance again at 657. The updated check pairs every reading with a smoke action, verifies the worker follows within one tick and compares the recovery count to the recorded transitions. The stage-only run omitted frame timing. It does not establish performance under load.

#### Reloading at step 607

The private controller reopened a copy while the resident was choking. The saved dose, decision tick, air, fire cells, water and Warden cargo agreed at opening. The worker started at 1.0 for one native tick and 1.2 for two. The penalty came back at step 609, the first eligible decision after the saved cooldown. The resulting sequence was 72 ticks at 0.3, three at 1.2, five at 0.3 and 109 at 1.2. The three-tick startup gap is real. The worker speed is not continuously restored from the save.

The native day fraction reopened one game tick earlier (141 instead of 142). The next dawn landed at fire step 983 instead of 982. This was not a frame-identical continuation. All 376 dispatches were present, though some rendered frames covered multiple steps. The restart used projection verification with stage timing disabled. The paired resident readings agreed in 41,583 comparisons. The damage map was retained through seven inventory changes and rebuilt at both membership changes. All five oaks received a spray each. The station refilled and the dose cleared. Neither test enabled automatic injuries.

### December 14 · The first worker tick after reload

In the second copy of step 607, build 32a300af restored the active smoke reaction during world initialization. The original bonus trace began with three readings of 1.2. Now all 75 opening bonus readings are 0.3. The worker field itself starts at the native default of 1.0 for the first observation, then shows 0.3 for 74 ticks. We did not measure work output before the first worker tick. Full speed returned for three ticks, dropped again for five and stayed at 1.2 for the final 109 observations. The first new dose still arrived at step 609.

All five deliveries reached distinct oaks. The Warden station refilled and the same adult cleared the dose by dawn. Resident comparisons agreed on 41,253 projections over all 376 fire steps. The native day fraction still reopened at 141/768 rather than 142/768. We preserved the saved fire phase and continued following native game ticks. Changing the game's clock would affect every system in the settlement.

### December 14 · Four plots beside two farmhouses

[Compare four pairs](../research/grove/plots178.html). Two copies opened the same unedited day 219 Iron Teeth checkpoint. Each ran for 1,536 game ticks and 922 Wildfire steps with the same gameplay assemblies and compute bundle. The observers carry different private trial identifiers. Their disassembled code agreed after accounting for the identifier metadata and module GUID. The marked copy added one normal order per plant. The control opened the same farm panel without marking any plants.

The flag began with one unit. The panel reported four orders, then one on the way with no unreserved supply. It counted down as each order completed. In the control no fertilizer panel appeared. A separate inventory test verifies that a unit in a satchel, a reserved unit and stock in a disabled flag are excluded. The visible panel was checked at a farmhouse. Foresters share the component but were not selected in these runs.

All times are first observations in native ticks from the start of day 219. Each day has 768 ticks. Removal means the original plant left the field.

| Plot | Dose | Ripe, marked | Ripe, control | Removed, marked | Removed, control |
|---|---:|---:|---:|---:|---:|
| 64, 71 | 21 | 931 | 961 | 1003 | 1010 |
| 65, 71 | 356 | 960 | 980 | 1005 | 1070 |
| 64, 72 | 788 | 963 | 968 | 1060 | 1120 |
| 65, 72 | 883 | 973 | 975 | 1063 | 1123 |

Each order cleared with exactly one unit appearing in its soil. At the intervening dawn the first two plants led their controls by 1.082 and 0.597 percentage points. The last two still awaited delivery and matched their controls. All 41 clean ash units reconciled at each checkpoint. An earlier exploratory run found only three doses in the four cells at the last dawn despite all orders clearing. A plant can be removed before the last observation. That run cannot establish where the fourth dose went. The paired trial therefore follows the receipt and soil at each observed change and rejects loss while the original plant remains.

Both farms combined produced 90 units with orders and 92 without. The marked settlement consumed 65 directly at farms and 47 from storage. The control consumed 56 and 57 respectively. Warehouse deliveries were 16 and 26. Both started with 79 stored and finished with 48, with no food still being hauled at the last checkpoint. Work schedules can diverge. The comparison supports earlier ripening on these four plants. It cannot establish a settlement-wide yield increase or a penalty from spending worker time on deliveries.

#### December 21 · A blocked Gatherer Flag

We repeated the [four-plot opening](../../scripts/qa/season/README.md#four-plots-by-the-iron-teeth-farmhouses)
in a private copy on Mac Experimental. While paused, we applied and
released a native building block at the only flag with fertile ash.
The flag kept its one unclaimed unit and remained a public output.
The block isolated a closure without changing the road or starting a fire.

On .156 the farmhouse showed one available throughout. With the fix,
the same row switched to **Fertile ash storage blocked** and back to
one when we reopened the flag. In both runs the farmer then reserved
the unit, the panel showed one incoming and the first kohlrabi received
its dose at fire step 12. A worker's reservation alone gave no warning
about blocked storage. Foresters use the same panel.

### December 14 · Fire Bell participation and delivery

On a Mac copy of the 21-resident Folktails district, the first pine was already burning on load. The observer kept the opening 100 fire steps at 1× (167 game updates), then accelerated the rest of the day. These trials measure response after ignition. They cannot establish how much time players have to prepare.

The selected bell showed a count of zero and directed players to allow brigade duty at a district workplace. No one left a protected workplace. Changing all 13 permissions during the opening pause changed the panel to a call for volunteers. Three workers set out by step 5. The first bucket filled at step 9. All eight fills went back into storage, five after the target became unusable, two after paths failed to refresh and one when the worker became ineligible.

Both copies used the older compute bundle `6e0ec032` and the same gameplay source, compiled before and after the commit. Fields and wind matched at steps 0, 10 and 40. Counts first diverged at 83. Wind already differed at the next checkpoint (100). The 188 versus 91 tree deaths cannot be attributed to firefighting. Neither crew poured water. Use the [bell watch](../../scripts/qa/season/README.md) with held wind and the evaporation build for route investigations.

A third run used the evaporation bundle `0f817b24`, held wind and a path pond. The selected bell called while paused, showed the first collection one game update later and showed three by the second fire step. Seven loaded trips turned back, including one that resumed its deposit later. At every first turnaround the observed position was safe but no flame lay within throwing distance, even without testing the route.

None of the seven fills used the pond. The test dug it and queued 0.9 m of clean water during setup. The native water column still read zero at the opening checkpoint and 0.894 m at step 10. This cannot test whether volunteers pass up an established pond. For the next comparison, prepare the pond before the emergency and verify native depth and a usable bank before offers. Keep the current clock, wind and ignition matched across copies.

### December 14 · Preparing the pond before the call

Two uninterrupted copies of the same day-80 settlement started 30 fire steps before the pine roll. The observer advanced Wildfire's clock, held the original incident wind, supplied the finished bell and excavated the same pit in both. All 13 workplaces participated. Only one pit received water. At the last step before ignition that pond had 0.883 m of clean water and four usable banks. The empty pit had none. Both ran the ordinary fire cadence with compute bundle `0f817b24` and 1× game speed through the opening 100 steps of the incident.

The wet crew poured at steps 26, 28, 30 and 38. The dry crew made no deliveries. The first and last targets kept burning. The middle two went out and reignited one step later. Both districts lost the same 71 oaks and 11 birches by dawn. The wet district accumulated 13,775 burning cell-steps against 13,776 in the dry district.

An isolated GPU replay of the wet crew's pours reproduced the native fuel and flame levels for 122 frames. Heat first differed at step 78, so we compared variants through step 60. Doubling the wet ignition penalty from 2 to 4 put out each target on delivery but left 183 cells burning at step 60 against 182 with the original rule. No balance change followed. A separate crossing trial had three volunteers turn back empty-handed at step 10 after a route refresh failed. Investigate those early turnarounds before tuning bucket strength.

### December 14 · Path warnings

In three hillside runs, none of the 188 path cells had fuel or flames in the 432 frames from ignition through dawn. Heat reached 39 of them. The native heat warning put the same floating flame over hot dirt as over a dangerous building. In the crossing replay, step 37 had 11 dangerous paths among 191, with no burning path cells. After the presentation change the observer counted 11 active path warnings and zero floating path icons. The field audit checks those counts against the recorded cells. A platform sharing a path cell can still contribute fuel.

### December 14 · Throwing from the bank

Moving the filled pond from the far side of the fire to (35,26,3) by the same footbridge let all three original volunteers reach water. At the far pond their route checks had failed at step 10. At the new pond the first trial still delivered only one bucket at step 12. Two volunteers turned back with full buckets at steps 12 and 13. The field showed two flames in reach at each first turnaround. A second trial allowed throwing from the bank but two workers chose the same target. Only one spent water.

We then let volunteers adjust their aim from an already verified position. Two copies used this build with identical tower, keeper, participation, crossing, starting fire, wind, ordinary cadence and excavation. Native depth before ignition was zero or 0.883 m, with four safe banks in each copy. The first difference in the recorded cells was a single wet, extinguished cell at step 11. The first worker filled at step 10 and threw from the bank at step 11. The second filled at 11 and threw at 13.

| Basin | Fills | Pours | Deposits | Burning cell-steps | Peak burning | Trees killed |
|---|---:|---:|---:|---:|---:|---:|
| Empty | 8 | 0 | 8 | 14,608 | 219 | 84 |
| Filled | 10 | 2 | 8 | 14,588 | 219 | 84 |

The two targets reignited at steps 13 and 14. Both districts lost the same 73 oaks and 11 birches. The bank made delivery possible but did little to stop spread. Earlier trials without the bridge used a different layout and lost 82 trees. Keep comparisons within each layout.

### December 14 · Three volunteers on reload

The [restart comparison](../../scripts/qa/season/bell_resume.py) began with the wet crossing save at step 10. One volunteer had a full bucket and was ready to throw. Another was waiting at the intake and the third was walking to it. The first restart created an extra empty water intake before unpausing. A fourth worker set out at step 11 and the original walker lost the assignment. The managed delivery list had been empty until each actor received its first update.

After reserving the original crew's places during entity initialization, the opening save matched the original three trips, water inventory, return destinations, intake records, keeper, workplace permissions, packed cells and air. The first volunteer hit the saved target at step 11. The second poured at 13. The original walker reached the bank at 12 and filled at 13 before turning back with unused water. All three followed the same opening sequence as the uninterrupted colony.

### December 14 · Heat per fuel roll

[Isolated GPU replays](../../scripts/qa/season/burn_heat.py) began on the same filled crossing field with either no pours or the two recorded destinations at steps 11 and 13. Both default repeats matched all 122 frames of their GPU controls. The recorded schedule matched native fuel, heat and flame through the comparison window of steps 0–60. Heat first differed at 78 and fuel or flame at 82. The isolated field lacks subsequent settlement changes.

| Base heat | Fuel weight | First spread | Peak cells | Columns reached | Pours landed |
|---|---|---|---|---|---|
| 5 | 5 | Step 5 | 183 | 104 | 2 |
| 4 | 5 | Step 5 | 171 | 98 | 2 |
| 0–3 | 5 | None | 1 | 1 | 0 |

Both schedules gave the same spread step, peak and footprint in each row. With base and weight pairs (4,2), (3,3) and (2,2) only the original pine burned. Lowering the bonus alone lost spread before it bought time for a bucket in this stand. The next comparison lets a burning cell build up heat over successive rolls while keeping the regular clock.

### December 14 · A bucket before the second flame

Two more pairs used the same crossing preparations, default parameters and ordinary clock. Both changed how burning cells store heat. The fire tick and wind were set as in the previous comparison. The clock ran at normal game speed through step 100. The observers supplied no water during the incident, selected no targets and assigned no volunteers.

| Heat per successful roll | Basin | First spread | First pour | Peak cells | Burning cell-steps | Trees killed |
|---|---|---|---|---|---|---|
| One sixth rounded up | Empty | 12 | 84 | 186 | 12,618 | 82 |
| One sixth rounded up | Filled | 12 | 13 | 192 | 14,873 | 96 |
| One eighth with seeded rounding | Empty | 15 | 92 | 165 | 13,713 | 81 |
| One eighth with seeded rounding | Filled | None | 13 | 1 | 13 | 0 |

The first variant is a caution against measuring success by arrival time alone. Volunteers hit two trees at steps 13 and 15, but both reignited and the filled copy lost 14 more trees. Fire had already spread at step 12. Timing changes which cells encounter the next successful burn rolls.

With eighths, all packed cells matched until step 13. The first difference was the original pine. On the filled side a volunteer spent one bucket and the pine went from heat 9 to 1 with two wet bands left. Five of its eight fuel bands remained at dawn. The other two volunteers deposited their unused water at steps 20 and 21. Heat cleared by step 19. On the empty side the pine reached heat 10 at step 13 and a neighbor caught at 15. The 71 oaks and 10 birches killed on that side were all alive on the filled side at dawn. The pine itself was already dead at ignition. Seven paths in the empty copy were dangerous at step 37. Neither copy had a burning path cell.

This is one prepared district, seed and wind. It shows a two-step margin for this crew and stand. It does not establish how often containment will succeed elsewhere.

After the empty-side fire ended at step 364, a separate cooling problem remained. From step 371 through dawn the heat field stopped changing with 3,035 cells still warm, including 38 fuel-bearing sources of smoke. The previous full-heat crossing trials also ended with 38 such sources and 3,300 warm cells. A flame count of zero alone cannot establish that the field has settled.

A restart of the filled copy at step 10 restored all three assignments, the keeper, donors, intakes, inventory, destinations, clocks, packed field and air. The loaded volunteer was still walking toward the pine. The same volunteer spent the bucket at step 13. The two remaining buckets went back into storage at 20 and 21. The [restart audit](../../scripts/qa/season/bell_resume.py) found one paid pour, no second flame, five fuel left and all 421 dispatches through dawn.

### December 14 · Clearing smoke after burnout

Before the cooling change, a 9×9 Unity test held all 81 cells at heat 2 for 12 steps with no flame. Warm, unlit fuel in the middle kept supplying smoke. With the [local cooling rule](../ARCHITECTURE.md#heat-stored-in-burning-fuel) all 81 cells cooled and the atmospheric words cleared without consuming fuel.

Two fresh crossing copies with that rule repeated the early decision. The filled side stopped the pine at step 13, two steps before spread on the empty side. Again the 81 trees killed in the empty copy were alive at dawn in the filled copy. The empty copy peaked at 163 burning cells and accumulated 13,802 burning cell-steps, so later spread did change slightly. The last flame was present at 364. Heat reached zero at 369 and smoke at 370. At dawn neither copy had heat, flame or smoke. The empty side retained 759 ash bands and the filled side three. The step-37 path check again found seven dangerous paths on the empty side and no path flames on either side.

These comparisons used native workers in disposable Folktails colonies on macOS. They do not measure the cost of the additional neighbor maximum on a large map, establish general fire balance or show that every wind and fuel distribution will cool.

### Cleanup before the water returns

An Iron Teeth colony started with five planned oak ignitions. The private setup set the oaks' contamination band to seven and held the wind steady. The simulation supplied the smoke and ash. The Warden made five throws, with the last visible flame at fire age 66. The station held five water again by dawn. The cooled field held 30 units at 25 sites, one clean unit and 29 contaminated.

Two copies of the same dawn used the existing Gatherer Flag with its original worker and paths. Only the priority changed. The worker took the first contaminated unit from a two-unit deposit at tick 998. The save held one band-seven job, one carried ContaminatedAsh and one capacity reservation at the flag. Both the original run and a separate reload delivered one unit at tick 1008. A second job could reserve the same site in the delivery update. Reload caused no second debit.

The [comparison](../../scripts/qa/season/README.md) tracks water and worker receipts separately. Both can remove ash during a single trip. The first attempt to measure cleanup by subtracting the two dawn fields incorrectly charged the worker for a clean unit that washed away.

| Flag priority on day 217 | Delivered | Washed away | Left in the field | Water contamination volume added |
| --- | ---: | ---: | ---: | ---: |
| Contaminated ash | 14 | 6 | 10 | 0.10 |
| Fertile ash | 0 | 6 | 24 | 0.10 |

Each copy ran 461 consecutive fire updates. In both, returning water removed five contaminated units and the clean unit over ticks 1071–1076. The clean route had been rejected as unsafe. No contaminated cargo was substituted. Cleanup reduced the remaining pollution on land but missed the flooded sites, so it did not lower the dose to the river here.

The two opening native soil and water contamination arrays matched exactly. At the next dawn, 57 soil entries had lower contamination with cleanup. Of those, 47 were zero. None were higher. The saved water contamination arrays were identical. Soil levels are native terrain column readings. This comparison does not establish a crop yield change or a long-term water benefit.

A continuation from the 14-unit save stopped at 19. I expected a full bin, but the five remaining deposits were all beyond the 16-tile radius. The closest was 16.4 tiles from the flag. A second copy confirmed that exact boundary. At tick 1585 and again at dawn on tick 1904, the flag held 19 units with no outstanding ash job or reservation. The panel now shows the gathering radius alongside the stock split. The observer paused at the idle checkpoint and I resumed the same speed manually. The script now restores speed after that checkpoint.

The native playtest covered Iron Teeth on macOS. Both base factions passed the managed priority checks. Full storage was exercised in managed tests only. The field comparison covers one grove and one flood.

### Folktails from Gatherer Flag to Shower

A separate private trial used the same collection code and contaminated good. We placed one band-five ash deposit on a path next to an existing flag in the day 80 settlement. The Herbalist started with one unit of sunflower oil. We supplied no ash to any inventory. The recipe, buildings and Clean Fur need were specific to this experiment. The later packaged trial below supersedes this single-bar recipe.

The gatherer delivered the unit to the flag at tick 16317. The Herbalist received it by 16353. One bar appeared at 16371. At 16373 a beaver carried it with an exact reservation at the Shower, where it arrived at 16376. A visitor was already washing. The bar remained in the dish until the third visitor received Clean Fur at 16424.

Reloading at 16317 restored the stocked flag and an undecided shower visit. There was no second pickup. Production, carriage and delivery repeated at the same fire ticks. In this run the shower was empty on delivery. The second visitor received Clean Fur at 16381. Both trials finished with no ash, oil or soap in stock or in transit. The original audit assumed a wash would always be in progress at delivery. The [updated check](../../scripts/qa/season/soap.py) verifies the goods and the visit separately.

This first test covered transfer from the flag, production and optional consumption.

### Folktails soap during a drought fire

The [full trial](../../scripts/qa/season/README.md#folktails-soap-and-clean-fur) ran on Timberborn 1.1.2.9 for Mac with a locally packaged Wildfire build. Every package file matched its recorded digest. The only additional file was the season observer. The test gave the district finished buildings and paths, one seed, a filled crossing basin, a Fire Bell and ten band-five ash units on four path cells. It cleared five nearby pines before play. The original pine still ignited at 16320. Three volunteers responded and the bell returned to watch.

| Fire tick | Native result |
| --- | --- |
| 16318 | First contaminated ash at the flag, nine units still on the path |
| 16337 | One sunflower oil at the powered Gristmill |
| 16415 | Ten contaminated ash at the Herbalist, all four deposits cleared |
| 16451 | Four bars and one badwater at the Herbalist |
| 16456 | Four bars delivered during a wash that remained unpaid |
| 16492 | A different visitor had Wet Fur and Clean Fur, three bars remained |
| 16501 | The visitor had left, Clean Fur was 0.9921876 and the dish still held three bars |

Reloading the paid visit with the same package reproduced the last row, including the same visitor and the unit of badwater still at the Herbalist. This visitor entered with 0.956 Wet Fur. Waiting for an absolute 0.38 gain had caused the observer to follow a second customer. The observer now captures the first paid frame.

The unthinned stand sometimes burned through the district, closing the shower. That playtest exposed a crash when a blueberry bush died with an enabled gatherable yield. A known standing bush now retains its existing fuel and damage through native death without qualifying for new fuel. A replay ran to dawn and saved. The thinning trial demonstrates a workable layout in one settlement. Wind and worker schedules varied, so the result cannot isolate the effect of thinning. The source ash was staged. Natural contaminated fallout, recipe balance, blocked waste storage and demolition with outstanding deliveries still need coverage.

In two dawn-to-dawn copies, the previous player package wrote 3,234 profile, delta summary and dispatch completion lines. The quieter package wrote zero in those categories and retained ignition results. The fires differed. These counts measure logging volume only. Repeated skipped tree-yield messages still dominated the larger incident.

One reload attempt failed before the settlement opened when synchronized copies of the old DLLs appeared beside the trial. Recovery preserved all duplicates, verified the original installation, and rejected the changed trial. Only the subsequent clean retry counts above.

### December 14 · Standing oak timber over two days

On Mac 1.1.2.9 the [timber observer](../../scripts/qa/season/README.md#standing-timber-in-a-settlement) started with the private day 80 Folktails settlement and current compute bundle `35ff4617`. The original drought opportunity ignited a pine at 16320. The fire spread through many immature trees before it reached mature timber. The first standing log loss came at 16628. By day 81 six eight-log oaks had lost 15 logs. Four had five logs left, one had six and one had seven.

With the runtime in `c2f28090` the next session loaded that dawn. All 567 live Cuttable readings and the full Wildfire runtime matched, including 1,068 damage records. All six named partials matched the native yields. One further log burned at 16807 after fresh damage. Those six trees still held 32 logs at the next dawn. There were no scripted harvests or grants of timber. This covers standing quantity and reload, leaving natural worker pickup of these specific oaks unverified.

### December 14 · Fire steps in a running factory district

On Timberborn 1.1.2.9 for Mac, each fresh copy started with 100 Folktails, normal speed, held wind and compute bundle `35ff4617`. This is a short fire followed by cooling, with 48 scheduled fire steps and ten inventory effects. No timing change to the simulation. The recorder measures elapsed time between Unity updates, so these are not presented frame times. The six updates with QA captures are excluded.

| Build and recorder | Median with step (ms) | p95 (ms) | ≥100 ms out of 48 | Median dispatch (ms) |
|---|---:|---:|---:|---:|
| Before, quiet | 100.84 | 150.55 | 29 | 71.08 |
| Before, stage tracing | 97.33 | 140.74 | 23 | 62.01 |
| Reused partition, stage tracing | 95.26 | 134.22 | 19 | 62.00 |
| Reused partition and closure storage, stage tracing | 100.61 | 145.09 | 26 | 67.63 |
| Reused partition and closure storage, quiet | 99.52 | 134.54 | 23 | 65.87 |

The quiet runs had median intervals without a fire step of 16.67 and 16.66 ms. None of the 240 step intervals across the five runs recorded a collection. The QA saves did. This separates the regular stalls from the collection-associated spikes in longer, uninterrupted replays. The traces do not rule out incremental GC work or quantify what a vanilla game would cost at those exact ticks.

In all three stage traces 17 layouts changed and 31 were reused. On the 25 steps that also reused the native projection, median net heap growth during closure went from 420 to 216 to 96 KiB. Median growth across all measured stages on those same steps went from 1,364 to 1,096 to 984 KiB. These are net heap differences, not counts of allocated bytes. On a rebuild, closure still accounted for 600 KiB in the last trace.

Each fresh backend read still checks every owner against the live authority. While that private authority object remains identical, planning can skip reconstructing the set of all active and archived identities. Independent saves always validate the complete partition. Hot building detection uses the matched owners. Native closure reuses preflight storage but releases all target references after each call, including failures.

The memory improvement did not establish a reduction in hitch duration. In the first stage trace, even without a layout rebuild, median native capture took 16.57 ms, simulation dispatch 12.03 ms and closure 10.56 ms. Rebuilds add work on top. The periodic stall spans several parts of the same update. Further scheduling work should target the synchronous reads and planning while preserving the game tick at which player actions and water affect the fire.

The [held-wind comparison](../../scripts/qa/season/README.md#held-wind-factory-timing) matched all 540,672 packed fire cells and transport values at steps 0, 1, 3, 6, 12, 24 and 48 across all five runs. Every charged damage identity matched. Full saves differed, including IDs for newly spawned trees, crops and dropped goods with zero damage and no hit tick. The comparison checks those untouched records by family and count. The original 46 installed mod files matched their preflight hashes after testing.

### December 14 · Checking material slots between game ticks

At `81dfe7ed` the Mac replay split the read-only comparison into batches of up to 1,024 desired cells per rendered update alongside the existing 65,536-cell baseline scan. Both must finish against the same settled field. Each fire tick still observes the colony and water, checks support, membership, history, bindings and the expected material token, and falls back to ordinary reconciliation on a miss. This optimization never carries a water or ignition decision across ticks.

Three new held-wind factory runs each matched the previous quiet build at all seven checkpoints with `factory.py compare-fire`. The independent projection build checked all 48 settled plans. It compared all 31 reused layouts against a full rebuild, including the 15 steps that used the new result.

The separate stage trace used the result on 19 of 48 steps. At those same 19 steps median planning time went from 7.90 to 2.09 ms. Median planning across all 31 reused layouts went from 8.37 to 2.14 ms. Median net heap growth for the 25 updates that also reused the native projection fell from 984 to 592 KiB. The separate quiet replay had a median step interval of 84.20 ms, p95 of 135.03 ms and 18 intervals of at least 100 ms. The preceding quiet run had 99.52 ms, 134.54 ms and 23 respectively. The traced runs still had similar overall intervals and there was no improvement in the quiet p95. The repeatable target is the cost of planning. The hitch remains.

### December 14 · A Warden walks around smoke in both directions

The [moving smoke trial](../../scripts/qa/season/README.md#a-smoke-patch-after-the-warden-fills-up) follows the first Warden after pickup at the day 216 grove. Five oaks burn in the actual simulation. A private observer adds a patch of dense smoke to the safety reading at head height for eight revisions. No worker, job, inventory or saved field is edited to make the detour happen.

The first build routed the loaded worker around the patch and delivered water. It then released control after a short retreat. A native walk crossed the still-blocked tile at step 616. In the next build the Warden tried a local bypass back to the station before falling back to retreat. At `4c65acb1` this worked in both directions. The first return reached the station after 19 native ticks from pickup. The audit originally rejected step 607 because IncidentWatch counted 65 smoke units and the save held 62. The controlled patch accounted for exactly three units at cell 286272. The audit now independently requires clear saved air there and includes those three units only for the marked observation window.

At `1e31a7a7` the station showed the detour during the outbound and return legs. The first pickup reduced the reserve from five to four. The direct plan at revision 80 used one path query. The bypasses at 81 and 87 used 11 and nine queries. The worker delivered one load at step 609 to the same target selected before the obstruction. All 20 observed positions through arrival at the station had no direct flame, risk below two and clear walks between consecutive samples under both observations. Panel changes during the return counted as one discharge. The next pickup reduced the reserve to three.

This checks behavior under a controlled observation. Targets and departure times varied, so the difference in fire duration between runs cannot be attributed to detours. Initial target selection still requires a safe direct approach. The test makes no claim about other workers or a continuous wall of smoke.

### December 14 · Two shots before a Warden returns

The [foam trial](../../scripts/qa/season/README.md#two-sprays-from-one-warden-tank) started from the Iron Teeth day 216 grove on Timberborn 1.1.2.9 for Mac. The first run at `075834cd` supplied one finished cartridge at the station. Native workers brought five water. All five oaks ignited at 597. At 604 the same worker had the primed nozzle and one real water unit. The station held four water and no foam. The first impact at 612 left the target wet and out, with the same water still in the tank. The camera saw bubbles, partly obscured by vegetation. The worker sprayed the next oak with water at 615 before walking home. Three more plain shots reached the other oaks at 625, 635 and 647. The station had five water again at dawn.

Two new game sessions loaded the private checkpoints. The save at 604 reproduced all five shots. The save made after the foam at 612 had already moved into the next approach when the native tick finished. It reproduced the four water shots without another foam charge. Both openings preserved worker, target, stock, fire, air and day progress. Each continuation finished with a full reserve. An earlier restart with extra empty directories in the installation was discarded. These trials establish an extra useful application on one trip. They do not measure damage prevented across a season.

### December 14 · Making foam before a larger incident

In the first workshop experiment the Centrifuge imported two badwater while the foam recipe was selected. Its native Extract recipe uses badwater as an input. At ignition the machine still held all ten contaminated ash, two water and two badwater, with zero progress. The Grease Factory has no such shared input. It also fits the Iron Teeth use of industrial oils. The existing Grease recipe remains available.

The full trial with the runtime change at `9d50996c` installed a Large Power Wheel, a Grease Factory and connecting path on the private copy. The observer placed ten contaminated ash at the Gatherer Flag. Workers delivered all ten to the factory by step 546. The factory produced four foam and one badwater at 566. The station held all four at 576. No water or foam was supplied by the observer.

At 704 the same planned grove burn spread beyond the five oaks. The sampled peak reached 43 burning cells. Foam landed at 729, 744, 757 and 771. Water landed at 732, 746, 773, 791 and 804. The third follow-up target became unavailable. The Warden returned with the loaded tank and the station went from two water back to three before the next pickup. All nine cells were wet and out at impact. Eight had confirmed flame one step earlier. A later audit found that step 745 was missing, so for the water shot at 746 the most recent confirmed flame was at 744. Several cells reignited. The station had five water again at dawn but two cells were still burning. Response timing, prevention and treatment of repeat ignitions remain balance questions.

One rendered frame skipped the visible retargeting phase at 744. The auditor now matches each commitment to its actual dispatch, checks the equipment and reserve, and requires adjacent field samples on both sides of the hit. It rejects a missing refund on an interrupted follow-up. The delayed warning about missing water after restocking was addressed separately at `32e86be2` with managed panel tests. The December 15 [refill after a foam response](#december-15--refill-after-a-foam-response) verified the new text in game.

Two earlier exits with blocked workplaces hit an exception after the final save. Releasing the fire block during scene teardown triggered a native status marker update after renderers had gone away. Scene unload now drops those references without invoking the callbacks. Live resets still release the block. The final trial reached both shutdown markers without an exception or a compute buffer disposal warning. The original installation matched all 46 preflight hashes.

### December 14 · Reading a live population during the factory fire

The first comparison rejected 47 of 48 resident samples. Timberborn's registry kept 100 beavers. The native character population fell from 100 to 99 at step 2 and 98 at step 4. The saves at steps 3 and 6 respectively showed one and two characters with `Alive=false`. Counting those bodies as smoke or heat candidates was wrong. The factory inventory audit passed even though the two population readings disagreed. It now rejects the mismatch.

At `c4211099` the population agreed with a separate scan of living beavers on all 48 steps, covering 4,708 positions. The paired GPU comparison checked 24,676 neighborhood cells. The [factory comparison](../../scripts/qa/season/README.md#held-wind-factory-timing) matched the previous quiet build's fire, air and damage at all seven checkpoints, including all ten inventory effects. A later managed test at `097158e8` also checked a saved reaction on two workers. The living worker regained the smoke penalty on load. The dead worker received neither a bonus change nor an alert.

The same verification build checked the native terrain and soil reads independently. The ordinary backend now fills the planning arrays directly and merges fresh material identities into the sorted list. Removing the duplicate five-plane staging set saves 18 bytes of persistent array payload per cell, about 9.28 MiB on this 128 × 128 × 33 field. That is a storage calculation, not measured process memory. Independent comparisons still require a separate read.

### December 14 · Remaining pauses in an ordinary settlement

The [recorder](../../scripts/qa/baseline/README.md) observed 1,185 native ticks on the same Mac at speed 3. These are Unity update intervals in milliseconds. The earlier runs used the previous compute bundle. The latest run also includes intervening gameplay and planning changes. No fire ignited. The two Wildfire runs each rebuilt 90 layouts over 711 fire steps.

| Measurement | Recorder alone | Earlier Wildfire at 12bea201 | Wildfire at c4211099 |
|---|---:|---:|---:|
| All intervals, p95 | 17.03 | 33.38 | 22.36 |
| All intervals, p99 | 17.71 | 76.37 | 67.76 |
| Scheduled interval, median | — | 67.54 | 67.24 |
| Scheduled interval, p95 | — | 93.75 | 84.26 |
| Resident processing, median | — | 0.865 | 0.437 |
| Intervals at least 100 ms | 0 | 30 | 7 |
| Intervals at least 200 ms | 0 | 5 | 5 |
| Longest interval | 74.90 | 243.93 | 363.63 |

The newer run sampled 69,828 living positions with no reported skips. Four of five pauses over 200 ms coincided with collections. The fifth was the opening step. The longest pause included 0.378 ms of resident processing. A separate 197.5 ms interval with a collection included 138 ms there. Timing alone cannot attribute a collection to the code it interrupted. The median fire step still visibly interrupts the colony. One replay cannot establish a repeatable reduction in the worst pauses.

### December 14 · Factory restart during spread

A new session at `734be65d` opened a private quiet-build save at step 3, with nine burning cells and smoke at level six. The native clock reopened one game tick earlier. Fire time, transport and burning cells matched at steps 3, 6, 12, 24 and 48. The ten inventory effects passed the restart audit. The complete packed cell field differed once at step 12. At (82, 42, 5) the original had 0x1902 and the restart had 0x0800. Both snapshots showed the same dead oak with no remaining log yield. Neither value contained heat or flame. The discrepancy was gone by step 24. Its cause is unresolved.

Both uninterrupted quiet replays matched the earlier quiet build at all seven checkpoints. Across the 48 step intervals the medians were 100.41 and 88.48 ms, p95 was 134.31 and 126.45 ms, and 25 and 19 intervals reached 100 ms. The previous quiet run had 84.20 ms, 135.03 ms and 18 respectively. No step interval recorded a collection. There is no demonstrated improvement to the regular factory pause. The next comparison should separate native layout changes from readback and closure on identical steps. The original installation matched all 46 file hashes after each run.

### December 14 · Spark advice in the settlement

In the [optional panel check](../../scripts/qa/season/README.md) the day 452 Folktails settlement initially had 189 of 190 bread and 119 of 120 grilled potatoes. Both workshops had staff and fuel but neither could fit a batch. Both showed idle. On a new disposable copy the observer made room for a batch during a pause at fire step three. The Grill reported wet fuel and the dry Bakery warned of sparks. Pausing the Bakery cleared the warning before the clock advanced. Resuming left it idle with zero of one workers assigned. All removed goods went back before the next tick.

The dead oak offered irrigation or clearance. The living pine, dead carrot with zero fuel and Lodge had no spark advice. The Smelter was idle. The final run checked all nine selections or state changes in the native panel, audited all 48 fire steps against full native reads and matched the earlier held-wind control at all seven fire, air and damage checkpoints. All 46 original installation files matched after exit. These runs test prevention feedback. The factory fire was introduced by the observer and does not establish a workshop accident rate.

### December 15 · Loading a burning district

[GPU startup](../../src/Wildfire.Timberborn/Simulation/TimberbornFireUpload.cs) now uploads the validated fields directly. Previously the adapter expanded packed material, copied the expanded array, built a dense identity array, validated and cloned the entire snapshot again inside Core, then repacked the fields for upload.

A private .NET 10 Release comparison created a snapshot 33 cells deep with one active owner every 43 cells. Both paths used Core at `db9b4540` to isolate the adapter change. We compared the old conversion sequence with the new upload preparation using the median of five warmed thread allocation counts. At 128 × 128, allocated bytes fell from 48,384,800 to 13,388,064. At 224 × 224 they fell from 149,126,528 to 41,972,896. These figures exclude GPU buffers, visual reconstruction and the rest of the game. They measure allocation during loading only.

A Mac restart of the earlier day 452 factory save passed all 45 full native checks from fire step 4 through 48. Fire and air matched at all five samples. The one-tick native clock offset and the temporary difference in the dead oak at (82,42,5) at step 12 reproduced exactly as in the previous build. The fresh uninterrupted run matched the old fire, air and damage at all seven checkpoints. Both trials accounted for ten inventory effects and restored all 46 original mod files. The 48 scheduled intervals in the fresh quiet run still had a median of 97.77 ms and p95 of 133.98 ms. No claim of improved in-play cadence follows from the allocation result.

### December 15 · Separating readback from closing a building

The [stage trace](../../scripts/qa/season/README.md) now separates the second field read, owner checks and native closure delivery. In the same held-wind Folktails incident the seven checkpoints matched the quiet control for fire, transport and damage. The first step took 250.79 ms. Excluding that opening step left 47 single-step updates with no recorded collection. Medians in milliseconds follow. Individual medians do not add to the median total.

| Work | 31 reused layouts | 16 rebuilt layouts |
| --- | ---: | ---: |
| Whole update | 76.31 | 107.02 |
| Native capture and recheck | 17.69 | 26.22 |
| Other preparation including material changes | 6.44 | 22.43 |
| Dispatch including delta readback | 10.90 | 13.51 |
| Settled field and hot targets | 5.59 | 7.21 |
| Owner checks and closure requests | 2.17 | 1.96 |
| Native closure and pending blasts | 0.94 | 1.05 |
| Outside timed dispatch | 26.59 | 32.94 |

The delta readback timer inside dispatch includes waits for previous GPU work. Its median was 10.20 ms on the 29 reused steps with a recorded readback and 11.43 ms on all 16 rebuilt steps. The additional field and owner checks explain most of the old combined closure interval. Optimizing native status writes alone has little headroom. The largest difference between the two groups is the extra preparation on a rebuild. Compare localized material changes with full reconstruction on the same steps next. The original installation matched all 46 files after exit.

### December 15 · Local changes while haulers work

The same 100-beaver factory burn needed 17 full layouts in 48 steps before the recovered pile change at `48318c2d` and 14 afterward. At steps 33, 35 and 37, membership and planning together went from 15.76, 14.57 and 14.60 ms to 9.62, 9.58 and 9.43 ms. The first change refreshed one pile. The other two needed only a building refresh once pile quantities stopped forcing a rebuild.

At `1ccdc345` the same 11 local updates kept their damage consumer. Median membership and planning went from 9.62 to 9.33 ms. Median managed heap growth within planning went from 740 to 528 KiB. These are process-wide estimates with no collection in those steps. Whole update medians for the three runs were 85.89, 84.05 and 84.27 ms, with 20, 16 and 17 intervals of at least 100 ms. These local savings do not resolve the recurring pause.

Both changes also ran with full verification. Each run checked all 48 native reads and compared all 34 reused layouts against reconstruction, including the 11 local changes. Fire, atmosphere and damage matched the quiet control at all seven checkpoints through step 48. All ten inventory effects were accounted for. The original installation matched all 46 files on exit.

### December 15 · When to conserve the last bucket

Replaying the Iron Teeth Grease Factory trial with the first 100 steps of the burn at normal speed gave adjacent field readings for all four foam and six water shots. Each target was burning with fuel left, then wet and out. The first eight shots alternated foam and water. Native hauling refilled the empty station at step 826. The panel went straight to collecting water, so this run did not exercise the idle message after restocking. One tree was still giving off flame at dawn. The peak was 40 burning cells. This run had different worker timing from the previous one.

Two separate continuations from a single-cartridge trip at steps 604 and 612 verified five and four wet impacts respectively through step 982. Loading preserved the native clock, gear, station and fields. Only the earlier checkpoint produced a foam shot. Both stations refilled to five water by dawn. A missing rendered sample at 805 in the first continuation came well after the last shot.

The last tree in the factory trial went from packed cell `0x71f1` to `0x71f0` at step 982. It had just consumed its last fuel band, with the flame bits still set. A managed replay of that observation previously dispatched a responder. Now only the first state allows an alarm, Warden target, volunteer throw or alternate approach. Both still block walking. The physical trial exposed the state, without showing a worker actually spending water on it.

### December 15 · Hauling wood from cut trees

In the same factory burn, partial pickups used to force fresh world reads even when material layout stayed the same. The native reader can now refresh an owned stack when its goods and declaration still match. On the six affected steps (8, 11, 14, 17, 43 and 46), median body capture plus recheck fell from 16.97 to 11.24 ms. Median process heap growth during capture fell from 896 to 504 KiB. The last pickups at 18 and 47 still took the full path. The median across all 48 whole updates barely changed, from 84.27 to 84.24 ms.

The independent verification run compared all 34 reused projections to full reads, up from 28. All 48 native audits and ten inventory effects passed. Both runs matched the earlier fire, atmosphere and damage at all seven checkpoints.

### December 15 · Direct flame and Wet Fur

The ordinary factory fire produced no sustained direct contact in 48 steps. In a [controlled replay](../../scripts/qa/season/README.md#wet-fur-and-direct-contact), two healthy adults kept their actual positions and native needs. Only their sampled coordinates changed. Both readings came from the same live flame at each of steps 3, 4 and 5. After the first contact the native save had two unfinished doses and no Injury for either resident. The dry adult incurred a 0.25 Injury at step 4. The adult with Wet Fur incurred the same Injury at 5. At step 6 the save held both native injuries and neither pending dose.

A new game session loaded step 3 one native tick earlier with the same exposure state. It reproduced both injury times without repeating the dry resident’s injury. Fire and air matched through step 48. One distant material cell differed at step 12. All ten inventory effects passed. This tests actual need delivery and save continuity. Natural paths and injury frequency still need playtesting.

On December 23 the [contact observer](../../scripts/qa/season/ContactWatch.cs)
used Timberborn's entity registry directly. The uninterrupted replay and
a fresh session from step 3 reproduced both injuries and all ten inventory
effects. The two runs also produced identical Gatherer Flag reports once
per step from 4 through 48. Six flags had no loose ash in range, even
when the map had 11 eligible deposits.

### December 15 · Working beside a burning grove

In an Iron Teeth settlement, the same adult stood beside a burning oak at steps 597 and 607. Neither occupied cell was on fire. Both saves showed smoke exposure without a pending burn or native Injury. Across six incident checkpoints, 121 resident readings had two nearby flame pairs and no direct contact. Five Warden throws ended the fire. The worker’s speed and the native bonus agreed for all 600 observed game ticks, with 10 at 0.6, 100 at 0.3 and 490 back at 1.2. Residual exposure had reached zero by step 797.

An earlier burn with 14 throws failed the old recovery check. The trace ended while the worker was still choking. The saves showed a residual dose of 39 at step 947 and 4 at dawn, consistent with 35 clear steps. The shorter trace cannot prove that worker’s full recovery. The revised check follows each worker separately, requires all penalties to clear and checks dose decay independently. The longer fire still needs a repeat with the extended trace.

Frame pacing remains open. In the instrumented five-throw run, median frame times were 16.66 ms between updates, 45.80 ms on updates without flames and 72.41 ms on updates with flames. These readings include private instrumentation and do not isolate the cost of Wildfire in a normal game.

The extra time during flames appeared mainly while waiting for simulation results. Median world capture plus recheck was almost unchanged at 11.27 ms without flames and 11.35 ms with flames. Dispatch rose from 0.18 to 15.40 ms and the settled field check from under 0.01 to 5.81 ms. All 59 single-step frames with flames recorded a delta readback, with a median of 14.81 ms. Only 96 of 395 without flames did, with a median of 2.88 ms among those 96. Readback includes waiting for earlier GPU work. This comparison cannot separate computation from transfer time.

### December 15 · Cold regions on the GPU

Each 8×8×4 group now checks a shared neighborhood before evaluating heat and transport. A cold group still copies edited cells and clears its outgoing atmosphere and visuals. On Unity 6000.3.6f1 with Metal, six steps on a 35×26×11 grid matched the full calculation for packed cells, atmosphere, visuals and every tick’s fire deltas. The check included a cold wetness edit and an ignition in the last partial group.

The day 452 factory replay matched all seven checkpoints for fire, atmosphere and damage and passed ten inventory checks. Both runs read 3,718 fire deltas over 46 dispatches. Excluding the first, the median readback interval fell from 11.72 to 2.29 ms. Including all 48 step intervals, median update time moved from 84.76 to 84.03 ms and the count reaching 100 ms fell from 17 to 12. First readback rose from 15.79 to 332.20 ms on the first use of the new bundle. Check cold startup separately. These single instrumented runs demonstrate a smaller GPU wait, with substantial host work remaining.

### December 15 · Sending changed cells instead of reading the entire settlement

On 24 of 48 factory steps, the new kernel returned 2,035 changed records including 247 affecting only air. The median was 97 records per eligible step. Each record is 20 bytes. A full read of five 540,672-word buffers transfers 10,813,440 bytes before conversion. These are logical buffer sizes, excluding counter reads and driver overhead. The remaining steps include cold rests, world edits and steps after independent reads.

A separate [audit](../../scripts/qa/season/README.md#checking-filtered-gpu-results) compared all five CPU planes against independent GPU reads at opening and after every one of the 48 steps. All matched. Both the audit and timing run retained the earlier seven gameplay checkpoints, ten inventory results and 3,718 fire deltas. Air-only records did not add fire events.

On the same 24 steps the median time to assemble the settled field and identify hot targets fell from 5.72 ms with the cold group optimization alone to 0.23 ms. Median update duration on those steps fell from 75.46 to 67.58 ms. Across all 48 updates the median fell from 84.03 to 79.99 ms but 16 reached 100 ms, up from 12. First readback on the new bundle took 330.00 ms in the audit and 2.79 ms on repeat. Check the first run of a newly compiled shader separately from sustained performance.

### December 15 · Material changes in an active fire

An isolated material transfer can now use its own GPU receipt as the starting point for the simulation changes. A fresh planning read after saving can also supply a new starting point. This raised eligible steps from 24 to 30 in the same Folktails factory trial, including steps 10, 18, 34 and 38 with rebuilt layouts. The 30 steps returned 2,597 records including 314 air-only changes. The previous seven gameplay checkpoints and all ten inventory effects matched. The independent audit checked all five planes 49 times, including opening.

On the first trial with a newly built Mac bundle, world setup spent 390.08 ms submitting empty groups and waiting for the GPU. There were no emitted changes. First live readback took 2.63 ms. Only the timing build waits explicitly during initialization. This shifts pipeline creation earlier and does not establish a faster load.

### December 15 · Filtered results in the Iron Teeth grove

Replayed the day 216 tainted grove with the new Mac bundle and stage timing. Of 460 simulation steps, 158 read delta records. Sixty of those used the changed fields, including 47 of the 58 single-step updates with visible flames. The earlier run had 59 such flame updates. The respective medians before and after were 14.81 and 2.59 ms waiting for deltas, 5.81 and 0.38 ms for the settled field and hot targets, and 72.41 and 50.73 ms for the whole update. Three earlier flame updates reached 100 ms. None did in the new run. Without visible flames the median step interval rose from 45.80 to 49.79 ms. Intervening frames stayed at 16.66 ms.

Both peaked at nine burning cells. The Warden made five paid throws, saved the same amount of oak fuel and refilled to five water. Worker and bonus matched across all 600 native observations, including 95 choking ticks and 495 at full speed. The first and last throws came three steps earlier this time. Dawn ash was 29 instead of 30. Treat these as two comparable plays, with different worker timing. The factory comparison below holds more of the world constant.

### December 15 · Quiet comparison with the original compute bundle

At `3bd36486`, ran two fresh held-wind Folktails day 452 copies with `WildfireQuietTrace=true WildfireFrameTrace=true`, first with the previous Mac compute bundle (`35ff4617`) and then the optimized bundle (`e506d501`). Same adapter source, effects bundle, 48 steps and settlement input. Both passed ten inventory checks. Clock, wind, fire, atmosphere and damage matched at all seven checkpoints. Neither run recorded a collection on a step interval. Save frames are separate.

| Time in milliseconds unless specified | Previous | Optimized |
| --- | ---: | ---: |
| Median between steps | 16.66 | 16.66 |
| Median update with a fire step | 84.63 | 68.28 |
| Median timed dispatch | 52.80 | 44.68 |
| 95th percentile step update | 128.59 | 118.21 |
| Longest step update | 250.22 | 232.66 |
| Updates reaching 100 ms out of 48 | 17 | 11 |

Of 48 matched steps, 37 had a shorter update and 44 a shorter dispatch. Median paired savings were 11.09 and 9.07 ms respectively. This is one pair on a Mac with previously used shaders. It measures the combined changes. Detailed stage logging was off. The remaining long updates merit work on native capture and material reconstruction. The measurements do not establish hitch-free play.

### December 15 · Terrain edits during a factory fire

The owned adapter now keeps the native terrain bits through support checks and material mapping. Soil sorting also records the slot for each reading. In the held-wind day 452 replay the five steps that read changed columns (3, 5, 6, 9 and 28) read 4, 4, 8, 4 and 4 columns respectively. Median environment capture fell from 11.91 to 5.21 ms. Median heap growth across the whole capture stage fell from 3,196 to 2,232 KiB. The other 43 steps spent 4.50 and 4.40 ms respectively in environment capture. The earlier run also audited GPU results later in the step. Compare these capture stages only.

The independent projection build checked seven terrain refreshes including saves against native voxel scans. Both that build and the separate timing build matched the seven gameplay checkpoints and ten inventory checks. The timing build still had 14 of 48 step updates reaching 100 ms.

### December 15 · Ordered inputs during active simulation

In the same held-wind Folktails factory, the Mac bundle `3a4e7a26` reported all 45 simulation steps through changed records, up from 30 with `e506d501`. The remaining three steps were two rests and one cold material edit. Across 46 reads the new bundle returned 4,208 records including 3,718 fire events. Air-only changes and material markers stayed private. The audit compared the five planes against fresh GPU reads 49 times. Both the audit and the timing run matched all seven gameplay checkpoints and ten inventory effects.

On the 15 additional replay steps, median time to assemble the settled field and find hot owners fell from 7.72 to 0.22 ms. Their median update fell from 100.86 to 84.21 ms, with five reaching 100 ms, down from eleven. Across all 48 steps the median fell from 78.68 to 67.50 ms. Native capture also ran faster in the second trial (19.93 to 15.77 ms) despite identical capture code. Treat the update difference as a single pair with stage logging. The slowest update still took 217 ms.

### December 15 · Extended Iron Teeth grove replay

The day 216 tainted grove took a longer course with the independent GPU audit enabled. The Warden first fetched water at 602 and sprayed at 619, compared with 597 and 608 in the previous timing run. This time the first spray targeted a different oak. The grove needed eleven paid throws. The last observed flames were at 792, with three of five marked cells out of fuel at dawn. The station refilled to five. The first adult spent 10 native ticks coughing, 184 choking and 406 at full speed during the 600-tick watch. The worker speed and bonus agreed throughout, and the residual dose cleared by dawn. This exercises the longer recovery check. Worker timing varies across trials, so this run cannot isolate a change to fire behavior.

All 461 independent comparisons from tick 522 through 982 matched. Every one of the 205 full simulation steps used replay, including all eleven water deliveries. One rendered sample at 638 was missing. Dispatch and GPU checks covered that tick. Separately, all 67 Unity shader tests passed with filtered replay, covering 254 shader steps in 97 captures. The ash washout fixture also checked that changing and removing ash preserves the material history and produces no fire event on either kernel pair.

### December 15 · Remaining pauses in the quiet factory run

Repeating the held factory with stage logging off after packed terrain and ordered inputs matched the earlier seven checkpoints and ten inventory outcomes. Against the earlier quiet run with `e506d501`, median step update went from 68.28 to 67.30 ms, 95th percentile from 118.21 to 102.94 ms, and median dispatch from 44.68 to 35.85 ms. Six updates reached 100 ms, down from eleven. All six were at steps 1–6. The first two took 216 and 160 ms. Between steps the median stayed at 16.66 ms. None of the 48 step intervals included a recorded collection. Save requests were separate.

A replay count describes records applied in the decoder. Later inputs or inspections can still invalidate that result before the settled field is published. The separate stage run spent 5–9 ms settling steps 2–6, 8 and 27 even though the decoder reported a patch. Count actual full reads at publication before claiming they have gone away. The first two updates also follow immediate checkpoint saves. Check a run without those saves before generalizing these pauses to normal play.

### December 15 · Publishing the next orders without another readback

When damage listeners queued the next orders, steps 2–6, 8 and 27 each read all five planes again after replay. These seven full reads remained in a held-wind run with no opening or intermediate saves. Preserving the private completed replay and validating the new queue at publication eliminated all seven. Across those steps the median cost to settle the field and find hot owners fell from 7.83 to 0.10 ms. Both builds still performed a fresh planning read on step 1.

The separate audit compared five planes at opening and after each of 48 steps. All 45 simulated steps replayed without a full publication read. The two timing runs and the audit sampled nine local flames and peak smoke six at step 6, then two flames and peak smoke five at step 12. All ten inventory events and the final clock, wind, fire, air and damage matched the earlier checkpointed trial. Only the final state was compared across all cells.

With stage timing on, the median update containing a fire step moved from 77.03 to 65.78 ms. Twelve updates reached 100 ms before and five after. The first still took 265 ms and a collection coincided with a 232 ms update at step 9. These runs isolate the removed reads more clearly than the overall frame cost. The first fire was requested immediately on load.

### December 15 · Dense Iron Teeth settlement at normal speed

Timberborn 1.1.2.9 migrated disposable copies of the same 0.7.10.2 colony. The 50 × 50 map had 1,176 trees in the source, with up to five rooted at the same horizontal position. The first Wildfire load exposed an unrecognized goods consumer inventory on steam engines. Exclude that run. After binding the native consumer and checking its identity again at admission, both mod runs completed 144 steps and sampled 104,954 beaver positions without skips or ignition.

At 1920 × 1080 with VSync the recorder alone took 143.49 seconds for 240 game ticks. Adding Wildfire took 143.98 seconds. Elapsed time hid severe pauses. One control tick interval reached 100 ms versus 145 with Wildfire. Median intervals at scheduled steps rose from 33.39 to 201.28 ms (Wildfire p95 495.13 ms). Between steps the medians were 33.40 and 33.34 ms.

Membership changes forced 130 rebuilds after the opening read. Across 131 rebuilds median capture plus recheck took 64.65 ms and membership plus planning took 77.16 ms. The environment read accounted for just 1.10 ms inside capture. A prototype reused the previous ordering of unchanged identities. Body capture went from 43.41 to 42.68 ms while scheduled intervals stayed at 201.31 ms. Discarded the prototype.

At `64f274c1` staging carried damage forward by key, dropped retired rows and left sorting to the save codec. Median membership cost fell from 19.77 to 12.46 ms on rebuilds. There were 133 rebuilds and the median scheduled interval remained 201.69 ms. The 95th percentile fell to 219.62 ms in this run. The mix of collections and native changes can vary between runs.

A separate [local trace](../../scripts/qa/baseline/README.md#normal-speed-on-a-private-settlement) started with 12,497 owners. Of 418 additions and removals, 409 were crops, four were trees and five were recovered stock. The 143 intervals had 130 membership changes. Native creation and deletion events covered every addition and removal in this run. Events alone do not prove membership, since some entities never enter the material set and construction can finish later.

On the 131 rebuilds the traced median dispatch stage took 4.16 ms and settling the GPU result took 0.016 ms. In contrast the initial world read took 57.46 ms, material handoff planning 16.32 ms, and checking history before reading the world and checking the staged consumer afterward took 5.46 and 9.74 ms respectively. This population is large enough for routine crop replacement to cause visible pauses even without fire.

### December 15 · Restored accounting on dense farms

The next local trace paired the damage service and burn origins with the immutable owner list used to restore both. Across 132 rebuilds the median initial history check fell to 0.004 ms and the final consumer check including native presence fell to 4.68 ms. Compiling damage cost 10.85 ms, up from 9.85 ms. The median scheduled interval remained 201.71 ms. There were 411 crop additions and removals in this run and no ignition. The time saved inside planning has yet to make the dense colony playable.

During a guarded plan, querying only incoming material identities in the coordinator reduced the median handoff stage from 16.63 to 11.11 ms across 131 rebuilds on another dense trace. The median interval at scheduled steps fell to 185.16 ms with 145 native tick intervals still reaching 100 ms. VSync and the other stages vary, so the full interval change cannot be attributed to handoff alone.

The separate Folktails day 452 held factory burn checked all 48 dispatches, 34 reused layouts and 11 local updates against independent observations. Fire, atmosphere and damage matched the earlier reference at all seven checkpoints, including the nine burning cells at step 3. The ten inventory checks passed. This trial exercised both the accounting change and the scoped archive lookup.

### December 15 · Owner indexes during replanting

Matching sorted owners, witnesses and bindings and looking up individual tree remnants removed several temporary dictionaries. On the same settlement, median net heap growth during projection fell from 1,184 to 120 KiB and during consumer staging from 3,676 to 1,748 KiB. These are process-wide differences on 125 and 126 rebuilds with no collection reported during planning. Across all rebuilds, median projection fell from 4.36 to 3.29 ms and consumer staging from 9.76 to 8.57 ms. The scheduled interval was still 185.25 ms.

### December 15 · Material origins after crop replacement

The next trace copied only the changed pages of the target index. Across 132 rebuilds median registry time fell from 6.84 to 4.72 ms, and handoff planning from 11.29 to 9.52 ms. Median net heap change during the registry stage fell from 3,232 to 2,072 KiB. The comparison excludes any single-step interval with a collection, leaving 126 and 127 rebuilds. Across all measured stages of those rebuilds, median net growth fell from 12,888 to 11,504 KiB.

The dense farm still hitches. The scheduled median was 185.12 ms, p95 was 197.05 ms, and 144 tick intervals reached 100 ms. The recorder alone had one such interval. The remaining read and recheck took 65.22 ms on rebuilds, membership and planning another 53.12 ms. The GPU result took 0.016 ms to settle. The next priority is avoiding settlement-wide work after a small change while preserving the exact owner, quantity and placement checks.

A Folktails factory reload opened the previous build's step 3 save with nine burning cells. All 45 remaining dispatches passed native verification, including 32 layout comparisons and eight local patches. The verification build checked the paged index against the retained bindings. At steps 3, 6, 12, 24 and 48, heat, burning cells, wind and transport matched the uninterrupted fire. All ten inventory effects occurred exactly once across the restart. The native clock was again one game tick earlier. The only packed cell difference was the previously observed distant tree at (82, 42, 5) at step 12, which matched again by step 24.

### December 15 · Registry checks within a single read

During replanting, the capture already resolves most remaining bodies against the native registry. Keeping those answers within the same guarded walk reduced median final recheck time from 8.86 to 2.50 ms. The dense trace had 132 rebuilds, no ignitions and 104,954 beaver samples without skips. Median read plus recheck fell from 65.22 to 58.36 ms. The scheduled median was 179.62 ms and 144 tick intervals still reached 100 ms. Nothing from that list of verified positions is carried into the next dispatch.

### December 15 · Damage accounting during material planning

A worker rebuilt the damage registrations while the game thread prepared projections, bindings, the owner index and the handoff. On the dense Iron Teeth farm all 132 jobs finished by the time material planning completed. The median job lasted 12.48 ms. Median planning after membership fell from 42.94 to 30.18 ms. The scheduled tick interval fell from 179.62 to 151.25 ms, but capture and other work also ran faster. The worker alone cannot explain the whole difference.

The Folktails factory verification run forced the same path on a smaller settlement. All 14 rebuilds ran the job and the other 34 steps reused their layouts. Independent reads passed on all 48 steps. The fire, atmosphere, clock and damage matched at all seven checkpoints and ten inventory effects applied exactly once.

With normal scheduling and the worker timing switch off, the farm had 133 rebuilds. Median planning took 30.79 ms. The scheduled median was 168.49 ms, p95 was 188.96 ms, and all 144 scheduled intervals reached 100 ms. The recorder alone measured 33.39 ms at the same ticks. No fire started. This still leaves a serious pause on a settlement with around 12,500 material owners. The 8,192-body cutoff is a conservative choice between the two colonies tested. We have not measured a crossover population.

### December 15 · Reviewing a contaminated burn

The Iron Teeth grove audit compared every material word consulted during the initial inspection, the dialog and confirmation against the GPU at step 596. The ordinary build can now use the completed field for all three. The copied save independently confirmed 48 of 48 nearby crops and 51 of 107 trees downwind. The review counted five eligible oaks, five adjacent fuel tiles and one downwind tile. All five spark sites lit at step 597.

The Warden sprayed five times. The last sampled flame was 57 steps after ignition and 29 ash units remained at dawn. The stored reserve returned to five. The full field checks passed through step 982. An earlier replay targeted another tree first and burned longer, so this trial checks the review and response without establishing a fixed time to extinguish the grove.

### December 15 · Which way is downwind?

Two normal-clock Iron Teeth copies started with the same five contaminated oaks, one staffed Warden station and 83% wind strength. The [paired audit](../../scripts/qa/season/windshift.py) verified that only the wind direction changed in the starting worlds. Both dialogs fit at 1920 × 1080. Both showed five spark sites and the same 48 crops and 107 trees within ten tiles. The camera stayed fixed.

| Direction shown | Adjacent fuel tiles downwind | Crops downwind | Trees downwind | Peak sampled burning cells | Dead crops at +200 | Dead trees at +200 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Right, toward the farm | 1 of 5 | 48 | 51 | 9 | 17 | 27 |
| Left, toward the forest | 5 of 5 | 0 | 68 | 311 | 0 | 63 |

The preview counts matched an independent census in the first ignition saves. All 155 plants could still be identified 200 steps later. All 17 dead crops had full contamination. Both Wardens made eleven throws over the course of their respective trials. The first fire went out, while the second still had one burning cell at dawn. The observer saw all 460 dispatches per run but missed one rendered sample on the right and three on the left. These two plays illustrate a choice between risks. They do not establish expected losses or a safe wind direction.

### December 15 · When the same oak keeps reigniting

In the farm-facing trial the Warden sprayed one oak eight times in a row. The [paired replay](../../scripts/qa/season/relit.py) starts at step 637 during the third trip to that oak. Four oaks are burning. The station has one unit of water left and the worker is carrying another. All three copies resumed the saved trip, sprayed at 641 and saw the oak reignite at 644. At 647 the saved fire and air fields still matched exactly, and both candidate trees were burning.

| Targeting after reload | Second spray | Water sprays through dawn | Last sampled flame | Remaining fuel across the five oaks |
| --- | --- | ---: | ---: | ---: |
| Previous selector | Same oak at 652 | 8 | 771 | 36 |
| Try a reachable neighbour, prototype | Adjacent oak at 654 | 5 | 703 | 50 |
| Try a reachable neighbour, final build | Adjacent oak at 654 | 5 | 715 | 46 |

Both new builds chose the neighbour at 645, then came back for the original oak at 682 and 694 respectively. Each station refilled to five. All runs completed all 345 dispatches. The prototype missed one rendered observation at 838, well after the fire went out. An earlier control with extra synchronized folders in the trial installation was excluded.

This comparison shows a shorter fire and three fewer water charges in one firefight. It did not save the farm. All 155 nearby plants could be followed to step 837. The same counts of 17 crops and 27 trees already contaminated at reload were dead in each run. A fresh run from dawn can also end in five sprays without triggering this preference, depending on the first target.

### December 15 · Refill after a foam response

A separate day 216 trial used the new targeting with a working Grease Factory. Ten contaminated ash and one water yielded four foam cartridges and one badwater. The station received all four before the burn at 704. The fire reached 42 burning cells. Each of four foam and five water applications hit live fuel and left the target wet and out. After the third foam shot there was no safe follow-up. The Warden brought the water back, taking station stock from two to three before the next pickup.

The empty station showed the Warden fetching water at 828. With five units back at 855, the panel read “Water is available again.” The fire continued after the refill. The last burning oak spent its final fuel at dawn, step 982, and still showed flame in that save. This run verifies the return, stock and panel, without establishing that one Warden can contain a larger fire. All 460 dispatches completed. Five rendered samples were missing outside the impact checks.

### December 15 · Cooling after the last foam response

The [next-day replay](../../scripts/qa/season/burnout.py) loaded that step 982 save at day 217 dawn. The lone oak still showed flame with zero remaining fuel. It stopped burning on the first dispatch. Maximum heat dropped from 15 to 4, reached 1 at step 987 and was gone at 988. The final smoke reading was at 986. The staffed station stayed at five water and showed “On watch. No active fires.” No more shots or fires followed through day 218 dawn. The ash total fell from 133 to 126.

All 461 dispatches had rendered observations. The independent GPU comparison matched at opening and after every dispatch, including 21 steps that used filtered results. These timings describe the simulation. The observer does not measure the visual fade.

### December 15 · Owner checks during replanting

On the same dense Iron Teeth farm the material planner now tracks permissions by native target ID. Damage validation compares keys in registration order and keeps a lookup only for skipped owners. The following medians are from three local traces at normal speed.

| Build | Rebuilds | History index (ms) | Material handoff (ms) | Membership plus planning (ms) | Scheduled interval (ms) |
| --- | ---: | ---: | ---: | ---: | ---: |
| Prior worker build | 133 | 7.71 | 9.58 | 43.43 | 168.49 |
| Target permissions prototype | 132 | 7.28 | 7.58 | 40.88 | 151.34 |
| Target permissions and ordered damage checks | 133 | 6.81 | 7.52 | 39.75 | 151.68 |

The median net managed heap increase during indexing on collection-free rebuilds fell from 2,072 to 1,208 KiB. This measures process heap changes, including overlapping work. Every run sampled 104,954 beaver positions without skips or ignition. Each still had six collection intervals and all 144 scheduled intervals exceeded 100 ms. The recorder alone had a scheduled median of 33.39 ms. The difference in wall time is larger than the measured planning savings and includes frame pacing. The final capture and recheck still took 57.70 ms.

The Folktails factory burn passed 48 native audits with 34 reused layouts and 11 patches. Fire, air and damage matched the previous build at all seven saves and the same ten inventory effects occurred.

### December 15 · Replacement trees after burnout

The same Iron Teeth dawn ran again with the revised damage lookup and full native projection checks. In both runs all 168 trees had the same cutting yields immediately after loading as in the source save. The complete saved Wildfire state matched too. The one partially burned tree with five standing logs kept them through the day.

By the next dawn two new oaks stood where two trees had spent their fuel. The old damage entries had retired. Each new identity had zero damage and no last-hit tick. Each root already had 15 fuel and zero harvestable logs. This is a balance concern for replanting firebreaks. The test distinguishes a fresh tree from refuelling the original.

Packed cells and air agreed between runs at opening, steps 992, 1022, 1082, 1182, 1332 and dawn at 1443. The 163 tree damage records common to the two final saves matched. Total stored water differed by one unit at step 1082 and dawn. The native audit covered all 461 scheduled steps and one during shutdown. It missed 22 rendered samples after cooling.

### December 15 · Soil moisture after the drought

Repeated the [burnout continuation](../../scripts/qa/season/burnout.py) with soil uptake enabled, using the same day 217 dawn, shader and normal cadence as the earlier field audit. In both copies the last flame disappeared immediately. All seven checkpoints through dawn at step 1443 agreed on air and every packed cell bit except wetness.

At step 1022, 15 roots were wetter than in the earlier run. At 1082 there were 95. At 1182 there were 170. At each checkpoint we matched each changed cell to its owner's native coordinates, excluded liquid overlap and checked the soil band at that elevation against the saved terrain and moisture layers. An empty layer below suspended terrain occupies the first native column slot. The pine at (47,58,16) stayed dry with moisture 16 below and only 3.172 at its own roots. The pine at (48,50,16) went from dry to one band at 1082 and two at 1182.

At the next dawn all 170 eligible roots matched their soil bands, including 119 oaks, 21 pines, four birches and 26 blueberry bushes. No crowns or buildings gained water. The Warden made no throws. The audit observed 461 dispatches and verified 21 filtered steps. One rendered sample was missing at 1333. This measures moisture recovery during a quiet day. It leaves open how much of a subsequent fire the irrigation would stop.

### December 15 · Private Mac package with Wildfire alone

Ran the [package trial](../TEST_PLAN.md#mac-package-trial) three times with the same 84 files extracted from the 8abfab08 tester ZIP. Timberborn 1.1.2.9 was in Experimental Mode on macOS. Each run loaded all four bundles and installed the tools. The manual saves listed Wildfire 0.1.0.0 alone. The original 46 installed files matched their checksums after each exit.

- Folktails, 50×50. A shower visitor resumed washing with visible bubbles. From step 16492 to 16494 the shower kept its three remaining bars and one beaver retained Clean Fur. The paid visit did not debit another bar.
- Iron Teeth, 128×128. From step 719 to 730 the Warden's loaded foam charge cleared. Station stock stayed at three. Nine cells were burning at the manual save.
- Started a fresh process from a copy of that manual save. Saved again while paused at step 730. The complete Wildfire runtime record, packed cells, air, Warden cargo and foam state matched. The initial fixtures came from development trials. Only this last load started from a save written with Wildfire alone.

These checks cover existing colonies and a live incident. They leave fresh settlement creation and the stable game branch unverified for this ZIP.

### December 15 · Official Lakes from New Game

The 8abfab08 playtest ZIP still rejects the first official map shown to Folktails. Its 2,000,000-cell ceiling misses Lakes by 162,688 cells. A new Mac package raised the ceiling to 256 × 256 × 33, keeping the overflow-safe rejection above it. The following results apply to the new package only.

- In Experimental 1.1.2.9 with only Wildfire enabled, Folktails / Lakes / Normal reached the naming prompt with a finished district center. The runtime imported 5,060 owners at step zero. Nine adults and four children appeared. The game reported 15 seconds to load.
- Under Demolish, **Plan a burn** on a single pine showed two neighboring fuel tiles, one downwind and 77% wind toward the lower left. Confirming started a fire at step 4. At step 35 two cells burned. The game saved in 1.71 seconds.
- A new process loaded the resulting save in 13.84 seconds. Saving before unpausing reproduced the entire Wildfire record, beaver identities and inventories. The native clock read 954 instead of 955. By step 148 the incident had killed 56 trees and six cells were still burning. All 13 beavers remained. This was an unattended planned burn, not an accident rate or late-game performance test.
- At 1920 × 1080 the visible warning at y=140 did not focus the fire. Clicking empty space at y=89 moved the camera. The old transparent click target ended above the notification.

### December 15 · Click the visible fire warning

Replayed the same Lakes save from step 35 with the native label handling clicks. In the packaged game the old empty region at y=89 no longer moved the camera. Clicking the text at y=136 focused cell 232800. Clicking a later wrapped warning at y=135 focused cell 299613 (93, 146, 4). Each matched its current notification. The manual save at step 72 contained 112 burning cells. Both the label and the new camera location were visible. This checks the installed English UI at 1920 × 1080. Other scales and translations remain untested.

### December 15 · One warning per grove and peak heat navigation

Replayed the Lakes incident from step 35 with just the f98cd936 Mac package on Experimental 1.1.2.9. Two issues surfaced during testing. The active runtime had skipped grid initialization for warning distances. Centering the camera on a hot treetop also left the painted tile away from the center of the screen. Both fixes are included here.

- Through step 148 the game sent five notifications, down from 34 in the earlier replay. The first arrived at step 36 in both runs. Fire reminders arrived at 66, 96 and 128, with one separate plant loss at 126. These are successful sends. The packaged build omits suppressed updates from the log.
- At step 72 the previous click test and this replay each had 112 burning cells, total smoke 1,110 and steam 273. The saved air fields matched. The native clock differed by one tick, the fire phases differed and 12 packed cells differed alongside changes to native trees. This checks comparable incidents without claiming identical simulation state.
- While paused, **Find peak heat** centered a reading of 15/15 on level 3 and later 15/15 on level 5. The hover reading and fire warning fit together at 1920 × 1080. At fast speed the displayed peak can move while the camera travels.
- The unattended burn was still spreading at step 296, with 20 burning cells, 113 tree deaths and all 13 settlers present. The initial review reported two adjacent fuel tiles. That local count gives little indication of how much connected woodland can burn. Test a firebreak and improve the review before judging Normal difficulty.

### December 15 · How far does the fuel extend?

A separate traversal of the packed Lakes field at step 35 found 126 connected columns including the lit pine. By step 296, 113 columns had lost fuel. Of those, 110 belonged to that original group. This explains why the review now distinguishes immediate neighbors from connected fuel and keeps the firebreak warning. The count measures contact only. Verify the text and dialog height in a new package, including the longer contaminated crop review.

### December 15 · Planning a firebreak on Lakes

Two Folktails runs used the 100d126f Mac ZIP alone on Experimental 1.1.2.9, Normal. Both started in the same new colony, with a shared step 11 save. A 22-tile path followed the natural slope. The player selected the same pine at (98, 138, 3) in both runs.

| Preparation | Review | First spark | Cooled save | Pine deaths |
| --- | --- | --- | --- | --- |
| Mark the two adjoining saplings for removal and let the builders finish | 0 adjacent, wind 28% toward upper right | 118 | 313 | 1 |
| Leave both saplings in place | 2 adjacent, at least 100 linked, wind 17% toward left | 124 | 267 | 131 |

Both reviews fit the English dialog at 1920 × 1080. Before the builders worked, the first review also showed two adjacent and at least 100 linked. Canceling it left the pine intact. After the burns, the count of columns that lost fuel matched the native tree deaths in each run. All 13 settlers remained, heat and smoke were zero, and the heat locator gave way to the cold reading. Wind differed across the reload and six fire steps separated the starts. This demonstrates a playable way to manage exposure. It does not establish a safe clearing width.

The isolated pine showed fertile ash 2/3 and 16/24 fuel. The root had zero fuel and both higher cells retained eight each. That is a useful check for whether a second order or a spontaneous spark can bypass the spent base.

### December 15 · Spent bases and a contaminated grove

The previous spark search chose the lowest cell with fuel, which could move a spark up a burned trunk. The a95bf474 package checks the actual base level for planned and spontaneous ignition. The shared selection tests cover a missing or spent foot, a raised structure, residual heat and another fueled tile on the same floor.

- **Folktails.** Loaded the cleared Lakes save at 117. The pine caught at 118 and died at 151. Inspection showed the burned-out base, 16/24 fuel above and fertile ash 2/3. A second burn order on the same pine produced a warning about missing base fuel. By step 210 the saved layers still held 0, 8 and 8 fuel with no heat, smoke or fire. No spontaneous ignition roll was due.
- **Iron Teeth.** Loaded the staged 128 × 128 grove at 522 with only Wildfire enabled. The review skipped one wet target, offered five sparks and identified 62 other connected tiles. Of the plants near contaminated fuel, 48 of 49 crops and 51 of 107 trees were downwind. Both dialog buttons fit at 1920 × 1080. Cancel left no order, heat, smoke or flame in the step 526 autosave. The original fixture included other development mods and deliberately contaminated oaks.

Both sessions loaded the same 84 packaged files and restored the original 46 files after exit. The checks cover Mac Experimental 1.1.2.9 in English.

### December 15 · Ash at a Gatherer Flag

The a07b3cd0 tester ZIP loaded an Iron Teeth settlement on Mac Experimental 1.1.2.9 with only Wildfire enabled. The day 218 fixture starts at step 1443 with 41 fertile units across 36 cells. The extracted files matched the package. The original 46 mod files matched their checksums after exit.

The native assembly suite passed 2,697 tests, including survey checks for changed deposits, protected soil and nearest targets. The live check ended after loading. Still check the flag layout, camera destination and counts during collection, then save and reload. A deposit on an upper floor can be close enough to show but unreachable by the crew.

### December 15 · Looking past a blocked ash deposit

The 3a1e3511 Mac package loaded the day 218 Iron Teeth copy with 36 ash cells. The session lost focus before inspecting the panel. The manual save check remains open. After exit the original installation matched all 46 files.

The 58c61d50 ZIP has 84 matching extracted files. In a separate .NET 10 replay, its survey ran on the archived opening, carrying, delivered and next dawn fields. We inferred plant protection from the saved oaks and kohlrabi at these sites. The four flags at x 58 through 61, y 65, z 16 initially counted 1, 2, 3 and 4 loose units. Each locator visited every site once and wrapped to the first. The nearest was always on level 17. At x 59 a second click selected (66, 51, 16). By pickup, a new kohlrabi protected that site. A different crop at (67, 52, 16) had cleared and the saved carrier held its one unit. The second flag then showed one loose unit and 25 protected. This is a changing survey, not a reservation list.

Assembly tests covered checking all direct entrances before a detour, keeping the destination through both bends, direct escape from smoke and rejecting a continuous plume. All 2,704 native assembly tests passed. The ash model agreed with the previous package across 15 archived checkpoints. Still check the locator, a loaded gatherer walking around smoke, interruption and manual reload in the game. Recheck Warden withdrawal with the shared route planner.

### December 15 · Ordinary gathering and the player build

In Timberborn 1.1.2.9 the worker tries another job immediately only on `ReleaseNow`. Native gathering retries without its priority filter when the first search fails. In c28b7b21, a disabled, full or unavailable ash job now yields immediately. In the next live trial, give one flag access to both food and ash, block the ash, check ordinary gathering and restore access. Check another load with cargo in transit.

The Mac ZIP from c28b7b21 had 84 matching extracted files and SHA-256 `bdb8652d7a82454beda42920969245bcc9d34d2d561f39c80283ff3dd3920d39`. The first run against the player DLLs exposed 36 tests relying on development diagnostics or their callbacks. The [package check](../TEST_PLAN.md#mac-package-trial) now verifies quiet operation and uses a beaver position read to exercise reentrant calls when step logging is off. Both development and extracted player assemblies passed 2,707 tests with zero skips. Replaying the new DLLs matched the previous ash results at 15 saved checkpoints and all 16 flag readings.

In a separate .NET 10 in-memory settings comparison, 41970de5 reduced a switch lookup from 12 reads and 448 allocated bytes to one read and zero measured bytes for both present and missing settings. Frame timing in the game remains unmeasured for this change.

### December 15 · When the nearest hillside is blocked

A search replay placed 156 deposits in a 13 × 12 rectangle within the flag radius. The nearest 155 paths failed and the last succeeded. With three fire revisions per five decisions, c28b7b21 reached only 102 distinct sites in 1,000 decisions. The first failures expired before the search finished, so the worker repeatedly started over without offering ordinary work.

In 33134242 the extracted player DLL reached site 156 and offered ordinary gathering 77 times at each of five simulated cadences. The replay assumes no food job accepts an offer. A second test follows the search back to the oldest failed route when even the last site is blocked. Arrival restores distance priority for expired failures. Both build modes passed 2,709 tests and the 15 saved ash checkpoints and 16 flag readings still matched. These are search and field checks. Actual berry pickup alongside ash still needs a live flag.

### December 15 · Timing a bucket and replaying five Warden shots

We [replayed the two delivered responses](../../scripts/qa/season/README.md#compare-water-timing-across-random-seeds) on Metal, using the 3fc67b47 player package. For each incident the original seed was a separate check. We then varied the fire seed 128 times per schedule. Each comparison held the initial field, weather and water targets fixed. These runs measure what the water accomplished once it arrived. They cannot estimate how often a volunteer or Warden will reach the fire.

**Folktails.** In the [day 80 crossing](#december-14--a-bucket-before-the-second-flame), the two archived settlements had identical fire and air fields at ignition. With the original seed, the complete packed values of every hot or burning cell matched both live traces for all 60 steps. The prepared crew's first throw was at step 13.

| Step of the only bucket | No second burning cell through step 60 | Fire out at step 60 |
| --- | ---: | ---: |
| No bucket | 0/128 | 0/128 |
| 9 | 115/128 | 115/128 |
| 11 | 103/128 | 103/128 |
| 13 | 83/128 | 83/128 |
| 15 | 64/128 | 64/128 |
| 17 | 34/128 | 34/128 |

All scheduled buckets landed. At step 13, 34 fires had already spread and 11 more spread on the same step as the throw. In all five schedules a single bucket stopped every fire that would first have spread on a later step. This makes the route to the bank worth considering before increasing the dose. It leaves open what a second volunteer can do after spread.

**Iron Teeth.** Start from the [four oaks at step 637](#december-15--when-the-same-oak-keeps-reigniting). With the recorded seed, five water shots reproduced 140 live flame counts and peak heat readings. Every hot or burning cell matched at the three saved checkpoints. The last flame was at 715. Without the shots, three cells were still burning at 777.

| Schedule over the following 140 steps | Fire out | Median burning cell-steps | Median fuel bands lost |
| --- | ---: | ---: | ---: |
| Withhold the five shots | 3/128 | 493.5 | 39 |
| Five shots at the recorded cells and times | 128/128 | 213 | 16 |

All five shots landed in every replay. The Warden reduced total burning cell-steps and fuel loss in every pair. Neither branch ever reached a fifth burning cell. This is a test of extinguishing persistent flames in an already damaged stand. It cannot predict plant survival, control of a growing front, or relative faction strength.

We excluded the larger nine-hit foam incident. Its isolated hot field first diverged from the live fire at 713, before the first discharge at 725. Only seven of the nine targets were still eligible on schedule. The native refill trial remains evidence of nine real hits. We cannot attribute avoided damage to those hits from this isolated comparison.

The subsequent bank selection change at 6b305ea8 credits a direct throw when comparing travel distances. Both the straight-line estimate and the measured route omit the extra walk when the target is in reach. The fallback walk must still be safe. The native editor checks chose a five-tile bank over a six-tile trip and rejected the shortcut for excessive height or an unsafe fallback. Check the effect on actual arrival times in a fresh colony trial.

### December 15 · Can the next bucket catch a spreading fire?

In the crossing save at step 10, all three volunteers had the path at (36, 23, 4) as their approach to the pine. They filled at steps 10, 11 and 13 in the live colony. The first throw put out the only flame. The other two volunteers returned their water.

We replayed the same 128 seeds with the Mac package at 0baf29fd. The dry and one-bucket controls reproduced all 258 earlier rows including the recorded seed. On the extra opportunities below we assumed a loaded volunteer had reached that path tile. Each used water only if the footing was safe and there was a burning cell with fuel within reach. The nearest eligible target won. The [comparison](../../scripts/qa/season/README.md#compare-water-timing-across-random-seeds) keeps all earlier throws when measuring the last one.

| Steps when water could arrive | Last throw used | Extra fires out from the last throw | Total out at step 60 |
| --- | ---: | ---: | ---: |
| 13 | 128 | 83 | 83/128 |
| 13, 14 | 37 | 19 | 102/128 |
| 13, 16 | 42 | 22 | 105/128 |
| 13, 20 | 39 | 21 | 104/128 |
| 13, 24 | 33 | 16 | 99/128 |
| 13, 14, 16 | 24 | 11 | 113/128 |
| 13, 16, 20 | 20 | 8 | 113/128 |

All schedules prevented spread in the same 83 cases. The extra water at steps 16 and 20 put out 30 of the 45 that had spread. Even three opportunities left 15 fires burning. A first throw at step 9 alone had put out 115. For this layout, shortening the trip to first water is still valuable. The later throws show why it also helps to keep a usable approach when the first target disappears. These times assume arrival and do not establish a reason to delay a ready volunteer.

The package from b7ec9058 repeated all 1,032 results with the player’s local aiming code in place of the independent search. That checks target choice from the path. A live trial still needs to measure whether the new rule keeps volunteers on their walk after another worker puts out the original target.

### December 15 · Two approaches to the last oak

Two older Iron Teeth saves at step 797 show a Warden carrying one water toward (65, 55, 16). The cell traces match both saves at that step. The oak used its last fuel band at 798 and lost its flame at 799. Another oak at (63, 54, 16) was still burning with six fuel bands. Both Wardens withdrew with their water at 799.

One destination at (63, 55, 16) was one tile from the second oak. The other at (65, 57, 16) was more than three tiles away. The foot and head cells at both destinations had zero heat and flame at steps 797 through 799. Smoke was absent there at 797. The trace lacks local smoke at 799.

The native selector test reproduces the relative positions and spent flame. Only the first approach finds a replacement. The changed executor checks an already loaded Warden’s existing destination before retreat. Verify actual arrival, route safety, retained water and a possible second target in disposable copies. Neither trace proves another shot would have landed.

### December 15 · What does one foam cartridge buy?

Two recorded Iron Teeth runs began with five burning oaks, five water at the station, the same Warden, matching fire and air fields, seed, clock and wind. One station also had a finished cartridge. In both runs the Warden reached the same oak 15 steps after ignition. With foam the next oak got water three steps later, while the plain trip needed another twelve steps. The Warden covered the same five oaks in different orders. The last flame went out at age 50 with one water left at the station and age 61 with none left. All five trees survived to dawn in both runs. This counts station water only. Producing the foam also consumes water and contaminated ash.

The plain trial also tested a smoke detour. A private safety reader added smoke at head height on the route from step 606 through 613. At 607 the observer counted 65 smoke units while the actual save contained 62. Both saves still matched cell for cell, including air. The Warden hit the first tree at the same time in both runs, but the observed travel times cannot isolate the effect of foam.

The [paired replay](../../scripts/qa/season/primer.py) used the extracted Mac player assemblies and compute bundle from `a784b05a` in Unity. On the recorded seed the hot cells matched both runs on all 99 observed steps through age 100. Neither trace sampled age 41. The hot cells agreed through age 17, then differed at the second spray. The two schedules accumulated 169 and 209 burning cell-steps respectively and both spent 16 fuel bands.

Held wind, same starting field, 128 additional seeds per schedule. Every scheduled shot hit burning fuel.

| Schedule | Shots at ages | Out by 100 | Median burning cell-steps | Median fuel bands spent |
| --- | --- | ---: | ---: | ---: |
| One cartridge and four water | 15, 18, 28, 38, 50 | 127/128 | 173 | 14 |
| Five water | 15, 27, 37, 49, 61 | 127/128 | 213 | 17 |
| First four plain trips only | 15, 27, 37, 49 | 1/128 | 253 | 20 |
| Omit only the primed follow-up | 15, 28, 38, 50 | 1/128 | 256 | 20.5 |

Against five water the primed schedule reduced burning cell-steps in 127 pairs and increased them in one. It spent less fuel in 121, the same in six and more in one. Both missed containment on the same seed. The third row withholds the last plain delivery to isolate its value. An actual station short of water could restock or send a different response.

The fourth schedule isolates the second shot by replacing the opening foam hit with an equivalent water hit and omitting the follow-up at age 18. It keeps all later targets and arrival times fixed. In all 128 pairs the extra spray reduced both burning cell-steps and fuel use. The median paired reductions were 83 cell-steps and six fuel bands.

The recorded schedules came from earlier worker builds. The experiment measures suppression after delivery and cannot predict current routing, fire frequency or overall faction balance.

### December 15 · How often was a responder standing in fire?

We screened 127 archived district runs with held wind, a season marker, a completed lock and a dawn save. For each incident checkpoint with an owned field in format 1, we looked for living residents whose native behavior manager named a Warden or borrowed duty executor with matching saved work. There were 249 checkpoints with such workers. Rechecking their saved positions independently with the [proximity classifier](../../scripts/qa/season/proximity.py) gave the same contact count, even including flames on spent fuel.

| Running executor | Runs with observations | Worker observations | Flame at feet or head | Smoke at feet or head |
| --- | ---: | ---: | ---: | ---: |
| Warden | 76 | 170 | 0 | 13 |
| Borrowed duty, including returns | 47 | 188 | 0 | 2 |

The checkpoints sample a few moments in repeated scenarios across several builds. They can miss an entire burn between saves. These are neither injury rates nor a comparison of similarly exposed populations. In particular, the recovery tests that deliberately applied a native Injury did not establish direct flame exposure.

The Mac playtest at `acb5bda3` gives Warden gear the same one-step grace as Wet Fur. The two share a single protection tier. The [native component check](../../scripts/qa/native/GearBench.cs) verified ownership through active response phases, interruption, tank return and death with the extracted player assemblies. [Exposure checks](../../tests/Wildfire.Core.Tests/FlameExposureTests.cs) cover mixed protection, gaps and reload. The rule changes injury timing only. No new in-game escape or containment benefit has been demonstrated. The [skirt study](../../art/fire-response/attachments/README.md#warden-skirt-study) is separate from this rule.

### December 15 · Can a quick follow-up compensate for late arrival?

We replayed one pine fire with the Mac player assemblies from `acb5bda3` in Unity. Each number counts fires with **no flames at step 60** out of the same 128 seeds. The recorded seed was checked separately. All untreated fires were still burning. The opening hit always lands on the pine. Later opportunities require safe footing on the same path and a burning target with fuel in reach. Offsets are fire steps after the first hit.

| First hit | One hit only | +3 | +12 | +3 and +7 | +3 and +13 | +12 and +22 |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 9 | 115 | 127 | 122 | 128 | 128 | 124 |
| 11 | 103 | 113 | 112 | 119 | 115 | 112 |
| 13 | 83 | 105 | 95 | 113 | 107 | 95 |
| 15 | 64 | 77 | 70 | 87 | 81 | 71 |
| 17 | 34 | 56 | 47 | 72 | 60 | 50 |

At step 13, two quick follow-ups brought 30 more fires to zero flames. They could not undo the initial spread. Moving the first hit four steps earlier prevented spread on 115 seeds instead of 83, even with just one dose. At step 17 even the quickest three opportunities left 56 fires burning. The first delivery is worth measuring separately from the return trip.

The [response window replay](../../scripts/qa/season/README.md#compare-water-timing-across-random-seeds) varies timing on one terrain and wind pattern. The two longer three-shot schedules borrow intervals from earlier Warden trials, one of which included extra smoke. The replay simulates no workers, gear, inventories or travel. It cannot rank the factions or tell us whether a Warden could actually make those shots on this path.

### December 15 · Two Warden targets from one safe stop

The earlier five-oak run recorded the Warden at (62.5, 16, 55.5) before the foam shot and (63.5, 16, 56.5) before water. Those are physical Unity positions. The second tree stood at (63.5, 16, 54.5), already within range of the first stop. Navigation reported a doorway one tile away from the worker on the second shot.

The [native spray check](../../scripts/qa/native/SprayBench.cs) uses those relative positions. At `ffcf1c34` the extracted Mac player assemblies exercised a foam discharge, preparation for the next shot, and one water discharge without starting a walk. An interrupted executor with its old phase intact had been able to prepare a spray before `cf88ec79`. The same component test now rejects it. The check directly supplies field changes and calls the inventory receipts. It does not simulate the station journey or GPU timing.

For the next paired trial, compare physical positions printed by [primer.py](../../scripts/qa/season/primer.py) at the last sampled step before each of the first two impacts. The samples cannot prove continuous stillness. Confirm two different wet targets, the single station draw and the time between shots. The earlier three-step gap remains a historical observation.

### December 15 · A crossing where the second bucket matters

In the original crossing the fire ended before we could see whether a volunteer would keep walking toward an extinguished target. We selected a case for that check using the extracted Mac player at `ffcf1c34`. Starting at step 10 and changing the seed to 1622141229 failed to reproduce the spread seen when branching at ignition. The intervening field history matters.

For the [new crossing trial](../../scripts/qa/season/bell_spread.py), change just the four bytes of the simulator seed to 3117146297 in a private copy at step 16320. The ignition, weather, clock, field, beavers and pond remain unchanged. We loaded that copy's snapshot through the player codec and replayed it on Metal. The pine at (34, 23, 4) ignited (34, 24, 4) at age 11. From (36, 23, 4) the second fire is diagonally in reach.

| Scheduled opportunities | Flames at age 60 | Fuel bands spent |
| --- | ---: | ---: |
| None | 22 | 185 |
| Pine at age 13 | 14 | 116 |
| Pine at 13, local throw from the path at 16 | 0 | 3 |

This seed was chosen for the opportunity to redirect a second bucket. The field replay assumes the workers arrive. The packaged native settlement still needs to demonstrate their travel, custody of each unit, and actual throws.

### December 15 · A loaded volunteer walks around smoke

In the [native editor check](../../scripts/qa/native/BucketWalkBench.cs), a volunteer starts with one water. A patch of dense smoke at head height blocks all direct approaches. Timberborn’s walker reaches two bends, then the original throwing spot. The executor permits one throw there. The field, flat navigation geometry, employment and initial load are supplied.

The first implementation searched again after loading at the first bend. It sent the volunteer another tile out of the way, delaying the final leg from 0.32 to 0.34 hours of duty. Saving and rechecking the remaining stops restored the original 0.32 timing, including a second save before the worker’s next tick. Saving midway through the first leg also preserved both bends. In the extracted Mac build the uninterrupted walk and both reload points reached the throw at 0.34 duty hours. With clear air the resumed walk took one direct leg. With a wider plume or a recall the worker retained one water and the return assignment. Actual arrival back at storage is outside this check.

A separate replay used the saved fields and 1,003 nearby adult positions from 92 Folktails checkpoints. Each position ran a target search and a volunteer redirect with two supplied navigation responses, straight paths and universal rejection. Checking shared stops once reduced path queries from 68,673 to 55,133. All 4,012 results agreed on success, target cell and approach. Most savings were in the blocked case. These are repeated snapshots of a small set of layouts. The exercise counts requests and cannot establish frame times or settlement outcomes.

### Oil tank spread in the Mac compute replay

The extracted player build ran 96 paired site and seed combinations for 48
steps each. Each entry counts trials with fire outside the tank footprint.
The control debited the same kind of oil with the additional heat disabled.
The two water trials kept flare heat enabled and added three water units once,
either at the first paid cell alongside the pulse or at the ignition site five
steps after the debit.

| Site and test stock | Control | Flare | Immediate water | Delayed water |
| --- | ---: | ---: | ---: | ---: |
| Small Folktails sunflower oil | 0/32 | 4/32 | 0/32 | 0/32 |
| Small Folktails biofuel | 0/32 | 4/32 | 0/32 | 0/32 |
| Small Iron Teeth canola oil | 0/16 | 0/16 | 0/16 | 0/16 |
| Large Folktails sunflower oil | 9/16 | 16/16 | 3/16 | 4/16 |

These are four individual sites from three archived colonies. Starting stock
and a dry ignition were staged, wind held constant and settlement feedback
frozen. Site geometry and fuel differ, so these counts cannot rank factions
or predict live incident rates. Four simulator reloads at the pending pulse
matched uninterrupted runs. The separate season observer checks the live
inventory, warning and settlement save boundary. That check remains pending.

### Firing from a narrow path

The first Fire Bell offer could pick a stop that the volunteer would reject
on acceptance. Searching within the departure radius eliminated seven such
choices in a straight-path replay of 1,003 adult positions. Rejection at the
offer stage lets the bell continue looking for another worker.

We then tested more approach tiles using Timberborn's pathfinder. Starting with
the same 92 Folktails checkpoints, we linked cardinal neighbours at equal
height. Each graph used either the saved Path tiles alone or exposed terrain
alone. We kept adults whose positions were on the graph and tested a first
offer and a redirect separately. Counts below are for the first offer.

| Possible floors | Starts | Reachable before | Reachable after | Path queries before | Path queries after |
| --- | ---: | ---: | ---: | ---: | ---: |
| Paths | 305 | 49 | 65 | 7,606 | 378 |
| Terrain | 998 | 309 | 309 | 17,915 | 6,772 |

Checking for a floor before finding a path removed most wasted searches.
Where every candidate is on the mesh but disconnected, extra stops can
increase attempts. The simplified graphs omit stairs, occupancy, district
traffic and route smoothing. Repeated samples are correlated. Neither a
route nor a time saving in the running settlement follows from these counts.

In a separate [native corner test](../../scripts/qa/native/TerrainRoutes.cs)
a Warden and volunteer chose the same diagonal stop two levels below the
fire. The volunteer reached it at 0.28 hours of duty and spent one water,
both continuously and after a mid-walk reload. Duty started at 0.25 hours.

### Comparing Warden routes from the refill point

On the [two-ledge fixture](../../scripts/qa/native/WardenWalkBench.cs), the
worker started east of a burning crown with the station to the west. At
`ebe84bac` an empty Warden walked west to fill the tank, then all the way
back east. Planning the spray leg from the station and comparing safe routes
to the same fire cut the time to a prepared shot from 26 to 17 executor ticks
of 0.01 hours. An already loaded Warden took eight ticks on both builds.
These timings exclude firefighting dispatch and the return journey.

We also reused 143 archived checkpoints from repeated Iron Teeth trials in
one district. Each search began at the same observed station access. On a
level graph of exposed terrain, 142 searches found a target on both builds.
In 21 cases the new walk was four tiles shorter. The other distances were
unchanged. Total path requests dropped from 239 to 143. On a graph limited
to Path tiles, the same 86 searches found a route with no change in length
or number of requests. The graphs used Timberborn pathfinding with supplied
adjacency. These are repeated route comparisons, not live response times.

The same Mac kit passed four component restarts in separate editor processes.
The station reservation, filled pack and pending shot each led to one spray.
Disabling the station at each of those checkpoints sent the worker back
with the full water balance intact. Loading after discharge produced no
second shot. The independent audit found the same worker, station, target
and west stop throughout.

There was a timing difference. Reloading one tick into the refill journey
led to a prepared shot after 16 total executor ticks instead of 17. The
fixture restores the worker position and replans the walk. On the first
resumed tick the worker was 0.38 tiles farther along the bend than in the
continuous run. Recheck in a full settlement before assuming travel timing
is identical across saves.

### December 15 · Which trees complete the break?

The Mac tester kit at `4af2c351` adds a preview to **Plan a burn**. At the [Lakes pine](#december-15--planning-a-firebreak-on-lakes), the settled field from steps 11 and 123 showed one spark, two adjacent tiles and at least 100 other linked tiles. The preview reached 274 cells with 100 owners before the cutoff. At step 117 after both removals, only the spark remained. At step 210 the spent pine offered no spark.

The [Unity check](../../scripts/qa/native/BurnMapBench.cs) used native highlight channels and a tool description with supplied picker results. A wet tree carried a link through the crown. Removing the crown dropped the distant highlight. Turning the camera reversed the displayed wind without another field search. The tool reused one search through 120 stationary frames and cleared its own highlights on exit. On the intact Lakes field, reusing the search buffers reduced allocations in the Core trace from about 25 KB to 2 KB per call over 1,000 repetitions in .NET. This excludes native picking and drawing. Check visibility on actual tree and building materials, text fit and drag performance in the game.

The [Metal comparison](../../scripts/qa/season/README.md#compare-a-break-in-the-lakes-grove) started each fire at (98, 138, 3). The intact save supplied the main field. We copied three vacant cells per sapling from the builders’ save into separate branches and retired their occupied slots. Each column below gives the **median number of map tiles reached by flames through step 60** across the same 32 additional seeds. Each opening holds its own wind and starts its own clock. The columns cannot isolate the effect of wind alone.

| Preparation | Step 123 opening, 17% wind | Step 117 opening, 28% wind |
| --- | ---: | ---: |
| Leave both saplings | 103 | 119.5 |
| Remove only (99, 138) | 90 | 111.5 |
| Remove only (98, 139) | 67.5 | 105.5 |
| Remove both | 1 | 1 |
| Actual field after both removals | 1 | 1 |

With either neighbor still present, every sampled fire spread. With both gone, none spread. The pine itself still burned at step 60 for 16 of 32 seeds in each opening. Both ways of clearing the gap gave identical measured fire outcomes for each seed, including the separately checked settlement seed. This is one grove under two held winds, with no workers or regrowth in the replay. A gap elsewhere can still let heat through.

A separate check continued the original seed to the two archived endpoints. At step 267 the intact field had lost fuel on exactly the same 131 map tiles as the live settlement. At step 313 the builders’ field had lost fuel on the same single tile. Both replays ended without flame. This comparison covers tile membership at the end, not every intermediate step or native consequence.

### December 15 · Seeing the air above a path

The [native bench](../../scripts/qa/native/FieldViewBench.cs) submits the three map buttons and locator through a mounted Unity panel. A hillside with a buried source, a dense clean cloud and a thin contaminated cloud gave different hover pairs in Smoke and Contamination. Lowering the cutaway exposed a third pair. Turning the camera invalidated the previous hit targets. Clearing the air removed the locator.

In a separate Unity batch replay using the extracted Mac kit from `f7e9b8b0`, five private fields × four cutaways × three maps matched an independent packed-word scan for every column, height, air pair and peak. The terrain service was populated from each save's voxels. Counts below use the entire column.

| Field and step | Warm columns | Smoky columns | Contaminated columns |
| --- | ---: | ---: | ---: |
| Drought 16420 | 419 | 293 | 0 |
| Iron Teeth 597 | 5 | 5 | 5 |
| Iron Teeth 607 | 32 | 20 | 9 |
| Iron Teeth 697 | 0 | 0 | 0 |
| Lakes 296 | 260 | 47 | 0 |

At level 5 the drought had 102 warm columns and 42 smoky ones. At level 3 both maps cleared. At full height in Lakes (256 × 256 × 33), median heat scanning time fell from 8.01 ms with the previous loop to 0.48 ms when skipping cold words in groups. Including terrain lookup and tile creation, heat took 0.75 ms, smoke 0.79 ms and contamination 0.71 ms. Each measurement used eight warm-ups and 41 timed calls against published planes. Unity Mono’s per-thread allocation counter returned zero even for a 123,456-byte control, so it cannot establish allocation cost. In a separate .NET 10 test against the extracted kit the control registered 123,480 bytes. After warm-up, 128 scans per layer on each of five fields measured zero bytes allocated in `FieldColumns`. That check excludes Unity and the tile list. Only the selected layer samples. These timings exclude camera projection, mesh drawing and the running game. The [player check](../TEST_PLAN.md#heat-view) still needs a live pass for pointer input, legibility and rotation.

### December 15 · Where the smoke goes

**Check the outlet.** In a Metal replay on a cold street, a strong fan cleared six tiles of clean smoke sooner but moved the danger to the next junction. When we reversed the location of the source and the direction of the fan, the entire road was clear *less* often than with the fan off. The nearest outlet gained 68 hazardous observations while the middle lost 61. Turning the fan down helped in both directions.

We used the Mac kit from `f7e9b8b0`, the wind and terrain at drought step 16420, two actual streets and all 188 path positions. The first street retained the original heat and smoke. On the second street the experiment put one maximum density puff at head height, two tiles from one end, with and without contamination. Two more branches moved that puff to the other end. No buildings, workers or purchases were simulated. The [replay](../../scripts/qa/season/airflow.py) holds the wind fixed. Every branch runs ten fire steps. The recorded seed stays separate from the 32 comparison seeds. Two fresh batch editor runs produced byte-identical results for all 1,155 branches.

The table uses the first placement on the cold street. A step counts as clear when **all eight tiles**, including both ends, pass the ordinary foot and head risk threshold. Each column has 320 opportunities. The last column sums contaminated ash remaining on those tiles after the toxic trials.

| Intervention | Clear steps with clean smoke | Clear steps with toxic smoke | Contaminated ash units |
| --- | ---: | ---: | ---: |
| Off | 230 | 200 | 32 |
| Fan toward closer end, low | 291 | 264 | 32 |
| Fan toward closer end, high | 230 | 200 | 61 |
| Fan toward farther end, low | 291 | 267 | 32 |
| Fan toward farther end, high | 230 | 204 | 104 |
| Wetting alone | 230 | 200 | 32 |
| Mist with fallout | 267 | 248 | 51 |

The [experimental fan](../../scripts/qa/containment/Airflow.cs) moves up to two or seven density bands one tile before each normal step. Each push conserves density and density-weighted contamination. It stops at an obstruction, respects spare capacity and avoids mixing unlike grades. The normal shader then decays smoke by cell. Splitting one cloud can accelerate decay. The low setting's advantage needs testing against sustained smoke. On the recorded seed with toxic smoke, the lower settings actually increased unsafe observations in the middle from two to three or four. A street-wide average can hide a worse outcome for the beaver standing there.

The wetting control adds one wetness band at foot and head height on steps 1, 4, 7 and 10 across the middle six tiles. Mist also brings two smoke bands down as one ash unit where capacity and grade permit. On the hot street both wet treatments lowered cumulative peak body-height heat from 7,159 to 5,426. Neither cleared the street during the observation window. Mist left 96 additional ash units. Three seeds had one to four extra burning cell-steps with either wet treatment. A cooler road alone cannot establish that a fire will die out sooner.

This is a field experiment for [smoke management](https://github.com/Ustice/Timberborn-Wildfire/issues/57). The player kit has neither building. It leaves open power, payments, labor, safe handling of simultaneous field edits and travel by an actual crew.

### Scorch on damaged buildings

A local survey of 1.1.2.9 blueprints and material metadata found at least one matching timber, thatch or plank name in 257 of 304 building specs with a named finished model. Sixteen were unresolved. Both factions’ platform models have eligible wood in their full and cutaway versions. This checks names alone. The 15 matching materials reference 11 distinct 1024 × 1024 main textures. If all 11 are used, the 512 × 512 RGBA32 copies with mipmaps would take about 14.7 MiB, compared with 58.7 MiB at source resolution.

The [Metal render check](../../scripts/qa/native/ScorchBench.cs) used the game importer and native status and closure code on Wildfire’s Fire Bell and Warden Station with substitute wood and lighting. On the 448 × 448 plates, 40,155 bell pixels and 46,484 station pixels darkened by more than 16 red levels. Both restored PNGs matched their originals byte for byte. The inactive cutaway was checked separately. The copied settlement still needs the platform trial for actual game materials, camera cuts and reconstruction.

A separate Unity stress run queued 512 owners with 3,072 material slots sharing five baked textures. Processing one owner at a time took 0.015 ms median and 0.018 ms at the 95th percentile on the calling thread. The first cold step took 7.8 ms. These timings exclude GPU completion and live game frame pacing. Release, removal and cancellation followed by requeue left no stale overrides. Unity's thread-local `GC.Alloc` recorder counted 60 events across 20 unchanged closure synchronizations before reusing the deletion list and zero afterward. It recorded zero events for 10,000 empty queue advances and one for the allocation control.

### Smoke before Warden dispatch

At `a0e78c99`, a loaded Warden could detour if smoke arrived after launch but refused the same job if the crossing was already smoky. On the [two-lane crossing](../../scripts/qa/native/WardenWalkBench.cs) the new dispatch used the side lane for one band of contaminated smoke at head height. With three bands of clean smoke it fetched a refill and used the same bends. Both reached the sole spray position and spent one water. Blocking both lanes prevented reservation. On reload partway across, the worker either finished or returned the full tank when the side lane filled with smoke. This uses native pathfinding, movement and stock with supplied terrain, smoke and spray receipts.

For a paired route comparison at `ed41ed3f` we reused the 143 Iron Teeth checkpoints above. The original fields preserved all 142 successful approaches across level exposed terrain and all 86 on the Path-only graph. We then raised smoke density to at least three at head height one, two, three, four or five tiles toward the grove from the station access, with widths of one, three and nine tiles. All other field values stayed as recorded.

| Width in tiles | Direct approaches on terrain | Additional approaches via side lanes | Additional approaches on Paths alone |
| --- | ---: | ---: | ---: |
| 1 | 700 / 715 | 9 | 0 |
| 3 | 689 / 715 | 20 | 0 |
| 9 | 0 / 715 | 0 | 0 |

The simulation checkpoints come from repeated trials in one district. Timberborn can pick different equal-length paths after earlier queries. The comparison reused the first native answer per graph and directed pair, starting with fresh pathfinding state for each pair. We checked every leg, coverage of the chosen flame and the final stop. Checking the crossing before both approaches cut extra terrain queries from 5,790 to 3,048 across the modified fields. The wide strip accounted for 2,937 of those. This measures route availability and path requests, not live frame time or structures saved.

### Showing an obstruction

On the same 143 checkpoints, the route button’s input matched a smoke cell at head height in all 712 reported terrain obstructions and 430 reported Path obstructions. Every reported location fell within the added smoke. Other refusals had no verified location. No original field produced a spurious marker. The complete search results matched the run without the locator, including requests, spray stops and distances. The [editor check](../../scripts/qa/native/ApproachLocatorBench.cs) exercised both selectors and UI Toolkit input. With the Fire Bell report supplied, submitting the button moved the native camera target to (3.5, 2, 4.5), one level above the path. We still need to check camera framing and both building panels in a settlement.

The risk check now reads just smoke density and contamination from the packed transport word. On the archived drought field, six passes over 17,639 nonempty or smoky cells gave an identical total risk of 157,950. Three runs of the previous kit took 6.52–6.55 ms per batch and two runs with the reduced read took 3.71 ms each. A separate run against the extracted Mac ZIP took 4.06 ms with the same total risk. Each run used a separate Unity process, eight warm-ups and 33 timed batches on published planes. These medians cover only the 105,834 standing checks per batch. They exclude native pathfinding and drawing.

### Short parallel paths

On the Path graph from the same 143 checkpoints we added five connections beside a straight road, at (63, 59–63, 16). This represents replacing five ruin columns with Paths. We changed only the graph. For each trial we placed head-height smoke on the original road at one of those five positions. Of 86 originally reachable fires, a single smoky tile cut off all 86 at each position without a second lane. With the new lane, fixed bends restored all 86 only at the middle position. Moving each missing bend one tile inward restored all 86 at each of the three interior positions. The two ends and every three- or nine-tile strip stayed blocked.

On exposed terrain the shorter bends added two safe approaches across the 2,145 modified fields above, one each for widths one and three. Extra requests over direct routing rose from 3,048 to 3,060. Original fields and the nine-tile tally were unchanged. In the Unity crossing fixture, a three-tile lane and both four-tile variants allowed a loaded spray and a return with a full refill. A gap in the middle prevented launch and left the water unreserved.

### Two walks for a Fire Bell bucket

In the archived wet crossing at step 10, the pine was at (34, 23, 4) and the intake at (35, 26, 3). We tested 32 possible starts on level Paths near the pond against the original field and 63 variants. Each variant raised smoke density to at least three at head height on one exposed tile near the pond. The comparison used one bank at (36, 26, 4) or all four banks around the intake. We supplied cardinal connections at level four to Timberborn's terrain pathfinder and held the first result per directed pair fixed. The terrain graph includes exposed ground regardless of buildings. Each start was tested separately.

| Walkable graph and water access | Complete trips before | Complete trips after | Added path requests |
| --- | ---: | ---: | ---: |
| Paths, east bank | 1,805 / 2,048 | 1,805 / 2,048 | 137 |
| Terrain, east bank | 1,676 / 2,048 | 1,704 / 2,048 | 174 |
| Terrain, four banks | 1,808 / 2,048 | 1,873 / 2,048 | 278 |

With four banks, 55 more trips used another throwing position after smoke blocked the walk from the water. Ten more reached the original position via water even though the direct walk from the workplace was unsafe. All previously successful trips kept their throwing position and path request count. The original fields gained no trips. These are possible routes, with no check of staffing, stock, actual water receipts or arrival time.

The bell tries ordinary offers first. Per refresh it can recheck one volunteer whose direct preview crossed a hazard, rotating between candidates. That extra survey tests paths to at most four distinct banks. Each volunteer can search for another throwing position from one reachable bank if needed. The [editor checks](../../scripts/qa/native/VolunteerRouteBench.cs) isolate both cases. Check the change in a settlement, including survey time on a long shoreline.

### Surveying water for one volunteer

The [shoreline check](../../scripts/qa/native/ShoreInputBench.cs) compared the old terrain walk with the published water columns over 33 by 33 cells and 32 terrain levels. It used Timberborn’s terrain and thread-safe water services with supplied arrays, including stacked reservoirs, a removed ledge, a cleared slot, a dry intake with clean credit and a competing bucket. The ordered inputs matched before and after the changes to credit and terrain. With 101 eligible inputs the median over 31 scans in the Mac editor was 1,355 µs from terrain surfaces and 42 µs from water columns. This times finding possible inputs only. The volunteer still needs a clean column, an open bank and safe paths. The test excludes these later checks, inventory operations and settlement frame times.

### December 16 · Owner history on the dense farm

The native reader now uses the existing sorted history for intake and tree remnant lookups. With 12,497 synthetic owners, a separate local Mono test found the prior set retained about 490 KB after clearing. In 33 repetitions, median time to refill the set and query 128 keys was 0.52 ms. Looking up those keys directly took 0.03 ms. At 4,096 queries the set was faster, 0.66 versus 1.02 ms. Recheck this tradeoff on a settlement with thousands of stumps.

On Mac Experimental build 26732583, the [dense colony replay](../../scripts/qa/baseline/README.md#normal-speed-on-a-private-settlement) still hit 100 ms on all 144 scheduled intervals. Median time was 151.29 ms, compared with 151.68 ms on the earlier build and 33.39 ms with the recorder alone. The builds also used different visual effects bundles. There is no clear improvement in frame pacing. The 134 rebuilds and 104,954 resident samples included no exposure or sample skips. Median body capture took 42.99 ms on the 131 rebuilds without a collection.

On the held-wind Folktails save, all 48 dispatches passed independent verification with 34 matched layouts, 12 local patches and ten inventory effects.

### December 16 · Reusing owner order after harvests

On the same Mac Experimental build, `8e3ec839` reused the order of unchanged native positions, looked up unaligned inventory declarations in the sorted rows and kept footprints with their bodies. Both dense farm replays used the same bundles and 240 game ticks with tracing. Each had 104,954 resident samples without skips. Among rebuilds without a recorded collection, median body capture fell from 42.99 ms (131 samples) to 41.63 ms (125). Scheduled intervals barely changed, from 151.29 to 151.06 ms, and all 144 still exceeded 100 ms. Membership planning and staging still took about 13 and 29 ms respectively. Keep investigating the repeated full rebuilds.

A separate Mono comparison sorted 12,497 synthetic rows with 1,600 changed positions. The median of 33 runs was 1.06 ms using prior order versus 2.74 ms sorting every row. With all positions changed, reusing order cost 3.27 ms versus 2.71 ms. The independent Folktails factory audit passed 48 dispatches including 34 layout matches, 12 local patches and ten inventory effects.

### December 16 · Checking which buildings should close

In the same dense farm trace, `04433e4c` reused the native closure list and checked sorted IDs in one pass. Across the 143 steps after opening, median net managed heap growth during owner checks fell from 664 KiB to zero. This measures a heap difference, not total allocation. Median time for those checks plus native closures and pending blasts fell from 14.93 to 13.32 ms.

The scheduled intervals still took 151.99 ms at the median against 151.06 ms previously and 33.39 ms with the recorder alone. All 144 exceeded 100 ms in both Wildfire runs. Of 143 steps after opening, 133 rebuilt the layout versus 130 previously. The newer build also included staffing alerts. This comparison does not establish a frame pacing improvement. Both runs sampled residents 104,954 times without skips. The separate factory audit matched 48 dispatches, 34 reused layouts, 12 patches and ten inventory effects.

### December 16 · Matching saved definitions during membership changes

A local Mono comparison rebuilt the native definition set and consequence snapshot for 12,497 synthetic crops in ID order. Each of four passes included seven warmups and 33 measurements. In old, new, new, old order, median times were 2.08, 1.76, 1.93 and 2.07 ms. Median thread allocation went from 926,072 to 300,504 bytes. The newer code walks the ordered definitions with their owners and uses binary search for individual lookups. This isolates snapshot construction. It excludes native capture, damage registration, material updates and frame pacing.

In the dense farm comparison against `04433e4c`, both builds rebuilt 133 of the 143 layouts after opening. With ordered definitions, median net managed heap growth during membership checks across those 143 steps fell from 1,256 to 644 KiB. Membership time moved from 12.22 to 12.13 ms and native capture from 50.61 to 51.85 ms. Median scheduled intervals moved from 151.99 to 151.67 ms and p95 from 168.92 to 179.81 ms. Every scheduled interval still exceeded 100 ms. Intervening intervals took 33.37 ms at the median. Both runs sampled residents 104,954 times without skips. The new build also includes station panel changes. We measured a smaller heap difference and no clear frame pacing gain.

### December 16 · Can one Warden save the Waterfalls pines?

In [the station comparison](../../scripts/qa/season/README.md#how-much-forest-did-the-warden-save), both Iron Teeth colonies started from the same mid-fire save. Each received 13 path tiles and a finished station with 20 water. One station was paused. The other used ordinary job assignment. This isolates response after ignition, including travel to work. It gives the district no time to prepare before the first flame.

On Mac Experimental 26732583 with private package `86275b5f7571`, all active cells agreed until the first water at fire step 20, 17 game updates after opening. Five paid sprays put out their target cells. Two targets caught again and received a second spray each. The Warden eventually reported no safe fire with 15 water left. The fire reached ten simultaneous fueled cells after 25 game updates with the Warden and 23 without. Both reached 50 at update 72. At dawn the **same 134 original pines** showed a burned remnant during the trial and had no logs left in the save. Counting all dead trees would include drought deaths.

The bare map differed from the paused station as early as step 11, before any water was used. Comparisons of response therefore use the same added infrastructure on both sides. The controls cannot establish how the two factions compare or account for the cost of a station.

With two dead pines removed, the second matched pair used private Mac package `eb18c191701b`. The active fields first differed at the step 20 spray. The Warden made eight successful sprays and kept 12 water. Both runs lost the log yield of the same 133 pines. The station panel changed 92 times while paused and 94 times while staffed. All displayed counts matched an independent check of burning tiles inside the sphere. The largest displayed counts were 142 and 143. Earlier copies with extra directories were excluded. The two pairs used different builds, so compare staffing within each pair.

In the third pair on the same `eb18c191701b` package, the two extra clearances at (69,80) and (70,81) took out the last pines touching the burning pine at (70,80). **The fire stayed on its original tile in both copies.** Without a Warden, the base burned through step 46, ran out of fuel at 47 and smoke remained through 52. With a Warden, the fields first differed at step 20. One spray put the flame out for good, leaving 19 water in stock. Smoke remained through step 25. At dawn the trunk had five fuel left with the Warden and zero without. Both higher layers retained eight fuel each in both runs. Neither lost a pine's log yield to fire. This is evidence for thinning in this particular stand and wind. The four cleared trees cost space and work that this setup does not measure. One worker shortened the local incident but cannot claim credit for saving the forest.

### December 16 · Narrow gaps in a planned burn

In the [day and night reviews](../../scripts/qa/season/README.md#the-end-of-a-warden-shift) from the private Mac ZIP `d085d87f4e6f` on Experimental build 26732583, the same oak linked to 66 other tiles. A separate search in each paused save agreed with the warning about 13 additional tiles across a one-tile gap. Both warnings fit alongside the wind, contamination and crop counts. The night panel also warned that nobody was on watch.

The daytime trial matched the previous package’s active field records byte for byte over 60 steps. The Warden sprayed once, leaving 13 fuel at the base. After hours the worker stayed off duty and the base still burned at 60 with seven fuel left. Both station buttons focused the actual fire. The time of ignition differs between these trials. This is a check of the review, camera and working hours.

### December 16 · Keeping an idle Warden near the water

In the day 216 opening, an on-duty Warden with five water in the station was wandering more than 20 tiles from the building. After calls and supply work, the station now offers Timberborn's usual job of waiting inside. No water is reserved for an idle worker.

The [standby trials](../../scripts/qa/season/README.md#the-end-of-a-warden-shift) started twelve steps before the alarm. On Experimental 26732583 the previous package `d085d87f4e6f` still had the worker wandering when we lit the oak. With `72addc2b7e96` the same worker was waiting inside the station. The fire, air, time and seed agreed before ignition. Both workers accepted the call at age two.

| Where the Warden waited | Loaded water | Sprayed | Back to idle | Water in station at 60 |
| --- | ---: | ---: | ---: | ---: |
| Away from the station | 11 | 17 | 21 | 4 |
| Inside the station | 2 | 8 | 12 | 5 |

Times are fire steps after confirmation. Both workers delivered one water. The fields first differed at the earlier spray, step 817. In the second run the district replaced the spent water at age 19, just before the shift ended at 20. The first audit assumed no refill and rejected an earlier run. We repeated both trials recording the changes to station stock and the worker’s pack. Both ended with 14 fuel at the base and identical fire and air. The earlier response shortened the fire in this pair. Travel and job timing vary, and we saw no extra wood saved.

Reloading a copy saved while the Warden was waiting inside restored the same worker, job, station and five water. The load, spray and refill again occurred at ages 2, 8 and 19. All 60 active field records, both final planes and the clock matched uninterrupted play. This restart used the same private package.

### December 16 · Building the owner index during handoff planning

On Experimental 26732583 the dense farm prototype built the index from immutable owner rows and bindings while the game thread prepared a handoff. Compared with the previous ordered definition run, median combined time for these two stages fell from 14.66 to 9.23 ms. Across the six stages from projection through consumer preparation the median fell from 23.79 to 18.34 ms. This comparison excludes dispatches with a recorded collection, leaving 129 and 126 rebuilds. Median native capture still cost about 52 ms.

All 144 scheduled intervals in each run exceeded 100 ms. The median moved from 151.67 to 152.01 ms and p95 from 179.81 to 168.44 ms. Each sampled residents 104,954 times without skips. This is a local saving during rebuilds. It did not resolve the pause.

With the final code and workers forced on the smaller Folktails factory, all 48 dispatches passed independent checks. There were 14 rebuilds, 34 reused layouts, 12 patches and ten inventory effects. Fire, atmosphere and damage matched the earlier held-wind trial at all seven checkpoints through step 48.

### December 16 · A staffed station with no water

Two [daytime trials](../../scripts/qa/season/README.md#the-end-of-a-warden-shift) used Experimental 26732583 and private Mac package `f613d35dd5d8`. We lit the same day 216 oak with the same Warden at the same time. In one paused copy the observer removed the five water from the station. The pack was empty. Both reviews counted 66 other linked tiles and 13 across a one-tile gap.

| Starting stock | Station panel | First supply | Pack loaded | Oak out | Refilled to five |
| --- | --- | ---: | ---: | ---: | ---: |
| 5 | Ready to respond | 0 | 11 | 17 | 28 |
| 0 | Waiting for water | 14 | 14 | 20 | 31 |

Times are fire steps after confirmation. Only the empty case warned about water in the review and the initial fire alert. Both camera buttons found the burning oak. The district delivered water unaided and the worker spent one unit in each run. Both ended with 13 base fuel and no flames after 60 steps. The supply delay cost only three steps here because the stocked worker also needed time to reach the station.

The first audit expected a stored inventory record even when empty. Timberborn omitted it. The revised check verifies the station, assignment, stock and packs in the saves and checks live stock and pack transfers through discharge.

### December 16 · Withdrawing the last volunteer workplace

The [Fire Bell review](../../scripts/qa/season/README.md#a-keeper-with-no-brigade) used the day 80 Folktails standby save on Experimental 26732583 with private Mac package `9bc7283faf47`. The original pine was burning. With a keeper inside and all 13 workplaces protected, the review warned that the birch had no brigade. Allowing duty at the forester cleared the warning. No worker had to accept a job for this check.

The observer withdrew permission while the second review was still open. Confirming it left no pending ignition. A fresh review showed the warning again. Accepting it queued only that birch. The keeper, clock, fire and air stayed unchanged through all four paused checkpoints. At step 16,321 the birch caught and its alert pointed to the birch and advised enabling brigade duty. The first run stopped before the review because the observer confused the process revision with the saved fire step. The observer now checks them separately.

We also ran the Iron Teeth shortage on the same package as the Fire Bell review. Compared with `f613d35dd5d8`, all 60 active records, dispatch times, initial and final fire and air fields matched. Water again arrived at age 14, the Warden sprayed at 20 and the station refilled at 31.

### December 16 · Burned pine materials at dawn

On Experimental 26732583 two paused reloads used the same [Waterfalls dawn](../../scripts/qa/season/README.md#burned-plant-materials). Of 924 pines, 283 had fire damage and 134 had no logs left. The first audit incorrectly equated exhausted timber with all damaged trees. The corrected check follows the saved damage by owner. Both builds marked exactly those 283 pines. Each had one active and ten hidden material slots including other growth stages. All textures came from two charred atlases.

| Private Mac build | Extra charred material copies | All loaded materials |
| --- | ---: | ---: |
| `9bc7283faf47` | 3,113 | 23,803 |
| `e4e66826ae33` | 0 | 20,690 |

Caching by source material worked on a synthetic mesh but saved nothing in the colony. Timberborn had already given each slot its own material. The new build overrides the texture at the slot and preserves the material. The separate Unity check also covered a crop with an existing renderer override, a tint-only fallback, another plant sharing the atlas and cleanup. The material count measures Unity objects, not bytes or frame time.

With the new package we also followed the original Iron Teeth fire from step 10 to dawn at 384. Fueled flames peaked at 271 cells. All 374 active field records and dispatch times matched the earlier replay. Air and nonzero damage matched at dawn. Five cold cells differed where three new birches and two new pines occupied different sites. The whole saves differ. The same 3,113 slots were charred with zero extra copies after live play.

### What happens when several trees catch at once?

In the unstaffed Iron Teeth Waterfalls replay, build `e4e66826ae33` sent six warnings. The last four dropped the coverage information as soon as a tree burned. Build `bd9b84936522` kept the same six warning times. Steps 15 and 45 said “Fire beyond response range.” Steps 68, 78, 98 and 101 added “Trees burned.”

Across these two runs the clock, flame levels and fuel on burning cells agreed for all 374 steps. The full fields differed on 60 steps. At step 100 the first difference was the water band at (60, 71, 5), followed by local differences in heat and air. The active fields matched again from 162 through dawn. Six cold cells had different plant occupancy at dawn. Damage to burned plants matched. This comparison does not establish why the water band differed.

Even before that divergence, the camera selected different flames at steps 45 and 68. For example, step 45 had three new flames in both runs. Two equally eligible cells were 92107 and 92747. Taking the first delta made their order matter. The alert now prefers the least recently reported area, then a confirmed ignition source, then the lowest cell index. The regression presents those two cells in both orders and checks that a separate unreported fire still takes precedence.

### Scorch on the shared building atlas

The earlier editor check missed a difference in the game. On Experimental 26732583 the finished platform and its cutaway each used one combined Iron Teeth material. Neither had a separate wood slot. The first private package (`1822a04d6f0f`) showed the damage icons but left the wood untouched.

The new build (`7ed470a9f49d`) used Timberborn’s actual UV regions for the two wood materials and roof planks. The GPU prepares one 2048² texture per loaded faction atlas on demand, about 21⅓ MiB with mipmaps. Other buildings keep their original atlas. The private observer compared 784 interior samples per tile at reduced scale. All three wood tiles changed at least 775 samples. No sample on the other ten tiles changed by more than four levels per RGB channel.

In the damaged save all three platforms had overrides on the finished and uncovered models. After ordering a replacement, the new construction site was clean. In a separate save after the builders spent six planks, the new deck was clean and the adjacent two remained dark. The observer independently checked the saved identities, damage, renderer slots and paused inspection. The pictures have different season lighting. They cannot establish an exact color difference.

### Which building caught fire?

In an unstaffed 100-beaver Folktails district, we introduced one spark at a factory and left the settlement running until dawn. The player build (`1822a04d6f0f`) reported coverage and missed the fact that a building caught fire. Its building reports still expected the legacy damage path. The new package (`856155b9c376`) followed the live owner of each ignition and warned “Building on fire. Beyond response range.” The camera targeted the factory on step 1 in both trials.

Both trials lost two factories and made all 250 dispatches. The last fueled flame appeared at 14 and 35 respectively. The last heat appeared at 38 and 44. Both had at least 60 clear steps before dawn. The openings had the same seed, wind, clock and material cells, but the active fields first differed on step 3. The forecast was due to change later. These results show eventual cooling, not identical spread or a change to the tuning. Keep the two archives for investigation of native destruction and recovered stock.

### December 17 · Can a nearby pond save the paper district?

We ran the [warehouse water supply comparison](../../scripts/qa/season/README.md#warehouse-water-supply) with the extracted 0.1.0.31 Mac package on Experimental 1.1.2.9. Both copies of the working Folktails district started with 100 residents, the same Fire Bell and workplace permissions, tank backup enabled and 1,159 water in the large tank. The prepared basin cost four units before equalizing tank stock. At step 3 it held 0.799 m of water. Both runs had two safe banks, identical opening fire and air, and matching wind for all 250 steps.

| Supply | Water applied on steps | Peak burning cells | Burning cells at dawn | Damage records at dawn |
| --- | --- | ---: | ---: | ---: |
| Empty basin, tank backup | 20, 39, 56, 88 | 166 | 6 | 104 |
| Filled basin, tank backup | 15, 18 | 2 | 0 | 1 |

The first difference in active cells came on step 15 with the first shore throw. The second throw ended the fire inside the warehouse footprint. The tank runner put out the original cell on step 20, but the fire spread beyond the warehouse footprint on step 27 and the origin caught again on step 33. The fifth tank bucket went back unused. The warehouse itself survived both times.

These two runs show why the first few steps matter. The bell allows one backup runner at a time and multiple shore volunteers. The comparison includes both travel time and crew size. This pair cannot isolate the benefit of an earlier arrival. Count physical fills, throws and returns to measure water use while other workers move tank stock.

**December 18 follow-up with the 0.1.0.51 Mac candidate.** In the same
[paired runs](../../scripts/qa/season/README.md#warehouse-water-supply)
we submitted **Find a nearby bank** at step 3. The dry basin had two dry
standing places but no water. The camera stayed put and the panel explained
the depth needed. The prepared pond had 0.799 m of water. The camera
marked its east bank, while the first volunteer fetched water on the west
bank. The marker cleared during play. Both choices made sense given the
different starting points.

The first difference in fire, heat and smoke appeared at the first pond
throw on step 15. The second pond throw ended the fire at step 18. The
dry district used five tank buckets starting at step 20. Heat closed its
bell at step 96. At dawn we counted one damaged building or stockpile with
the pond and 104 without it. These runs measure the entire response to this
one fire, including the single-runner limit on backup water.

**December 18 replay with the 0.1.0.83 download.** Both copies used the
same 82 player files as the public Mac ZIP. The pond crew filled three
buckets, threw two on steps 17 and 18 and returned one on step 21.
The selected bell and dawn save both showed one water in reserve.
Fire peaked at two cells, stayed inside the warehouse and left one
damage record.

With the basin dry, the fire crossed the warehouse footprint on step 21,
before the first tank throw at 28. It peaked at 169 burning cells and
left 104 damage records. Three throws and one return accounted for all
four tank fills. The bell closed for heat on step 84 and reopened at
211. Both panel updates during step 84 explained the closure, including
the one showing a volunteer still carrying water. On reopening, the panel
showed the vacancy and then the off-duty keeper. The warehouse survived
in both copies. These results include the different crew sizes and routes.

### December 17 · Can one foam cartridge prevent a mid-fire refill?

We used two copies of a day 216 Iron Teeth settlement on macOS Experimental 1.1.2.9 with the extracted 0.1.0.41 player package. The [paired Warden trial](../../scripts/qa/season/README.md#compare-water-timing-across-random-seeds) lit the same five dry oaks at step 597. The station had five water in each copy. We supplied one finished foam cartridge to one station. Both Wardens had the same identity, loaded approach at step 600, opening target and first hit. The fire and air fields matched at ignition and on approach. Neither route had an artificial smoke hazard.

| Station supply | Spray ages after ignition | Water used for sprays | First clear step with no later flame | Burning cell-steps during ages 1–100 |
| --- | --- | ---: | ---: | ---: |
| One cartridge | 8, 10, 20, 31, 41 | 4 | 41 | 120 |
| Plain water | 8, 18, 28, 38, 49, 66 | 6 | 66 | 201 |

With foam the Warden hit two different oaks from the same spot. With plain water the first oak caught again at age 18 and needed another hit at 28. After five trips the station was empty with an oak still burning. The Warden fetched five water, took one out and extinguished that oak at 66. Both stations had five water again at dawn and all five original oaks survived in both copies. The spray totals exclude manufacturing. A batch of four cartridges costs ten contaminated ash and one water.

The Unity replay matched every recorded hot cell for all 100 steps in each run. On that same seed, limiting plain water to its first four hits left two cells burning at 100. Omitting only the second hit from the foam schedule left three burning. These controls kept the other targets and times fixed.

We repeated all four schedules on 128 additional fire seeds. Each shot required its recorded target to be burning and still have fuel. The foam schedule reduced burning cell-steps in all 128 pairs, with a median reduction of 69. It consumed less fuel in 127 pairs and the same amount in one. Yet plain water cleared all 128 fires by step 100 and the foam schedule cleared 127. On the exception, one cell still burned after the last scheduled foam trip. A live Warden could respond again.

All five primed shots landed on every seed. All six plain shots landed on only 56 seeds. Neither four-hit control cleared any fire by step 100. These replays test the timing of specific impacts. They cannot estimate how often a Warden will choose a new target, restock or miss a fire in another settlement.

### December 17 · Does the pulse reach the warehouse?

Two copies of the same 100-resident Folktails district used the [warehouse floodgate](../../scripts/qa/season/README.md#warehouse-floodgate) on the extracted 0.1.0.43 Mac playtest. Each had a one-tile reservoir, a Heat Sensor set to 6 and no Fire Bell. We varied the starting water depth and held the wind fixed. The sensor switched on at step 5 in both runs. Water reached the outlet at 6 and the road at 7.

| Initial depth | First water at warehouse | Last flame in 250 steps | Tiles burned | Damaged structures and stockpiles at dawn |
| --- | --- | --- | ---: | ---: |
| 0.2 m | None | Still burning at dawn | 274 | 106 |
| 0.4 m | Step 7 | Step 7 | 1 | 0 |

The active fields first differed on step 8. The deeper release peaked at just 0.050 m at the warehouse. With the smaller release the fire crossed the warehouse footprint at step 21. A wet road alone offered little protection in this layout. These fills were staged for the comparison and do not establish a general minimum depth.

Each run also matched its corresponding 0.1.0.34 archive on the opening clock, seed, packed fields, wind and all 250 subsequent active field observations. The comparison covers the observed cells. Native inventories and water depths can still differ.

We reloaded the smaller release at dawn. The paused save preserved the Wildfire state, component records and native goods. Over the following 461 fire steps the last flames appeared at 16, smoke at 20 and heat at 24. At the next dawn 818 cells still held ash. All 106 damage records persisted with 284 damage units, and the final marker check found no paths marked for repair.

### December 18 · Repeated smoke on a street

A fan that opens a road for two steps at a time may leave a bucket brigade
stranded. We measured the longest continuous opening alongside total clear
time. The test used the extracted 0.1.0.52 Mac package, Metal and the cold
street from [the first comparison](#december-15--where-the-smoke-goes).
These interventions exist only in the replay.

We injected four density bands at head height on steps 1, 4, 7 and 10.
A fan ran every step. Mist or water alone ran four times, either together
with the source or one step later. Each run covered 12 steps. The table
uses the first source position, 32 seeds and 384 post-step observations
per column. A clear step requires all eight path positions, including both
junctions, to pass the normal risk check. The last two columns give the
median of each run's longest uninterrupted clear stretch in steps.

| Intervention | Clean clear steps | Toxic clear steps | Clean longest | Toxic longest |
| --- | ---: | ---: | ---: | ---: |
| Off or water alone at either timing | 212 | 78 | 2 | 2 |
| Low fan toward the closer junction | 384 | 266 | 12 | 2 |
| High fan toward the closer junction | 266 | 78 | 2 | 2 |
| Mist with each emission | 355 | 218 | 9 | 2 |
| Mist one step later | 258 | 179 | 2 | 2 |

The high fan cleared the middle of the toxic street for 241 steps but
exposed the outlet for 163. With the source at the opposite end and the
fan also reversed, we counted 19 more blocked path observations across
the 188-tile network than with the fan off. A direction preview needs to
include the outlet.

With toxic smoke, both mist timings left 96 units of contaminated ash on
the street across 32 runs, compared with 32 without mist. Spraying early
helped clean smoke much more than spraying late. Early mist acts in the
same input batch as the source, so a sensor that reacts after smoke appears
cannot assume that result. Test a staffed tower that can start before the
plume arrives. This replay measures field conditions only. It does not
establish travel time, water consumption, power cost or labor.

Two independent Metal replays produced identical results across all
1,188 repeated-source cases. The original ten-step study reproduced
all previous measurements across its 1,155 cases on this same package.
See the [test plan](../TEST_PLAN.md) for the replay command.

### December 18 · Can a volunteer finish the crossing?

We took the foot and head layers of the same repeated plumes from Mac
Experimental 0.1.0.53 and gave them to the [volunteer executor](../../scripts/qa/native/BucketWalkBench.Street.cs)
in a second Unity session. The recorded street had no heat or flames.
Timberborn supplied a flat navigation graph and the walker. We supplied
a single lane with no detour, a full bucket at one end, a throwing stop
at the other and a fixed burning target just beyond the lane. Each throw
needed an application receipt and an empty bucket afterward.

The first departure sees the field just after the first emission. We
advanced the field three times per five native ticks. For each of the
32 sample seeds we tested 15 possible departure ticks from each end,
then reversed the source. Fan directions in the table are relative to
the source, so a push toward the closer junction pairs NearLow with
FarLow on the reversed street. Each row has 1,920 opportunities per
smoke type. These are paired scenarios on one street. They share the
same underlying plumes.

| Treatment | Clean throws | Toxic closed at start | Toxic interrupted | Toxic throws | Toxic smoke reached worker |
| --- | ---: | ---: | ---: | ---: | ---: |
| Off or water alone | 356 | 1,588 | 188 | 144 | 94 |
| Low fan toward closer junction | 1,920 | 764 | 689 | 467 | 333 |
| Low fan toward farther junction | 1,920 | 712 | 858 | 350 | 502 |
| High fan toward closer junction | 664 | 1,528 | 156 | 236 | 0 |
| High fan toward farther junction | 496 | 1,588 | 188 | 144 | 30 |
| Mist with emission | 1,688 | 712 | 702 | 506 | 326 |
| Mist one step later | 496 | 960 | 572 | 388 | 286 |

The final column overlaps interruptions. A new field made the worker's
current tile unsafe at least once. We checked the worker before and
after movement on each tick. No move from a safe tile ended on an unsafe
tile. Every interrupted worker retained the paid water. Neither injuries
nor the trip back to storage were simulated here.

The gentle fan always allowed a throw through clean smoke in this layout.
For toxic smoke, pushing toward the farther junction admitted 52 more
departures than pushing toward the closer one, yet delivered 117 fewer
buckets. The stronger push toward the closer junction limited exposure
by keeping most departures closed. Check both admissions and deliveries
before choosing fan strength.

Mist in the emission step produced 1,192 more clean throws than mist one
step later. The extra time mattered less for toxic smoke. Starting a
staffed tower before a burn is worth testing alongside sensor control.
These runs omit staffing, control latency, water payment and power. The
same Folktails worker tested both interventions to isolate smoke movement.
The results cannot compare faction strength.

Two runs reproduced the complete field scores, the two recorded transport
layers and all 35,640 departure outcomes byte for byte. This includes the
archive seed, which is held out of the table. The field scores also matched
the earlier 0.1.0.52 study. See the [replay instructions](../TEST_PLAN.md#smoke-control-experiment).

### December 18 · Mist between sprays

Can a sensor start a tower in time to protect a crossing? On the same
street, both designs used the peak smoke reading within two cells of
(20, 26, 3). The reading came from the last completed step. Any smoke
triggered a spray if at least three steps had passed since the last one.
The first emission therefore always reached the street before the spray.

One design catches smoke only at the instant of spraying. The other
leaves droplets for two more steps. A cloud can turn two units of smoke
into one unit of ash at most twice per tile over its lifetime. It wets
the tile only on the first step. Full ash piles and piles of a different
grade prevent capture. Both designs preserve the smoke's contamination.

| Treatment | Sprays per 64 fields | Clean throws | Clean exposures | Toxic throws | Toxic exposures | Toxic ash left |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Off | 0 | 356 | 292 | 144 | 94 | 64 |
| Sensor, instant | 254 | 496 | 356 | 388 | 286 | 192 |
| Sensor, lingering | 248 | 1,024 | 224 | 386 | 264 | 200 |

For each grade we tested 32 seeds in both directions, with 30 departures
per field. The exposure columns count workers caught in smoke. Spray
counts were the same for both grades. With clean smoke the cloud
added 528 successful crossings and lost none. With toxic smoke it
added 12 and lost 14.
The plume can still poison the route, and the extra fallout needs cleanup.

The [replay](../TEST_PLAN.md#smoke-control-experiment) uses the Mac
0.1.0.57 package and a hypothetical tower in the test harness. A spray
count measures demand. The replay has no actual operator, water debit or
automation delay. The cloud can catch a later scripted emission before
transport. Emissions and the spray cooldown both followed a three-step
rhythm here. Vary the wind and the interval between puffs in a staffed
settlement before choosing a water price or a tower range.

### December 18 · Does partial damage survive a reload?

For [issue #84](https://github.com/Ustice/Timberborn-Wildfire/issues/84) we checked three earlier Mac Experimental reloads. Each archive passed the staged file check and the package comparison with the season observer. We excluded a different oak run whose archived probe no longer matched its installation. The three accepted runs entered the saved world and took a new opening save before play resumed.

| Original reload | Damaged target | Damage / capacity | Last hit at fire tick | Other evidence at both ends |
| --- | --- | --- | --- | --- |
| [Warehouse recovery](../../scripts/qa/season/README.md#following-the-same-warehouse-district-through-recovery), 0.1.0.1 | Folktails Large Warehouse | 2 / 14 | 14 | 736 paper in the stockpile |
| [Bakery response](../../scripts/qa/season/README.md#bakery-accident-and-response), 0.1.0.5 | Folktails Bakery | 1 / 3 | 21,600 | 184 bread, 5 logs and 37 wheat flour in the production inventory |
| [Ash collection](../../scripts/qa/season/README.md#find-and-collect-ash-at-the-gatherer-flag), 0.1.0.76 | Five living Iron Teeth oaks | 3, 9, 7, 4 and 3 / 96 each | 640, 659, 630, 631 and 670 respectively | All five retained their cutting and life state |

Capacity here is the saved damage ledger capacity. Trees have a separate mortality threshold. For each pair the full Wildfire runtime matched. We looked up each damaged entity by its native ID in both saves and compared its template, placement, inventories, life and cutting state. Inventory comparisons kept construction materials separate from goods in storage.

We then used the downloaded 0.1.0.81 assemblies in the Unity batch editor to decode both snapshots of each pair. We validated the owner history against the material bindings, field and damage records. For each damaged owner we rebuilt the key from the native ID and target family and checked both amount and tick. Encoding and decoding again preserved all 4,148, 4,146 and 2,357 damage rows respectively. This checks compatibility with the archived saves. The in-game reloads used the builds listed above.

The [identity tests](../../tests/Wildfire.Timberborn.Tests/TimberbornBurnDamageIdentityTests.cs) also recreate native objects in a different order and check family separation. Legacy object hash keys cannot identify their original owners. The legacy loader counts unmatched damaged hash keys and leaves new entities alone.

### December 18 · Water three steps after closing

Two [late Warden trials](../../scripts/qa/season/README.md#the-end-of-a-warden-shift) on Mac Experimental 26732583 used the public 0.1.0.85 package. At fire step 823 the same Warden was waiting inside the station. The clock, worker position, seed, fire and air matched. The observer removed five water from one paused copy before the review. Both reviews found 66 other linked tiles and 13 across a narrow gap. Only the empty station warned about water.

| Steps after confirmation | Stocked | Empty |
| ---: | --- | --- |
| 1 | Oak burning | Oak burning |
| 3 | Loaded one water | Waiting for water |
| 6 | Shift ended on the way to the oak | Shift ended without a trip |
| 9 | Sprayed and extinguished the oak | Five water delivered |
| 60 | Four water left, 13 base fuel, no fire | Five water left, six base fuel, oak still burning |

The active fields first differed on the spray step. Neither fire reached another tile in this window. The [earlier daytime trial](#december-16--a-staffed-station-with-no-water) gave the same district time to supply the empty station. The difference here was whether the Warden could set out before closing. A review on the development build showed both the water shortage and the new last-hour warning. The warning leaves the decision to the player.

### December 19 · From a warehouse fire to a carrot field

The [Folktails district replay](../../scripts/qa/season/README.md#following-the-same-warehouse-district-through-recovery) used Mac Experimental 26732583 and the public 0.1.0.86 package. We followed the same settlement across four dawns. The fire came from a test ignition at the paper warehouse. Workers chose their own jobs.

- **Day 453.** Ten cells were still burning on reload. The last flame was at step 18, smoke at 22 and heat at 44. All 104 damaged structures and stockpiles retained their 280 points of damage. Two Gatherer Flags with no priority collected 12 and 14 fertile ash.
- **Day 454.** The game refused to remove a shaft supporting another structure. At a reachable span, builders spent one gear, two logs and two planks. The gear came from a damaged warehouse. The new shaft reconnected on both sides at step 45. Both flags filled to 20. Loose ash dropped by 15. Fourteen units went into storage. Removing the upper shaft also dropped its one unit onto a stronger deposit below, where the simulator keeps the higher strength.
- **Day 455.** After reloading, the rebuilt shaft still had both links. Its neighbors retained their damage. We used the fertilizer tool on one growing carrot. A farmer collected one unit at fire step 1178 and applied it at 1188. A gatherer replaced the unit before dawn. Counting only the flags at the start and end would miss the entire delivery.

We replayed day 455 without marking the carrot, then separately reloaded the farmer mid-trip. The same plant started at 47.82% growth in both day-long trials.

| Trial | Growth at dawn on day 456 | Gain during day 455 |
| --- | ---: | ---: |
| Untreated | 72.82% | 25.00 percentage points |
| Fertilized | 73.62% | 25.80 percentage points |
| Reload during delivery | 73.62% | 25.80 percentage points |

The farmer finished on the same step after reload. At each checkpoint across these three trials, the ground, flags, satchels and carried goods accounted for 1,413 units. The only field difference at application was a potato planted elsewhere in the uninterrupted run. Both fire and air fields matched by dawn.

We also loaded the mid-trip copy with only the public Wildfire download enabled. While paused, the Efficient Farmhouse showed one order and **On the way 0**. After unpausing it showed **On the way 1**, then cleared the order. Selecting the carrot showed **Fertile ash 1/3 · +3.3% for growing plants**. The new save confirmed one unit under the same carrot, an empty satchel, 39 units at the flags and all 103 remaining damage records unchanged.

### December 19 · How many runners can one bell use?

We replayed the [dry crossing](../../scripts/qa/season/README.md#drinking-water-during-a-fire) with tank backup off on Mac Experimental 26732583. All three copies began with the same save contents, one keeper, 16 adults and 13 participating workplaces, nine staffed. The nearby pond was dry. Volunteers fetched water from other banks. We held the wind and followed the fire for 431 steps to dawn.

The public 0.1.0.89 package allows three runners. Two private builds changed only `FireBellStation.BrigadeLimit` to six or nine. This also increases the space for returns at the bell. The panel and worker histories confirmed all three limits were reached. These were independent runners. No buckets changed hands.

| Limit | Distinct volunteers | First throw | Last flame by step 140 | Peak burning cells | Fills / throws / returns | Volunteer-steps to 140 |
| ---: | ---: | ---: | ---: | ---: | --- | ---: |
| 3 | 9 | 40 | 98 | 12 | 14 / 5 / 9 | 259 |
| 6 | 6 | 16 | 18 | 2 | 6 / 2 / 4 | 124 |
| 9 | 11 | 20 | 111 | 12 | 33 / 14 / 19 | 773 |

Timing starts at ignition. We checked every field observation through step 140, including a burning target before each throw and water on that cell afterward. The water columns in the table count all transactions through dawn. Every unused bucket reached storage. The three-runner crew made its last deposit at step 289, bringing its labor to 269 volunteer-steps. The other crews finished by steps 27 and 122 respectively.

All three initial runners in the public build turned back with water at step 20 when their target became unusable. With six slots, the fifth volunteer came from the water pump, set out on step 5, filled on 7 and threw on 16. A District Center worker landed the second bucket on 19. With nine slots the same pump worker left on 5, went to a different bank, filled on 14 and threw on 22. A District Center worker had already hit the pine on 20. The bell showed eight delivering and one fetching on step 17.

The three- and six-runner traces passed the full dawn audit. The nine-runner trace failed it. All 431 dispatches were present, but the observer missed step 152 when the game lost focus. That step is outside the comparison window. We did not interpolate it. On step 10 a carrot tile already differed between the public and private runs. Flame, heat, water and fuel first differed on the earlier throw in each pair.

One run per limit cannot separate staffing from worker selection, bank choice or return capacity. For the next trial, keep the first runners moving and test whether additional volunteers can share a route without delaying the first throw. Compare at equal staffing and include the cost of returning unused water.

### December 19 · Why a volunteer turns back with water

At step 10 all three runners in the public build had chosen the same throwing spot at (36, 23, 4). All turned back at step 20, while the pine still had fuel. The observer recorded the failed target check and each worker's position. It did not record any changes of throwing spot between those steps.

We replayed steps 11 through 40 twice on Metal with the 0.1.0.89 player, the saved wind and the recorded throw on step 40. Every hot cell and the smoke and ash totals matched on each step. All 82,500 transport words matched the step 40 save. Starting at ignition instead missed changes in the loaded settlement, including the removal of upper tree cells, and diverged by step 5.

In the matched replay, smoke at head height reached level 3 above the original spot on step 17 and cleared the blocking threshold on step 18. At (34, 25, 4), used by the pump worker in the six-runner trial, smoke reached level 5 on step 20. These are plausible obstructions. We cannot identify the final one for each returning worker from that recording.

The [native return check](../../scripts/qa/native/BucketWalkBench.Turnback.cs) now isolates the cause. After an actual shore pickup it supplies head-height smoke at every throwing spot. The selected volunteer keeps the explanation until the unused water reaches a second bell. The camera loses the obstruction as soon as it clears. The same setup with a spent target gives no smoke warning. Check the explanation's visibility and timing during ordinary play.

### December 19 · When would passing help the Folktails?

In a Mac Experimental 1.1.2.9 district running 0.1.0.90, eight volunteers had both an empty approach to the water and a loaded walk toward the fire. All eight reported the same base speed on both legs, 2.835. Their dedicated bucket inventory never triggered ordinary cargo slowdown. In a separate native Unity check with no speed bonus the same worker measured 2.7 empty, 2.7 with a full bucket and 1.35 with ordinary cargo.

A private prototype used five workers, a single intake and ten withdrawals. Each bucket moved through four adjacent inventory transfers or one worker carried it along a native path. Both groups started in position. Runners went straight back to the bank between deliveries. The relay could pass up one open ledge. The fixture supplied the floors, kept one flame burning to measure throughput, and ran the real water scheduler, inventory changes and volunteer throws. Each trial accounted for ten fills and ten applications with no remaining cargo.

| Route | First throw by runners | First throw by relay | Tenth by runners | Tenth by relay |
| --- | ---: | ---: | ---: | ---: |
| Four tiles, level | 4–5 | 6–7 | 19–20 | 24–25 |
| One level up, 16.4 tiles by stairs | 12–13 | 6–7 | 42–43 | 24–25 |

Times are native game ticks across five offsets of the fire clock. These are best cases for assembled crews. Neither recruitment nor a changing fire is included. Test the cost of forming a line on two levels and interrupting a handoff before changing how the bell recruits. The public build still sends up to three runners.

### December 19 · A volunteer still waiting at the bank

The [tank filter replay](../../scripts/qa/season/README.md#reload-while-all-four-tanks-refuse-water) on Mac 0.1.0.90 caught three different plans at step 10. One volunteer was already walking back empty. A second had reached the pond and was waiting for water. Their tanks refused returns. A third could still return water to the bell.

Without loading, the two empty volunteers reached their workplaces at steps 15 and 17. Reloading in 0.1.0.90 dropped the second volunteer’s duty at the pond on step 11. Restoring the pickup before checking storage let the ordinary collection check turn them back. Both walks then finished at the same steps as before, within 0.01 tiles of departure. In all three runs the third volunteer threw at step 16, before the filters reopened on step 18.

The fixed replay ran to dawn with only the Timberborn adapter assembly changed. Its 16 shore pickups paid for nine throws and seven deposits. Nobody kept a bucket or drew tank water. All eleven volunteers still had their original workplace. Replacement timing and later throws differed across runs.

### December 19 · Forming the line

A second private Unity trial against the downloaded 0.1.0.91 assemblies added the walk to each post. The same five workers began either together at the bank or with three already near the high throwing spot. The line could start before everyone arrived. A worker who had just reached a post, filled, passed, received or thrown a bucket had to wait until the next game tick to make another handoff. This more conservative rule also slows a fully formed line.

| Starting positions | First throw by runners | First throw by relay | Tenth by runners | Tenth by relay |
| --- | ---: | ---: | ---: | ---: |
| Level path, all at bank | 4–5 | 7–8 | 19–20 | 34–35 |
| Ledge, all at bank | 12–13 | 14–15 | 42–43 | 40–41 |
| Ledge, two below and three above | 12–13 | 7–8 | 49–51 | 34–35 |

The strongest case is a settlement with workers already on both levels and a long walk to the stairs. Keep the first runner moving when everyone starts below. These tests supplied the volunteers and the ledge geometry. They do not establish that a bell can recruit that formation or identify an unobstructed handoff in an ordinary settlement.

At each of the four exchanges we separately interrupted the next volunteer, put smoke at their post or extinguished the target. All 12 attempts stopped the transfer. When the worker withdrew, the holder walked and threw once. In the smoke and spent-target cases the holder retained exactly one Water for recovery. These checks end before any deposit.

### December 19 · When the Warden starts away from the station

We replayed the [daytime oak review](../../scripts/qa/season/README.md#the-end-of-a-warden-shift) in Mac Experimental 1.1.2.9 with public package 0.1.0.91. The observer withheld five water from one paused copy. The same Warden started away from the station in both copies. The worker's position and task, simulation clock, seed, fire and air matched. Only the empty station warned about water in the review, station panel and first alert.

| Fire steps from confirmation | Five water in stock | Empty at ignition |
| --- | ---: | ---: |
| Water available | 0 | 14 |
| Loaded one unit | 11 | 14 |
| Sprayed and put out the oak | 17 | 20 |
| Response complete | 21 | 24 |
| Restocked to five | 28 | 31 |
| Shift ended | 32 | 32 |

The district took 14 steps to deliver water. The Warden needed 11 steps to load even with water in stock, so the delay at the oak was only three steps. Both runs recorded the same 60 fire steps across 100 game ticks. The first difference in the active field came at step 17. Neither fire spread, and both oaks retained 13 units of base fuel.

The [late shift pair](#december-18--water-three-steps-after-closing) started with the Warden already inside and only six steps left on duty. In that case the empty station missed the response entirely. These timings apply to this oak and district. They cannot predict the delay at a different workplace or rank the two factions.

### December 19 · Could a line reach the fires we actually fought?

We matched successful shore pickups to the tile where the same volunteer spent that bucket. A stationary line starts at the observed bank. The last beaver can stand anywhere within throwing distance. The table gives the **minimum** crew for each observed throw, ignoring obstacles, height, smoke and assembly time.

| Trial | Paid throws | Minimum crew across those throws | Minimum for the first throw |
| --- | ---: | ---: | ---: |
| Dry crossing, three slots | 5 | 8–10 | 9 |
| Dry crossing, six slots | 2 | 9–11 | 9 |
| Dry crossing, nine slots | 14 | 8–12 | 12 |
| Pond beside the paper warehouse, three slots | 2 | 3–4 | 4 |

The dry rows use the [same three trials](#december-19--how-many-runners-can-one-bell-use), including the private staffing experiments. All throws preceded the missing field observation in the nine-slot run. At the warehouse the two runners hit their targets two fire steps after each fill. A fixed five-beaver line would have had little time to form. In the separate 0.1.0.90 [tank filter trial](#december-19--a-volunteer-still-waiting-at-the-bank), two of seven throws were already within horizontal range of the bank. The other five needed at least eight beavers for a complete line.

To reproduce the bound, match the volunteer's last `AwaitingCredit` position for that pickup to the `applied` cell in the paid return receipt. Check the same intake, the one-unit stock debit and the matching worker. Subtract 0.008 tile from the horizontal distance to the cell center for position rounding. Allow the full 2.25-tile throw including stopping tolerance. Divide any remaining distance by the prototype's maximum handoff of √2.5 tiles, round up and add one for the worker at the bank.

These numbers only describe successful trips to the recorded targets. A different bank, an earlier target or an abandoned trip could give a different result. The promising experiment is a short line across a ledge, with runners covering the remaining distance. Keep the normal route open while the receivers arrive.

### December 19 · Passing one bucket up a ledge

A private Unity prototype used the 0.1.0.91 player assemblies, two volunteers, one shore withdrawal and one fixed fire. The thrower started on the upper level at the throwing spot, two tiles from the edge. The other volunteer started at the bank below. The ordinary path to the fire went 16.4 tiles via stairs.

A moving carrier could pass the meeting point between ticks. We tried a stop at the foot of the ledge, one tile from the bank. The carrier took that route only if the receiver was already within one tile of the upper post at pickup. Both had to be in reach on the same tick to transfer the bucket. The handoff took a tick. When they missed, the carrier continued up the stairs.

At the walking speed measured in the district, 2.835, the first application took **5–6 game ticks with the pass and 11–12 via stairs**. The clock starts with the shore request pending. We varied walking speed from 2.43 to 3.24 and repeated each case at five offsets of the fire clock.

| Situation | Matched pairs | Change in time to first application |
| --- | ---: | --- |
| Both started together, one on each level | 25 | 5–9 ticks earlier |
| Level path or receiver started one or two ticks late | 125 | Same tick as ordinary delivery |
| Receiver withdrew just after the carrier chose the stop | 25 | Same tick to three ticks later |

In every case the one paid bucket reached the fire once. After a pass the first volunteer stopped walking toward the stairs and returned to the bank empty. The withdrawal test cancelled the receiver before the exchange. The extra stop delayed delivery in 19 of those 25 pairs.

The fixture supplied the workers, an open edge and a route. It used the game's walker and inventory, with a fixed target and a test application receipt. It did not test recruitment, detecting obstructions between the two workers, repeated deliveries or save/load during exchange. No handoff or staffing change shipped.

### December 19 · Shore water after removing the last bell

We repeated the [shore return and demolition check](../../scripts/qa/bell/README.md#check-current-saves-separately) with the public 0.1.0.91 package on Mac Experimental 1.1.2.9. The colony had no tanks. Pausing the volunteer's workplace sent one full bucket back at fire step 9. In uninterrupted play it reached the bell at step 18.

On a separate copy we removed the empty bell while the worker was returning. At step 15 the volunteer held the water without an active trip. After reloading with no storage, the same beaver still had one full bucket at step 21. Both camera angles showed one full pin before and after reload. The observer placed an empty replacement bell. By step 25 it held exactly one Water, the pin had cleared and Timberborn had assigned the former volunteer as keeper. The selected beaver's panel showed the new role.

### December 19 · Two volunteers meet above the dry crossing

In the [dry crossing](../../scripts/qa/season/README.md#drinking-water-during-a-fire) on Mac Experimental 1.1.2.9, the public 0.1.0.91 Fire Bell recruited three runners. They took water from shore and all turned back at step 20 because of smoke. The first water reached a neighboring fire at step 40.

We replayed the same ignition twice with private prototypes. We picked the ledge and throwing spot in advance. The walk between the lower and upper posts measured 21.07 tiles via the bridge. The bell kept its usual three places and offered the first volunteer the upper post. The workers started at their actual positions below the ledge and accepted through their workplaces.

In both trials a farm worker reached the top at step 8. An inventor filled a bucket at the shore that same step, walked to the foot of the ledge and passed it up at step 16. The two stood 1.49 tiles apart. The inventor went home empty. The farm worker threw the water onto the original pine at step 18. Both workers had their original jobs at dawn. All three runs had identical fire cells through step 17.

| Run | First throw | Shore pickups | Throws | Deposits | Volunteer time in fire steps | Last flame |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Public build | 40 | 17 | 6 | 11 | 313 | 100 |
| Two carriers could approach the post | 18 | 17 | 6 | 11 | 318 | 103 |
| One carrier could claim the post | 18 | 15 | 6 | 9 | 285 | 103 |

In the first prototype a second carrier reached the post after the farm worker left. The second prototype required a receiver within one tile of the post at pickup and allowed only one claim. Only two workers joined the first wave on that run, so it never exercised a competing claim. Recruitment and later throws varied between runs.

The earlier throw bought time. Through step 40 the total number of burning cells summed over observations fell from 226 to 190. By dawn all three runs had the same total of **467**, with a peak of 12. This one early exchange did not contain the fire. The next useful comparison is a second delivery while the upper worker is already in position, including a missed meeting when smoke blocks the throw.

The regular package check rejected both prototypes because it saw an unexplained bucket credit. A separate [handoff audit](../../scripts/qa/season/README.md#auditing-a-prototype-bucket-handoff) matched the recorded exchange to adjacent inventory callbacks and both worker histories. All throws had water on the burning target and every pack was empty at dawn. Automatic site selection, obstruction checks, interruption and reload during a relay remain open. The public mod still uses runners.

### December 19 · Ash priority alongside ordinary gathering

We ran the [Iron Teeth flag comparison](../../scripts/qa/season/README.md#find-and-collect-ash-at-the-gatherer-flag) through day 218 with the public 0.1.0.91 package. Both copies started with the same field and produced three berries. One ash unit above an oak cleared in the first step in both copies, leaving 40 before gathering began.

With no priority, the worker delivered two fertile ash to the flag. The second site became available after the kohlrabi was harvested. With contaminated ash selected and none available, the worker left all 40 fertile units in place. The flag stayed empty of ash and the settlement continued gathering food.

### December 19 · Back to work after an interrupted delivery

On 0.1.0.91 we [reloaded a Folktails fire](../../scripts/qa/season/README.md#reload-while-two-shore-buckets-are-in-transit) with tank backup off. The bell showed one volunteer fetching and two delivering. All three turned back at step 20. The bell named smoke as the reason and cleared that explanation on the next call. An inventor returned a saved bucket at step 26 and resumed production at the original workplace at step 28. Through dawn the two saved buckets and 14 fresh shore pickups accounted for five throws and 11 deposits. Nobody still carried water.

The first notification on reload was about ash. The original pine was alight, but the first fire warning waited for spread. An initial fix logged a camera target during loading and left no warning visible in the settlement. In the revised 0.1.0.92 candidate, the first running step showed a red warning over the Fire Bell view. The camera target matched the original burning pine. We checked the visible warning and target registration, without clicking it during this replay.

### December 19 · When water reaches the first flame

We ran the [warehouse floodgate](../../scripts/qa/season/README.md#warehouse-floodgate) on the public 0.1.0.92 Mac package. Each disposable copy started with the same 100 residents, 745 paper, held wind, road, gate and 0.9 m reservoir. The observer lit the same corner on step 1. The sensor first signalled on step 5. In three copies we left it disconnected and simulated one player command to lower the gate. There was no Fire Bell.

| Gate control | First water on original fire | First other tile burning | Burning tiles at dawn | Damaged buildings or stockpiles at dawn |
| --- | ---: | ---: | ---: | ---: |
| Heat Sensor | 7 | None | 0 | 0 |
| Open after step 9 | 11 | None | 0 | 0 |
| Open after step 12 | 14 | 14 | 5 | 106 |
| Open after step 15 | 17 | 14 | 5 | 106 |

In the step 12 run the first flame went out on the same step that the next tile caught. The sensor was two tiles from the first flame and three from the second. It switched off at step 15 and next signalled at 41. The fire had already left the warehouse footprint at 28. The original tile caught again at 36. The warehouse itself was still standing at dawn in all four copies. The damage counts include structures that can be repaired.

The numbered commands came about 2.5, 3.7 and 6.9 seconds after the first fire step at 3× on this Mac. The replays include screenshots and the observer. They measure one layout and ignition, with no player pause. These times cannot establish a general deadline for responding.

We repeated the step 15 release with the warehouse selected. In 0.1.0.92 all 18 occupied cells shared fuel with stored goods. The panel showed the paper hazard and heat closure, but omitted the location of the flames. At step 17, 0.090 m of water reached the first tile. The next tile still had zero water depth. The 0.1.0.93 candidate displayed **Base partly wet and still burning** alongside the paper count, then went back to **Fire at the base** at step 42. The mixed fuel gauge stayed hidden. The wetness message reports moisture in the fuel, which can last after the street drains.

### December 19 · One more hour on watch

In two [late calls](../../scripts/qa/season/README.md#the-end-of-a-warden-shift) on public Mac Experimental 0.1.0.93, the same Iron Teeth Warden waited inside the station with an empty pack and no water in stock. Both copies showed **Waiting for water**. The observer changed the settlement workday from 16 to 17 hours three fire steps after ignition in one copy. The district delivered five water at step 9 in both.

- With normal hours the Warden went off duty at step 6. All five water remained at the station and the oak was still burning at step 60 with 6 fuel left at the base.
- With the extra hour the Warden loaded one water at step 10 and put out the oak at step 16. The Warden was idle at 20 and off duty at 25. The station refilled at 27. The oak stayed out through step 60 with 12 fuel left at the base.

The saved work schedules confirmed the change. The active fire fields first differed at the spray. This tests extending a shift before it ends in one layout. The [later trial](#december-19--reopening-a-warden-station) checks what happens if the shift has already ended.

### December 19 · Two deliveries to the same volunteer

We kept the three volunteer slots, 13 participating workplaces, dry pond, fixed wind and disabled tank backup in the same Folktails district. The observer followed all three runs to dawn, 431 steps after the pine caught. The two private builds based on Mac Experimental 0.1.0.93 checked up to three predetermined ledges for the first volunteer. The bell still recruited from actual workplaces. Two other workers carried water from the shore.

The farm worker stood at the top by step 10. An inventor handed up water at 15. The farm worker put out the pine at 16, walked two tiles back to the ledge and was ready again at 17. A District Center worker passed up another bucket at 19. The farm worker put out the adjacent fire at 21. Heat and smoke cleared by 25. All three volunteers were off brigade duty at 23 and still had their original jobs at dawn.

| Trial | First two throws | Peak burning cells | Last step with flames | Shore fills / throws / deposits | Volunteer time in fire steps |
| --- | --- | ---: | ---: | --- | ---: |
| Public runners | 40, 43 | 12 | 98 | 14 / 5 / 9 | 306 |
| Leave after one throw | 16, 25 | 2 | 24 | 2 / 2 / 0 | 71 |
| Return for another bucket | 16, 21 | 2 | 20 | 2 / 2 / 0 | 55 |

The two private runs had the same first handoff and throw. Their recorded fire cells matched through step 20. Only the second burning cell differed at step 21. In the single-pass run a different second carrier filled at step 11 instead of 12 and finished the trip independently. Both crews contained the fire. This comparison cannot isolate the benefit of staying for another pass. The public run damaged seven already dead pines and each relay damaged two. None of the three runs lost a living tree.

The [handoff audit](../../scripts/qa/season/README.md#auditing-a-prototype-bucket-handoff) matched both transfers to inventory changes and worker histories at distances of 1.46 and 1.49 tiles. It verified both applications against burning cells and subsequent wetness. The regular package audit rejects undeclared transfers. An earlier prototype also failed the handoff audit because its first throw left the return destination assigned. The revised receiver released that assignment and established a new one before waiting again.

A route preview from the farm worker’s approximate visible position found a path to the first proposed post. The check from the workplace access point failed and the worker used the next ledge. Use the native departure point when evaluating posts. Finding an open edge without supplied coordinates, checking obstructions, interrupted exchanges and reloading mid-relay remain open. The public build uses individual runners.

### December 19 · Finding a clear ledge

**Correction to the earlier two-pass result.** Timberborn let a worker walk to the lower post inside the Forester’s footprint. The inventory transfers happened, but the building occupied all three cells from the worker’s feet through the lifting space. The earlier trial demonstrated repeated transfers, not a physically clear exchange.

The private prototype now looks for pairs of dry, open posts one level apart near possible throwing positions. It checks native occupancy, headroom and fire safety, then tries up to three candidate routes from the actual workplace exit. It checks clearance again at the exchange. The planner has no district coordinates or assigned workers.

- In the original district the planner rejected the occupied ledge. Two runs fell back to individual runners. Both matched the public run’s fire field before the first throw at step 40. Each accounted for every bucket at dawn.
- We removed the unstaffed Forester through Timberborn on a disposable copy and reloaded the resulting ignition checkpoint. Twelve workplaces remained opted in, nine staffed. There was no route from the first volunteer’s workplace to the nearest upper post. The next usable pair avoided a 19.07-tile walk around the ledge.
- The [inventory observer](../../scripts/qa/season/BucketLiftWatch.cs) independently saw two clear exchanges at steps 15 and 18, at distances of 1.46 and 1.49 tiles. Two shore fills paid for throws at 16 and 20. The last flames were visible at 19. All three volunteers were off duty by step 22 after 53 combined steps and had their original jobs at dawn. Only two already dead pines took damage. Heat and smoke cleared by 25.

### December 19 · Same ledge, different response

All three Folktails trials used the same native ignition checkpoint with the Forester removed. The bell had three volunteer slots, 12 participating workplaces and tank backup off. Each trial began with the same fire field, and the fields agreed until the first throw in the relay trial. We followed every bucket and duty change for 431 steps to dawn. The private comparison checked for 12 workplaces and no Forester. The standard 13-workplace launcher rejected this modified district as expected.

| Response | First throw | Peak burning cells | Last step with flames | Shore fills / throws / deposits | Volunteer time in fire steps |
| --- | ---: | ---: | ---: | --- | ---: |
| Public 0.1.0.93 runners | 40 | 12 | 93 | 15 / 5 / 10 | 288 |
| Private ledge relay | 16 | 2 | 19 | 2 / 2 / 0 | 53 |
| Private relay with receiver recalled | 38 | 12 | 103 | 16 / 5 / 11 | 295 |

The first three public runners turned back with water at step 20 when smoke blocked a throwing spot. The relay reached the fire before that closure. Only two already dead pines took damage with the relay, compared with seven in each other run. No living trees died. These results describe a single long detour and one wind direction. The time saved on short routes remains unmeasured.

At step 12 in the recall trial the receiver’s workplace withdrew permission. The empty receiver left the post immediately and was off duty by 20, when the workplace opted back in. Both carriers arrived at the abandoned post, kept their buckets and tried to deliver on foot. Smoke turned both back at 20. They were empty and off duty by 25. Nobody passed water to a missing worker. All three trials ended with empty packs.

### December 19 · Saving a relay in progress

At step 10 one volunteer waited above the ledge, one carried a full bucket toward the lower post and one was fetching water. The first private reload lost the partnership. The carrier returned the water, but the empty receiver went off duty at 18 with a return destination still assigned. The assignment was present in saves at 20 and 50. The [district audit](../../scripts/qa/season/district.py) now rejects that combination. A volunteer still carrying unused water can legitimately need a return destination after leaving duty.

The revised private prototype saves the post and reconnects the three workers after load. The waiting volunteer received the saved bucket at 15 and a newly filled bucket at 18. Both throws matched the uninterrupted run in worker, target and step. The first carrier’s original workshop was producing again at 21. All three kept their jobs and had no outstanding assignment at dawn.

The strict field comparison found differences in three of 422 observations. Only the terrain bit at a single cold, wet carrot plot differed at steps 35, 43 and 44. The crop was replaced in both runs and its growth differed slightly at dawn. Every heat, flame, fuel and water reading matched. The bell panel showed the waiting receiver but briefly reported the second carrier as detouring at 15 and 16. A follow-up label change still needs an in-game check. The public build still uses runners.

### December 19 · Who counts toward the crew limit after a reload?

The private relay now uses each bell’s current crew to find the waiting volunteer. Walking to a meeting point and walking around an obstacle are separate parts of a delivery. An earlier attempt treated a change of throwing position as a reason to skip the second pass. The revised crew passed at steps 15 and 18 and threw at 16 and 20. The bell correctly described a volunteer heading to the ledge and waiting for a bucket. Neither handoff showed a detour.

A save at step 15 caught both full buckets on the way to the fire. The first carrier had already handed over the water and was walking home empty. After loading, the bell showed two delivering and zero returning. It called a fourth worker at 17 while the other three were still on duty. That volunteer turned back empty at 20. Both throws matched the uninterrupted run, so checking only water and fire would have missed the extra recruitment.

The empty trip had lost its connection to the bell. The same missing reference appears in step-40 saves from ordinary runners on 0.1.0.93. The four simultaneous volunteers were observed in the private relay trial. The [reload check](../../scripts/qa/season/README.md#auditing-a-prototype-bucket-handoff) now compares both full inventories, the empty walk home, crew membership, outstanding pass and paid throws.

In a second pair of trials the prototype saved the bell during the empty walk home. The two uninterrupted runs matched in all 432 packed fire fields. The revised replay opened with two delivering and one returning. No fourth volunteer joined. The receiver spent the first saved bucket at 16, took the second at 18 and spent it at 20. No new water was drawn. All three were off duty by 22 and kept their original jobs at dawn.

The strict clock comparison still failed. Both step-15 replays opened one native tick earlier in the day, with the same fire step, phase, seed, packed cells and air. That left one more fire step before dawn. The observer now records a final dispatch coinciding with dawn before it exits. Across the revised replay’s 417 overlapping observations, three cold, wet cells differed in the terrain bit alone, at two locations. The crew and bucket checks passed independently of the clock comparison.

### December 19 · An empty bucket on the way home

The [ordinary Folktails brigade](../../scripts/qa/season/README.md#reload-just-after-the-first-throw) reproduced the missing crew slot without a relay. On Mac Experimental 0.1.0.93, a save at step 40 caught one volunteer walking home empty after a throw, one delivering water and a third returning unused water independently. Reloading showed only the delivery at the bell. Two more volunteers set out at 42, putting four on duty until the first walk ended at 45.

With the fix, a fresh save in the same district kept the empty runner’s bell. The panel opened with one delivering and one returning. Only one new runner left at 42. The delivery landed at 43, the empty walk ended at 45 and that worker volunteered again at 47. The independent returner deposited the spare water and was producing again at 52. Through dawn the two saved buckets and seven new shore pickups accounted for four throws and five deposits. No water or duty remained with any volunteer.

In the revised replay the game registered a burning cell as the warning target before the next fire step. The paused view showed the red warning, one blue bucket and one empty bucket. After unpausing, the warning read “Fire still burning. Select this warning to find it.” The new runner brought the panel to one fetching, one delivering and one returning. We did not click the warning in this trial. Both reloads preserved the native clock and opening fire field. Later throws varied. The revised replay first differed from its uninterrupted run at step 70, when water arrived two steps earlier. The two uninterrupted runs also differed in throw timing. This checks crew membership and water conservation, without claiming identical replays. Older saves omit the bell on empty walks and still let the worker finish.

On December 25 the Mac Experimental 0.1.0.265 replay took a different path after the same step 40 opening. One new runner left at 42, the delivery landed at 43 and the empty walker finished at 45. A different volunteer took the next call. At 50 the original walker was producing at the same Inventor and three other workers had shore duties at that bell. The independent returner deposited the spare unit at 50 and was producing at 52. The two saved buckets and eight new shore fills paid for five throws and five returns. Each return had an immediate one-unit credit, three at the bell and two at tanks. All packs were empty by dawn. The original audit rejected this rotation because it required the same worker to volunteer again. The [replay](../../scripts/qa/season/bell_after_throw.py) now checks for positive evidence of both resumed work and a replacement crew in that case.

### December 19 · Three beavers in a line

We tested two fires in the same 12-workplace Folktails district with one keeper, three volunteer slots and no tank backup. Both private variants used the same long walk to the stairs. At the first fire a worker lifted a bucket to a volunteer on the ledge. In the longer relay that worker then stayed at the foot of the ledge to receive a second bucket from behind.

| First alarm | First throw | Last throw | Burning cell-steps | Volunteer-steps |
| --- | ---: | ---: | ---: | ---: |
| Public 0.1.0.94 runners | 40 | 98 | 416 | 277 |
| Direct uphill passes | 16 | 20 | 21 | 53 |
| Three in line | 16 | 21 | 22 | 57 |

The [inventory observer](../../scripts/qa/season/README.md#auditing-a-prototype-bucket-handoff) caught three volunteers standing on consecutive tiles at step 18. The rear volunteer passed to the middle worker, who handed the same bucket up at 19. Two runs agreed. The second showed both waiting volunteers on the bell panel. At step 40 all three were inside their original workplaces. The inventor was producing again and the other two were waiting for work.

The ledge saved a trip to the stairs. Adding the level pass took one more fire step and four extra volunteer-steps. The line formed briefly as the second carrier arrived. Most of the distance from shore was still covered on foot. Keep the shorter exchange as the comparison for future routes.

In a separate run the inventor’s workplace withdrew permission at 17. The inventor left empty and was off duty by 22. The rear volunteer walked the last tile, passed straight up at 19 and the upper volunteer threw at 21. The second fire began after 40 quiet steps in each trial. All four private crews used ordinary runners for that fire, made one throw and returned two unused buckets. Across both alarms each private run accounted for five shore fills and ended with empty packs. The second alarms started at different times with different available workers.

The three-worker route remains a private prototype. A frame captured at the handoff showed the filled marker over the sender while the middle worker already held the water. Check visual timing and loading midway through the line before considering a playtest.

### December 19 · Does slowing a full bucket help a three-beaver line?

**Keep the current bucket speed for the next colony trial.** On level ground, applying the ordinary carrying penalty to a full bucket let a line tie runners on the first throw. By the time the line delivered its second bucket, runners had already delivered all three. The useful advantage came from passing up a ledge when a volunteer could reach the high side quickly.

We ran the Mac 0.1.0.95 assemblies in a private Unity fixture with Timberborn's walkers, paths, shore withdrawals, equipment transfers and throw receipts. The fixture supplied a fixed flame, assigned three volunteers and ended each job with a walk back to its starting position. Two volunteers began at the bank. The third started at one of two positions on the level route or nine along the stair route. The line passed from the bank to a neighbor and then to the thrower, who walked the last two tiles and came back for the next bucket. A separate trial used two carriers walking the first tile and passing directly to the thrower.

Times are **native game ticks to first / third throw** across five offsets of the fire clock. A higher number means later water. The slower variant asked the native speed manager to use the ordinary loaded speed of 1.35 instead of 2.7 while the equipment held Water. The public package keeps 2.7 in this fixture.

| Path to throwing spot | Third volunteer starts | Runners | Line | Slower runners | Slower line |
| --- | --- | --- | --- | --- | --- |
| Four level tiles | Bank | 4–5 / 7–8 | 6–7 / 16–17 | 7–8 / 10–11 | 7–8 / 20–21 |
| 16.4 tiles by stairs | Bank | 12–13 / 15–16 | 13–14 / 23–24 | 22–23 / 25–26 | 14–15 / 27–28 |
| Same stairs | Lower landing, seven tiles from bank | 12–13 / 17–18 | 8–9 / 18–19 | 22–23 / 27–28 | 9–10 / 22–23 |
| Same stairs | Throwing spot | 12–13 / 23–24 | 6–7 / 16–17 | 22–23 / 33–34 | 7–8 / 20–21 |

At current speed with one worker starting at the uphill throwing spot, the line used 44–47 volunteer-ticks through the walk home, compared with 71–74 for runners. With all three starting at the bank it used 75–78 versus 73–77. Compare the receiver's route to the high side with the carriers' routes to the foot before assigning a post.

The extra level pass saved about 3.5 tiles of combined movement over three buckets. It changed neither the throw times nor the sum of all three duty durations in any of 110 matched pairs. That tie is specific to this short approach. In the [settlement trial](#december-19--three-beavers-in-a-line) the additional pass cost one fire step.

Each sweep accounted for 990 withdrawals, 990 passes and 990 applications across 330 trials. Every worker finished at the original position within stopping tolerance, empty and released from the return binding. A fresh run reproduced all recorded timings. These measurements exclude recruiting, changing hazards and production after release. They do not predict how many trees survive.

### December 19 · One path between the water and the fire

Two trials used the same Folktails day 80 pine fire, wind, staffed bell and 0.1.0.99 Mac Experimental package with a private observer. We placed finished platforms, paths, stairs and a single 0.9 m pond on the copied settlement. The path ended four levels above the pond floor and three above the pine base. The water and pine occupied opposite sides of the path. Tank backup stayed off. We let the game choose the workers, routes and targets.

| When volunteers could join | Shore pickups | Throws | Spread | Last flame out |
| --- | --- | --- | --- | --- |
| Immediately, before the new water and paths registered | Steps 8 and 9 at two distant banks | 20 and 22 from the catwalk | Second pine at 18 | Step 22 |
| Step 2, once the pond and route were usable | Two on step 12 at the end of the catwalk | 13 from the pickup spot | None | Step 13 |

In the second trial, the pond depth dropped from 0.894 m to 0.493 m across the two pickups. One volunteer poured from the same tile without another walk. The Fire Bell showed three returning, one with water. The farmer deposited the spare bucket on step 20. The third volunteer turned around before drawing water. By step 40 the farmer was planting, the inventor was producing and the District Center worker was back at the post.

The two runs recruited different crews. This shows that the end of a catwalk can serve both jobs and that preparing a pond can prevent spread. It does not establish a typical time saving or suggest that players should delay recruiting. We checked the water movements, targets and fire field to dawn. The visual check covered the downward pour from this path, with smoke partly obscuring the workers.

### December 19 · Ash, planting and construction across a reload

We compared Mac Experimental saves to the first paused capture after loading. The 0.1.0.99 field retained 1,373 loose fertile units on 801 tiles. A separate 0.1.0.101 candidate loaded from a renamed mod folder retained 28 contaminated units on 23 tiles and one clean unit. The packed cells, timestamps and contamination matched. Both shader checks passed in the renamed folder. The original ZIP also contained the Mac compute bundle. A missing path by itself cannot distinguish incomplete extraction from a different folder name.

Dragging across 18 mature carrots in .99 saved all 18 orders alongside six earlier marks, despite a faint preview. The revised brush showed green over the canopy and gold after release. A farmer visited an existing carrot. Two replacement carrots and one oak were fertilized by the worker who planted them. These observations cover individual trips and do not establish a net yield improvement.

Reloading a .99 delivery to an empty carrot plot let a second farmer take the spot before the carrier got a turn. The original ash stayed in the satchel. With the candidate holding that spot during load, the same carrier applied the dose on step 8, started planting on 9 and finished on 11. The 60-step stock audit balanced. This trial used a private observer on a copied settlement.

An unfinished Folktails vertical power shaft did not ignite directly. We injected a local heat pulse to test construction safety separately. Work stopped at heat 12, stayed blocked at 5 and reopened at 4. The site kept 0.275 hours, one gear and two logs. After two planks arrived it finished. Loading the hot save in the .101 candidate preserved the same site, inventory and work, then completed at the same in-game time as the uninterrupted trial.

### December 19 · One extra plant on load

On a disposable Experimental settlement we inserted a single wheat plant from a later save into its vacant plot, leaving the entire earlier Wildfire snapshot untouched. The .101 playtest rejected the difference before the field became available. The .102 candidate loaded the identical file, admitted one wheat plant and preserved all 4,144 previous damage records, 801 ash entries and every packed simulation field at step 1,171. The observer saved again at step 1,187. Separate automated cases compare additions, retirements and replacements with the ordinary save path before and after a simulation step. They reject a missing live owner and a change in presence during restore.

### December 19 · One oak cut between snapshots

On a disposable Experimental settlement, we replaced a standing oak with the same oak from a later save after cutting. Its ID and location stayed the same. Seven logs remained. All other entities and the entire Wildfire snapshot stayed unchanged. Mac playtest 0.1.0.102 rejected the new ground inventory at startup even though it could already handle a new tree.

The 0.1.0.103 candidate loaded that same file. At step 711 the paused save retained every packed field, 4,146 damage records, 809 ash entries and all seven logs. At step 727 the oak still had all seven logs and a single ground fuel cell. Neither upper cell remained active. The automated comparison checks that loading before the handoff matches saving a normal cut. It also rejects changing log counts during load and the return of an already harvested tree to standing timber.

### December 19 · Reopening a Warden Station

Three copies of the same Iron Teeth settlement ran on public Mac Experimental 0.1.0.103. The Warden began inside an empty station. The oak caught fire six fire steps before closing. In all three copies the district delivered five water at step 9. The [observer](../../scripts/qa/season/README.md#the-end-of-a-warden-shift) changed only the settlement workday after ignition.

| Workday | Loaded one water | Sprayed | Oak at step 60 | Base fuel left |
| --- | ---: | ---: | --- | ---: |
| Keep 16 hours | Never | Never | Burning | 6 |
| Extend to 17 at step 3 | 10 | 16 | Out | 12 |
| Extend to 17 at step 12 | 27 | 33 | Out | 11 |

The station showed the original Warden off duty with water in stock before reopening. The same Warden started fetching at 21, stayed on the trip when the second shift ended at 25, and finished at 37. Four water remained. A call can finish after closing even if the Warden has yet to fill the pack.

The early extension matched the control until the spray. The reopening passed the worker, hours, water and fire checks but **failed the strict field comparison**. At steps 27–32 the sole difference was one less unit of contaminated ash at (63, 54, 16). The Gatherer Flag finished with three contaminated ash instead of two. The burning oak first differed at the spray. Extending hours can change other jobs too, so the comparison still reports the earlier difference.

### December 19 · Adjacent tanks and the Gatherer Flag

On a copied Folktails drought save, use Plan a burn on two adjacent, full small tanks. Leave a second pair untouched. After both tanks cool, save, demolish the first tank with a repair icon and save again after six fire steps. Compare damage by entity ID, separately from the floating icons.

| Observation | 0.1.0.104 | 0.1.0.105 candidate |
| --- | --- | --- |
| Damaged tanks before demolition | 2 | 2 |
| Repair icons before demolition | 1 | 2 |
| Surviving tank, damage before and after | 2 → 2 | 2 → 2 |
| Surviving tank, water before and after | 30 → 30 | 30 → 30 |
| Control tanks damaged | 0 | 0 |

The .104 icon appeared on the neighbor one fire step after deletion. In the candidate it stayed visible through deletion. In .104 ordinary demolition left a pickup pile with 30 water and 14 logs. This checks demolition only. Full-cost reconstruction still requires empty storage.

In the same candidate settlement the staffed Gatherer Flag had one incoming unit, empty ash storage and 208 nearby fertile ash. The brigade checkbox matched the hauling control with both checked and unchecked states. Neither showed an idle explanation. For the Heat view shortcut, the public .104 download opened and closed on a temporary in-memory J binding. H stopped opening it and the hover label showed J. The test restored H without writing custom controls.

### December 19 · Fire Bell and four marked plots

In a 431-step Folktails replay with the shorter Fire Bell panel, three volunteers filled 15 buckets from shore and zero from tanks. They threw five and returned ten. The bell identified smoke blocking a throwing spot and returned to “On watch” after the fire went out.

In the Iron Teeth farm replay, a loose unit fell onto two existing units on the first simulation step. The original merge kept two. The corrected shader kept three. The 0.1.0.106 candidate retained 41 units across all 33 observed changes in location or work phase. The opening save held 40 in the field and one at the flag. The next dawn held 40 in the field and one in a satchel. The last save held 41 in the field. The merge still caps a deposit at three, and continuing smoke still sets strength.

Across 922 steps, farmers treated three growing kohlrabi. The fourth ripened first. Its demand went away, returned after harvest and cleared on delivery. The final save contained a new growing kohlrabi at that location, all four marks and one dose on each square. The observer tracks the original plant, so an application after harvest requires independent evidence of a replacement at the same coordinates. A dose on the ripe original still fails the audit.

### December 19 · Heat, Smoke and fading

The Folktails drought replay showed 419 warm columns, 60 with active fire. At cutaway 5, 102 warm columns remained and no flame markers. The full Smoke view showed 293 smoky columns and no contamination. The separate Iron Teeth replay showed 27 smoky columns, 19 contaminated. The hover at (65, 54) reported density 7 and contamination 7 at level 16, then density 1 and contamination 7 at level 18. At cutaway 15 only five smoky columns remained, all clean.

Run `heat-view.ts <archived-drought-trial>` with the pinned fire at tick 16420. Check the white wind and cutaway text in `lowHeat.png` and the labels in `risk.png`. The observer checks resolved label colors in the mounted HUD because the same text class inherits a different color in an entity panel.

For the second check run `heat-view.ts <archived-tainted-oak-trial> plume` with the pinned fire at tick 607. The original native day progress reads 142/768 and the paused opening already reads 141/768. Both paused checkpoints must match that opening clock. Fire tick, phase, cell and transport data must match the original throughout. Compare full, faded and restored frames with the maps closed. In the .107 candidate the building behind the plume became visible, the bright flame cores dimmed and the active fire stayed visible.

On the test Mac, Shift+H triggered Heat during scripted keyboard input. With J for fade and H for maps, live input J, H, J, H produced fade only, both, map only, then neither. Both bindings are configurable under User interface.

### December 19 · One foam cartridge on the five-oak fire

Two copies of the same Iron Teeth drought dawn ran the .110 candidate on Experimental 1.1.2.9. The live Warden reached the same first oak on step 8 with an identical loaded approach. Foam let the Warden hit a second oak from the same spot two steps later. The unprimed Warden had to refill the station mid-fire.

| Starting stock | Actual spray steps | Water used on site | First clear step | Burning cell-steps through 100 |
| --- | --- | ---: | ---: | ---: |
| Five water and one cartridge | 8, 10, 21, 32, 43 | 4 | 43 | 124 |
| Five water | 8, 18, 28, 38, 49, 66 | 6 | 66 | 201 |

All five original oaks survived in both runs. Both stations held five water again at dawn. Making four cartridges at a Grease Factory also costs one water and ten contaminated ash. This test supplied one finished cartridge.

The [paired replay](../../scripts/qa/season/primer.py) reproduced every hot cell for 100 steps in each run. With the same shot schedules across 128 other seeds, the foam schedule reduced total burning cell-steps in 127 cases and fuel loss in 126, with two ties on fuel. One foam replay still had fire at 100. Plain water cleared all 128 by then. Holding plain water to its first four scheduled sprays cleared none. Those schedules cannot retarget or order another trip if an oak reignites, so these are timing comparisons, not colony success rates.

### December 19 · Two shower visitors and one bar

The Mac Experimental 0.1.0.111 candidate ran a Folktails Shower with one bar in the dish.
The first beaver had visible suds at the first sample, 0.13 seconds after entry, before
the Wet fur tick charged the dish. All 296 samples during the visit showed bubbles.
The next beaver had none in 301 samples. Both gained Wet fur. Only the first gained
Clean fur, and the dish was empty. The observer checks the saved decision after
the late tick because Wet fur can rise one frame before the charge.

At settlement zoom the brighter rims remained visible over the water. These observations
cover a stocked and then empty dish. A delivery during the first tick can still change
the purchase decision.

### December 19 · Workshop inventory and fire audio

On the Experimental Herbalist with Soap selected, 20 contaminated ash, two sunflower oil and two badwater each had their own hazard on hover. Water and soap had none. The separate warning row was hidden. Removing the ash and one oil updated the tooltips. After deselecting, reselecting and changing to Antidote, only the remaining oil and badwater had warnings. The recipe switch was part of the paused test.

The sound references were Jennifer Jerrett’s recordings of Yellowstone’s Maple Fire [close to the trees](https://acousticatlas.org/item.php?id=2367) and [from across the drainage](https://acousticatlas.org/item.php?id=2368). The [park’s listening notes](https://www.nps.gov/yell/learn/photosmultimedia/sounds-fire.htm) identify a flare-up around 14 seconds in the first recording. We measured both recordings mixed down to mono at 24 kHz. In the 14–19 second interval, the 60–140 Hz band was about 17 dB above 320–700 Hz. Across a 15-second synthesis at fixed crackle, roar and gust gains of 0.34, 0.68 and 0.34, the old gap was −1 dB and the new gap was 16 dB. This is one spectral comparison, not a listening score. All three loops are generated locally from noise. No field recording is distributed.

The Iron Teeth rehearsal used the 0.1.0.112 candidate on Mac Experimental. During the five-oak fire, all three fire loops shared Timberborn’s Building group. At a fixed target the native mixer read −2.03 dB at zoom −6, −14.55 dB at 0, −80 dB at 5 and −2.00 dB on returning to −6. The check requires an active crackle source throughout. It measures the camera fader, not sound pressure at the player’s speakers.

### December 19 · Badtide fuel and contaminated ash

The Mac Experimental 1.1.2.9 player replay covered 711 fire steps from the
same 100-beaver settlement in .109 and the .113 candidate. At the opening
and day 453, every matched tree root agreed with the native soil on the
presence of contamination. By day 454 the badtide had reached 169 birches,
123 oaks and 28 pines that were clean at both earlier checks. The audit
matched native IDs, coordinates, fuel and the soil surface at the exact
height. The old build flagged 0 of those 320 roots. The candidate flagged
all 320, including 263 with dry bases. Both replays took about 287 seconds
from the opening checkpoint to the last. This compares elapsed time only.
Two native tree sites differed in material. Wetness, heat, flame and
transport readings matched across all three saved boundaries.

On a copy of the .109 final save, one dead oak had a dry base and clean
fuel over contaminated soil. The candidate restored the old field at step
711. At 761 the base had picked up contamination and the production burn
planner warned about it. Reviewing and confirming that oak alone produced
contaminated smoke at 769 and two settled units of contaminated ash by 785.
At 841 the oak was still burning, with 11 of 15 fuel left and three settled
units nearby. Neither the native soil nor the Wildfire fields were seeded
for this trial. Yield will vary with conditions.

Following the same oak through cooldown, the last checkpoint at 1021 had
no fuel left at its base, no heat or flame there and 11 settled units of
contaminated ash. The nearest flag was out of range, so that test says
nothing about whether a beaver could collect it.

### December 21 · A dry bank beside a returning badtide

We put one unit of fertile ash on the dry bank and another one tile
away in the dry channel on a copy of the day 453 settlement. The
observer left water, soil and weather alone. Both tiles had clean
soil at step 254. By step 383, the bank had 44% soil contamination
and the ash was still fertile. The channel held 0.41 m of water at
72% contamination. Its ash had washed away. The public Mac .170
build and the candidate agreed across all 133 sampled steps.

We then sent a pulse of contaminated smoke over the bank. Initially
the inspector closed while the source was active. The [selection
test](../../tests/Wildfire.Timberborn.Tests/AshGatheringAreaTests.cs)
separates inspecting a pile from offering it to gatherers. After the
fix, the same open panel changed from fertile to contaminated ash.
Hovering its goods row returned the correct help for each grade.
At step 391 the bank held one unit at contamination level 5.

### From badtide to soap on Mac playtest 0.1.0.113

On a separate copy of the day 454 Folktails settlement we used the downloaded
playtest package and the [season observer](../../scripts/qa/season/README.md#badtide-soil-and-controlled-burns).
We placed a finished Gatherer Flag and Herbalist on existing roads, selected
contaminated ash, set the recipes at the Herbalist and an existing Gristmill,
and gave these three workplaces top priority. The colony supplied labor,
power, water and sunflower seeds. It started without ash, oil or soap.

At step 723 the burn planner accepted two dry oaks on soil contaminated
by the badtide. At 751 the mill held its first oil and six units of
contaminated ash had settled. The flag had its first unit at 872.
At 882 one unit was at the Herbalist and a gatherer was carrying another
back to the flag. At 1254 the Herbalist held four bars of soap and one
unit of badwater. Neither oak had fuel left. Thirteen units of contaminated
ash were still on the ground. The count is a snapshot during collection,
not a fixed yield per tree.

Reloading a copy of step 882 restored every packed cell and transport
word, including all 14 settled units. The active fire alert returned.
The same gatherer had the same cargo, job and reservation, and the flag
still prioritized contaminated ash. At 884 the carried unit was in that
flag with no change to other ash, oil or soap stocks. At 1261 the shop
again held four bars and one badwater. Both runs recorded every fire step.
Later conditions differed. Only the replay reported runoff and it ended
with 11 settled units. These checkpoints establish continuity on load and
a successful handoff. They do not establish identical subsequent yields.

### Outdoor wandering during an Iron Teeth fire

On Mac Experimental 1.1.2.9, two exposed adults were off duty in the
native wander wait. The [idle replay](../../scripts/qa/season/README.md#idle-beavers-on-dangerous-ground)
used identical private inputs and no staged fires, barriers or jobs.

With the downloaded .113 package both first appeared clear at fire step
3 after load. One wandered back onto hot ground at 14, waited at 15–17
and was still crossing danger at 18. With the candidate assemblies at
`5e51aec4` one reached safety by 2 and the other took a turn and was clear
by 5. Neither was sampled waiting in danger after load or returning to it
after reaching safety. Both were asleep at the end. Each replay logged 80
consecutive fire steps and 79 position samples per resident including the
opening frame. This is a check of idle movement on one save. It does not
establish safe routes for native jobs or errands.

### Through the next shift on the public Mac packages

We repeated the Iron Teeth fire on the downloaded .113 and .114 packages.
This time the observer checked all 18 original residents at load and
after every one of 270 consecutive fire steps through the following
morning. Both runs started from identical bytes. No new hazards, jobs or
movement orders were staged.

| After load, excluding the opening snapshot | .113 | .114 |
| --- | ---: | ---: |
| Residents sampled on a hazardous tile | 7 | 2 |
| Heat readings | 18 | 6 |
| Flame readings | 2 | 0 |
| Residents who started clear and entered danger | 5 | 0 |

Each reading counts one resident at one fire step, using the strongest
route warning at foot or head height. All hazardous readings occurred
while wandering. The two residents already in danger on .114 first
reached safety at steps 3 and 5. The finer sampling caught short waits
during the initial escape that the earlier frame observations missed.
Neither returned to danger. Both slept and kept their jobs. The farmer
planted and harvested, and the Fermenter worker carried goods and waited
at work. All 18 survived in both runs. The one native Injury visible the
next morning was already present at load and had improved.

The native wander choices varied between replays. These runs show
less exposure here. They do not measure general injury rates or test the safety
of walking to a workplace behind an active fire.

### A shore crew through dawn on 0.1.0.114

We ran the [dry crossing](../../scripts/qa/season/README.md#reload-while-two-shore-buckets-are-in-transit)
with tank backup off, then reloaded step 10 on the same Mac package.
The warning appeared over the settlement in both runs and registered a
camera target on the burning pine before the next fire step. The selected
bell showed one volunteer fetching and two delivering at the checkpoint.
At step 20 all three turned back with water. The panel blamed smoke and
cleared that message on the next call. The same three volunteers deposited
at steps 23, 25 and 26 in both runs. In the reload, the inventor who
returned the last bucket resumed production at the original shop at 28.

| Water from the start of each run to dawn | Uninterrupted | Reload |
| --- | ---: | ---: |
| Full buckets at start | 0 | 2 |
| New shore pickups | 14 | 15 |
| Tank pickups | 0 | 0 |
| Throws | 5 | 5 |
| Deposits | 9 | 12 |
| Still carried | 0 | 0 |

All heat and flame values matched from reload through step 38. One
water-filled cell differed in its terrain bit at step 35 only. The next
call recruited a different worker. The first throw landed at 40 in the
uninterrupted run and 39 on reload. Both peaked at 12 burning cells.
The last flames appeared at 99 and 100 respectively. The test checks
continuity of the saved duties and accounts for every bucket. Later
volunteer choices and the resulting fires can differ.

### Active Fire Bell trips

The .115 candidate DLLs and English text ran on the .114 Mac assets in
the same shore-only trial. At step 20 the 1920×1080 panel fit
“2 delivering · 1 returning with water” on one line. The smoke warning
and route button remained visible. Across 54 panel changes, idle phases
stayed hidden. The first three deposits left Water at bell at 0/3.
It rose to 1/3 at step 77 and 2/3 at 98. By dawn the crew had drawn 15
buckets from shore, thrown five, deposited ten and kept none.

### Civilian traffic on the delayed warehouse release

On public Mac .115 the gate opened after step 15 and water reached the
paper at 17. The [traffic observer](../../scripts/qa/season/README.md#traffic-during-an-active-fire)
sampled the 100 original residents for 250 consecutive fire steps. Of the
41 exposed residents, 30 moved from clear ground onto a tile that was
already hazardous at the previous sample. The 44 recorded entries included
20 on inventory errands, 16 seeking sleep, five seeking an attraction and
three carrying goods. At 35 entries the final path corner was clear.
These are sampled entries, not injuries or proof that an alternate route
existed. The player build still uses native routing for these trips.

### Ash gathering without plant targets

In the [ash-only comparison](../../scripts/qa/season/README.md#find-and-collect-ash-at-the-gatherer-flag)
the day 218 flag kept its default priority. The observer cleared the flag’s
plant list once. On .115 the first deposit at step 34 raised the native idle
warning. The next ash job cleared it at 37. In the .116 candidate, at both 34
and 61, each deposit and the next trip shared a step. The warning
appeared at 93 after the third delivery. The native plant list later
refreshed and the gatherer brought back berries.

The two versions initially showed two fertile units apiece. The .115 locator
visited a falling unit above an oak. The candidate located both ground
deposits, including the one beyond the old 16-tile radius. The native
terrain range included both ground tiles and excluded the suspended unit.

### Clearing burned stumps

On Mac playtest .116 the [stumps trial](../../scripts/qa/season/README.md#find-and-collect-ash-at-the-gatherer-flag)
started with 41 fertile ash. The first step moved one unit down from above
a different oak. After it settled, the observer removed three dead, cut
oaks at y 52, z 16. At x 72 and 73 the existing unit under each stump
remained. At x 63 the stump’s two remaining fuel bands disappeared and
the ground stayed bare. All ash amounts and contamination matched between
steps 1 and 10, before pickup. This checks the removal event. A screenshot
from a different camera distance cannot establish a change in quantity.

### Full Gatherer Flags and shift changes

The Mac .116 day 218 Iron Teeth replay started with 41 fertile ash.
Two neighboring flags collected four units between them in 96 steps,
leaving 37 on the ground. With a shortened shift and a break, the
same pair collected five by step 165. Neither flag reported idle on
those runs. Both workers can reserve different units at the same time.

With no plant targets, a separate flag at 20/20 on .116 showed both
“No goods in stock” and “Nothing to do in range”. The idle warning
stayed through closing and reopening. Freeing one slot brought in one
unit and the warning returned. The [capacity replay](../../scripts/qa/season/README.md#find-and-collect-ash-at-the-gatherer-flag)
uses a shortened shift on a copy, not a full overnight wait.

In the .117 candidate the flag showed full storage and neither false
message through the same break. One collection took the ground total
from 41 to 40 and restored the flag to 20. Pausing for the last check
kept a hauler from taking the berries before the panel refreshed.
The goods list showed 3/20 berries, 18 fertile ash and 2 contaminated
ash together, with one shared 20/20 ash total.

#### A dead bush between ash pickups

In two copies of the day 218 Iron Teeth save on Mac Experimental
1.1.2.9, we left **Prioritize** on **Nothing**. We killed one bare
bush in the copy and kept only that bush in the flag’s cached list
of plants until Timberborn refreshed the range. It had no yield and
no reservation. The gatherer made three trips before the refresh in each run.
The first load matched its storage reservation both times. The flag
ended with three fertile ash and the ground total fell from 41 to 38.

| Mac build | After first delivery | After second delivery | After last available pickup |
| --- | --- | --- | --- |
| .150 | Idle warning | Idle warning | Idle warning |
| .154 | Next trip | Next trip | Idle warning |

On .150 the warning lasted one observed field revision each time
another trip was available. On .154 the flag showed “Nothing to do
in range” only after the third delivery, then cleared it when the
range refreshed. The goods list showed three fertile ash and the
header showed 3/20 in both states. The [ordinary ash-only
trial](../../scripts/qa/season/README.md#find-and-collect-ash-at-the-gatherer-flag)
empties the entire plant list, so it misses this case.

### Heat marks beside an oak

On the Folktails day 454 badtide burn, the first threshold (5/15)
marked only the oak’s tile. With a threshold of 2/15 the same burn
left a strong mark at the root and six lighter marks nearby by step
310. The material and transport fields matched through the deposits
checkpoint at step 130. By step 310 three material cells and one
transport cell differed, with seven versus eight ash units. This
is a visual calibration check, not proof of identical replays.

### Building over loose ash

On the Iron Teeth day 218 grove copy with gathering paused, an
unfinished platform left the ash in place when the search found no
open destination. We repeated placement after clearing one dead oak
on bare soil. The cursor preview left the unit under the footprint.
Two fire steps after placement the platform was still unfinished and
the unit was on the cleared tile four steps away. All 41 units were
accounted for and every other tile retained its amount and grade.
This test used the Mac .118 candidate on Experimental 1.1.2.9.

In the .119 candidate we left the oak in place. The unit under the
unfinished platform joined a matching deposit six steps away. The
destination went from one to two units. The two saves retained day 216
as the basis for decay and held 41 units in total. No other tile changed
amount or contamination. A combined pile decays one unit at a time.

### Could a short detour have avoided the warehouse fire?

We replayed the delayed gate on public Mac .118 for 250 fire steps.
Water reached the paper at step 17. The observer saw 26 of the 100
residents enter a previously hazardous tile, with 39 recorded entries.
It also inspected 59 nearby obstructions on active walks starting on
clear ground. In 18 samples the destination itself was unsafe. Across
the remaining 41 samples, 263 native path queries found no safe direct
route or single bend within four extra tiles of the original walk.

Only five entries matched the preceding obstruction exactly. Two had
unsafe destinations and three had no short bypass. In 23 cases the
walker reached a different tile by the next sample, sometimes several
tiles beyond the first obstruction. Eleven entries had no prior probe.
These samples cannot rule out an earlier turn at a junction or a longer
route. We left ordinary Timberborn routing unchanged. The extra queries
run only in the optional observer.

### A staffed Fire Bell with nowhere nearby to fill a bucket

On Mac Experimental 0.1.0.120, we reviewed one birch in range on a
paused day 80 settlement. The keeper was present, the water pump
permitted brigade duty and the bell had all three return slots free.
Turning off tank backup left no qualifying pickup within 16 tiles.
Only that review warned about water. The dialog still showed zero
points outside response range.

Changing permission in either direction while the dialog was open
left the saved queue empty. The clock, fire field and water stocks
held steady. A fresh confirmation with backup enabled queued one
order. The birch caught on step 16321. This checks the planning
warning and ignition, with no claim about a volunteer's route.

### Finding a response post from the Fire risk view

On Mac Experimental 0.1.0.121 we cleared the selection before each
click. In the paused Folktails colony, **Check posts** located a bell
without volunteers. Allowing a staffed pump to participate and enabling
tank backup moved the bell to **On watch**. The survey showed 794 green
tiles and four pickup tiles. Both buttons centered the bell at level 4.

In the Iron Teeth trial, the first version selected the station at
level 16 but left it off screen at close zoom. Using the building's
own camera target centered the station both with five water and after
we withheld the five units. In both colonies the target projected to
(0.50, 0.50) in the viewport before and after the readiness change.

The empty station reported the shortage. After ignition the district
delivered at step 14. The Warden put out the oak at 20, returned at 24
and had five water in stock again at 31. The oak retained 13 fuel at 60.
Each colony had one post. A separate Unity check exercised cycling two
posts with no visible tiles, an incomplete survey and demolition.

### Does a stocked Warden Station cover the night?

On Mac Experimental 0.1.0.122, two copies of the day 216 Iron Teeth
settlement started with the same clock, field, air, seed, Warden and
five water. We lit the same oak immediately in one copy and let the
other settlement run until the shift ended before lighting it.

The on-duty Warden loaded at step 11 and put out the oak at 17 with
one spray. The Warden returned at 21 and the station had five water
again at 28. The oak retained 13 fuel at step 60.

At closing the other station still had the same worker and five water.
The station and burn review identified an off-duty crew. The log recorded
an off-duty fire warning, but the ignition count replaced it on screen.
The fire locator centered the oak. No spray followed and the oak burned
for all 60 observed steps, ending with seven fuel. The trials differ by
32 steps of ordinary settlement activity before ignition, so this checks
the shift boundary and player feedback rather than isolating damage.

### Following a fire above the visible levels

We lowered the limit to 15 before lighting the level 16 oak. On the
public Mac 0.1.0.122 package, the log recorded a successful alert but
Timberborn displayed “Ignition points now burning: 1.” Clicking it did
nothing. **Show fire** moved the camera to the oak but left level 16
hidden.

On the .123 candidate we checked the displayed notification in the day
and night trials. It identified the on-duty and off-duty Warden
respectively. We clicked the notification, lowered the view again and
used **Show fire**. Both actions raised the limit to 16. The oak was
centered at (0.50, 0.50) by the third fire step on both shifts. The night
trial also checked that the pointer hit the notification at its center.
We discarded one run after Documents sync added a directory and repeated
it with a clean installation.

All 60 daytime observations of active fire cells and air matched the
.122 replay. The Warden put the fire out at step 17. After hours the
oak was still burning at step 60. Separate Unity checks covered the
Fire Bell, a lower route, stair height and smoke warnings.

### Native supplies and response panels

On Mac Experimental 1.1.2.9, the .124 candidate used Timberborn's green
workplace sections and hauling toggle styles. The Warden Station's two
native input rows matched the station inventory, including icons, limits
and arrows. Water started at 5/20 and foam at 0/4. The Warden collected
water at step 11, sprayed at 17 and refilled by 28. The alert and station
button both located the fire above the cutaway.

With tank backup off, the Folktails trial recorded 15 shore pickups and
no tank withdrawals. The selected Fire Bell showed a volunteer returning
with water when smoke blocked a throw. The reserve filled from 0/3 to
3/3 before the keeper was back on watch at step 99. No fire or smoke
remained at dawn. The public .123 replay also finished with 61 ash and
three returned units, with 14 pickups. The exact trip count varied.

In the pinned Shower replay, selecting the building during the wash
showed the native Soap input row at 3/4 with the washing status. The
saved visit ended with three bars, one badwater and one Clean fur visitor.
The ordinary paid-restart test requires a matching package, so this
cross-version comparison used the saved suds fixture instead.

### Folktails misting tower, first prototype

This trial used a temporary bell model and the original delivery rules.
Start `mist.ts` in `street` mode on the day 80 opening shared with the soap
trial, then `reload` its paid checkpoint. Feed the same expired save to
`limited` and `reserved`. Each run checks native inventory and serialized
droplets independently of the runtime observer. The current observer uses the playable tower.

A staffed workplace filled from zero to four through normal deliveries.
A six-tile street with 12 units of head-height smoke had six deposits of
grade 5 after the spray. The tower kept three water. On restart both
remaining steps ran, no second water was taken and all six deposits remained.

The matched repeat injected six shallow plumes every other step. Both
runs had a worker inside, three water and six initial deposits. With all
stock reserved, the sum of smoke readings along the street over 16 samples
was 94. One available water lowered it to 85 and raised local ash from
6 to 17. The treated street cleared earlier on the first two passes.
The remaining four passes were identical. Neither run spent reserved water.
This measures the local field only. It does not measure respiratory effects
on walkers or establish a suitable water cost.

The first dense pulse at seven smoke caused natural fallout and moved
out of the tower's sampling strip before it could spray. Three smoke avoids
that confounder. Keep testing fast plumes with the untreated comparison.

### Paused cutaway after the factory fire

Run the season plant-surfaces observer with the factory end save and
`scar`. It requires all 522 saved heat marks and the same dawn clock after
reopening. Check the settlement, lower the ceiling to level 4 below the
lowest burned tile at 5, then restore visibility through level 9 for a
second wide view. The original ground material left loose ash and black scars
on the exposed cross section. With the level limit passed to the ground
shader the cross section was clean and raising the ceiling showed the
scar again. This check covers the Mac shader and a paused camera.

The old `near` frame changed angle at the same zoom. New trials also
request close views of the lodges and damaged birches. Use the factory
save to judge mature bark. The separate pine trial has only stumps and
immature trees among its damaged pines.

Run `python3 -B scripts/qa/season/scar.py compare LEFT RIGHT` on two
archived trials of the same scene before judging a visual bundle change.
It checks the starting world, paused reload, game build, player files,
camera readings and image dimensions. Use `legacy` in place of `compare`
only to review old wide shots with unverified camera positions. Inspect
the images for visibility and material detail in both cases.

### Scorched wood in daylight and at night

On Mac Experimental 26732583, compare the .129 player kit with the
same kit using the revised char shader. Run `scar-day` and `scar-night`
separately. Both pairs matched all five camera poses and 522 heat marks.
At settlement zoom the roofs looked darker with fewer bright specks.
The close views showed uneven soot along the boards and lighter ridges
on birch bark. At level 4 the street and its ash disappeared in both
lighting conditions. These are paused views of one settlement.

At each light level the Folktails check sampled 784 points per atlas
region. All six wood and thatch regions changed at 783 or more points.
None of the other nine had any RGB channel change by more than 4/255.
In the Iron Teeth platform trial only the three wood regions changed.
Ordering a rebuild cleared the middle platform’s char and repair icon
while both neighbors kept theirs on the full and cutaway models.
The observer reads these samples after capture. The player mod only
bakes the texture.

### December 20 · Playable Folktails Misting Tower

On Mac Experimental 1.1.2.9, replay the day 80 opening with the season
observer in `mist.ts` mode `reserve`. Use its paid checkpoint for `reload`
and the same resulting save for both `reserved` and `limited`. The observer
places the finished building, supplies smoke and changes the slider setting
through the tower. The game assigns the worker, who brings real water.

The empty tower stayed empty during 35 steps at a reserve of 200. At
40 the operator fetched four. Raising the reserve to 200 blocked the
first spray even with a full tank. Lowering it to 40 allowed one spray
across the six tiles in front of the entrance. Three grade 5 deposits
appeared. After reload, the reserve was still 40 and the remaining two
steps finished with three water and all three deposits still present.

| Six shallow plumes over 16 readings | Water spent | Sum of head-height smoke readings | Final ash |
| --- | ---: | ---: | ---: |
| All three water reserved | 0 | 94 | 3 |
| One water available | 1 | 83 | 13 |

The .125 observer set the density to three at each pulse. Before the
second pulse the control street still had six bands of smoke and the
treated street had zero. Resetting both streets to the same density added
more smoke to the treated street. The table describes those resets.
The [new paired test](../../scripts/qa/season/README.md#folktails-misting-tower)
adds the same amount to both streets. See the December 20 results below.

The second run peaked at 15 ash. Both trials allowed ordinary settlement
activity throughout. This is a small local improvement over one street.
The injected smoke arrived intermittently and the test did not count
walkers or measure injuries. See the later [placement checks](#december-20--smoke-management-placement-warnings)
for the menus and rotated ranges. The native clipboard test covers both creating
a copy with the reserve and pasting a changed reserve.

### December 20 · Iron Teeth Smoke Fan in a crosswind

A Large Power Wheel brought the Smoke Fan to its full 50 HP on step 17.
The selected fan outlined four path tiles. Its arrow marked a fifth air
cell over the canal and disappeared when deselected.

On Experimental 1.1.2.9, a day 216 crosswind carried the first test plume
past the fan before its first reading. The [paired trials](../../scripts/qa/season/README.md#iron-teeth-smoke-fan)
instead released six equal doses two tiles west of the crossing. Each pair
reloaded the same save with the same four workers assigned to the wheel.
The control paused only the fan. Both treatments recorded the same wind
at 83% strength, blowing mostly east.

| Smoke | Fan | Unsafe crossing samples out of 31 | Safe eastbound starts out of 27 | Safe westbound starts out of 27 |
| --- | --- | ---: | ---: | ---: |
| Clean | Off | 3 | 25 | 25 |
| Clean | On | 2 | 26 | 26 |
| Contaminated | Off | 3 | 25 | 25 |
| Contaminated | On | 5 | 24 | 23 |

Smoke summed over the two nearest air cells fell from 18 to 13 density
bands with the fan on in both pairs. Dilute contaminated smoke still
makes a tile hazardous. The extra unsafe samples occurred farther east
along the road. The two path tiles beyond the crossing in the fan's
direction stayed clear in all four runs.

Safe starts assume one tile per fire step. Neither pair captured a whole
trip. The clean pair recorded four beaver observations on the street and
two on the outlet path per run. The contaminated pair recorded none on
either. This measures one layout and wind direction. The effect on actual
traffic and injuries remains open.

### December 20 · Pausing a shared wheel and reloading

The same colony powered a 50 HP fan and a 500 HP Numbercruncher from
one Large Power Wheel. At 315 HP the fan received 57.3% of rated power.
The first movement left 146 thousandths of a band. The wheel then stopped.
The fan retained 146 through four stopped steps and a save. Reloading
showed 146 before the wheel restarted and throughout four more stopped
steps. At 315 HP the next movement left 292, as expected.

The paused save had no assigned workers or occupants at the wheel.
The next save had four workers assigned, all four inside and running
the wheel's work executor. The wheel, fan and Numbercruncher kept
their identities. In the [warehouse fire](#december-21--reloading-a-powered-fan-during-the-warehouse-fire)
the sensor switched the fan off while the same four workers kept
running the wheel. The two tests cover different reasons for a stopped fan.

An earlier restart measured a power change during the stroke. Several
steady readings can occur between workers entering the wheel. The
successful restart waited for all four beavers inside before testing.
The crosswind carried several smoke pulses past the fan. Neither this
test nor the street comparison establishes performance in calm air.

### December 20 · Folktails Misting Tower on a through road

On Mac Experimental .126 the operator waited 35 steps with an empty
tank and a district reserve of 200. At 40 the operator brought four
water. Restoring the higher reserve prevented spraying even with water
in the tower. Lowering it to 40 allowed one spray. Saving mid-spray and
reloading preserved the reserve, three water and four units of grade 5
ash. The last two spray steps finished without charging again.

Two copies of that checkpoint after the spray finished tested a six-tile
crossing connected to the levee road. The observer reserved either all
three water or just two in the tower inventory. Wind strength stayed at
9%. Six pulses added the same 15 bands of grade 5 smoke per open source
cell in both runs. The first attempt overflowed the control, so the
[revised test](../../scripts/qa/season/README.md#folktails-misting-tower)
reduced the final three pulses equally and rejected any overflow.

| Water spent | Sum of head-height smoke readings | Unsafe steps out of 24 | Safe starts out of 19 in each direction | Final ash |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 234 | 14 | 5 | 6 |
| 1 | 96 | 10 | 7 | 16 |

One water reduced cumulative smoke by 59% but left ten extra units of
contaminated ash on the street. The first two clear readings during
spraying were too brief for a full crossing. Smoke returned after the
spray ended and the street stayed clear from step 13 onward, compared
with step 15 in the control.

Safe starts assume one tile per fire step. No beaver was recorded on
the six tiles during either run. Across the whole colony, each run
recorded two contaminated smoke observations on one resident. This
comparison measures street conditions and fallout. The effect on
commuters still needs a busier crossing.

### December 20 · Saving while ash decays

The [day-boundary trial](../../scripts/qa/season/README.md#save-while-ash-is-due-to-decay)
uses a copy of the Iron Teeth farm with a fertilized kohlrabi plot.
The observer moved the clock near dawn, aged two existing piles to
their first decay and added two fresh deposits near the plot. On Mac
Experimental .126, day 221 began with two removals queued at fire
step 2380. The game saved before the next fire step applied them.

| Site | At save | Five steps later | Five steps after reloading |
| --- | ---: | ---: | ---: |
| First pile due | 2 | 1 | 1 |
| Second pile due | 3 | 2 | 2 |
| Worked soil | 1 | 1 | 1 |
| Fresh fertile ash | 3 | 3 | 3 |
| Fresh contaminated ash, grade 5 | 3 | 3 | 3 |

Reloading issued no second batch. The serialized fire state, fertilizer
orders and game clock matched at both checkpoints. The worked dose
retained its original day and each older pile advanced its decay date
once. This exercises a save during the short interval before settlement.
The ages and day fraction were set on a private copy to reach that
interval without waiting fifteen days.

### December 20 · Ash and heat marks in changing light

The Mac visual comparison kept the same 522 heat marks, terrain, camera
poses, resolution, wood textures and simulation as .126. Each pair used
the same time of day. Only the ground shader bundle differed. At dawn
the terrain cracks remained visible between pale drifts around the factory.
At night the ash picked up the blue light. The level 4 cutaway was clear
in both pairs. These checks used a paused scene.

In the Iron Teeth farm replay the worked square remained brown and the
fresh deposits were pale and green. The new shader and .126 produced
identical saved fire states, field orders and clocks at steps 2380 and
2385. The separate tree and building texture experiments remain private.

An Iron Teeth flag with its initial plant cache cleared took three trips
at default priority. Ground ash fell from 41 to 38 and all three units
reached the flag. The idle warning stayed off during those trips. It
appeared after the last available deposit was collected and cleared when
plant work resumed. The gatherer also produced three berries.

### December 20 · Builders crossing a misted street

Two Folktails builders had a high priority dam to supply west of the
tower. Their log pile was east of it. The [trial](../../scripts/qa/season/README.md#folktails-misting-tower)
saved after one picked up two logs. Three copies on Mac Experimental
.127 received the same six pulses of grade 5 smoke and the same wind
over 24 fire steps. The operator stayed at the tower throughout.

| Water available | Water spent | Head-height smoke summed over time | Road samples in smoke | Final contaminated ash |
| --- | ---: | ---: | ---: | ---: |
| None | 0 | 234 | 18 of 31 | 6 |
| One | 1 | 96 | 11 of 31 | 16 |
| All three | 2 | 82 | 10 of 31 | 18 |

The tower stopped with one water left when all six tiles were full.
Each run recorded three arrivals at the dam and three at the pile
after crossing the road. Eight logs reached the dam in each run.
The opening pickup was already partway across when sampling began.
The observations count repeated exposure of the same beavers.
Four residents encountered contaminated smoke in all three runs.

We rechecked the same recordings against the six street tiles on the
preceding fire step. Workers moved from clear ground onto an already
hazardous road tile five times with no water, three times with one
water and twice with all three available. The original traffic probe
missed the earlier reading on eight of those ten moves because it
sampled only the worker's immediate surroundings. In each run with
water, three more moves ended on tiles that became hazardous between
samples. We cannot tell whether the worker or the smoke arrived first.
These counts describe movement in this crossing and exclude standing
still in smoke.

In .127 the **No room for ash** line appeared and vanished three
times as the plume thinned between pulses. With the panel change
it appeared at sample 10 and cleared at sample 20. All 25 street
readings including the opening, water charges and delivered logs
matched the unrestricted .127 run. Individual positions elsewhere
in the colony varied.

### December 20 · Iron Teeth builders at the fan outlet

On Mac Experimental .128 the [fan trial](../../scripts/qa/season/README.md#iron-teeth-smoke-fan)
saved a loaded builder approaching the bend from the north. The same
wheel crew worked through both runs. With the 50 HP fan running or
paused, ten logs reached the dam. Both runs recorded 15 worker samples
on the street and seven along the outlet. None showed smoke exposure.

The wind carried most of the six contaminated pulses past the intake.
Only the last pulse made the street hazardous. The western tile was
hazardous on two readings in both runs. The running fan also recorded
one hazardous reading east of the crossing. This layout put workers
on both parts of the route, but cannot establish that the fan protects
them.

### December 20 · Sustained crosswind at the fan

From the same loaded builder checkpoint, eleven pulses across three
upwind cells supplied 165 bands of grade-five smoke per run. The wind,
wheel crew, game, package and 31 sampling ticks matched. Ten logs reached
the dam in each run.

| .128 observation | Paused | 50 HP |
| --- | ---: | ---: |
| Sum of smoke readings in first two fan cells | 41 | 34 |
| Hazardous street readings out of 31 | 4 | 7 |
| Hazardous bend readings out of 31 | 1 | 1 |
| Exposed worker samples on the street | 1/15 | 1/15 |
| Exposed worker samples at the bend | 1/8 | 1/7 |
| Possible eastbound / westbound starts out of 28 | 23 / 23 | 21 / 20 |

Both exposures happened at the same places and ticks. At full power
the tile just east of the fan line became hazardous three extra times.
The wind carried diverted smoke across that tile. Lower smoke at the
intake alone would have overstated the benefit. These builders turn at
the junction, so the east and west counts describe possible starts,
not measured trips across all four tiles.

### December 20 · Two plumes on an automated shaft

On .128 a Large Power Wheel supplied 315 HP to a 500 HP Numbercruncher
and a 50 HP Smoke Fan. Builders were bringing four logs to the dam when
the game saved. The Air Quality Sensor beside the bend stayed connected
across reload. We replayed two grade-five plumes from that checkpoint,
including a control with the wire removed. Wind and supply matched on
all 31 samples.

| Fan control | Powered samples | Hazardous street samples | Hazardous bend samples |
| --- | ---: | ---: | ---: |
| Continuous | 31 | 5 | 1 |
| Smoke density ≥ 3 | 14 | 7 | 1 |
| Smoke contamination ≥ 1 | 17 | 5 | 1 |

At sample 21 the sensor read density two. The default circuit switched
off while the junction was hazardous. The contamination circuit read
five and stayed on. With that setting, the street and bend hazards and
both smoke totals matched continuous power sample for sample. Shaft
demand fell from 550 to 500 HP on 14 readings. A contamination-only
trigger would miss clean smoke.

All three branches delivered ten logs with zero exposed readings among
15 street and 12 bend observations. The comparison measures power demand
and street conditions. It cannot establish an injury reduction.

### December 20 · Calling a tower operator back

Two grade-five plumes crossed the same six-tile Folktails street on
Mac Experimental .128. An Air Quality Sensor beside the street read
contamination of at least one on steps 2–11 and 14–25 in both runs.
We connected its output to the Misting Tower in one run. The other
tower stayed staffed. The same builders’ order started with two logs
in transit and received twelve logs in both runs.

| Over 32 steps | Kept staffed | Switched by sensor |
| --- | ---: | ---: |
| Water spent | 2 | 0 |
| Sum of head-height smoke readings | 143 | 210 |
| Street readings with a hazardous tile | 14 | 18 |
| Exposed beaver samples on the street | 10/37 | 18/42 |
| Initial → final ash | 2 → 18 | 2 → 6 |

The wired tower had an operator inside and ready only at steps 10 and
11. The first plume had already cleared the street. The signal dropped
at step 12, and no operator was ready during the second plume.
The staffed tower sprayed on steps 2 and 6. Its ash piles were full
before the second plume, so keeping a worker at the tower still left a
need for gathering. The denominators differ because beavers moved
differently. These are observations of exposure, not injury counts.

We repeated the [two-plume comparison](../../scripts/qa/season/README.md#folktails-misting-tower)
on Mac Experimental .161. Both columns matched, including the street
sample counts. The traffic observer also checked all 20 residents over
36 steps, including the four before the plumes. It compared each arrival
tile against the preceding field, even when a beaver moved several tiles.

The staffed run had five moves from clear ground into existing contaminated
smoke, all during deliveries. The sensor run had six during deliveries
and one while walking inside to wait at work. At tick 16366 the latter
worker reached (27, 27, 3) from clear ground. Both the tile and the end
of the path were already smoky at the previous reading. This happened
with ordinary native movement, independently of the [private water
return experiment](../reference/carry-emergency-prototype.md#thirst-while-waiting-for-the-road-to-reopen).
These samples cannot establish whether a safer route existed.

### December 21 · A safe departure for the tower

The operator called back by the Air Quality Sensor was the worker
walking into existing smoke at tick 16366 in the [two-plume trial](#december-20--calling-a-tower-operator-back).
We replayed that settlement with the Mac .161 package and a candidate
that checks the route before the walk to work. The starting save, game
build, signal timings, smoke doses and wind matched.

On .161 the operator crossed contaminated smoke on the way in and again
after reassignment. The candidate waited through step 9 and started the
walk at 10. The signal dropped at 12 before the operator arrived. We
observed no exposure for that worker. Neither tower sprayed. Builders
delivered twelve logs in each trial and other workers still crossed smoke.

In a separate [recall trial](../../scripts/qa/season/README.md#folktails-misting-tower)
we kept the job open after step 1 and delayed the second plume to step 20.
The panel warned of a blocked route on step 2. The same operator then
walked through seven clear samples, reached the tower at 17 and sprayed
at 22. One water was spent. The warning cleared before arrival.

The check ends at departure. In a disposable copy with low starting
thirst, the waiting operator left for a drink when thirst became critical
at step 8 and recovered by 12. The walk to work began on a clear road at
14. New smoke caught the operator on steps 21 and 22 before arrival at 23.
A safe departure cannot guarantee the entire trip stays clear.

### December 20 · Clearing fallout between plumes

On Mac Experimental .129 we reloaded the staffed tower after the two
plumes above. The six paths held 18 contaminated ash, the maximum.
Both copies had one water in the tower, a district reserve of 40 and
one gatherer carrying ash. We paused the three Gatherer Flags in one
copy and left the other running with no priority selected.

After 60 fire steps the working flags had gained 11 ash. Six units
came off the road, leaving two clear paths. In the paused colony the
interrupted gatherer returned one ash to the District Center. Both
colonies still accounted for all 41 units across the map, flags,
district and workers.

We added four bands of grade-five smoke above each path. At step 62
both streets had a total head-height reading of 12. At step 63 the
tower over the cleared paths spent its last water and the reading fell
to 3. The tower over full piles kept its water and the reading fell
to 5. Both streets cleared by step 64. The staffed flags made room for
another spray, with a small benefit during this short plume.

### December 20 · Restocking during a warehouse fire

On Mac Experimental .131 the day 452 paper warehouse trial started with
a dry basin and 1,159 water in tanks. Two volunteers took four buckets
from tanks, threw three and returned one. The fire peaked at 171 burning
cells. At dawn three were still burning.

Reloading matched the full fire state, native stock and mod components.
The last fueled flame was at step 16. All 104 damaged buildings and stockpiles
retained their 280 damage points through the next dawn.

We checked the archived .131 fields against the Mac .149 route rules at
the 547 path tiles present across both days’ save checkpoints. Heat still
blocked ten of those tiles after the last fueled flame. The last unsafe
path reading was at step 21 after reload. These are tile checks. We
didn’t track a crew on those paths.

During the fire, smoke at head height alone made seven path tiles unsafe
across 17 tile readings. At step 74 of the first day, the Smoke view
calculation for one column gave 0 at path level and 5 with the cutaway
one level higher, assuming unobstructed visibility.

For those 17 readings we evaluated the Air Quality Sensor at a fixed
offset from each path tile (two tiles along the positive Y axis).
At path level all 17 met the default density threshold. Two levels
lower, 15 did. We used recorded fields without placing a sensor or
running a fan.

Counting occupied cells understates gathering when a pile holds several
units. Over 461 steps the district went from 842 ash cells holding 1,647
units to 825 holding 1,615. Seventeen cells cleared. Two Gatherer Flags
each gained 16 fertile ash, accounting for the 32 units removed. The
factory and recovery reports now give both counts.

### December 20 · From the damaged warehouse to the carrot field

Continuing the same .131 settlement, the recovery panel named the
Vertical Power Shaft resting on a damaged support. Rechecking left
the stack intact. On another span builders used one gear from the
damaged warehouse, two logs and two planks. Both connections came
back at step 42 and survived reload. The ash on top fell onto two
units below, leaving three in the lower cell. At reconnection the
ground held 1,611 units, the two flags held 34 and gatherers carried
two. By dawn the flags held 20 each.

On day 455 a farmer took one unit from a full flag and treated a
growing carrot. A gatherer replaced the unit. Neither flag raised
“Nothing to do in range” during the observed withdrawal, refill or
off hours. Across the marked plot, untreated control and mid-trip
reload, the ground, flags, satchel and carried goods accounted for
all 1,647 units at each checkpoint.

The carrot grew 25.81 percentage points with ash and 25.00 without.
Reloading with the satchel full preserved the job, inventory and
Wildfire clock. The native clock reopened at tick 4 of the day
instead of 5. In both runs the farmer applied the dose 16 native
ticks after pickup at fire step 1,184 with identical ash fields.
The extra tick before dawn brought growth to 25.84 percentage points
in the reload. This measures one plant over one day.

### December 21 · Rebuilding the Herbalist and Grease Factory

On Mac Experimental we paused each workshop, dried one floor tile
and ignited it on a disposable copy. A pending pickup kept the
Herbalist’s rebuild button disabled until the last bar of soap left.
Both workshops were empty by the time the orders went through.
The [paused comparisons](../../scripts/qa/season/rebuild.py) found a
new, unpaid site in the same orientation. Only the old building’s
damage retired. The recipe, pause, staffing and hauling settings
survived, including brigade duty at the Herbalist.

We reloaded both orders, resumed construction at very high priority
and placed the full cost of each in nearby rubble. The Herbalist took
10 planks and 20 gears. Builders finished it with Soap selected after
135 fire steps.

At the Grease Factory the site held 30 gears and 9 metal blocks after
700 steps. The rubble still held 10 metal blocks and 20 treated planks.
After reloading, we set two empty piles to accept metal blocks and
treated planks. We added no materials. Builders finished 326 steps
later with 30 gears, 10 metal blocks and 20 treated planks paid.
The rubble was gone and Firefighting foam was still selected. These
checks ended at completion, before either workshop made a new batch.

### December 20 · Following a selected ash deposit

On Mac Experimental .130, selecting adjacent deposits while paused
showed different counts and timers. Holding either selection kept the
same count and time. We found no decay while paused in this replay.
The shader blended the contamination of neighboring cells, so weakly
contaminated ash could look fertile.

With the candidate, we checked the same ground in daylight and at
night. The cursor lit up loose ash. Clicking a fertile pile and then
a contaminated pile moved the highlight with the panel. The selected
tile stayed lit when the cursor moved over the panel. Lowering the
cutaway below the deposit cleared both. A dead birch still took click
priority over ash at its roots.

In a separate Iron Teeth settlement, the flag locator reached both
nearby tiles. The gatherer moved three of 41 units into storage by dawn.
Reloading after the first pickup restored the worker's cargo and reserved
space, then delivered one unit without a second withdrawal.

### December 20 · Smoke management placement warnings

On Mac Experimental we moved the same native building preview from a
working position to an ineffective one and back. The Smoke Fan warned
when pointed at a two-block-high fan on the next tile. The Misting Tower
warned one level above its street. Both messages cleared on return.
These checks read Timberborn’s preview validator, independently of
other placement restrictions and the final tooltip layout.

The finished fan reached five air cells at 50 HP, with four path tiles
in the outline. The tower still covered six paths. Its operator waited
at a reserve of 200, fetched four water when permitted and spent one
on a spray with the reserve at 40.

On .137 the same tower preview rotated through four orientations at a
fixed doorway. Each strip covered six tiles along the front, including
the doorway. The fan rotated in place over a single frame. Its outlet
reached five tiles, disappeared against the wheel, then reached three
and four tiles on the remaining turns. Deselecting cleared the arrow.

We checked the actual Water and Power menus at 1920 × 1080. The revised
tower kept the spray and droplet visible beside the lock. Both tower
trials used one water for the spray. The wind differed between runs,
so the fallout quantities cannot be compared.

### December 20 · Empty warehouse beside a full flag

In the [Iron Teeth grove](../../scripts/qa/season/README.md), an empty
Medium Warehouse accepted fertile ash. The Gatherer Flag prioritized
fertile ash but held 20 contaminated ash. On both Mac playtests .130
and .133 all 41 loose units remained after 55 fire steps.

Changing just the warehouse filter to contaminated ash let the haulers
clear the flag. At step 111 the warehouse held all 20 contaminated
units. The flag held one fertile ash and the ground held 40. This
reproduces the inventory mismatch in [#96](https://github.com/Ustice/Timberborn-Wildfire/issues/96)
in a separate settlement with available haulers.

### December 21 · Changing ash priority during a delivery

On Mac .164 we continued from the full flag above and set the empty
warehouse to accept contaminated ash. Haulers moved 14 units. While
the gatherer was bringing back one fertile ash, we changed the flag’s
priority to contaminated ash and saved. The flag still held six
contaminated ash and had one space reserved for the fertile ash.

| After the switch | Continued | Reloaded |
| --- | ---: | ---: |
| Fire steps until the gatherer deposited the fertile ash | 16 | 20 |
| Fire steps until the warehouse held all 20 contaminated ash | 27 | 31 |
| Fertile ash left on the ground | 40 | 40 |

The gatherer took a different route after loading. Both trips ended
at the original flag with one fertile ash delivered, no outstanding
reservation and the new priority still selected. The panel reported
no loose contaminated ash in range. We saw no idle warning during
either return.

### December 21 · Gathering ash between berry harvests

We replayed the same full Iron Teeth flag on two copies of the
settlement above. We set the flag to **Berries** and opened the empty
warehouse to contaminated ash. We left the bushes, workers and loose
ash alone. Both runs moved all 20 contaminated ash to the warehouse
and produced three berries at the flag over 158 fire steps.

On Mac Experimental .166 the worker went inside to wait before ever
checking for ash. All 41 units of fertile ash remained on the map.
With the fix, the worker checked for plants first, left for ash on
step 28 and picked up one unit at step 45. The flag had it by step 61.
The worker then gathered berries with the same priority selected.

We reloaded the return trip from step 45. The flag received one unit
20 steps later. Both the continued and reloaded saves kept **Berries**
selected, with 40 fertile ash on the map, one at the flag and no open
ash delivery. Neither run showed the idle warning. The
[priority test](../../tests/Wildfire.Timberborn.Tests/NativeAshGathererAdmissionTests.cs)
also switches between berries and each ash grade on both factions’ flags.

### December 21 · Picking ash at the edge of the field

On a Mac Experimental development build, we repeated the Iron Teeth
trip above and saved when the gatherer reached a patch with one unit
of fertile ash. At normal speed, the adult played the same work
animation as a berry picker for about three seconds. The carrying
animation took over on the walk back.

When we reloaded the save, the work animation was active before the
first fire step. Both trips cleared the patch and delivered one unit
to the flag. The six contaminated ash already there stayed put. In
a third run we paused the flag during pickup. The gatherer stopped
picking and walked away empty-handed. The unit remained on the ground.

In a separate copy the flag started with 18 fertile ash, two
contaminated ash and three berries. We set a Medium Warehouse to
empty. Its 57 units of kohlrabi were gone by step 13. We then set
it to accept contaminated ash. Both units arrived by step 26.
The flag kept its 18 fertile ash and produced three more berries.
All 40 units of fertile ash on the map remained on the ground
through step 190. The flag reported none loose in range.

### December 20 · Blocked smoke control after construction

We built a staffed Misting Tower beside six paths on platforms over a
trench. There was nowhere for ash to land. The reserve was zero and
public water was available. On Mac Experimental 0.1.0.134 the operator
reserved four water on the seventh fire step. The candidate showed a
warning on the selected tower and kept all four water available for the
district through 15 readings with the operator inside.

We then replaced the platform under one path with ground. The warning
cleared and the operator filled the tank to four. The other five tiles
stayed outside the spray area.

In a separate Iron Teeth settlement a Smoke Fan drew 50 HP while another
fan blocked the outlet. It showed a warning and no arrow. Replacing the
obstruction with a path cleared the warning and restored the arrow five
tiles away. Both buildings stayed selected through their respective
repairs. Neither test relied on toggling the building or reloading.

### December 20 · Running the Misting Tower dry

The [street replay](../../scripts/qa/season/README.md#folktails-misting-tower)
on Mac Experimental .136 started with three water left from an earlier
spray. We heated open air at one end of the road three times, six fire
steps apart. Both copies had the same weather and the same fire in the
grove. Heating the whole road continuously in an earlier trial left the
tower without an operator. We kept these pulses away from the entrance.

| First 18 fire steps | Reserve 200 | Reserve 40 |
| --- | ---: | ---: |
| Water spent | 0 | 3 |
| Peak heat out of 15 | 6 | 6 |
| Steps with heat of at least 4 somewhere on the strip | 6 | 3 |
| Sum of heat readings | 120 | 103 |
| Sum of wetness readings | 268 | 441 |

The sums include all six tiles at foot and head height on each update.
The tower shortened the hot periods. Both copies still reached the
same peak before a spray could respond.

The empty tower’s operator reserved four water and went to fetch them.
We raised the reserve to 200 after pickup and saved. The same operator
delivered four water after eight more fire steps without reloading and
nine after reloading. Each tank stayed full through another heat pulse.
Returning the reserve to 40 let the next pulse trigger one spray. Both
saves ended with three water and two spray steps remaining.

### December 20 · The last unit of ash

In Mac playtest .137, we advanced the ages of three single units on a
copy of the day 221 farm. Loose fertile ash, a farmer’s applied dose
and a contaminated pile were all due to expire at dawn. We left
Timberborn’s soil contamination levels untouched. We ran through dawn
and also reloaded a save with all three removals pending.

Both clean tiles lost their +3.3% growth bonus on the first fire step
after removal. The field order survived. A farmer applied a fresh unit
by step 90 in both runs. Neither loose pile returned.

| Fire steps after the dawn order | 0 | 1 | 5 | 30 | 90 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Soil contamination under the pile | 0.744 | 0.738 | 0.696 | 0.444 | 0 |

The readings agreed to within 0.000001 after reload. The soil took
time to clear after the pile disappeared. Recovery time can vary with
conditions and other pollution sources.

#### December 22 · Ash in transit at dawn

We ran the same day 221 save twice on Mac .195. By step 90 the farmers
had treated four plots in one run and three in the other. The second
settlement still had one unit at a Gatherer Flag. Both runs started
with 41 units, lost three at dawn and kept 38. The soil readings matched
at all five checkpoints.

The revised soil adapter loaded the second run’s pending removals and
applied them once. The saved native soil levels and candidates matched
the December 20 reload at every checkpoint. The marked plot received
a fresh dose by step 90. The replay now checks the settlement’s total
even when the farmers choose different jobs. Removing or duplicating
a unit in a copy of the step 30 satchel failed that check.

### December 20 · A warehouse fire beside a Smoke Fan

In .137 we placed an empty Small Warehouse two tiles upwind of an Iron
Teeth fan and started one dry fire while builders carried logs to a dam.
The fire produced all the smoke. We compared the same 31 fire steps
with the fan paused and powered. Wind, fuel, flame, heat, water and
smoke at the source matched throughout.

| Reading | Paused | Powered |
| --- | ---: | ---: |
| Sum of smoke readings at the first two fan cells | 30 | 25 |
| Tile readings where smoke was the main hazard | 6 | 5 |
| Tile readings where heat or flame was the main hazard | 10 | 10 |
| Steps with a hazardous street tile | 12 | 12 |
| Exposed beaver observations on the street | 4 of 16 | 4 of 15 |
| Exposed beaver observations at the bend | 0 of 8 | 0 of 8 |
| Logs delivered | 10 | 10 |

The fan moved some smoke, but this placement gave no measurable
improvement in deliveries or worker exposure. Three beavers accounted
for the four exposed observations in each run. Builders turned at the
crossing, so this route did not test full eastbound or westbound trips.

### December 20 · Shifting the fan one tile toward the fire

We repeated the warehouse fire in .137 with a second fan on the same
shaft, one tile closer to the warehouse. The original fan stayed paused
in both copies. The new fan reached three tiles, ending above the
discharge before the tank. The powered run drew 50 HP.

The closer fan gave no measurable benefit at this site. With or without
power the sum of smoke readings at its first two tiles was 28. The road
was hazardous on 12 of 31 steps. Builders delivered ten logs in each
run. There were four exposed street observations out of 15 with the fan
paused and four out of 17 with it powered. No exposure occurred at the
bend in either run. The short outlet and the strong crosswind limit
what this comparison tells us about siting a fan on an open street.

### December 20 · Ash runoff above an underground river

In a copy of the .137 Iron Teeth district, we placed ash in three
flooded cells while the pumps and builders kept working. All three
were on level 14, above water on level 2. The game removed two
contaminated units, one fertile unit and three contaminated units
on consecutive fire steps.

The first pool received 0.04 units of contamination. The fertile ash
added none. The separate pool received 0.06. Pollution spread to the
neighboring cell in the first pool and the river below stayed clear.
We saved after the first dose and reloaded. Both runs finished at
the same step with each deposit removed once and the same quantities
in the pools to within 0.00001. The first dose triggered one warning.
Reloading and the second dose produced no duplicate warning.

### December 20 · A Fire Bell and a Misting Tower on the same hill

In the [hillside trial](../../scripts/qa/season/README.md#a-tower-and-a-fire-bell-on-the-same-hill)
a dead pine caught fire as the operator stocked the new tower. Three
volunteers were already fetching water when we saved. We loaded the same
alarm twice on Mac Experimental .138 with identical wind for 80 fire steps.
The tower covered six path tiles. The Fire Bell could draw on stored water.

| District reserve at the tower | Sprays | Smoke | Heat | Peak ash | Bucket throws |
| --- | ---: | ---: | ---: | ---: | ---: |
| 200 | 0 | 66 | 1,126 | 2 | 5 |
| 0 | 8 | 58 | 1,034 | 4 | 5 |

Smoke and heat sum the readings at ground and head height along the path.
The tower spent its four water, went unattended for 26 steps and sprayed
again on the very step its operator delivered four more. The first pine
burned for 47 of the 80 readings in both runs. This comparison shows
a cooler, clearer path. It gives no evidence of a shorter fire.

Every bucket came from shore. With the tower spraying, volunteers filled
15 buckets, threw five, returned six unused and still carried four at the
last save. With the tower holding water, they filled 13, threw five,
returned four and carried four.

In a third copy we contaminated the clean water columns before reload,
closing every bank while the first volunteers were on their way. The
crew switched to tanks. They filled six buckets, threw five and still
carried one. Every withdrawal left at least 15 of the tank's 30 units
unreserved. One reached that limit exactly. The operator still refilled
the tower and made eight sprays. We checked individual stock changes
because drinking and hauling continued during the alarm.

We also reloaded the spray run with all four tanks full and withdrew
brigade permission at every workplace. Four beavers had unused water.
The tower operator collected four units from a tank. Two beavers put
their buckets into the space that opened up. The other two returned
theirs to the Fire Bell. All four deposits completed within 41 fire
steps. No volunteer drew another bucket or threw one after recall.

The longer `route-tank` replay on December 23 started from the same
contaminated hillside save on Mac .204 and .257. In both runs the tower
sprayed four times, the operator left on step 105 and delivered four
water on step 131. Volunteers threw seven tank buckets and carried none
at the last save. On .204 they drew nine and returned two. On .257
they drew eight and returned one. Both settlements ended with 110 water
in inventories. Four units at the pumps in .204 were in tanks in .257.
The dispatch records matched for all 160 steps, while nine hillside
readings differed.

### December 20 · Four unused buckets and three places at the bell

We replayed both hillside saves on Mac .142. Each had four volunteers
carrying shore water, four full tanks and an empty Fire Bell. We withdrew
brigade permission at all 13 workplaces. In the spray run the operator
already had four water reserved for the Misting Tower. Once the operator
collected them, two volunteers returned water to that tank and two to
the bell.

With the tower holding its reserve of 200, three volunteers filled the
bell by step 35. After 80 steps the bell and tanks were full. The fourth
beaver still had one water and a return assignment. We saved and reloaded
with volunteer duty still off. The settlement used water as usual. The
same beaver set out at step 125 after reload and deposited one water at
a tank at step 131. Its stock rose from 27 to 28. No one filled or threw
another bucket in either branch.

The [hillside check](../../scripts/qa/season/README.md#folktails-misting-tower)
now records the bell and tanks together. In the reserve run a tank
received an unrelated refill just after a deposit at the bell.
The older check saw the events in separate lists and counted that bucket
twice. We verified all four deposits in each branch against the combined
record and checked the stored goods and return assignments in the saves.

### December 20 · A Smoke Fan on a Warden route

We tried two layouts in an Iron Teeth settlement on Mac Experimental
.138. Each pair started from its own save with a staffed Large Power
Wheel, a Warden and five water. We paused only the fan for each control.
Power reached 50 HP during both active responses.

We set light wind, ignited an oak and added four pulses of contaminated
smoke to the same street tile, four fire steps apart. Each pulse added
four density bands at contamination 5. The Warden chose the route and
spent one water on the oak in every run.

| Fan | Contaminated readings on the target tile | One tile farther along the airflow | Spray step | First idle step after spray |
| --- | ---: | ---: | ---: | ---: |
| Along the street, paused | 12 | 0 | 9 | 15 |
| Along the street, powered | 4 | 4 | 10 | 16 |
| Across the street, paused | 12 | 0 | 9 | 14 |
| Across the street, powered | 4 | 4 | 12 | 18 |

Each column of smoke counts covers 48 readings. Step zero is when the
observer requested ignition. Compare each powered run with its own
control. Buildings and starting times differ between the layouts.

**Open ground can be a return route.** The crosswise fan blew smoke
off the street onto the Warden's shortcut. We repeated that run and
checked movement every game tick. The Warden reached the outlet while
it was clear. The air changed at the same position on the next fire
update. The Warden reached clear air on the next movement tick. The
along-street run showed one unsafe route reading before the spray and
no hazardous readings at the Warden's position.

Both fans cleared the target tile faster. Neither shortened the
response in these trials. Check the outlet and the return trip when
choosing a location.

### December 20 · One water before the wheel stops

We reloaded the crosswise fan setup twice with just one unit of water at
the station. One copy also received one foam cartridge. The fan pushed
the same four pulses of contaminated smoke off the crossing. We lit a
second oak six fire steps after the first. Both Wardens loaded at step 3
and put out the first oak at 11.

With foam the Warden kept the water and sprayed the second oak at 13.
It finished the trial with all 15 fuel. With plain water the Warden
returned to fetch supplies. At step 23 the station was back up to five
water and the wheel stopped powering the fan. The second oak was still
burning at the last reading, step 47, with 11 fuel left.

This shows how one cartridge can save a return trip near closing time.
Both runs lost fan power after the first response. The trial cannot
isolate the effect of that power loss on the second oak.

### December 21 · When smoke cuts off the nearest tank

We repeated the one-water trial above without foam. We ran two copies
per build, both with the same fan pulses. On one copy we added three
pulses of contaminated smoke across the short route to the tank, at
steps 15, 18 and 21. We checked which source the Warden reserved and
the paths between samples. Looking only at the beaver’s position at
the end of each step missed the crossing.

| Build and road | Source tile | Unsafe crossings on refill | Five water delivered at step |
| --- | --- | ---: | ---: |
| Mac .154, clear | 66, 61 | 0 | 20 |
| Mac .154, smoky | 66, 61 | 2 | 20 |
| Local candidate, clear | 66, 61 | 0 | 20 |
| Local candidate, smoky | 65, 61 | 0 | 22 |

The Warden selected a source at step 16 in all four trials. The longer
route avoided the plume in both directions. All four Wardens sprayed at
step 11, and the second oak still burned at step 47. We saw no injury
to the Warden on the short route. This comparison covers the choice
before a water pickup. It leaves open what happens if smoke shifts
during delivery or a district hauler collects foam.

### December 20 · When the fan itself gets hot

We loaded two copies of the same Iron Teeth street in Mac .139. The
crosswise fan had a two-tile air stream and a staffed wheel. We paused
the Warden station in both copies. Wind strength stayed at 8%. We put
seven units of smoke with contamination level five at the inlet after
steps 1 and 10. After steps 1 through 4 we set heat to 15 at the base
of each fan. In one copy we also forced burning level seven there.

| Observation | Heat alone | Heat and forced flames |
| --- | --- | --- |
| Heat after simulation, steps 2–5 | 1, 1, 2, 2 | 5, 5, 5, 5 |
| Fan input at step 4 | Full | 0 HP with 237 HP available |
| Outlet smoke, steps 2–5 | 0, 1, 2, 1 | 0, 0, 0, 0 |
| Outlet smoke after cooling, steps 11–14 | 0, 1, 2, 1 | 0, 1, 2, 1 |

The closed fan kept its outlet arrow. Its panel showed **Closed: unsafe
fire heat**. The fan stopped consuming power for all four hot readings,
then resumed at step 6 without a change to the player’s pause setting.
The panel showed 50/50 HP at step 11. Smoke at the outlet retained its
contamination level in both runs.

This tests shutdown and recovery under imposed heat. The forced flames
did not sustain themselves. The finished fan had zero body fuel, even
though it cost eight logs, six planks and four gears. The current fuel
catalog also gives the Fire Bell, Misting Tower and Warden Station no
body fuel. Inventory contents are evaluated separately. These trials
do not establish how often a nearby fire will close the fan.

### December 20 · Reading ash on a working path

We replayed the six-tile Misting Tower street from a save with full
piles. In Mac .139 selecting a path opened its usual controls, with
no way to see the three units of contaminated ash on that tile.

With the change we left the same path selected. Its goods row showed
three units, disappeared when a gatherer cleared the tile and returned
with two units after the next spray. The [sweep replay](../../scripts/qa/season/README.md#folktails-misting-tower)
checks for an icon and compares the good name and count with the field.
The ordinary ash panel still showed the deposit and decay time when opened separately.

Both runs started with 18 units on the road. Gathering reduced that
to 12 and the next spray brought it back to 16. The three flags gained
11 units in the cleanup period including pickups outside the street.
The tower spent its last water at sample 63 in both runs.

### December 20 · A paid spray at closing time

In Mac .140 we loaded a Folktails street with three water left in the
Misting Tower and two fire steps left on its last spray. We shortened
working hours on the copy. We sent contaminated smoke across the same
six paths immediately, again after the droplets expired, and once the
operator returned. The [shift replays](../../scripts/qa/season/README.md#folktails-misting-tower)
use the same smoke dose each time within a run.

| Smoke added per cell | With droplets, off duty | After expiry, off duty | Operator back inside |
| --- | ---: | ---: | ---: |
| 3 | 12 | 18 | 8 |
| 4 | 36 | 36 | 26 |

Each total sums smoke at head height over the six paths for five fire
steps after a pulse. The lighter plume left two bands above each path.
The last step of saved mist cleared all six tiles and increased loose
ash from four to ten. The next plume lingered one step longer.

The heavier plume caused natural fallout on all six tiles during the
last opportunity for the droplets to settle smoke. The mist could not
add ash there. A repeat gave the same readings throughout.

We restored normal hours at sample 12. The operator was back at 19 or
20 and spent one water on a fresh spray at 22 in every run. No water
left the tank during the break. The third plume reached a street with
different ash and wetness, so the last column measures recovery in
play. It cannot isolate the effect of staffing.

On December 25 we repeated the lighter pulse on Mac .266 using the same
paid save. All 27 street readings and the dispatch clock matched .140.
Away from the six paths, a carrot had been replanted and one unit of
contaminated ash was in a Gatherer Flag instead of on a path. Both runs
accounted for 78 units of ash at the end.

We also reloaded the .135 paid save with one band of contaminated smoke
above each of four paths. Those four paths were unsafe on load and clear
after one step. The spray expired after two steps with three water still
in the tank. All 82,500 packed cells and transport words matched the .135
closing save.

### December 20 · Ash under dead oaks

On Mac .140 a dead oak stump showed “Fertilized · +3.3% growth” for
one unit of loose fertile ash. A living kohlrabi showed the same line.
The [stumps replay](../../scripts/qa/season/README.md#find-and-collect-ash-at-the-gatherer-flag)
now switches between them and a second stump while paused.

The first stump showed one fertile ash with its goods icon. The second
showed its six logs and no ash. The kohlrabi kept the growth bonus.
Removing three stumps left every ash amount and contamination level
unchanged in both runs. By dawn the flag had taken three of the 41
units on the ground and produced three berries.

### December 20 · Smoke coverage during construction and flooding

On day 216 with Mac .142, two stacked levees cut off a selected Smoke
Fan. Its arrow vanished, but all four road tiles stayed highlighted.
Forcing a redraw cleared the tiles. Replacing the levees with the path
brought back the arrow alone. With a second fan alongside, selecting
either one highlighted all seven tiles.

The corrected build showed four tiles, then none, then four again without
reselection or a forced redraw. Switching between the two fans showed
four, three and four tiles. The fifth air cell of the original fan was
over water and still had an outlet arrow.

On the day 80 Folktails street, adding 2.9 units of clean water to the
path flooded one spray tile and then the rest. Mac .142 kept all six
tiles highlighted. With the fix, Timberborn’s highlighted tiles matched
the selected Misting Tower’s six, five and finally zero dry tiles.

### December 20 · Two towers on one road

On day 80 we built a second Folktails Misting Tower two tiles west of
the first. The strips shared four path tiles. Both operators were inside
after the new operator fetched four water. Together the towers had
seven water and each had a district reserve of 40.

We reloaded the same save twice. We added contaminated smoke at the
east end of the street, then over the shared tiles two fire steps later.
We repeated the pair seven steps after the first pulse. The road stayed
cool. In Mac .143 the west tower spent water at step 4 even though
droplets from the east tower could still settle all the shared smoke.

| Trial | Water spent | Water left, west / east | Contaminated ash on path | At flags |
| --- | ---: | ---: | ---: | ---: |
| Mac .143 | 3 | 3 / 1 | 10 | 2 |
| Existing mist gets first chance at smoke | 2 | 4 / 1 | 10 | 2 |
| Same fix, loaded .143 during the first spray | 2 | 4 / 1 | 9 | 3 |

All 14 head-height smoke readings agreed across the eight tiles in
the first two runs. The final air and ash fields matched across all
82,500 cells. Three cells retained more wetness after the extra spray.

The third run loaded the .143 save at step 2 with the next smoke pulse
already queued. It matched the remaining 12 smoke readings. The only
difference in the final transport field from the uninterrupted fix was
one less ash at the east end. The flags held one more. All runs also
had two loose units off the road.

[Coordinator tests](../../tests/Wildfire.Core.Tests/FireSimStepCoordinatorMistTests.cs)
cover both offer orders, a second tower that can cool a hot tile and a
pending edit that blocks cooling. A fresh spray takes priority for heat
because lingering droplets can only settle smoke.

#### December 21 · A plume on the edge of the overlap

We replayed the step 8 reading from the second run above through
the Mac .149 simulation code. One tile with two bands of smoke was
shared. The next tile, also at two bands, was in reach of the east
tower alone. The original tower order used one water, matching the
game recording.
Swapping the two building identities in the replay used two water
to settle the same four bands. With the fix the east tower alone
handled both tiles in either order.

We also tried [every nonempty set of smoky tiles](../../tests/Wildfire.Core.Tests/FireSimStepCoordinatorMistTests.cs)
on the same eight-tile road, with two bands on each affected tile.
For each order, .149 used a second spray unnecessarily in 45 of 255
cases. The revised towers used two water only when smoke reached both
unshared ends of the road. Each test starts with both towers ready.
These are single-step water and fallout checks before wind and decay.
One spray also wets less ground than two.

We then moved the first plume one tile west in two copies of the
day 80 settlement on Mac Experimental 1.1.2.9. That put half the
plume in the overlap and half within reach of only the east tower.
Both operators were present throughout. The tanks started with four
water in the west and three in the east.

| Mac build | First spray | West tank at step 13 | East tank at step 13 | Water used | New ash |
| --- | --- | ---: | ---: | ---: | ---: |
| .149 | Both towers | 3 | 1 | 3 | 8 |
| .154 | East only | 4 | 1 | 2 | 8 |

The eight road tiles had matching smoke and ash readings at all 14
observations, including the start. We checked both saved tank levels
and the remaining droplets after the first spray and at the end.
This street had no heat demand. If the west end also needs cooling,
both towers may need to spray.

### December 20 · Who refills a Warden Station?

In an Iron Teeth settlement on Mac Experimental 1.1.2.9, we unpaused
a Hauling Post and let five haulers work through a shift change.
The Warden Station kept its five water at a target of five. From the
same day 217 save, we checked **Prioritized by haulers** on the station
and raised its target to 16.

| Build | Who reserved water | Water delivered | First step with 16 in stock |
| --- | --- | --- | --- |
| Mac .144 | Warden | 7 then 4 | 23 |
| Station offers native supply jobs | District hauler | 11 | 18 |

On .144 the station offered only emptying and unwanted stock jobs.
With the fix the hauler reserved exactly 11 from storage. The Warden
stayed on watch. Both runs still held 16 after 61 steps. The timing
depends on which workers are free and where they start.

We reloaded the step 2 save with the hauler's reservation and lowered
the target to one. The station still showed five in stock and 11
incoming. The delivery finished at the same point in the day. No
second order appeared. This district had no foam to deliver.

In a second settlement on Mac .146 we reloaded a delivery of four foam
twice. Pausing the Grease Factory left the delivery intact. All four
arrived ten fire steps after loading in both runs. Only the paused run
went above the station’s water target of five. A hauler emptying the
factory brought two spare water to the station. The target controls
refill requests. Timberborn can still move surplus goods there.

### December 21 · Foam on the near side of the smoke

We reloaded the day 217 Iron Teeth settlement with one Warden and five
haulers. On each copy we added a small warehouse on the station side
of the crossing and set the initial wind strength to 8%. We sent
contaminated smoke across six approaches every other fire step through
step 22. At step 4 we raised the station’s water target from five to 16
and put four foam cartridges in the warehouse.

At step 7 on Mac .155, both the Warden and a hauler had a safe round
trip to the foam. All five water sources showed blocked trips for both
workers. Neither supply had been ordered. The elevated tank’s approach
cleared briefly at step 9.

| Build | Foam reserved | Foam delivered | Water reserved | Water delivered |
| --- | ---: | ---: | ---: | ---: |
| Mac .155 | 10 | 23 | 10 | 39 |
| Local candidate | 5 | 18 | 10 | 39 |

The table shows the first observed fire step for each event. Haulers
made both deliveries. The candidate checked the foam trip when the
water trip failed. It got four cartridges five steps earlier with no
change in the arrival of the 11 water. Wind matched through step 47.
Smoke can move back onto a road after a carrier has booked the trip.

We also reloaded the candidate at step 5 with all four cartridges
reserved in the warehouse and stopped adding smoke. A hauler delivered
all four at the same simulation tick as before. Another hauler used
a different tank once the smoke dispersed. The station finished with
16 water and four cartridges.

#### Repeat with the Hauling Post paused

On December 22 we compared Mac .183 with the revised order selection.
With five haulers, both runs repeated the earlier delivery times of 18
for foam and 39 for water. Then we paused the Hauling Post before
introducing the smoke. Keep the Warden on shift. Check who holds each
reservation in the save, since the station totals alone look the same
when a hauler fetches the foam.

In both runs the Warden reserved all four cartridges at step 5. The
station retained the blocked water route during the foam trip. By step
11 the cartridges were in stock, the Warden had reserved seven water
and the obstruction had cleared. The water arrived at 36. At step 53
the station still held 12 water and four cartridges, with no outstanding
reservations. The two runs matched at all 53 observed points, including
the initial state. The observer missed step 6 while saving.

### December 21 · Crossing Smoke Fans

We replayed the same Iron Teeth save for 43 fire steps on Mac
Experimental 1.1.2.9. A two-tile draft crossed a seven-tile draft.
Both fans ran at full power throughout. Every seven steps we added
four bands of grade-five smoke at the crossing and another four
two tiles farther along the long draft. Both tiles measured three
bands before each of six gusts.

| First fan at the crossing | Gusts | Smoke left on the farther tile after one step on .146 | With the fix |
| --- | ---: | ---: | ---: |
| Short | 3 | 2 | 0 |
| Long | 3 | 0 | 0 |

Previously, when the short fan moved smoke, the long fan stopped
at the crossing. With the fix, the next tile downwind of the farther
source registered one band after every gust. The crossing still
cleared in one step in both runs, and the short outlet readings
matched. The measurements include wind and decay. They show where
smoke moved along the street, without measuring total smoke on the map.

We replayed the six pre-gust readings through the Mac .149 managed
assemblies with the two recorded fan IDs. The short outlet won three
times. Adding five idle fans with IDs earlier in the same list made it
win all six times. Five working fans on separate streets had the same
effect. The seven-step interval kept hitting the same place in the
seven-fan rotation.

With [local rotation](../../src/Wildfire.Core/AirOfferRotation.cs), each
outlet won three times in all three setups. With seven fans and the same
plume supplied for 84 consecutive steps, the split changed from 72 and
12 to 42 each. These checks compare proposed smoke transfers before
wind and decay. The extra fans were simulated offline. The
[regression tests](../../tests/Wildfire.Core.Tests/FireSimStepCoordinatorAirTests.cs)
also check two Misting Towers competing for the same smoke.

#### Seven fans in the settlement

We repeated the 43-step crossing in Timberborn on Mac Experimental
1.1.2.9, adding five unpowered Smoke Fans on distant platforms. The
same two fans ran at full power in both copies. We checked the save,
wind, smoke grade and both source readings before comparing outlets.

| Mac build | First outlet on six successive gusts | Short | Long |
| --- | --- | ---: | ---: |
| .149 | Long every time | 0 | 6 |
| .154 | Short, long, short, long, short, long | 3 | 3 |

The crossing cleared in one step each time. The farther plume still
moved down the long street on all six gusts. On .149 the favored outlet
depends on where the distant fans fall in the rotation, so it can
differ from the offline example. The live trial covers idle distant
fans. Only the offline check included distant fans moving smoke.

#### Crossing fans at quarter power

In an offline check we used the same crossing and extended the short
draft to include a second plume. We supplied three bands of grade-five
smoke at the crossing and farther down each street every step. At 25%
power both fans could move one band every second step. In Mac .152 one
fan always had first choice on those steps. The other fan got first
choice only while the rotors were still building up to a stroke.

Over 1,000 steps all 500 bands leaving the crossing moved down one
street. Rotating on complete strokes sent 250 down each street.
At 12.5% power the split went from 250 and zero to 125 each.
The checks also restored the tick and both partial strokes every 11
steps and got the same totals. These are proposed transfers before
wind and decay. Fans at different power levels still use the original
per-step order. The live trial above used full power throughout.

### December 21 · A blocked route at dawn

In an Iron Teeth settlement on Mac Experimental .147 we lit one dead
oak after the shift ended. We left the work schedule, water, wind and
smoke alone. The Warden Station had five water. The night warning
said the Warden was off duty. Both Smoke Fans had stopped.

We saved during the fire and compared the uninterrupted run with a
reload. Both fans regained full power by step 56. At step 60 the
station reported no safe approach. All five water stayed in stock.
The oak ran out of fuel at step 68. In the 12 × 14 area around the
oak, the last heat was at step 70 and the last smoke at 76 across
the four levels we watched. The saved fire and transport fields on
the entire map matched at steps 60 and 182. The uninterrupted run
dispatched step 61 between two screen samples.

On the candidate build we paused at step 60 and clicked **Show toxic
smoke · Level 16**. The gold outline marked the tile two spaces from
the oak. Its smoke density was one and contamination three. The air
directly above was clear. Neither fan passed through the blocked cell.
The outline remained visible in Smoke view, ignored clicks and cleared
after five seconds while still paused. The fire and transport fields
at this checkpoint still matched .147.

### December 21 · The walk to the Warden Station

We replayed the night save above with a second fire in a pile of
20 logs by the road. Both fans reached full power and the Warden
could get to the station safely. To test a blocked road, we then
added toxic smoke near the station entrance from steps 53 through
73. We left the Warden, work hours, navigation and water alone.

On Mac .162 the Warden declined the firefighting job at step 60.
Timberborn then sent the same worker to wait inside the station.
The road was already hazardous before the Warden stepped into the
smoke at 65. The Warden stayed exposed through 78.

With the entry check the Warden waited at the barrack. The road
cleared at 79, the Warden set out at 80 and was inside by 90.
The station kept all five water. In a shorter trial we stopped
adding smoke after step 59. The station showed **Show toxic smoke ·
Level 17** while the Warden waited. The Warden set out at 66 and
took one water at 74. The pile burned out before the Warden could
spray it. All five water were back at the station by 80.

This check covers an idle departure by the assigned worker. Other
residents still walked into the smoke on ordinary jobs and trips
for their own needs. This trial does not establish that a route
will stay clear after a worker sets out.

### December 21 · Smoke between the lodge and the Fire Bell

We continued the [hillside settlement](#december-20--four-unused-buckets-and-three-places-at-the-bell)
with the Fire Bell holding three returned buckets. We restored volunteer
permission at all 13 workplaces and switched off tank backup. We staged
toxic smoke across a bend in the road through step 11 of the next shift
and lit a dead pine at step 8. The bell entrance itself stayed clear
during the keeper’s walk.

On Mac .163 the keeper entered the smoke at step 8 on the way to wait
inside the bell. The previous field already showed toxic smoke on that
tile. With the entry check the keeper waited at the lodge. The selected
bell offered **Show toxic smoke · Level 5**. The road cleared at 16,
the keeper left at 17 and the bell was staffed at 22. Reloading at
step 7 reproduced the warning, the wait and the same arrival.

The delay cost the crew time. The first bucket hit the fire 28 steps
after ignition on .163 and 39 steps after ignition in both new runs.
Wind matched through shift step 114 and then diverged. At step 128
the new uninterrupted run had five shore pickups, four throws and
one full bucket. The reload had seven pickups, five throws and two
deposits. These runs check accounting and the keeper’s departure.
They do not establish identical later trips or fire losses.

We reloaded the uninterrupted run at step 128 with one full bucket,
a second volunteer waiting for intake credit and a third fetching
water. We withdrew all workplace permissions. With the bell full,
the loaded volunteer returned water to a tank by step 13. Its stock
rose from 27 to 28 before the next drink. Over 80 steps there were
no new bucket fills, throws or outstanding buckets at the end.

We repeated the morning on the public Mac .164 package without adding
smoke to the road. The keeper left at step 5, arrived at 10 and stayed
clear of danger. The first throw landed 28 steps after ignition. Two
District Center workers each crossed a hot tile on the way back to
work and were clear at the next reading. The keeper check only covers
the walk to the bell.

By step 128, ten shore pickups had paid for six throws, two deposits
and two buckets still in transit. One volunteer lost the target close
enough to storage to finish the return between observations. The tank
went from 26 to 27 right after that bucket emptied and to 28 after the
second. The [trip check](../../scripts/qa/season/district.py) accepts a
skipped return phase only when the target became unusable, the worker
went idle and the same trip has an immediate one-unit storage credit.

We reloaded with both buckets in transit and withdrew permission at
all 13 workplaces. The bell stayed full. Both volunteers returned
their water to the same tank, bringing it to 29 and then 30 by step
19 after reload. There were no new fills or throws in 80 steps.

### December 21 · Fetching water through a forest fire

We replayed the [day 80 hillside alarm](#december-20--a-fire-bell-and-a-misting-tower-on-the-same-hill)
for 160 fire steps at double speed with the same wind and a district
reserve of zero. We followed the same tower operator in the starting
and ending saves and sampled outdoor positions once per fire step.

| Misting Tower | First departure | First refill | Sprays | Operator samples in heat or flames |
| --- | ---: | ---: | ---: | ---: |
| Mac Experimental .148 | 42 | 68 | 8 | 12 of 52 |
| With route checks | 102 | 128 | 4 | 0 of 26 |

On .148 the operator walked through a burning tile on the way to water
and crossed hot tiles on the way back. The revised tower spent its
four water and showed **No safe route to water**. The operator waited
inside, then made one round trip and delivered four water after the
road cleared. The brigade kept working. Of 20 buckets filled at shore,
volunteers threw seven and returned 13. The tower ran dry for longer.
The first pine burned for 47 readings in both runs.

Two other beavers encountered hazards while wandering or satisfying a
need in the second replay. The check applies to starting tower refills.
It does not reroute ordinary traffic or guarantee safe passage if the
fire spreads after departure.

In a separate [reserve trial](../../scripts/qa/season/README.md#folktails-misting-tower)
the operator picked up four water on a clear route. Raising the
reserve during the trip allowed that delivery to finish. The tower
held all four through another heat pulse and spent one when we lowered
the reserve.

#### Smoke after pickup

On Mac Experimental .161 we ran the [return trip comparison](../../scripts/qa/season/README.md#folktails-misting-tower)
from a day 80 save. The operator was already carrying four water with
four spaces reserved at the empty tower. We left the district reserve
at 200. In the second run we added contaminated smoke at head height
on six road tiles for ten fire steps. The wind and starting save matched.

Both trips delivered on step 9. In the smoke trial the operator
crossed an unsafe tile on step 3. We saw no unsafe samples in the clear
trial. Both ending saves at step 40 had the same operator back at the
tower, four water in the tank, empty hands and no outstanding delivery.
The departure check cannot protect a worker from a later change on the
way home. A [separate experiment](../reference/carry-emergency-prototype.md#misting-tower-return-trip-on-mac-experimental-1129)
tested waiting with the load. That behavior remains disabled for players.

### December 21 · Sharing drinking water during a fire

On Mac Experimental .156 we replayed the same [hillside alarm](../../scripts/qa/season/README.md#a-tower-and-a-fire-bell-on-the-same-hill)
with contaminated banks, tank backup enabled and four water already in
the Misting Tower. A private observer set the tower reserve at load and
recorded unclaimed public water each fire step. We matched the starting
save, game build, player kit and wind across all 160 steps.

| Tower reserve | Steps at or below reserve | Tower water at end | Tank buckets thrown / returned | Minimum unclaimed in the source tank after pickup |
| ---: | ---: | ---: | ---: | ---: |
| 0 | 0 | 4 | 5 / 1 | 17 |
| 105 | 26 | 4 | 7 / 0 | 15 |
| 115 | 125 | 0 | 5 / 1 | 17 |

In all three runs the tower sprayed four times. The last smoke on the
six path tiles appeared at step 48. With the reserve at 115, the tower
paused at 115, resumed at 116 and sprayed at step 15. It stayed empty
once the road cleared. At 0 and 105 the operator left on step 105,
crossed clear ground at each recorded position and delivered four
water on step 131.

The [tower reserve](../firefighting.md#keeping-a-street-clear) applies to
one operator. With a reserve of 105, unclaimed district water dipped
to 99. Each brigade pickup still left at least 15 unclaimed in its
30-unit tank. All 20 living beavers had at least 59% of their thirst meter
left in each ending save. Trip timing varied, so the extra two throws
in the middle run cannot be attributed to the reserve alone.

We reloaded the empty tower with the reserve still at 115. The shift
ended at step 115 and the next one began at step 269. The operator
was back inside by step 277. Available water ranged from 98 to 112
throughout the 420 steps. The tower showed **Protecting water reserve**
and took no water. All 20 living residents from the alarm were still
alive at the next save, along with a new kit. The lowest thirst meter
was 53.7%. This covers one night with water still available.

The [offline save check](../TEST_PLAN.md#check-a-package-against-saved-fires-offline)
gave matching reports on nine distinct saves from these four runs with
the Mac .156 and Windows .138 assemblies. Both checks ran on the Mac.

### December 21 · Reading saved fires with both playtest packages

On the Mac we ran the [offline save check](../TEST_PLAN.md#check-a-package-against-saved-fires-offline)
using the managed assemblies from the Windows x64 .138 ZIP and then
the macOS .149 ZIP. Both read the same 61 private settlement saves.
These contained 44 distinct Wildfire snapshots. Each encoded exactly
as saved and kept its ash history through two restores.

The set included twelve saves with burning fuel, eight with fertilized
soil, six with pending fire changes, five with mist still in the air
and two with fractional fan power. These groups overlap. Both packages
reported identical counts for every save. The Windows .138 assemblies
also matched the Mac .138 assemblies byte for byte. Windows still needs
an in-game test of loading, rendering, worker behavior and saving.

### December 21 · Sharing a wheel during a warehouse fire

Mac Experimental .158, Iron Teeth. We reloaded one wired settlement with
four workers in a Large Power Wheel and builders carrying logs to a dam.
The wheel supplied 315 HP. A Numbercruncher demanded 500 HP, plus 50 HP
when the Smoke Fan switched on. We ignited an empty Small Warehouse two
tiles upwind. The fire produced all the smoke. No smoke was injected.

The Air Quality Sensor beside the crossing peaked at 4. Its usual
threshold of 3 switched the fan on for 22 of 31 readings. Raising it to
7 kept the fan idle. Disconnecting the input left it running continuously.
All three runs matched on the starting save, build, package, weather,
wheel supply, source burn, outlet length and final game time.

| Measurement | Continuous | Smoke ≥ 3 | Smoke ≥ 7 |
| --- | ---: | ---: | ---: |
| Readings with a 50 HP fan demand | 31 | 22 | 0 |
| Sum of smoke bands at the two nearest air cells | 46 | 46 | 51 |
| Tile readings where smoke was the main hazard | 6 | 6 | 8 |
| Tile readings where heat or fire was the main hazard | 19 | 19 | 19 |
| Steps with a hazardous street tile | 21 | 21 | 21 |
| Possible safe starts toward the wheel out of 26 | 21 | 21 | 20 |
| Possible safe starts from the wheel out of 26 | 21 | 21 | 19 |
| Numbercruncher progress in its current cycle at the end | 87.7% | 89.8% | 96.5% |

In this layout, switching on at 3 matched the continuously powered
fan on smoke while freeing part of the shaft capacity for nine readings.
Science rose from 238 to 249 in all three runs. The progress difference
had yet to yield another science point. All three groups delivered ten
logs, with one exposed street observation out of 15 and none out of 11
beyond the crossing. Safe starts assume one tile per fire step. We saw
no full eastbound or westbound crossing. This trial does not establish
that an automatic fan will protect more workers or replace a safe detour.

Replay with the [linked fan scenarios](../../scripts/qa/season/README.md#warehouse-fire-on-a-shared-wheel).

### December 21 · Reloading a powered fan during the warehouse fire

On Mac Experimental .164 we repeated the automatic run above and
saved at fire tick 576. The warehouse was burning, the sensor read 4
and the fan was on. The wheel supplied 315 of the 550 HP requested.
The fan had saved 292 thousandths of a stroke. Builders had delivered
four logs to the dam.

We let the colony run to tick 598, then loaded a copy of that save
and followed the same 22 steps. We left the sensor connected and
added no smoke or new ignition. Both runs resumed at 57.3% power.
At tick 593 the sensor dropped to 2, the fan switched off and demand
fell to 500 HP. The reading reached zero one step later.

The five air cells along the fan, the street and outlet hazards,
the sensor, wheel supply and fan credit matched at every reading.
Both saves ended with identical fire and transport fields, 898
thousandths of a stroke, ten logs delivered and 89.8% progress on
the Numbercruncher. Individual routes varied. Of 440 resident
observations after the checkpoint, 40 differed in tile or presence.

We reused that checkpoint to compare Mac .169 and the change that
creates the test controller on demand. At steps 1, 17 and 22 we read
status, readiness and an ash cell, then tried a disallowed tree
stimulus. All twelve replies matched. The controller stayed absent
throughout those checks in the new build. The fan switched off at
the same tick, all 22 air and power readings matched and both saves
had identical fire and transport fields. Tile or presence differed
in 31 of 440 resident observations. Neither run recorded an exposed
resident. This checks dispatch and diagnostics during an active fire.
It does not establish identical worker routes.

#### December 22 · Repeating the warehouse reload

The [warehouse replay](../../scripts/qa/season/README.md#warehouse-fire-on-a-shared-wheel)
now saves the burning warehouse with `pulse-fire` and checks the remaining
22 steps with `reload-fire`. The comparison passed on the original .164
archives and a new run on Mac .223. On .223 we rebuilt the sensor circuit
from the day 216 opening. The 31 street readings and the saved fire and
air fields at 576 and 598 matched the .164 control.

The .223 restart resumed at 57.3% power with 292 thousandths of a stroke
saved. The sensor switched off at 593 and the fan finished with 898.
Both branches went from four to ten logs delivered and ended at 89.8%
of a Numbercruncher cycle. Tile or presence differed in 34 of 440
resident observations after the save. Neither branch recorded a resident
in hazardous air during those 22 steps.

On December 23 the Mac .247 candidate matched all 33 dispatches and
31 street readings from .223. The sensor again switched off at 593.
After reloading step 576, all 22 remaining steps matched the uninterrupted
fan and sensor readings. Residents differed in 46 of 440 tile or hazard
readings. Neither branch recorded exposure after the save.

The [reload check](../../scripts/qa/season/fan_reload.py) now compares
the entire saved material record between branches of the same run.
The .164, .223 and .247 pairs each matched at step 598. Changing one bit
of the companion field in memory left fire and air unchanged and failed
the new check.

Rechecking those three pairs also confirmed work continued after the
checkpoint. The same dam went from four to ten logs and 0.15 to 0.525
build hours, with two logs in transit at each save. Numbercruncher
progress rose from 21.8% to 89.8% after the checkpoint. Both endings
had 249 science points, a settlement total that includes other jobs.

### December 21 · Crossing fans on different shafts

We replayed the [crossing tests](../../tests/Wildfire.Core.Tests/FireSimStepCoordinatorAirTests.cs)
with the Core library from the published Mac .158 ZIP and with the
revised turn order. Each step supplied three bands of grade-five smoke
at the intersection and farther along each street. The downstream plumes
kept the motors advancing even when one fan lost the shared tile. A third
fan ran on an unrelated street every other step. We started at tick 3
and restored the tick and both motor fractions every 11 steps.

| Shaft power A / B | Bands sent to A / B in 80 steps on .158 | Revised |
| --- | ---: | ---: |
| 25% / 12.5% | 40 / 0 | 30 / 10 |
| 12.5% / 25% | 20 / 20 | 10 / 30 |
| 24.9% / 24.9% | 0 / 39 | 20 / 19 |
| 37.5% / 37.5% | 40 / 20 | 30 / 30 |
| 75% / 75% | 80 / 40 | 60 / 60 |
| 25% / 25% | 20 / 20 | 20 / 20 |
| 12.5% / 12.5% | 10 / 10 | 10 / 10 |

At 25% and 12.5%, the faster fan had 20 strokes to itself. The two
fans now split the other 20. At 75%, the fans had been taking turns
but one always got the double stroke. We checked the receiving tile,
the matching withdrawal and both downstream plumes on every step.
Separately, with only one shared plume, a 15% fan now earns 300
thousandths of a stroke while a full-power fan moves two bands.

These are offline transfers before wind and decay. They measure which
street receives smoke under steady power. They do not measure how long
a beaver can work there.

#### A short fire can end before the motors repeat

We extended the offline crossing check to every nonzero power value
from 1 to 1,000 thousandths. Both fans started with zero credit at tick
3, at the same speed, with the same two downstream plumes as above.
The sweep excluded the third fan and ran without interruptions.

At 1,000 steps, Mac .159 split the crossing evenly at all 1,000 speeds.
At 80 steps, 464 speeds still differed by more than one band. At 18.9%
power the split had gone from 15 / 15 in .158 to 30 / 0 in .159.
The order now tracks single and double strokes separately while the
motors are in sync. The 18.9% split returned to 15 / 15. At 25.2%
it went from 40 / 0 to 20 / 20 and at 75.2% from 80 / 40 to 60 / 60.
Across the sweep the largest gap was one band after 80 steps and zero
after 1,000.

The plumes matter. With smoke only at the crossing, losing the tile can
stall a stroke and put the motors out of sync. In that separate sweep,
the largest gap in 80 steps grew from 9 bands to 11, and the largest
gap in 1,000 steps stayed at 29. Every speed with at least eight bands
transferred in 80 steps sent some down each street. A player should
still check both outlets.

## December 21 — Three towers on one road

We extended the day 80 Folktails street by one staffed Misting Tower.
All three kept a district reserve of 40. We replayed the same save on
Mac .160 and with only the coordinator changed. Each run started with
4, 4 and 3 water from west to east. We injected three pairs of smoke
puffs four fire steps apart. The first two pairs reached tiles 2 and 7
of a ten-tile street. Neither tile needed a particular tower, but only
the middle tower could reach both.

| Water spent | Mac .160 | With shared tiles considered together |
| --- | ---: | ---: |
| First pair | 2 | 1 |
| Second pair | 2 | 1 |
| Third pair | 1 | 1 |
| Total | 5 | 3 |

The third pair drifted one tile west. The western puff reached tile 1,
where the path crosses a platform. The tower needs ground beneath the
path to deposit ash. Both runs settled the eastern puff into ash while
the western one thinned away. Wind matched across 13 steps. The ten
smoke and ash readings matched at every step, including five units of
ash at the end. The saved tanks held 3, 3 and 0 water on .160 and 4, 2
and 2 in the new run. All paid droplets had expired.

[Coordinator tests](../../tests/Wildfire.Core.Tests/FireSimStepCoordinatorMistTests.cs)
cover all 255 nonempty smoke patterns on the two-tower street and
1,023 on the three-tower street, across every starting turn. These
layouts need one spray if a single strip covers the pattern and two
otherwise. The planner gives wider coverage priority on more complex
streets too, without guaranteeing the fewest sprays in every layout.

### December 21 · Restocking Showers and contamination on a dry bank

Mac Experimental 1.1.2.9, with two separate settlement replays.

- Leave the Herbalist paused and its soap output empty. Start with two bars in a warehouse, three empty Showers and a Hauling Post. Finish the post and give it two workers at high priority. On .171 the warehouse still held both bars after 870 fire steps. With native input hauling enabled at the Shower, both bars left at step 42 and arrived together at one Shower at step 45. Check the inventories before a visitor can use the soap. A delivery straight from an operating Herbalist would miss this regression.
- Start at day 453 with one unit of fertile ash on a dry bank and one in the empty channel below. A returning badtide washed away the channel pile at step 94. On .171 the bank pile stayed fertile. With the soil rule it changed grade at step 95. At tick 383 the bank still held one unit, had no liquid above it and measured 44% soil contamination. The selected row changed to Contaminated ash. A later dose of toxic smoke increased the grade without adding a unit. The bounded and unbounded implementations agreed on the transition.

The [day 453 replay](../../scripts/qa/season/README.md#badtide-soil-and-controlled-burns)
on Mac .240 reproduced both transitions at the same steps. All 141 fire
completions matched the game clock. The bank ledger kept one unit created
at tick 251 through tick 391, including the smoke exposure. The selected
goods row and hover help changed together without reselecting the pile.
Check the bank and channel separately after smoke, which can also leave
new deposits nearby.

### Workplace priority during a morning alarm

Start from the night before the hillside fire with all 13 eligible workplaces
participating. Keep the bell full and disable tank withdrawals. Use the same
road without added smoke. Sample each workplace’s ordered jobs at every fire
step through step 128 of the shift. Record the initial order and every change.
When the bell moves to the front, the other jobs must retain their relative
order. Check the full list again after each offer ends.

The Mac .172 control showed 22 temporary moves to the front. The refactored
build showed 23. Every observed move had a matching restoration. Both runs
included two moves at Gatherer Flags, where ash collection normally came
first. Both used ten shoreline fills for six throws at the same times and
tiles, two returns to a tank and two full buckets saved in transit. The last
two pickups changed workers and occurred at steps 106 and 120 instead of 104
and 117. The earlier .164 run had the same workers and water events as the
refactored build. Check the water balance and restoration of ordinary work
even when different volunteers answer the bell.

### Comparing Fire Bell recruitment

The bell surveys every half second of real time. The fire advances on game
ticks. On the morning above, Mac .176 and the recruitment refactor each
filled nine buckets in ordinary play. They threw three and seven respectively.
Every bucket was accounted for, including water returned or still in transit.
The .176 pump got a new offer on the final observation at step 128, leaving
its restoration unobserved. When checking restoration, follow outstanding
offers through their next change.

To compare recruitment decisions, a test observer ran the same survey on
both builds after each fire step through shift step 75 and on even steps
thereafter. This timing was confined to the replay. Over 158 steps and 132
surveys the builds matched on all 13 initial job lists, 16 promotions and
16 restorations. The same workers drew ten shore buckets, threw six at the
same steps and cells, returned three and saved one in transit. The district
recorded one additional ordinary tank consumption in the refactored run.
Compare the brigade's transfers separately from other district consumption.

### December 22 · Smoke overtaking a Warden

Replay the 21-resident Iron Teeth morning with two Smoke Fans. In a
development build on a disposable copy, issue
`qa-delta-stimulus toxic-beaver-exposure` at step 115 relative to the
night checkpoint. Verify that the command uses the resident’s current
position. The .181 control and refactor both selected (72, 59, 16) and
queued the same nine cells. Both Wildfire snapshots matched at dawn and
again at step 122. This forced stimulus can also start a fire.

Follow the Warden through the return. In an extended run, smoke reached the
Warden at (71.5, 62.5, 16) after arrival. The risk rose from 1 to 2 while
the Warden stood still. The next movement took the Warden back to risk 0.
At step 122 the Warden was withdrawing with the water. By step 125 the
station had all five water again. Three later trips applied water.

Check native jobs separately. After a hauling trip, smoke reached the
station while the worker switched to an idle wait. The worker stayed in
unsafe air through the end of the shift and reached clear air at step 175.
No flame was recorded at the worker in the 97 movement samples. This
remains a case to check when changing idle behavior or smoke avoidance.

#### Smoke before and after the walk to work

Use the same night save with five water in the Warden Station. Let the
Warden enter and wait. From steps 100 through 158, add clean smoke at
level 6 to the nine tiles around the station on levels 16 and 17. Leave
the fire out. Shorten the shift at 124 and restore it at 144. Repeat
without adding smoke. Check the worker’s actual building, smoke penalty
and movement alongside the warning on the station.

On Mac .182 the Warden inside the station picked up a work penalty at
104. The shift ended at 124, the Warden left at 125 and the penalty
cleared at 127. On the next shift the Warden waited outside in clear air
while the station showed **Waiting for a safe route to the station.**
The Warden entered at 172. Without smoke there was no penalty or warning
and the Warden entered at 157.

After separating idle entry from other work, the same penalty began and
cleared at the same steps. The Warden waited safely and entered at 176.
All five water stayed in the station. The saves at 116 had identical
Wildfire snapshots. The observer missed the smoke addition at 117 on
the second run. Compare the order of events after the save, since the
smoke inputs and final snapshots differed.

#### Reloading during the Warden’s smoke penalty

For the next comparison, queue the smoke for the following step from
the completed fire tick callback. Count every addition independently of
the frames used to read the panel. Save at 116 with the Warden still
inside. Reload that copy and continue the stimulus from 117 through 158.

On Mac .212 the uninterrupted run recorded all 59 additions. On reload,
the remaining 42 arrived in sequence. The Warden still had the penalty
at 117, left the station at 125 and recovered at 127 in both runs.
On the next shift the Warden waited in clear air while the station
showed the blocked approach. The worker reentered at 169 in the original
run and 174 after reload. The wind readings first differed at step 152.

The revised exposure batch matched the original Wildfire snapshot at
116, all 59 additions and all 179 fire dispatches. The penalty lasted
from 104 through 126 again. The Warden waited outside from 146 through
164 and reentered at 171. All five water remained in the station.
Off-duty wander paths, fan power and the final snapshots differed.
Other residents crossed existing smoke on trips for work and needs.
The safe approach result applies to the Warden’s return.

### December 22 · Reloading a working brigade

Repeat the [smoky walk to the bell](#december-21--smoke-between-the-lodge-and-the-fire-bell)
with test offers disabled. Compare the volunteer report with each
resident’s actual executor. Include idle workers who still hold water.
Check identity, phase, cancellation and whether Timberborn is running
the job. On Mac .184 and with the shared responder list, the report
matched all 158 samples in each run. The keeper arrived at shift step
22 in both. Trips varied. Each run accounted for every shore pickup
through a throw, a deposit or a full bucket in the save.

Load the .184 save from shift step 128 with the shared list. Leave
workplace permissions and the fire alone. Before the first fire step,
all three saved jobs were running on their original workers. Two were
fetching water and one was approaching the fire with a full bucket.
The report matched through step 50. The saved bucket and two new
pickups paid for two throws and one deposit. The next save had no
water left in buckets.

### December 22 · Fertilizer delivery across a shift change

Use the Iron Teeth four-plot replay in `scripts/qa/season/crop.ts`
with mode `plots`. Start on day 219 with one unit of fertile ash at
the flag. Follow each original kohlrabi through harvest. In the
two-day trial the four plots received ash at native ticks 20, 88,
355 and 781 from dawn. At the start of day 220 the flag was empty.
A sleeping worker had the last dose in a satchel.

After moving the order claim onto the delivery target, load that dawn
save without repainting. Save again while the loaded worker approaches
the fourth plot, then reload that copy. Check the worker, cargo, job
phase and saved destination before unpausing. In the second save the
same worker held one unit and was approaching the sole untreated plot.
Both continuations applied the dose on tick 13 of day 220, matching
the uninterrupted trial. Each ended with the four marks intact, four
treated plots, empty satchels and all 41 units of ash accounted for.

### December 22 · Choosing damage targets on a restored settlement

Use a development build on the Iron Teeth night save from the Warden
shift replay. At elapsed steps 115, 122 and 129, run `qa-delta-stimulus`
with `crop`, `storage` and `building` respectively. Select the first
kohlrabi in entity ID order for the crop. Switch back to the station
for the other commands. Each probe should prime one cell and spend
fuel on a later step.

Before and after the selector refactor, the probes chose the same
kohlrabi, large warehouse and large power wheel. All three receipts,
three fuel decreases and 97 Warden movement samples matched. Wildfire
save data matched byte for byte at steps 61 and 135. At step 145 the
farmers had replanted one kohlrabi. Timberborn gave it a different ID
in each run. Its position, growth and all other components matched.
Accounting for that ID and its position in the sorted ownership tables
explained the entire difference in the Wildfire data.

### December 22 · Planting before and after an ash delivery

The [sowing replay](../../scripts/qa/season/README.md#sowing-a-marked-field)
starts on day 221. Three of four empty kohlrabi plots received a mark.
Farmers delivered ash to two bare plots before planting. The third
was already planted when a worker delivered its dose. The fourth
was planted without ash.

On Mac .193 the first carrier picked up one dose at fire step 2830.
The seven soil and planting changes followed at steps 2838 through
2851. Replaying from the pickup save preserved the worker and target.
After separating planting priority from stock selection, the fresh
search produced the same sequence. After carrying the site through
to the executor, the pickup replay also matched all seven steps.
Field, inventory and carried ash totaled 41 at every checkpoint.
The observer sets the marks directly. This trial exercises job
selection and persistence, leaving brush input to the tool tests.

### December 22 · Two gatherers at different stages of pickup

In the [two-flag replay](../../scripts/qa/season/README.md#find-and-collect-ash-at-the-gatherer-flag)
on Mac .222, we saved the Iron Teeth settlement at step 15. One worker was
walking to a deposit and another was waiting for the simulator to confirm
pickup. Both had empty hands and a reserved space. On reload each
received exactly one unit, at steps 1 and 5. The same workers in the
uninterrupted run received them at 16 and 20.

The restart matched 16 phase changes by worker, cell and fire step
across the next 80 steps. At the last shared step the original observer
still showed a worker approaching. Finishing the tick for the save put
that worker in Harvesting at the same site as the restart. The original
ended with 37 units on the ground and four stored. The restart ran 15
steps farther and ended with 36 on the ground, four stored and one in
transit. Neither flag reported an idle warning on a trip.

In both runs a farmer planted at (67, 52, 16) while a gatherer worked
there. Both executors occupied that tile at fire ticks 1490 and 1491.
The gatherer stopped without a pickup. Both final saves had a new
growing kohlrabi with one clean unit still underneath. This differs from
[the earlier single-flag run](#harvesting-the-groves-own-ash) where the
gatherer removed the unit before planting.

### December 22 · Full Gatherer Flag and diagnostic ash counts

Use the Iron Teeth day 218 [capacity replay](../../scripts/qa/season/ash_capacity.py)
with a player package. The test fills the flag, ends and reopens the
shift, then frees one slot at step 58. A separate observer requested
QA status just before freeing that slot and again at step 105.

Through step 58 the player runtime had never built its diagnostic
survey. The first request counted four flags and 35 eligible deposits.
At step 105 the prior sample still held 35. The new request counted
34. All four flags had a deposit nearby in both samples. These are
proximity estimates. A full flag still counts.

The flag stayed full through the shift change without an idle or
empty-stock warning. One unit left the ground and refilled the slot.
The gatherer's 125 movement samples, the flag inventory, all ash
accounts and both simulation fields at six saves matched the Mac
.194 control. Unrelated residents took different routes even between
two .194 controls. This comparison only covers the gatherer and the
specified fields and inventories.

On December 23 we repeated the test with Mac .245 and the .246
candidate after moving the survey into settlement diagnostics. Both
builds produced the same counts on request, with no earlier survey.
All 125 dispatch records and gatherer movement samples matched.
At all six saves we also compared the material in each cell and its
owner. Only newly planted kohlrabi had different owner IDs. Their
locations and goods matched. Other residents again took different
routes.

On December 25, Mac .264 matched .246 on all 125 dispatches and
gatherer positions. One gatherer visited the depleted tile (70, 53, 16)
while the slot was open. Moving the loss to a different clean pile
in a copy of the field preserved the totals and passed the old check.
The traffic check rejected it because the gatherer never visited that pile.

### December 22 · A blocked approach at shift change

Two copies of the same Folktails night ran on Mac .201, one with the
revised [volunteer selection](../../src/Wildfire.Timberborn/FireBell/FireBellMobilization.Recruitment.cs).
The observer enabled all 13 workplaces, disabled tank backup and
lit a pine eight fire steps into the shift. It held smoke across the
hillside from steps 6 through 25. To compare decisions, the observer
scheduled bell surveys by fire step. This test does not measure the
normal half-second cadence.

All 134 surveys, 162 keeper readings and 83 workplace priority records
matched. The bell tried a bank route for a blocked volunteer at step 31
and advanced to the next position at step 114. Both crews filled eight
buckets at the shore, threw three, returned four and still carried one
at the final save. All 47 duty transitions matched. The saved trips
referenced the same intake positions under new entity IDs.

Two children had finished drinking in the control and were still
visiting the same tank in the second save. That accounts for the two
extra withdrawals in the control. The wind and scorch data also differed.
The comparison covers brigade decisions and water use.

### December 22 · Tank pickups when the shore is contaminated

Compared Mac Experimental .203 with the revised bucket pickup code on
copies of the same hillside save. The test contaminated the river and
allowed the Fire Bell to use tanks. The bell ran on its normal clock.

Over 80 fire steps both crews drew six buckets from tanks and none from
the shore. They threw five at the same steps and targets, and the final
save held the sixth in the same worker's bucket. The Misting Tower
sprayed four times in both runs. All 18 duty transitions and all 80
hillside readings matched. One withdrawal from a tank the brigade never
used occurred earlier relative to the second pickup.

### December 22 · Five buckets and a partially full Fire Bell

We loaded the same hillside alarm on Mac Experimental .204 and with
the revised volunteer walk. A district reserve setting of 200 kept
the Misting Tower from spraying. All 80 fire simulation dispatch records
matched. The bell ran on its own clock. The first
replacement volunteer started fetching at step 21 in the first run
and step 25 in the second. We checked the water balance separately for each crew.

| Crew | Shore pickups | Throws | Returns | Still carrying |
| --- | ---: | ---: | ---: | ---: |
| .204 | 15 | 5 | 5 | 5 |
| Revised walk | 13 | 6 | 3 | 4 |

The [recall replay](../../scripts/qa/season/README.md#a-tower-and-a-fire-bell-on-the-same-hill)
previously assumed an empty bell. In the .204 save all four tanks were
full and the bell held one unit of water. On reload we withdrew permission
for volunteer duty. Two buckets filled the remaining places at the bell.
One volunteer returned water to a tank after a consumer freed space.
After 80 steps, two volunteers still had full buckets and all five stores
were full.

We loaded that save with the revised walk and followed the colony for
another 240 steps. Both volunteers returned their water to tanks. Each
of the five original carriers had exactly one matching deposit across
the two saves. Nobody picked up or threw more water after recall.

On rechecking the .204 save, four of the five carriers were waiting at
their workplaces. The fifth was returning with the brigade executor.
Both carriers left after recall were waiting at work. The
[managed tests](../../tests/Wildfire.Timberborn.Tests/BorrowedWaterPersistenceTests.cs)
supply the result of resolving a behavior reference. They check that a
missing behavior prevents the executor from loading while the separate
return assignment survives. The [settlement replay](../../scripts/qa/season/district.py)
checks the actual behavior and executor saved by Timberborn.

### December 22 · The Warden’s trip from refill to return

Run the [day shift](../../scripts/qa/season/README.md#the-end-of-a-warden-shift)
twice from the same day 216 Iron Teeth save. The first run used the Mac
.205 package. The second kept its bundles and replaced only the adapter
with the revised Warden walk. Both logs reported Experimental
1.1.2.9-2ca4f6e-xsm and passed all ten compatibility probes. These runs
omitted the optional per-launch Steam build snapshots. The installed
manifest and managed assemblies still matched the preceding trial when
checked afterward.

The same Warden began fetching at step 1, filled the tank at 11 and
started aiming at 14. The spray became pending at 16. At 17 the oak went
out and the tank emptied. The Warden was idle at 21. At 25 the station
was back to five water. All 13 shift and water records, 60 dispatches and
60 observed field states matched. The oak had 13 fuel left in both saves.

The [station transfer check](../../scripts/qa/native/README.md#warden-launch-and-refill)
uses a separate Unity fixture to change the worker’s assignment before a
spray. This colony kept the same employer.

### December 22 · Rebuilding a stocked Bakery

We ran [Bakery recovery](../../scripts/qa/season/README.md#bakery-accident-and-response)
twice from the same day 452 Folktails save on Experimental 1.1.2.9-2ca4f6e-xsm.
The second run changed only the Timberborn adapter in the Mac .206 package.
Both warehouses were full. The panel quoted 10 gears, 15 logs and 15 planks,
showed the warning for an unpowered workshop and offered to set goods aside.

With the game paused, each order put 184 bread and 33 flour into one native
pile. Timberborn picked adjacent tiles in the two runs. The new sites had
the same saved components, including the bread recipe and very high staffing
priority. Both started empty. Wildfire’s saved state matched after accounting
for the new pile’s identifier and its position in the sorted records.

We reloaded the second order. All 217 goods were still in the pile and
the builders had to supply the full quoted cost. Construction finished
at step 245. At step 284 the reopened Bakery held five bread and the
pile still held 94. The old fire damage stayed with the demolished building.

### December 22 · First import and legacy saves

We ran the [midgame watch](../../scripts/qa/season/README.md) on two
copies of the same 100-beaver settlement without prior Wildfire data.
Both used Experimental 1.1.2.9-2ca4f6e-xsm. The first used Mac .207 and
the second changed only the adapter. Both registered 4,146 native owners
and produced identical opening Wildfire saves. Only .207 also built a
legacy index for 3,409 targets and 8,316 cells that the session discarded.

All 711 fire steps landed on the same game updates. Both runs sampled all
eight workshops at step 480 and neither roll started a fire.
The fire fields agreed across 540,672 cells at opening and at the start
of the badtide. On day 454, one cell differed in material and fuel. The first colony
had a new pine there and the second still had the original stump. Heat,
moisture and smoke agreed. Population and water stocks also diverged
slightly. The two scene loads took 18 and 59 seconds respectively, so
these runs establish behavior only. They do not establish a speedup.

The [staffed Fire Bell](../../scripts/qa/bell/README.md) uses a legacy
cell save with a pine already burning at tick 841. Both builds registered
795 damage targets covering 1,971 cells. The volunteer fetched shore water,
put out the pine and resumed work. Every observed change of duty matched,
including the worker’s position. At tick 866 both saves contained the same
Wildfire state, with eight fuel left in the pine and 297 water in the tanks.

### December 22 · A Fire Bell offer during a change in tree cover

Two [staffed Fire Bell](../../scripts/qa/bell/README.md) runs used Mac .215.
Two more used the same package with the revised workplace adapter. Each
loaded a legacy save with 795 damage targets. In each run the volunteer
took the same route, used shore water and returned to ordinary work. At tick
866 the pine was out with eight fuel left. The tanks still held 297 water.

The first revised run failed the strict comparison. At tick 861 the
damage registry gained a pine at (43, 5, 3). The final native save showed
a sapling there with less than one percent growth. Its undamaged entry
was the only additional line in the Wildfire snapshot. All 115,000 fire
cells and transport cells matched. A second run with the same revised
adapter matched both controls, including the full saved Wildfire state.

### December 22 · Workplace permission during an unanswered call

On the native bench, the fifth workplace disabled brigade duty after
the bell called. Its employee could no longer accept. The other shops
kept their calls. Restoring permission let the worker answer before
another survey. The same checks passed on Mac .216 and the revised
adapter with three shore calls, a single available bucket and tank backup.

In the staffed Folktails replay we compared .216 with two runs of the
revised adapter. One run also requested readiness through the local
command files just before the volunteer set out. Both matched the original
worker transitions, water and complete saved Wildfire state at tick 866.

### December 22 · A warehouse closes before a farmer resumes a return

We [reloaded the day 220 farmer](../../scripts/qa/season/README.md#warehouse-closes-during-a-fertilizer-return)
with one dose in the satchel. On Mac .223 withdrawing the warehouse’s ash
filter and restoring it at step 12 led to one new booking. When we also
blocked the building during those 12 steps, the farmer made two bookings.
The first was released and immediately replaced between checkpoints.

Clearing the pending walk when the saved job ends reduced that to one
booking and one release on delivery. In all three runs the farmer was
harvesting at step 12, had booked a return by 45 and deposited the dose
by 47. All 41 units of ash were accounted for. The duplicate reservation
was visible in native capacity changes. We observed no loss of goods.

### December 22 · Reloading a cancelled delivery before the farmer moves

The Iron Teeth [sowing replay](../../scripts/qa/season/README.md#sowing-a-marked-field)
starts this check at step 2830. A farmer already carries one dose. We
removed and replaced the destination mark while paused, saved, then
loaded that copy without editing the marks again.

On Mac .227 the old destination stayed cancelled through both paused
checkpoints. At step 2833 the same farmer was planting another bed with
the spare dose. Planting and fertilization first appeared together at
step 2840. The satchel debit showed that the plant already existed
when the farmer spent the dose.

Another worker fetched a new dose for the replacement mark and treated
the bare bed at step 2841. Planting followed at 2845. The last dose reached
a growing plant at 2849. The control plot received no ash. All four
planting histories matched .225. One saved dose and two new pickups
paid for the three treatments. The field, inventories and carried goods
still accounted for 41 ash at step 2890.

After the fertilizer job refactor, the December 23 replay on Mac .258
matched .227 on all 60 dispatch steps, all ten plot observations and all
five satchel transfers, including which worker spent the saved dose.

### December 22 · How workers encountered smoke

We repeated the [two-plume trial](#december-20--calling-a-tower-operator-back)
on Mac .227. The staffed tower spent two water on steps 2 and 6. No
operator reached the sensor-controlled tower during the 32 steps.
The sums of street smoke readings were 143 and 210 respectively.
Both crews delivered twelve logs.

| On the six street tiles | Kept staffed | Switched by sensor |
| --- | ---: | ---: |
| Residents exposed to contaminated smoke | 2 | 3 |
| Exposed samples / street samples | 10/37 | 16/39 |
| Moved from clear ground into existing smoke | 4 | 6 |
| Moved from clear ground as smoke appeared | 2 | 3 |
| Smoke appeared on the same tile | 0 | 0 |
| Already exposed at the previous sample | 4 | 7 |
| Previous position or survey unavailable | 0 | 0 |

All moves into existing smoke occurred during deliveries. The staffed
run had one more such move outside the surveyed street.

The survey just before the first plume showed six clear tiles. At the
next reading a carrier had moved onto a smoky tile in each run. An ash
gatherer had also moved onto one in the sensor run. When a worker moved
and smoke appeared between readings, we cannot tell which came first.

In each of the three archived Mac .158 Iron Teeth
[warehouse fires](../../scripts/qa/season/README.md#warehouse-fire-on-a-shared-wheel),
the one exposed street sample in 15 belonged to a resident recorded on
that same tile while it was clear one step earlier. None of the 11
outlet samples in each run showed exposure. These counts measure where
residents met danger. They do not establish injury or a safer route.

### December 23 · Builders at work after returning unused water

On Mac Experimental .229 we reloaded the [hillside recall](../../scripts/qa/season/README.md#a-tower-and-a-fire-bell-on-the-same-hill)
with two buckets still assigned to District Center builders. The Fire Bell
and four tanks were full. One builder started back at step 27 and stopped
at 36, still carrying water. That builder tried again at 122 and deposited
at 129. The other deposited at 127. Each tank credit matched one bucket.
Neither builder refilled or threw water.

For this run we extended the usual 240 steps to 400. At step 240, after
work hours, we cleared one carrot on the west bank, ordered a high-priority
dam and supplied 20 logs at the east pile. The next shift began at 270.
The district assigned jobs and routes. The same two builders each made
two deliveries of two logs, with the dam receiving them at 317, 318, 363
and 367. Both also started building. The final save had eight logs on site,
four more on the way with matching reservations and eight at the pile.

The regular replay checks executor ownership during the return and release
in the save. The extra construction order tested whether these two workers
could take productive jobs on the next shift.

### December 23 · Returning four buckets between ordinary jobs

In a second [hillside recall](../../scripts/qa/season/README.md#a-tower-and-a-fire-bell-on-the-same-hill)
all four loaded volunteers had already resumed ordinary jobs when we
saved. Three farmers were waiting and a pump worker was walking inside.
We loaded this save with Mac Experimental .238 and withdrew permission
to volunteer. The Fire Bell received one bucket each at steps 14 and 32.
A tank received another at step 23. At step 80 every store was full.
One farmer still had a bucket.

After another reload the farmer started back at step 39 and stopped at
45 with the bucket still assigned. The next trip began at 123 and a tank
received the water at 129. Across both loads, each carrier had exactly
one matching credit, no refill or throw, and the same workplace in both
ending saves. The [native storage test](../../scripts/qa/native/BucketWalkBench.Storage.cs)
isolates the shorter retry delay after an unsuccessful search for space.
The settlement timings also depend on other jobs and when storage opens.

### December 23 · Contaminated smoke on the return trip

We reloaded the Folktails operator carrying four water to the Misting
Tower. A private observer requested contaminated smoke for ten steps.
Five of the six head-height cells were open. The candidate recorded
contaminated smoke over the crossing on steps 1–11, including all eight
readings before delivery after the opening. At step 3 the operator’s
position was unsafe. The clear control had no unsafe readings. Both
trips kept the four reserved spaces until one delivery at step 9 and
ended at step 40 with four water in the tank.

We also compared the smoky trip on the public Mac .247 kit and the
.248 candidate using the same .247 assets. All 41 original crossing
readings, 40 wind and dispatch records and the final simulation fields
matched. The original observer recorded total smoke only. One freshly
planted carrot had a different ID at the same tile. Accounting for that
ID and record ordering reconciled the saved Wildfire state. Native
carrot dying progress varied. These tests cannot measure inhaled dose.

At steps 0, 3, 12 and 40 in all three runs the normal command host
rejected `qa-fire-preset default` with `qa_mutations_disabled`.
Status reported the default preset and 12 sustained heat ticks each
time. The [return trip audit](../../scripts/qa/season/mist.py) checks
the smoke inputs separately from the resulting contamination.
