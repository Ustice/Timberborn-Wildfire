# Wildfire gameplay design

A player opens a floodgate above a burning lumber district. The channel carries water safely over a roof, then spills onto the street. Volunteers reach the wet edge of the fire in time to save the homes. The warehouse needs repairs. Next season the player extends the canal.

That is the experience we want. Fire should reward the same curiosity and settlement planning that make Timberborn’s water compelling. Players shape the conditions. Beavers handle individual jobs.

## Prepare

Industrial accidents can introduce heat where people work. Dry vegetation and accumulated goods can turn a spark into a serious incident. The player should be able to trace the cause and understand why a similar accident had little effect elsewhere.

Irrigation, forestry, spacing, paths, water access and vertical construction all matter. A carefully engineered district should sometimes survive without dedicated responders. Compare the same ignition in two versions of a settlement to see what the preparation bought.

**Plan for a growing canopy.** Newly planted pines carry fuel at ground level. A three-layer tree gains its middle layer after one third of its growth and its crown after two thirds. A sapling can carry fire along the ground without immediately bridging a vertical gap. The game still controls growth and harvesting.

**Irrigate before a fire.** When water returns after a drought, trees, bushes and crops gradually take up moisture where they touch damp soil. Water beneath a raised farm only helps if it moistens the soil at the roots. Crowns can still catch. Irrigation takes time and stops helping a hot cell until it cools. For an active fire, getting water directly onto the fuel works faster.

Keep the same spark rule across difficulties for now. A [drought comparison](TEST_PLAN.md#drought-exposure) shows how longer dry seasons already increase the chance of a spark. Measure how long real settlements keep fuel wet before adjusting accident frequency. Give an ordinary prepared settlement enough time to respond. Tune against real travel and work times, keeping development acceleration separate.

**Where a fire can start.** Select a dead plant, Grill, Bakery or Smelter to see what can start a fire there. A dry dead plant with fuel can start one even at zero heat. Clear it or irrigate the root layer. A fueled workshop needs staff and room to work before it can throw sparks. Pause production or wet its floor. Nearby fires can still spread to an idle building. These hints describe local conditions. The settlement gets a single rare chance at an accident, with greater odds in drought.

**Find spark risks.** Open the Heat tab and choose **Dead plants** or **Workshops**. Each click selects the next possible source on visible levels and centers the camera there. It works while paused. Lower the cutaway to check a lower farm. Raising it brings the upper floors back into the search. A search never rolls for a fire or issues orders.

**What is in storage?** Select a building or a pile recovered from demolition to see what could make a fire worse. The panel shows amounts for highly flammable goods, goods that can explode and goods that can spread contamination. A reservation still leaves the goods in the building until a hauler picks them up. An empty tank or a filter alone gives no warning. These are risks if a fire arrives. They do not cause extra ignition rolls.

**Heat view.** The toggle beside the water and stockpile controls opens four maps without requiring a building. All four show current wind strength. The gold arrow points downwind and rotates with the camera, even on pause. Still air hides the arrow. Wind can shift after ignition. Each tile shows the strongest exposed reading for the selected map up to the visible level. If readings tie, the uppermost wins. Hover to see the value and height. Select **Find peak heat** to center the camera on the hottest visible tile, even while paused. The button disappears when the visible levels are cold. Lower the level to inspect a road beneath a hot plume. Zero is clear, amber is warm and the hottest areas fade from red to cream. A cold stand of dry trees can still ignite. Treat ignition risk and current heat as separate questions.

**Fire.** Select Fire in Heat view to find active flames under smoke. Each column shows the strongest exposed flame that still has fuel, from 1 to 7. Select **Find strongest flame** to move the camera there. A roof or canopy can keep burning after the trunk or ground floor goes out. Lower the cutaway to check the base. If the cutaway hides every exposed flame, the legend gives the lowest level to reveal one. Switch back to Heat to find hot spots that could ignite nearby fuel.

**Smoke and contamination.** Blue shows the densest smoke. Violet shows the most contaminated smoke. Both scales run from 0 to 7. Hover shows smoke density, contamination and level from the same cell. A thin toxic plume above dense clean smoke can lead the two maps to report different levels over the same road. Lower the cutaway to see beneath the plume. Responders check both foot and head height. The maps leave sensor settings and route decisions alone. Settled ash, polluted water and steam do not appear in these air readings.

## Automate the waterworks

Build instruments in the Automation group. Select a Heat Sensor or Air Quality Sensor to see its footprint in gold. On level ground it covers a five-by-five square centered on the instrument. Nearby instruments have their own circuits, so selecting one shows only its range. The markers sit on ground and platforms inside the sampling volume. Air in a gap between platforms still counts.

A Heat Sensor measures the hottest cell within two tiles along each axis, including above and below. New sensors use **Exposed heat** on the same 0–15 scale as the heat view. **Include ground heat** also counts cells inside solid terrain. Existing sensors from saves without this option keep that setting to preserve their signals. The camera cutaway never changes either reading. The native comparison and threshold produce a single signal. A player can connect a floodgate directly, add a relay to check water depth, or choose a different response entirely. A sensor never assigns jobs. Beavers still decide how to respond through their workplaces.

An Air Quality Sensor displays both peak smoke density and peak airborne contamination within the same five-tile cube. Each reading runs from 0 to 7. The two peaks can come from different cells. Choose one of the two readings for its output. Two instruments can drive independent circuits. Steam and contamination already deposited as ash do not trip either reading.

## Notice and respond

Smoke should reveal a distant fire and show where the wind is taking it. Close to the ground, flames should fit Timberborn’s existing effects. Players need to see threatened structures, available water and why a response has stalled.

Click a fire warning to jump to the incident. When a dry plant or working building starts the fire, the warning names the source and suggests how to prevent another spark. A failed ignition sends no warning. Nearby spread shares that first warning, and a more urgent threat can take priority. After a warning, new flames within 12 tiles on both horizontal axes share a 30-step reminder interval. The first building to catch can interrupt a vegetation warning. Further building fires in that area share their own reminder interval. This keeps a single burning grove from announcing every tree. New fires farther away and urgent threats to residents and buildings can still break through.

When a building or stockpile catches, the warning identifies a building fire and focuses on that structure ahead of nearby burning vegetation. An empty fuel cell flashing on its last step, a loose pile and a dead building record do not qualify. For an ordinary fire warning, check the watch at the spot the camera will show. The alert says whether that flame is beyond response range, in range with nobody on watch, near a staffed Fire Bell or within reach of a Warden on duty. If all nearby response buildings lack a district connection, the warning asks for a path. Check that the entrance is clear and that the path reaches a District Center. With a keeper but no participating workplace, the warning tells the player how to enable brigade duty. If every covering Warden on duty is out of water and no brigade covers that spot, the warning says so. A stocked station still needs a safe route. The alert describes one point when it appears. A spreading fire can reach an uncovered area while another part of the same fire is still in range. When spread also costs the settlement trees, crops or goods, the warning keeps the watch information and names what burned. When goods burn without a new flame or a more urgent warning, the camera follows a confirmed inventory loss. It can point to a building that still has fuel. Avoid counts based on simulation events. A single tree can lose logs and die in the same step. Keep named spark advice, building damage and danger warnings intact.

Nearby buildings share floating fire icons so a dense district stays visible. A heat warning and a repair marker can appear side by side. The icon stays on the same building until its condition changes or it disappears. Select any building to see its own status. A hot path shows its warning on selection only.

Select a finished Fire Bell or Warden Station to check the size of the local fire. **Show fire** counts each burning map tile once, even if several branches above it are alight. Any fueled flame inside the three-dimensional response radius counts. Click to visit the nearest one. The count stays useful while the workplace is paused. The crew still needs a safe route, which has its own warning and camera button.

- **Folktails** mobilize volunteers from participating workplaces through a Fire Bell. The bell lists how many district workplaces allow brigade duty. When that count is zero during a fire, the panel tells players where to enable duty. A staffed bell sounds for a fire in range even when smoke blocks the keeper’s door. Volunteers need safe paths from their own starting points. If none can approach, the panel explains why the crew is waiting. The cost is interrupted production. Compare runners with bucket relays at equal staffing, including startup time and the water actually delivered before damage.
- **Iron Teeth** invest in staffed stations, equipment and prepared water. A smaller team should sustain a stronger response while supplies last. When there is no fire or supply work, a Warden heads inside the station to wait near the water. The worker still takes breaks and goes off duty when their own shift ends. The panel keeps showing an ongoing trip until it ends.

**Water during a drought.** Folktails can opt into emergency tank use at each Fire Bell. Look for a complete shore trip first. When none is available, an otherwise idle brigade can send one runner to a public district tank. Leave at least half its capacity in unreserved water after each pickup. The half-tank floor and one-runner limit are playtest values. Compare trees saved, work interrupted and drinking water spent against a prepared pond.

A shore crew needs a safe route to a potential return destination. Prefer one with room, then consider a public district water tank that already holds water and accepts deliveries. Filling the tank should not disable a nearby pond. Nobody takes water from the tank without permission. If the trip ends with an unused bucket and all tanks are full, the volunteer keeps it in their equipment. The return job yields to ordinary activity and retries when space opens. Only an actual deposit can use reserved capacity.

Both factions need safe access, finite water, sensible retreat and a way to return unused supplies and resume work. A successful trip matters if it changes what survives.

**Burns and Wet Fur.** A beaver in direct contact with a fueled flame for two consecutive fire steps suffers a native Injury. Wet Fur or Warden gear buys one extra step under continuous exposure. They do not stack. Gear stays on during a response and while bringing back the tank. Wardens still avoid unsafe routes. A regular shower helps just as much as a soapy one. Leaving the flame breaks the sequence. Both the foot and head cells count. Nearby heat can close a route without causing a burn. Smoke, contamination and retreat rules still apply. Test these timings against different colony layouts before release.

**Iron Teeth hoses (exploratory).** Try a hydrant on a player-built pressurized water supply fed by a pump or elevated reservoir. Let Wardens connect and operate it on their own. Limit each nozzle’s flow and withdraw only while spraying. Compare a trapped pocket with a replenished main, then open two hoses at once. Measure actual withdrawals and sustained flow before deciding how to translate native pressure into reach or throughput.

**Smoke warnings.** Click a warning to visit the spot where smoke or steam slowed work, even if the beaver has moved on. A cough leaves a recent fire warning on screen. Choking can interrupt it. When several beavers react together, the warning points to the most severe new reaction and favors contaminated smoke in a tie. Dense clean smoke can slow work just as quickly, but only measured contamination gets a contamination warning.

**Smoke and access.** Wildfire jobs check Timberborn’s proposed path at foot and head height. Dense smoke (3 or higher) and any tainted smoke can close the route. A worker already inside danger has a short allowance to get out. Farmers delivering fertilizer, Wardens approaching or leaving a fire and gatherers bringing ash back to reserved storage can try a short bypass. When volunteers or former Wardens return unused water, they check the original tank and other district storage for a safe direct path before trying one short bypass. They keep the water until they reach an open entrance with room for it. A gatherer checks direct entrances first. If the path closes again, the gatherer keeps the cargo and checks for safe storage. Other jobs can still reject a trip even when another path exists. Ordinary commuters use the base game’s routing.

**Finding a blocked route.** When the Fire Bell or Warden station cannot send a crew, select the building. If a complete path to a throwing position crossed a hazard, a button can show one such spot. It names the hazard and its level. Smoke overhead can block a path that looks clear at ground level. The button checks current conditions again before moving the camera. It disappears if that spot clears or the target burns out. A disconnected path alone gives no location. Other hazards, water access and staffing can still prevent a trip.

Both crews look for a safe stop two tiles from a flame, including up to two levels below it. A narrow ledge or a bend can leave only a diagonal or adjacent stop. Crews can use those positions too, provided they can walk there safely. The Fire Bell checks the volunteer’s 16-tile travel radius when it offers the trip and again before departure.

When the same tree catches again just after a spray, a Warden will try a neighbouring flame that could be heating it. The Warden can still spray the tree again if there is no safe alternative.

If a tree burns out or a teammate puts it out, a loaded Warden can use the same stop for another nearby flame, even while preparing to spray. The new target must be within reach of both the stop and the worker when spraying. Only an active Warden can spend the load.

A Fire Bell volunteer walks to water first. A pond beside a side path can keep the fire in reach even when the road straight to the fire is smoky. Volunteers check both walks before setting off. If smoke cuts off the preferred throwing spot from an accessible bank, they can look for another spot near the same fire. They still need a participating workplace and room to return unused water.

A Folktails volunteer with a full bucket first looks for another safe throwing position or a reachable flame when the route closes. If neither is available, the worker can use the same single change of course to go around smoke and reach the original position. The volunteer must reach the final stop before throwing. If the bypass closes too, the volunteer keeps the water for return. The bell shows how many volunteers are taking a detour. Loading a save checks the remaining route against current conditions and skips a bend already reached. If the smoke cleared, the volunteer can go straight to the original stop. The two-hour limit still runs through every bend.

When smoke already cuts across the approach, a Warden checks direct routes before trying one side lane. The lane must lead to a safe spraying position. If the worker needs a refill, the search begins at the station entrance before reserving water. After the refill, the worker checks the route again. A second path around a narrow crossing can keep a district within reach.

A Warden with a full tank can change course as smoke moves. The station panel shows when the worker takes a detour. Only the final spray position permits a discharge. On the way back, a Warden in a safe spot can try a detour to the station before retreating locally. A worker already in danger prioritizes escape. The two-hour limit for each phase continues across route changes. Saving preserves the destination and load. The worker checks the route again after loading.

After pickup a farmer can replace a rejected crop route as the smoke moves. Keep the current detour while it remains safe. Limit replacement searches to one per changed field and preserve the original job timeout. When no local path is safe, release the claim while retaining the marked crop and unspent ash. The plant panel shows delivery, detour or the last failed routing attempt. This feedback is transient. Reload restores the order and cargo and checks the route again.

In an Iron Teeth colony, a controlled smoke patch moved across the direct path and then onto the detour. The farmer switched lanes twice and finished on the same fire step as on a clear road. Blocking 13 tiles forced a return to the farmhouse. The same farmer delivered the ash after the road cleared. Next test a wind-driven plume, ramps and bridges before expanding this to other jobs.

### Managing smoke

Faction direction for future playtests. Folktails emphasize prevention. Iron Teeth emphasize suppression. Both still need ways to manage an existing fire and to reduce risks before ignition.

- **Folktails** run misting towers with beaver labor and water. Mist lowers heat and brings smoke down as ash. Preserve its contamination when it settles. Test the tradeoff between a clearer street and fallout on nearby farms. Measure water and work hours used during a drought, including before any flame appears.
- **Iron Teeth** use powered fans to direct smoke through the shared air simulation. Track the plume at the outlet. Test whether a route opens at the cost of pushing smoke into another neighborhood. Filters that capture ash are an open idea. If tested, account for collected material and full storage.
- **Emberpelts** should tolerate more smoke. No dedicated building is planned yet. Decide separately how much protection extends to toxic exposure.

The [first street comparison](qa/settlement-season.md#december-15--where-the-smoke-goes) favors showing the outlet in the fan placement preview. A short, strong push can transfer the entire hazard to a junction. Try aiming across a road toward an unoccupied tile and compare the risk along the whole route. Mist needs a visible fallout footprint, particularly near farms. These are experimental designs.

Compare the same ignition and weather with the same preparation budget. Record heat before ignition, viable access routes, work interrupted, water, power, fallout and structural losses. Keep automation player-built through the existing sensors and logic.

### Explosions and stored goods

Timberborn owns each explosion and its native consequences. Distinguish three sources.

- **Construction and demolition** should stay practical in dense settlements. Placed dynamite gives a brief puff of clean smoke when it actually goes off. Add no heat, flame or ignition, including when fire triggered the charge. Canceling or removing it produces no smoke.
- **Stored Explosives** consumed by a fire should explode and smoke. Keep that inventory loss separate from ordinary demolition.
- **Unstable cores** should produce a burst of flame and a plume of smoke. The flash should fade on bare rock or wet ground. Only the normal fire simulation can sustain flames on nearby fuel.

Feed smoke into the same atmosphere as a forest fire so wind, exposure, visibility and air quality sensors respond.

Check one native core, placed explosives and a storage fire separately. Each explosion must contribute once, including when Wildfire itself requested the game effect. Watch the plume drift across a sensor, then verify that it clears. Save during the smoke and reload. The plume should persist without replaying the explosion. Keep smoke quantity separate from contamination.

Use the unstable core as a reference for how clearly Timberborn warns the player of danger. Give the player time to react by changing the settlement. Compare an empty warehouse with one holding Explosives, and a water tank with a tank holding oil. A warning should follow the actual contents through deliveries and pickups.

The owned storage adapter calls the game’s explosion service and queues heat with one dense smoke source when fire consumes Explosives. Verify this in a copied settlement before adding a second effect. Check the behavior of the infrastructure settings, paused buildings, reserved goods, removal, rebuilding and saving during the warning. Require a single outcome per inventory loss. A reload should never replay the loss.

A tank holding canola oil, sunflower oil or biofuel can flare up. Selecting the tank shows the risk while the liquid is still there. The planned burn review checks nearby tanks too. When fire actually consumes one or more units, the tank flashes and sends a short burst of heat into the normal simulation. It never calls the native explosion service. A tank with one unit left can flare only once unless someone delivers more. Emptying it removes that risk, though the building itself can still burn. Check the warning, appearance and timing with real haulers and firefighters in a live settlement.

Bot flares are an open question. Try an overheating warning and a short flare first. Compare with a version where the bot simply stops. Watch a busy street for runaway cascades and check that players can reduce the risk through layout and automation without directing individual bots.

## Recover

Treat fire damage as lost construction investment. Builders restore the district through familiar work and priorities. Preserve settings where possible. After the fire cools, both factions can replace damaged housing, Hauling Posts, aboveground warehouses, tanks, piles, single wooden Platforms and both kinds of Power Shaft for the full construction cost. Replacing a shaft interrupts that connection until builders finish. Storage keeps its selected good, hauling priority and mode. Wait for deliveries to clear and occupants to leave. A home must have no assigned residents or beavers inside. Rebuilding preserves the pause setting. Stock or anything supported above a building prevents replacement. A damaged platform continues to carry its load.

**Burned buildings.** Lasting damage darkens wood, planks and thatch on the finished model and its cutaway. Metal, windows and yellow or indigo trim retain their original colors. Heat alone leaves the wood alone. Rebuilding starts a fresh construction site with its normal materials. A building can be damaged even if it has no exposed wood. Its status and recovery panel remain authoritative.

Use the existing damage record on load. Change only the affected building's texture overrides. Leave surfaces with other renderer overrides alone. Check at settlement zoom with alerts hidden, then check at night and under a cutaway. The Fire Bell and Warden station have editor comparisons using substitute materials. The [Iron Teeth platform trial](qa/settlement-season.md#scorch-on-the-shared-building-atlas) checks the native surfaces before and after replacement. Check additional building types and lighting in normal play.

Keep the native plant stage and harvest model. A trunk with wood left should still look worth cutting. Test a dark broken rim and a pale center for an exhausted stump. Keep crop rows legible under patchy straw and ash. Ordinary drought deaths should remain distinct. Check the result at normal zoom, at night, after reload and after replanting. Presentation must never kill a plant, remove goods, advance construction or trigger a map scan.

**Sound in the settlement.** A lone burning tree crackles. As more fuel catches nearby, a low roar builds and the wind brings gusts. The three synthesized layers loop independently. Suppression fades them back toward a crackle, then silence, without restarting them at each intensity change. An exposed beaver can cough nearby and a Warden discharge hisses and splashes. The settlement shares five voices and spaces coughs at least 2.4 seconds apart. Check distance, pause, the Environment slider and balance against normal colony sounds in a [live listening pass](qa/settlement-season.md#layered-fire-sound) before release.

Emergency demolition can create a firebreak. Recovered goods stay combustible until hauled away, and heat remains after the original structure disappears. Save and reload during response and recovery without duplicating goods, water, damage or ash.

A burned forest can leave salvageable wood and ash. Smoke carries contamination into deposited ash. A gatherer can recover clean ash. A player marks plants and a farmer carries one unit per application. The brush highlights growing plants that can take another unit. Dragging over existing orders leaves them intact and counts only new orders. Players can cancel pending orders even after plants ripen. Select a farmhouse or forester to see matching orders within reach, how many deliveries are underway and how much fertile ash is still available in district storage. Work areas can overlap, so the same order may appear at several workplaces. A delivery still claims it only once. The current growth bonus scales with clean ash on the tile up to 10% at three units. Timberborn controls growing conditions, harvesting and replanting. Compare time to harvest and output across a whole field before balancing the labor cost.

Select a Gatherer Flag to compare stored ash with loose units nearby. The two grades have separate counts. Selecting a grade’s locator moves the camera to the nearest loose deposit. Select it again to check the next site, for example when the first lies on a ledge. Switching grades starts with the closest matching deposit. Fertile ash under living plants stays in the soil and appears separately. Nearby flags can see the same deposit. Set the gathering priority to choose which grade to collect. Workers still need a safe route. If a route fails, the gatherer tries unvisited deposits before retrying old routes. Every second rejected route gives ordinary gathering a turn, even on a hillside covered in ash. When no matching deposit is accessible, ash storage is full or Wildfire is disabled, the flag can offer ordinary gathering work. Keep the priority for the next opportunity.

Contaminated ash grants no growth bonus. It can poison soil or wash into water. Keep the runoff as a consequence. Pumping it would take at least 40 ash units per extract at the current dose and conversion, even with perfect capture.

### Products from contaminated ash

Either base faction can set a Gatherer Flag to **Contaminated ash**. The crew takes only polluted deposits and leaves fertile ash in place. Both kinds share 20 spaces at the flag. The worker checks the exact pollution level at pickup and keeps it through the trip. Storage groups all polluted ash into one separate good. Floodwater can wash deposits away before the crew arrives.

**Folktails.** Choose Sunflower oil at a powered Gristmill. One seed yields one oil. At the Herbalist, select Soap. One two-hour batch uses ten contaminated ash, one oil and one water. It produces four bars and one badwater. The badwater occupies ordinary output storage and needs somewhere to go. This provisional ratio accounts for the pollution in the ash at the same scale as runoff. Untreated ash never goes onto fur or crops.

A Shower can hold four bars. When a visitor starts getting wet, one available bar grants **Clean Fur** (+1 wellbeing) and bubbles unless the visitor already has the benefit. A late delivery waits for another visit. **Wet Fur** works with an empty dish. Clean Fur does not treat poisoning.

**Iron Teeth.** A powered Grease Factory can separate ten contaminated ash and one water into four units of firefighting foam and one badwater in two work hours. The player can still choose Grease. The station accepts up to four units of foam in addition to twenty water. Water alone is enough to send a Warden. Between fires a Warden can fetch foam once the station has enough water stored or on the way. District haulers can supply either good.

When filling a tank at a station, a Warden fits one available foam cartridge. The primed nozzle stays with that worker through interruptions, water returns and saves. It cannot be traded or converted to drinking water. The first accepted shot sprays foam and leaves one real water unit in the tank. Bubbles mark the impact. The Warden first checks for a different flame within reach of the same safe stop. If one is available, the Warden can aim again without walking. Otherwise the Warden looks for a safe approach as usual. That shot costs the water. Each needs a safe arrival and a burning target. If no safe target remains, the worker can bring the water home.

This doubles the shots available per tank. The full water cost includes making the foam. The current experiment gives each shot the same wetting effect as a plain spray. Compare how much survives when a long trip to refill is the limiting factor before tuning these amounts.

**Emberpelts** turn contaminated ash into dry shampoo. A chinchilla-like dust bath offers the same Clean Fur benefit. Develop this after the two base factions.

Keep basic showers and firefighting useful without industrial ash. Tie effects to successful consumption. Recheck canceled deliveries, optional supply, depletion, reload and demolition with the new stock.

## Use fire deliberately

A controlled burn uses the same rules as an accident. Both kinds of spark need fuel on the base level of the object. If the base has burned out, the remaining crown can still catch from nearby flames. A player prepares the perimeter, chooses wind and moisture conditions and decides when to ignite. The tool shows which way the wind is blowing as you turn the camera. The review takes a fresh reading when you release the selection. Downwind exposure is always measured on the map. If the wind changes between confirmation and the first spark, the order expires. The player can review again. Once fuel catches, a turn in the wind is a risk the player has to manage. A well-managed burn can clear dead fuel and produce fertilizer. A poorly prepared one can escape. Compare the benefit with harvesting the wood directly.

Before clicking, hover over the intended burn. Orange shows which objects can take a spark. Violet shows other objects linked by fuel. A wet tree can appear violet because its crown still touches another tree. Try removing the link and check again after the builders finish. The tool counts highlighted objects while the review counts map tiles. One large building can occupy several tiles. The tool warns when the search reaches its limit or the selection is too large to preview. Releasing a large selection still reviews the whole area.

The review also counts ignition points outside response range. It measures from each open Fire Bell or Warden Station entrance and includes height. A station selected for ignition cannot cover its own burn. For sites in range, the review distinguishes points served only by disconnected buildings from those with a district connection and nobody on watch. One keeper on duty inside a covering bell or one Warden on shift at a covering station clears that warning. A keeper who is still walking to the bell cannot sound it yet. A keeper with no participating workplace in the district gets a separate warning. The review checks current workplace permissions again at confirmation. Participation alone does not guarantee an available volunteer. For points covered only by on-duty Wardens, the review also warns when all their stations and packs are out of water. Water on the way does not count. A loaded pack still counts when the station runs dry. Check the volunteers, safe routes, water and firebreaks before lighting.

Where fuel extends beyond the immediate neighbors, the review also reports how many other tiles are linked by fuel. It follows all eight horizontal neighbors and direct vertical contact through crowns and floors. Each tile outside the selection counts once. The search stops at 100 and reports “at least 100”. Wet fuel still counts. A gap breaks this chain, though wind and heat can carry fire across it.

When the full chain fits below the search limit, the review checks for fuel across a one-tile gap from any selected or linked cell. Look two tiles away at the same height, including diagonals. Count each new map tile once and skip anything already linked or selected. The warning suggests widening the break. It does not predict a jump or promise that a wider break will hold. At the search limit, the review leaves out this count because distant fuel might still connect around a bend.

The review checks for explosive and contaminated stock in the selection, on an adjacent tile at the same height (including diagonals), or immediately overhead. It checks the current owner of each exposed fuel cell, including piles of demolition goods. Contaminated goods can expose nearby plants even on clean soil. These warnings do not follow the entire connected fuel chain. A change in the warning at confirmation requires a fresh review.

When selected or adjacent fuel can emit toxic smoke, the review counts living crops and trees within ten horizontal tiles of those sources. Each plant counts once per group. A positive projection along the current wind from any source in range puts it downwind. The search radius keeps the warning local. Pollution can travel farther and wind can change. No plant is guaranteed to survive or die. The dialog checks the current conditions again at confirmation.

## What the first experiment must teach us

Use one tree, an obstacle and an elevated channel. Hot gases should rise, bend with wind and respond to the obstacle. Water should cool what it touches. A damp surface should resist reignition while a hot, dry one can flare again. Smoke should leave a measurable trail of ash.

Compare simple buoyant transport with a pressure-projected fluid solver. Judge visible behavior alongside idle cost, active cost and memory. A building can share one damage state while different surfaces exchange heat. Rendering can supply fine flame detail. The [native water observations](research/native-water-and-fire.md) explain why contact needs a vertical test.

The playground and game should share simulation rules. Keep reusable inspection and capture tools in Timberborn Lab when useful, with no Lab requirement for players. Test first on macOS and keep the design portable across Timberborn platforms.

Heat harvesting, charcoal and Emberpelt tail suppression remain possibilities after the base factions. The [baseline](BASELINE.md) records what earlier builds attempted. [GitHub milestones](https://github.com/Ustice/Timberborn-Wildfire/milestones) track the work.
