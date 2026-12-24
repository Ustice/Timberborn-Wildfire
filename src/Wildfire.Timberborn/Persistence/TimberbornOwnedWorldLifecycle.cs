using Wildfire.Core;
using Wildfire.Timberborn.Simulation;
using System.Diagnostics;

namespace Wildfire.Timberborn.Persistence;

public sealed partial class TimberbornOwnedWorldSession<TSimulator>
    where TSimulator : class, IGpuFireSimulator, IFireSimSnapshotSimulator, IDisposable
{
    internal string LastLifecycleProfile { get; private set; } = "planning=unmeasured";
    private NativeLayout? _nativeLayout;
    private readonly TimberbornDesiredMaterialReconciliation _materials = new();
    private readonly TimberbornDamageReadings _damageReadings = new();

    private PreparedWorld PrepareNativeLifecycle(
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedLifecycleObservation> capture) =>
        PrepareNativeLifecycle((grid, ids, _) => TimberbornOwnedLifecycleRead.CaptureRepeated(capture, grid, ids));

    private PreparedWorld PrepareNativeLifecycle(
        NativeLifecycleReader capture,
        EnvironmentInputs? inputs = null, CompletedHomeRepair? repair = null)
    {
        long started = Stopwatch.GetTimestamp();
        int collections = GC.CollectionCount(0);
        // The compute runtime can exclude field writes throughout planning. Save
        // operations and external simulators retain the independent final read.
        if (inputs is not null && Simulator is IPlanningSnapshotSource source)
            return source.WithPlanningSnapshot(snapshot =>
                PlanNativeLifecycle(snapshot, capture, inputs, started, collections, guarded: true, repair));
        return PlanNativeLifecycle(FireSimSnapshotValidation.CaptureIndependent(Simulator),
            capture, inputs, started, collections, guarded: false, repair);
    }

    private PreparedWorld PlanNativeLifecycle(FireSimSnapshot simulation,
        NativeLifecycleReader capture,
        EnvironmentInputs? inputs, long started, int collections, bool guarded, CompletedHomeRepair? repair)
    {
#if WILDFIRE_SLICE_REGISTRY
        int ready = Registry.PreparedRows;
        int rows = Registry.SourceRows;
#endif
        MarkStage("simulation");
        long simulationAt = Stopwatch.GetTimestamp();
        var previous = Consumer.CopyHistoryForLifecycleDuringCapture();
        MarkStage("history");
        long historyAt = Stopwatch.GetTimestamp();
        var previousDamage = _damageReadings.Capture(Damage);
        var bindings = Registry.CaptureBindings();
        MarkStage("bindings");
        long bindingsAt = Stopwatch.GetTimestamp();
        // Borrow only the static index validated for this exact history and registry.
        // Damage, known slots and native presence must still agree on every step.
        var association = _nativeLayout?.World.Association;
        bool reusedHistory = association is not null && association.Matches(previous, bindings);
        if (association is null || !reusedHistory) association = new(previous, bindings);
        association.Validate(simulation, previousDamage);
#if WILDFIRE_VERIFY_PROJECTION
        var independent = TimberbornWildfirePersistenceCodec.CaptureConsequences(Damage);
        if (!previousDamage.BurnDamageStates.SequenceEqual(independent.BurnDamageStates))
            throw new InvalidOperationException("Lifecycle damage differs from the full persistence capture.");
        previous.ValidateAssociation(simulation, bindings, independent);
#endif
        MarkStage("association");
        long savedAt = Stopwatch.GetTimestamp();
        var compute = Simulator as TimberbornComputeFireSimulator;
        var nativePlan = guarded && compute is not null &&
            _effects.Bodies is TimberbornOwnedBodyLiveness;
        var flood = inputs?.Changes;
        var moisture = nativePlan && flood is not null && Environment.ProcessorCount > 1
            ? new TimberbornFloodContact(simulation) : null;
        // Repeated changes to existing owners would invalidate each preview.
        // A rising river or a growing tree can change previously unowned cells
        // for many steps without affecting wetting or drying of existing fuel.
        var preview = moisture is not null && _nativeLayout is { } priorLayout &&
            TimberbornFloodContact.ShouldPrepareAfter(priorLayout.World.Handoff) &&
            SettledFieldWorker.CanReadEntities(priorLayout.Capture.Bodies.Count) ? moisture : null;
        var read = capture(simulation.Grid, association.Ids, preview) ?? throw new InvalidOperationException("No complete native lifecycle read returned.");
        var observation = read.Observation;
        MarkStage("capture");
        long capturedAt = Stopwatch.GetTimestamp();
        var updates = new MaterialLayoutUpdates();
        var change = CompareNativeLayout(observation.Current, association, previousDamage, updates);
        bool reuse = change == MaterialLayoutChange.None;
        if (guarded && _nativeLayout?.Observation is { } prior)
            observation.Current.RequireSupportedCurrentWorld(prior);
        var membership = reuse ? null : TimberbornOwnedMembershipPlan.Build(previous, previousDamage, observation);
        MarkStage("membership");
        long membershipAt = Stopwatch.GetTimestamp();
        var sequence = compute?.PlanningSequence;
        var field = reuse
            ? _nativeLayout!.MatchField(association, simulation, sequence, guarded ? compute?.BaselineScan : null)
            : FieldMatch.None;
        var finishMatched = nativePlan ? read.FinishPurePlan : null;
#if WILDFIRE_DAMAGE_WORKER
        _damageDuration = _damageOverlap = 0;
#endif
        var local = LocalMaterialPlan.None;
        var prepared = reuse ? ReuseNativeLayout(previous, observation, simulation, updates, association,
            field != FieldMatch.None, out local) :
            StageCurrentWorld(new(simulation, bindings, membership!.History, membership.Consequences, association),
                observation.Current, membership.FreshEligibleOwners, requireExistingBindings: false, checkStagedHistory: finishMatched is not null);
        bool compared = false;
#if WILDFIRE_VERIFY_PROJECTION
        compared = reuse;
#elif WILDFIRE_AUDIT_FIELD_DELTAS
        // Full projection audits can prevent the field from resting between
        // dispatches. Audit both local plans when they actually run.
        compared = local != LocalMaterialPlan.None;
#endif
#if WILDFIRE_VERIFY_PROJECTION || WILDFIRE_AUDIT_FIELD_DELTAS
        if (compared)
            CheckAgainstFullRebuild(prepared, new(simulation, bindings, previous, previousDamage), observation);
#endif
        if (repair is not null && prepared.Handoff is null &&
            repair.Plan(simulation, prepared.Registry, prepared.Damage) is { } rebuild)
            prepared = prepared with { Handoff = rebuild };
        MarkStage("plan");
        long plannedAt = Stopwatch.GetTimestamp();
        // After a guarded read, rebuilding the registry and preparing its material
        // handoff are still just plans. The only native adapter queried by consumer
        // staging is body liveness. Restrict that lookup to the sealed registry reader.
        // No resource callback, GPU submission or world write occurs until after Finish.
        var environment = observation.Current.CurrentWorld.Environment;
#if WILDFIRE_OBSERVE_CHANGES
        var observedFlood = flood;
#endif
        if (finishMatched is not null && flood is not null && moisture is not null)
        {
            moisture.AppendValidated(flood, environment, prepared.Handoff, finishMatched);
            flood = null; // Already planned for this dispatch.
        }
        else
            (finishMatched ?? read.ValidateUnchanged)();
        MarkStage("reread");
        long rereadAt = Stopwatch.GetTimestamp();
        if (!guarded)
        {
            if (Simulator is IFireSimSnapshotInspector inspector) inspector.RequireUnchanged(simulation);
            else FireSimSnapshotInspection.RequireUnchanged(simulation, Simulator.CaptureSnapshot());
        }
        if (flood is not null)
            TimberbornFloodContact.Append(flood, environment, simulation, prepared.Handoff);
#if WILDFIRE_OBSERVE_CHANGES
        if (observedFlood is not null && capture.Target is TimberbornInitialWorldProjectionProvider provider)
            provider.WaterProbe.Compare(environment, simulation, prepared.Handoff, Registry.Baseline,
                prepared.Registry.Baseline, observedFlood);
#endif
        MarkStage("verify");
        // A new layout has not yet seen a stationary step with its new bindings.
        _nativeLayout = new(observation.Current.CurrentWorld, observation.Current, prepared, reuse ? sequence : null, prepared.Registry.DesiredCells,
            prepared.Handoff?.Token ?? simulation.MaterialAuthority.LastAttemptToken)
        {
            // A rebuild may have staged different owners and damage.
            RemnantDamage = reuse ? previousDamage : null
        };
        // The complete plan covers every difference from the desired layout.
        // A later read still needs proof the GPU applied exactly this transition.
        if (sequence is not null && prepared.Handoff is { } batch && compute is not null)
            compute.BaselineScan.ExpectHandoff(sequence, prepared.Registry, batch);
        if (TimberbornStepLog.Enabled)
        {
            bool stationary = field == FieldMatch.Stationary && !updates.Any;
            bool scanned = field == FieldMatch.Scanned && !updates.Any;
            double ms = 1000d / Stopwatch.Frequency;
            LastLifecycleProfile = FormattableString.Invariant($"history_reused={reusedHistory} stationary_reconciled={stationary} scanned_reconciled={scanned} tree_growth_planned={local == LocalMaterialPlan.Growth} building_slots_kept={local == LocalMaterialPlan.Stock} layout_reused={reuse} layout_change={change} refreshed_buildings={(reuse ? updates.Buildings : 0)} refreshed_baseline={reuse && updates.RefreshBaseline} layout_compared={compared} refreshed_plants={(reuse ? updates.Plants : 0)} refreshed_piles={(reuse ? updates.Piles : 0)} gc_collections={GC.CollectionCount(0) - collections} snapshot_ms={(savedAt - started) * ms:F3} gpu_snapshot_ms={(simulationAt - started) * ms:F3} history_ms={(historyAt - simulationAt) * ms:F3} bindings_ms={(bindingsAt - historyAt) * ms:F3} association_ms={(savedAt - bindingsAt) * ms:F3} capture_ms={(capturedAt - savedAt) * ms:F3} membership_ms={(membershipAt - capturedAt) * ms:F3} plan_ms={(plannedAt - membershipAt) * ms:F3} reread_ms={(rereadAt - plannedAt) * ms:F3} verify_ms={(Stopwatch.GetTimestamp() - rereadAt) * ms:F3} baseline_reused={ReferenceEquals(Registry.Baseline, prepared.Registry.Baseline)} damage_map_reused={ReferenceEquals(Damage.TargetKeyByCellIndex, prepared.Damage.TargetKeyByCellIndex)}");
#if WILDFIRE_STAGE_TRACE || WILDFIRE_VERIFY_PROJECTION
            LastLifecycleProfile += MaterialProfile(simulation, prepared.Handoff, stationary);
#endif
#if WILDFIRE_SLICE_REGISTRY
            if (compute is not null)
                LastLifecycleProfile += $" fuel_ready={ready} fuel_rows={rows} fuel_replaced={!ReferenceEquals(Registry.DesiredCells, prepared.Registry.DesiredCells)}" +
                    compute.TakeSliceProfile();
#endif
#if WILDFIRE_DAMAGE_WORKER
            LastLifecycleProfile += FormattableString.Invariant($" worker_ms={_damageDuration * ms:F3} overlap_ms={_damageOverlap * ms:F3}");
#endif
        }
        // Keep transient soil inputs out of the reusable layout and save-only plans.
        return nativePlan && inputs is { } step && environment.SoilChanges(simulation, step) is { } soil
            ? prepared with { SoilChanges = soil } : prepared;
    }

    private MaterialLayoutChange CompareNativeLayout(TimberbornOwnedRestoreObservation current,
        OwnedHistoryAssociation association, TimberbornConsequencePersistenceSnapshot damage, MaterialLayoutUpdates updates)
    {
        if (_nativeLayout is not { } layout) return MaterialLayoutChange.FirstRead;

        // A retained-world step can replace the live services even when the
        // bodies later return to their previous positions.
        var world = layout.World;
        if (!ReferenceEquals(world.Registry, Registry) || !ReferenceEquals(world.Damage, Damage) ||
            !ReferenceEquals(world.Consumer, Consumer)) return MaterialLayoutChange.Session;

        var change = layout.CompareLayout(current, updates);
        if (change != MaterialLayoutChange.None) return change;
        // The exact immutable inputs to the previous successful remnant
        // check are still available. All native facts were sampled again.
        if (ReferenceEquals(association, world.Association) && ReferenceEquals(damage, layout.RemnantDamage) &&
            layout.Observation?.SharesRemnants(current) == true)
            return MaterialLayoutChange.None;
        return association.DetachedHarvests(current).SetEquals(world.DetachedHarvests)
            ? MaterialLayoutChange.None : MaterialLayoutChange.Harvest;
    }

    private enum FieldMatch { None, Stationary, Scanned }

    private enum LocalMaterialPlan { None, Stock, Growth }

    private PreparedWorld ReuseNativeLayout(TimberbornOwnedConsequenceSnapshot history, TimberbornOwnedLifecycleObservation observation,
        FireSimSnapshot simulation, MaterialLayoutUpdates updates, OwnedHistoryAssociation association, bool previousMatched, out LocalMaterialPlan local)
    {
        local = LocalMaterialPlan.None;
        observation.RequireSameMembership(history);
        var previous = _nativeLayout!.World;
        // Either the field rested or both passes of the exact scan matched.
        // A prior handoff may now have completed. Never submit it twice.
        // Eligibility cannot introduce a request without a changed cell.
        observation.Current.RequireSupportedCurrentWorld();
        if (previousMatched && !updates.Any)
            return previous.Handoff is null ? previous : previous with { Handoff = null };
        var registry = updates.Any ? Registry.WithUpdates(updates, observation.Current.CurrentWorld.Environment) : Registry;
        FireSimMaterialHandoffBatch? batch = null;
        if (previousMatched && updates.Any && Simulator is TimberbornComputeFireSimulator compute &&
            compute.IsPlanningSnapshot(simulation))
        {
            if (updates.KeepsBuildingSlots(Registry, registry, simulation))
            {
                local = LocalMaterialPlan.Stock;
                return previous with { Registry = registry, Handoff = null, Association = association };
            }
            batch = TimberbornTreeGrowth.Plan(Registry, registry, updates, observation.Current, simulation, compute);
            if (batch is not null) local = LocalMaterialPlan.Growth;
        }
        if (batch is null)
        {
            var eligible = observation.Current.CaptureFreshEligibleOwners();
            if (previous.FreshHarvests.Count != 0)
                eligible = eligible.Union(previous.FreshHarvests).ToArray();
            batch = _materials.PlanCaptured(registry,
                history.Retention, Simulator, simulation, eligible, previous.DetachedHarvests);
        }
        return previous with { Registry = registry, Handoff = batch, Association = association };
    }

    // Publish together only after the last native recheck (and save validation
    // when saving). No callback can observe a partially published projection.
    private void Publish(PreparedWorld prepared)
    {
        if (ReferenceEquals(Consumer, prepared.Consumer) && !ReferenceEquals(Registry, prepared.Registry))
            Consumer.FollowProjection(Registry, prepared.Registry, prepared.Damage);
        Registry = prepared.Registry;
        Damage = prepared.Damage;
        Consumer = prepared.Consumer;
    }

    // Loading established the desired material, not its agreement with the simulator.
    // Leave both proofs empty so the first step must plan the actual handoff.
    private void RememberLoadedLayout(TimberbornInitialWorldCapture capture, TimberbornOwnedConsequenceSnapshot history,
        TimberbornOwnedRestoreObservation? restored = null, TimberbornOwnedRemnantValidation.Plan? projection = null)
    {
        var world = new PreparedWorld(Registry, Damage, Consumer, null,
            projection?.DetachedHarvests ?? Array.Empty<Guid>(), projection?.FreshHarvests ?? Array.Empty<Guid>(),
            new OwnedHistoryAssociation(history, Registry.CaptureBindings()));
        _nativeLayout = new(capture, restored, world, null, Registry.DesiredCells, null);
    }

    private sealed record NativeLayout(TimberbornInitialWorldCapture Capture,
        TimberbornOwnedRestoreObservation? Observation, PreparedWorld World,
        FireSimStepCoordinator.StationarySequence? Sequence,
        IReadOnlyDictionary<int, TimberbornResolvedMaterialCell> Desired, uint? ExpectedToken)
    {
        internal TimberbornConsequencePersistenceSnapshot? RemnantDamage { get; init; }

        internal MaterialLayoutChange CompareLayout(TimberbornOwnedRestoreObservation current, MaterialLayoutUpdates updates)
        {
            if (Observation is not null) return Observation.CompareLayout(current, updates);

            // No lifecycle state was assumed at formation. Only standing material
            // uses the ordinary body projection. ReuseNativeLayout still checks
            // all live support, membership and fresh-activation evidence.
            var change = Capture.CompareLayout(current.CurrentWorld, updates);
            if (change != MaterialLayoutChange.None) return change;
            return current.States.Any(state => state.Exclusion is not null)
                ? MaterialLayoutChange.Lifecycle : MaterialLayoutChange.None;
        }

        // This proves the field agrees with the previous layout. Current
        // growth and stock changes can still require a material handoff.
        internal FieldMatch MatchField(OwnedHistoryAssociation association, FireSimSnapshot simulation,
            FireSimStepCoordinator.StationarySequence? sequence, TimberbornBaselineScan? guardedScan)
        {
            if (!ReferenceEquals(World.Association, association) || !ReferenceEquals(Desired, World.Registry.DesiredCells))
                return FieldMatch.None;

            if (sequence is not null && World.Handoff is null && ReferenceEquals(Sequence, sequence))
                return FieldMatch.Stationary;

            if (guardedScan is not null && ExpectedToken == simulation.MaterialAuthority.LastAttemptToken &&
                guardedScan.FullyMatched(simulation, World.Registry))
                return FieldMatch.Scanned;

            return FieldMatch.None;
        }
    }
}
