using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // Keep validation in native order. A resident needs only a fresh
    // block lookup, so store the reference without a per-resident closure.
    private sealed class OtherEntityChecks
    {
        private readonly List<(EntityComponent? NonBlock, Func<bool>? CheckBlock)> _entries = new();

        internal void RequireNonBlock(EntityComponent entity) => _entries.Add((entity, null));
        internal void RequireBlock(Func<bool> check) => _entries.Add((null, check));

        internal bool Matches()
        {
            foreach (var (nonBlock, checkBlock) in _entries)
            {
                if (checkBlock is not null)
                {
                    if (!checkBlock()) return false;
                }
                else if (nonBlock is null || nonBlock.TryGetComponent<BlockObject>(out _)) return false;
            }
            return true;
        }
    }

    // Membership changes take the same settled window as a matched walk.
    // Read the entities on the game thread while the field reader finishes.
    // Only after joining it can we assemble a world with this tick's fields.
    private sealed record CapturedBodies(NativeListSnapshot<EntityComponent> Membership, NativeAdmissionHistory History,
        List<TimberbornInitialExcludedEntity> Excluded, List<TimberbornInitialWaterSource> WaterSources,
        OtherEntityChecks OtherEntities, BodyCheck[] Ordered, NativeBodyOrder Order, int MatchedCount, bool Reusable) : BodyRead
    {
        internal override NativeProjection Project(TimberbornInitialEnvironmentCapture environment)
        {
            var world = TimberbornInitialWorldCapture.FromOrdered(Ordered, static check => check.Facts.Body,
                static check => check.Facts.Declarations, Excluded, WaterSources, environment);
#if WILDFIRE_VERIFY_PROJECTION
            var independent = new TimberbornInitialWorldCapture(environment.Grid, Ordered.Select(check => check.Facts.Body),
                Excluded, WaterSources, environment, new(Ordered.Select(check => check.Facts.Declarations)));
            if (!world.SameReadings(independent))
                throw new InvalidOperationException("Ordered native projection differs from independent capture.");
#endif
            return new(world, Membership, History, OtherEntities, Ordered, Order, Reusable);
        }
    }

    private List<BodyCheck>? _availableChecks;

    private CapturedBodies CaptureBodies(FireGrid grid, IReadOnlyList<Guid> historicalIds, CheckedBodies? prefix = null)
    {
        // Only the native-order list is scratch. Sorting and rebuilding both
        // publish independent arrays that can outlive this capture.
        var checks = _availableChecks ?? new List<BodyCheck>(_entities.Entities.Count);
        _availableChecks = null;
        try
        {
            return AdmitBodies(grid, new NativeAdmissionHistory(historicalIds), prefix, checks);
        }
        finally
        {
            checks.Clear();
            _availableChecks = checks;
        }
    }

    private CapturedBodies AdmitBodies(FireGrid grid, NativeAdmissionHistory history, CheckedBodies? prefix,
        List<BodyCheck> checks)
    {
        var membership = new NativeListSnapshot<EntityComponent>(_entities.Entities);
        var excluded = new List<TimberbornInitialExcludedEntity>();
        var waterSources = new List<TimberbornInitialWaterSource>();
        var validate = new OtherEntityChecks();
        bool reusable = true;
        foreach (var entity in membership.Items)
        {
            if (prefix?.CheckForRebuild(checks.Count, entity, history) is { } verified)
            {
                checks.Add(verified);
                continue;
            }
            if (!entity.TryGetComponent<BlockObject>(out var block))
            {
                validate.RequireNonBlock(entity);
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
                validate.RequireBlock(() => intakeIdentity.Matches(_entities));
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
                validate.RequireBlock(() => water.Matches(_entities, out var currentName) && currentName == source.SpecId &&
                    water.Block.Placement.Equals(waterPlacement) && ReferenceEquals(water.Block.Blocks, waterBlocks));
                continue;
            }
            // Retain the reading used to decide admission. An unowned stump
            // with stock still needs an independent check before becoming fuel.
            var unowned = reason == TimberbornInitialCaptureExclusion.TreeLeftover && !history.WasOwned(id)
                ? CaptureBodyFacts(entity, block, grid) : null;
            if (reason is { } omission && (omission != TimberbornInitialCaptureExclusion.TreeLeftover ||
                unowned is not null && !HasHarvestStock(unowned.Body)))
            {
                var excludedName = specId ?? block.Name;
                var omitted = identity;
                var empty = unowned is not null && TimberbornPlantEvidence.HasEmptyHarvestStack(entity, unowned.Body)
                    ? unowned : null;
                if (unowned is not null && empty is null) reusable = false;
                validate.RequireBlock(() => MatchesExclusion(omitted, excludedName, empty));
                var classified = empty is null ? omission : TimberbornInitialCaptureExclusion.EmptyTreeRemnant;
                excluded.Add(new(id, excludedName, classified));
                continue;
            }
            var captured = CaptureBodyFacts(entity, block, grid, out bool matched, specId);
            if (unowned is not null && !HasHarvestStock(captured.Body))
                throw new InvalidOperationException("Unowned harvested stock changed during native admission.");
            checks.Add(new(identity, captured, unowned is not null, matched));
        }
        var (ordered, order) = prefix is null
            ? NativeBodyOrder.Sort(checks, BodyCheck.CompareId)
            : prefix.OrderBodies(checks);
        int matchedCount = 0;
        foreach (var check in ordered)
            if (check.MatchedAtCapture) matchedCount++;
        return new(membership, history, excluded, waterSources, validate, ordered, order, matchedCount, reusable);
    }

    private static bool HasHarvestStock(TimberbornInitialMaterialBody body) =>
        body.IsHarvestedTree && body.HasCapturedStock();

    private bool MatchesExclusion(BlockIdentity identity, string name, CapturedNativeBody? remnant)
    {
        if (!identity.Matches(_entities, out var current) || (current ?? identity.Block.Name) != name) return false;
        if (remnant is null) return true;
        // MatchesBody checks this walk's harvested status as well as placement
        // and materials. Only the native empty-stack check remains.
        return MatchesBody(identity.Entity, identity.Block, remnant, name) &&
            TimberbornPlantEvidence.HasEmptyHarvestStack(identity.Entity, remnant.Body);
    }
}
