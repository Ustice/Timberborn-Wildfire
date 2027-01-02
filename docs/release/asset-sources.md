# Wildfire release asset sources

This inventory traces the Mac tester package to the original models, sounds and sprites. The [music license](../../NOTICE.md#music-license) covers the original score and recordings under CC BY 4.0. The [MIT License](../../LICENSE) covers original code and tools only. See [credits and scope](../../NOTICE.md) and [issue 11](https://github.com/Ustice/Timberborn-Wildfire/issues/11).

## Player package

- The two assemblies are Wildfire.Core and Wildfire.Timberborn. The game supplies its own assemblies. The ZIP contains no Unity editor, Timberborn DLLs, Blender exporter or development dependencies.
- [FireSounds.cs](../../src/Wildfire.Timberborn/Audio/FireSounds.cs) synthesizes the crackle, roar, wind gusts, spray and cough from original code when the world loads. These effects use no recorded samples.
- [Embers on the Wind](../../src/Wildfire.Timberborn/Data/Music) contains 11 stereo PCM recordings made for Wildfire. The [pack script](../../scripts/music/pack.py) combines the Second Wind loops, Roll Call responses, Undertow textures, Homeward ending and the original riverbank recording from Crossing. The [arrangement notes](../../scripts/music/README.md) describe the runtime mix. The cue table contains clip names, lengths, frame offsets and fade directions for the game’s own player. Keep native music, audition mixes and gameplay recordings outside the package.
- Four Mac bundles and their manifests contain the fire simulation, diagnostic text, ash overlay and fire effects. The manifests list only Wildfire-generated inputs and no additional bundle dependencies. See the [shader sources](../../src/Wildfire.Unity).
- Nine building meshes and six equipment meshes use native materials supplied by Timberborn. The [export notes](../../art/fire-response/GAME-ASSETS.md) identify Mechanistry’s Timbermesh exporter. The [equipment test](../../tests/response-materials.test.ts) matches the six attachments to the adult blueprint.
- Six building sprites, five goods sprites and five status sprites ship with metadata. The [source check](#sprite-sources) covers all 16 PNGs in `Data/Sprites`. The game also reads [six images from the assembly](#embedded-images).
- The rest includes Timberborn blueprint data, localization and the mod manifest. Keep exported game references, development fixtures and the art preview mod out of the distribution. Keep game reference assets outside the code license.

## Checking the artwork

Run `python3 -B scripts/art/check_player_art.py` from a checkout with the two original icon commits below. The [check](../../scripts/art/check_player_art.py) rebuilds the art in a temporary folder and compares filenames and bytes against the [mod data](../../src/Wildfire.Timberborn/Data). [Package validation](../../scripts/release-package-validation.ts) separately compares the shipped files with that folder.

All 15 models and 16 sprites matched Mac Experimental .329. The check used Blender 5.1.1, Timbermesh 1.2.0 in `~/repos/timbermesh` and `rsvg-convert` 2.61.3. Other tool versions may produce different bytes.

## Model sources

- The [Fire Bell and Warden Station](../../scripts/art/export_response_buildings.py) start with the [original GLBs](../../art/fire-response). The exporter adds the moving bell mechanism and water gauge.
- The [tower](../../scripts/art/export_mist_tower.py), [fan housing and rotor](../../scripts/art/export_smoke_fan.py) and [four faction sensors](../../scripts/art/export_sensors.py) are generated in Blender.
- The [bucket exporter](../../scripts/art/export_bucket.py) builds the pail and its removable water surface. The [Warden exporter](../../scripts/art/export_warden_attachments.py) fits the tank from the [split sprayer](../../art/fire-response/attachments/README.md) and builds the helmet, wand and hose. The one-piece sprayer and prototype clothing stay in the art studies.

## Sprite sources

Eleven sprites come from SVGs at their intrinsic dimensions. For the five layered designs the check uses the original PNG exports in Git.

| Sprites | Checked source |
| --- | --- |
| Fire Bell, Warden Station, Misting Tower, Smoke Fan and both sensors | Six [building SVGs](../../art/fire-response/icons) |
| Sunflower oil, soap and foam | Three [goods SVGs](../reference/assets/goods-icons) |
| Choking and damaged structure | [Choking](../../scripts/art/choking.svg) and [split timber](../../scripts/art/structure_damage.svg) |
| Burned paw, burning structure and coughing | `status-burned.png`, `status-burning.png` and `status-coughing.png` from [7b29c127](https://github.com/Ustice/Timberborn-Wildfire/commit/7b29c1271d147529e376a7bf1feb48927b2c561d). All three carry the title “Status icon template”. The same change added the [Affinity document](../../image-templates/status-icon.afphoto) and [PSD](../../image-templates/status-icon.psd). |
| Fertile and contaminated ash | `FertileAshIcon.png` and `ContaminatedAshIcon.png` from [b63dd9bb](https://github.com/Ustice/Timberborn-Wildfire/commit/b63dd9bb22ea7dcaab153da5e00dfa7f8c3f1eb0), alongside the [ash artwork](../../image-templates/ash-types.afphoto) and [PSD](../../image-templates/ash-types.psd) |

The status template embeds copies of Timberborn’s Hunger, Exhaustion and CultivationHalted PNGs. The outer ring and warning mark in the three exported status sprites closely match the PSD layers. Those layers in turn closely resemble the Hunger ring and CultivationHalted mark. The ash template contains an image with the same alpha channel as Timberborn’s Dirt icon. The final ash silhouettes match the combined PSD layers to within four pixels at 50% opacity.

Before a public Workshop release, review reuse of those shapes and the contamination symbol with Mechanistry. Similarity alone cannot establish which pixels came from the game.

## Embedded images

The [assembly test](../../tests/Wildfire.Timberborn.Tests/TimberbornReleaseIconBindingTests.cs) checks the full PNG inventory in `Wildfire.Timberborn.dll` and compares each image’s SHA-256 with its [source file](../../src/Wildfire.Timberborn/Assets). The 4096-pixel ash studies stay in the repository.

- The ash renderer reads the 2048-pixel ground texture (`95756c83`) and level mask (`ab470741`).
- The ignition tool uses the torch icon (`4bc53f9b`) and two cursor sizes (`75bb949b`).
- The fertilizer icon (`048696f3`) matches [the menu export](../../menu-crops-fertilize.png). Its [Affinity document](../../image-templates/Fertilize.afphoto) contains a copy of Timberborn’s CancelToolIcon. Its presence in the document does not establish that it appears in the export.

## Workshop gallery

The [cover](../../release/workshop/thumbnail-provenance.md) uses generated artwork. The ten gallery images are in-game captures. The first four come from the December 15 selections. The draft replaces the original Shower image with a .143 close-up of a paid wash. The Misting Tower and Smoke Fan were captured on .138 using Timberborn’s hide-interface control. The Heat and Smoke views show the same settlement. The [captions](workshop-listing.md) explain the choices.

The table gives the first 12 characters of each SHA-256. The Workshop copies keep the original pixel dimensions. For PNG originals we used JPEG compression to stay within [Steam’s preview size limit](https://partner.steamgames.com/doc/api/ISteamUGC#AddItemPreviewFile). The private listing returned all ten filenames in this order on December 20. Its original Shower JPEG starts with digest `199fefe311fe`. The replacement in the draft has not been uploaded.

| Gallery file | Capture | Original | Workshop |
| --- | --- | --- | --- |
| 01-warden.jpg | Iron Teeth Warden, pour-044 | fd64cf32f705 | fd64cf32f705 |
| 02-grove.jpg | Grove fire, step 744 | f597cd2675ea | 96d9483a93c9 |
| 03-fire-bell.jpg | Folktails Fire Bell, pour-026 | d37b7b406a1d | d37b7b406a1d |
| 04-bucket.jpg | Volunteer, pour-061 | 8faeeccf451b | 8faeeccf451b |
| 05-tower.jpg | Misting Tower, .138 paid spray | cf37f66746f3 | 0884fc2f9bf6 |
| 06-fan.jpg | Smoke Fan, .138 powered wheel | 137ae14800d5 | 61548acf628c |
| 07-heat.jpg | Heat over farmland, .137 | 3fa1d90b843a | b79160acbb3c |
| 08-smoke.jpg | Smoke over the same field, .137 | 7099d548863b | ede716882ee2 |
| 09-ash.jpg | Scorch and ash, .130 | 773398889cca | a0d0770169fd |
| 10-soap.jpg | Shower with soap, .143 | a07885522254 | e1b7ab6adfcf |

Keep the original captures private. Recheck each selected image for stray notifications or personal information after any replacement. Only the selected images, cover and reviewed listing copy belong in a Workshop upload.
