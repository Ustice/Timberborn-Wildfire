using System.Diagnostics;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.TemplateSystem;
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
        _reusedBodyCaptures = 0;
        _freshBodyCaptures = 0;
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
                ? ValidateProjection(projection, allowRefresh: true, out refreshed, prefix) : null;
            if (projection is null)
            {
                _reusedBodyCaptures = _freshBodyCaptures = refreshed = 0;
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
        int reusedBodies = reused ? world.Bodies.Count - refreshed : _reusedBodyCaptures;
        int freshBodies = reused ? refreshed : _freshBodyCaptures;
        // Membership changes can force a new entity list even when almost every
        // body's complete live facts matched in CaptureBodyFacts. Those matches
        // are valid for this synchronous planning scope only.
        bool mixed = !reused && established && current.Reusable && reusedBodies > 0;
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
            if (audit && ValidateProjection(current, allowRefresh: false, out _) is null)
                throw new InvalidOperationException("Full native audit failed after material planning.");
#if WILDFIRE_STREAM_PLANTS
            if (current.Reusable && observeLifecycle && _guard is NativeResourceCoordinator { DispatchCapture: not null })
                _stream.Accept(current.Bodies);
            else _stream.Dispose();
#endif
            if (current.Reusable) _lastProjection = current;
            if (TimberbornStepLog.Enabled)
            {
                double ms = 1000d / Stopwatch.Frequency;
                LastCaptureProfile = FormattableString.Invariant($"native_projection_reused={reused} native_pure_plan={pure} native_mixed_plan={pure && mixed} native_full_audit={audit} native_projection_compared={compared} native_terrain_columns_read={_environment.TerrainColumnsRead} native_voxel_image={pure && _environment.ComparedVoxelImage} native_surface_indices={_environment.ReusedSurfaceIndices} native_soil_geometry_reused={_environment.ReusedSoilGeometry} native_water_geometry_reused={_environment.ReusedWaterGeometry} native_field_worker_ms={_environment.FieldWorkerTicks * ms:F3} native_environment_ms={(environmentAt - started) * ms:F3} native_bodies_ms={(bodiesAt - environmentAt) * ms:F3} native_bodies_reused={reusedBodies} native_bodies_built={freshBodies} native_refreshed_bodies={refreshed} native_checked_prefix={retained} native_rechecked_bodies={prefix?.Rechecked ?? 0} native_confirmed_names={prefix?.ConfirmedNames ?? 0} native_confirmed_bodies={confirmed} plant_parallel={_checkedTogether} plant_worker_ms={_plantDuration * ms:F3} checked_trees={prefix?.CheckedTrees ?? 0} native_paired_plants={(reused ? prefix?.PairedPlants ?? 0 : 0)} native_environment_verify_ms={(environmentVerifiedAt - verificationStarted) * ms:F3} native_bodies_verify_ms={(Stopwatch.GetTimestamp() - environmentVerifiedAt) * ms:F3}");
#if WILDFIRE_VERIFY_PROJECTION
                LastCaptureProfile += $" checked_simple={prefix?.CheckedSimple ?? 0} checked_component_lists={NativeListSnapshot<object>.VerifiedHits - componentChecks} checked_entity_lists={NativeListSnapshot<EntityComponent>.VerifiedHits - memberChecks}";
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

    private bool VerifyMixedCapture(NativeProjection current, CheckedBodies? walk, out int confirmed)
    {
        confirmed = 0;
        if (!SameMembers(current)) return false;
        foreach (var check in current.Checks)
            if (!check()) return false;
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
            if (!identity.Matches(_entities, out var specId) ||
                !MatchesBody(body.Entity, body.Block, body.Facts, specId)) return false;
        }
        return SameMembers(current);
    }

    // A late mismatch may force a rebuild after thousands of successful reads.
    // Carry just this synchronous dispatch's checked prefix into the fallback.
    // A new scope, full audit or independent capture always starts empty.
    private sealed class CheckedBodies
    {
        private readonly int[] _order;
        private readonly TimberbornInventoryDeclarationCapture _declarations;
        private BodyCheck[] _bodies;
        private int _count;
        private NativeBodyAlignment? _alignment;
        private BindingChecks? _priorBindings;
        private BindingChecks? _joined;

        internal BindingChecks? CheckCurrent(TimberbornInitialWorldProjectionProvider provider, NativeProjection projection) =>
            _joined = provider.CheckBindings(projection, Pairing);

        // A late change to a harvest or store can reject the layout after
        // both workers have already checked the other owners. Reuse those
        // checks only within this walk, with the same list and Guid registry.
        internal void BeforeFallback(TimberbornInitialWorldProjectionProvider provider, NativeProjection projection)
        {
            if (_joined is not { } checks) return;
            if (provider.SameMembers(projection) &&
                checks.Registry.Matches(NativeRegistryRevision.Capture(provider._entities)))
                _priorBindings = checks;
            else Discard();
        }

        internal void CheckBeforeRebuild(TimberbornInitialWorldProjectionProvider provider, NativeProjection projection)
        {
            // Only visit entities still present at the same positions. The
            // registry also contains beavers, exclusions and other non-bodies.
            // Translate the verified prefix into material slots in native order.
            var previous = projection.Entities;
            int limit = previous.CommonPrefixLength(provider._entities.Entities);
            int count = 0;
            for (int i = 0; i < limit && count < _order.Length; i++)
                if (ReferenceEquals(previous.Items[i], _bodies[_order[count]].Entity)) count++;
            _priorBindings = provider.CheckBindings(projection, Pairing, count);
        }

        // A harvest shifts native positions. The plant reading still belongs to
        // the old Guid slot, and only to the exact body verified by this walk.
        internal bool MatchedTree(BodyCheck check) =>
            _priorBindings is not null && ResolvedSlot(check) is int slot &&
            _priorBindings.Accepted(slot) == BindingMatch.StandingTree &&
            // The joined pass used the world's declarations. A rebuild
            // switches to the body's own, possibly distinct, role objects.
            (_joined is null || ReferenceEquals(_declarations.Rows[slot], check.Facts.Declarations));

        internal bool Resolved(BodyCheck check) => ResolvedSlot(check).HasValue;

        private int? ResolvedSlot(BodyCheck check)
        {
            int slot = _alignment?.ConfirmedSlot(check.NativeIndex) ?? -1;
            if (slot < 0) return null;
            var prior = _bodies[slot];
            return ReferenceEquals(prior.Entity, check.Entity) && ReferenceEquals(prior.Facts, check.Facts)
                ? slot : null;
        }

        internal BodyCheck[] PreviousOrder => _bodies;
        internal int Retained { get; private set; }
        internal int Rechecked { get; private set; }
        internal int PairedPlants { get; private set; }
        internal int CheckedTrees { get; private set; }
        internal int ConfirmedNames { get; private set; }
#if WILDFIRE_VERIFY_PROJECTION
        internal int CheckedSimple { get; private set; }
#endif

        internal string? ConfirmName(BlockIdentity identity, string? name)
        {
            if (name is null || !identity.Ordinary ||
                !identity.Entity.TryGetComponent<TemplateSpec>(out var template) ||
                !TimberbornMaterialName.MatchesTemplate(name, template.TemplateName)) return null;
            ConfirmedNames++;
            return name;
        }

        // A missed simple binding must go through ordinary admission. Serial
        // plant checks can still use the standing plant's saved template.
        internal bool MatchesBinding(TimberbornInitialWorldProjectionProvider provider, BodyCheck check, BindingMatch match)
        {
#if WILDFIRE_VERIFY_PROJECTION
            if (match == BindingMatch.Simple)
            {
                if (!check.Identity.Matches(provider._entities, out var spec) ||
                    !provider.MatchesBody(check.Entity, check.Block, check.Facts, spec))
                    throw new InvalidOperationException("Parallel simple body differs from the complete native reading.");
                CheckedSimple++;
            }
            else if (match != BindingMatch.None && !MatchesSerially(provider, check))
                throw new InvalidOperationException("Parallel plant comparison differs from the complete native reading.");
#endif
            if (match == BindingMatch.None && !MatchesSerially(provider, check)) return false;
            ConfirmedNames++;
            return true;
        }

        private static bool MatchesSerially(TimberbornInitialWorldProjectionProvider provider, BodyCheck check)
        {
            var identity = check.Identity;
            if (!identity.Ordinary || check.Facts.Plant is not { Template: { } template } plant ||
                !identity.Registered(provider._entities) || !identity.Finished) return false;
            if (!provider.MatchesBody(check.Entity, check.Block, check.Facts, check.Facts.Body.SpecId) ||
                !template.Matches(plant))
                return false;
#if WILDFIRE_VERIFY_PROJECTION
            if (!identity.Matches(provider._entities, out var name) || name != check.Facts.Body.SpecId)
                throw new InvalidOperationException("Matched plant differs from independent native admission.");
#endif
            return true;
        }

        // These readings belong only to a complete, verified walk of the
        // prior layout. Any fallback uses its own newly established ordering.
        internal PlantReadToken Pairing { get; } = new();

        internal CheckedBodies(NativeProjection projection)
        {
            _order = projection.ReadOrder;
            // RefreshBodies retains the original, checked role objects even
            // when a new capture contains equal declarations.
            _declarations = projection.World.InventoryDeclarations!;
            _bodies = projection.Bodies;
        }

        internal void Record(BodyCheck[]? refreshed, BindingMatch match = BindingMatch.None)
        {
            if (refreshed is not null) _bodies = refreshed;
            int index = _order[_count++];
            if (match == BindingMatch.StandingTree)
            {
                // Both readers matched. Keep the staged observation.
                CheckedTrees++;
                PairedPlants++;
                return;
            }
            var check = _bodies[index];
            var facts = check.Facts;
            if (facts.Plant is not { } plant) return;
            plant.ReadState(check.Entity, facts.Body, _declarations.Rows[index], check.Reason, Pairing);
            PairedPlants++;
        }

        internal void Discard()
        {
            _count = 0;
            _priorBindings = _joined = null;
        }

        private bool Recheck(TimberbornInitialWorldProjectionProvider provider, BodyCheck prior, int index)
        {
#if !WILDFIRE_STREAM_PLANTS
            var match = _priorBindings?.Accepted(index) ?? BindingMatch.None;
            if (MatchesBinding(provider, prior, match))
            {
                if (match == BindingMatch.StandingTree) CheckedTrees++;
                return true;
            }
#endif
            return prior.Identity.Matches(provider._entities, out var specId, this, prior.Facts.Body.SpecId) &&
                provider.MatchesRetainedBody(prior, index, specId, rechecking: true);
        }

        internal BodyCheck? Check(TimberbornInitialWorldProjectionProvider provider, int index, EntityComponent entity)
        {
            _alignment ??= new(_order);
            int slot = _alignment.Find(index, _bodies, entity, static body => body.Entity);
            if (slot < 0) return null;
            var prior = _bodies[slot];
            if (!prior.Identity.Ordinary) return null;
            if (prior.NativeIndex < _count)
            {
                // Already read during this dispatch, before a late mismatch.
                if ((_priorBindings?.Accepted(slot) ?? BindingMatch.None) == BindingMatch.None)
                {
                    if (!prior.Identity.StillBound(entity)) return null;
                }
#if WILDFIRE_VERIFY_PROJECTION
                else if (!prior.Identity.StillBound(entity))
                    throw new InvalidOperationException("Checked owner changed before native fallback.");
#endif
                Retained++;
            }
            else
            {
                // A new tree can change membership without moving any older plants.
                // Position is only a hint. Even a watched plant must still match.
                if (!Recheck(provider, prior, slot)) return null;
                Rechecked++;
            }
            _alignment.Confirm(index, slot);
            return prior.MatchedAtCapture && prior.NativeIndex == index
                ? prior : prior with { MatchedAtCapture = true, NativeIndex = index };
        }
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

    // Before planning a delivery or growth change can replace just the affected readings.
    // During planning any change, including another delivery, must invalidate the plan.
    private NativeProjection? ValidateProjection(NativeProjection projection, bool allowRefresh, out int refreshed, CheckedBodies? prefix = null)
    {
        refreshed = 0;
        if (!SameMembers(projection))
        {
            // Still rebuild membership and admit every changed slot independently.
            prefix?.CheckBeforeRebuild(this, projection);
            return null;
        }
        foreach (var check in projection.Checks)
            if (!check()) return null;

        var bindings = prefix?.CheckCurrent(this, projection);
        BodyCheck[]? checks = null;
        List<TimberbornInitialWorldCapture.BodyRefresh>? changes = null;
        // Walk related native objects together. Refreshes still address the
        // canonical Guid ordering used by the world and its declarations.
        foreach (int i in projection.ReadOrder)
        {
            var check = projection.Bodies[i];
            var prior = check.Facts;
#if !WILDFIRE_STREAM_PLANTS
            // The separate notification experiment must still visit each subscription.
            var match = bindings?.Accepted(i) ?? BindingMatch.None;
            if (prefix is not null && prefix.MatchesBinding(this, check, match))
            {
                prefix.Record(null, match);
                continue;
            }
#endif
            // Only a guarded update can borrow the exact instance spelling.
            // Restore, independent audits and new entities read Unity directly.
            if (!check.Identity.Matches(_entities, out var specId, prefix, prior.Body.SpecId)) return null;
            var block = check.Block;
            if (prefix is null ? MatchesBody(check.Entity, block, prior, specId)
                : MatchesRetainedBody(check, i, specId, rechecking: false))
            {
                prefix?.Record(null);
                continue;
            }
            // An unowned remnant needs the stock admission test again. For an
            // owned one RefreshBodies distinguishes partial and final pickups.
            if (!allowRefresh || check.UnownedRemnant ||
                !prior.Geometry.Matches(block.Blocks, block.Placement, projection.World.Grid)) return null;
            var facts = CaptureBodyFacts(check.Entity, block, projection.World.Grid, out _, specId);
            if (!check.Identity.Matches(_entities) || !MatchesBody(check.Entity, block, facts)) return null;
            (checks ??= (BodyCheck[])projection.Bodies.Clone())[i] = check with { Facts = facts };
            (changes ??= new()).Add(new(i, facts.Body, facts.Declarations));
            prefix?.Record(checks);
        }
        if (!SameMembers(projection))
        {
            prefix?.Discard();
            return null;
        }
        // Every slot passed either a registered binding check or a live
        // identity check. A refresh replaces facts only, never identities.
        if (bindings is not null) projection.CheckedRegistry = bindings.Registry;
        if (changes is null) return projection;
        if (changes.Count > 1) changes.Sort(static (a, b) => a.Index.CompareTo(b.Index));
        var world = projection.World.RefreshBodies(changes);
        if (world is null) return null;
        refreshed = changes.Count;
        return projection with { World = world, Bodies = checks! };
    }

    private bool SameMembers(NativeProjection projection) => projection.Entities.Matches(_entities.Entities);

    // Membership changes take the same settled window as a matched walk.
    // Read the entities on the game thread while the field reader finishes.
    // Only after joining it can we assemble a world with this tick's fields.
    private sealed record CapturedBodies(NativeListSnapshot<EntityComponent> Membership, NativeAdmissionHistory History,
        List<TimberbornInitialExcludedEntity> Excluded, List<TimberbornInitialWaterSource> WaterSources,
        List<Func<bool>> Checks, BodyCheck[] Ordered, int[] ReadOrder, bool Reusable)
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
                _reusedBodyCaptures++;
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
        for (int i = 0; i < ordered.Length; i++) readOrder[ordered[i].NativeIndex] = i;
        return new(membership, history, excluded, waterSources, validate, ordered, readOrder, reusable);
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
