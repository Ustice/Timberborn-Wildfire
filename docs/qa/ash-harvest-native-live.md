# Native finite ash collection — 2026-09-11

The Ironteeth gatherer physically collected three clean ash units and deposited three `FertileAsh` goods. A normal reload during the first return preserved the carried unit, capacity reservation, executor state, position, and entire Wildfire snapshot exactly. Nearby contaminated ash and distant control fields remained unchanged.

## Failure and fix

The native gatherer's original `SimpleOutputInventory` declared FertileAsh capacity 20, but `InRangeYielderGoodAllower` reduced its limit to zero: simulated ash has no native plant yielder. An unchanged fixture failed repeatedly with `no_ash_capacity`. The fix gives gatherers a dedicated, finite public output named `Wildfire.FertileAshOutput`, capacity 20, and preserves their ordinary fruit output. Material capture declares these as separate inventory roles.

## Native sequence

Evidence: `qa-evidence/fertilizer-designations-2026-09-11/`. Timberborn 1.1.2.4 experimental, macOS, normal launch without arguments. The installed 45 files matched their source artifacts; 1,909 native tests passed, including finite output and separate ownership checks.

The forester and gatherer were placed and completed through native controls. Earlier fixture preparation supplied only district construction materials and science. The harvest fixture authored three clean ash units at `(22,25,4)` and three contaminated units at `(21,25,4)`; it did not create harvested goods, worker cargo, reservations, or jobs. The gatherer was prioritized for fertile ash through its normal panel.

| Save | Fire tick | Nearby clean field | Carried | Stored |
| --- | ---: | ---: | ---: | ---: |
| QA-Ash-OutputLoaded893 | 893 | 3 | 0 | 0 |
| QA-Ash-OutputRun8 | 896 | 3 | 0 | 0 |
| QA-Ash-OutputRunNext | 899 | 2 | 1 | 0 |
| QA-Ash-CarrierReload899 | 899 | 2 | 1 | 0 |
| QA-Ash-FirstDeposit | 903 | 2 | 0 | 1 |
| QA-Ash-Planting | 925 | 0 | 0 | 3 |

`harvest-conservation-checks.json` verifies all six checkpoints; `carrier-reload-checks.json` verifies exact reload state. Native `GoodCarrier` holds the returning unit, and `GoodReserver` identifies the exact dedicated output inventory. The first deposit increased the visible colony resource total by one.

This proves collection of authored clean field ash on a reachable ground path. It does not establish natural deposition balance, contaminated-water mutation, generic hauling, or physical fertilizer application; those require their own evidence.
