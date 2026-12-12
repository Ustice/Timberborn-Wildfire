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
