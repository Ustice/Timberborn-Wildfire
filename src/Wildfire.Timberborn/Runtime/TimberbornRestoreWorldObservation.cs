using Timberborn.EntitySystem;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private readonly TimberbornOwnedLifecycleObservation.VerifiedPresence _livePresence = new();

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

    internal TimberbornOwnedLifecycleRead ReadLifecycleDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds,
        TimberbornFloodContact? preview)
    {
#if WILDFIRE_OBSERVE_CHANGES
        _changes.Sample(_entities);
#endif
        var read = ReadWorldDuringScope(grid, historicalIds, observeLifecycle: true, preview);
        var validated = read.FinishMatched is not null && _guard is NativeResourceCoordinator { DispatchCapture: not null }
            ? read : null;
        var observation = ObserveLifecycle(read.World, historicalIds, validated);
#if WILDFIRE_OBSERVE_CHANGES
        _changes.Compare(read.Bodies, observation.Current.States);
#endif
        var result = new TimberbornOwnedLifecycleRead(observation, () =>
        {
            read.ValidateUnchanged();
            CheckLifecycle();
        });
        if (_guard is not NativeResourceCoordinator resources || resources.DispatchCapture is not { } scope ||
            read.FinishMatched is not { } finish) return result;
        return result with { FinishPurePlan = () =>
        {
            if (!ReferenceEquals(scope, resources.DispatchCapture))
                throw new InvalidOperationException("Native dispatch capture ended.");
            finish();
#if WILDFIRE_VERIFY_PROJECTION
            CheckLifecycle();
#endif
            _environment.RequireSettled(grid);
        } };

        void CheckLifecycle()
        {
            var liveness = new TimberbornOwnedBodyLiveness(_entities);
            observation.RequireLifecycleUnchanged(ReadRetainedState, liveness.ObservePresence);
            _environment.RequireSettled(grid);
        }
    }

    private TimberbornOwnedLifecycleObservation ObserveLifecycle(TimberbornInitialWorldCapture world,
        IReadOnlyList<Guid> historicalIds, NativeWorldRead? validated = null)
    {
        _environment.RequireSettled(world.Grid);
        // Lifecycle captures already contain every current body. Restore alone needs
        // the separate path which resolves retained identities missing from admission.
        int index = 0;
        var current = new TimberbornOwnedRestoreObservation(world, validated is null ? ReadRetainedState : ReadValidated);

        TimberbornRetainedBodyObservation ReadValidated(TimberbornInitialMaterialBody body, TimberbornBodyInventoryDeclarations declarations)
        {
            // Both sets are sorted by the native identity. A changed member
            // list can still contain plants verified against all prior facts.
            int slot = index++;
            var check = validated!.Bodies[slot];
            if (!ReferenceEquals(check.Facts.Body, body))
                throw new InvalidOperationException("Native body checks are out of order.");
            // A shifted or newly admitted body can match cached facts without
            // a registry lookup. Resolve it before recording live presence.
            if (validated.Mixed && validated.Walk?.Resolved(check) != true &&
                !ReferenceEquals(RequireRetainedEntity(body.EntityId), check.Entity))
                throw new InvalidOperationException("Body identity differs from the native registry.");
            if (check.Facts.Plant is { } plant && (!validated.Mixed || check.MatchedAtCapture))
            {
                if (validated.Pairing is { } token) return plant.PairedState(token);
                if (validated.Walk is { } walk && walk.MatchedTree(check)) return plant.PairedState(walk.Pairing);
                return plant.ReadState(check.Entity, body, declarations, check.Reason);
            }
            if (check.Facts.Simple is { } simple && (!validated.Mixed || check.MatchedAtCapture))
                return simple.ReadState(check, declarations);
            return ReadState(check.Entity, body, declarations, check.Reason);
        }

        var liveness = new TimberbornOwnedBodyLiveness(_entities);
        return validated is null
            ? TimberbornOwnedLifecycleObservation.Capture(current, historicalIds, liveness.ObservePresence)
            : _livePresence.Capture(current, historicalIds, liveness.ObservePresence);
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
