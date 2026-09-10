# Reactable Warden incident — September 10, 2026

Source `c71f56c`, local Release build on macOS / Apple M2 Pro, Timberborn `1.1.2.4-52e959e-xsm`. This continues the [evaporation correction](tree-evaporation-survival-live.md). The Warden now reaches upper fire cells and survives a previously crashing stump transition. Useful whole-tree containment remains unaccepted.

## Changes and source verification

- Tree death uses the registered material destruction threshold, separately from native harvest-value capacity. A Pine's threshold is 6 accumulated damage units; its two-Log accounting capacity remains 24. Tests verify survival at damage 4 and 5, death at 6, restored partial damage, and depletion. This is a reversible rescue-oriented prototype, not accepted final tuning.
- The Warden can select safe working positions up to two levels below an elevated fire. Selection still requires a native path accepted by the existing safety field. Application rechecks actual position and bounded horizontal/vertical reach. Twelve focused cases cover elevated targets, blocked or unsafe routes, and reach limits.
- Once a tree has become a burned stump, later canopy changes cannot request its earlier dead-tree visual. Pending native yield receipts still retry. Already-charred native materials count as an already-satisfied visual operation; a zero update without that evidence still fails.

The regressions were demonstrated before their fixes. The final complete native Release suite passed **1,843 tests, zero failures/skips**. No shader or asset inputs changed; deployment reused the existing bundles.

## In-game failure and corrected stress run

At `ebd803b`, the Warden applied water to lower cell 21027 at tick 78 while the pine remained alive with damage 4. The tree became a stump at tick 81. A second physical trip reached upper cell 26027 and applied water at tick 89. The subsequent canopy consequence requested the earlier dead-tree visual, received zero material updates, and threw. The native transaction guard correctly rejected an unsafe error save; this run did not reach its planned final checkpoint.

The preserved error report has SHA256 `6a77fd8dca6fcae0bdfe4893bdc7e3956e763c684356ac9c911d271db692a6ec`. After `c71f56c`, an uninterrupted replay from the healthy tick-65 source repeated stump creation at 81 and upper application at 89, then reached tick 110 and completed a native save without that failure. The Warden returned after both applications and retained one unused Water when a third target disappeared. An additional replay from the saved tick-78 first application also completed through 110, but has a different heat-input history and is not an identical incident replay.

The stress comparison used identical copies of `QA-Generated-supplied.timber`, SHA256 `de4e64a07d21c9805a5da3e1e62888f83daca92185aa2785639b417f1d14e177`. Both used `qa-delta-stimulus selected-tree` on Pine entity `f77ac7c6-0b1d-4096-83fb-4be6fa38e263`. The control station was paused through its normal building control before ignition; its native checkpoint confirms `PausableBuilding.Paused=true`, 20 Water, and no assigned worker.

**This command supplies repeated heat, not just an initial spark.** Both runs applied the initial heat at 66 and subsequent maximum-heat inputs at 67–74, 77, 80 and 81. The scheduler delays repetitions while other inputs are queued. Both trees died at 81, accumulated damage 16, and exhausted both cells by 95. Both had zero burning cells at 110. These results establish stress behavior, not a useful rescue or ordinary ignition balance. Reload clears the temporary heat scheduler, explaining why a mid-incident reload cannot serve as the same-input control.

## Containment comparison without repeated heating

Both branches load the exact same `QA-Evaporation-FirstUpdate.timber` checkpoint at tick 66: an alive, undamaged pine with two burning cells, each fuel 8 / heat 13 / water 0 / burning level 4. The prepared station remains enabled; the control station is paused through the normal UI before advancing. The complete saved Wildfire snapshot is identical in both initial captures, SHA256 `6f03ec614e745bb4f4db2d9cbf72674ba9cfdf92f9b2ddf511887a69651238c6`. No new ignition commands are issued. This is a QA-seeded fire followed by normal simulation and response, not natural-ignition acceptance.

The prepared Warden fetches at 67, carries Water at 71, and applies to the lower cell at 77. It returns, refills, and applies to the upper cell at 88. The pine dies at 90 and becomes a stump at 95. At 110, lower-cell fuel 4 and water 2 remain; upper fuel is exhausted; total damage is 12; neither cell burns. The worker has finished its sortie and retains one unused Water. This demonstrates persistent lower-cell suppression but not whole-tree rescue.

| Measured outcome | Prepared | Station paused |
| --- | --- | --- |
| Native tree death | Tick 90 | Tick 81 |
| Committed water applications | 2 | 0 |
| Lower / upper fuel at 110 | 4 / 0 | 0 / 0 |
| Accumulated tree damage at 110 | 12 | 16 |
| Burning cells at 110 | 0 | 0 |

Both runs reached 110 without logged exceptions or dispatch failures and completed exclusive native saves. Both logs contain zero repeated-heat registrations. The prepared run preserved some simulated fuel and delayed death, but did not save the pine or its native cutting yield. These distinctions matter when judging gameplay usefulness.

## Remaining work

The next experiment must resolve why the same one-Water dose stops the partially depleted lower cell but fails to stop the fuller upper cell, including evaporation and the shader's existing-fire heat floor. Do not tune response timing around the repeated-heat QA stimulus or treat a single-cell `Water applied` message as proof that a tree was extinguished. A successful first milestone needs a meaningful prepared-versus-unprepared outcome, safe physical work, finite resources, and understandable feedback.

Local evidence is in `qa-evidence/reactable-warden-2026-09-10/`: failing and corrected native logs, red/green tests, deployment logs, exclusive native-save receipts, checkpoint extracts, and the error report. Installed DLL parity was verified. Timberborn was closed after the final save and the controller lock released. No public release or older paused automation was changed.
