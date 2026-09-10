# Residual heat reload — September 10, 2026

Gameplay source `2477d43`, local development Release on macOS / Apple M2 Pro, Timberborn `1.1.2.4-52e959e-xsm`. This corrects the 24-cell heat loss found in the [Folktails physical water trip](folktails-physical-water-trip-live.md). Timberborn launched normally without arguments; borrowed-duty admissions reported disabled throughout this run.

## Correction and source validation

Reload previously replaced an entire saved cell with its native import whenever the cell lacked live fuel but retained heat. That erased residual heat from air and terrain and could recreate imported wetness. Reload now reconciles fuel, flammability and occupancy with the native world while preserving saved heat and wetness. A live fuel owner retains its saved fire state; removed fuel cannot regain burning state.

Regression commit `0aff12e` produced five expected failures. After the correction, all nine focused persistence cases passed, including warm air, wet terrain, stale stump fuel and removed solid occupancy. The full native suite passed **1,848 tests, zero failures or skips**. No shader code changed. All 12 installed DLL/PDB/bundle files matched their build outputs.

## Native reproduction

Loaded the unchanged `QA-Folktails-Bucket228` through the native menu, paused at tick 228, and created an exclusive native save `QA-Folktails-HeatReload228` before advancing simulation.

- All **115,000 packed fire cells are identical** before and after reload; the previous build changed 24. All other serialized FIRE fields are identical too. This is FIRE-record parity, not a claim that the complete native archive or derived ash timestamps are identical.
- Ibuax retains the same phase, position, one Water and independent return assignment. Both burning pine cells retain their exact saved fuel, heat and burning bands.
- On the first owned tick, restored fire intent cancels and the actor returns the unused bucket through native arbitration. Return completes at tick 232 with admissions disabled.
- At native checkpoint `QA-Folktails-HeatRecovered250`, private cargo is empty and the return assignment is cleared. Native inventories contain 297 Water and ordinary carriers hold 14, preserving the initial total of **311**. No repeated pickup or application occurred. The unsuppressed pine burns out, as expected for cancelled fire intent.

The complete native log contains no exception or dispatch failure. The original bucket save remains SHA256 `1cb6984ea17593db49124d3c48522e3db61c37c40e77e3e040805ce9c52c2813`. Timberborn was closed and the controller lock released after verification.

Local evidence is retained in `qa-evidence/residual-heat-reload-2026-09-10/`: red/green/full-suite logs, deployment receipt and installed hashes, native-save receipts and extracted entities, exact FIRE comparison, recovery trace and complete Player log. This closes the observed heat-loss regression; it does not certify every response/aftermath persistence path. Normal Fire Bell admission, controls and complete containment remain the next substantial gameplay work.
