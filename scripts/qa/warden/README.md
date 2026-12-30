# Iron Teeth Warden

Run one command at a time on the development Mac with Steam running and
Timberborn and the Unity editor closed. Accept the normal mod prompt.

- `bun scripts/qa/warden/play.ts observe` resumes a Warden carrying one charge.
- `bun scripts/qa/warden/play.ts pause` pauses the station before unpausing time.
- `bun scripts/qa/warden/play.ts recall` pauses the station after the refill at
  step 91, then follows the tree past burnout to step 186.

The launcher checks the private applying save by SHA-256, copies it under
a disposable name, and uses the same lock and verified restoration as the
[Fire Bell](../bell/README.md). It loads the release assembly with development
QA disabled and a separate observer. Screenshots, logs and saves stay local.
Recheck an existing run with `python3 -B scripts/qa/warden/check.py TRIAL_FOLDER`.

## One pine, two heights

The December 12 Mac runs began at step 84 with a loaded Warden and 20 water
at the station. The observer checks all four pieces, tank fit, the nozzle
position against actual wand vertices, visible water crossing the gap and
arrival at the correct height. A paused workplace must produce zero jets.

The early check at step 91 covered only the lower cell. Calling the whole
pine extinguished at that point was incorrect. The expanded check reads
both heights in the save and follows the same tree and beaver through 126.

| Step | Station running | Station paused before first spray |
| --- | --- | --- |
| 85 | Lower fire out, upper fire still active | Warden withdraws with water |
| 91 | Pack refilled, 19 in station, upper fire active | Pack retained, 20 in station, both burning |
| 96 | Second jet puts out the upper fire | Both still burning |
| 126 | Living pine, cuttable yield retained, empty pack | Dead stump, zero logs, charge retained |

The station was back at 20 by the end of both runs. The station count alone
does not measure the cost. The first charge was already on the worker and the
settlement continued moving goods. The two jets followed two applications.
Hand contact and hose clearance on other approaches still need review.

The recall trial isolates the second trip. Compare it with the ordinary run
using `python3 -B scripts/qa/warden/check.py OBSERVE_FOLDER RECALL_FOLDER`.
The full Wildfire snapshots matched at step 91, just before the station pause.
The Warden withdrew with the second charge and never fired it. The tree died
at step 114. At 126 the base was wet and the upper cell was burning. The
dead tree still listed two logs. At 150 the last flame went out. By 186 the
tree was a stump with zero cuttable logs. No harvest was attempted. A single
spray bought time in this incident but did not save the tree or preserve its
yield through burnout. Other fuels, weather and approaches remain untested.

## Capture the two applications

```sh
WILDFIRE_SPRAY_FILM=1 bun scripts/qa/warden/play.ts observe
python3 -B scripts/qa/warden/film.py TRIAL_FOLDER
```

The observer buffers up to 112 cropped frames per pass and releases the first
sequence at the intermediate save. Keep recording out of performance tests.
The encoder checks both impacts and produces two silent clips at measured
game timing. The station walk between clips is omitted. The separate
`pine.png` shows the outcome near step 125 in either mode. Inspect and crop
media before sharing. Keep all saves, trial directories and logs private.

### December 21 replay

On Experimental .157 the Warden approaches the crown from the other side of the pine after refilling. Check the direction from the Warden to the selected height and measure flight along the nozzle-to-target line. The nozzle must still connect to the wand and visible triangles must reach the target. At tick 91 the packed base and crown are 6918 and 37703. At tick 126 they are 6918 and 6919. The audit also recognizes the original paired checkpoints for archived recordings.

## Station stock and response time

```sh
WILDFIRE_STATION_CAMERA=1 bun scripts/qa/warden/play.ts observe
WILDFIRE_STATION_CAMERA=1 bun scripts/qa/warden/play.ts empty
python3 -B scripts/qa/warden/check.py OBSERVE_FOLDER EMPTY_FOLDER
```

The empty variant removes only the station’s 20 stored Water from a
disposable copy. Every other uncompressed save entry and the rest of
world.json must match. Both outdoor tanks start with 30 units each. The
Warden already carries one. The observer opens the Water menu and checks
the loaded station sprite and the marker against native inventory. The
station camera and the sprayer camera are separate options.

On December 12 two stocked and two empty runs put out the lower cell at
step 85. At 91 both stocked Wardens had a refill and both empty-station
Wardens were waiting. The second application came at 96 in both stocked
runs and at 104 and 107 in the empty runs. Both empty stations went from
0 to 1 and back to 0 before rising to 7 and 14. At step 126 all four trees
were alive. The upper cell retained six fuel units with a reserve and five
without. The observation is specific to this layout. It does not establish
a fixed travel penalty or a minimum stock target.

## Fitting the Warden coat

The coat is a private art study. The player kit still has four pieces of Warden gear. From the repository root, with the local Timbermesh exporter installed, use the [authored GLB](../../../art/fire-response/attachments/WardenSkirt.glb) to make a fitting sample. Use a trusted extracted player folder for both checks.

```sh
blender -b --factory-startup --python-exit-code 1 --python scripts/art/export_warden_skirt.py
export WILDFIRE_QA_PACKAGE=/path/to/extracted/Wildfire
sample="$PWD/artifacts/warden-tailoring/WardenSkirt.IronTeeth.timbermesh"
WILDFIRE_QA_SKIRT="$sample" bun scripts/qa/native/check.ts
```

The editor imports the sample with the installed Timbermesh importer and stand-in materials. The belt and upper garment stay fixed while thirteen hinges respond to a synthetic walking motion. Each stud shares its panel’s joint. The check bakes 96 poses, checks pause and settling, and exercises hiding and removal on a mock pack socket. It cannot establish fit on an adult.

On the idle QA Mac, use the normal disposable Warden trial for the actual fitting. The first command is the control. The second adds the coat only to the Warden in that copy. Run them separately.

```sh
bun scripts/qa/warden/play.ts observe
WILDFIRE_QA_SKIRT="$sample" bun scripts/qa/warden/play.ts observe
```

Both trials compile the observer against the extracted player. The sample stays outside the mod directory and the observer imports it once when the Warden is paused. Check the stationary front, side and rear views, the deployed hose and both trips back to the station. Check tail and paw clearance and the hem at ground level. Compare with the control at ordinary camera distance. The fitting observer measures the hem at every visible update. A brief dip during a four-legged run can fall between screenshots. The `SKIRT floorY` line gives the minimum height relative to the character origin and its sample number. This flat route cannot verify stair or body clearance.

Compare the two private archives with `python3 -B scripts/qa/warden/check.py --fitting CONTROL_FOLDER FITTED_FOLDER`. This checks both archived installations against their launch records and the same player files. It requires the same starting save, both water applications at matching fire steps, unchanged Wildfire snapshots at steps 91 and 126, the three paused views in each run and a nonnegative minimum height for the fitted garment. Compare frames 65, 77 and 89 side by side for clipping. Matching simulation results alone cannot verify the fit.
