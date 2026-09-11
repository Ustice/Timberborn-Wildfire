using Wildfire.Core;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    private PreparedRetainedWorld PrepareNativeLifecycle(
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedLifecycleObservation> capture)
    {
        var simulation = FireSimSnapshotValidation.ValidateAndClone(Simulator.CaptureSnapshot());
        var previous = Consumer.CopyHistoryForLifecycleDuringCapture();
        var previousDamage = TimberbornWildfirePersistenceCodec.CaptureConsequences(Damage);
        var bindings = Registry.CaptureBindings();
        previous.ValidateAssociation(simulation, bindings, previousDamage);
        var ids = Array.AsReadOnly(previous.Owners.Select(owner => owner.EntityId).OrderBy(id => id).ToArray());
        var observation = capture(simulation.Grid, ids) ?? throw new InvalidOperationException("No complete native lifecycle observation returned.");
        var membership = TimberbornOwnedMembershipPlan.Build(previous, previousDamage, observation);
        var current = observation.Current;
        var history = membership.History;
        var damage = TimberbornBurnDamageService.CreateFromCompleteSavedOwnedDefinitions(simulation.Grid, history,
            membership.Consequences, current.RetainedBodies, current.InventoryDeclarations);
        var environment = TimberbornInitialEnvironmentProjection.Project(current.CurrentWorld.Environment);
        var registry = new TimberbornNativeMaterialRegistry(environment.MaterialBaseline);
        registry.RestoreBindings(bindings);
        registry.Reconcile(current.RetainedBodies.Select(TimberbornMaterialProjectionCompiler.Compile), Array.Empty<Guid>());
        var nextBindings = registry.CaptureBindings();
        history.ValidateAssociation(simulation, nextBindings, membership.Consequences);
        var consumer = TimberbornOwnedDeltaConsumer.CreateFromHistory(registry, damage, _effects, _guard, history);
        var batch = TimberbornDesiredMaterialReconciliation.Plan(registry,
            history.Owners.ToDictionary(owner => owner.EntityId, owner => owner.Retention), Simulator,
            current.CaptureFreshEligibleOwners(current.RetainedBodies.Select(body => body.EntityId).ToArray()));
        consumer.CopyHistoryDuringCapture().ValidateAssociation(simulation, nextBindings, membership.Consequences);
        var final = capture(simulation.Grid, ids) ?? throw new InvalidOperationException("No final native lifecycle observation returned.");
        if (!observation.SameReadings(final)) throw new ArgumentException("Native membership changed during lifecycle planning.");
        TimberbornOwnedSimulationValidation.RequireUnchanged(simulation, Simulator.CaptureSnapshot());
        return new(registry, damage, consumer, batch);
    }
}
