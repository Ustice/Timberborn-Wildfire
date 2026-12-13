using Timberborn.EntitySystem;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    /// <summary>Caller holds the session's same CaptureAtRest guard through staging and the final full reread.</summary>
    internal TimberbornOwnedRestoreObservation CaptureForRestoreDuringScope(FireGrid grid, IReadOnlyList<Guid> requiredRetainedIds)
    {
        var world = CaptureWorldDuringScope(grid, requiredRetainedIds);
        return ObserveRetained(world, requiredRetainedIds);
    }

    internal TimberbornOwnedLifecycleObservation CaptureForLifecycleDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds)
    {
        var world = CaptureWorldDuringScope(grid, historicalIds);
        return ObserveLifecycle(world, historicalIds);
    }

    internal TimberbornOwnedLifecycleRead ReadLifecycleDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds)
    {
        var read = ReadWorldDuringScope(grid, historicalIds);
        var observation = ObserveLifecycle(read.World, historicalIds);
        return new(observation, () =>
        {
            // Exact native references, body facts, environment and membership are rechecked
            // after planning. Then reread death, growth, remnant and historical presence.
            // The verified immutable body records need not be reconstructed a second time.
            read.ValidateUnchanged();
            var liveness = new TimberbornOwnedBodyLiveness(_entities);
            observation.RequireLifecycleUnchanged(ReadRetainedState, liveness.ObservePresence);
            _environment.RequireSettled(grid);
        });
    }

    private TimberbornOwnedLifecycleObservation ObserveLifecycle(TimberbornInitialWorldCapture world, IReadOnlyList<Guid> historicalIds)
    {
        _environment.RequireSettled(world.Grid);
        // Lifecycle captures already contain every current body. Restore alone needs
        // the separate path which resolves retained identities missing from admission.
        var current = new TimberbornOwnedRestoreObservation(world, ReadRetainedState);
        var liveness = new TimberbornOwnedBodyLiveness(_entities);
        return new(current, historicalIds.Select(id => new KeyValuePair<Guid, TimberbornOwnedBodyPresence>(id, liveness.ObservePresence(id))));
    }

    private TimberbornOwnedRestoreObservation ObserveRetained(TimberbornInitialWorldCapture world, IReadOnlyList<Guid> requiredRetainedIds)
    {
        var grid = world.Grid;
        // Complete world capture already reads and validates these same native bodies.
        // Only saved owners excluded from current initial eligibility need a separate read.
        var captured = world.Bodies.ToDictionary(body => body.EntityId);
        var missing = requiredRetainedIds.Where(id => !captured.ContainsKey(id)).ToArray();
        foreach (var body in CaptureRetainedBodies(grid, missing)) captured.Add(body.EntityId, body);
        var retained = requiredRetainedIds.OrderBy(id => id).Select(id => captured[id]).ToArray();
        var states = retained.Select(body => ReadRetainedState(body, null)).ToArray();
        return new(world, retained, states);
    }

    private TimberbornRetainedBodyObservation ReadRetainedState(TimberbornInitialMaterialBody body,
        TimberbornBodyInventoryDeclarations? declarations)
    {
        var entity = RequireRetainedEntity(body.EntityId);
        var block = RequireRetainedBlock(entity);
        var dead = ReadDeathState(entity, body.Shape);
        // Lifecycle input is paired with the body's exact native inventory check.
        // Only independent restore may need owners outside this capture.
        declarations ??= new(body.EntityId,
            TimberbornNativeInventoryRoles.Capture(entity).Select(inventory => inventory.Declaration));
        return new(declarations, Exclusion(entity, block), dead,
            TimberbornRetainedTreeMaterialEvidence.Observe(entity, body), ReadInitialGrowth(entity, body.Shape),
            TimberbornRetainedCropMaterialEvidence.Observe(entity, body), TimberbornHarvestedTreeEvidence.ObserveEmpty(entity, body),
            TimberbornHarvestedTreeEvidence.ObserveHarvest(entity, body));
    }

    private static float? ReadInitialGrowth(EntityComponent entity, TimberbornInitialBodyShape shape)
    {
        if (shape is not (TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation) ||
            !entity.TryGetComponent<Growable>(out var growable)) return null;
        if (!ReferenceEquals(growable.GetComponent<EntityComponent>(), entity))
            throw new InvalidOperationException("Native initial growth belongs to another body.");
        return growable.GrowthProgress;
    }

    private static bool? ReadDeathState(EntityComponent entity, TimberbornInitialBodyShape shape)
    {
        if (entity.TryGetComponent<LivingNaturalResource>(out var living))
        {
            if (!ReferenceEquals(living.GetComponent<EntityComponent>(), entity))
                throw new InvalidOperationException("Native lifecycle belongs to another body.");
            return living.IsDead;
        }
        // Installed natural templates carry NaturalResourceSpec, whose native decorator supplies
        // LivingNaturalResource. Missing it is incomplete observation, not evidence of a live body.
        if (shape is TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation)
            throw new InvalidOperationException("Retained natural body lacks its native lifecycle component.");
        return null;
    }

}
