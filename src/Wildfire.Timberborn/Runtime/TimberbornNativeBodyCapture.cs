using System.Runtime.CompilerServices;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private readonly ConditionalWeakTable<EntityComponent, CapturedNativeBody> _capturedBodies = new();

    private CapturedNativeBody CaptureBodyFacts(EntityComponent entity, BlockObject block, FireGrid grid) =>
        CaptureBodyFacts(entity, block, grid, out _);

    private CapturedNativeBody CaptureBodyFacts(EntityComponent entity, BlockObject block, FireGrid grid, out bool matched, string? observedName = null)
    {
        // Reuse the checked role declarations only after matching the live components,
        // their exact owners, inventory references and names. Current quantities, yields,
        // construction and placement still come from this read. A match here
        // covers this body only for the current synchronous planning scope.
        if (_capturedBodies.TryGetValue(entity, out var previous) && previous.Geometry.Grid == grid &&
            MatchesBody(entity, block, previous, observedName))
        {
            matched = true;
            return previous;
        }
        var geometry = new NativeFootprintKey(block.Blocks, block.Placement, grid);
        var footprint = previous is not null && previous.Geometry.Matches(geometry.Blocks, geometry.Placement, grid)
            ? previous.Body.Footprint : geometry.Project();
        var components = NativeListSnapshot<object>.Revision(entity.AllComponents);
        var inventories = TimberbornNativeInventoryRoles.Capture(entity);
        var body = BuildBodyFacts(entity, observedName ?? block.Name, footprint, inventories);
        if (previous is not null) body.ReuseStockMaterial(previous.Body);
        var captured = new CapturedNativeBody(geometry, body, components, inventories,
            new(body.EntityId, inventories.Select(inventory => inventory.Declaration)),
            PlantBindings.Observe(entity, body, inventories),
            SimpleBodyBindings.Observe(entity, body, inventories));
        matched = false;
        _capturedBodies.Remove(entity);
        _capturedBodies.Add(entity, captured);
        return captured;
    }

    private bool MatchesBody(EntityComponent entity, BlockObject block, CapturedNativeBody captured, string? observedName = null)
    {
        // BaseComponent.Name crosses into Unity and creates a managed string.
        // Classification in this same read may already have retrieved it.
        if (entity.EntityId != captured.Body.EntityId || (observedName ?? block.Name) != captured.Body.SpecId)
            return false;
        // Immutable Blocks + placement + grid are the footprint cache key. Keep that key
        // with the result so every recheck can verify it without enumerating the slots.
        if (!captured.Geometry.MatchesPlacement(block.Blocks, block.Placement))
            return false;
#if WILDFIRE_VERIFY_PROJECTION
        if (!captured.Body.Footprint.SequenceEqual(TimberbornNativeMaterialFootprint.Project(
                block.Blocks, block.Placement, captured.Geometry.Grid)))
            throw new InvalidOperationException("Retained footprint differs from the current block projection.");
#endif
        bool matches;
        if (captured.Plant is { } plant) matches = plant.Matches(entity, captured);
        // A missed two-inventory check needs full serial role discovery.
        else if (captured.Simple is { Store: null } simple) matches = simple.Matches(entity, captured);
        else return SameBodyInventoryReadings(entity, captured) && MatchesTreeHeight(entity, captured);
#if WILDFIRE_VERIFY_PROJECTION
        if (matches && !SameBodyInventoryReadings(entity, captured))
            throw new InvalidOperationException("Body binding differs from full native inventory discovery.");
#endif
        return matches && MatchesTreeHeight(entity, captured);
    }

    private static bool MatchesTreeHeight(EntityComponent entity, CapturedNativeBody captured)
    {
        var body = captured.Body;
        if (body.Shape != TimberbornInitialBodyShape.Tree || body.IsHarvestedTree) return true;
        var growth = captured.Plant is { } plant ? plant.Growth?.GrowthProgress : ReadInitialGrowth(entity, body.Shape);
        return body.MatchesFuelHeight(growth);
    }

    private sealed record CapturedNativeBody(NativeFootprintKey Geometry,
        TimberbornInitialMaterialBody Body, NativeListSnapshot<object>.Stamp Components,
        IReadOnlyList<TimberbornDeclaredInventory> Inventories, TimberbornBodyInventoryDeclarations Declarations,
        PlantBindings? Plant, SimpleBodyBindings? Simple)
    {
        // The live and managed readers need only Blocks and Placement respectively.
        public readonly NativeFootprintKey Geometry = Geometry;
        internal BindingMatch Candidate { get; } = SelectBinding(Body, Plant, Simple);
    }
}
