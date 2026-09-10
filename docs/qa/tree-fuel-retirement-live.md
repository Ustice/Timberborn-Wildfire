# Native harvested-tree fuel retirement

Source `2497558`, macOS Timberborn experimental `v1.1.2.4-52e959e-xsm`, September 10, 2026. Ordinary logging now removes vanished tree fuel during play. Reloading the result preserves all fire fields exactly.

## Defect and correction

The [Fire Bell preparation run](firebell-preparation-live.md) recorded harvested native trees with no yield while their simulator cells retained fuel. Production uses legacy world import; the newer owned-material registry is not yet its live publication path. No native cutting event refreshed that import.

A native decorator now observes `Cuttable.WasCut`, `GoodStack.GoodStackDisabled`, and tree deletion. It only records affected coordinates. Before the next fire tick, the runtime rereads the current world sources and queues fuel, flammability, occupancy and burning updates for affected cells that have no remaining fuel source. Heat, wetness and transport are untouched. Remaining logs or another fuel-bearing body prevent retirement; the update never grants fresh fuel or restores fuel already spent by another body. Duplicate pending coordinates coalesce. World unload clears pending coordinates.

## Native proof

The controller launched the application normally with **no CLI arguments**. Process inspection confirmed the executable path alone. The 44 installed data, assembly and bundle files matched the committed source/build outputs. A copied `QA-FireBell-Paths220` checkpoint supplied the existing lumberjack and construction site. Tree-cutting designations and the fixture's twenty-hour workday were set through ordinary UI controls. No command supplied logs, completed construction, changed fuel or ignited a fire.

The lumberjack harvested pine `0aa2b816-9543-4574-967f-5e5793df1340` at native `(22,10,4)`. Before harvesting it had two Logs of native yield. Afterward it was dead with zero yield. Native notifications queued three-cell retirement before fire ticks 392 and 393. The second notification was harmless and did not replenish material.

| Cell | Before | After | Meaning |
| --- | --- | --- | --- |
| 21022 | 4872 | 4096 | Fuel 8 to 0; ground occupancy retained |
| 26022 | 4872 | 0 | Fuel 8 to 0; vacated canopy occupancy removed |
| 31022 | 4872 | 0 | Fuel 8 to 0; vacated canopy occupancy removed |

These were the only three packed-cell changes between ticks 220 and 544: the other **114,997 cells were identical**. In particular, the separate living incident pine at `(27,10,4)` retained its fuel. Saving and reloading the tick-544 result preserved every FIRE field, the harvested native entity, and all nonempty native inventory goods lists exactly. No additional fuel cleanup occurred on reload. The complete Player log, including unload, contains no exception or dispatch failure.

## Checkpoints and checks

Names retain nominal requested ticks; the actual ticks below come from native save contents.

| Native checkpoint | Actual tick | SHA-256 |
| --- | ---: | --- |
| `QA-TreeFuel-Before220` | 220 | `7f06728dbf7bbfb40789c7297d4f77eab32f31f604e018ba3066665c089e8d46` |
| `QA-TreeFuel-Observed341` | 341 | `3cd594836c730127c430b150273a92d14ebaf55700cb0d5a1df961d2089d684b` |
| `QA-TreeFuel-After541` | 544 | `092d20fd2cc9f9affc0827b9e20c6f9448efbc977a5abe77b4d892ef95299618` |
| `QA-TreeFuel-Reload544` | 544 | `c371715202dda4b02c95c1e703a2e6397821330495eb555d7cf6730d9c8aea8f` |

The initial retirement regression reproduced three failures and one passing overlap control. The completed native suite passed **1,858 tests, zero failures or skips**, including five retirement and pre-dispatch checks. Local evidence is in `qa-evidence/tree-fuel-retirement-2026-09-10/`: comparison script and JSON, exclusive-save receipts, checkpoint summaries, test/deploy logs, installed-file hashes, no-argument process record, and complete Player log. Timberborn was closed and the controller lock released afterward.

## Remaining limits

This is a bounded correction to legacy import, not activation of the owned-world lifecycle. New construction and planting, live stock-material transitions, and preservation of distinct overlapping material histories still need coherent production integration. Native deletion is wired but was not separately exercised here. Nonzero residual heat/water preservation is covered by the command-shape regression; this logging run had no fire. The current-world reread is event-driven, but its cost has not been measured on a representative large colony. Fire Bell dispatch, physical water supply and the broader first-release acceptance gates remain unfinished.
