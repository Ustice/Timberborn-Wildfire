# Tree survival on evaporation — September 10, 2026

Source `c1cd65d`, local Release build on macOS / Apple M2 Pro, Timberborn `1.1.2.4-52e959e-xsm`. This isolates one cause of the early tree death recorded in the [September 9 Warden scenario](warden-generated-scenario-live.md). It does not accept overall fire tuning or complete firefighting.

## Cause and correction

The healthy scenario pine starts with packed fuel 8. The tree consequence sink considered either fuel loss or water evaporation, then killed any considered tree whose remaining fuel was below the absolute cutoff 12. Consequently, losing one water band could kill an undamaged pine. The original tick 66 log records zero damage candidates and one killed tree.

The correction requires recorded burn damage before death or burned-leftover consequences. An undamaged, nonempty tree losing its last water band can instead enter native drying. It adds no new saved state and does not change the existing mortality cutoff after actual fuel loss.

Regression cases exercise fuel 8, 11, 12 and 15 through the real damage service and tree sink. Before the correction, the first two incorrectly killed the tree; the other two passed. Afterward, all four and all 38 focused tree/owned-tree tests passed. The complete native Release suite passed **1,826 tests, zero failures/skips**.

The full run also exposed a stale QA factory test after local development builds began enabling mutations by default. That test now distinguishes admitted development access from diagnostic rejection before native dependencies. Its diagnostic branch was separately executed with `-p:WildfireDevelopmentQa=false` (one pass). This is factory admission evidence, not packaged-release gameplay acceptance.

## Native comparison

The controller copied `QA-Generated-supplied.timber` to `QA-Evaporation-2026-09-10.timber` without changing its world payload. Source SHA256 `de4e64a07d21c9805a5da3e1e62888f83daca92185aa2785639b417f1d14e177` was rechecked after the run. The installed mod was backed up before deployment; installed DLL parity and all eight prior shader bundle/manifest hashes were verified. The fresh game reported `command_access=development`.

The selected pine was the original entity `f77ac7c6-0b1d-4096-83fb-4be6fa38e263`, at native `(27,10,4)`, ground cell 21027. The same `qa-delta-stimulus selected-tree` command queued two heat inputs at tick 65. This is maintained QA ignition, not naturally propagated fire or ordinary player acceptance.

| Checkpoint | Observed result |
| --- | --- |
| Tick 66, first fire update | Fuel 8, heat 13, water 0, burning 4; damage 0; killed trees 0. Native tree remains alive and enters drying. The selected-tree panel displays drying with 13.6 days remaining. |
| Tick 75, first actual fuel loss | Four damage units applied out of capacity 24. The unchanged absolute mortality rule kills the pine. |
| Tick 77, Warden application | Actor physically reaches `(25.5,4,10.6)`, logs `Water applied`, and saves in Returning phase with no equipment Water payload. Ground cell has fuel 4, heat 8, water 2, burning 0. Cell 26027 above it remains burning at level 4. |

The first-update native save completed at tick 66, SHA256 `3f6848e4bf5c03e1163bdf990f9c302fe4561bfc97bce121548d139ff90654f9`. Inspection confirms no native death flag, unchanged two-Log cutting yield, and the native drying-progress field. A second exclusive native save records the tick 77 application. Neither save was reloaded in this run, and return arrival was not retested.

One initial command used selector `tree`, which chooses another imported tree rather than the selected entity. That command was never simulated: the controller reloaded the unchanged copy and verified tick 65 with zero queued changes before issuing `selected-tree`. The rejected comparison setup is retained in the evidence directory. The CLI help now names the selected-tree option.

## Remaining gameplay work

The correction moves this pine's death from tick 66 to tick 75; water still arrives at tick 77. Making trees rescuable therefore also requires a mortality/timing design change. The pending recommendation is to prototype death after substantial accumulated damage and compare prepared versus unprepared outcomes. The exact threshold is not accepted by this run.

Upper-cell fire remains outside the demonstrated suppression result. Targeting, physical working reach, finite-water application and player feedback must be evaluated together; extinguishing one cell must not be presented as extinguishing the tree.

Evidence: local `qa-evidence/tree-survival-2026-09-10/` contains native test logs, deployment and installed hashes, source/save provenance, command receipts, native-save extracts, and the original/final Player logs. The focused exception/dispatch-failure scan found none. Timberborn was closed normally and the controller lock released after evidence capture. Public release and the older paused automation were untouched.
