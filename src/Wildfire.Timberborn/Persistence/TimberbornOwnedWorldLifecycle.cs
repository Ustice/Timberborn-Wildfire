using Wildfire.Core;
using System.Diagnostics;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    internal string LastLifecycleProfile { get; private set; } = "planning=unmeasured";

    private PreparedWorld PrepareNativeLifecycle(
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedLifecycleObservation> capture)
    {
        long started = Stopwatch.GetTimestamp();
        var simulation = FireSimSnapshotValidation.ValidateAndClone(Simulator.CaptureSnapshot());
        var previous = Consumer.CopyHistoryForLifecycleDuringCapture();
        var previousDamage = TimberbornWildfirePersistenceCodec.CaptureConsequences(Damage);
        var bindings = Registry.CaptureBindings();
        previous.ValidateAssociation(simulation, bindings, previousDamage);
        var ids = Array.AsReadOnly(previous.Owners.Select(owner => owner.EntityId).OrderBy(id => id).ToArray());
        long savedAt = Stopwatch.GetTimestamp();
        var observation = capture(simulation.Grid, ids) ?? throw new InvalidOperationException("No complete native lifecycle observation returned.");
        long capturedAt = Stopwatch.GetTimestamp();
        var membership = TimberbornOwnedMembershipPlan.Build(previous, previousDamage, observation);
        long membershipAt = Stopwatch.GetTimestamp();
        var prepared = StageCurrentWorld(new(simulation, bindings, membership.History, membership.Consequences),
            observation.Current, requireExistingBindings: false);
        long plannedAt = Stopwatch.GetTimestamp();
        var final = capture(simulation.Grid, ids) ?? throw new InvalidOperationException("No final native lifecycle observation returned.");
        long rereadAt = Stopwatch.GetTimestamp();
        if (!observation.SameReadings(final)) throw new ArgumentException("Native membership changed during lifecycle planning.");
        TimberbornOwnedSimulationValidation.RequireUnchanged(simulation, Simulator.CaptureSnapshot());
        double ms = 1000d / Stopwatch.Frequency;
        LastLifecycleProfile = FormattableString.Invariant($"snapshot_ms={(savedAt - started) * ms:F3} capture_ms={(capturedAt - savedAt) * ms:F3} membership_ms={(membershipAt - capturedAt) * ms:F3} plan_ms={(plannedAt - membershipAt) * ms:F3} reread_ms={(rereadAt - plannedAt) * ms:F3} verify_ms={(Stopwatch.GetTimestamp() - rereadAt) * ms:F3}");
        return prepared;
    }
}
