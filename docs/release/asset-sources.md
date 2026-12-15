# Wildfire release asset sources

Checked against the 84 files extracted from the Mac ZIP built at `3a1e3511`. This inventory records where the files came from. Confirm the intended license and scope with the owner as part of [issue 11](https://github.com/Ustice/Timberborn-Wildfire/issues/11). No license file was present on the development branch or in the inspected default branch tree.

## Player package

- The two assemblies are Wildfire.Core and Wildfire.Timberborn. The game supplies its own assemblies. The ZIP contains no Unity editor, Timberborn DLLs, Blender exporter or development dependencies.
- [FireSounds.cs](../../src/Wildfire.Timberborn/Audio/FireSounds.cs) synthesizes the crackle, roar, wind gusts, spray and cough from original code when the world loads. No recorded samples or additional sound files ship.
- Four Mac bundles and their manifests contain the fire simulation, diagnostic text, ash overlay and fire effects. The manifests list only Wildfire-generated inputs and no additional bundle dependencies. See the [shader sources](../../src/Wildfire.Unity).
- Six building and eight equipment meshes come from the [fire response art project](../../art/fire-response/README.md). The [export notes](../../art/fire-response/GAME-ASSETS.md) identify Mechanistry’s Timbermesh exporter and explain how the models use materials provided by Timberborn. The [Warden attachment notes](../../art/fire-response/attachments/README.md) trace the split sprayer parts.
- Four building sprites, five goods sprites and five status sprites ship with their metadata. The two ash images match the project files added in `b63dd9bb`. The oil, foam and soap sources are the Wildfire SVGs under [goods icons](../reference/assets/goods-icons). The [art scripts](../../scripts/art) include choking and structure damage SVGs. The remaining PNGs did not match any file byte for byte in the reference asset folder. Verify source artwork for the earlier burn, flame and cough icons before final attribution.
- The rest includes Timberborn blueprint data, localization and the mod manifest. Keep exported game references, development fixtures and the art preview mod out of the distribution. Check the repository’s reference assets separately before choosing the scope of a source license.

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
