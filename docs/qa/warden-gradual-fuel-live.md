# Warden containment and forest aftermath — September 10, 2026

On source **`c16c66e`**, an ordinary Warden made two physical water trips and saved a burning pine. The same initial fire with the station paused killed the tree. A wider seeded forest fire overwhelmed the single station, then burned out and cooled completely. These runs extend the [gradual-fuel Fire Bell results](fire-response-timing-live.md) to Ironteeth and expose the remaining balance and performance work.

Verification used Timberborn `1.1.2.4-52e959e-xsm`, macOS / Apple M2 Pro, DevelopmentQA Release, default combustion parameters, a 100×50×23 map and 13 beavers. All **45 installed file hashes** matched the previously rebuilt `c16c66e` installation. Timberborn launched normally **without command-line arguments**. One controller owned copied saves and the game session; no gameplay source changed in this run.

## Matched normal response

`QA-Gradual-WardenPrepared66` and `QA-Gradual-WardenUnprepared66` are exact copies of the earlier prepared and paused-station quenching fixtures. Both initial captures had identical complete packed fire/transport fields, native clock, wind and drought state. Each had 310 Water across native inventories. The two sampled burning cells, 21027 and 26027, belonged to pine `f77ac7c6-0b1d-4096-83fb-4be6fa38e263` at (27,10,4), initially with eight fuel each.

Warden `2507fdb2-6c48-46f4-9491-a5b59edbba3a` (Veakuajay), employed by station `01082fc2-012d-4917-9850-012ad782ebde`, completed two normal applications, first to the lower cell and then the upper cell. No QA command supplied the worker, bucket or suppression effect. At tick 90 there were no burning cells; the pine remained alive, with fuel 7/8, zero heat and water two in each sampled cell. By tick 110 the worker had no active sortie or response cargo and was executing ordinary `WanderRootBehavior`.

| Matched endpoint, tick 140 | Prepared, including reload | Station paused |
| --- | --- | --- |
| Native tree | Alive; Healthy panel observed | Dead; native fire kill recorded at tick 103 |
| Log yield | Two | Zero |
| Sampled fuel | 7 / 8 | 0 / 0 |
| Heat / burning | Zero | Zero |
| Total native inventory Water | 308 | 310 |

Reloading the protected tick-110 save preserved **every packed fire/transport cell and every nonempty native goods inventory**. Continuing to tick 140 preserved the survivor and water totals. There was no native dying timer on the protected tree.

The local 55-second `warden-two-trip.mp4` records the native response through the second return. It does not show final ordinary-work completion; that boundary is established by the tick-110 save. `protected-healthy140.png` captures the native Healthy panel.

## Wider forest incident and recovery

The disposable `QA-Gradual-ForestSeed66` derives from the prepared fixture. Only heat and burning fields changed: the old isolated two-cell ignition was cleared and 12 existing forest cells at x34–35, y8–9, z3–5 received heat 15 and burning one. Existing fuel, wetness, terrain, entities, goods and workers were preserved. Its SHA-256 is `1e0ab9662fc101bddfdbe7ecc953389f763fc89c9c29185cfa8d6ec2b0efad2f`.

This is a QA-seeded wider incident, not evidence of natural ignition. Reconstructing burning counts from native dispatch deltas gave a peak of **327 cells at tick 84**. Captures recorded 114 burning cells at tick 96, 165 at 126, 139 at 156 and 51 at 186. The final three burning cells went out at **tick 308**. At tick 318 residual heat remained; by **tick 348 all 115,000 cells had zero heat**. No speculative cooling change was necessary.

The Warden applied two Water goods to cell 20934, which reignited amid surrounding fire. Later targets went out before application; the worker withdrew, retained one unused private Water good and resumed ordinary sleep. Total Water was **308**, including the retained good. No active response executor remained. This verifies finite use and unused-charge recovery during an incident that the station could not contain; it does not prove all withdrawal routes safe.

Comparing surviving entity identities with the initial world found **112 pines and 40 oaks newly dead**. All 13 beavers remained alive. The original isolated pine remained unburned. Native screenshots show the active forest edge and the cooled aftermath.

## Reload boundary

Reloading the cooled tick-348 forest save preserved every nonempty native goods inventory, the retained private Water good, the entire transport array and all native living/dead resource flags. Fuel, heat, wetness and burning fields also matched.

The complete packed fire field was **not byte-identical**: 36 cells changed from `0x1300` to `0x1000`, clearing flammability three to zero while retaining zero fuel/heat/water/burning and terrain one. Every changed cell belonged to an original blueberry bush already removed before the save. No bush returned and no fuel or good was refilled. These fixtures use the legacy fire save representation. The exact differences are recorded for a focused check of live material cleanup versus reload reconciliation; this report does not classify them as a demonstrated gameplay failure or claim complete persistence parity.

A subsequent source check confirms that the legacy reload path imports current native flammability for absent material, while the shader retains flammability after fuel exhaustion. Its combustion gate requires positive effective fuel, so these recorded zero-fuel differences cannot ignite by themselves. The tree-only live vacancy listener does not cover removed blueberry bushes. This narrows the observation to legacy material metadata reconciliation; it does not prove the broader removed-owner lifecycle complete.

## Timing and acceptance limits

Native dispatch timings were measured without video recording or transcoding during either sample:

| Sample | Ticks | Median | Nearest-rank p95 | Maximum |
| --- | --- | ---: | ---: | ---: |
| Protected aftermath, no fire deltas | 111–140 | 26.535 ms | 29.348 ms | 30.387 ms |
| First forest spread interval | 67–96 | 47.548 ms | 89.258 ms | 99.120 ms |

The forest interval produced up to 746 deltas per dispatch. These are DevelopmentQA native dispatch costs, **not whole-frame FPS or release performance acceptance**. Thirteen beavers do not represent a populated colony. The wider fire establishes a useful stress case for tuning; it does not close the specifically requested slow-reactable preset comparison or all-route balance.

Local evidence is under `qa-evidence/warden-gradual-fuel-2026-09-10/`: installed hashes, fixture provenance, native exclusive-save receipts, recordings/screenshots, complete Player log, dispatch trajectories, timing calculations, reload differences, and `compare.py` / `comparison.json` with **23 passing bounded checks**. The log scan found zero exceptions, dispatch failures, mobilization failures or nonzero visual-effect failures. The game was closed and the controller lock released.

Normal small-incident containment now has evidence for both factions on the gradual-fuel baseline. Remaining first-release work includes natural ignition and prevention, player controls and coverage feedback, broader route/interruption cases, material cleanup reconciliation, representative performance, and clean packaged acceptance. Public release remains separate.
