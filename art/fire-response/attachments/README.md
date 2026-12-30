# Warden attachment source parts

`WardenTank.glb`, `WardenWand.glb` and `WardenHose.glb` partition the original
`../WardenSprayer.glb`. The original GLB, Blender scene and [one-piece Iron Teeth
sprayer](WardenSprayer.IronTeeth.timbermesh) are retained for comparison. These are source assets, not player
payload or completed wearables.

Regenerate from the repo root with:

```sh
python3 scripts/art/split_warden_sprayer.py
```

The script retains original node transforms and copies referenced binary buffer
views byte-for-byte. It prunes unused mesh/material/texture resources, requires
all 23 mesh objects to belong to exactly one group, and verifies all 4,208 source
triangles remain: tank 3,868; wand/grip 88; hose 252. `provenance.json` records the
exact source/output hashes and object membership. It intentionally fails when
unsupported source structure or membership changes, rather than silently losing
newly authored details. Original glTF materials remain for art review; native
exports must use the existing Ironteeth material mapping (including the shipping
BaseMetal.IronTeeth remap), without adding an atlas.

![Split source geometry](split-review.png)

The preview was rendered from the GLB geometry with flat material colors; panels
are independently scaled. It verifies the split visually, not character fit,
native materials, wearability or animation.

## Playable equipment

Run `blender -b --factory-startup --python-exit-code 1 -P scripts/art/export_warden_attachments.py` from the repository root with the local Timbermesh exporter installed. [The fitting code](../../../scripts/art/warden_gear.py) shortens the review cylinder for the running pose, replaces the straps, and builds the wand and hose. It leaves the review GLBs intact.

The helmet follows `#Head`. The other three attachments share a single transform under `#Backpack`. Changing only the tank leaves the hose and stowed wand behind. The native carry pose holds the paws side by side. The brace runs from the forward barrel back to the second paw. [WardenSprayer](../../../src/Wildfire.Timberborn/FireResponse/Presentation/WardenSprayer.cs) aims the local Y axis, places the rear grip and supplies the inlet used by FlexibleHose. The hose bends on a private mesh until the wand is stowed.

Run `bun test ./tests/warden-sprayer.test.ts ./tests/warden-helmet-origin.test.ts` for geometry checks. In the [native trial](../../../scripts/qa/warden/README.md), inspect both paw contacts and the gap above the tail during discharge. Check the cap against the helmet again during the four-footed return. The tank stays visible until duty ends, including empty returns.

## Native attachment loading

The [provider](../../../src/Wildfire.Timberborn/FireResponse/Presentation/WardenAttachmentAssetProvider.cs) supplies cached prefab descriptions for explicit attachment IDs. Timberborn's prefab optimizer loads the Timbermesh data and native materials. The provider runs in the bootstrapper so the descriptions exist before the game requests them. The [isolated probe](../../../scripts/qa/warden-attachments/README.md) checks wrappers and import. Inspect fit and material appearance in Timberborn.

## Warden skirt study

![Front and rear of the Warden skirt study](warden-skirt.jpg)

The [review model](WardenSkirt.glb) has thirteen separate panels attached to the belt. Alternating panels flare farther out so the edges can slide past each other. The back leaves three panel positions open for the tail. The orange stripes carry the helmet and tank colors down the silhouette.

From the repository root, use Blender 5.1 in background mode to regenerate the model and two views under `artifacts/warden-tailoring`. The optional motion study renders 96 frames for a four-second loop.

```sh
blender -b --factory-startup --python-exit-code 1 --python scripts/art/warden_skirt.py -- --render-study
cd artifacts/warden-tailoring
ffmpeg -framerate 24 -i frames/%03d.png -frames:v 96 -pix_fmt yuv420p -c:v libx264 -crf 17 -movflags +faststart warden-turntable.mp4
```

The generator reloads the exported GLB and checks each panel against its stud, belt, immediate neighbours and the floor at every sampled pose. A simple damped hinge responds to a synthetic walking sway. Omit `-- --render-study` to keep the checks and skip the movie frames.

The [fitting export](../../../scripts/art/export_warden_skirt.py) stores the hinges in two spare UV channels so all thirteen panels can move within one skinned renderer. The native importer retained all 3,092 triangles in four material slots. The editor check found a peak vertex travel of 0.01976 in the unscaled study during 96 poses. The collar and belt remained stationary relative to the rig.

The [fitting trial](../../../scripts/qa/warden/README.md#fitting-the-warden-coat) mounts the study on a single Warden in a disposable save. The player package still uses the helmet and sprayer. Before attaching a coat, check clearance against the actual paws, feet, tail, tank and deployed hose during walking, climbing, spraying and returning. Tune the flare and reduce the number of moving parts if needed. The game determines burn protection from the active job independently of rendering.
