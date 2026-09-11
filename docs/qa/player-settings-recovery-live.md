# Player settings and fire recovery — September 10, 2026

The installed macOS build `e83bde3` adds a Wildfire section at the top of the in-game Settings panel through Timberborn's public `ISettingsController`. It exposes the master switch and visual intensity (25–150%, default 100%) without requiring another mod. Controls inherit the installed game's native toggle and slider classes.

All 45 deployed files match their source artifacts. The settings implementation passes the full 1,903-test native suite; the final styling adjustment passes all 26 focused settings tests and live UI inspection. Shader bundles are unchanged. Timberborn `1.1.2.4-52e959e-xsm` was launched normally, without arguments.

The copied Folktails workshop incident passed these checks:

- Turning Wildfire off at fire tick 201 preserves every entity and the full serialized fire/transport payload exactly. The construction danger warning disappears.
- Running the ordinary game while disabled advances native time and beaver activity while the full fire payload remains unchanged at tick 201.
- A normal process exit and restart retains the disabled setting. Loading the disabled save preserves the fire payload, all inventories, entity identities and complete workshop state.
- Re-enabling through Settings restores the construction warning without changing the fire payload or any entity. Fire simulation then advances normally from tick 201 to 220.
- Moving the visible intensity slider to 67% updates runtime readback. The value survives world reload; the full tick-220 fire payload, inventories, identities and workshop state survive exactly.
- Both controls were returned to their defaults: enabled, 100% intensity. Default simulation tuning remained selected.

`compare-settings.py` passes 17 comparisons. Reload clears `MovementAnimator` and `Walker` on one ordinary beaver in each saved state (one wandering, one walking to sleep); no other entity components differ. This evidence therefore does not claim byte-for-byte equality of every native entity across reload. The final live log has no exceptions or runtime dispatch/mobilization failures.

Receipts, save hashes, comparisons and screenshots are under ignored `qa-evidence/workshop-repair-preservation/`, using `QA-Settings-*` native save copies. `settings-final-panel.png` records the final controls. The initial prototype's internal-box binding failed during live loading; the final implementation uses the game's public controller interface, and subsequent loads passed.

This proves settings persistence, construction-warning recovery and preservation/resumption of an existing fire. The active responder checks below extend that boundary. Balanced default ignition rates, representative-map performance and clean release-package acceptance remain separate.

## Active responders, September 11

On gameplay source and installation `a9b848b` (all 45 deployed hashes matched; 1,905 native tests passed), the [Folktails recovery run](borrowed-return-replacement.md) established three loaded volunteers cancelling and recovering through the master switch, including full storage, native demolition and missing-destination reload.

The independent Warden check loaded a copy of the prepared Ironteeth incident, `QA-Master-Warden66`. Ordinary gameplay collected one station Water and reached the fire approach at tick 74. Turning off Wildfire through Settings preserved the complete packed FIRE record and all 310 native Water goods, including one carried by an ordinary hauler. The Warden withdrew to the station. A hauler had refilled its 20-unit capacity, so the Warden retained the unused charge and resumed ordinary `WanderRootBehavior`.

Reloading an exact copy of that saved active approach while disabled preserved every native inventory and the complete executor state. The worker again withdrew and retained the charge at the full station. The full FIRE record remained frozen during both recovery runs.

After re-enabling through Settings, the worker approached again with that retained charge. At tick 84 the station still held 20 Water and total Water remained 310. At tick 86 the charge was consumed, total Water fell to 309, and the lower target cell was extinguished with heat zero and wetness two. A second ordinary trip quenched the upper cell. At tick 110 there were no burning cells, the pine remained alive, total Water was 308, and neither an active response executor nor private charge remained.

This establishes usable retained Warden water after disable, active-response reload and re-enable. It does not establish recovery after removal of the station or every route interruption. Local `qa-evidence/responder-settings-2026-09-11/compare-warden.py` and `warden-comparison.json` record **13 passing comparisons**, native save receipts and hashes. Master enablement and 100% visual intensity were restored for subsequent work.
