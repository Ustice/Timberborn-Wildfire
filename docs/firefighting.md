# How well can my settlement fight a fire?

In the Mac playtest, **Folktails benefit from a short trip to the bank. Iron Teeth can bring the water to the fire district before anything catches.** Both can save trees. Select a Fire Bell or Warden station to see what the crew is doing. The highlighted area shows where it can respond if a safe route exists.

| | Folktails | Iron Teeth |
| --- | --- | --- |
| Coverage | 16 tiles from a Fire Bell | 20 tiles from a Warden station |
| Staffing | One keeper can call up to three volunteers from the district | One dedicated Warden per station |
| Water | Clean shore first, optional tank backup | The station holds up to 20 units of clean water |
| Main cost | Volunteers leave their regular jobs | The district supplies the station and can also make foam |

**Can I light a green tree?** Yes, if the base has dry fuel and the tree has cooled. In **Plan a burn**, look for orange targets. Violet marks connected fuel, so a tree with a wet base can still catch from a burning neighbor through its crown.

**Can fire cross a canal?** Yes. In Mac .302 simulations, smoke crossed a two-tile canal first. In some runs the Iron Teeth farmhouse on the far bank then caught fire. **Plan a burn** counts fuel across one-tile gaps, but heat can travel farther. Keep a route to the far bank clear of smoke.

**Before you light the fire**, check the warnings in **Plan a burn**. If nobody is on watch, check the path from the post to a District Center, staffing and working hours.

- **No volunteer in range?** Allow brigade duty at a workplace in the bell’s district. A volunteer must be within 16 tiles of the bell when called. Try a closer workplace or wait for someone to return.
- **Nowhere to return unused buckets?** Make room at an open Fire Bell or set a connected tank to **Water**. A full tank qualifies. Clearing its filter rules it out even while it holds water. The review excludes bells and tanks you plan to ignite.
- **Wardens still need to reach stored water?** Check the station’s water supply. Wait for the Wardens to arrive and review the burn again. An on-duty Warden with a loaded pack can respond from outside.

Both crews can throw water up to two levels above the path. During a large fire they check up to 32 burning cells at a time. If the nearest flames are too high, give the crew time to find a lower part of the fire. A path up the hillside can put more of the fire within reach.

**Can a beaver still enter a closed building?** Yes. A fire closure stops work, but a hungry beaver can still walk into a hot farmhouse to eat. Keep food near a safe route and check the building itself for heat. A clear entrance doesn’t mean the room is safe.

## Keeping a street clear

As Folktails, open **Water → Misting Tower**. Rotate the tower so its outline crosses a busy path. Smoke can settle on the six marked tiles, so keep the strip away from crops if the smoke might be contaminated.

One operator fetches up to four water and sprays when the street gets hot or smoke can settle. Each spray costs one water. Mist already in the air can still settle smoke after the shift ends. When work starts again, the operator has to get back inside before the tower can spray.

If you see **No safe route to tower**, the operator is waiting for heat, flames or smoke to clear. Click the hazard button to see where the path is blocked. Keep the approach away from the spray strip so the operator can reach the tower when smoke rolls in.

**District water reserve** limits this tower. It counts unclaimed water at open public sources across the district. With a reserve of 115 and 116 available, an empty tower can request one unit. At 115 or below, even a full tower pauses.

If the operator is back at work but the tower is still empty, look for **Protecting water reserve**. Increase the water supply or lower the reserve to let the operator refill.

Beavers can still drink and haul water below that limit. Set the reserve on each tower you want to limit. To keep the brigade off drinking water too, leave [tank backup](#when-the-river-dries-up) off at each Fire Bell.

On a cool street, mist already in the air gets the first chance to settle smoke. Where two towers overlap, a single spray can cover the whole plume and save a unit of water on Mac .150 and later. Both towers can still spray to cool hot tiles or reach smoke at opposite ends of the street.

If the operator stops fetching water, select the tower. It needs at least one unflooded ground tile at its own level. A path on a platform won’t catch ash.

On Mac .149 and later, **No safe route to water** means the operator couldn’t find a safe round trip. Starting with .154, click the hazard button to see where heat, flames or smoke blocked the walk. Smoke can close the return path even after the fire goes out. A missing path alone gives no marker.

Keep a water tank on the same side of the crossing as the tower. The operator checks other sources before waiting for the route to clear. Fire can still spread across the path after a trip starts.

Select a path to check for loose ash. Hover over the goods row to see when the next unit decays. A pile of three units is full. A full pile or ash of a different contamination level can stop more smoke from settling on that tile. A nearby Gatherer Flag can clear it. Check both ends of the path before relying on a clear crossing.

As Iron Teeth, open **Power → Smoke Fan**. Give it at least two clear tiles and connect it to a power network. At 50 HP it pushes smoke at full speed. With less power it moves less smoke.

**Check the height.** A fan takes in smoke from the tile in front, one level above its base. On level ground it moves smoke at head height, but [smoke at a Warden’s feet](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-21--a-blocked-route-at-dawn) can still block the path. Check both levels in **Smoke** view. The fan leaves heat in place.

On Mac .284 and later, select **Blow smoke upward** to lift smoke above the intake. Leave room above it and check any higher walkways downwind. Clear the checkbox to blow forward again.

The arrow marks the end of the air stream, up to seven tiles away. Walls, ceilings and high water can shorten it. If the arrow disappears, select the fan to check for a blockage. Pause a fan with a blocked outlet to free up power.

A fan can also stop when the machinery gets too hot. If you see **Closed: unsafe fire heat**, the fan stops drawing power until it cools. Leave it switched on to restart automatically. The arrow still shows where smoke will go when the fan restarts.

Aim across a busy path toward a spot beavers rarely cross. A Warden can take a shortcut over open ground on the way back. Check the outlet and nearby routes in **Smoke** view when the wind changes. At a junction where two fans blow across each other, check both outlets. Either fan can move the smoke. If it blows onto the return route, try pausing the fan.

### Using an Air Quality Sensor

Place the sensor within two tiles of the crossing at path level. On a raised walkway, a sensor two levels below the path can miss smoke at head height.

If the fan shares a wheel with a workshop, connect the sensor to the fan. The default **Smoke density** setting switches the fan on at 3 and frees up power when the reading drops below 3. In a [warehouse fire](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-21--sharing-a-wheel-during-a-warehouse-fire), the workshop ran faster with this setup. We measured the same amount of smoke near the fan as when it ran continuously.

The default **Smoke density** threshold can miss thin contaminated smoke. To catch it, try **Smoke contamination** at **1 or higher**. That setting ignores clean smoke.

Keep a **Misting Tower** staffed where quick responses matter. Switching it off sends the operator away. By the time a sensor calls someone back, the smoke may already have crossed the path. Use the water reserve to limit spending while keeping the operator on duty.

## Reading the fire

Press **H** or click the Heat view button beside the other view controls. The arrow shows which way the wind blows. Lower the cutaway to check beneath platforms.

- **Heat** shows hot tiles. Flame markers show where a fire is still burning. Even after the flames go out, heat of 2 or more can block a firefighting route. Construction waits while any part of the site is burning or has heat of 5 or more.
- **Smoke** shows smoke density in blue. Purple outlines mark contaminated smoke. Any contamination or a density of 3 or more can block responders.
- **Fire risk** shows spark risks, coverage and potential water pickups for Fire Bell volunteers. Check amber posts for missing staff or water.

**The path looks clear but the crew takes a detour.** Raise the cutaway one level above the path. Responders check both foot and head height. In a [warehouse fire](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-20--restocking-during-a-warehouse-fire), smoke reached 5 at head height while the path below read 0.

Press **H** again to close the view. To choose a different key, go to **Key bindings → User interface → Toggle heat view**. Hover over the button to see the current shortcut.

## Protecting a grove

Select a tree beside a workshop and look for **Tended by**. A staffed Forester can cover wild and planted trees and bushes. A Lumberjack Flag covers marked trees in reach. A Gatherer Flag covers bushes its crew can gather.

After one working hour, **Managed by** means the base of the plant is less likely to catch from a little heat. A hotter fire can still ignite it, especially in the canopy. Spread crews out to cover more ground. Overlap helps when one crew leaves, but the benefit only applies once.

**Dry thorns** burn fast. Fire can run along a patch and send smoke across the escape route before the first tile clears. Check the wind and leave a gap between the patch and the grove. Partly burned thorns still hurt beavers and block irrigation. Bots can clear them without lighting a fire.

## Preventing workshop fires

On Mac .284 and later, a working Smelter can send smoke across an elevated path even when nothing is on fire. Other workshops with a chimney and a fuel-burning recipe can do the same. Press **H**, choose **Smoke** and check the route at foot and head height. Timberborn’s chimney puff shows the workshop is running. The blue tiles show where the smoke can affect beavers.

Use **Fire risk → Workshops** to find Smelters at risk in either faction. As Folktails, check Grills and Bakeries too. These workshops can throw sparks when they're dry, staffed and ready to produce. Fire can spread to other buildings even when they're idle.

Pause a workshop to prevent sparks there, or wet its floor. A Bakery with a full bread inventory can start work again as soon as a hauler makes room for another batch.

Once the bakery catches, get water to the burning floor. Wheat flour burns immediately and can explode if the fire uses up the fuel on a burning tile. The same risk follows flour into a warehouse or a pile of recovered goods. Explosives and fireworks can explode as soon as they burn.

## Folktails

**Click the fire warning to find the fire.** It describes the watch when the fire started. The warning can still be visible after a quick response. For live information, select the nearby Fire Bell. If a volunteer has already set out, choose **Show volunteer** to follow the trip. The brigade responds automatically.

The keeper stays at the bell to call volunteers. Select the **Fire Bell** to see bucket markers above its runners. An empty outline means the bucket is empty. A blue fill means the worker has water. If two volunteers share a path, their markers spread apart.

The bell lists only active trips. **1 fetching · 2 delivering** means one volunteer is heading to water and two have full buckets.

**Water at bell 0/3 (+1)** means the bell is empty and one bucket is on its way back here. The count changes to **1/3** when the volunteer deposits it. A volunteer may return water to another bell or a tank if the original destination fills up.

Click **Show volunteer** to find a runner even in smoke. The panel tells you whether the beaver is fetching water, delivering it or bringing an unused bucket back. Their regular workplace stays the same. When you deselect the crew, look for **yellow buckets with a dark zigzag**.

Select a participating workplace to see how many assigned workers are away on brigade duty. Its **Show volunteer** button takes you to one of its own workers. The count clears when the last worker finishes the trip.

If **unsafe heat** closes the bell, adding workers will not get it ringing again. Check Heat view and consider a second bell beyond the same fire's reach. Once the first bell cools, check for damage and make sure its keeper has returned.

Choose **Find a nearby bank** to mark a pickup within 16 tiles of the bell. A dry path along a bank or on a platform works. Leave the water tile directly beside it open all the way down. If the bell reports a blocked pickup, check for a structure in the water. Try again after clearing a tile or opening a different bank.

**Try a catwalk.** Run a path three levels above a pond. Leave clean water open on one side and protect trees on the other. A volunteer can fill and pour from the same tile, even as the water level falls. Both crews can pour down any number of levels within their response area. A roof blocks the drop.

Walk the route in your head from a workplace to a clean bank, then from the bank to the trees. A bell beside the forest can still leave a volunteer with a long walk. Try opening a path to a nearer stretch of river that will stay deep enough through drought. If smoke blocks the direct route, the keeper can keep looking for a way around it via a farther bank or an authorized tank. Give the search a few moments with the game running. A pond beside a side road can do two jobs. It can supply the water and give volunteers a way around smoke on the main road.

- **The bell is quiet.** A keeper can be assigned but off duty. The bell needs someone inside during their working hours. Check the panel for a blocked entrance or a keeper who has yet to arrive. Select nearby staffed workplaces in the same district and enable **Allow fire brigade duty** at the ones that can spare workers.
- **The alarm sounds but nobody leaves.** Volunteers need to be within 16 tiles of the bell when they set out. The bell counts staffed workplaces throughout the district, so workers can be on shift but too far away. Try enabling brigade duty at a closer workplace. A free coworker can take a trip while the first worker finishes a job. If nobody answers, the bell tries other participating workplaces. Enabling several nearby workplaces helps even when there’s only enough water for one bucket.
- **Volunteers need somewhere to return water.** The Fire Bell can hold up to three unused buckets, so volunteers can work from shore without a tank. If the bell fills, volunteers can use another open Fire Bell in the same district. Even a bell with its keeper off duty can take returns. The district can use the water or you can connect a tank set to **Water**. Leave drinking water backup off to keep tank water in reserve.
- **Volunteers cannot fill a bucket.** Check the path to the bank and keep a little over 0.2 m of clean water in the pickup tile.

Select the bell to see how much returned water it holds. Volunteers prefer a reachable store with space. If a return destination closes before pickup, a volunteer may turn back empty and try again. After pickup, a volunteer keeps any unused water until a safe place to put it away becomes available.

### When the river dries up

Select a finished Fire Bell and enable **Allow tank water as backup** if you can spare drinking water. This setting starts off at each bell. If no volunteer can make a shore trip and nobody is already responding for that bell, it can send one volunteer to a reachable district tank. A full tank can supply a bucket because taking one unit makes room to return it.

A 30-unit tank needs at least 16 unreserved water at pickup. With 16 in stock and one already promised to a hauler, the volunteer walks home empty. With all 16 available, the volunteer takes one and leaves 15. Other workers can still drink or haul that water. Turning off backup stops new withdrawals. A volunteer already carrying a bucket can still throw it or return it.

**A tank can have water and still be closed.** With backup enabled, select the Fire Bell. If no open tank has spare water, look for **Show closed tank**. The button shows the water level and moves the camera to the nearest tank in the district that has enough water but is closed by heat or fire damage. The bell and the tank can both be too hot. Once the fire cools, check each for damage. An open tank still needs a safe route from a volunteer’s workplace.

**Keep the water close.** In a [Mac playtest with the same dry crossing](../scripts/qa/season/README.md#drinking-water-during-a-fire), volunteers used other banks first. Enabling backup gave them three extra pickups from tanks. They threw two of those buckets and returned one. The last flame disappeared sooner, but the same 81 trees died either way. In a separate settlement with a filled pond nearby, one shore bucket stopped the fire before it spread with either setting.

In [one settlement with two copies of the same crossing](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-14--clearing-smoke-after-burnout), the nearby basin made the difference between losing 81 trees and losing none. One volunteer put out the pine two fire steps before it would have spread. The others returned their water.

The margin was narrow. In [128 replays with different fire seeds](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-15--timing-a-bucket-and-replaying-five-warden-shots), one bucket at the recorded time put out 83 fires by step 60. Four steps earlier it put out 115. Four steps later it put out 34. Those replays assumed the bucket arrived on time.

## Iron Teeth

**Check the station before lighting a late burn.** In the last hour of work, **Plan a burn** warns you if a staffed post covers any of the selected sites. Both factions get this reminder. A Warden can finish a trip after hours, but a delivery that arrives after the shift ends can sit unused until morning. In [two trials at the same oak](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-18--water-three-steps-after-closing), the stocked Warden put it out just as the empty station in the other trial received its first water. The second oak was still burning when we stopped watching 51 fire steps later.

If the station is waiting for water, extending the workday can buy time. It costs the whole settlement free time. [At the same oak](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-19--reopening-a-warden-station), adding an hour before closing put the fire out at step 16. Adding it after closing brought the Warden back, but the spray came at step 33. With normal hours the oak was still burning at step 60. Leave time for the Warden to return and load the pack.

**Watch the spot after the first spray.** In a simulation with three pines across a one-tile canal, one spray put out a flame at the base of the farmhouse. The same spot caught again three fire steps later. Check **Heat** before pulling the crew away.

**Let the Warden get into position.** Put the station near the grove. Between jobs the Warden waits inside, close to the water. Before a planned burn, select the station. If the panel says the Warden is on duty but away, give them time to reach the station. A worker [starting farther away](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-19--when-the-warden-starts-away-from-the-station) with an empty pack must walk back to fill it. A Warden already carrying water can head straight to a safe spraying spot.

In a [Waterfalls playtest](../scripts/qa/season/README.md#how-much-forest-did-the-warden-save), a Warden waiting inside put out a nearby pine with one spray before the fire spread. With the same station paused, 134 pines lost their log yield by dawn.

**Water target** starts at one unit. Try five for a grove and check how much has arrived. Copying station settings copies the target on Mac builds 0.1.0.139 and later. Lowering it leaves existing stock and deliveries in place. The Warden can fetch supplies. District haulers can help on Mac builds 0.1.0.145 and later. Check **Prioritized by haulers** to give large orders a boost. If the Warden spends the emergency fetching water, shorten the trip from storage or raise the reserve ahead of time.

The Warden and haulers sent by the station check both legs of a water or foam trip before reserving supplies. If the nearest source is unsafe, they look for another. An empty station can show **No safe route to water**. Click the hazard button to see the blocked tile. Keep an alternate supply on a different road. Smoke can still move onto a route after a carrier sets out.

**Keep the entrance clear.** If heavy smoke reaches the door just as a Warden arrives, the Warden looks for a safe way out. Water waiting for pickup stays at the station. A Warden bringing water back keeps it in the pack.

**Can two stations cover the same fire?** Yes. If two Wardens are aiming at the same flame and one puts it out, the other looks for a new target within reach. If the next flame is out of reach, a Warden at a safe spraying spot can look for a route to another fire within station range.

**Where did the unused water go?** A Warden who runs out of targets can bring the water back to their own station. If the station is full, the water stays in the pack for the next alarm. If you pause the station and the Warden loses the job, the former Warden looks for district storage. Keep a tank with room for water on a safe route.

Warden gear buys one extra fire step before a burn injury, the same protection Wet Fur gives a volunteer. The two benefits do not stack. A Warden still needs a safe route through the smoke.

A Grease Factory can turn contaminated ash and water into **Firefighting foam**. The first shot spends the cartridge. If another safe target is available, the Warden can spend the water on a second shot before heading home. A safe path beside several burning trees can let the Warden reach two from one spot. Each hit wets the target as much as a plain spray. Consider foam where the trip back to the station is long.

Keep a few cartridges in storage before a drought. A station with two water and a target of five normally asks for three more water first. If the district runs out of available water or the carrier can’t reach it safely, the station can request foam for the water it already has. Keep the foam warehouse on the station side of a smoke-prone crossing. An empty station still needs water for its first spray.

In [two trials with five burning oaks](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-15--what-does-one-foam-cartridge-buy), all five trees survived to dawn both times. One Warden drew five units of water from the station. The other used four and a cartridge. Producing the cartridge costs water too. The plain trial included a smoke detour, so the difference in travel time cannot tell us how much faster foam makes the crew.

## What to do with ash

Pale patches are fertile ash. Violet patches are contaminated ash. Hover over a pile on bare ground to light it up, then click to keep it selected. The panel shows how much is left and when the next unit will disappear. Fertile ash loses one unit every 15 days and contaminated ash every 30. A dark scorch mark can remain after gatherers clear the pile.

**Can badwater spoil ash?** Yes. When the soil under loose fertile ash becomes contaminated, the pile turns violet. It stays contaminated even after the soil recovers. Ash on clean ground stays fertile beside the same river. If water covers the pile, it can wash the ash away.

To get contaminated ash, look for dry trees whose roots have been exposed to badwater. **Plan a burn** warns about contaminated fuel in or near the selection. Check the wind before lighting it. Toxic smoke can leave violet ash downwind, even on top of an older fertile pile.

Select a stump or path to see loose ash on that tile. Hover over the ash row to check its decay time. Removing the stump leaves the ash on the ground.

A **Gatherer Flag** with no priority collects both kinds of loose ash. After each ash trip, workers get a chance to gather plants. With **Berries** selected, gatherers can still collect ash between harvests. Choose **Fertile ash** or **Contaminated ash** to collect only that grade of ash. If it runs out, workers can still gather plants. A gatherer already carrying ash finishes that delivery when you change the priority.

Hover over **Ash storage** for the number of units of each grade at the flag. The flag skips fertile ash beneath living plants and ash worked into the soil.

Use **Find fertile ash** or **Find contaminated ash** to visit a loose deposit. Click again if the first one is out of reach.

**Ash storage full?** Both kinds share 20 spaces at the flag. Set a reachable warehouse to accept a grade the flag already holds. For example, if the flag holds 20 contaminated ash, haulers need somewhere to take contaminated ash even when you've prioritized fertile ash.

If you demolish a flag or change a warehouse filter during delivery, the gatherer looks for another safe destination. A warehouse switching to ash needs its previous goods cleared first. If the gatherer has nowhere to deliver, look for a recovered goods pile near the worker.

**Fertile ash** starts helping as soon as it settles at a growing plant’s roots. Each unit that decays reduces the bonus. When the last unit disappears, the bonus ends. Marked plots still request fresh ash. Choose **Fertilize with ash** in Fields or Forestry and drag over a planting area, crop, tree or bush. Open the tool again to see maintained plots in gold, even between harvests. On stacked farms, lower the cutaway to see the floor you want.

Farmers and foresters bring one unit of fertile ash when planting or visit growing plants later. Clean ash already on the ground counts. Check the nearby farmhouse or forester for deliveries and district supply. Workers replenish depleted soil after harvest without a new mark. Gatherers leave the applied dose in place.

**Fertile ash storage blocked** means the only unclaimed ash is in closed storage. Check the Gatherer Flags and warehouses that hold fertile ash. The farmhouse or forester counts it again once storage reopens. A worker still needs a safe route.

Shift-drag to remove marks or select a plant and choose **Stop fertilizing**. The existing bonus lasts until the ash is gone. Older saves keep their one-time orders. Mark those plots again to maintain them.

Select the plant after delivery to see its growth bonus. One unit gives **+3.3%** and three give **+10%**. In a [Folktails field test](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-19--from-a-warehouse-fire-to-a-carrot-field), a farmer took ash straight from a Gatherer Flag and a gatherer refilled it before dawn.

**Contaminated ash** can pollute soil while the pile is still there. Once the last unit decays or is gathered, that source stops. [Polluted soil recovers gradually](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-20--the-last-unit-of-ash) if nothing else is polluting it. Collect the ash before a flood washes it into the water. Each faction can process ten units with one water. Leave room for one badwater at the workshop.

- **Folktails** also need sunflower oil. Press one seed at a powered Gristmill, then select **Soap** at the Herbalist. A batch fills the Shower’s four-bar dish. The Herbalist can store eight batches, including eight units of Badwater. Staff a Hauling Post to deliver soap from a warehouse. If the Herbalist’s output fills up, set a Small Tank to accept Badwater. Look for bubbles and **Clean Fur** (+1 wellbeing). A bar delivered during a wash waits for the next eligible visitor. An empty dish still gives Wet Fur.
- **Iron Teeth** can select **Firefighting foam** at a powered Grease Factory. One batch makes four cartridges. Check that a Warden station has water too. Foam lets a Warden spray twice on one fill.

## Protect a warehouse with a floodgate

Either faction can try this. Give the water a short, clear route to the floor you want to protect. On level ground, try a small reservoir across the road from a warehouse. Face its floodgate toward the entrance. Give the water somewhere to drain so it won't leave the district flooded.

1. Select a **Heat Sensor** and check that its gold outline reaches the warehouse. It measures up to two tiles away along each axis, including vertically.
2. Use the default **Exposed heat** setting. It signals when the reading reaches 6 or higher. Connect the sensor to the floodgate. Set the normal height to hold the water back and the automated height to let it through.
3. Test the route with a short manual release before you need it. Watch where the water actually goes. A wet street can leave the floor beside it dry, and water on the ground won't directly wet an upper story.

A [warehouse trial](TEST_PLAN.md#can-a-floodgate-protect-the-warehouse) caught the first flame before it spread. The sensor switched off as the building cooled, but water kept moving down the street. Plan for that extra water and check that the reservoir can refill before the next alarm.

**Check the whole floor.** In our [timed releases](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-19--when-water-reaches-the-first-flame), water put out the fire at one corner just as the next tile caught. That tile was outside the Heat Sensor’s range. The sensor switched off while the warehouse was still burning. Select the warehouse and check **Heat view**. If you see **Base partly wet and still burning**, try feeding water from another side. Move the sensor or add a second one if its outline misses part of the building.

## When the fire keeps spreading

On the development branch, select a finished Fire Bell or Warden station and click **Show fire** to visit the nearest flame in range. Watch the tile count while the crew works. A burning treetop and trunk on the same tile count once. A fire can spread faster than a Warden can refill. In [one dry forest](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-16--can-one-warden-save-the-waterfalls-pines), five sprays put out five flames, but the same 134 pines lost their logs as when the station was paused. The Warden still had 15 water at the station when the approach became unsafe.

Leave a safe place to stand. Both crews look two tiles out from a flame first. A diagonal or adjacent tile can work in a narrow street. They can reach a crown up to two levels above their feet.

Select the Fire Bell or Warden station. If you see **Show smoke on route** or another hazard button, click it to visit a spot that stopped the crew. Open **Heat view** and check the indicated level. Smoke one level above a clear path can still block a beaver. If there’s no button, check that the path connects all the way to a safe throwing spot.

Try building a parallel path that joins the road on both sides of a narrow crossing. Even a three-tile side path can give a Warden room to go around one smoky tile. Leave more room if smoke tends to drift across both lanes.

The pine and oak trials used different terrain and fires, so their results cannot rank the factions.

## Getting a workshop running again

Both factions can rebuild damaged Smelters, Gear Workshops and Wood Workshops. The Folktails can also rebuild Lumber Mills, Paper Mills, Printing Presses, Bakeries, Grills and Herbalists. The Iron Teeth can rebuild Industrial Lumber Mills and Grease Factories.

Select the damaged workshop. Wait until the fire cools, everyone leaves and pending pickups and deliveries finish. Check for anything built on top and disconnect automation before rebuilding.

If ingredients or finished goods remain, **Set goods aside and rebuild** puts them in a nearby pile. Leave space for the pile and protect it from further fires. An empty workshop offers **Rebuild from scratch**.

Look at the highlighted power network. If the workshop is the only link between an engine and the rest of the district, build a bypass with Power Shafts first. The connection through the workshop disappears during construction.

Both options remove the old workshop immediately. Check the price and path access first. Builders must deliver the full cost again. The new workshop keeps the recipe and workplace settings, including the pause setting. It loses the unfinished batch and fuel already in use. Reconnect any automation afterward.

**Materials sitting in rubble?** Check for storage that accepts them. Builders need somewhere to put recovered goods even when a nearby construction site needs the same materials. In our [Grease Factory trial](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-21--rebuilding-the-herbalist-and-grease-factory), setting two empty piles to accept metal blocks and treated planks got construction moving again.

If the rebuilt workshop has workers and ingredients but stays idle, select it and check **Network power supply / demand**. The shafts can reconnect while the engines are still out of service.

For a small comparison of your own, follow the [private playtest instructions](release/playtest.txt) on a separate save. Change one thing at a time and count surviving trees at dawn.
