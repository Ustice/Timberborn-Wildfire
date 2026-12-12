# Standing timber after a fire

Run `bun scripts/qa/plant/check.ts` on the development Mac with Timberborn and Unity closed. The check needs a licensed Unity editor and the installed Timberborn 1.1.2.9 managed assemblies. Optional paths are `WILDFIRE_UNITY_EXECUTABLE` and `TIMBERBORN_MANAGED`. Each run writes a new directory under `artifacts/grove/plant-*`. It never launches the game, deploys a mod or opens a settlement.

A real worker should still need to cut a burned tree. Calling DecreaseYield for fire damage triggers Cuttable's harvest callback immediately. The [alternative trial](../salvage/README.md) used that behavior to drop a log and attracted workers into a burning stand. Here a mature two-log pine loses one log silently on exhaustion. Previously reserved work keeps its original offer for this experiment. An immature pine supplies nothing.

## Three editor processes

1. Build synthetic entities backed by Unity game objects and the installed components. Exercise native mortality, the optional standing salvage adapter, Cuttable.Awake and YielderRemover.ReserveForRemoval. Serialize each named reservation and tree.
2. In a fresh editor load both entities, restore yield before native reservation reconciliation and call CompleteReservation. Require one cut, the right cargo, zero loose inventory, an overridable stump and a released reservation. Save again.
3. In a third editor reload the stump and carrier. Require zero cuts on load and the same cargo. An independent Python check compares all six world entries by identity, including the named cuttable reference.

| Mature pine | Saved standing logs | Logs in hands after pickup and reload |
| --- | ---: | ---: |
| Unburned | 2 | 2 |
| Burned before reservation | 1 | 1 |
| Burned after reservation | 2 | 2 |

The check supplies a small component cache, inventory, growth timer and goods catalog. It invokes the installed game methods on the Unity runtime. The editor's JSON library needs the game's string writer. The [managed tests](../../../tests/Wildfire.Timberborn.Tests/NativePlantWorldTests.cs) exercise the native stream reader and writer with the game's JSON library.

This isolates stock conservation. It does not verify a real worker's route, deposits at a flag, the complete game loader or other mods. The after-reservation rule also leaves a potential balance exploit if a job is abandoned. The rule is experimental. The ordinary forest launch and public damage action do not enable it. The field project can compile it for an isolated pond study with `-p:StandingSalvage=true`.
