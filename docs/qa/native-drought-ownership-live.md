# Native drought ownership — September 10, 2026

Source `88318c7`, local Release on macOS / Apple M2 Pro, Timberborn `1.1.2.4-52e959e-xsm`. A Warden-saved pine now remains **Healthy** before and after reload. The matched paused-station control still dies. This resolves the artificial drought state found during [water-quenching verification](water-quenching-live.md).

## Correction and source proof

The tree and crop adapters directly called private native `WateredNaturalResource.StartDryingOut` after partial fire damage or simulator moisture loss. Native drought normally follows `DryObject` soil-moisture events. Starting that timer independently could make a tree on moist ground dry until reload recomputed the native soil state.

The adapters no longer start native drought mortality. Fire retains accumulated damage, yield loss, death and depletion consequences. Native soil moisture retains its own drought behavior. Old `OWNED4` drying-history flags round-trip as legacy history without replaying a drying action; remaining consequence enum values retain their numeric identities. Pending native yield/visual receipt retries remain admitted.

Focused regressions first produced seven failures and 29 passing controls. After the correction and adjustment of callback-failure fixtures to trigger actual burn consequences, all **1,843 native Release tests passed**, zero failures or skips. Deployment succeeded with installed DLL/PDB and shader-bundle parity verified. The unchanged corrected compute bundle retains SHA256 `5da865f173b0e693aef6229133be9898efc1853f6d22aa6212783e3e649b1ed2`; the preceding shader change has separate actual licensed-Unity evidence.

## Matched incident and aftermath

The controller loaded `QA-Quenching-Prepared66` and `QA-Quenching-Unprepared66` through the native menu. New `QA-Recovery-*` checkpoints confirm identical complete initial Wildfire snapshots: SHA256 `6f03ec614e745bb4f4db2d9cbf72674ba9cfdf92f9b2ddf511887a69651238c6`. Both have an undamaged living pine, two burning cells each at fuel 8 / heat 13 / water 0 / burning level 4, and 310 Water across native inventories. The station is enabled in the prepared case and normally paused in the control. No ignition command or repeated heat stimulus was added.

The Warden fetches and physically applies water to the lower cell at tick 77 and the upper cell at 88, completing its final return at 93. At 110:

| Result | Prepared | Station paused |
| --- | --- | --- |
| Native pine | Alive; normal panel says Healthy | Dead at tick 81; burned-out stump |
| Accumulated fire damage | 4, last changed at 75 | 16, last changed at 95 |
| Lower / upper fuel | 4 / 8 | 0 / 0 |
| Lower / upper wetness | 2 / 2 | 0 / 0 |
| Remaining burning cells | 0 | 0 |
| Cutting yield | 2 Log | 0 Log |
| Native inventory Water | 308 | 310 |

The prepared actor has no active sortie or carried Warden Water. Unlike the earlier build, the survivor has no saved `WateredNaturalResource.DyingProgress` before reload.

Reloading the exact prepared-110 checkpoint preserves every existing Wildfire snapshot record and every native inventory's goods. One additional zero-damage `BURN` registration appears for an unrelated pine sapling, entity `983fa587-c643-4cc5-92a4-8992dc1a14a7`, already present in the native save at `(32, 9, 3)` with growth progress `0.00206160545`. Therefore the complete snapshot hashes differ; this is not a byte-identical whole-snapshot claim. Fire/transport/material fields and the incident's damage records are unchanged.

After ten more dispatch ticks, the rescued pine remains Healthy, alive, at damage 4, with two Log, fuel 4 / 8 and wetness 2 / 2. Native inventory Water remains 308 and no further application occurs. No drought timer appears at either reload checkpoint. All six native checkpoint saves complete; the focused incident and reload logs contain no exception, dispatch failure or failed command.

## Evidence boundaries

This proves useful finite-water Warden response and consistent immediate aftermath on this QA-seeded, reachable two-cell incident. It does not establish natural ignition pacing, dense-forest balance, long-term recovery or full first-release acceptance. Actual drought on dry soil was not exercised in this run; native drought ownership is grounded in the inspected native event flow and removal of the adapter calls. Crop behavior has source regressions, not a separate live crop scenario.

Local `qa-evidence/native-drought-ownership-2026-09-10/` retains deployment and test logs, installed parity, the final Player log, checkpoint receipts/extracts, focused run logs and `comparison.json` with full inventory and snapshot comparisons. Prepared-110 save SHA256: `821bc4975b24993725ab578b3e6ca1ba2c621a895e8fd26e1aa873f54f84d618`; control-110: `ad7fd7eed045eef5f48bd3b4923c4a1212280ec3c176921316672e9a75b96d2a`; reload-120: `290bddb252a6ede55c6f884ee7c7565b909dc2be6ea69bba18dff61568746265`.

Timberborn was closed and the controller lock released. The overall goal remains active. The next major unfinished loop is Folktails: physical finite-water trips and recovery, followed by normal Fire Bell controls. Public publication remains separately gated.
