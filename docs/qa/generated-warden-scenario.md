# Generated Warden clearing

`warden-clearing-v1` is the first actual save-authoring profile. It starts from the current healthy Iron Teeth QA save and creates new entities with new identities, clears a bounded patch of unreferenced vegetation, and adds four terrain voxels. It does not resize the map or clone active workers.

## Generate and inspect

```bash
bun scripts/create-warden-scenario.ts \
  "$HOME/Documents/Timberborn/ExperimentalSaves/Wildfire Iron Teeth QA 2026-09-07/Healthy start dbe2b5f.timber" \
  qa-evidence/warden-clearing/QA-Warden-clearing.timber \
  "$HOME/Documents/Timberborn/ExperimentalSaves/QA Generated Warden/QA-Warden-clearing.timber"
```

The third argument is optional: it installs a copy at a new save path. Existing outputs, manifests, and installed copies are never intentionally overwritten. Source archives remain read only. The profile is deliberately restricted to the observed 1.1.2.4, 100×50 healthy Iron Teeth district layout; this is not a general map editor or a save migration tool.

The accompanying `.manifest.json` records source/output hashes, expected object identities and coordinates, removed vegetation, added voxels, and retained beaver identities. The initial fire policy is explicit: discard the copied incident snapshot and start fresh. Native population, district references, water/outflows and soil state are retained. The dry berm is rejected if any water-column layer occupies its cells.

## Layout and acceptance intent

| Object | Block coordinates | Purpose |
| --- | --- | --- |
| Warden | 24,14,4; entrance 25,17,4 | Empty, finished, one worker; native staffing and supply must establish readiness |
| Two small tanks | 23,18,4 and 26,18,4 | Water30 each; connected entrances |
| Small warehouse | 27,18,4 | Berries30, in addition to retained district supplies |
| Two barracks | 20,18,4 and 20,21,4 | Twenty places for the original thirteen beavers |
| Isolated pine | 27,10,4 | First controlled response target |
| Three-pine grove | 22,10,4; 23,10,4; 23,11,4 | Separate spread case after the isolated response |
| Dry berm | x20–21, y7–8 | Four added voxels; surface raised from four to five |

Thirty-two new paths connect the station, stores and housing to the retained district entrance. The authored clearing removes 48 natural-resource entities from the recorded base. There are 42 expected new entities in total. The original nine adults and four kits are preserved; no worker is assigned by editing a saved job.

After loading, pause and use the native QA save-copy command. Check that resulting archive against the manifest:

```bash
bun scripts/verify-warden-scenario.ts \
  qa-evidence/warden-clearing/QA-Warden-clearing.timber.manifest.json \
  '<native QA checkpoint>.timber'
```

The verifier fails on missing/moved/retyped/unfinished authored objects, lost original beavers, missing berm voxels, duplicate identities, changed map dimensions, or unresolved GUID candidates. It reports native station staffing, inventories and whether a fresh fire snapshot exists. An archive produced by the generator itself passing these checks is an offline consistency result, not proof of native loading.

Native acceptance sequence:

1. Load the generated save, inspect the layout and loading errors, allow native staffing/hauling, and capture a quiet-world timing interval.
2. Save through the game, verify all expected survivors and stocks, reload that checkpoint, and repeat verification.
3. Ignite the isolated pine. Correlate actor movement, Warden phases, station/equipment stock, committed Water application and simulator readback. A heat/water delta alone does not establish a completed response.
4. Save/reload an actual active response when available, and inspect the return. Then test the separate grove for spread/reaction timing.

## September 9 executed validation

Generated archive: `ExperimentalSaves/QA Generated Warden 2026-09-09/QA-Warden-clearing-v1.timber`.

- Source SHA256: `fec30ceac28ef8aad07e3e32795e0ddabc5aae11e01c47d456514d15e33cf8cd`.
- Generated SHA256: `a9c4d48f804f318e38746d7c8ee3de2ef6ed662ba7e2c4782bb6ef5966c4100d`.
- 22 focused Bun tests and TypeScript checking pass, including the native Path alias regression.
- 140 focused Warden/native-serialization assembly tests pass. These do not run the game.
- Current Release DLLs/data deployed with a complete previous-installation backup. All four bundles and their manifests match the recorded September 8 Unity build; shader/asset inputs match that build. `UnityComputeFireSimulator.cs` changed subsequently and was rebuilt as managed code.
- After the user accepted Steam's launch dialog, attached to PID77371 without relaunching. Fresh bridge access was `development`. The earlier obstacle was tool attachment to Steam, not missing authorization to accept the dialog.
- Native load, save and reload preserve all 42 authored objects, the four terrain voxels and all 13 beavers. The Warden staffs itself and naturally fills from zero to Water20.
- The native loader canonicalizes the accepted `Path.IronTeeth` alias to `Path`. The generator now emits `Path`; the verifier admits the documented native migration for the first generated archive's manifest. A failing regression test preceded the correction.
- The isolated-tree test proves physical approach, committed application, carried Water1→0, and target-cell Water0→2 / burning level5→0. Native approaching and returning checkpoints both reload and continue successfully.
- Gameplay limitations remain: the target tree died before water arrived; an upper tree cell remained burning after the ground-cell application. A separate single-burning-cell test burned out before application, with safe withdrawals and retained Water. It did not spread to either neighboring tree.
- Quiet updates cost median27.414ms, including15.403ms readback. A 12-update active incident cost median27.436ms. These are instrumented fire-update timings, not a whole-frame profiler or a large-settlement benchmark.

See the [full native validation report](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/warden-generated-scenario-live.md) for the experiment boundaries, phase evidence, timing table and remaining gameplay questions.

The game is left paused on the clean supplied setup. `QA-Ready-Warden.timber` is a fresh native copy in the same settlement, with Water20, all original beavers alive, and zero burning cells.

Local artifacts, installed-mod backup, manifests, native checkpoints, test/deployment logs, and bundle provenance are under `qa-evidence/generated-warden-scenario-2026-09-09/` and the named ExperimentalSaves settlement. The older paused completion automation remains paused.
