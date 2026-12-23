using System.Diagnostics;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private NativeProjection? _lastProjection;
    internal void TrackTerrain(bool enabled)
    {
#if WILDFIRE_OBSERVE_CHANGES
        if (!enabled) _changes.Dispose();
#endif
#if WILDFIRE_STREAM_PLANTS
        if (!enabled) _stream.Dispose();
#endif
        _environment.TrackTerrain(enabled);
    }

    private NativeWorldRead ReadWorldDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds, bool observeLifecycle,
        TimberbornFloodContact? preview = null)
    {
        long started = Stopwatch.GetTimestamp();
#if WILDFIRE_VERIFY_PROJECTION
        long componentChecks = NativeListSnapshot<object>.VerifiedHits;
        long memberChecks = NativeListSnapshot<EntityComponent>.VerifiedHits;
#endif
        _checkedTogether = 0;
        _plantDuration = 0;
        var projection = _lastProjection;
        bool established = projection is not null && projection.World.Grid == grid;
        // Never retain an unverified read after a failed capture. A miss before planning is a
        // normal world change. A miss during planning must abort this dispatch.
        _lastProjection = null;
#if WILDFIRE_STREAM_PLANTS
        _stream.Begin();
#endif
        int refreshed = 0;
        var prefix = observeLifecycle && projection is not null && established && _guard is NativeResourceCoordinator { DispatchCapture: not null }
            ? new CheckedBodies(projection) : null;
        // Only water intakes and tree remnants need historical membership.
        // Reuse the published ordering instead of indexing the entire settlement.
        var wasOwned = OwnedHistoryAssociation.OwnerLookup(historicalIds);
        CapturedBodies? captured = null;
        long checkedTicks = 0;
        void CheckBodies()
        {
            long before = Stopwatch.GetTimestamp();
            var previous = projection;
            projection = projection is not null && established && projection.History.Matches(wasOwned)
                ? RefreshProjection(projection, prefix, out refreshed) : null;
            if (projection is null)
            {
                refreshed = 0;
                if (previous is not null) prefix?.BeforeFallback(this, previous);
                captured = CaptureBodies(grid, wasOwned, prefix);
            }
            checkedTicks = Stopwatch.GetTimestamp() - before;
        }

        var environment = observeLifecycle
            ? _environment.CaptureAlongside(grid, prefix is not null ? CheckBodies : null, preview)
            : _environment.CaptureFullTerrain(grid);
        if (prefix is null) CheckBodies();
        // Charge only non-overlapping field time to the environment. The
        // separate worker measurement is nested in the capture interval.
        long environmentAt = Stopwatch.GetTimestamp() - checkedTicks;
        bool reused = projection is not null;
        var current = projection ?? captured!.Project(environment);
        int retained = prefix?.Retained ?? 0;
        var world = reused ? current.World.WithEnvironment(environment) : current.World;
        long bodiesAt = Stopwatch.GetTimestamp();
        // Only admitted owners can authorize the short final check. Reading
        // an excluded remnant (even twice) says nothing about those owners.
        bool mixed = established && captured is { Reusable: true, MatchedCount: > 0 };
        bool compared = false;
#if WILDFIRE_VERIFY_PROJECTION
        compared = reused;
        if ((reused || mixed || retained > 0) && !world.SameReadings(CaptureBodies(grid, new HashSet<Guid>(historicalIds).Contains).Project(environment).World))
            throw new InvalidOperationException("Reused native projection differs from a full capture.");
#endif
        return new(world, () => Finish(false), reused || mixed ? () => Finish(true) : null,
            current.Bodies, mixed, mixed ? prefix : null, reused ? prefix?.Pairing : null);

        void Finish(bool pure)
        {
            long verificationStarted = Stopwatch.GetTimestamp();
            bool audit = !pure;
#if WILDFIRE_VERIFY_PROJECTION
            audit = true;
#endif
            if (pure) _environment.VerifyCachedTerrain(environment);
            if (audit) _environment.RequireUnchanged(environment);
            _environment.ReleaseRead(environment);
            long environmentVerifiedAt = Stopwatch.GetTimestamp();
            int confirmed = 0;
            if (pure && !(mixed ? VerifyMixedCapture(current, prefix, out confirmed) : SameMembers(current)))
                throw new InvalidOperationException("Native membership or body facts changed during material planning.");
            if (audit && !AuditProjection(current))
                throw new InvalidOperationException("Full native audit failed after material planning.");
#if WILDFIRE_STREAM_PLANTS
            if (current.Reusable && observeLifecycle && _guard is NativeResourceCoordinator { DispatchCapture: not null })
                _stream.Accept(current.Bodies);
            else _stream.Dispose();
#endif
            if (current.Reusable) _lastProjection = current;
            if (TimberbornStepLog.Enabled)
            {
                int admitted = current.Bodies.Length;
                int reusedBodies = captured?.MatchedCount ?? admitted - refreshed;
                int freshBodies = admitted - reusedBodies;
                double ms = 1000d / Stopwatch.Frequency;
                LastCaptureProfile = FormattableString.Invariant($"native_projection_reused={reused} native_pure_plan={pure} native_mixed_plan={pure && mixed} native_full_audit={audit} native_projection_compared={compared} native_terrain_columns_read={_environment.TerrainColumnsRead} native_voxel_image={pure && _environment.ComparedVoxelImage} native_surface_indices={_environment.ReusedSurfaceIndices} native_soil_geometry_reused={_environment.ReusedSoilGeometry} native_water_geometry_reused={_environment.ReusedWaterGeometry} native_field_worker_ms={_environment.FieldWorkerTicks * ms:F3} native_environment_ms={(environmentAt - started) * ms:F3} native_bodies_ms={(bodiesAt - environmentAt) * ms:F3} native_admitted_bodies={admitted} native_bodies_reused={reusedBodies} native_bodies_built={freshBodies} native_refreshed_bodies={refreshed} native_checked_prefix={retained} native_rechecked_bodies={prefix?.Rechecked ?? 0} native_confirmed_names={prefix?.ConfirmedNames ?? 0} native_confirmed_bodies={confirmed} plant_parallel={_checkedTogether} plant_worker_ms={_plantDuration * ms:F3} checked_trees={prefix?.CheckedTrees ?? 0} native_paired_plants={(reused ? prefix?.PairedPlants ?? 0 : 0)} native_environment_verify_ms={(environmentVerifiedAt - verificationStarted) * ms:F3} native_bodies_verify_ms={(Stopwatch.GetTimestamp() - environmentVerifiedAt) * ms:F3}");
#if WILDFIRE_VERIFY_PROJECTION
                LastCaptureProfile += $" checked_simple={prefix?.CheckedSimple ?? 0} checked_fallbacks={prefix?.VerifiedFallbacks ?? 0} checked_component_lists={NativeListSnapshot<object>.VerifiedHits - componentChecks} checked_entity_lists={NativeListSnapshot<EntityComponent>.VerifiedHits - memberChecks}";
#endif
#if WILDFIRE_MEMBERSHIP_PROBE
                if (observeLifecycle && _guard is NativeResourceCoordinator { DispatchCapture: not null })
                    LastCaptureProfile += Membership.Compare(current.Bodies);
#endif
#if WILDFIRE_STREAM_PLANTS
                LastCaptureProfile += $" streamed_plants={_stream.Reused} notified_plants={_stream.Notified} inspected_plants={_stream.Inspected} rechecked_streamed_plants={_stream.RecheckedHits}";
#endif
            }
        }
    }

    private sealed record NativeWorldRead(TimberbornInitialWorldCapture World, Action ValidateUnchanged, Action? FinishMatched,
        BodyCheck[] Bodies, bool Mixed, CheckedBodies? Walk, PlantReadToken? Pairing);

    private sealed record NativeProjection(TimberbornInitialWorldCapture World, NativeListSnapshot<EntityComponent> Entities,
        NativeAdmissionHistory History, List<Func<bool>> Checks, BodyCheck[] Bodies, int[] ReadOrder, bool Reusable)
    {
        internal NativeRegistryRevision CheckedRegistry { get; set; }
    }

    // Keep the identity proof inline on each material owner. Only the exceptional
    // entries outside Bodies need a separate validation callback.
    private readonly record struct BlockIdentity(EntityComponent Entity, BlockObject Block, Guid Id,
        TimberbornInitialCaptureExclusion? Reason, NaturalWaterIntakeSpec? Intake)
    {
        // No admission history is consulted for an ordinary finished body. Reuse
        // its classification only within the same synchronous native read.
        internal bool Ordinary => Reason is null && Intake is null;
        internal bool Finished => Entity.Initialized && !Entity.Deleted && Entity &&
            Block.Positioned && !Block.IsPreview && Block.IsFinished;

        internal bool StillBound(EntityComponent entity) =>
            Ordinary && ReferenceEquals(entity, Entity) && Finished && SameOwner() &&
            entity.GetComponent<NaturalWaterIntakeSpec>() is null;

        internal bool Registered(EntityRegistry registry) =>
            ReferenceEquals(registry.GetEntity(Id), Entity) && SameOwner();

        internal bool SameOwner() => Entity.EntityId == Id &&
            Entity.TryGetComponent<BlockObject>(out var current) && ReferenceEquals(current, Block) &&
            ReferenceEquals(Block.GetComponent<EntityComponent>(), Entity);

        internal bool Matches(EntityRegistry registry) => Matches(registry, out _);

        internal bool Matches(EntityRegistry registry, out string? specId,
            CheckedBodies? prefix = null, string? savedName = null)
        {
            specId = null;
            return Registered(registry) &&
                Exclusion(Entity, Block, out specId, prefix?.ConfirmName(this, savedName)) == Reason &&
                ReferenceEquals(Entity.GetComponent<NaturalWaterIntakeSpec>(), Intake);
        }
    }

    private sealed record BodyCheck(BlockIdentity Identity, CapturedNativeBody Facts, bool UnownedRemnant, bool MatchedAtCapture, int NativeIndex)
    {
        internal NativeComponentOwner OwnerCache { get; } = Facts.Plant is null && Facts.Simple?.Template is null ? default :
            NativeComponentOwner.AtAdmission(Identity.Entity, Identity.Block);
        internal EntityComponent Entity => Identity.Entity;
        internal BlockObject Block => Identity.Block;
        internal TimberbornInitialCaptureExclusion? Reason => Identity.Reason;
    }

    // A final audit must read every identity and body again. Even a valid
    // stock or growth refresh would change the inputs of the staged plan.
    private bool AuditProjection(NativeProjection current)
    {
        if (!SameMembers(current) || !CheckOtherEntities(current)) return false;
        foreach (int index in current.ReadOrder)
            if (!MatchesLiveBody(current.Bodies[index])) return false;
        return SameMembers(current);
    }

    private bool MatchesLiveBody(BodyCheck body) =>
        body.Identity.Matches(_entities, out var specId) &&
        MatchesBody(body.Entity, body.Block, body.Facts, specId);

    // Captured checks for excluded entities, water sources and non-blocks.
    private static bool CheckOtherEntities(NativeProjection projection)
    {
        foreach (var check in projection.Checks)
            if (!check()) return false;
        return true;
    }

    private bool VerifyMixedCapture(NativeProjection current, CheckedBodies? walk, out int confirmed)
    {
        confirmed = 0;
        if (!SameMembers(current) || !CheckOtherEntities(current)) return false;
        // The sealed planner only reads the captured facts. As on a wholly
        // matched walk, an unchanged member list preserves the bindings resolved
        // in this scope. A facts-only cache hit still needs the registry check.
        foreach (int index in current.ReadOrder)
        {
            var body = current.Bodies[index];
            var identity = body.Identity;
            if (body.MatchedAtCapture && identity.Ordinary)
            {
                if (walk?.Resolved(body) != true && !identity.StillBound(_entities.GetEntity(identity.Id))) return false;
                confirmed++;
                continue;
            }
            if (!MatchesLiveBody(body)) return false;
        }
        return SameMembers(current);
    }

    // Only guarded walks can use a subscription. Independent captures and
    // verification still call MatchesBody directly. Growth remains live.
    private bool MatchesRetainedBody(BodyCheck check, int index, string? specId, bool rechecking)
    {
#if WILDFIRE_STREAM_PLANTS
        if (_stream.TryReuse(check, index, specId, rechecking) && MatchesTreeHeight(check.Entity, check.Facts))
        {
#if WILDFIRE_VERIFY_PROJECTION
            if (!MatchesBody(check.Entity, check.Block, check.Facts, specId))
                throw new InvalidOperationException("Streamed plant differs from live yield, inventory or component readings.");
#endif
            return true;
        }
#endif
        return MatchesBody(check.Entity, check.Block, check.Facts, specId);
    }

    // Only the initial walk can replace readings. A missed check leaves
    // the verified prefix available for a full capture in this same scope.
    private NativeProjection? RefreshProjection(NativeProjection projection, CheckedBodies? prefix, out int refreshed)
    {
        refreshed = 0;
        if (!SameMembers(projection))
        {
            // Still rebuild membership and admit every changed slot independently.
            prefix?.CheckBeforeRebuild(this, projection);
            return null;
        }
        if (!CheckOtherEntities(projection)) return null;

        prefix?.CheckCurrent(this, projection);
        BodyCheck[]? checks = null;
        List<TimberbornInitialWorldCapture.BodyRefresh>? changes = null;
        // Walk related native objects together. Refreshes still address the
        // canonical Guid ordering used by the world and its declarations.
        foreach (int i in projection.ReadOrder)
        {
            if (prefix?.TryRecordBinding(this, i) == true) continue;

            var check = projection.Bodies[i];
            if (!check.Identity.Matches(_entities, out var specId, prefix, check.Facts.Body.SpecId)) return null;
            if (prefix is null ? MatchesBody(check.Entity, check.Block, check.Facts, specId)
                : MatchesRetainedBody(check, i, specId, rechecking: false))
            {
                prefix?.Record(null);
                continue;
            }

            var updated = RefreshBody(check, projection.World.Grid, specId);
            if (updated is null) return null;
            (checks ??= (BodyCheck[])projection.Bodies.Clone())[i] = updated;
            (changes ??= new()).Add(new(i, updated.Facts.Body, updated.Facts.Declarations));
            prefix?.Record(checks);
        }
        if (!SameMembers(projection))
        {
            prefix?.Discard();
            return null;
        }
        // Every slot passed either a registered binding check or a live
        // identity check. A refresh replaces facts only, never identities.
        prefix?.ConfirmRegistry(projection);
        if (changes is null) return projection;
        if (changes.Count > 1) changes.Sort(static (a, b) => a.Index.CompareTo(b.Index));
        var world = projection.World.RefreshBodies(changes);
        if (world is null) return null;
        refreshed = changes.Count;
        return projection with { World = world, Bodies = checks! };
    }

    private BodyCheck? RefreshBody(BodyCheck check, FireGrid grid, string? specId)
    {
        // An unowned remnant needs the stock admission test again. For an
        // owned one RefreshBodies distinguishes partial and final pickups.
        var block = check.Block;
        if (check.UnownedRemnant || !check.Facts.Geometry.Matches(block.Blocks, block.Placement, grid)) return null;
        var facts = CaptureBodyFacts(check.Entity, block, grid, out _, specId);
        if (!check.Identity.Matches(_entities) || !MatchesBody(check.Entity, block, facts)) return null;
        return check with { Facts = facts };
    }

    private bool SameMembers(NativeProjection projection) => projection.Entities.Matches(_entities.Entities);

    // Membership changes take the same settled window as a matched walk.
    // Read the entities on the game thread while the field reader finishes.
    // Only after joining it can we assemble a world with this tick's fields.
    private sealed record CapturedBodies(NativeListSnapshot<EntityComponent> Membership, NativeAdmissionHistory History,
        List<TimberbornInitialExcludedEntity> Excluded, List<TimberbornInitialWaterSource> WaterSources,
        List<Func<bool>> Checks, BodyCheck[] Ordered, int[] ReadOrder, int MatchedCount, bool Reusable)
    {
        internal NativeProjection Project(TimberbornInitialEnvironmentCapture environment)
        {
            var world = TimberbornInitialWorldCapture.FromOrdered(Ordered, static check => check.Facts.Body,
                static check => check.Facts.Declarations, Excluded, WaterSources, environment);
#if WILDFIRE_VERIFY_PROJECTION
            var independent = new TimberbornInitialWorldCapture(environment.Grid, Ordered.Select(check => check.Facts.Body),
                Excluded, WaterSources, environment, new(Ordered.Select(check => check.Facts.Declarations)));
            if (!world.SameReadings(independent))
                throw new InvalidOperationException("Ordered native projection differs from independent capture.");
#endif
            return new(world, Membership, History, Checks, Ordered, ReadOrder, Reusable);
        }
    }

    private CapturedBodies CaptureBodies(FireGrid grid, Predicate<Guid> wasOwned, CheckedBodies? prefix = null)
    {
        var history = new NativeAdmissionHistory();
        var membership = new NativeListSnapshot<EntityComponent>(_entities.Entities);
        var entities = membership.Items;
        var excluded = new List<TimberbornInitialExcludedEntity>();
        var waterSources = new List<TimberbornInitialWaterSource>();
        var validate = new List<Func<bool>>();
        var checks = new List<BodyCheck>(entities.Length);
        bool reusable = true;
        foreach (var entity in entities)
        {
            if (prefix?.Check(this, checks.Count, entity) is { } verified)
            {
                checks.Add(verified);
                continue;
            }
            if (!entity.TryGetComponent<BlockObject>(out var block))
            {
                var nonBlock = entity;
                validate.Add(() => !nonBlock.TryGetComponent<BlockObject>(out _));
                continue;
            }
            var id = entity.EntityId;
            if (id == Guid.Empty) throw new InvalidOperationException("Native material has no settled Guid.");
            if (!ReferenceEquals(block.GetComponent<EntityComponent>(), entity))
                throw new InvalidOperationException("Native block references another entity.");
            var reason = Exclusion(entity, block, out var specId);

            // A Fire Bell intake is a native credit ledger at the water cell. Giving
            // it a passive footprint turns the water into a wall before anyone pours.
            // Older saves still need their exact previously admitted material owners.
            var intake = entity.GetComponent<NaturalWaterIntakeSpec>();
            var identity = new BlockIdentity(entity, block, id, reason, intake);
            if (intake is not null && !history.WasOwned(id, wasOwned))
            {
                var intakeIdentity = identity;
                validate.Add(() => intakeIdentity.Matches(_entities));
                continue;
            }

            if (reason == TimberbornInitialCaptureExclusion.EnvironmentalWaterSource)
            {
                var waterPlacement = block.Placement;
                var waterBlocks = block.Blocks;
                var source = new TimberbornInitialWaterSource(id, specId!, TimberbornEntityComponentCells.IsBadwaterSourceName(specId!),
                    TimberbornNativeMaterialFootprint.Project(waterBlocks, waterPlacement, grid));
                waterSources.Add(source);
                var water = identity;
                validate.Add(() => water.Matches(_entities) && water.Block.Name == source.SpecId &&
                    water.Block.Placement.Equals(waterPlacement) && ReferenceEquals(water.Block.Blocks, waterBlocks));
                continue;
            }
            bool unownedRemnant = reason == TimberbornInitialCaptureExclusion.TreeLeftover && !history.WasOwned(id, wasOwned);
            if (reason is { } omission && (omission != TimberbornInitialCaptureExclusion.TreeLeftover ||
                unownedRemnant && !HasUnownedHarvestStock(entity, block, grid)))
            {
                var excludedName = specId ?? block.Name;
                var classified = omission;
                var omitted = identity;
                validate.Add(() => omitted.Matches(_entities) && omitted.Block.Name == excludedName);
                if (unownedRemnant)
                {
                    if (CaptureEmptyRemnant(entity, block, grid, validate))
                        classified = TimberbornInitialCaptureExclusion.EmptyTreeRemnant;
                    else reusable = false; // Must repeat the full stock admission check next time.
                }
                excluded.Add(new(id, excludedName, classified));
                continue;
            }
            var captured = CaptureBodyFacts(entity, block, grid, out bool matched, specId);
            var body = captured.Body;
            if (unownedRemnant && (!body.IsHarvestedTree || !body.Inventories.Any(inventory => inventory.Stock.Count != 0)))
                throw new InvalidOperationException("Unowned harvested stock changed during native admission.");
            checks.Add(new(identity, captured, unownedRemnant, matched, checks.Count));
        }
        var ordered = NativeFieldOrder.FromNativeOrder(checks, prefix?.PreviousOrder,
            static check => check.NativeIndex, static (a, b) => a.Identity.Id.CompareTo(b.Identity.Id));
        var readOrder = new int[ordered.Length];
        int matchedCount = 0;
        for (int i = 0; i < ordered.Length; i++)
        {
            var check = ordered[i];
            readOrder[check.NativeIndex] = i;
            if (check.MatchedAtCapture) matchedCount++;
        }
        return new(membership, history, excluded, waterSources, validate, ordered, readOrder, matchedCount, reusable);
    }

    private bool CaptureEmptyRemnant(EntityComponent entity, BlockObject block, FireGrid grid, List<Func<bool>> validate)
    {
        var captured = CaptureBodyFacts(entity, block, grid);
        var body = captured.Body;
        if (ReadDeathState(entity, body.Shape) != true || !_plants.ObserveEmpty(entity, body))
            return false;
        validate.Add(() => MatchesBody(entity, block, captured) &&
            ReadDeathState(entity, body.Shape) == true && _plants.ObserveEmpty(entity, body));
        return true;
    }
}
