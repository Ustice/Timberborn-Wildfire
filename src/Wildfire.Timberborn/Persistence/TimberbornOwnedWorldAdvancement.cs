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

    private TimberbornOwnedStepDelivery? Advance(Func<PreparedWorld> prepare)
    {
        RequireUsable();
        if (DesiredWorldCapability != TimberbornDesiredWorldCapability.CompleteStaged ||
            Simulator is not IFireSimMaterialHandoffSimulator handoff)
            throw new NotSupportedException("Advancement requires complete desired-world and material-handoff capabilities.");
        _operationActive = true;
        try
        {
            var prepared = _guard.CaptureAtRest(prepare);
            // This publication is synchronous and invokes no native callback. GPU state remains its
            // existing authority until the admitted handoff, including when the queue defers it.
            Publish(prepared);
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
        finally { _operationActive = false; }
    }

    private PreparedWorld PrepareRetainedWorld(
        Func<FireGrid, IReadOnlyList<Guid>, TimberbornOwnedRestoreObservation> capture)
    {
        var simulation = FireSimSnapshotValidation.CaptureIndependent(Simulator);
        var history = Consumer.CopyHistoryDuringCapture();
        var consequences = TimberbornWildfirePersistenceCodec.CaptureConsequences(Damage);
        var bindings = Registry.CaptureBindings();
        history.ValidateAssociation(simulation, bindings, consequences);
        var ids = Array.AsReadOnly(history.Owners.Where(owner => owner.Retention == OwnedBodyRetention.RetainedBody)
            .Select(owner => owner.EntityId).OrderBy(id => id).ToArray());
        var observation = capture(simulation.Grid, ids) ?? throw new InvalidOperationException("No settled native world observation returned.");
        var eligible = observation.CaptureFreshEligibleOwners(ids);
        var prepared = StageCurrentWorld(new(simulation, bindings, history, consequences), observation, eligible,
            requireExistingBindings: true);
        var final = capture(simulation.Grid, ids) ?? throw new InvalidOperationException("No final native world observation returned.");
        if (!observation.SameReadings(final)) throw new ArgumentException("Native world changed during retained material planning.");
        if (Simulator is IFireSimSnapshotInspector inspector) inspector.RequireUnchanged(simulation);
        else FireSimSnapshotInspection.RequireUnchanged(simulation, Simulator.CaptureSnapshot());
        return prepared;
    }

    // Only the guarded native plan can pair a direct refresh with the
    // exact published service, owner history, bindings and damage readings.
    private TimberbornBurnDamageService? CopyCurrentDamage(OwnedWorldCheckpoint checkpoint,
        TimberbornOwnedRestoreObservation current, DamageWork work)
    {
        if (_nativeLayout is not { Observation: { } prior } layout ||
            !ReferenceEquals(layout.World.Damage, work.Previous) ||
            !ReferenceEquals(layout.World.Association, checkpoint.PriorAssociation) ||
            !layout.World.Association.Matches(checkpoint.History, checkpoint.Bindings) ||
            !ReferenceEquals(checkpoint.Consequences, _damageReadings.Capture(Damage))) return null;
        var copy = Damage.CopyForRefresh(checkpoint.History, prior, current);
#if WILDFIRE_VERIFY_PROJECTION || WILDFIRE_AUDIT_FIELD_DELTAS
        if (copy is not null)
        {
            var expected = work.Build();
            if (!ReferenceEquals(expected.TargetKeyByCellIndex, copy.TargetKeyByCellIndex) ||
                expected.States.Count != copy.States.Count || expected.States.Any(p => copy.States[p.Key] != p.Value))
                throw new InvalidOperationException("Refreshed damage differs from a full rebuild.");
        }
#endif
        return copy;
    }

    private PreparedWorld StageCurrentWorld(OwnedWorldCheckpoint checkpoint,
        TimberbornOwnedRestoreObservation current, IReadOnlyList<Guid> eligible,
        bool requireExistingBindings, bool checkStagedHistory = false)
    {
        var history = checkpoint.History;
        var work = new DamageWork(checkpoint.Simulation.Grid, history, checkpoint.Consequences,
            current.RetainedBodies, current.InventoryDeclarations, checkStagedHistory ? Damage : null);
        var damage = checkStagedHistory ? CopyCurrentDamage(checkpoint, current, work) : null;
        // Only a rebuild can run on a worker. It has no access to the registry,
        // simulator, native handles or planning callback.
        var worker = damage is null ? work.Start() : null;
        StagedMaterial material;
        try
        {
            // A refreshed registration can still need a new material index.
            material = StageMaterial(checkpoint, current, eligible, requireExistingBindings, checkStagedHistory,
                parallelIndex: work.CanParallelize && Environment.ProcessorCount > 2);
        }
        catch (Exception planningFailure)
        {
            PlanningWorker.DrainOnFailure(worker, planningFailure);
            throw;
        }
        damage ??= FinishDamage(worker, work);
        MarkStage("damage");
        var (registry, projection, nextBindings, association, batch) = material;
        var consumer = TimberbornOwnedDeltaConsumer.CreateFromHistory(registry, damage, _effects, _guard, history);
        MarkStage("consumer");
        // Only a sealed, synchronous native read can attest that the same history,
        // bindings and damage envelope were already validated just above.
        var staged = checkStagedHistory ? consumer.CopyStagedHistoryDuringCapture() : consumer.CopyHistoryDuringCapture();
        if (!ReferenceEquals(history, staged))
            staged.ValidateAssociation(checkpoint.Simulation, nextBindings, checkpoint.Consequences);
#if WILDFIRE_VERIFY_PROJECTION
        if (checkStagedHistory)
            consumer.CopyHistoryDuringCapture().ValidateAssociation(checkpoint.Simulation, nextBindings, checkpoint.Consequences);
#endif
        return new(registry, damage, consumer, batch, projection.DetachedHarvests, projection.FreshHarvests, association);
    }

    private readonly record struct StagedMaterial(TimberbornNativeMaterialRegistry Registry,
        TimberbornOwnedRemnantValidation.Plan Projection, TimberbornMaterialBindingSnapshot Bindings,
        OwnedHistoryAssociation Association, FireSimMaterialHandoffBatch? Batch);

    private StagedMaterial StageMaterial(OwnedWorldCheckpoint checkpoint, TimberbornOwnedRestoreObservation current,
        IReadOnlyList<Guid> eligible, bool requireExistingBindings, bool checkStagedHistory, bool parallelIndex)
    {
        var history = checkpoint.History;
        // Membership can change the staged history. The incoming bindings
        // still belong to the association validated before the native read.
        if (checkpoint.PriorAssociation is { } prior)
            prior.RequireRetainedHarvestState(checkpoint.Bindings, current);
        else
            TimberbornOwnedRemnantValidation.RequireRetainedHarvestState(checkpoint.Bindings, current);
        var projection = TimberbornOwnedRemnantValidation.CreatePlan(current, history, checkpoint.Consequences);
        MarkStage("project");
        var registry = StageRegistry(current.CurrentWorld.Environment, checkpoint.Bindings, current.RetainedBodies,
            projection.Projections, requireExistingBindings);
        MarkStage("registry");
        var nextBindings = registry.CaptureBindings();
        if (requireExistingBindings) RequireUnchangedBindings(checkpoint.Bindings, nextBindings);
#if WILDFIRE_VERIFY_PROJECTION
        if (!eligible.SequenceEqual(current.CaptureFreshEligibleOwners()))
            throw new InvalidOperationException("Membership changed first-activation permissions.");
#endif
        var permissions = TimberbornOwnedRemnantValidation.IncludeHarvests(eligible, projection.FreshHarvests);

        // Reuse only the exact history and registry pair. While rebuilding a
        // dense index, handoff planning can read the same immutable owner rows.
        var association = checkStagedHistory ? _nativeLayout?.World.Association : null;
        if (association is not null && !association.Matches(history, nextBindings)) association = null;
        FireSimMaterialHandoffBatch? batch;
        if (association is null && parallelIndex)
        {
            var worker = OwnedHistoryAssociation.BuildAsync(history, nextBindings);
            try
            {
                MarkStage("index");
                batch = PlanHandoff();
                MarkStage("reconcile");
            }
            catch (Exception planningFailure)
            {
                PlanningWorker.DrainOnFailure(worker, planningFailure);
                throw;
            }
            association = worker.GetAwaiter().GetResult();
            MarkStage("index_wait");
            association.Validate(checkpoint.Simulation, checkpoint.Consequences);
            MarkStage("index_check");
        }
        else
        {
            association ??= new OwnedHistoryAssociation(history, nextBindings);
            MarkStage("index");
#if WILDFIRE_STAGE_TRACE
            SkipStage("index_wait");
#endif
            association.Validate(checkpoint.Simulation, checkpoint.Consequences);
            MarkStage("index_check");
            batch = checkStagedHistory ? PlanPickup(checkpoint, association, registry, projection.DetachedHarvests) : null;
            if (batch is null) batch = PlanHandoff();
#if WILDFIRE_VERIFY_PROJECTION || WILDFIRE_AUDIT_FIELD_DELTAS
            else
            {
                var full = PlanHandoff();
                if (full is null || full.Token != batch.Token || full.Requests.Count != 1 ||
                    !SameRequest(full.Requests[0], batch.Requests[0]))
                    throw new InvalidOperationException("Final pickup changed the material handoff.");
            }
#endif
            MarkStage("reconcile");
        }
        return new(registry, projection, nextBindings, association, batch);

        FireSimMaterialHandoffBatch? PlanHandoff() => _materials.PlanCaptured(registry,
            history.Retention, Simulator, checkpoint.Simulation, permissions, projection.DetachedHarvests);
    }

    private FireSimMaterialHandoffBatch? PlanPickup(OwnedWorldCheckpoint checkpoint, OwnedHistoryAssociation association,
        TimberbornNativeMaterialRegistry next, IReadOnlyCollection<Guid> detached)
    {
        if (_nativeLayout is not { } prior || detached.Count != prior.World.DetachedHarvests.Count + 1 ||
            !ReferenceEquals(prior.World.Registry, Registry) || !ReferenceEquals(prior.World.Consumer, Consumer) ||
            !ReferenceEquals(prior.World.Damage, Damage) || !ReferenceEquals(association, checkpoint.PriorAssociation) ||
            checkpoint.History.Owners.Count != checkpoint.Bindings.Entities.Count ||
            Simulator is not TimberbornComputeFireSimulator compute || !compute.IsPlanningSnapshot(checkpoint.Simulation) ||
            prior.MatchField(association, checkpoint.Simulation, compute.PlanningSequence, compute.BaselineScan) == FieldMatch.None)
            return null;
        return TimberbornHarvestedTreeMaterial.PlanPickup(Registry, next, checkpoint.Simulation, detached);
    }

    private TimberbornNativeMaterialRegistry StageRegistry(TimberbornInitialEnvironmentCapture environment,
        TimberbornMaterialBindingSnapshot bindings, IReadOnlyList<TimberbornInitialMaterialBody> bodies,
        IReadOnlyList<TimberbornMaterialProjection> projections, bool requireExistingBindings)
    {
        // A newly observed harvest needs the original tree slots bound first.
        // Restore, independent comparisons and foreign bindings take the full path.
        if (!requireExistingBindings && ReferenceEquals(bindings, Registry.CaptureBindings()) &&
            !bodies.Any(body => body.IsHarvestedTree && !Registry.HasEntityBinding(body.EntityId)))
        {
            // A membership or harvest change says nothing about the riverbed.
            // Check the field independently before carrying forward its material.
            var baseline = _nativeLayout is { } prior && ReferenceEquals(prior.World.Registry, Registry) &&
                environment.SameMaterialBaseline(prior.Capture.Environment)
                ? Registry.Baseline : TimberbornMaterialBaseline.FromEnvironment(environment);
            var next = Registry.Rebuild(baseline, projections);
#if WILDFIRE_VERIFY_PROJECTION
            var full = RestoreRegistry(environment, bindings, bodies, projections);
            RequireUnchangedBindings(full.CaptureBindings(), next.CaptureBindings());
            CompareMaterial(full, next);
#endif
            return next;
        }
        return RestoreRegistry(environment, bindings, bodies, projections);
    }

    private static TimberbornNativeMaterialRegistry RestoreRegistry(TimberbornInitialEnvironmentCapture environment,
        TimberbornMaterialBindingSnapshot bindings, IReadOnlyList<TimberbornInitialMaterialBody> bodies,
        IReadOnlyList<TimberbornMaterialProjection> projections)
    {
        var restored = new TimberbornNativeMaterialRegistry(TimberbornMaterialBaseline.FromEnvironment(environment));
        restored.RestoreBindings(bindings);
        TimberbornHarvestedTreeMaterial.BindInitialFootprints(restored, bodies);
        restored.Reconcile(projections, Array.Empty<Guid>());
        return restored;
    }

    private sealed record OwnedWorldCheckpoint(FireSimSnapshot Simulation, TimberbornMaterialBindingSnapshot Bindings,
        TimberbornOwnedConsequenceSnapshot History, TimberbornConsequencePersistenceSnapshot Consequences,
        OwnedHistoryAssociation? PriorAssociation = null);

    private sealed record PreparedWorld(TimberbornNativeMaterialRegistry Registry,
        TimberbornBurnDamageService Damage, TimberbornOwnedDeltaConsumer Consumer, FireSimMaterialHandoffBatch? Handoff,
        IReadOnlyCollection<Guid> DetachedHarvests, IReadOnlyCollection<Guid> FreshHarvests,
        OwnedHistoryAssociation Association)
    {
        internal IReadOnlyList<FireSimSoilChange>? SoilChanges { get; init; }
    }
}
