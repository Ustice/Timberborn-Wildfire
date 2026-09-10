# Natural ignition reload and native irrigation — September 10, 2026

The `785b942` natural-ignition build passed native reload and a controlled dry/irrigated-ground comparison. **All 18 evidence checks passed.** This verifies the adapter's use of Timberborn soil moisture, including moisture below the simulator's packed-water threshold. Default long-run pacing remains open. The [workshop follow-up](natural-workshop-ignition-live.md) verifies native Grill activation, pause controls and ignition.

## Burning checkpoint and aftermath

`QA-Natural-Corrected968` was loaded through the normal game menu and captured as `QA-Natural-Reload968`. The entire FIRE line, including all 115,000 packed cells and transport fields, matched exactly. Every nonempty inventory and the complete source Birch entity also matched. Cell 81001 retained `0x7142`, burning level 3; there was exactly one burning cell.

The default preset then advanced the loaded world. At tick 988 the birch remained burning with one fuel band and 22 heated cells. By tick 1018, **every fire cell and heat value was zero**. The source's fuel and one-log yield were exhausted. Settlement Water remained 299 and the previously rescued pine remained healthy with two-log yield. This is a naturally selected, unprotected distant source; its opportunity had been accelerated by the explicit test preset before the checkpoint.

## Controlled native irrigation comparison

Three disposable fixtures derive from `QA-Natural-Corrected955`. They preserve native terrain, water, soil moisture, contamination, clock, inventories and population. For isolation, 740 other tree/bush owners were removed after confirming no remaining entity references to them. Old Wildfire runtime history was removed for a fresh import. The same dead Birch entity is placed on supported, empty terrain in each fixture. **The only world difference between the three fixtures is its root X coordinate.** No native moisture value or water column was authored for the experiment.

| Placement | Native soil moisture | Packed water | Observation |
| --- | ---: | ---: | --- |
| Dry `(18,12,4)` | 0 | 0 | Ignited at tick 8; fuel 2, heat 4, burning level 3 |
| Irrigated `(24,12,4)` | 4.344 | 1 | Rejected at ticks 8, 16 and 24; no heat, fire or fuel loss |
| Irrigation edge `(20,12,4)` | 0.5160003 | 0 | Rejected at ticks 8, 16 and 24; no heat, fire or fuel loss |

Each opportunity used `natural-ignition-test`, with a guaranteed roll and the unchanged native source, moisture and GPU combustion rules. Telemetry showed exactly one registered/sampled source. Both irrigated cases reported `wet=1 selected=none` at all three opportunities. The edge case establishes protection from the native soil observation even when packed-cell water is zero. Native terrain/water/moisture/contamination arrays and all starting inventories matched across the loaded controls.

The dry-case screenshot records the native cause banner. Normal Fire Bell recruitment followed the start: three actors' saved behavior histories entered borrowed duty and returned to ordinary workplace behavior. At tick 38 no actor retained borrowed equipment or an assigned return; the tree had lost its remaining yield and its cell held water 3. Settlement inventory Water was 301. These endpoint observations do not independently certify the exact number or timing of pickup/application/return transactions, and do not establish preservation of this already-dead, low-fuel tree.

This is an isolated source-eligibility experiment in a running colony. It does not establish default incident frequency, seasonal irrigation loss, user-built irrigation infrastructure, a multi-source landscape distribution, or healthy-tree containment. The existing matched Fire Bell and Warden reports cover seeded containment separately.

## Evidence and build

Evidence is local under `qa-evidence/natural-ignition-reload-2026-09-10/`: fixture-generation recipes and hashes, exclusive native saves/receipts, `compare.py` / `comparison.json`, `reload-comparison.json`, opportunity logs, installed-file hashes, `Player-785b942.log`, `soil-wet24.png` and `soil-dry8.png`. Fixtures and captures are in the copied Folktails experimental-save folder.

The game was Timberborn `1.1.2.4-52e959e-xsm` on macOS / Apple M2 Pro, DevelopmentQA Release. All 45 installed files matched source/build hashes. Normal startup used **no Timberborn command-line arguments**. One controller serialized game, saves and deployment.

The earlier blocked handoff resulted from a model-capacity error at the goal-status timestamp, not a Wildfire obstacle or user pause. Work resumed on the user's explicit instruction. The completion goal remains unfinished.

## Player notification follow-up

Source **`36abce5`** replaces repeated consequence labels, internal event counts, cell indices and packed heat values with short player descriptions. Internal event counts can represent repeated simulation changes to one object, so they are retained in diagnostic counters rather than labeled as distinct incidents. Alert priority, throttling, failure handling and focus selection remain unchanged.

All **1,884 native managed tests** passed; the focused nine alert tests also passed. Deployment reused the unchanged shader bundles and verified all 45 installed files. In a normal native reload of the burning checkpoint, tick 985 displayed **“Wildfire: ash has settled on the ground.”** `ash-message985.png` records it, and `alert985.log` retains the original two source events, one coalesced event and zero presentation failures. This visual check establishes the aftermath message; mixed-consequence and new-fire wording is covered by source tests, and notification focus navigation remains a separate live gate.
