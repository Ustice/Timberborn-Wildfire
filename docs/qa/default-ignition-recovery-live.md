# Default ignition and workshop recovery

The installed development build `0685ac4` exercised the default natural ignition policy in Timberborn `1.1.2.4-52e959e-xsm` on macOS. A dry, staffed Grill passed the normal-climate missed-roll and successful-roll controls; native drought used the fourfold chance. The resulting damaged workshop cooled, accepted paid native repairs, and resumed its interrupted production. These bounded controls do not claim an unattended multi-season balance run.

## Default opportunities

The disposable Folktails colony has 13 beavers, one eligible Grill, no vegetation ignition candidates, and finite water. Its earlier normal production save contains four logs, 28 potatoes, eight grilled potatoes and 80% workshop fuel. The source at `(16,14,4)` has zero native soil moisture and packed wetness. Only the saved fire clock was changed for the normal-climate controls. For the drought control, native day and cycle day were also advanced from 3 to 20, inside the saved one-day drought following 19 temperate days. No heat, material, source readiness, inventory, or ignition parameter was authored for these controls.

| Native opportunity | Observation |
| --- | --- |
| Normal climate, tick 480 | `interval=480 roll=63 chance=1/64 selected=none`; all fire cells and transport remained unchanged. |
| Normal climate, tick 44640 | `roll=0 chance=1/64 selected=21416`; completed GPU result reported `started=true`. The following saved tick 44641 contained burning level 3, heat 4 and remaining fuel 4 at that source. |
| Drought, tick 4800 | Native observation reported `drought=true drought_multiplier=4 interval=480 roll=0 chance=4/64`; the completed GPU result started fire, and the same-tick native save contained one burning cell. |

The `default` preset remained active. The large normal-climate tick is an authored deterministic opportunity phase, not evidence that native weather stayed temperate for 93 days. The drought's native UI showed day 20 and 0.6 days remaining; the metadata preview still described the original source save's day 3.

A separate probe executes the actual compiled Core policy over 64 seeds and 4,096 opportunities per seed. Normal climate selected 4,143 of 262,144 opportunities (1.5804%); drought selected 16,453 (6.2763%). Increasing eligible candidates from one to 64 changed no success/failure result. Average completed gaps were 62.43 and 15.87 opportunities respectively. These are policy measurements, not native survival rates. In the populated native timing fixture, 30 fire ticks advanced about 0.0651 game days, suggesting roughly one default opportunity per day at that cadence. Previously measured nearby prepared responders applied their first water in about 12 fire ticks; travel, staffing and water constraints remain decisive.

## Consequence, repair and reload

The normal-climate fire converted the Grill to the damaged native entity `99c3d391-b288-4291-a711-c26b63de76ed`. Four consenting volunteer workplaces had zero desired workers, so this is the unprepared case. Inventory endpoints must not be attributed to firefighting: normal colony water use continued.

By actual tick 44706, all 115,000 fire cells had zero heat and burning. The simulator retained two units of clean ash. The damaged Grill retained four production logs, 27 potatoes, eight grilled potatoes, its interrupted recipe state, and 19 of its required 25 construction logs.

A copied save added exactly six logs to the existing district center. Native builders delivered four by tick 44736 and all six by tick 44780. The same Grill finished construction; its assigned worker resumed the recipe, whose progress increased from approximately 48% to 78%. All remaining production inventory stayed exact, and the district center's supplied logs were exhausted. The 25 construction logs remain incorporated in Timberborn's native construction inventory.

Reload at 44780 preserved the complete Grill entity, every native inventory and all entity IDs exactly. The complete simulator fire/transport record also remained unchanged. The original full-Wildfire comparison deliberately failed: the derived ash creation tick reset to reload time. Loading the damaged source also replaced the obsolete original Grill's burn-ledger identity with the current native entity. These differences are retained in the raw evidence rather than described as a byte-exact overall reload.

## Evidence

Local artifacts are under `qa-evidence/natural-default-2026-09-11/`: source hashes and authored-field provenance, actual Core rate and phase projects, native opportunity logs, named save receipts, `default-checks.json` (17 passing ignition/aftermath assertions), the original repair comparison, and `default-repaired44780.png`. Saves remain in the disposable `QA Generated Folktails 2026-09-10` settlement. Some filenames contain requested target ticks; each saved snapshot and JSON summary records the authoritative actual tick.

The ash restoration regression and subsequent native verification are recorded separately below. Default ignition does not establish clean-package acceptance, other source-template balance, or general containment guarantees.

## Ash restoration correction

The restoration seam now imports saved ash history before reconciling it against authoritative simulator transport. Positive transport determines quantity, contamination and source state; an explicitly empty transport field removes stale entries. Legacy snapshots without transport retain their existing ash migration path. This also preserves the native-day decay clock instead of resetting it on every load.

Four regression cases execute this persistence seam. Before the fix, both clean/tainted history cases and the empty-transport case failed; the legacy case passed. Afterward the complete native suite passed **1,910 tests**, with no failures or skips. No simulation shader changed.

The deployed candidate then passed **15 native evidence assertions** in `compare-ash-restore.py`:

- The repaired tick-44780 save reloads with the complete Wildfire snapshot and every inventory byte-for-byte equal.
- An aged copy changes only native day/cycle day to 18. Reload retains the original day-3 ash history, full fire records and inventories. Three ordinary fire steps reduce simulator ash from two units to one, update the derived entry to one, and advance the decay day to 18 while preserving birth history. This is an authored elapsed-day boundary, not a 15-day native playthrough.
- A separate copy clears only the two ash units in simulator transport, leaving the stale `ASH` entry intact. Native reload removes that derived entry, leaves the complete fire/transport record unchanged, and preserves every inventory.

All 45 deployed artifacts match their build sources (`ash-warden-parity.json`). The corrected source and its tests are in the ash restoration commit associated with this report. The concurrently deployed normal-construction Warden blueprint is a separate acceptance check.
