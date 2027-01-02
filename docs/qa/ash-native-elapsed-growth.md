# Growth on clean ash

[TimberbornAshGrowthConfigurator](../../src/Wildfire.Timberborn/Ash/TimberbornAshGrowthConfigurator.cs)
binds one late ticker in the game context. The native timer supplies ordinary
growth. Each settled native tick can add a fraction of a plant's full growth
for clean ash at its roots.

```text
elapsedDays = FixedDeltaTimeInHours / 24
bonus = clamp(multiplier - 1, 0, 0.10) * (elapsedDays / GrowthTimeInDays)
```

A plant on strength 3 ash with a ten-day duration gains an extra 0.01 of
its full growth per eligible day. Paused, grown, dead and dying plants
receive no bonus. The ticker samples eligibility at the end of the tick,
so a plant that resumes during it can receive the full tick's bonus.
Loading, viewing the field, synchronizing ash and applying decay grant no time.

## From soil to timer

1. **Read the current field.** On the native thread, check that parallel
   ticks have finished before and after reading. Wildfire must be enabled,
   initialized and safe to observe. Use the current published transport
   field. Restored deposit entries alone cannot establish eligibility.
   Reuse the copied requests across revisions only for the same fire system,
   grid and immutable transport data. Recheck the world and revision before
   publishing a new observation.
2. **Prepare under `CaptureAtRest`.** Resolve each clean deposit through the
   native block list. The plant's `CoordinatesAtBaseZ` must match the full
   cell and a terrain column ceiling. A tall tree can occupy two cells but
   gains growth only at its base. A separate plant on the terrace above can
   qualify at its own base. Keep the first eligible request per growable in
   field order and validate its identity, lifecycle and duration.
3. **Apply once under `TransferInventory`.** An earlier plant's completion
   callback can move or replace the next plant. Recheck the entity, Unity
   liveness, block, cell membership, soil column and duration. Read the
   current living and dying components together for the rate calculation.
   A moved plant loses this tick's bonus. An invalid owner or duration on a
   live candidate fails the transaction. A failed native completion may
   already have changed the plant, so the coordinator blocks saving and the
   interval cannot be replayed.

## Regression checks

```sh
dotnet test tests/Wildfire.Timberborn.Tests --filter FullyQualifiedName~AshGrowth
```

The managed fixtures use installed timers and components with supplied
state. Check split intervals, pause and resume, replacement during a
callback, stacked soil, duplicate requests, save/load and failed completion.
`LastApplication` describes the last completed plan. It can stay unchanged
on a skipped tick. The deposit service's counters cannot prove timer progress.

For a [settlement replay](settlement-season.md), compare saved growth on
the same plant over equal native ticks on clean ash and on contaminated
ash. Check an unmodified plant as a control. Reload between observations
and check for extra progress before resuming. Keep application receipts
separate from growth evidence. The [field and timer experiment](finite-fertilizer-runtime-gpu.md)
documents the narrower GPU check with a supplied worker setup.
