# Wildfire Workshop draft

For the macOS Experimental playtest. The [Workshop helper](../../scripts/workshop-draft.ts) reads the title, Workshop description and change note. Keep the short description, captions and production notes separate.

## Title

Wildfire (macOS Experimental)

## Short description

Fire is spreading toward a warehouse full of paper. Can your beavers beat the flames, or did you wire the floodgate to open for them?

## Workshop description

```text
A spark lands in a warehouse full of paper. Across the road, a Heat Sensor lights up. The floodgate drops. Did you give the water a clear path to the fire?

[b]macOS • Timberborn 1.1.2.9 • Experimental Mode only[/b]
Check the branch in Steam before subscribing. The stable branch can crash on startup even if its version number matches. This item contains the Mac build. Windows testing is separate.

[b]Read the wind[/b]
Press H to open Heat, Smoke and Fire risk. Find dry plants and workshops that can throw sparks. A working Smelter can fill an elevated walkway with smoke even on a day without a fire. Check the route home before sending help.

[b]Two ways to fight a fire[/b]
[list]
[*][b]Folktails[/b] — Staff a Fire Bell and choose which workplaces can spare volunteers. Aim a Misting Tower across a busy street to cool it and settle smoke as ash.
[*][b]Iron Teeth[/b] — Supply a Warden Station with water and foam for two shots per trip. Power a Smoke Fan to push smoke along a street or lift it through an opening above.
[/list]

[b]Build your own defenses[/b]
Wire a Heat Sensor to a floodgate. Choose Exposed heat for an early warning or Flame intensity to wait for fire. Link an Air Quality Sensor to a fan and decide whether smoke density or contamination should switch it on.

[b]After the fire[/b]
Salvage wood and set surviving goods aside while you rebuild. Send gatherers after pale ash. Mark a field or grove with Fertilize with ash and farmers and foresters will tend it between harvests.

Violet ash can pollute soil and water. Collect it before a flood. Iron Teeth can make firefighting foam at the Grease Factory. Folktails can use sunflower oil and contaminated ash to make soap at the Herbalist. Both recipes leave badwater to deal with.

Want to clear a patch of thorns? Choose Plan a burn. Check the wind, leave a gap and get your crew ready. A controlled burn can escape.

[b]Playing the test build[/b]
Move any manual copy of Wildfire out of Mods before enabling the Workshop copy. Start a new settlement or play on a copy of an Experimental save. Keep the original. Fires can destroy buildings and goods, and saves may need the same Wildfire build to reopen.

Both factions have been played on macOS. English text. No other mods required. Large settlements can hitch. If something goes wrong, tell me your faction, game and mod versions, and what happened just before it. Keep saves and logs out of public comments.

[b]How I made Wildfire[/b]
I developed Wildfire with OpenAI’s Codex. We worked together on the design, and Codex wrote code, ran tests, tracked down bugs and helped write this page. Codex also helped make the animated trailer. The cover is an AI-generated illustration. The gallery and gameplay clips show staged settlements in Timberborn.
```

## Change note

Mac Experimental playtest 0.1.0.318. Reduced GPU waits during spreading fires. Wildfire now checks that each warning still belongs to the same building after other mods react. Try reloading while heat has closed a workplace. Watch what happens to the warning as the building cools. We’re still investigating periodic stutter.

## Listing notes

- The [Timberborn Workshop](https://steamcommunity.com/workshop/browse/?appid=1062090) offers **Mod**, **New content**, **Buildings** and **Goods**. Use those four tags. Check the intended game branch before adding a compatibility tag. Keep this item separate from the contest entry.
- Use the [approved cover](../../release/workshop/wildfire-workshop-thumbnail.jpg) and [gallery order](asset-sources.md#workshop-gallery). Recheck the smoke and ash shots against the candidate build. The current selections show earlier stages of development.
- The current silent trailer draft combines original Blender animation and staged gameplay. Reserve the “Available now” ending for when this version is available to subscribers. Use the neutral ending for recruitment. Steam accepts a [YouTube preview ID](https://partner.steamgames.com/doc/api/ISteamUGC#AddItemPreviewVideo) separately from the cover. No video has been uploaded.
- Confirm [artwork attribution](asset-sources.md#sprite-sources), repeat the [housing check](../qa/owned-paid-rebuild.md#december-20--rehousing-a-family-after-a-grove-fire) on the candidate and follow the [Workshop release steps](workshop.md#review-and-publication). Refresh platform, build and change notes whenever the package changes.

## Gallery order and captions

1. **Warden at work** A Warden carries water from the station to a burning pine.
2. **Across the treetops** Smoke from the grove rolls toward the workshops. Which way can the crew get through?
3. **Who can leave work?** Choose which workplaces can spare a pair of paws when the Fire Bell rings.
4. **Every trip counts** A Folktails volunteer throws a bucket of water. The closer the shoreline, the sooner the next bucket can arrive.
5. **Cool the crossing** A Misting Tower sprays over a farm path. Watch where the ash lands if the smoke is contaminated.
6. **Make your own wind** A Large Power Wheel drives an Iron Teeth Smoke Fan. Check the path beyond the outlet.
7. **Where’s the fire?** Flames mark burning trees. The heat view shows which nearby tiles are hot too.
8. **Can the crew get through?** The same grove in Smoke view. A clear stretch of road can still be too smoky to cross.
9. **After the fire** Gatherers can collect the pale ash. Once the ground cools, the dark stains fade over the next few days.
10. **From ash to soap** The Herbalist turns contaminated ash and sunflower oil into soap. The bubbles mean this beaver is getting Clean fur.
