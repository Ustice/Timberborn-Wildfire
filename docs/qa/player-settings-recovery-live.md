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

This proves settings persistence, construction-warning recovery and preservation/resumption of an existing fire. It does not establish active responder cancellation/recovery on the master switch, balanced default ignition rates, representative-map performance or clean release-package acceptance.
