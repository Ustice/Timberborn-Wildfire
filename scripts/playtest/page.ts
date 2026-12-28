import { github, playerZip, type Release } from "./channel";

const highlights = new Map([
  ["0.1.0.298", "When a Fire Bell volunteer needs a new target, they now skip flames too high or too far from work before checking routes. Try a large fire on a hillside. If another beaver puts out the first target, watch whether the volunteer can use the same bucket farther along the slope."],
  ["0.1.0.297", "When part of a large fire burns out, Wardens and Fire Bell volunteers can now move on to farther flames without repeating the nearest group. Try lowering the cutaway beneath a burning canopy. If all flames are hidden, the Heat legend should tell you which level will reveal the first one."],
  ["0.1.0.291", "Select a Fire Bell during a fire. If volunteers have nowhere to return unused water, the bell now explains that even with tank backup enabled. You can still locate a blocked route when another volunteer can’t find water."],
  ["0.1.0.290", "When a hauler takes the last space in a tank, a volunteer or former Warden can stop the trip early and look for another store. Select a former Warden to see whether the water is waiting for storage or on its way back."],
  ["0.1.0.289", "Wardens now check the station entrance again before picking up or returning water. If thick smoke reaches the door, watch where the Warden retreats. On a large map, check for stutters as smoke spreads from a working Smelter."],
  ["0.1.0.288", "Pausing a full station after a Warden returns no longer strands unused water in the pack. Try a planned burn on dry thorns away from the settlement and check which way the smoke travels. Select a nearby tree to see which crew manages it."],
  ["0.1.0.284", "Fuel-burning workshops now release warm smoke while they work. Press H and choose Smoke to check raised paths downwind of a Smelter. As Iron Teeth, select Blow smoke upward on a powered Smoke Fan and check where the plume goes."],
  ["0.1.0.145", "Iron Teeth haulers can now bring water and foam to Warden Stations. Try raising the water target with a Hauling Post nearby. Watch the incoming delivery while the Warden stays on watch."],
  ["0.1.0.144", "Try two Misting Towers along the same road. When smoke drifts into the overlap, the second tower lets existing mist catch it before spending more water. Heat can still trigger a fresh spray."],
  ["0.1.0.139", "Iron Teeth Warden Stations now copy the water target. Set it to five, create another station with settings and check its order. Try pasting a different target while water is on the way."],
  ["0.1.0.134", "A full Gatherer Flag now names the ash filling it. Hover over the count for storage help. Haulers need a warehouse that accepts the ash already at the flag."],
  ["0.1.0.133", "Try aiming a Smoke Fan into a wall or a Misting Tower over water. Move the preview back to a clear street and check that the warning disappears."],
  ["0.1.0.130", "Can you spot scorched roofs and trees at settlement zoom, both in daylight and after dark? Zoom in to check the bark, boards and painted trim."],
  ["0.1.0.129", "Select a Fire Bell while a volunteer brings unused water back. The (+1) beside Water at bell means one bucket is on the way. Try Show volunteer after reloading."],
  ["0.1.0.127", "Look at a burned grove in daylight and at night. Can you tell loose ash from scorched soil at normal zoom? Try gathering a patch and check what remains."],
  ["0.1.0.126", "Iron Teeth can build a Smoke Fan under Power. Connect 50 HP and aim across a path toward open ground. Check for contaminated smoke downwind. Keep a save from before placing the fan if you switch back."],
  ["0.1.0.116", "Gatherer Flags now count and collect ash inside the highlighted area. Leave priority unset in a burned grove to check that workers keep collecting without an idle warning between trips."],
  ["0.1.0.115", "Select a Fire Bell during a fire. It now lists only active trips. Compare the returning volunteers’ blue buckets with Water at bell, which counts water already stored there."],
  ["0.1.0.114", "Watch off-duty beavers near fire. They check their walks for danger and can leave a risky spot before their usual wait ends."],
  ["0.1.0.112", "Listen to a fire up close and zoom out. Hover over a good at the Herbalist or another workshop to see its fire hazard."],
  ["0.1.0.111", "Shower bubbles drift up from the fur and pop independently. Watch a wash with soap, try pausing, then check an ordinary shower without soap."],
  ["0.1.0.110", "Click loose ash to check its grade and amount. Rebuild a cooled building with stock and find the goods in a nearby pile. Fire risk shows wind streaks and post counts. Burned plants leave dark ground beneath pale ash. The Shower preview explains soap."],
  ["0.1.0.109", "Hover over the storage bar of a warehouse or tank to check fire hazards. Try switching from contaminated ash to a water tank."],
  ["0.1.0.108", "Gatherer Flags clear the idle warning when an ash trip starts. Press H for Fire risk, coverage and water access. Set brigade duty in Global view → Workplaces. Copy Settings includes brigade duty and tank backup."],
  ["0.1.0.107", "Press J to fade smoke and flames together. Press H to open Heat or Smoke. Gold markers show active flames. Purple outlines mark contaminated smoke. Hover and lower the cutaway to check the road below."],
  ["0.1.0.106", "Worked soil turns brown across the whole tile. Loose ash is pale gray. Hover over the Fire Bell status for staffing and range, or the tank checkbox for its reserve rule. Check the shorter Warden, farm and shower panels too."],
  ["0.1.0.105", "Check the shorter Gatherer Flag panel. Hover over Ash storage for the breakdown. Workplaces show a count when volunteers are away. Adjacent damaged buildings now show their own repair icons after cooling. Press H to check Heat view."],
  ["0.1.0.104", "Press H to show or hide Heat view. Try opening it with the mouse and closing it with H. To change the shortcut, find Toggle heat view under Key bindings → User interface. Hover over the button to check the new key."],
  ["0.1.0.103", "Wildfire can now recover when a tree was cut while the simulation was unavailable. Load a copy of the affected settlement, check Heat view and look for ash on burned ground. Save under a new name and reload."],
  ["0.1.0.102", "Fixed a startup failure when new plants or other settlement changes were missing from Wildfire’s saved records. Try a copy of the affected save. Check Heat view, look for ash on burned ground, then save under a new name and reload."],
  ["0.1.0.101", "Try dragging the fertilizer brush across mature crops. Check that a farmer carrying ash when you save can plant the same plot after loading. Wildfire can now find its shaders in a renamed mod folder. If files are missing, Heat view explains how to fix the installation."],
  ["0.1.0.97", "Try a path on platforms above a burning pine. Both crews can now pour down onto the trunk through the tree’s own crown. A separate roof still blocks the drop. Folktails can fill from clean water on the other side of the path."],
  ["0.1.0.95", "In Plan a burn, compare a living tree on dry ground with one beside water. Orange marks a possible spark. If every target is wet at the base, the tool now explains why. You can check this without lighting a fire."],
  ["0.1.0.94", "As Folktails, make a new save just after a volunteer throws water. Reload and check the Fire Bell. The volunteer should still count toward the crew while walking home empty."],
  ["0.1.0.93", "Select a stocked warehouse during a fire. Check where the flames are after water reaches one corner. The panel can show a partly wet base that is still burning, without counting stored goods as building fuel."],
  ["0.1.0.92", "Load a save with a fire in progress and unpause. Select the red warning to find the fire. If volunteers were carrying water, check the Fire Bell for their progress."],
  ["0.1.0.91", "Reload during a shore pickup after a tank stops accepting Water. Watch the volunteer return empty to work if the tank still refuses the bucket. Other volunteers can use the Fire Bell for returns."],
  ["0.1.0.90", "If a volunteer turns back with a full bucket, select the beaver or Fire Bell. Look for a message when smoke, heat or flames blocked the throw. The route button should disappear when the spot clears."],
  ["0.1.0.89", "Select a fire-damaged home or platform that holds up a path. Look for a warning naming the path. Recheck supports should leave both intact. Compare with a damaged building that stands alone."],
  ["0.1.0.88", "Try rebuilding a burned Geothermal Engine. Check that it powers nearby workshops again. If a building has automation connections, disconnect them before you rebuild and reconnect them afterward."],
  ["0.1.0.87", "Try rebuilding a damaged mill or Printing Press. Check the price and power connections first. Save after the first delivery, then reload and check the recipe and worker settings when construction finishes."],
  ["0.1.0.2", "This build addresses a crash during plant harvesting, volunteers circling corners and interrupted return walks. It also adds clearer burn warnings and Heat view controls."],
  ["0.1.0.3", "Fixes a reload failure when a gatherer was carrying ash and the flag was demolished. If no safe storage is available, look for a recovered goods pile near the worker."],
  ["0.1.0.4", "Gatherers now check the warehouse filter again on the way back. If you switch the warehouse to another good, they look for another destination or leave a recovered goods pile."],
  ["0.1.0.5", "A Bakery spark now leaves time to fight the fire. Wheat flour can explode when an already burning tile runs out of fuel. Check the stock warning and get water to the burning floor."],
  ["0.1.0.6", "Rebuild a damaged Smelter, Bakery or Grill once it cools. Make room in storage so haulers can clear it. Builders need the full construction cost. Your recipe and workplace settings carry over."],
  ["0.1.0.7", "Look for the yellow brigade buckets with a dark zigzag. Select a beaver to tell the keeper from a volunteer and follow a bucket from pickup to return. The Fire Bell now distinguishes a heat closure from a missing keeper."],
  ["0.1.0.8", "Gatherers collect loose ash without a flag priority. Pick a grade to restrict ash pickups or prioritize a plant to put ordinary gathering first. Fertile ash stays beneath living plants."],
  ["0.1.0.71", "Try a busy district with many buildings. Watch for pauses before a fire and as workplaces close for heat. Save a copy while a workplace is closed. After reloading, check that it reopens when cool unless damaged or paused."],
  ["0.1.0.70", "Watch a busy farm through harvest and replanting. On a copy of your save, reload while workers are harvesting. Check that new crops grow normally and farmers finish their jobs. Let us know if you see pauses or crops that stay marked as burned."],
  ["0.1.0.69", "Try a district with lots of platforms and levees. Watch for pauses as builders finish work or you remove structures. On a copy of your save, pause and dismantle a platform. Check the materials left behind before and after reloading."],
  ["0.1.0.68", "Try a busy district while workers deliver goods and harvest crops. Wildfire now rechecks fewer fuel records after deliveries. Watch for pauses when a warehouse fills or empties, and check its stock after a save and reload. Brief skips can still occur."],
  ["0.1.0.67", "Try a growing forest beside a reservoir. Watch for skips as trees grow and when a badtide arrives. On a test copy, flood the grove and select a tree. Does it show “Wet base”? You may still see skips before the first fire."],
  ["0.1.0.66", "Wildfire now checks ruins alongside plants on large maps. Try scavenging scrap from several ruins at once. Watch for pauses as workers collect scrap and check that the remaining amounts survive a save and reload. Brief skips before the first fire are still under investigation."],
  ["0.1.0.65", "Wildfire spends less time looking up trees and buildings on large maps. Brief skips still occur. Try harvesting trees and rebuilding near a fire. Check that a new workplace opens when it is safe."],
  ["0.1.0.64", "Wildfire uses less temporary memory to track water and soil on Plains. Brief skips still occur. Try a flood or drought and check that fires respond as the waterline moves."],
  ["0.1.0.63", "Wildfire does less work when one tree or crop appears. Watch a growing forest and a busy farm at 3× speed. Please report any pauses, especially whether they coincide with new plants or happen at regular intervals."],
  ["0.1.0.62", "Wildfire now prepares water and soil effects earlier on large maps. Brief skips can still happen. Try a fresh Folktails settlement on Plains at each speed, then select a flooded tree to check when its base gets wet."],
  ["0.1.0.61", "Select a Folktails Fire Bell during a response and choose Show volunteer. The bucket marker now follows the moving beaver more closely. Watch it on a busy path as a volunteer turns back with unused water."],
  ["0.1.0.60", "Select a Gatherer Flag after a fire. Workers collect loose ash automatically. The flag explains when plants keep the ash or take priority. Watch reserved space turn into stock when the gatherer returns."],
  ["0.1.0.59", "During a large fire, volunteers and Wardens now look beyond the nearest group of flames if they cannot find a safe throwing spot. Try a road along the foot of a cliff with a lower section the crew can reach."],
  ["0.1.0.58", "Try a Fire Bell near a smoky road with water on a side path. If the first few routes are blocked, the keeper now checks farther banks and authorized tanks. Use Show volunteer to follow the bucket."],
  ["0.1.0.57", "Enable brigade duty at several workplaces near a Fire Bell. If the first workplaces are busy, the bell now keeps asking others. Try a shallow bank or enable tank backup, then use Show volunteer to follow the first bucket."],
  ["0.1.0.56", "Try a Fire Bell near a workplace with two volunteers. A free coworker can now take a bucket while the first beaver finishes a job. Check the bell for a warning if everyone is too far away."],
  ["0.1.0.55", "Choose Find a nearby bank at a Fire Bell. Volunteers now skip occupied water tiles when looking for a way around smoke. Check for a blue marker at another bank or a warning if every pickup is blocked."],
  ["0.1.0.54", "Enable tank backup at a Fire Bell. If fire closes the only tank with spare water, choose Show closed tank to find it. Check the bell and tank separately after they cool. Both can close during the same fire."],
  ["0.1.0.53", "A full Fire Bell can now send volunteers to shore if they can return unused water to another open bell in the district. Try a tankless brigade and select a volunteer to follow the bucket. Burn reviews also exclude tanks and bells you plan to ignite."],
  ["0.1.0.52", "Wildfire checks terrain and soil changes faster. You may still notice skips before the first fire. Try a fresh Folktails settlement on Plains at each speed and tell us when the skips are most noticeable."],
  ["0.1.0.51", "Select a Folktails Fire Bell and choose Find a nearby bank. Look for a blue water marker on dry land beside clean water. Try it again during a drought. Volunteers still need a safe route from work to the fire."],
  ["0.1.0.50", "Select a Fire Bell to see how many workplaces opted in and how many have staff on shift. Try pausing the last staffed workplace during a burn review. The game should ask you to review again."],
  ["0.1.0.49", "Wildfire reads water and soil faster. Try sending a shallow stream across a road toward a fire. Regular skipping before the first fire is still under investigation."],
  ["0.1.0.48", "A nearby fire can close a staffed Warden station. Select it to see why the Warden left. Once the station cools, check that the warning clears. Blocked stations and Fire Bells no longer count toward planned burn coverage."],
  ["0.1.0.47", "Wildfire now does less work when a new tree or crop appears. On Plains, watch for pauses as plants spread and between those events. Regular skipping before the first fire is still under investigation."],
  ["0.1.0.46", "Select a Folktails Fire Bell during a response. Pan until two volunteers sharing a path reach the left or right edge of the screen. Their bucket markers should stay separate and visible. Blue means full and gold means empty."],
  ["0.1.0.45", "Select a volunteer after removing the only Fire Bell on the way back from a fire. The blue bucket should stay visible while the beaver holds unused water, even after a reload. Build another bell nearby and watch for the deposit."],
  ["0.1.0.44", "Wildfire spends less time checking trees and buildings during fire updates. Brief pauses can still occur before the first fire. Watch for them at each speed on a fresh Plains map."],
  ["0.1.0.42", "Select a Fire Bell keeper to check whether they’ve reached the bell, gone off duty or lost access to the post. Volunteers still carry the buckets."],
  ["0.1.0.41", "On Mac, Wildfire prepares more code while the first settlement loads. Large fires also use less temporary memory for effects and alerts. Check for a pause when you first unpause and for any skipping that repeats afterward."],
  ["0.1.0.40", "Wildfire now prepares water changes while checking the settlement. Large maps also share more building and plant checks across CPU cores. Watch for pauses before the first fire and when flooding a firebreak."],
  ["0.1.0.39", "Wildfire now checks plant locations in parallel on large maps. Try a fresh Plains settlement at each speed and watch for brief pauses before the first fire."],
  ["0.1.0.38", "Wildfire now shares more crop and berry checks across CPU cores in large settlements. Please watch for pauses during harvest and check that harvested plants stop feeding fires."],
  ["0.1.0.37", "Large settlements can now keep checking plants in parallel when beavers harvest or replace them. Please watch for pauses around busy farms and forests, especially at high speed."],
  ["0.1.0.36", "Select an Iron Teeth Warden wearing a tank to see how many sprays remain. Foam adds a second spray. This build also reduces repeated checks when new trees and crops appear."],
  ["0.1.0.35", "Wildfire does less bookkeeping between fires. Try a fresh Folktails settlement on Plains at each speed and watch for pauses as plants grow or new trees appear."],
  ["0.1.0.34", "Shallow flows now wet fuel gradually. A film under 0.01 m can no longer put out a fire by itself. Try a heat sensor and a floodgate, then select the building to see if part of its floor is still dry."],
  ["0.1.0.33", "Wildfire now does less work when a sapling grows or a new plant appears. Try a busy farm or forester district and watch for pauses as beavers plant and harvest."],
  ["0.1.0.32", "Wildfire now checks tree height and growth together on large maps. Please watch for skipping on Plains before the first fire. For a Fire Bell test, try placing a pond near a warehouse and compare it with tank backup alone."],
  ["0.1.0.31", "Enable tank backup at a Fire Bell to see how many open district tanks have spare water. Heat closures and reserved water affect readiness. New plants on damp ground also need fewer waits for the GPU."],
  ["0.1.0.30", "Fire warnings now explain when a bell is closed, has no keeper, or is waiting for its keeper. We also shortened a pause during tree growth. Try Plains at each speed before the first fire."],
  ["0.1.0.29", "On large maps, Wildfire now compares water levels and checks standing trees in parallel. Try a new Folktails settlement on Plains at each speed. If you notice skipping, tell us whether it starts before the first fire."],
  ["0.1.0.28", "Select a Fire Bell to see its volunteers. An outlined bucket is empty and a blue bucket holds water. Show volunteer now centers the camera on the visible beaver, even after a reload."],
  ["0.1.0.27", "Wildfire can skip a second map scan after trees grow while no fires are active. Try a fresh Folktails settlement on Plains at each speed and report any pauses before the first fire."],
  ["0.1.0.26", "Wildfire checks existing trees in parallel when new plants appear on large maps. Try Plains at each speed before the first fire and report any pauses."],
]);

function saveWarning(version: string) {
  const plant = "Version 0.1.0.1 cannot reload saves containing exhausted-plant data.";
  if (!version.startsWith("0.1.0.") || Number(version.split(".")[3]) < 10) return plant;
  return "Builds before 0.1.0.10 cannot read the Fire Bell inventory. Use your untouched save if you switch back. " + plant;
}

export function notes(version: string, previous: string) {
  const links = github + "/blob/" + version;
  return [
    "**macOS · Timberborn Experimental 1.1.2.9**",
    "Download the Wildfire macOS ZIP under Assets. The source archives are for developers.",
    "Quit Timberborn, move your previous Wildfire folder out of Mods, and extract the new folder to " +
      "`~/Documents/Timberborn/Mods/Wildfire`. Select Experimental in Steam before starting.",
    "**Keep a separate save before updating.** " + saveWarning(version),
    highlights.get(version),
    "[Install and test](" + links + "/docs/release/playtest.txt) · [Firefighting guide](" + links + "/docs/firefighting.md) · [Compare with " + previous + "](" + github + "/compare/" + previous + "..." + version + ")",
    "[Report an issue](" + github + "/issues/new) with the ZIP filename, game branch and faction. Keep saves and logs private.",
  ].filter(Boolean).join("\n\n");
}

// Static HTML works without a GitHub login, API requests or browser scripts.
// Only validated version and digest values enter the page.
export function page(release: Release) {
  const { name, hash } = playerZip(release);
  const version = release.tag_name;
  const download = github + "/releases/download/" + version;
  const docs = github + "/blob/" + version + "/docs";
  return `<!doctype html>
<html lang="en"><head>
<meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<meta name="wildfire-playtest" content="${version}">
<title>Wildfire · Mac playtest ${version}</title>
<style>
*{box-sizing:border-box}
body{margin:0;background:#111e20;color:#f4f0de;font:17px/1.55 system-ui,sans-serif}
main{max-width:720px;margin:5vh auto;padding:0 22px 50px}
header{padding:36px 24px;min-height:190px;display:flex;flex-direction:column;justify-content:end;border-radius:16px;
background:linear-gradient(90deg,#071515ec,#07151588 48%,#07151512),url(../beyond.jpg) center 66%/cover}
h1{font:700 clamp(48px,11vw,74px)/1 Georgia,serif;letter-spacing:-.04em;margin:4px 0 8px}
header b{letter-spacing:.13em;font-size:12px;text-transform:uppercase;color:#ffda9e}
p{margin:16px 0}a{color:#94ddcf;text-underline-offset:4px}
.download{background:#ffbf69;color:#1d241f;text-decoration:none;text-align:center;font-weight:750;display:block;padding:15px 10px;border-radius:10px}
.download:hover{background:#ffda90}
small,code{overflow-wrap:anywhere}small{display:block;color:#c4d4d0;text-align:center;margin:9px auto}
h2{margin:30px 0 10px;font-size:22px}ol{padding-left:1.5em;margin-top:6px}
li{padding:4px 0 4px 5px}li::marker{color:#ffbf69;font-weight:700}
footer{margin-top:24px;border-top:1px solid #435655;padding-top:16px;font-size:15px}
@media(max-width:550px){main{margin:18px auto;padding:0 16px 36px}header{min-height:158px;padding:24px 18px}body{font-size:16px}}
</style></head><body><main>
<header><b>Timberborn · Mac playtest</b><h1>Wildfire</h1><span>Prerelease ${version}</span></header>
<p>Use <strong>Timberborn Experimental 1.1.2.9</strong> on macOS. Check Game Versions &amp; Betas in Steam. Both branches can show the same version. Stable compatibility is unverified. <a href="${docs}/release/support.md#when-the-game-closes-before-the-menu">Trouble starting?</a></p>
<a class="download" href="${download}/${name}">Download for Mac ↓</a>
<small>${name} · <a href="${download}/SHA256.txt">SHA-256</a></small>
<h2>Install or update</h2>
<p><a href="${github}/blob/${version}/README.md#mac-playtest">Copy the Terminal command</a> to install the latest playtest and start Timberborn through Steam. For a manual install, follow the steps below.</p>
<ol>
<li>Quit Timberborn. Move any previous Wildfire folder out of Mods.</li>
<li>Unzip the download. In Finder, press ⇧⌘G and open <code>~/Documents/Timberborn/Mods</code>. Create the Mods folder if needed.</li>
<li>Move the extracted Wildfire folder there. Look for <code>Mods/Wildfire/manifest.json</code>.</li>
<li>Launch the game, enable Wildfire and restart if prompted. Look for Heat view in your settlement.</li>
</ol>
<p><strong>Keep a separate save.</strong> Try a new settlement or a copy. Fire can destroy buildings and supplies. ${saveWarning(version)}</p>
<p><a href="${docs}/release/playtest.txt">What to test</a> · <a href="${docs}/firefighting.md">Firefighting guide</a> · <a href="${github}/releases/tag/${version}">Release notes</a></p>
<footer><a href="${github}/issues/new">Report a bug</a> with build ${version} (${hash.slice(0,12)}), your faction and game branch. Issues are public. Keep saves and logs private.
<p><a href="${github}/releases">All downloads</a></p></footer>
</main></body></html>
`;
}
