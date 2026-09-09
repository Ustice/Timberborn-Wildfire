# Generated scenario and Warden native validation

Actual Timberborn 1.1.2.4-52e959e-xsm gameplay on macOS / Apple M2 Pro, September 9, 2026, PID77371. Release DLLs/data built at `d4296a2`; subsequent authoring commits change scripts/tests/docs only. The deployed four shader bundles and manifests match the recorded September 8 Unity build, with unchanged shader/asset inputs. Full hashes and build logs are retained locally. No gameplay tuning or response implementation changed during these experiments.

## What is proven

The [generated clearing](generated-warden-scenario.md) loads, supports native staffing/hauling, and survives native save/reload. Its Warden can fetch finite water, physically approach a reachable fire, commit an application and return. Approaching and returning saved phases both restore and continue. This is a bounded Ironteeth fixture result, not whole-mod or release acceptance.

The sole controller attached after the user accepted the one-shot Steam launch argument. The fresh bridge reported `command_access=development`. UI operations used the computer-use tool; pause/resume and exclusive native save copies used the file bridge. No second game process or concurrent Unity/deploy session was started. Source saves were read only; the original healthy archive's SHA256 was rechecked after testing.

## Authoring and native round trip

The authored archive contains910 entities: the healthy base's916, minus48 unreferenced natural resources, plus42 new objects. Native import independently reported910. All42 new identities/templates/positions, all13 original beavers and all4 berm voxels survived initial native saving and a loaded native checkpoint's second save. Inventories and finished-building defaults initialized successfully. The dry berm did not require a water-array rewrite.

The first verifier run caught32 path template changes. Installed `Buildings/Paths/Path/Path.blueprint.json` explicitly lists `Path.IronTeeth` and `Path.Folktails` as backward-compatible names for `Path`. The paths survived; their saved names were canonicalized. The generator now emits the canonical name, and the verifier recognizes this exact documented migration. A red/green regression covers the alias and still rejects an unrelated replacement template.

The Warden began empty and unassigned. Native simulation assigned beaver2507fdb2-6c48-46f4-9491-a5b59edbba3a and filled the station to20 Water. No inventory-adjustment command or saved worker-job edit supplied it. The retained district starts with public Water, and the authored tanks retained their30 Water each; this run does not establish that a specific tank was the source or test renewable water production.

## Isolated tree: application and continuation

Station01082fc2-012d-4917-9850-012ad782ebde is at24,14,4, entrance25,17,4. Target pinef77ac7c6-0b1d-4096-83fb-4be6fa38e263 is at27,10,4; ground cell21027. The native selected-tree command confirmed these coordinates and queued **two** tree-cell heat inputs. Its normal sustained ignition scheduler maintains that small cluster for up to12 dispatches. This is a controlled ignition test, not an unforced spread measurement.

| Native checkpoint/update | Evidence |
| --- | --- |
| Clean supplied, tick65 | Station Water20; private equipment empty; tree alive; zero burning cells |
| First incident update, tick66 | Two cells begin burning; native consequence reports one killed tree |
| Fetching, after completed tick68 | Actor-owned Warden behavior selects21027 |
| Approaching checkpoint, tick72 | Station19; private Water1; actor at23.5,4,16.25999 moving toward25.5,4,10.5 |
| Application update, tick77 | Applying→AwaitingApplication→Returning with “Water applied”; private Water consumed; target Water2 and burning level0 |
| Subsequent return | Native response completes and the actor resumes ordinary behavior |

The tick72 target had fuel8, heat14, Water0 and burning level5. At tick77 it had fuel4, heat8, Water2 and burning level0. The executor's committed callback consumes one native Water and submits `AddWater:3`; the same GPU step's evaporation/transport can leave2. The callback status, changed native inventory, physical actor position and native serialized GPU field support application together. An unrelated water delta alone would not.

Two active-phase reload checks followed:

- Reloaded `QA-Generated-approaching`: native serialization retained Phase2, the actor-owned `WardenBehavior`, destination and private Water1. Resuming reached Applying/AwaitingApplication and committed another application in this separately restored timeline, ending with no carried Water.
- Reloaded that timeline's Phase5 return checkpoint: the Warden replanned its route, reached the station, reported “Response complete,” and saved with no active executor or equipment payload. This is an empty return after application; it does not establish every charged/critical-needs interruption variant.

**Gameplay limits:** The tree was already dead on tick66, eleven updates before the application. Extinguishing its ground cell did not reverse death. At the later return checkpoint, the ground cell was extinguished but cell26027 directly above it was still burning (level4, heat13, fuel8). The station reported no safely reachable fire. A successful single-cell application therefore does not mean the entire tree fire is extinguished or every highlighted cell is serviceable.

## Single-cell grove experiments

To avoid directly heating neighboring trees with the cluster command, two disposable copies of the clean native supplied checkpoint were edited through the verified WF1 codec. Only cell21123, at23,11,4, changed; dimensions, other cells, native actors, jobs and inventories stayed intact. The native game re-saved each loaded input before simulation, confirming exactly the intended one-cell state. The exact preparation script and hashes are in the evidence directory.

1. **Heat pulse only:** Set heat15, with no burning flag and no sustained input. It cooled away, produced no ignition or tree death, and did not trigger a response across30 updates. One hot cell is not equivalent to a maintained ignition source.
2. **Established fire:** Set that same single cell to heat15 and burning level1. No other cell was hot/burning on native reload. The Warden fetched Water, withdrew when the approach became unsafe, retried carrying the retained Water, then withdrew when the fire ended. The seed tree died on tick68, its cell depleted on72 and stopped burning on73: eight updates after the65 starting checkpoint. Neither neighboring grove tree died or ignited, and the separate isolated pine remained healthy. No water application occurred; the actor retained Water1.

The small grove did **not** reproduce rapid neighbor-to-neighbor spread. These cases do show that ignition setup, brief target lifetime and safe-route availability materially change the apparent response. A larger native incident with recorded ignition inputs is needed to assess the original fast-spread observation. The selected-tree QA command's maintained cluster must not be mistaken for naturally propagated spread.

## Periodic cost

Measured existing fire-dispatch and synchronous GPU-readback timers from the actual game log. All quiet samples reported zero deltas. Samples include initial dispatch overhead; p95 uses sorted sample index `floor((n-1)*0.95)`. Timings are elapsed durations, and readback is included in dispatch.

| Interval | Samples | Dispatch median / p95 / max | Readback median / p95 / max |
| --- | ---: | --- | --- |
| Quiet world, ticks1–65 | 65 | 27.414 / 31.799 / 86.271ms | 15.403 / 18.782 / 38.143ms |
| Isolated incident, ticks66–77 | 12 | 27.436 / 31.454 / 33.616ms | 16.655 / 18.416 / 20.014ms |

The configured cadence is one second of accumulated Unity update time. Paused gaps do not count as fire-response time. The quiet and active medians are nearly identical here, supporting a largely fixed periodic cost at this100×50×23 grid size. Each median dispatch exceeds a60fps frame budget, so synchronous work is a credible hitch source. These timers do not measure whole-frame stalls, every native consequence, large settlements, or establish a regression against a matched earlier build. No performance fix or active-frontier optimization was attempted.

## Results to act on

- Treat tree survival/reaction time and single-cell versus whole-tree suppression as explicit gameplay decisions. Slowing propagation alone would not fix the demonstrated early death and remaining upper fire.
- Improve response feedback around unavailable approaches and remaining inaccessible fire; the native panel can truthfully say Water applied while the player still sees the tree burning above.
- Profile the periodic synchronous readback/dispatch before choosing an optimization. The zero-delta interval still pays a measurable cost.
- Reuse the generated fixture and native checkpoints for changes; keep forced ignition and natural spread experiments distinct.

## Artifacts and final state

All checkpoints are under `~/Documents/Timberborn/ExperimentalSaves/QA Generated Warden 2026-09-09/`. `QA-Ready-Warden.timber` is the clean native handoff:42 authored objects,13 living beavers, station20 Water, and zero burning cells. The game is left paused on that clean supplied world with the station panel selected.

Local evidence root: `qa-evidence/generated-warden-scenario-2026-09-09/`. Key artifacts include `native-{initial,supplied,reloaded,ready}-verification.json`, native-save hashes, approaching/application/return actor records, `isolated-native-state-sequence.json`, delta/event timelines, both one-cell input manifests, separated runtime logs, timing JSON, installed-mod backup and deployment provenance. `Player-final.log` contains the full run; the focused exception/dispatch-failure scan found none.

Validation:22 focused Bun tests, TypeScript checking,140 focused Warden/native-serialization assembly tests, and the native gameplay checks above. Shader bundles were hash/provenance verified rather than rebuilt during the game session. No release was published and the older completion automation was not resumed.
