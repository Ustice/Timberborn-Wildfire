# Replacement storage for cancelled buckets

The previous return root retained an exact destination indefinitely. A full tank could eventually accept its bucket, but a deleted tank left `ReturnDestination` missing forever even when the district had another safe tank.

Recovery now first tries the original destination, then searches the current district's native active Water inventories using existing capacity, validator, access and route checks. Replacement search allows an escape route from danger. Rebinding requires the same pending return assignment, an idle actor with no current executor or reservations, and exactly one unreserved equipment Water. A changed assignment cannot be overwritten. The operation changes only the destination; arrival still reserves capacity and transfers the native good through the existing guarded path. It never restores the cancelled fire target or suppresses a fire.

Missing or full storage without a suitable alternative preserves the bucket and defers another recovery attempt. A later eligible tank can be selected. This also applies when the old destination becomes unsafe or changes district membership.

The full installed-assembly test suite passes 1,905 tests. New refusal checks cover missing assignment, a newer binding and a foreign native executor; existing tests cover full-at-arrival conservation and independent assignment persistence. The copied-save native checks below now establish positive recovery and actual deposits.

## In-game recovery, September 11

Source and installation **`a9b848b`** matched all 45 deployed file hashes. Timberborn launched normally without arguments. The copied Folktails team incident used a QA-seeded pine fire, with ordinary Fire Bell recruitment and native water collection. Three volunteers carried one Water each; the fourth consenting worker continued the original job. No QA command assigned the responders or supplied their buckets.

Turning off **Enable Wildfire** through native Settings cancelled the three active approaches. After 15 seconds of native simulation, all three buckets were deposited, all four employees were executing their original donor jobs, and total native Water remained 300. The complete packed FIRE record stayed frozen at tick 946.

| Recovery case | Native observation |
| --- | --- |
| Original small tank demolished through its native panel | Demolition recovered its 18 Water; two return assignments lost their destination, while all three buckets remained intact. After native travel, the surviving medium tank held all 300 Water and all volunteers resumed their donor jobs. |
| Both tanks full | A copied fixture filled the medium tank to 300 and small tank to 30. All three buckets and pending assignments survived 55 seconds; total Water remained 333. Ordinary jobs continued between retries. |
| Capacity becomes available | A copy of that full-storage checkpoint changed only medium-tank Water from 300 to 297. Native reload and 15 seconds of simulation deposited all three retained buckets, restoring the tank to 300. Total Water was 330, accounting for the explicitly removed three fixture goods. |
| Missing destination saved and reloaded | An exact copy of the native demolition checkpoint retained both missing destinations and all three buckets on reload. Native recovery deposited the buckets into the surviving tank and restored all original jobs, with 300 total Water. |

The full-storage and three-slot inputs are authored capacity controls; they do not claim ordinary consumption freed the space. Pickup, demolition, cancellation, physical recovery and final deposits were native gameplay. Total Water includes all native inventories and ordinary carried goods.

The complete FIRE record remained unchanged during each disabled recovery interval. Reloading the demolition checkpoint reconciled exactly two removed-tank cells: 21823 changed `0x1401` to `0x1400`, and 26823 changed `0x1001` to zero. No other packed cell changed. This clears absent material and upper occupancy; complete pre/post-demolition-reload field parity is therefore not claimed.

Local evidence: `qa-evidence/responder-settings-2026-09-11/`, including fixture provenance, native save receipts and hashes, `compare-recovery.py` and `recovery-comparison.json` with **23 passing checks**. The session log contained no exceptions. These bounded cases do not establish every unsafe-route or district-transfer outcome, nor the separate Warden master-switch behavior.
