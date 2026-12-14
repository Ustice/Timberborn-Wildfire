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
    private readonly HashSet<Guid> _historicalOwners = new();
    internal void TrackTerrain(bool enabled) => _environment.TrackTerrain(enabled);

    private NativeWorldRead ReadWorldDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds, bool observeLifecycle)
    {
        long started = Stopwatch.GetTimestamp();
        var environment = _environment.Capture(grid);
        long environmentAt = Stopwatch.GetTimestamp();
        _reusedBodyCaptures = 0;
        _freshBodyCaptures = 0;
        var projection = _lastProjection;
        bool established = projection is not null && projection.World.Grid == grid;
        // Never retain an unverified read after a failed capture. A miss before planning is a
        // normal world change. A miss during planning must abort this dispatch.
        _lastProjection = null;
        int refreshed = 0;
        var prefix = projection is not null && established && _guard is NativeResourceCoordinator { DispatchCapture: not null }
            ? new CheckedBodies(projection, observeLifecycle) : null;
        // ReadOnlyCollection<Guid>.Contains over the array-backed history can box
        // every candidate on Mono. Refill one typed index for this guarded read.
        _historicalOwners.Clear();
        for (int i = 0; i < historicalIds.Count; i++) _historicalOwners.Add(historicalIds[i]);
        projection = projection is not null && projection.World.Grid == grid && projection.History.Matches(_historicalOwners)
            ? ValidateProjection(projection, allowRefresh: true, out refreshed, prefix) : null;
        bool reused = projection is not null;
        if (!reused) _reusedBodyCaptures = _freshBodyCaptures = refreshed = 0;
        var current = projection ?? CaptureProjection(environment, prefix);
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
        if ((reused || retained > 0) && !world.SameReadings(CaptureProjection(environment).World))
            throw new InvalidOperationException("Reused native projection differs from a full capture.");
#endif
        return new(world, () => Finish(false), reused || mixed ? () => Finish(true) : null,
            current.Bodies, mixed, reused ? prefix?.PlantStates : null);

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
            if (pure && !(mixed ? VerifyMixedCapture(current) : SameMembers(current)))
                throw new InvalidOperationException("Native membership or body facts changed during material planning.");
            if (audit && ValidateProjection(current, allowRefresh: false, out _) is null)
                throw new InvalidOperationException("Full native audit failed after material planning.");
            if (current.Reusable) _lastProjection = current;
            double ms = 1000d / Stopwatch.Frequency;
            LastCaptureProfile = FormattableString.Invariant($"native_projection_reused={reused} native_pure_plan={pure} native_mixed_plan={pure && mixed} native_full_audit={audit} native_projection_compared={compared} native_terrain_columns_read={_environment.TerrainColumnsRead} native_soil_geometry_reused={_environment.ReusedSoilGeometry} native_water_geometry_reused={_environment.ReusedWaterGeometry} native_environment_ms={(environmentAt - started) * ms:F3} native_bodies_ms={(bodiesAt - environmentAt) * ms:F3} native_bodies_reused={reusedBodies} native_bodies_built={freshBodies} native_refreshed_bodies={refreshed} native_checked_prefix={retained} native_paired_plants={(reused ? prefix?.PairedPlants ?? 0 : 0)} native_environment_verify_ms={(environmentVerifiedAt - verificationStarted) * ms:F3} native_bodies_verify_ms={(Stopwatch.GetTimestamp() - environmentVerifiedAt) * ms:F3}");
        }
    }

    private sealed record NativeWorldRead(TimberbornInitialWorldCapture World, Action ValidateUnchanged, Action? FinishMatched,
        BodyCheck[] Bodies, bool Mixed, TimberbornRetainedBodyObservation?[]? PlantStates);

    private sealed record NativeProjection(TimberbornInitialWorldCapture World, EntityComponent[] Entities,
        NativeAdmissionHistory History, List<Func<bool>> Checks, BodyCheck[] Bodies, int[] ReadOrder, bool Reusable);

    // Keep the identity proof inline on each material owner. Only the exceptional
    // entries outside Bodies need a separate validation callback.
    private readonly record struct BlockIdentity(EntityComponent Entity, BlockObject Block, Guid Id,
        TimberbornInitialCaptureExclusion? Reason, NaturalWaterIntakeSpec? Intake)
    {
        // Intake specs are records. An equal replacement is a different binding.
        internal bool SameBinding(BlockIdentity other) =>
            Id == other.Id && Reason == other.Reason && ReferenceEquals(Entity, other.Entity) &&
            ReferenceEquals(Block, other.Block) && ReferenceEquals(Intake, other.Intake);

        internal bool Matches(EntityRegistry registry) => Matches(registry, out _);

        internal bool Matches(EntityRegistry registry, out string? specId)
        {
            specId = null;
            return ReferenceEquals(registry.GetEntity(Id), Entity) && Entity.EntityId == Id &&
                Entity.TryGetComponent<BlockObject>(out var current) && ReferenceEquals(current, Block) &&
                ReferenceEquals(Block.GetComponent<EntityComponent>(), Entity) &&
                Exclusion(Entity, Block, out specId) == Reason &&
                ReferenceEquals(Entity.GetComponent<NaturalWaterIntakeSpec>(), Intake);
        }
    }

    private sealed record BodyCheck(BlockIdentity Identity, CapturedNativeBody Facts, bool UnownedRemnant, bool MatchedAtCapture, int NativeIndex)
    {
        internal EntityComponent Entity => Identity.Entity;
        internal BlockObject Block => Identity.Block;
        internal TimberbornInitialCaptureExclusion? Reason => Identity.Reason;
    }

    private bool VerifyMixedCapture(NativeProjection current)
    {
        if (!SameMembers(current)) return false;
        foreach (var check in current.Checks)
            if (!check()) return false;
        foreach (var body in current.Bodies)
            if (!body.Identity.Matches(_entities) || !body.MatchedAtCapture && !MatchesBody(body.Entity, body.Block, body.Facts))
                return false;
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
        internal int Retained { get; private set; }
        internal int PairedPlants { get; private set; }

        // These readings belong only to a complete, verified walk of the
        // prior layout. Any fallback uses its own newly established ordering.
        internal TimberbornRetainedBodyObservation?[]? PlantStates { get; }

        internal CheckedBodies(NativeProjection projection, bool observeLifecycle)
        {
            _order = projection.ReadOrder;
            // RefreshBodies retains the original, checked role objects even
            // when a new capture contains equal declarations.
            _declarations = projection.World.InventoryDeclarations!;
            _bodies = projection.Bodies;
            if (observeLifecycle) PlantStates = new TimberbornRetainedBodyObservation?[_bodies.Length];
        }

        internal void Record(BodyCheck[]? refreshed)
        {
            if (refreshed is not null) _bodies = refreshed;
            int index = _order[_count++];
            if (PlantStates is null) return;
            var check = _bodies[index];
            var facts = check.Facts;
            if (facts.Plant is not { } plant) return;
            PlantStates[index] = plant.ReadState(check.Entity, facts.Body, _declarations.Bodies[index], check.Reason);
            PairedPlants++;
        }

        internal void Discard() => _count = 0;

        internal BodyCheck? At(int index, BlockIdentity identity)
        {
            if (index >= _count) return null;
            var prior = _bodies[_order[index]];
            if (!prior.Identity.SameBinding(identity)) return null;
            Retained++;
            return prior.MatchedAtCapture ? prior : prior with { MatchedAtCapture = true };
        }
    }

    // Before planning a delivery or growth change can replace just the affected readings.
    // During planning any change, including another delivery, must invalidate the plan.
    private NativeProjection? ValidateProjection(NativeProjection projection, bool allowRefresh, out int refreshed, CheckedBodies? prefix = null)
    {
        refreshed = 0;
        if (!SameMembers(projection)) return null;
        foreach (var check in projection.Checks)
            if (!check()) return null;

        BodyCheck[]? checks = null;
        List<TimberbornInitialWorldCapture.BodyRefresh>? changes = null;
        // Walk related native objects together. Refreshes still address the
        // canonical Guid ordering used by the world and its declarations.
        foreach (int i in projection.ReadOrder)
        {
            var check = projection.Bodies[i];
            if (!check.Identity.Matches(_entities, out var specId)) return null;
            var prior = check.Facts;
            var block = check.Block;
            if (MatchesBody(check.Entity, block, prior, specId))
            {
                prefix?.Record(null);
                continue;
            }
            if (!allowRefresh || check.UnownedRemnant || prior.Body.IsHarvestedTree ||
                !ReferenceEquals(block.Blocks, prior.Blocks) || !block.Placement.Equals(prior.Placement)) return null;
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
        if (changes is null) return projection;
        if (changes.Count > 1) changes.Sort(static (a, b) => a.Index.CompareTo(b.Index));
        var world = projection.World.RefreshBodies(changes);
        if (world is null) return null;
        refreshed = changes.Count;
        return projection with { World = world, Bodies = checks! };
    }

    private bool SameMembers(NativeProjection projection)
    {
        var native = _entities.Entities;
        if (native.Count != projection.Entities.Length) return false;
        for (int i = 0; i < native.Count; i++)
            if (!ReferenceEquals(native[i], projection.Entities[i])) return false;
        return true;
    }

    private NativeProjection CaptureProjection(TimberbornInitialEnvironmentCapture environment, CheckedBodies? prefix = null)
    {
        var history = new NativeAdmissionHistory();
        var grid = environment.Grid;
        var entities = _entities.Entities.ToArray();
        _footprints.RetainEntities(entities.Select(entity => entity.EntityId));
        var excluded = new List<TimberbornInitialExcludedEntity>();
        var waterSources = new List<TimberbornInitialWaterSource>();
        var validate = new List<Func<bool>>();
        var checks = new List<BodyCheck>(entities.Length);
        bool reusable = true;
        foreach (var entity in entities)
        {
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
            if (intake is not null && !history.WasOwned(id, _historicalOwners))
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
                    _footprints.Project(id, waterBlocks, waterPlacement, grid));
                waterSources.Add(source);
                var water = identity;
                validate.Add(() => water.Matches(_entities) && water.Block.Name == source.SpecId &&
                    water.Block.Placement.Equals(waterPlacement) && ReferenceEquals(water.Block.Blocks, waterBlocks));
                continue;
            }
            bool unownedRemnant = reason == TimberbornInitialCaptureExclusion.TreeLeftover && !history.WasOwned(id, _historicalOwners);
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
            if (!unownedRemnant && prefix?.At(checks.Count, identity) is { } verified)
            {
                checks.Add(verified);
                _reusedBodyCaptures++;
                continue;
            }
            var captured = CaptureBodyFacts(entity, block, grid, out bool matched, specId);
            var body = captured.Body;
            if (unownedRemnant && (!body.IsHarvestedTree || !body.Inventories.Any(inventory => inventory.Stock.Count != 0)))
                throw new InvalidOperationException("Unowned harvested stock changed during native admission.");
            checks.Add(new(identity, captured, unownedRemnant, matched, checks.Count));
        }
        checks.Sort(static (a, b) => a.Facts.Body.EntityId.CompareTo(b.Facts.Body.EntityId));
        var world = new TimberbornInitialWorldCapture(grid, checks.Select(check => check.Facts.Body),
            excluded, waterSources, environment, new(checks.Select(check => check.Facts.Declarations)));
        var readOrder = new int[checks.Count];
        for (int i = 0; i < checks.Count; i++) readOrder[checks[i].NativeIndex] = i;
        return new(world, entities, history, validate, checks.ToArray(), readOrder, reusable);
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
