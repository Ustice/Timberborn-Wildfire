using Wildfire.Core;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    /// <summary>Reconcile retained native owners, then deliver exactly one complete step. Membership changes reject before execution.</summary>
    internal TimberbornOwnedStepDelivery? AdvanceRetainedWorld(
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedRestoreObservation> captureDuringScope)
    {
        if (captureDuringScope is null) throw new ArgumentNullException(nameof(captureDuringScope));
        return Advance(() => PrepareRetainedWorld(captureDuringScope));
    }

    internal TimberbornOwnedStepDelivery? AdvanceNativeWorld(
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedLifecycleObservation> captureDuringScope)
    {
        if (captureDuringScope is null) throw new ArgumentNullException(nameof(captureDuringScope));
        return Advance(() => PrepareNativeLifecycle(captureDuringScope));
    }

    private TimberbornOwnedStepDelivery? Advance(Func<PreparedRetainedWorld> prepare)
    {
        RequireUsable();
        if (DesiredWorldCapability != TimberbornDesiredWorldCapability.CompleteStaged ||
            Simulator is not IFireSimMaterialHandoffSimulator handoff)
            throw new NotSupportedException("Advancement requires complete desired-world and material-handoff capabilities.");
        _advancing = true;
        try
        {
            var prepared = _guard.CaptureAtRest(prepare);
            // This publication is synchronous and invokes no native callback. GPU state remains its
            // existing authority until the admitted handoff, including when the queue defers it.
            Registry = prepared.Registry; Damage = prepared.Damage; Consumer = prepared.Consumer;
            return Consumer.ConsumeStep(() =>
            {
                if (prepared.Handoff is null) return Simulator.Tick();
                FireSimMaterialHandoffReceipt? receipt = null;
                var step = handoff.TryHandoffMaterial(prepared.Handoff, value => receipt = value);
                if (step is not null && receipt?.Accepted != true)
                    throw new InvalidOperationException("Owned material reconciliation did not complete; consequence delivery is forbidden.");
                return step;
            });
        }
        finally { _advancing = false; }
    }

    private PreparedRetainedWorld PrepareRetainedWorld(
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedRestoreObservation> capture)
    {
        var simulation = FireSimSnapshotValidation.ValidateAndClone(Simulator.CaptureSnapshot());
        var history = Consumer.CopyHistoryDuringCapture();
        var consequences = TimberbornWildfirePersistenceCodec.CaptureConsequences(Damage);
        var bindings = Registry.CaptureBindings();
        history.ValidateAssociation(simulation, bindings, consequences);
        var ids = Array.AsReadOnly(history.Owners.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody)
            .Select(owner => owner.EntityId).OrderBy(id => id).ToArray());
        var observation = capture(simulation.Grid, ids) ?? throw new InvalidOperationException("No settled native world observation returned.");
        observation.RequireSupported(ids);
        var damage = TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(simulation.Grid, history,
            consequences, observation.RetainedBodies, observation.InventoryDeclarations);
        var environment = TimberbornInitialEnvironmentProjection.Project(observation.CurrentWorld.Environment);
        var registry = new TimberbornNativeMaterialRegistry(environment.MaterialBaseline);
        registry.RestoreBindings(bindings);
        registry.Reconcile(observation.RetainedBodies.Select(TimberbornMaterialProjectionCompiler.Compile), Array.Empty<Guid>());
        RequireUnchangedBindings(bindings, registry.CaptureBindings());
        var consumer = TimberbornOwnedDeltaConsumer.CreateFromHistory(registry, damage, _effects, _guard, history);
        var batch = TimberbornDesiredMaterialReconciliation.Plan(registry,
            history.Owners.ToDictionary(owner => owner.EntityId, owner => owner.Retention), Simulator,
            observation.CaptureFreshEligibleOwners(ids));
        consumer.CopyHistoryDuringCapture().ValidateAssociation(simulation, bindings, consequences);
        var final = capture(simulation.Grid, ids) ?? throw new InvalidOperationException("No final native world observation returned.");
        if (!observation.SameReadings(final)) throw new ArgumentException("Native world changed during retained material planning.");
        TimberbornOwnedSimulationValidation.RequireUnchanged(simulation, Simulator.CaptureSnapshot());
        return new(registry, damage, consumer, batch);
    }

    private sealed record PreparedRetainedWorld(TimberbornNativeMaterialRegistry Registry,
        TimberbornBurnDamageService Damage, TimberbornOwnedDeltaConsumer Consumer, FireSimMaterialHandoffBatch? Handoff);
}
