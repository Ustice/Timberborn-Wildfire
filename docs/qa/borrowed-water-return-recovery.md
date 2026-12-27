# Returning unused water

The [return assignment](../../src/Wildfire.Timberborn/FireBell/BorrowedDutyBehavior.cs)
survives an interrupted brigade job or a former Warden’s walk. It records
the kind of equipment and an optional destination. The native equipment
inventory owns the water. On reload a missing store leaves the assignment
in place. The next eligible worker decision can [choose another
store](../../src/Wildfire.Timberborn/FireBell/BucketReturnSearch.cs).
Only a brigade bucket can use a bell rack. See the [four-bucket
recall](https://github.com/Ustice/Timberborn-Wildfire/blob/0aa83594169746975fa3d6d858bdb9e1adab1236/docs/qa/settlement-season.md#december-20--four-unused-buckets-and-three-places-at-the-bell)
for a full bell and a deferred deposit after reload.

## Who owns an idle tank?

A Warden can arrive with unused water after a hauler fills the last
space in the station. While employed at a Warden Station, the worker
keeps that unit for the next alarm. Ending a shift alone leaves it there.

[WardenExecutor](../../src/Wildfire.Timberborn/FireResponse/WardenExecutor.cs)
prepares the water recovery behavior at the end of the trip or during
post-initialization. Pausing the station later can dismiss an idle worker
without another Warden tick. At the next native decision the prepared
behavior checks employment and can assign a tank return. A new response
takes ownership of the unit and clears that pending check.

The standby check is transient. Loading an idle worker rebuilds it from
employment and the native tank. An existing bucket or tank return keeps
its saved identity. Urgent native needs still come first. Install recovery
outside behavior selection so the native list stays stable during a decision.

## From assignment to deposit

- Save the assignment on the worker even when the behavior manager saves
  a different executor. A restored return stops the old walk and lets the
  next decision check current access and capacity.
- [Plan the return](../../src/Wildfire.Timberborn/FireBell/BucketReturnSearch.cs)
  against district storage. Other incoming workers count toward available
  room. No worker reserves space while walking. If a hauler claims the
  last slot on the way, end the walk, keep the water and let the next
  decision choose another store.
- [At the entrance](../../src/Wildfire.Timberborn/FireBell/BorrowedDutyExecutor.Return.cs),
  check the endpoint and reserve one space. Check ownership again during
  the transfer. Release only the reservation acquired at arrival. A matching
  reservation on a walking worker can belong to another job. If a callback
  changes stock after debit, block further transactions and unsafe saves.

## Regression checks

The [native bench](../../scripts/qa/native/WardenWalkBench.cs) dismisses
a loaded idle Warden. In a settlement, put out the target after pickup,
fill the station before the Warden returns and save once the worker is idle.
Pause the station both before and after reloading that checkpoint. Follow the
same worker through one pack debit and one district credit. Keep the
station full and check that no spray was paid. For volunteer buckets,
use the [shore and tank replays](settlement-season.md#work-supplies-and-recovery).
