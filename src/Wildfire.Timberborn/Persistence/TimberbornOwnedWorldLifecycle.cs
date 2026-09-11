using Wildfire.Core;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    private PreparedWorld PrepareNativeLifecycle(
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
        var prepared = StageCurrentWorld(new(simulation, bindings, membership.History, membership.Consequences),
            observation.Current, requireExistingBindings: false);
        var final = capture(simulation.Grid, ids) ?? throw new InvalidOperationException("No final native lifecycle observation returned.");
        if (!observation.SameReadings(final)) throw new ArgumentException("Native membership changed during lifecycle planning.");
        TimberbornOwnedSimulationValidation.RequireUnchanged(simulation, Simulator.CaptureSnapshot());
        return prepared;
    }
}
