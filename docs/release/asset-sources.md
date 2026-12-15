# Wildfire release asset sources

This inventory traces the Mac tester package to the original models, sounds and sprites. Confirm the intended license and scope with the owner as part of [issue 11](https://github.com/Ustice/Timberborn-Wildfire/issues/11). No license file was present on the development branch or in the inspected default branch tree.

## Player package

- The two assemblies are Wildfire.Core and Wildfire.Timberborn. The game supplies its own assemblies. The ZIP contains no Unity editor, Timberborn DLLs, Blender exporter or development dependencies.
- [FireSounds.cs](../../src/Wildfire.Timberborn/Audio/FireSounds.cs) synthesizes the crackle, roar, wind gusts, spray and cough from original code when the world loads. No recorded samples or additional sound files ship.
- Four Mac bundles and their manifests contain the fire simulation, diagnostic text, ash overlay and fire effects. The manifests list only Wildfire-generated inputs and no additional bundle dependencies. See the [shader sources](../../src/Wildfire.Unity).
- Six building and six equipment meshes come from the [fire response art project](../../art/fire-response/README.md). The [export notes](../../art/fire-response/GAME-ASSETS.md) identify Mechanistry’s Timbermesh exporter and explain how the models use materials provided by Timberborn. The [Warden attachment notes](../../art/fire-response/attachments/README.md) trace the split sprayer parts.
- Four building sprites, five goods sprites and five status sprites ship with metadata. Their [source check](#sprite-sources) covers every PNG in the mod.
- The rest includes Timberborn blueprint data, localization and the mod manifest. Keep exported game references, development fixtures and the art preview mod out of the distribution. Check the repository’s reference assets separately before choosing the scope of a source license.

The full sprayer and prototype coat are preserved with the [art studies](../../art/fire-response/README.md). Neither is an attachment on a resident. The [equipment test](../../tests/response-materials.test.ts) compares the actual files with the attachment list in the adult blueprint.

## Sprite sources

All fourteen player PNGs matched the project sources byte for byte on December 15. Nine were reproduced with `rsvg-convert` 2.61.3 at the SVGs’ intrinsic dimensions. The other five matched the original exports in Git.

| Sprites | Checked source |
| --- | --- |
| Fire Bell, Warden Station and both sensors | Four [building SVGs](../../art/fire-response/icons) |
| Sunflower oil, soap and foam | Three [goods SVGs](../reference/assets/goods-icons) |
| Choking and damaged structure | [Choking](../../scripts/art/choking.svg) and [split timber](../../scripts/art/structure_damage.svg) |
| Burned paw, burning structure and coughing | `status-burned.png`, `status-burning.png` and `status-coughing.png` from [7b29c127](https://github.com/Ustice/Timberborn-Wildfire/commit/7b29c1271d147529e376a7bf1feb48927b2c561d). All three carry the title “Status icon template”. The same change added the [Affinity document](../../image-templates/status-icon.afphoto) and [PSD](../../image-templates/status-icon.psd). |
| Fertile and contaminated ash | `FertileAshIcon.png` and `ContaminatedAshIcon.png` from `b63dd9bb`, alongside the [ash artwork](../../image-templates/ash-types.afphoto) and [PSD](../../image-templates/ash-types.psd) |

The layered documents still match those commits. The checks establish which exports shipped. Confirm the rights to any imported source layers before choosing a license.

## Workshop gallery

The [cover](../../release/workshop/thumbnail-provenance.md) uses generated artwork. The eight screenshots show Timberborn on macOS with Wildfire. All eight matched the local capture selections byte for byte on December 15. The first five came from development trials. The last three came from packaged builds. The gallery and its [captions](workshop-listing.md) are separate from the mod ZIP.

| Gallery file | Capture | First 12 SHA-256 characters |
| --- | --- | --- |
| 01-warden.jpg | Iron Teeth water discharge, pour-044 | fd64cf32f705 |
| 02-grove.png | Contaminated grove, step 744 | f597cd2675ea |
| 03-fire-bell.jpg | Folktails workplaces, pour-026 | d37b7b406a1d |
| 04-bucket.jpg | Folktails volunteer, pour-061 | 8faeeccf451b |
| 05-air-quality.png | Iron Teeth sensor, smoke reading 3 | 110bc4354f37 |
| 06-heat-view.png | Lakes peak heat, level 5 | 098db27165bd |
| 07-burn-review.png | Five staged contaminated oaks, pre-ignition dialog | d2d83a903cbf |
| 08-soap.png | Folktails shower, Clean Fur | bc2a1cf646bc |

Keep the original captures private. Recheck each selected image for stray notifications or personal information after any replacement. Only the selected images, cover and reviewed listing copy belong in a Workshop upload.
