using System.Runtime.CompilerServices;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Wildfire.Core;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    private readonly ConditionalWeakTable<EntityComponent, CapturedNativeBody> _capturedBodies = new();
    private int _reusedBodyCaptures;
    private int _freshBodyCaptures;

    private TimberbornInitialMaterialBody CaptureBodyFacts(EntityComponent entity, BlockObject block, FireGrid grid,
        IReadOnlyList<TimberbornDeclaredInventory> declared)
    {
        // This caches only an immutable value, never permission to skip a native read.
        // Every definition, quantity, footprint and exact inventory binding is checked
        // anew. The enclosing world scope still performs its final full revalidation.
        if (_capturedBodies.TryGetValue(entity, out var previous) && previous.Grid == grid &&
            SameInventories(previous.Inventories, declared) &&
            SameBodyInventoryReadings(entity, block, grid, previous.Body, declared))
        {
            _reusedBodyCaptures++;
            return previous.Body;
        }
        var body = BuildBodyFacts(entity, block, grid, declared);
        _freshBodyCaptures++;
        _capturedBodies.Remove(entity);
        _capturedBodies.Add(entity, new(grid, body, declared));
        return body;
    }

    private sealed record CapturedNativeBody(FireGrid Grid, TimberbornInitialMaterialBody Body,
        IReadOnlyList<TimberbornDeclaredInventory> Inventories);
}
