using Timberborn.EntitySystem;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private readonly TimberbornOwnedLifecycleObservation.VerifiedPresence _livePresence = new();

    /// <summary>Caller holds the session's same CaptureAtRest guard through staging and the final full reread.</summary>
    internal TimberbornOwnedRestoreObservation CaptureForRestoreDuringScope(FireGrid grid, IReadOnlyList<Guid> requiredRetainedIds)
    {
        var read = ReadIndependentWorld(grid, requiredRetainedIds);
        return ObserveRetained(read.World, requiredRetainedIds);
    }

    internal TimberbornOwnedLifecycleObservation CaptureForLifecycleDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds)
    {
        var read = ReadIndependentWorld(grid, historicalIds);
        return ObserveLifecycle(read, historicalIds);
    }

    internal TimberbornOwnedLifecycleRead ReadLifecycleDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds,
        TimberbornFloodContact? preview)
    {
#if WILDFIRE_OBSERVE_CHANGES
        _changes.Sample(_entities);
#endif
        // The observation owns its completed rows. Neither final validator
        // needs the scratch slots, even when a rebuild changed membership.
        using var plants = new PlantReadings(_lastProjection?.Bodies.Length ?? 0);
        var read = ReadWorldDuringScope(grid, historicalIds, plants, preview);
        var observation = ObserveLifecycle(read, historicalIds);
#if WILDFIRE_OBSERVE_CHANGES
        _changes.Compare(read.Projection.Bodies, observation.Current.States);
#endif
        return new(observation, () => FinishRead(read, observation, pure: false))
        {
            FinishPurePlan = read.CanFinishPurePlan ? () => FinishRead(read, observation, pure: true) : null
        };
    }

    private TimberbornOwnedLifecycleObservation ObserveLifecycle(NativeWorldRead read, IReadOnlyList<Guid> historicalIds)
    {
        _environment.RequireSettled(read.World.Grid);
        var liveness = new TimberbornOwnedBodyLiveness(_entities);
        if (!read.CanFinishPurePlan)
        {
            var observed = new TimberbornOwnedRestoreObservation(read.World, ReadRetainedState);
            return TimberbornOwnedLifecycleObservation.Capture(observed, historicalIds, liveness.ObservePresence);
        }

        var walk = read.Walk ?? throw new InvalidOperationException("Missing guarded native walk.");
        int index = 0;
        var current = new TimberbornOwnedRestoreObservation(read.World, ReadValidated);
        return _livePresence.Capture(current, historicalIds, liveness.ObservePresence);

        TimberbornRetainedBodyObservation ReadValidated(TimberbornInitialMaterialBody body, TimberbornBodyInventoryDeclarations declarations)
        {
            // Both sets are sorted by the native identity. A changed member
            // list can still contain plants verified against all prior facts.
            int slot = index++;
            if (!read.Mixed && walk.Plants.Find(slot, body) is { } currentPlant) return currentPlant;
            var check = read.Projection.Bodies[slot];
            if (!ReferenceEquals(check.Facts.Body, body))
                throw new InvalidOperationException("Native body checks are out of order.");

            if (read.Mixed)
            {
                // A shifted or newly admitted body can match cached facts without
                // a registry lookup. Resolve it before recording live presence.
                if (!walk.TryResolveLifecycle(read.Projection, slot, out var reading) &&
                    !ReferenceEquals(RequireRetainedEntity(body.EntityId), check.Entity))
                    throw new InvalidOperationException("Body identity differs from the native registry.");
                if (!check.MatchedAtCapture) return ReadState(check.Entity, body, declarations, check.Reason);
                if (reading is not null) return reading;
                if (check.Facts.Plant is { } plant) return plant.ReadState(check, declarations, BindingMatch.None);
            }
            else if (check.Facts.Plant is not null)
                throw new InvalidOperationException("Missing plant reading from the current native walk.");

            if (check.Facts.Simple is { } simple) return simple.ReadState(check, declarations);
            return ReadState(check.Entity, body, declarations, check.Reason);
        }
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
        // Lifecycle input is paired with the body's exact native inventory check.
        // Only independent restore may need owners outside this capture.
        declarations ??= new(body.EntityId,
            TimberbornNativeInventoryRoles.Capture(entity).Select(inventory => inventory.Declaration));
        return ReadState(entity, body, declarations, Exclusion(entity, block));
    }

    private TimberbornRetainedBodyObservation ReadState(EntityComponent entity, TimberbornInitialMaterialBody body,
        TimberbornBodyInventoryDeclarations declarations, TimberbornInitialCaptureExclusion? exclusion)
    {
        var dead = ReadDeathState(entity, body.Shape);
        var tree = _plants.ObserveTree(entity, body);
        return new(declarations, exclusion, dead, tree.Supported, ReadInitialGrowth(entity, body.Shape),
            _plants.SupportsCrop(entity, body) || TimberbornPlantEvidence.SupportsBush(entity, body),
            tree.Empty, tree.Harvested);
    }

    private static float? ReadInitialGrowth(EntityComponent entity, TimberbornInitialBodyShape shape)
    {
        if (shape is not (TimberbornInitialBodyShape.Tree or TimberbornInitialBodyShape.Crop or TimberbornInitialBodyShape.Vegetation) ||
            !entity.TryGetComponent<Growable>(out var growable)) return null;
        return CurrentGrowth(new(entity), growable);
    }

    private static float? CurrentGrowth(NativeComponentOwner owner, Growable? growable)
    {
        if (growable is null) return null;
        if (!owner.Owns(growable))
            throw new InvalidOperationException("Native initial growth belongs to another body.");
        return growable.GrowthProgress;
    }

    private static bool? ReadDeathState(EntityComponent entity, TimberbornInitialBodyShape shape) =>
        CurrentDeath(new(entity), shape, entity.GetComponent<LivingNaturalResource>());

    private static bool? CurrentDeath(NativeComponentOwner owner, TimberbornInitialBodyShape shape, LivingNaturalResource? living)
    {
        if (living is not null)
        {
            if (!owner.Owns(living))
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
