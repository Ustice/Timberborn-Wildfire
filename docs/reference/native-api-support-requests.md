# Native API Support Requests

This catalog lists Wildfire calls into Timberborn native APIs that are currently non-public, reflection-only, or type-name-based. It is intended as a Mechanistry-facing support inventory: each entry describes what Wildfire is trying to do, the current unsupported call, and the public support that would remove the brittle dependency.

## Summary

- Highest-risk area: structure burn rollback, because it changes finished buildings back into construction-like states, preserves runtime settings, and interacts with district/build/construction internals.
- Gameplay consequence area: explosions, detonators, tunnels, and soil contamination need public effect APIs so Wildfire can reuse native consequences without reflection.
- Wildfire needs supported ways to order workplace jobs and let beavers return unused supplies before taking another job.
- Visual/read-model area: burned natural-resource visuals need public state/model refresh hooks instead of probing private fields or invoking hidden refresh methods.
- Beaver behavior area: smoke exposure needs a supported way to temporarily adjust worker speed.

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

## Explosions, Detonators, And Tunnels

### Trigger Native Blast Radius Consequences

- Code: `src/Wildfire.Timberborn/Consequences/TimberbornExplosiveInfrastructureConsequences.cs:154`
- Current call: invokes public `ExplosionOutcomeGatherer.GetAffectedTilesPerRadius(Vector3, float)` by reflection, then invokes non-public `ExplosionService.ProcessAffectedTiles(...)`.
- Why Wildfire uses it: explosives or explosive goods touched by fire should use native blast effects instead of approximating terrain/building damage independently.
- Requested support: a public explosion service method that accepts a center/radius and applies the same native affected-tile processing.

### Find And Disarm Detonators

- Code: `src/Wildfire.Timberborn/Consequences/TimberbornDetonatorFireSafetyConsequences.cs:230`
- Current call: resolves `Timberborn.AutomationBuildings.Detonator` with `Type.GetType(...)`, uses generic block-service lookup via reflection, then invokes `Disarm()` with public-or-non-public binding flags.
- Why Wildfire uses it: fire near detonator controls should disarm them as a native safety consequence.
- Requested support: a public detonator/control component contract or service for finding and disarming detonator-like controls at coordinates.

### Find And Explode Tunnels

- Code: `src/Wildfire.Timberborn/Consequences/TimberbornTunnelFireConsequences.cs:269`
- Current call: resolves `Timberborn.Explosions.Tunnel` with `Type.GetType(...)`, uses generic block-service lookup via reflection, invokes `Explode()`, and reads `BottomLevel`.
- Why Wildfire uses it: tunnel fire consequences should reuse native tunnel collapse/explosion behavior.
- Requested support: a public tunnel component contract or service for looking up tunnel objects at coordinates, reading their level metadata, and triggering native explosion/collapse.

## Ash And Contamination

### Update Soil Contamination From Tainted Ash

- Code: `src/Wildfire.Timberborn/Ash/TimberbornAshWorldEffects.cs`
- Current capability: explicitly unavailable. The removed reflection call to concrete `SoilContaminationService.UpdateContamination` only queued rendering changes; it did not update native soil authority.
- Intended effect: tainted ash should contribute to native soil contamination while native simulation owns spreading, residual decay and persistence.
- Requested support: a public local-source input contract with documented native column mapping, job snapshot ownership, source removal, load ordering and object notification behavior. A direct cache setter is insufficient. See [native authority proof and limits](../qa/tainted-ash-soil-authority.md).

## Work and emergency duty

### Let workplaces offer jobs in priority order

Timberborn accepts the first job a worker can take. Wildfire reads the private `Workplace._workplaceBehaviors` list through [TimberbornWorkplaceList](../../src/Wildfire.Timberborn/Compatibility/TimberbornWorkplaceList.cs). A [Fire Bell offer](../../src/Wildfire.Timberborn/FireBell/BorrowedDutyWorkplaceBehavior.cs) temporarily goes first. When a Gatherer Flag prioritizes a plant, [ash collection](../../src/Wildfire.Timberborn/FireResponse/WorkplaceJobOrder.cs) goes after ordinary gathering and before idle. The harvest executor already uses [CharacterAnimator](../../src/Wildfire.Timberborn/Ash/AshHarvestExecutor.cs) directly for the picking motion.

A public API for ordering offers relative to native jobs would let mods give a time-limited offer first refusal, then restore its previous position while preserving other mods’ changes.

### Let workers return supplies after an interruption

Wildfire reads the private `BehaviorManager._rootBehaviors` list through [TimberbornAdultRecoveryRoots](../../src/Wildfire.Timberborn/Compatibility/TimberbornAdultRecoveryRoots.cs). An adult can still be carrying a bucket or a dose of fertilizer after losing their job. [Return priority](../../src/Wildfire.Timberborn/Beavers/AdultRecoveryOrder.cs) lets that beaver return water or fertilizer after urgent needs and before taking up ordinary work.

A supported way to register a behavior just before the worker root would let these trips finish independently of employment. The same ordering should apply when loading a saved trip.

## Natural-Resource Burn Visuals

### Detect Leftover/Stump State

- Code: `src/Wildfire.Timberborn/Visuals/TimberbornRuntimeBurnedTextures.cs:300`
- Current call: reads `Cuttable._leftoverModel` to detect whether a natural resource is in leftover/stump state.
- Why Wildfire uses it: burned texture application should avoid treating leftover models as active burnable fuel visuals.
- Requested support: a public `Cuttable`/natural-resource property that reports leftover, stump, cut, or regrowth visual state.

### Drive Native Natural-Resource Lifecycle And Model Refresh

- Code: `src/Wildfire.Timberborn/Visuals/TimberbornRuntimeBurnedTextures.cs:216`
- Current call: invokes `GoodStack.DisableGoodStack()` with public-or-non-public binding flags after taking stack inventory.
- Code: `src/Wildfire.Timberborn/Visuals/TimberbornRuntimeBurnedTextures.cs:320`
- Current call: finds `Timberborn.NaturalResourcesModelSystem.NaturalResourceModel` by full type name and invokes `ShowCurrentModel()` with public-or-non-public binding flags.
- Code: `src/Wildfire.Timberborn/Visuals/TimberbornRuntimeBurnedTextures.cs:849`
- Current call: invokes `GatherableYieldGrower.RemoveYield()` with public-or-non-public binding flags.
- Why Wildfire uses it: when fire kills, scorches, or leaves behind crops/trees, native visual models must refresh so the player sees the right state.
- Requested support: public lifecycle and refresh methods for disabling stacks, removing yield, and showing the current natural-resource/crop model after external lifecycle changes.

The former private `WateredNaturalResource.StartDryingOut()` calls were removed. Native soil moisture owns drought timers; fire damage must not create an independent drought death countdown.

## Beaver Smoke Exposure

### Temporarily Adjust Worker Speed

- Code: `src/Wildfire.Timberborn/Beavers/TimberbornBeaverFieldBehavior.cs:365`
- Current call: gets `Worker.WorkingSpeedMultiplier` with public-or-non-public binding flags and writes it during smoke/choking effects.
- Why Wildfire uses it: beavers exposed to smoke should cough/choke and work more slowly while the exposure persists, then restore their prior speed.
- Requested support: a public modifier stack for worker speed/status effects, or a documented property/method for temporary speed multipliers with restoration semantics.

## Public Reflection Worth Replacing

These calls are not strictly non-public, but they are still brittle because they depend on type-name strings or reflection to access public generic APIs.

- `src/Wildfire.Timberborn/Consequences/TimberbornDetonatorFireSafetyConsequences.cs:298`: generic `IBlockService.GetObjectsWithComponentAt<T>` invocation where `T` is a type resolved by name.
- `src/Wildfire.Timberborn/Consequences/TimberbornTunnelFireConsequences.cs:337`: same pattern for tunnel lookup.
- `src/Wildfire.Timberborn/Consequences/TimberbornTunnelFireConsequences.cs:371`: public `BottomLevel` read by reflection because the tunnel type is not referenced directly.

## Mechanistry Contact Framing

Wildfire is trying to stay adapter-only: the fire simulation remains host-agnostic, while Timberborn-specific consequences reuse Timberborn-native lifecycle, construction, district, work, explosion, contamination, and visual systems. The current non-public calls are not attempts to bypass gameplay rules; they are places where public modding APIs do not yet expose the native operation that best matches the player-facing consequence.

Useful umbrella ask: "Can Mechanistry expose supported modding APIs for external world consequences: damage or rollback a finished building into repair/construction state, apply native explosion/tunnel/detonator consequences, mutate soil contamination, schedule custom workplace behaviors with priority, refresh natural-resource visuals, and apply temporary worker-speed/status modifiers?"
