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
        // Most observed trees still have their wood. Reject that ordinary state before
        // inspecting the complete remnant topology and death-time yield policy.
        if (body.Shape != TimberbornInitialBodyShape.Tree ||
            !entity.TryGetComponent<Cuttable>(out var cuttable) || !cuttable.CanShowLeftoverModel ||
            cuttable.Yielder is null || !cuttable.Yielder.IsYieldRemoved ||
            !TimberbornRetainedTreeMaterialEvidence.Observe(entity, body) ||
            !entity.TryGetComponent<GoodStack>(out var stack) ||
            !ReferenceEquals(stack.GetComponent<EntityComponent>(), entity)) return false;
        var inventory = stack.Inventory;
        return inventory is not null && ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity);
    }
}
