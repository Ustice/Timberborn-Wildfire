# A firebreak in a pine grove

[Interactive replay](https://ustice.github.io/Timberborn-Wildfire/) · [Results](results.csv)

Keep the solver experimental. This fixture can distinguish a successful intervention from a failed one. It cannot establish how much time a player has in a settlement.

## What changed

The 14 × 6 patch is the densest level patch found in the disposable water probe save with room around the ignition. It uses 59 pine locations at height 3. Uniform fuel deliberately ignores actual growth. We picked dense fuel to stress spread. We have no representative sample of Timberborn maps.

One tile column separates 28 pines on the ignition side from 26 beyond the strip. Five trees occupy that column. All scenarios start with a single heat pulse at one second. Water is maintained throughout once applied. No hauling, water depletion, terrain, smoke fallout, obstacles or embers. A cleared strip deletes the five trees without leaving debris, so it is closer to a pre-existing path than emergency demolition.

- Both grids lost all 59 trees without intervention even in still air. Wind advanced the first loss of fuel across the strip from 10 to 8.5 seconds at half-second sampling. The response to wind may be too weak.
- With a gap or full immersion in the middle column, both grids lost 28 trees. Two shallow columns also protected the far side but consumed some fuel within the watered area. Water quantity and infrastructure costs are outside this test.
- A single shallow column was sensitive to resolution. Starting at 4 seconds cost one downwind pine on the coarse grid. Its fine-grid counterpart lost 0.0009 units. At 8 seconds both grids lost that pine. Report how much fuel is consumed, including small losses.
- The same tree sits at (8,3) in the padded grid. Its neighbors to the east, north and south are absent. This geometry limits the consequences of a breach. The connected stand below tests the importance of this geometry. Multiple wind directions remain untested (#44).

## Numerical limits

Initial air-only heating added heat even when the tree was hotter. It ignited 20 versus 36 pines under wind. Restricting transfer to a positive temperature difference gave 1 versus 5. The current experiment also approximates direct radiation from nearby crowns using the previous step's burn rates. No tree can consume a neighbor's updated rate until the following tick. These are game coefficients, not a conservative energy model. The cardinal weight 0.39 exceeds the steady threshold of 0.75 × 0.45 = 0.3375 for a single full-rate neighbor. That alone explains why a long-burning neighbor can carry fire without wind. Agreement across two resolutions does not validate that weight.

A step lasts 25 ms. The host uploads 128 rates each step and synchronously samples average heat at canopy height every four steps. The [air solver](../air/README.md) runs 24 pressure iterations. These small readbacks aid inspection. They do not demonstrate viable scheduling for many active regions.

## Reproduce

Follow the [air study setup](../air/README.md) with Wildfire.Playground.GroveStudy.Run. Run python3 replay.py with the output directory. The script reduces 32 CSVs to half-second records for index.html. A spent tree has zero remaining fuel. Ignited counts include every sampled reduction in fuel. An independent repeat of the wind, still, gap and shallow trials matched every CSV byte at both resolutions.

## Continuous row

The [timing replay](https://ustice.github.io/Timberborn-Wildfire/#timing) uses a second 47-pine stand at (17,1,4). It has ten consecutive pines across the ignition row. All 27 trees beyond column 7 survived shallow water maintained from the start. Starting at 8 seconds lost all 27 at both resolutions. Starting at 4 seconds lost all 27 at two cells per tile and none at four. This is a sensitivity finding. It does not establish which result is closer to a converged solution.

Keep simulation resolution independent of rendering quality. Before tuning emergency response, measure the timing boundary with identical fuel, vary the coupling interval and check if the same outcome survives a small shift of the grid or wind. The 16 original runs matched byte-for-byte when rerun alongside this stand.

## Timing sensitivity

[27 additional runs](sensitivity.csv) use the continuous stand. With 100 ms exchange and 24 iterations the coarse grid lost every downwind pine at each sampled start from 3 to 5 seconds. At three cells per tile, 3.5 seconds protected the stand while 4 seconds lost it. At four cells per tile, starting at 4.5 seconds cost only 0.0027 fuel units. At 5 seconds all 378 units were gone.

Keeping the same 4-second start while increasing pressure iterations from 24 to 64 did not change which stands burned out at a 100 ms exchange interval. At three cells per tile, sampling every 200 ms instead of every 100 ms saved all 27. The interval should be fixed in simulation ticks independent of the render loop. More pressure iterations cannot resolve this sensitivity alone.

Do not generalize a safe response time from these runs. The intermediate resolution shifts the loss boundary. No test here establishes spatial convergence. Peak heat in the table is sampled *after* a fuel step every 0.5 seconds. A brief ignition can consume material below the apparent threshold between samples.

Use Wildfire.Playground.GroveStudy.Sensitivity with a separate AIR_OUTPUT directory, then run python3 sensitivity.py with that directory. Filenames encode cells per tile, first wet tick, feedback period in ticks and pressure iterations.
