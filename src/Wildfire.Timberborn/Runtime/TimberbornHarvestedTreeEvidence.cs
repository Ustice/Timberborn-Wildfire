using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.GoodStackSystem;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Exact native post-cut composition. Empty-remnant admission additionally requires that all ground stock is gone.</summary>
internal static class TimberbornHarvestedTreeEvidence
{
    internal static bool ObserveEmpty(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        if (!ObserveHarvest(entity, body)) return false;
        var inventory = entity.GetComponent<GoodStack>().Inventory;
        return inventory.IsEmpty && !body.Inventories.Any(value => value.Stock.Count != 0);
    }

    internal static bool ObserveHarvest(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        if (!TimberbornRetainedTreeMaterialEvidence.Observe(entity, body) ||
            !entity.TryGetComponent<Cuttable>(out var cuttable) || !cuttable.CanShowLeftoverModel ||
            !cuttable.Yielder.IsYieldRemoved || !entity.TryGetComponent<GoodStack>(out var stack) ||
            !ReferenceEquals(stack.GetComponent<EntityComponent>(), entity)) return false;
        var inventory = stack.Inventory;
        return inventory is not null && ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity);
    }
}
