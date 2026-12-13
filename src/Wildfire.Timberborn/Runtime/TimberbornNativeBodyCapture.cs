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

    private CapturedNativeBody CaptureBodyFacts(EntityComponent entity, BlockObject block, FireGrid grid)
    {
        // Reuse the checked role declarations only after matching the live components,
        // their exact owners, inventory references and names. Current quantities, yields,
        // construction and placement still come from this read. The enclosing capture
        // repeats validation after planning, including any reused declarations.
        if (_capturedBodies.TryGetValue(entity, out var previous) && previous.Grid == grid &&
            SameBodyInventoryReadings(entity, block, grid, previous.Body, previous.Inventories))
        {
            _reusedBodyCaptures++;
            return previous;
        }
        var inventories = TimberbornNativeInventoryRoles.Capture(entity);
        var body = BuildBodyFacts(entity, block, grid, inventories);
        var captured = new CapturedNativeBody(grid, body, inventories,
            new(body.EntityId, inventories.Select(inventory => inventory.Declaration)));
        _freshBodyCaptures++;
        _capturedBodies.Remove(entity);
        _capturedBodies.Add(entity, captured);
        return captured;
    }

    private sealed record CapturedNativeBody(FireGrid Grid, TimberbornInitialMaterialBody Body,
        IReadOnlyList<TimberbornDeclaredInventory> Inventories, TimberbornBodyInventoryDeclarations Declarations);
}
