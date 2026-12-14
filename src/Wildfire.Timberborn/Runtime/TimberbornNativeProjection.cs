using System.Diagnostics;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private NativeProjection? _lastProjection;
    internal void TrackTerrain(bool enabled) => _environment.TrackTerrain(enabled);

    private NativeWorldRead ReadWorldDuringScope(FireGrid grid, IReadOnlyList<Guid> historicalIds)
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
        projection = projection is not null && projection.World.Grid == grid && projection.History.SequenceEqual(historicalIds)
            ? ValidateProjection(projection, allowRefresh: true, out refreshed) : null;
        bool reused = projection is not null;
        if (!reused) _reusedBodyCaptures = _freshBodyCaptures = refreshed = 0;
        var current = projection ?? CaptureProjection(environment, historicalIds);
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
        if (reused && !world.SameReadings(CaptureProjection(environment, historicalIds).World))
            throw new InvalidOperationException("Reused native projection differs from a full capture.");
#endif
        return new(world, () => Finish(false), reused || mixed ? () => Finish(true) : null,
            current.Bodies, mixed);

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
            LastCaptureProfile = FormattableString.Invariant($"native_projection_reused={reused} native_pure_plan={pure} native_mixed_plan={pure && mixed} native_full_audit={audit} native_projection_compared={compared} native_terrain_columns_read={_environment.TerrainColumnsRead} native_environment_ms={(environmentAt - started) * ms:F3} native_bodies_ms={(bodiesAt - environmentAt) * ms:F3} native_bodies_reused={reusedBodies} native_bodies_built={freshBodies} native_refreshed_bodies={refreshed} native_environment_verify_ms={(environmentVerifiedAt - verificationStarted) * ms:F3} native_bodies_verify_ms={(Stopwatch.GetTimestamp() - environmentVerifiedAt) * ms:F3}");
        }
    }

    private sealed record NativeWorldRead(TimberbornInitialWorldCapture World, Action ValidateUnchanged, Action? FinishMatched,
        BodyCheck[] Bodies, bool Mixed);

    private sealed record NativeProjection(TimberbornInitialWorldCapture World, EntityComponent[] Entities,
        Guid[] History, List<Func<bool>> Checks, BodyCheck[] Bodies, bool Reusable);

    private sealed record BodyCheck(EntityComponent Entity, BlockObject Block, Func<bool> SameBlock,
        CapturedNativeBody Facts, bool UnownedRemnant, bool MatchedAtCapture, TimberbornInitialCaptureExclusion? Reason);

    private bool VerifyMixedCapture(NativeProjection current)
    {
        if (!SameMembers(current)) return false;
        foreach (var check in current.Checks)
            if (!check()) return false;
        foreach (var body in current.Bodies)
            if (!body.SameBlock() || !body.MatchedAtCapture && !MatchesBody(body.Entity, body.Block, body.Facts))
                return false;
        return SameMembers(current);
    }

    // Before planning a delivery or growth change can replace just the affected readings.
    // During planning any change, including another delivery, must invalidate the plan.
    private NativeProjection? ValidateProjection(NativeProjection projection, bool allowRefresh, out int refreshed)
    {
        refreshed = 0;
        if (!SameMembers(projection)) return null;
        foreach (var check in projection.Checks)
            if (!check()) return null;

        BodyCheck[]? checks = null;
        List<TimberbornInitialWorldCapture.BodyRefresh>? changes = null;
        for (int i = 0; i < projection.Bodies.Length; i++)
        {
            var check = projection.Bodies[i];
            if (!check.SameBlock()) return null;
            var prior = check.Facts;
            var block = check.Block;
            if (MatchesBody(check.Entity, block, prior)) continue;
            if (!allowRefresh || check.UnownedRemnant || prior.Body.IsHarvestedTree ||
                !ReferenceEquals(block.Blocks, prior.Blocks) || !block.Placement.Equals(prior.Placement)) return null;
            var facts = CaptureBodyFacts(check.Entity, block, projection.World.Grid);
            if (!check.SameBlock() || !MatchesBody(check.Entity, block, facts)) return null;
            (checks ??= (BodyCheck[])projection.Bodies.Clone())[i] = check with { Facts = facts };
            (changes ??= new()).Add(new(i, facts.Body, facts.Declarations));
        }
        if (!SameMembers(projection)) return null;
        if (changes is null) return projection;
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

    private NativeProjection CaptureProjection(TimberbornInitialEnvironmentCapture environment, IReadOnlyList<Guid> historicalIds)
    {
        var grid = environment.Grid;
        var entities = _entities.Entities.ToArray();
        _footprints.RetainEntities(entities.Select(entity => entity.EntityId));
        var bodies = new List<TimberbornInitialMaterialBody>();
        var excluded = new List<TimberbornInitialExcludedEntity>();
        var declarations = new List<TimberbornBodyInventoryDeclarations>();
        var waterSources = new List<TimberbornInitialWaterSource>();
        var validate = new List<Func<bool>>();
        var checks = new List<BodyCheck>(entities.Length);
        bool reusable = true;
        foreach (var entity in entities)
        {
            if (!entity.TryGetComponent<BlockObject>(out var block))
            {
                validate.Add(() => !entity.TryGetComponent<BlockObject>(out _));
                continue;
            }
            var id = entity.EntityId;
            if (id == Guid.Empty) throw new InvalidOperationException("Native material has no settled Guid.");
            if (!ReferenceEquals(block.GetComponent<EntityComponent>(), entity))
                throw new InvalidOperationException("Native block references another entity.");
            var reason = Exclusion(entity, block);
            bool SameBlock() => ReferenceEquals(_entities.GetEntity(id), entity) && entity.EntityId == id &&
                entity.TryGetComponent<BlockObject>(out var currentBlock) && ReferenceEquals(currentBlock, block) &&
                ReferenceEquals(block.GetComponent<EntityComponent>(), entity) && Exclusion(entity, block) == reason;

            // A Fire Bell intake is a native credit ledger at the water cell. Giving
            // it a passive footprint turns the water into a wall before anyone pours.
            // Older saves still need their exact previously admitted material owners.
            if (entity.GetComponent<NaturalWaterIntakeSpec>() is { } intake && !historicalIds.Contains(id))
            {
                validate.Add(() => SameBlock() && ReferenceEquals(entity.GetComponent<NaturalWaterIntakeSpec>(), intake));
                continue;
            }

            if (reason == TimberbornInitialCaptureExclusion.EnvironmentalWaterSource)
            {
                var waterPlacement = block.Placement;
                var waterBlocks = block.Blocks;
                var source = new TimberbornInitialWaterSource(id, block.Name, TimberbornEntityComponentCells.IsBadwaterSourceName(block.Name),
                    _footprints.Project(id, waterBlocks, waterPlacement, grid));
                waterSources.Add(source);
                validate.Add(() => SameBlock() && block.Name == source.SpecId &&
                    block.Placement.Equals(waterPlacement) && ReferenceEquals(block.Blocks, waterBlocks));
                continue;
            }
            bool unownedRemnant = reason == TimberbornInitialCaptureExclusion.TreeLeftover && !historicalIds.Contains(id);
            if (reason is { } omission && (omission != TimberbornInitialCaptureExclusion.TreeLeftover ||
                unownedRemnant && !HasUnownedHarvestStock(entity, block, grid)))
            {
                var excludedName = block.Name;
                var classified = omission;
                validate.Add(() => SameBlock() && block.Name == excludedName);
                if (unownedRemnant)
                {
                    if (CaptureEmptyRemnant(entity, block, grid, validate))
                        classified = TimberbornInitialCaptureExclusion.EmptyTreeRemnant;
                    else reusable = false; // Must repeat the full stock admission check next time.
                }
                excluded.Add(new(id, excludedName, classified));
                continue;
            }
            var captured = CaptureBodyFacts(entity, block, grid, out bool matched);
            var body = captured.Body;
            if (unownedRemnant && (!body.IsHarvestedTree || !body.Inventories.Any(inventory => inventory.Stock.Count != 0)))
                throw new InvalidOperationException("Unowned harvested stock changed during native admission.");
            bodies.Add(body);
            declarations.Add(captured.Declarations);
            checks.Add(new(entity, block, SameBlock, captured, unownedRemnant, matched, reason));
        }
        var world = new TimberbornInitialWorldCapture(grid, bodies, excluded, waterSources, environment, new(declarations));
        return new(world, entities, historicalIds.ToArray(), validate,
            checks.OrderBy(check => check.Facts.Body.EntityId).ToArray(), reusable);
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
