using Wildfire.Core;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    private sealed record RestorePlan(TimberbornOwnedRestoreObservation Observation, TimberbornOwnedConsequenceSnapshot History,
        TimberbornConsequencePersistenceSnapshot Damage, bool MembershipChanged, Action ValidateUnchanged);

    // A native save can advance while Wildfire is unavailable. Use the same
    // presence evidence as a running settlement, including every retired ID.
    internal static TimberbornOwnedWorldSession<TSimulator> PrepareNativeRestore(TimberbornWildfirePersistenceSnapshot snapshot,
        Func<FireSimSnapshot, TSimulator> createSimulator,
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedLifecycleObservation> captureDuringScope,
        TimberbornOwnedNativeEffects effects, INativeResourceMutationGuard guard, TimberbornResourceFuelCatalog? catalog = null)
    {
        if (captureDuringScope is null) throw new ArgumentNullException(nameof(captureDuringScope));
        return Restore(snapshot, createSimulator, Plan, effects, guard, catalog);

        RestorePlan Plan(FireGrid grid, TimberbornOwnedConsequenceSnapshot history)
        {
            var ids = Array.AsReadOnly(history.Owners.Select(owner => owner.EntityId).ToArray());
            var observed = captureDuringScope(grid, ids);
            if (observed.Current.CurrentWorld.Grid != grid)
                throw new ArgumentException("Native observation belongs to a different restored grid.");
            var plan = TimberbornOwnedMembershipPlan.Build(history, snapshot.Consequences, observed);
            return new(observed.Current, plan.History, plan.Consequences, !ReferenceEquals(history, plan.History), () =>
            {
                if (!observed.SameReadings(captureDuringScope(grid, ids)))
                    throw new ArgumentException("Native world changed during complete restore staging.");
            });
        }
    }

    // Without independent liveness evidence only the exact saved set is safe.
    internal static TimberbornOwnedWorldSession<TSimulator> PrepareCompleteRestore(TimberbornWildfirePersistenceSnapshot snapshot,
        Func<FireSimSnapshot, TSimulator> createSimulator,
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedRestoreObservation> captureDuringScope,
        TimberbornOwnedNativeEffects effects, INativeResourceMutationGuard guard, TimberbornResourceFuelCatalog? catalog = null)
    {
        if (captureDuringScope is null) throw new ArgumentNullException(nameof(captureDuringScope));
        return Restore(snapshot, createSimulator, Plan, effects, guard, catalog);

        RestorePlan Plan(FireGrid grid, TimberbornOwnedConsequenceSnapshot history)
        {
            var ids = Array.AsReadOnly(history.Owners.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody)
                .Select(owner => owner.EntityId).OrderBy(id => id).ToArray());
            var observed = captureDuringScope(grid, ids)
                ?? throw new InvalidOperationException("No complete native restore observation returned.");
            observed.RequireSupported(ids);
            return new(observed, history, snapshot.Consequences, false, () =>
            {
                var final = captureDuringScope(grid, ids)
                    ?? throw new InvalidOperationException("No final complete native restore observation returned.");
                if (!observed.SameReadings(final))
                    throw new ArgumentException("Native world changed during complete restore staging.");
                final.RequireSupported(ids);
            });
        }
    }

    private static TimberbornOwnedWorldSession<TSimulator> Restore(TimberbornWildfirePersistenceSnapshot snapshot,
        Func<FireSimSnapshot, TSimulator> createSimulator, Func<FireGrid, TimberbornOwnedConsequenceSnapshot, RestorePlan> plan,
        TimberbornOwnedNativeEffects effects, INativeResourceMutationGuard guard, TimberbornResourceFuelCatalog? catalog)
    {
        if (createSimulator is null) throw new ArgumentNullException(nameof(createSimulator));
        if (guard is null) throw new ArgumentNullException(nameof(guard));
        return guard.CaptureAtRest(() =>
        {
            var material = RequireSavedRestoreAuthority(snapshot);
            var history = material.History!;
            if (!history.NativeDefinitions!.HasInventoryDeclarations)
                throw new NotSupportedException("Complete restore requires OWNED4 original inventory declaration evidence.");
            var simulation = material.CaptureSimulation();
            var restore = plan(simulation.Grid, history);
            var observation = restore.Observation;
            if (observation.CurrentWorld.Grid != simulation.Grid)
                throw new ArgumentException("Native observation belongs to a different restored grid.");
            history = FireBellSaveUpgrade.Apply(restore.History, observation.RetainedBodies);
            TimberbornOwnedRemnantValidation.RequireRetainedHarvestState(material.Bindings, observation);
            var projection = TimberbornOwnedRemnantValidation.CreatePlan(observation, history, restore.Damage);
            var damage = TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(simulation.Grid, history,
                restore.Damage, observation.RetainedBodies, observation.InventoryDeclarations);
            // Only current baseline material and definition parts are reconstructed. Saved ambient
            // fields, body accounting and GPU active/archive history are not initial inputs again.
            var baseline = TimberbornMaterialBaseline.FromEnvironment(observation.CurrentWorld.Environment);
            var registry = new TimberbornNativeMaterialRegistry(baseline);
            registry.RestoreBindings(material.Bindings);
            if (restore.MembershipChanged)
                TimberbornHarvestedTreeMaterial.BindInitialFootprints(registry, observation.RetainedBodies);
            registry.Reconcile(projection.Projections, Array.Empty<Guid>());
            if (!restore.MembershipChanged) RequireUnchangedBindings(material.Bindings, registry.CaptureBindings());
            TSimulator? simulator = null;
            try
            {
                simulator = CreateExactRestoredSimulator(simulation, createSimulator);
                var consumer = TimberbornOwnedDeltaConsumer.CreateFromHistory(registry, damage, effects, guard, history, catalog);
                consumer.CopyHistoryDuringCapture().ValidateAssociation(simulator.CaptureSnapshot(), registry.CaptureBindings(),
                    TimberbornWildfirePersistenceCodec.CaptureConsequences(damage));
                restore.ValidateUnchanged();
                FireSimSnapshotInspection.RequireUnchanged(simulation,
                    FireSimSnapshotValidation.ValidateAndClone(simulator.CaptureSnapshot()));
                var session = new TimberbornOwnedWorldSession<TSimulator>(simulator, registry, damage, consumer, guard, effects, TimberbornDesiredWorldCapability.CompleteStaged);
                session.RememberLoadedLayout(observation.CurrentWorld, history, observation, projection);
                return session;
            }
            catch
            {
                simulator?.Dispose();
                throw;
            }
        });
    }

    private static TimberbornOwnedMaterialSnapshot RequireSavedRestoreAuthority(TimberbornWildfirePersistenceSnapshot snapshot)
    {
        if (snapshot.PersistenceVersion != 2 || snapshot.FireSim is not null)
            throw new ArgumentException("Complete restore requires WF2 with no legacy FIRE payload.");
        var material = snapshot.OwnedMaterial ?? throw new ArgumentException("Restore requires complete owned material state.");
        var history = material.History ?? throw new NotSupportedException("OWNED1 has no authoritative consequence history.");
        if (history.NativeDefinitions is null)
            throw new NotSupportedException("OWNED2 has no saved native static-definition evidence.");
        history.ValidateAssociation(material.CaptureSimulation(), material.Bindings, snapshot.Consequences);
        return material;
    }

    private static TSimulator CreateExactRestoredSimulator(FireSimSnapshot simulation, Func<FireSimSnapshot, TSimulator> createSimulator)
    {
        var simulator = createSimulator(FireSimSnapshotValidation.ValidateAndClone(simulation))
            ?? throw new InvalidOperationException("No new simulator returned.");
        try
        {
            if (simulator.Width != simulation.Grid.Width || simulator.Height != simulation.Grid.Height || simulator.Depth != simulation.Grid.Depth ||
                simulator.SnapshotCapability != FireSimSnapshotCapability.CompleteMaterialHistory)
                throw new ArgumentException("Restored simulator must retain complete material history on the paired native grid.");
            var actual = FireSimSnapshotValidation.ValidateAndClone(simulator.CaptureSnapshot());
            FireSimSnapshotInspection.RequireUnchanged(simulation, actual);
            return simulator;
        }
        catch
        {
            simulator.Dispose();
            throw;
        }
    }

    private static void RequireUnchangedBindings(TimberbornMaterialBindingSnapshot before, TimberbornMaterialBindingSnapshot after)
    {
        if (before.Version != after.Version || before.NextTargetId != after.NextTargetId || before.Entities.Count != after.Entities.Count ||
            !before.Entities.Zip(after.Entities, (a, b) => a.EntityId == b.EntityId && a.TargetId == b.TargetId &&
                a.NextSlotId == b.NextSlotId && a.Slots.SequenceEqual(b.Slots)).All(equal => equal))
            throw new ArgumentException("Restore cannot allocate native bindings; explicit creation admission is required.");
    }
}
