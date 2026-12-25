using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private NativeProjection? _lastProjection;

    internal void BeginWorld() => _environment.TrackTerrain(true);

    internal void ReleaseWorld()
    {
        _lastProjection = null;
        _environment.ReleaseWorld();
#if WILDFIRE_OBSERVE_CHANGES
        _changes.Dispose();
#endif
#if WILDFIRE_STREAM_PLANTS
        _stream.Dispose();
#endif
    }

    private NativeWorldRead ReadWorldDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds, bool observeLifecycle,
        TimberbornFloodContact? preview = null)
    {
#if WILDFIRE_STEP_MESSAGES
        var trace = new NativeCaptureTrace(this, observeLifecycle);
#else
        const NativeCaptureTrace? trace = null;
#endif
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
        CapturedBodies? captured = null;
        void CheckBodies()
        {
            trace?.BeginBodyCheck();
            var previous = projection;
            projection = projection is not null && established && projection.History.Matches(historicalIds)
                ? RefreshProjection(projection, prefix, out refreshed) : null;
            if (projection is null)
            {
                refreshed = 0;
                if (previous is not null) prefix?.BeforeFallback(this, previous);
                captured = CaptureBodies(grid, historicalIds, prefix);
            }
            trace?.EndBodyCheck();
        }

        var environment = observeLifecycle
            ? _environment.CaptureAlongside(grid, prefix is not null ? CheckBodies : null, preview)
            : _environment.CaptureFullTerrain(grid);
        if (prefix is null) CheckBodies();
        trace?.EndEnvironment();
        bool reused = projection is not null;
        var current = projection ?? captured!.Project(environment);
        var world = reused ? current.World.WithEnvironment(environment) : current.World;
        trace?.EndCapture(current, prefix, captured, refreshed);
        // Only admitted owners can authorize the short final check. Reading
        // an excluded remnant (even twice) says nothing about those owners.
        var match = captured switch
        {
            null => ProjectionMatch.Reused,
            { Reusable: true, MatchedCount: > 0 } when established => ProjectionMatch.Mixed,
            _ => ProjectionMatch.None
        };
#if WILDFIRE_VERIFY_PROJECTION
        if ((match != ProjectionMatch.None || prefix?.Retained > 0) && !world.SameReadings(CaptureBodies(grid, historicalIds.ToArray()).Project(environment).World))
            throw new InvalidOperationException("Reused native projection differs from a full capture.");
#endif
        return new(world, current, match, prefix, trace);
    }

    private enum ProjectionMatch { None, Mixed, Reused }

    private sealed record NativeWorldRead(TimberbornInitialWorldCapture World, NativeProjection Projection,
        ProjectionMatch Match, CheckedBodies? Walk, NativeCaptureTrace? Trace)
    {
        internal bool CanFinishPurePlan => Match != ProjectionMatch.None;
        internal bool Mixed => Match == ProjectionMatch.Mixed;
        internal PlantReadToken? Pairing => Match == ProjectionMatch.Reused ? Walk?.Pairing : null;
    }

    // A read is reusable only after every check succeeds. Historical owners
    // can change even when the current member list and all bodies still match.
    private void FinishRead(NativeWorldRead read, TimberbornOwnedLifecycleObservation? lifecycle, bool pure)
    {
        bool audit = !pure;
#if WILDFIRE_VERIFY_PROJECTION
        audit = true;
#endif
        ValidateWorld(read, pure, audit);
        if (lifecycle is not null)
        {
            if (audit)
            {
                var liveness = new TimberbornOwnedBodyLiveness(_entities);
                lifecycle.RequireLifecycleUnchanged(ReadRetainedState, liveness.ObservePresence);
            }
            _environment.RequireSettled(read.World.Grid);
        }

        var current = read.Projection;
#if WILDFIRE_STREAM_PLANTS
        if (current.Reusable && lifecycle is not null && _guard is NativeResourceCoordinator { DispatchCapture: not null })
            _stream.Accept(current.Bodies);
        else _stream.Dispose();
#endif
        if (current.Reusable) _lastProjection = current;
    }

    private void ValidateWorld(NativeWorldRead read, bool pure, bool audit)
    {
        var environment = read.World.Environment;
        var current = read.Projection;
        read.Trace?.BeginVerification();
        if (pure) _environment.VerifyCachedTerrain(environment);
        if (audit) _environment.RequireUnchanged(environment);
        _environment.ReleaseRead(environment);
        read.Trace?.EndTerrainCheck();

        int confirmed = 0;
        if (pure)
        {
            bool unchanged = read.Match switch
            {
                ProjectionMatch.Reused => SameMembers(current),
                ProjectionMatch.Mixed => VerifyMixedCapture(current, read.Walk, out confirmed),
                _ => false
            };
            if (!unchanged) throw new InvalidOperationException("Native membership or body facts changed during material planning.");
        }
        if (audit && !AuditProjection(current))
            throw new InvalidOperationException("Full native audit failed after material planning.");
        read.Trace?.Publish(pure, read.Mixed, audit, confirmed);
    }

    private sealed record NativeProjection(TimberbornInitialWorldCapture World, NativeListSnapshot<EntityComponent> Entities,
        NativeAdmissionHistory History, List<Func<bool>> Checks, BodyCheck[] Bodies, int[] ReadOrder, bool Reusable)
    {
        internal NativeRegistryRevision CheckedRegistry { get; set; }
        private (bool[] Managed, BindingMatch[] Live)? _bindingRows;

        // The guarded capture takes this projection out of circulation until
        // both readers have joined and the plan is validated. A facts-only
        // refresh keeps the same slots. A membership rebuild gets new rows.
        internal BindingChecks BeginBindings(NativeRegistryRevision registry)
        {
            var (managed, live) = _bindingRows ??= (new bool[Bodies.Length], new BindingMatch[Bodies.Length]);
            // A native prefix can leave holes anywhere in Guid order.
            Array.Clear(managed, 0, managed.Length);
            Array.Clear(live, 0, live.Length);
            return new(managed, live, registry);
        }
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
        // Reordering a checked body can copy its cache. Replacing its facts
        // after a serial read must instead capture the newly verified owner.
        public BlockIdentity Identity { get; } = Identity;
        public CapturedNativeBody Facts { get; } = Facts;
        internal BodyCheck WithVerifiedFacts(CapturedNativeBody facts) =>
            new(Identity, facts, UnownedRemnant, MatchedAtCapture, NativeIndex);

        internal NativeComponentOwner OwnerCache { get; } = Identity.Ordinary && Facts.Candidate != BindingMatch.None
            ? NativeComponentOwner.AtAdmission(Identity.Entity, Identity.Block) : default;
        internal BindingMatch Candidate => Identity.Ordinary ? Facts.Candidate : BindingMatch.None;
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
        return check.WithVerifiedFacts(facts);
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

    private CapturedBodies CaptureBodies(FireGrid grid, IReadOnlyList<Guid> historicalIds, CheckedBodies? prefix = null)
    {
        var history = new NativeAdmissionHistory(historicalIds);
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
            if (intake is not null && !history.WasOwned(id))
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
            bool unownedRemnant = reason == TimberbornInitialCaptureExclusion.TreeLeftover && !history.WasOwned(id);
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
            if (unownedRemnant && (!body.IsHarvestedTree || !body.HasCapturedStock()))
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
        if (ReadDeathState(entity, body.Shape) != true || !_plants.ObserveTree(entity, body).Empty)
            return false;
        validate.Add(() => MatchesBody(entity, block, captured) &&
            ReadDeathState(entity, body.Shape) == true && _plants.ObserveTree(entity, body).Empty);
        return true;
    }
}
