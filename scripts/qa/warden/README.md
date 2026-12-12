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
