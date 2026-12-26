# Fire Bell response on the owned runtime — September 12, 2026

This is an owned-runtime regression of the earlier [normal Fire Bell response](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/fire-response-timing-live.md). It establishes paid application and recovery, not successful prevention of lodge damage. The first two runs used runtime `02d2d2b9`, with all 45 installed files matching the build and source. A diagnostic follow-up uses `a009574b`; its native suite passed 2,187 tests and all 45 installed files matched. Launches used no game arguments.

## Ordinary preparation

`QA-Owned-FireBellReady`, in the copied Folktails settlement, starts from the owned-runtime fixture `QA-FreshOwned-FolktailsReload90`. Native controls placed a Fire Bell at `(27,13,4)`, connected its entrance to the existing path, marked trees for cutting, and allowed native workers to supply its ten-Log construction cost. No command created the building, assigned workers, admitted responders, created an intake or supplied water. The bell was staffed by Reakrodi; Ibuax's Lumberjack Flag at `(25,16,4)` was opted in through its normal brigade checkbox. The bell panel showed a keeper on duty and no safely reachable fire before ignition.

This prepared world has 271 stored Water and no active fire. It retains the original fixture's unused QA source, but the subsequent trips selected a separate production intake created automatically at `(30,14,2)`.

## Lodge incident and unused-water recovery

Each run reloaded the same prepared save and used one normal Ignite Entity click on the upper lodge. That tool introduces sustained ignition across the building body; it is more severe than the earlier single-cell pine fixture and does not prove natural-ignition balance.

The first run used the existing 16-hour workday. The keeper left duty around sunset, and the lodge ended with lasting fire damage. No application was established. `QA-Owned-FireBellFirstAftermath` preserves this endpoint; sparse observations do not establish that no application occurred.

The second run changed only working hours through the normal controls, to 24 hours, before ignition. Read-only `qa-borrowed-duty-status` monitoring captured two pickups: Ibuax carried one native Water good toward fire at ticks 1787 and 1807. At ticks 1791 and 1811 the actor entered separate unused-water return behavior with the bucket intact. No `AwaitingApplication` phase was captured, and the last positive water-change tick remained 1782 during both loaded trips. These observations establish recovery, not containment or a definitive cause for abandoning the targets.

`QA-Owned-FireBellExtendedAftermath` has Water 273 in tank `6da40dd0-f565-4a48-9cc4-f4b38877fa3f`, up from 271. Every other existing native inventory/carrier record is unchanged. The automatically created production intake `4f912935-810a-4559-8ffd-e9b9dfafe656` ends with zero clean/contaminated credit and no taint. The complete Player log contains no dispatch, mobilization or exception failure.

The diagnostic follow-up records elapsed trip hours, the actual abort branch and the abort's own elapsed hours. The last value survives the independent return trip resetting its timer. These fields are read-only diagnostics, not saved gameplay state. They distinguish deadline/actor refusal from target, source, route or arrival failure without altering admission or safety rules.

Local evidence is under `qa-evidence/owned-native-staging-2026-09-11/`: `owned-firebell-ready.json`, `owned-firebell-extended-observations.jsonl`, `owned-firebell-extended-inventories.json`, `owned-firebell-extended-Player.log`, and `owned-firebell-diagnostics-*` build/validation records.

## Diagnostic replay and exact aftermath reload

On `a009574b`, the same prepared save, 24-hour workday and one lodge ignition produced a target refusal at tick 1779 after **0.03125 game hours**. The diagnostic branch was `target_unusable`, not actor eligibility or the two-hour deadline. The later trip collected Water at tick 1790, reached `AwaitingApplication` with Water one at tick 1798, then entered its normal empty return at tick 1799 with the return binding cleared and a positive fire-field water change in that tick. That application took **0.75 game hours**. A second pickup was observed at tick 1809; its application transition falls between monitoring windows and is not separately claimed.

`QA-Owned-FireBellAppliedAftermath` at tick 1854 records Ibuax back in the same logging workplace's normal wait behavior, with no equipment stock or assigned return. Native Water is 271. The lodge's owned target 396 retains four material slots with fuel 3/0/1/0, no active burning, and lasting damage two first recorded at tick 1780. Suppression therefore came after the building was already damaged.

A paused normal reload, saved as `QA-Owned-FireBellAppliedReload`, preserves the complete Wildfire snapshot, every native inventory/carrier record, and both intake identity/credit records exactly. Snapshot SHA-256: `ca81c8bf156a5d431f9984bab012075fe8b6d45171a8ba08dfa4aed2f4db16d8`. Evidence includes `owned-firebell-diagnostic-observations.jsonl`, `owned-firebell-applied-Player.log` and `owned-firebell-applied-reload-parity.json`.

The unchanged gameplay code producing different trip timing across native replays reinforces the existing timing boundary: this is a bounded positive, not general containment balance. The two earlier loaded returns did not have abort diagnostics, so their exact causes remain unproven.
