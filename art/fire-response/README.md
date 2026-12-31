# Fire response assets

Original low-poly assets for the faction response concepts in [the design](../../docs/DESIGN.md) and GitHub issues #54–#58. The visual pass is complete and verified in Timberborn 1.1.2.4 beside native faction models. The overview and preview mod show static originals. The gameplay exports below add working parts to the Fire Bell and Warden station. The [live response study](../../docs/research/grove/response-buildings.html) covers Timberborn 1.1.2.9 on macOS.

## Files

- `fire-response.blend`: editable source scene with named component meshes and a presentation layout.
- `*.glb`: eight individual assets, each exported at its local origin before presentation placement/scaling.
- `overview.png`: rendered contact sheet. Small equipment is shown at twice its export scale.
- `manifest.json`: asset inventory and source polygon triangle counts (before export modifiers).
- `../../scripts/art/build_fire_response.py`: reproducible Blender generator.
- `game-mod/`: installed, native Timbermesh preview mod; see [build and integration notes](GAME-ASSETS.md).
- `screenshots/final-art-comparison.jpg` and `final-equipment-closeup.jpg`: final in-game evidence.

## Asset set

| Asset | Design interpretation | Nominal size |
| --- | --- | --- |
| Fire Bell | Timber frame, reed canopy, brass bell, rope and shelf | About 1.8 × 1.2 × 2.4 units |
| Warden Station | Dark-timber station with green hipped roof, workbench and water reservoir | About 2.9 × 2.1 × 2.3 units |
| Brigade Bucket | Open wooden stave vessel with hoops and carry bail | About 0.4 units wide |
| Warden Sprayer | Backpack reservoir, straps, hose and handheld wand | About 0.9 units high |
| Warden Helmet | Hollow orange crown, open metal brim, rivets and chin strap | About 0.6 units wide |
| Warden Coat | Navy sleeveless coat with shaped waist, collar, open armholes, bindings and pockets | About 0.6 units wide |
| Smoke Fan | Braced industrial fan with separate rotor blades | About 1.4 × 1.1 × 1.8 units |
| Fire Berm | Repeatable packed-earth segment with stone facing | 1.0 × 0.9 × 0.65 units |

## Rebuild

From the repository root:

```sh
blender --background --factory-startup --python-exit-code 1 --python scripts/art/build_fire_response.py
```

Rebuilding overwrites generated assets. Save manual revisions separately or incorporate them in the generator first. Material colors and original grain textures are embedded; no external texture dependencies. Blender source is Z-up; the GLB exporter handles glTF coordinate conversion. Front faces toward Blender -Y. Building pivots sit at ground center; footprint dimensions are proposals pending blueprint decisions.

## Static preview

All eight assets are converted, registered, installed and visually reviewed as native Art Preview entities, with provisional footprints and box colliders. Native materials use explicit atlas regions. Buildings and equipment remain static; no workers, construction phases or firefighting rules are bound to these preview entities.

The fan and bell parts merge in the static preview. The gameplay models use separate exports. The coat is still a prototype. Fitting the shoulders, arms and tail during movement remains open.

## Equipment in gameplay

- A [Folktails volunteer](../../docs/research/grove/bucket-gear.html) carries a stave bucket. The removable water surface follows the actual charge. A committed throw tips the bucket and sends a water arc to the target. Hand contact can drift on turns.
- An [Iron Teeth Warden](../../docs/research/grove/warden.html) wears the helmet on the head attachment. The backpack carries the tank, hose and wand. The wand aims at the burning height, and the hose flexes during the spray. All four pieces hide off duty.
- The [presentation code](../../src/Wildfire.Timberborn/FireResponse/Presentation) connects these parts to the animated character. The [equipment folder](../../src/Wildfire.Timberborn/Data/Equipment/FireResponse) contains only the six active attachments. The original [one-piece Iron Teeth sprayer](attachments/WardenSprayer.IronTeeth.timbermesh) and [coat](game-mod/Buildings/WildfirePreview/WardenCoat.timbermesh) remain available for comparison. The [hinged garment study](attachments/README.md#warden-skirt-study) has its own private fitting trial.

The [bucket exporter](../../scripts/art/export_bucket.py) builds the pail and water directly. For the Warden, [split the sprayer](../../scripts/art/split_warden_sprayer.py) before [exporting the attachments](../../scripts/art/export_warden_attachments.py). Both exporters use the official Blender plugin. To compare all playable models and sprites without overwriting them, run the [artwork check](../../docs/release/asset-sources.md#checking-the-artwork).

## Faction refinement

See [the style study](STYLE.md) for inspected references, faction differences, applied changes and remaining fidelity limits. `../../scripts/art/refine_fire_response.py` owns the faction material and detail pass.

## Playable buildings

The gameplay exporter starts with the original GLBs. It adds suspension,
a striker head and a pivoted pull to the Fire Bell. The Warden Station
gets its roof fittings, hose reel, workbench and sliding reservoir gauge
from [warden_station.py](../../scripts/art/warden_station.py). Each
building uses the existing placement footprint and collider. Use the
same official Timbermesh plugin as the preview. Keep the static preview
mod separate.

```sh
/Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup --python-exit-code 1 --python scripts/art/export_response_buildings.py
```

The construction menu uses original gold line drawings. Compare the Smoke
Fan in Power and the Misting Tower in Water at game size. Keep the fan blades
outlined and the tower nozzle and drop clear of the lower-left lock badge.
To render the transparent sprites with librsvg from the repo root, keep the
adjacent sprite metadata in place and run

```sh
for name in FireBell WardenStation SmokeFan MistTower AirQualitySensor HeatSensor
do
  rsvg-convert "art/fire-response/icons/$name.svg" -o "src/Wildfire.Timberborn/Data/Sprites/FireResponse/$name.png"
done
```

For the two small illustrations on the research board, run Blender with
`scripts/art/render_building_models.py`. These use studio lighting and a
different material palette. They do not ship in the mod.
