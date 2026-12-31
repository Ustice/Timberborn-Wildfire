# Native API Support Requests

These are the Timberborn operations where Wildfire still relies on private members,
reflection or a fallback that loses native state. The most consequential gap is
repairing a burned building while preserving its identity.

## Structure Burn Rollback

The [legacy adapter](../../src/Wildfire.Timberborn/Consequences/TimberbornStructureBurnDamageRollbackTargetApi.cs)
can replace a damaged building with an unfinished one. The replacement loses its original
entity identity. A supported transition to a repairable state on the existing entity would
avoid deletion and the need to restore native settings. The owned-material system does
not use this replacement to transfer fuel ownership.

| Operation | Current dependency | Requested native support |
| --- | --- | --- |
| Rebuild the structure and its dependents | [StructureReconstruction](../../src/Wildfire.Timberborn/Consequences/StructureReconstruction.cs) captures placement, resolves the stack and calls `RecoverableGoodProvider.DisableGoodRecovery` directly on distinct native and child providers. It deletes blocks and uses [CreateAsUnfinished](../../src/Wildfire.Timberborn/Compatibility/TimberbornConstructionRebuild.cs). | Preserve dependent structures and reconcile recoverable goods with fire losses exactly once. |
| Flush district changes | Normal eligibility excludes district centers. The fallback in [StructureReconstruction](../../src/Wildfire.Timberborn/Consequences/StructureReconstruction.cs) reads `_districtService` and `_districtUpdater` and invokes both change processors. | Provide a supported way to complete district removal before replacement. |
| Reset construction progress | [StructureConstructionProgress](../../src/Wildfire.Timberborn/Consequences/StructureConstructionProgress.cs) reflects the build time calculator and progress setter. | Set normalized progress after damage. |
| Preserve an interrupted batch | [Manufactory snapshot](../../src/Wildfire.Timberborn/Compatibility/TimberbornRebuildManufactorySnapshot.cs) restores the recipe, fuel, progress and private `_ingredientsConsumed` flag. | Restore the batch without paying for inputs twice. |
| Preserve inventory policy | [Inventory snapshot](../../src/Wildfire.Timberborn/Compatibility/TimberbornRebuildInventorySnapshot.cs) reads `_ignorableCapacity` and uses the replacement inventory’s `_goodDisallower` to initialize it before restoring stock. | Preserve capacity, allowed goods and input/output policy while keeping the new owner. |

## Explosions, detonators and tunnels

| Effect | Current dependency | Requested native support |
| --- | --- | --- |
| Blast damage | [Explosive infrastructure](../../src/Wildfire.Timberborn/Consequences/TimberbornExplosiveInfrastructureConsequences.cs) calls `ExplosionOutcomeGatherer.GetAffectedTilesPerRadius` and the non-public `ExplosionService.ProcessAffectedTiles` through reflection. | Apply native blast consequences at a given center and radius. |
| Disarm a control near fire | [The detonator adapter](../../src/Wildfire.Timberborn/Consequences/TimberbornDetonatorFireSafetyConsequences.cs) resolves `Detonator` by name and reflects the generic block lookup and `Disarm`. | Find and disarm a control at a given coordinate. |
| Tunnel collapse | [The tunnel adapter](../../src/Wildfire.Timberborn/Consequences/TimberbornTunnelFireConsequences.cs) resolves `Tunnel` by name and reflects the generic block lookup, `BottomLevel` and `Explode`. | Find tunnels at a coordinate, read their level and trigger the native explosion. |

## Soil contamination from tainted ash

The [ash adapter](../../src/Wildfire.Timberborn/Ash/TimberbornAshWorldEffects.cs)
cannot add contamination to native soil. `SoilContaminationService.UpdateContamination`
only queues rendering changes. A supported local source needs a native column mapping,
a defined lifetime across job snapshots and save loads, and notifications for affected
objects. Timberborn should own spread and decay. See the [soil authority checks](../qa/tainted-ash-soil-authority.md).

## Work and emergency duty

### Let workplaces offer jobs in priority order

Timberborn accepts the first job a worker can take. Wildfire reads the private `Workplace._workplaceBehaviors` list through [TimberbornWorkplaceList](../../src/Wildfire.Timberborn/Compatibility/TimberbornWorkplaceList.cs). A [Fire Bell offer](../../src/Wildfire.Timberborn/FireBell/BorrowedDutyWorkplaceBehavior.cs) temporarily goes first. When a Gatherer Flag prioritizes a plant, [ash collection](../../src/Wildfire.Timberborn/FireResponse/WorkplaceJobOrder.cs) goes after ordinary gathering and before idle. The harvest executor already uses [CharacterAnimator](../../src/Wildfire.Timberborn/Ash/AshHarvestExecutor.cs) directly for the picking motion.

A public API for ordering offers relative to native jobs would let mods give a time-limited offer first refusal, then restore its previous position while preserving other mods’ changes.

### Let workers return supplies after an interruption

Wildfire reads the private `BehaviorManager._rootBehaviors` list through [TimberbornAdultRecoveryRoots](../../src/Wildfire.Timberborn/Compatibility/TimberbornAdultRecoveryRoots.cs). An adult can still be carrying a bucket or a dose of fertilizer after losing their job. [Return priority](../../src/Wildfire.Timberborn/Beavers/AdultRecoveryOrder.cs) lets that beaver return water or fertilizer after urgent needs and before taking up ordinary work.

A supported way to register a behavior just before the worker root would let these trips finish independently of employment. The same ordering should apply when loading a saved trip.

## Natural resources

[Plant admission](../../src/Wildfire.Timberborn/Runtime/TimberbornEntityComponentCells.cs)
reads the active state of `Cuttable._leftoverModel` to distinguish a standing tree
from its stump. A public lifecycle property would let the adapter make that
distinction independently of the rendered model.

The [crop](../../src/Wildfire.Timberborn/Visuals/TimberbornTextureCropBurnConsequenceApi.cs)
and [tree](../../src/Wildfire.Timberborn/Visuals/TimberbornTextureTreeBurnConsequenceApi.cs)
adapters use reflection for `DisableGoodStack` and `ShowCurrentModel`. Crops also
use `RemoveYield`. Public methods for removing yield, disabling depleted stacks
and refreshing a plant's model would let these operations follow the native lifecycle.
Timberborn already owns drought timers.

## World changes

A feed of changed cells and entities for block placement, terrain, water, moisture,
contamination and plant lifecycle would let Wildfire limit repeated checks. It needs
a complete initial reading and a way to detect missed changes so it can safely rescan.
