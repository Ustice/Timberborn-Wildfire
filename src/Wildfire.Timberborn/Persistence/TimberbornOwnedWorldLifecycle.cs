using Wildfire.Core;
using System.Diagnostics;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    internal string LastLifecycleProfile { get; private set; } = "planning=unmeasured";
    private NativeLayout? _nativeLayout;

    private PreparedWorld PrepareNativeLifecycle(
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedLifecycleObservation> capture) =>
        PrepareNativeLifecycle((grid, ids) => TimberbornOwnedLifecycleRead.CaptureRepeated(capture, grid, ids));

    private PreparedWorld PrepareNativeLifecycle(
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedLifecycleRead> capture)
    {
        long started = Stopwatch.GetTimestamp();
        long startedBytes = GC.GetAllocatedBytesForCurrentThread();
        int collections = GC.CollectionCount(0);
        var simulation = FireSimSnapshotValidation.ValidateAndClone(Simulator.CaptureSnapshot());
        var previous = Consumer.CopyHistoryForLifecycleDuringCapture();
        var previousDamage = TimberbornWildfirePersistenceCodec.CaptureConsequences(Damage);
        var bindings = Registry.CaptureBindings();
        previous.ValidateAssociation(simulation, bindings, previousDamage);
        var ids = Array.AsReadOnly(previous.Owners.Select(owner => owner.EntityId).OrderBy(id => id).ToArray());
        long savedAt = Stopwatch.GetTimestamp();
        long savedBytes = GC.GetAllocatedBytesForCurrentThread();
        var read = capture(simulation.Grid, ids) ?? throw new InvalidOperationException("No complete native lifecycle read returned.");
        var observation = read.Observation;
        long capturedAt = Stopwatch.GetTimestamp();
        long capturedBytes = GC.GetAllocatedBytesForCurrentThread();
        bool reuse = _nativeLayout is { } layout && ReferenceEquals(layout.World.Registry, Registry) &&
            ReferenceEquals(layout.World.Damage, Damage) && ReferenceEquals(layout.World.Consumer, Consumer) &&
            layout.Observation.SameMaterialReadings(observation) &&
            TimberbornOwnedRemnantValidation.CaptureDetachedHarvests(observation.Current, previous, previousDamage)
                .SetEquals(layout.World.DetachedHarvests);
        var membership = reuse ? null : TimberbornOwnedMembershipPlan.Build(previous, previousDamage, observation);
        long membershipAt = Stopwatch.GetTimestamp();
        long membershipBytes = GC.GetAllocatedBytesForCurrentThread();
        var prepared = reuse ? ReuseNativeLayout(previous, observation, simulation) :
            StageCurrentWorld(new(simulation, bindings, membership!.History, membership.Consequences),
                observation.Current, requireExistingBindings: false);
        long plannedAt = Stopwatch.GetTimestamp();
        long plannedBytes = GC.GetAllocatedBytesForCurrentThread();
        read.ValidateUnchanged();
        long rereadAt = Stopwatch.GetTimestamp();
        long rereadBytes = GC.GetAllocatedBytesForCurrentThread();
        TimberbornOwnedSimulationValidation.RequireUnchanged(simulation, Simulator.CaptureSnapshot());
        _nativeLayout = new(observation, prepared);
        double ms = 1000d / Stopwatch.Frequency;
        LastLifecycleProfile = FormattableString.Invariant($"layout_reused={reuse} allocated_bytes={GC.GetAllocatedBytesForCurrentThread() - startedBytes} gc_collections={GC.CollectionCount(0) - collections} snapshot_bytes={savedBytes - startedBytes} capture_bytes={capturedBytes - savedBytes} membership_bytes={membershipBytes - capturedBytes} plan_bytes={plannedBytes - membershipBytes} reread_bytes={rereadBytes - plannedBytes} verify_bytes={GC.GetAllocatedBytesForCurrentThread() - rereadBytes} snapshot_ms={(savedAt - started) * ms:F3} capture_ms={(capturedAt - savedAt) * ms:F3} membership_ms={(membershipAt - capturedAt) * ms:F3} plan_ms={(plannedAt - membershipAt) * ms:F3} reread_ms={(rereadAt - plannedAt) * ms:F3} verify_ms={(Stopwatch.GetTimestamp() - rereadAt) * ms:F3}");
        return prepared;
    }

    private PreparedWorld ReuseNativeLayout(TimberbornOwnedConsequenceSnapshot history, TimberbornOwnedLifecycleObservation observation, FireSimSnapshot simulation)
    {
        observation.RequireSupported(history);
        // Reuse native definitions and projections, never a previous GPU plan or receipt.
        // Current eligibility and complete GPU authority still govern pending handoffs,
        // including retries and a save captured before first activation.
        var previous = _nativeLayout!.World;
        var batch = TimberbornDesiredMaterialReconciliation.PlanCaptured(Registry,
            history.Owners.ToDictionary(owner => owner.EntityId, owner => owner.Retention), Simulator,
            simulation,
            observation.Current.CaptureFreshEligibleOwners(observation.Current.RetainedBodies.Select(body => body.EntityId).ToArray())
                .Concat(previous.FreshHarvests).Distinct().ToArray(),
            previous.DetachedHarvests);
        return previous with { Handoff = batch };
    }

    private sealed record NativeLayout(TimberbornOwnedLifecycleObservation Observation, PreparedWorld World);
}
