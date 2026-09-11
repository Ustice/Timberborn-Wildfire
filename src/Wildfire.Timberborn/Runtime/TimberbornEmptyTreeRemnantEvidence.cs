using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.GoodStackSystem;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Native wood and its post-cut ground stack are both gone. Disabled harvesting alone is insufficient.</summary>
internal static class TimberbornEmptyTreeRemnantEvidence
{
    internal static bool Observe(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        if (!TimberbornRetainedTreeMaterialEvidence.Observe(entity, body) ||
            !entity.TryGetComponent<Cuttable>(out var cuttable) || !cuttable.CanShowLeftoverModel ||
            !cuttable.Yielder.IsYieldRemoved || !entity.TryGetComponent<GoodStack>(out var stack) ||
            !ReferenceEquals(stack.GetComponent<EntityComponent>(), entity)) return false;
        var inventory = stack.Inventory;
        return inventory is not null && ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity) &&
            inventory.IsEmpty && !body.Inventories.Any(value => value.Stock.Count != 0);
    }
}
