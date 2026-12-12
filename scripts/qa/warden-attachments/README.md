# Warden native attachment probe

From the repository root, with the shared game/Unity controller idle:

```sh
python3 scripts/qa/warden-attachments/run-probe.py
```

This acquires the existing build/deploy lock, creates a temporary copy of the
minimal Unity project, compiles the actual production provider/configurator
source, and loads the installed native assemblies into licensed Unity. It never
launches Timberborn or deploys a mod. Temporary assemblies and probe materials
are test inputs only. Paths can be overridden with `--managed` and `--unity`.
The script retains its temporary project and logs for diagnosis.

The Play Mode probe exercises native `AssetLoader` normalization and all six
explicit prefab names, repeated cached lookup, wrong-type and unrelated-name
rejection, no broad-scan side effects, and Reset followed by fresh creation. It
waits for Unity's deferred destruction and verifies old wrappers are destroyed
while imported clones survive. This uses Unity's actual GameObject/Destroy and
Timberborn's actual `TimbermeshDescription`, not substitute native types.

The native `TimbermeshImporter` creates 9,188 triangles across the four Warden
meshes (6,020), the Folktails pail (3,076) and its water (92). The isolated
material repository allows seven native names and reuses one temporary test
material per name. Game atlas loading, fit and movement need separate live
checks. See the [helmet fit report](../../../docs/qa/warden-helmet-native-fit.md)
and [volunteer bucket trial](../bell/README.md).

`IAssetLoader` and the native file providers are Bootstrapper singletons in the
installed game. The separate Bootstrapper configurator therefore contributes the
provider before the loader captures its provider list. Loader calls and Reset
are synchronous; actual construction/destruction must remain on Unity's main
thread, as for native providers. The provider has no tasks, worker threads,
static cache, saved visual state or independently allocated materials. It owns
only the inert source descriptors and clears them on native asset-loader Reset.
The native optimizer owns imported clones separately.

The reserved names under `Wildfire/Characters/Attachments/` are
`Warden{Helmet,Tank,Wand,Hose}.IronTeeth` and `Brigade{Bucket,Water}.Folktails`.
The helmet, pail and water start inactive. Tank, wand and hose have descriptors
but no worn rig yet. To refresh the pail and water from the authored preview
and Blender geometry with the local Timbermesh exporter installed, run
`blender --background --factory-startup --python-exit-code 1 --python scripts/art/export_bucket.py`.
