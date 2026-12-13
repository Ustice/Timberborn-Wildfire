# Wildfire gameplay design

A player opens a floodgate above a burning lumber district. The channel carries water safely over a roof, then spills onto the street. Volunteers reach the wet edge of the fire in time to save the homes. The warehouse needs repairs. Next season the player extends the canal.

That is the experience we want. Fire should reward the same curiosity and settlement planning that make Timberborn’s water compelling. Players shape the conditions. Beavers handle individual jobs.

## Prepare

Industrial accidents can introduce heat where people work. Dry vegetation and accumulated goods can turn a spark into a serious incident. The player should be able to trace the cause and understand why a similar accident had little effect elsewhere.

Irrigation, forestry, spacing, paths, water access and vertical construction all matter. A carefully engineered district should sometimes survive without dedicated responders. Compare the same ignition in two versions of a settlement to see what the preparation bought.

Start with consistent fire behavior across difficulties. Measure how much seasonal water scarcity already changes risk before adjusting accident frequency. Give an ordinary prepared settlement enough time to respond. Tune against real travel and work times, keeping development acceleration separate.

## Automate the waterworks

Build instruments in the Automation group. A Heat Sensor measures the hottest cell within two tiles along each axis, including above and below. It reports a local reading from 0 to 15. The native comparison and threshold produce a single signal. A player can connect a floodgate directly, add a relay to check water depth, or choose a different response entirely. A sensor never assigns jobs. Beavers still decide how to respond through their workplaces.

An Air Quality Sensor displays both peak smoke density and peak airborne contamination within the same five-tile cube. Each reading runs from 0 to 7. The two peaks can come from different cells. Choose one of the two readings for its output. Two instruments can drive independent circuits. Steam and contamination already deposited as ash do not trip either reading.

## Notice and respond

Smoke should reveal a distant fire and show where the wind is taking it. Close to the ground, flames should fit Timberborn’s existing effects. Players need to see threatened structures, available water and why a response has stalled.

- **Folktails** mobilize volunteers from participating workplaces through a Fire Bell. The cost is interrupted production. Compare runners with bucket relays at equal staffing, including startup time and the water actually delivered before damage.
- **Iron Teeth** invest in staffed stations, equipment and prepared water. A smaller team should sustain a stronger response while supplies last.

Both factions need safe access, finite water, sensible retreat and a way to return unused supplies and resume work. A successful trip matters if it changes what survives.

**Smoke and access.** Wildfire jobs check Timberborn’s proposed path at foot and head height. Dense smoke (3 or higher) and any tainted smoke can close the route. A worker already inside danger has a short allowance to get out. The current check can reject a trip even when another path exists. Ordinary commuters still use the base game’s routing.

Test a second path to the same job before changing the wider navigation system. Keep a safe detour while the wind fluctuates. Compare the route, delivered goods and search cost on a clear day, in light smoke, under a dense plume and after it moves. Verify the actual walk, including ramps and bridges, and save mid-trip. A player should be able to build a second approach without directing a worker.

## Recover

Treat fire damage as lost construction investment. Builders restore the district through familiar work and priorities. Preserve settings where possible. Test native support removal on a stacked building before choosing collapse behavior.

Emergency demolition can create a firebreak. Recovered goods stay combustible until hauled away, and heat remains after the original structure disappears. Save and reload during response and recovery without duplicating goods, water, damage or ash.

A burned forest can leave salvageable wood and ash. Smoke carries contamination into deposited ash. A gatherer can recover clean ash. A player marks plants and a farmer carries one unit per application. The current growth bonus scales with clean ash on the tile up to 10% at three units. Timberborn controls growing conditions, harvesting and replanting. Compare time to harvest and output across a whole field before balancing the labor cost.

Contaminated ash grants no growth bonus. It can poison soil or wash into water. Keep the runoff as a consequence. Pumping it would take at least 40 ash units per extract at the current dose and conversion, even with perfect capture.

### Industrial ash candidates

These are experiments to compare. The game currently collects only clean ash. A player could mark polluted ground for cleanup, choose a site for processing and route the effluent away from farms. Track the pollutant through pickup, processing, use, demolition and save/load. A wash should transfer it to another reservoir. Never treat the residue as fertilizer. Keep ordinary firefighting viable in settlements with no access to contaminated ash.

- **Iron Teeth** could spend processed concentrate on a Warden load with two foam applications. One responder could reach a second safe target before returning. Compare the same crew and water stock with plain water. Track unused concentrate separately and test a save after the first spray. A second dose should cost supplies and time, and must never credit extra drinkable water.
- **Folktails** could turn treated minerals into a coating for timber. Builders apply it to designated structures before drought. Heat depletes protection and leaves a visible scorch. Test whether a coated support delays ignition long enough to save the building above it. Compare against the same labor spent on a second path or water access.

The historical connections are [potash from wood ash](https://deldot.gov/environmental/archaeology/us301/pdf/deldot10_ph2/Chapter_2.pdf#page=16), [potassium carbonate in a fire retardant mixture](https://onlinelibrary.wiley.com/doi/full/10.1002/fam.1088), [wood ash in lime mortar](https://ora.ox.ac.uk/objects/uuid%3Aa5e79fbb-b36d-47ee-8641-54521e413e4f/files/m00c2ff8cd91ca8f72cfa54756e788e1b#page=1) and [treating ash for bricks](https://orbit.dtu.dk/en/publications/incorporation-of-treated-straw-and-wood-fly-ash-into-clay-buildin/). Washing can concentrate metals in the residue. The faction recipes and protective effects are fictional.

### A possible Folktails use for clean ash

Try sunflower soap as an optional supply at an existing Shower. Folktails have sunflower seeds. Their Shower already serves Wet Fur. An experimental soap maker could process the seeds and clean ash in one building. A visitor carrying surface soot could use soap during an ordinary visit, with no extra chore for a clean beaver. Keep the shower useful when it runs out of soap. Preserve the Herbalist’s antidote for poisoning. Soot on fur and the soap benefit are ideas, not implemented conditions. Test whether placing a shower near the bell changes time away from work enough to warrant the food cost. Drop the mechanic if it only adds errands.

## Use fire deliberately

A controlled burn uses the same rules as an accident. A player prepares the perimeter, chooses wind and moisture conditions and decides when to ignite. A well-managed burn can clear dead fuel and produce fertilizer. A poorly prepared one can escape. Compare the benefit with harvesting the wood directly.

When selected or adjacent fuel can emit toxic smoke, the review counts living crops and trees within ten horizontal tiles of those sources. Each plant counts once per group. A positive projection along the current wind from any source in range puts it downwind. The search radius keeps the warning local. Pollution can travel farther and wind can change. No plant is guaranteed to survive or die. The dialog checks the current conditions again at confirmation.

## What the first experiment must teach us

Use one tree, an obstacle and an elevated channel. Hot gases should rise, bend with wind and respond to the obstacle. Water should cool what it touches. A damp surface should resist reignition while a hot, dry one can flare again. Smoke should leave a measurable trail of ash.

Compare simple buoyant transport with a pressure-projected fluid solver. Judge visible behavior alongside idle cost, active cost and memory. A building can share one damage state while different surfaces exchange heat. Rendering can supply fine flame detail. The [native water observations](research/native-water-and-fire.md) explain why contact needs a vertical test.

The playground and game should share simulation rules. Keep reusable inspection and capture tools in Timberborn Lab when useful, with no Lab requirement for players. Test first on macOS and keep the design portable across Timberborn platforms.

Fans, heat harvesting, charcoal and Emberpelt tail suppression remain possibilities after the base factions. The [baseline](BASELINE.md) records what earlier builds attempted. [GitHub milestones](https://github.com/Ustice/Timberborn-Wildfire/milestones) track the work.
