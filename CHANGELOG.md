# Changelog

All notable player-facing and release-facing Wildfire changes should be recorded here.

Wildfire uses Timberborn-style four-part versions in `manifest.json`. Manual playtests use the bare version as the GitHub tag. Automated release tags add a leading `v`.

## [Unreleased]

- *Embers on the Wind* fades in as fires spread. Listen for the Wardens joining the score and a shared exhale as the fire dies down. Timberborn’s own music returns after containment. Use the Music slider in Settings to adjust both soundtracks.
- Removed two unused ash textures. Scorched ground and ash still use the same artwork.
- Reduced the work needed to recover from smoke in long-running settlements and to restore burn marks when loading a save.
- Wildfire now does less work to keep track of fire damage when beavers harvest crops or fell trees. We’re still investigating periodic stutter.
- Fixed a possible error when a plant disappears during a check for natural fires. A newly planted crop or tree can no longer take the missing plant’s place in that check.

- Reduced the work needed to add Wildfire to a settlement for the first time. Full terrain and water checks also use less temporary memory.

- Gatherers now check that they still carry the original ash after pickup or reload. This guards against a second load or a change of ash grade.

- Fixed gaps in route checks at tile corners, including diagonal climbs. Beavers now check both sides for fire and smoke.

- Reduced repeated checks when trees grow together or workers plant and harvest crops in large settlements.

- Reduced GPU work as smoke drifts and ash settles. Fire spread, smoke and ash follow the same rules.

- Fixed a missed pulse of heat and smoke when the game saved just as a workshop was ready to vent.

- Farmers and foresters now keep the time already spent delivering ash when you reload a save.

- Fixed a Mac rendering issue that could make Metal skip drawing ash, scorch marks and fertilized soil.

- Reduced the time Wildfire spends checking what can burn when plants are added or harvested in large settlements. On Mac Experimental, a change to one crop no longer forces Wildfire to check every previously verified stump from scratch. The periodic stutter is still under investigation.

- When two Wardens aim at the same flame and one puts it out, the other can move to a new spraying spot without returning for water.

- Fixed a pattern that let one Smoke Fan win every contest for a single plume when two fans ran at 25% and 15% power.

- Fire Bell volunteers now finish walking home after a reload if their workplace recalls them or they can’t collect water. A volunteer who already filled a bucket can still fight the fire if the return tank is demolished.

- Warden Stations show how much water and firefighting foam is on the way. Misting Towers show incoming water too. Stock counts change when the delivery arrives.

- Loose ash now breaks into irregular streaks and flecks across neighboring tiles. Bare ground and different ash grades stay separate.

- **Plan a burn** warns when all on-duty volunteers are beyond the Fire Bell’s 16-tile call range.

- Warden Stations show when an on-duty Warden is away. **Plan a burn** warns when the crew still needs to reach stored water before the first spray.

- If smoke reaches a waiting gatherer or responder, they can step aside when the road home is still dangerous.

- Idle gatherers wait for a safe route back to their flag. Once there, they can retry ash deposits that were cut off by fire on the way back.

- Fires now scorch dirt paths right to the edges. A path laid over an old burn starts clean, with the scorched ground still visible along its sides.

- Wardens who stop to meet a critical need after spraying keep their next refill reservation when they return to work.

- Gatherers with a plant priority now collect loose ash when they have no plant work. You can leave berries selected between harvests.

- Fire Bell keepers, Wardens and Misting Tower operators check their route before heading to work. Select their workplace to find smoke, heat or fire blocking the way.

- Misting Towers conserve water on crowded roads. When the middle tower can clear two smoky tiles on its own, the towers at either end can stay idle.
- Smoke Fans running in sync now take turns on single and double gusts separately. This keeps a short fire from sending all its smoke down one street when both fans have work to do.

- Smoke Fans on different shafts now share a crossing when both can move smoke. At some power levels one outlet used to get every gust. A slower fan can build up to its next stroke while its neighbor moves smoke.

- When smoke cuts off the water supply, Warden Stations can still order foam for the water they have. Carriers check the trip to the foam warehouse and back before setting out.

- Wardens and haulers fetching supplies for a Warden Station now check the route out and back. They try another source if heat, fire or smoke blocks the trip.

- If a Misting Tower operator can’t reach water and get back safely, click the hazard button to see where heat, flames or smoke blocked the trip.

- Two Smoke Fans running at quarter power now take turns moving smoke at a crossing. Previously, one fan could win every gust.

- Warden Stations with water in stock can request foam before reaching their water target if the district runs out of unreserved water.

- Gatherers keep collecting ash when the only bushes nearby are dead and bare or another worker has claimed the remaining berries.

- Overlapping Misting Towers save water when one spray can cover both the shared part of a road and a tile only one tower can reach.

- Smoke Fans at a crossing take turns even when other fans are built across town. The same fix keeps distant Misting Towers from deciding which tower spends water on a shared street.

- Misting Tower operators check the path to water and back before setting out. If the closest supply is unsafe, they look for another. The tower shows **No safe route to water** while the operator waits.

- When a Fire Bell or Warden Station reports a blocked route, click the hazard button to outline the exact tile for five seconds. The Smoke Fan description now explains that it blows at head height.

- When two Smoke Fans blow across the same tile, both keep clearing the rest of their air streams.

- White bubbles follow the Warden’s foam spray from the nozzle to the fire. The second spray is plain water.

- Select a path to see how much loose ash is on it. Hover over the goods row for gathering advice and the time until the next unit decays.

- Loose ash lights up under the cursor and stays highlighted while its panel is open. Fertile ash is pale, contaminated ash is violet and scorch marks stay dark. Adjacent piles keep their own colors.
- The Misting Tower keeps its ash warning visible between gusts so you can hover for gathering advice.
- Scorched ground now shows the terrain through the burn. Pale ash settles in broken patches and takes on the color of the evening light. Fertilized soil still covers the whole planting tile.
- Iron Teeth can build a Smoke Fan under Power. It draws 50 HP at full speed. Aim across a road toward open ground and check for contaminated smoke downwind.
- Fixed a case where a pile of ash could decay twice after saving and reloading. The game now skips the decay scan until the next pile is due to lose ash.
- Misting Towers preserve the drinking water reserve when fire cuts off a water supply. Wardens and mist operators wait for emptying to finish before fetching more supplies.

- Trees now pick up contamination as badwater spreads through the soil and lose it when the soil recovers. Older saves catch up as the simulation runs. Check **Plan a burn** for the contaminated fuel warning.

- Workplaces show just the brigade checkbox until a worker leaves to fight a fire. Gatherer Flags show ash storage and loose deposits. Hover for details. Fertilizer stays in the soil and no longer appears in the flag’s counts.

- Side-by-side buildings now show separate repair icons after a fire. Removing a damaged building used to reveal a neighbor’s existing damage, making the icon appear to jump.

- Press **H** to show or hide Heat view. Change the shortcut under **Key bindings → User interface**. The button now shows the action and current shortcut in the same format as Hide water.

- Fixed a load failure when a settlement changed while Wildfire was unavailable. New plants or logs left behind by a felled tree could prevent Heat view, ground ash and construction safety from starting. Wildfire now checks those changes against the settlement and keeps the saved fire and damage history.

- Wildfire now looks up its shader files in the folder Timberborn actually loaded. Heat view reports a missing compute bundle, and construction sites distinguish unavailable readings from unsafe heat.

- Mark a field or grove once with **Fertilize with ash**. Look for a green preview and gold marks on the plants and soil while the tool is open. Shift-drag previews removal in red. Farmers and foresters can bring ash when planting or visit growing plants later. Gatherers leave the applied dose in the soil through harvest. Select a plant to see its bonus or Shift-drag to stop future deliveries. Existing one-time orders stay one-time until you mark those plots again.

- Folktails can fill buckets from high banks and paths on platforms. Both crews can pour down from any height within their response area. Leave a clear drop beside the path. A burning tree’s own crown no longer blocks water aimed at its trunk.

- Select a stocked building to see whether fire is burning at the base or higher up. A partly wet base can still be on fire. The fuel gauge stays hidden when goods share a tile with the building.

- If a fire is still burning when you reload, a warning appears when you resume play. Select it to jump to the fire.

- The recovery panel now warns when a damaged structure supports something above it. It names an example when possible. **Recheck supports** leaves everything in place, even if the obstruction has gone.

- Folktails and Iron Teeth can rebuild a burned Geothermal Engine on its original field. Builders need the full price again. **Rebuild from scratch** now waits for you to disconnect automation on any supported building so you can plan how to reconnect it.

- **Rebuild from scratch** now works at Lumber Mills, Industrial Lumber Mills, Gear Workshops, Wood Workshops, Paper Mills and Printing Presses. Check the power network before you rebuild. The new workshop keeps the selected recipe and workplace settings. Builders need the full cost again.

- **Plan a burn** warns you during the last hour of work if a Fire Bell or Warden station has someone on watch. A crew already responding may finish after hours. A new call may have to wait until morning.

- Fire Bells and volunteers can now find a bank exactly 16 tiles away even when the water is one tile farther. Volunteers check each bank once per search, which helps around large ponds.

- Wildfire spends less time checking buildings for damage when the damage records are unchanged. A Fire Bell or tank can still close as soon as heat arrives and reopen when it cools if it needs no repairs.

- Wildfire spends less time finding scattered ash deposits and updating the fire, heat and smoke views when a fire covers a small part of the map.

- A Fire Bell now shows returning volunteers alongside keeper and closure warnings. If a worker changes jobs, turning off brigade duty at their previous workplace leaves their new trip alone.

- Wildfire spends less time updating fire and damage records during harvests. When farmers remove a crop, nearby plants can keep their existing records after a live check. Brief pauses remain, including on new maps.

- When a delivery changes only the quantity of a good, Wildfire can reuse the storage building’s fuel definition through harvests and replanting. It still tracks the exact stock.

- Wildfire spends less time checking whether buildings need to close for heat or damage. The biggest savings appear in dense settlements. Short pauses can still occur.

- Wildfire can now check finished buildings that only hold their construction materials alongside trees and ruins. This reduces work on the game thread in dense settlements. You may still see pauses.

- When workers move goods or harvest plants, Wildfire can compare just the affected fuel records. It still checks each plant for changes such as death. Brief skips remain under investigation.

- Wildfire can keep its moisture calculations when a tree grows a new layer above the waterline. Rising water still wets newly submerged branches.

- Wildfire now checks ruins alongside plants on large maps. When scavengers collect scrap, only the affected ruins need a fresh reading. Brief skips can still occur before the first fire.

- Wildfire reuses entity lookups when checking plants and workplace closures, spends less time adding new trees and crops to the fuel map, and uses less temporary memory for water and soil. On large maps it can prepare water and soil effects while checking plants and buildings.

- Folktails bucket markers follow moving volunteers more closely, including when a beaver turns back with unused water.

- Gatherer Flags explain when living plants are keeping all the nearby fertile ash. They also show space reserved for incoming ash and when a plant priority gives other gathering the first turn.

- During a large fire, volunteers and Wardens keep looking for a reachable flame if the nearest 32 are out of reach.

- When smoke cuts off the direct route, a Fire Bell can now find a safe detour via water beyond the first four banks or tank entrances.

- A Fire Bell keeps trying other participating workplaces if the first ones are busy. This also helps when a shallow bank has only one bucket left or the brigade needs a tank trip.

- A free coworker can answer a Fire Bell while the first volunteer finishes a job. If the only available volunteers are more than 16 tiles away, the bell suggests enabling brigade duty closer by.

- **Find a nearby bank** skips water tiles that cannot supply a bucket. If the bank is safe but the pickup is blocked, the Fire Bell explains what to clear. Volunteers can still find a way around smoke when the closest water tiles are occupied.

- With tank backup enabled, a Fire Bell explains when heat or fire damage is keeping spare water out of reach. Choose **Show closed tank** to find the nearest affected tank. The bell still reports its own closure separately.

- Folktails can start a shore trip when their Fire Bell is full if another open bell in the district can take the water back. Burn reviews exclude tanks and bells selected for ignition when checking bucket storage.

- Select a Fire Bell and choose **Find a nearby bank** to check for a bucket pickup before a fire. A blue water marker shows where a volunteer can stand.
- Fire Bells show how many participating workplaces have staff on shift. Fire alerts and burn reviews flag missing crews. If the last staffed workplace pauses during a review, review the burn again before lighting it.
- Reduced the time spent reading water and checking soil and terrain changes on the Mac Experimental build. Regular frame skips still occur before the first fire.
- Fire Bells and Warden stations no longer count toward planned burn coverage while blocked. Selecting a Warden station now explains when heat or fire damage has closed it.
- Select a Fire Bell keeper to see whether they are away from the bell, off duty or unable to call volunteers because the bell is closed or disconnected.
- Folktails can fight fires from shore without a water tank. The Fire Bell holds up to three unused buckets. Select it to see how much water has been returned. Drawing water from tanks still requires your permission.
- Keep a backup before updating. Existing Fire Bells start empty. Older builds cannot read the new Fire Bell inventory. Use your untouched save if you go back.

## [0.1.0.2] - 2026-12-16

### Mac playtest

- Fixed a crash when Wildfire encounters a plant whose harvest counter has gone below zero. Keep a separate save before updating. Older builds cannot read the new record for an exhausted plant if it is written.
- Volunteers keep walking through turns when a fire update leaves the path safe. They check storage before filling a bucket, coordinate returns and can finish walking home after a reload.
- The burn review warns when the brigade lacks a tank set to Water. A building fire can interrupt a grove warning so you can find the building quickly.
- Damaged plants and buildings show scorching. Heat view includes wind direction.
- The burn review warns when a target is within range but nobody is on watch. Warden stations also show when their assigned worker is off duty.
- In Heat view, choose **Dead plants** or **Workshops** to find the next visible source of sparks. The selection panel explains how to prevent ignition.
- Select **Fire** in Heat view to find the strongest visible flame. If the cutaway hides every flame, the legend shows the lowest burning level. Use **Heat** to check for lingering hot spots.
- Lowering the cutaway hides flames, smoke and steam from the hidden levels. Raising it reveals the current fire, even while paused.
- Saplings gain fuel at higher levels as they grow. A young pine can carry a ground fire before it can spread fire through the canopy.
- Placing or selecting a Heat Sensor or Air Quality Sensor highlights the surfaces in its range.
- The Folktails Fire Bell now explains when the keeper is off duty, still on the way, or unassigned. It also flags a blocked entrance.

## [0.1.0.1] - 2026-12-15

### Mac playtest

- Watch fire spread across vegetation and buildings. Inspect heat, smoke and contamination, then plan an isolated burn.
- Staff a Folktails Fire Bell and choose which workplaces may send volunteers. Clean shores take priority. The optional tank backup leaves at least half a tank of unreserved water after each pickup.
- Supply Iron Teeth Warden stations with water and optional firefighting foam.
- Gather fertile ash, fertilize crops and repair damage after a fire.

This prerelease targets Timberborn Experimental on macOS. Start a new settlement or use a separate copy. Keep original saves untouched.

## [0.1.0.0] - Unreleased

### Added

- Initial release package discipline for the Timberborn Wildfire mod.
- Release packaging validates the manifest version, package ZIP version, and changelog entry before reporting a package ready for handoff.
