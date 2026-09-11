# Replacement storage for cancelled buckets

The previous return root retained an exact destination indefinitely. A full tank could eventually accept its bucket, but a deleted tank left `ReturnDestination` missing forever even when the district had another safe tank.

Recovery now first tries the original destination, then searches the current district's native active Water inventories using existing capacity, validator, access and route checks. Replacement search allows an escape route from danger. Rebinding requires the same pending return assignment, an idle actor with no current executor or reservations, and exactly one unreserved equipment Water. A changed assignment cannot be overwritten. The operation changes only the destination; arrival still reserves capacity and transfers the native good through the existing guarded path. It never restores the cancelled fire target or suppresses a fire.

Missing or full storage without a suitable alternative preserves the bucket and defers another recovery attempt. A later eligible tank can be selected. This also applies when the old destination becomes unsafe or changes district membership.

The full installed-assembly test suite passes 1,905 tests. New refusal checks cover missing assignment, a newer binding and a foreign native executor; existing tests cover full-at-arrival conservation and independent assignment persistence. These managed tests do not prove positive Unity liveness or physical travel to replacement storage. The current change is awaiting its copied-save in-game deletion/full-storage and deposit checks.
