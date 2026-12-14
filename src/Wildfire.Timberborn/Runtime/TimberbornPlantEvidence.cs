using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Fields;
using Timberborn.Forestry;
using Timberborn.GoodStackSystem;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Native plant composition at the current read. Never grants fresh material.</summary>
internal sealed class TimberbornPlantEvidence
{
    private readonly List<Yielder> _yielders = new();

    internal bool SupportsTree(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        if (body.Shape != TimberbornInitialBodyShape.Tree ||
            !entity.TryGetComponent<TreeComponent>(out var tree) ||
            !entity.TryGetComponent<Cuttable>(out var cuttable) || cuttable.RemoveOnCut)
            return false;
        // Specs and their runtime decorators are both in the full native component list. Missing a
        // decorator alone cannot disguise a configured death-time yield removal policy.
        if (TimberbornNativeYieldRemovalPolicy.HasDeathRemoval(entity))
            return false;
        var yielder = cuttable.Yielder;
        if (yielder is null || !ReferenceEquals(cuttable.YielderSpec, yielder.YielderSpec) ||
            !ReferenceEquals(tree.GetComponent<EntityComponent>(), entity) ||
            !ReferenceEquals(cuttable.GetComponent<EntityComponent>(), entity) ||
            !ReferenceEquals(yielder.GetComponent<EntityComponent>(), entity))
            return false;
        return MatchesYield(entity, body, yielder);
    }

    internal bool SupportsCrop(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        if (body.Shape != TimberbornInitialBodyShape.Crop || !body.BodyProfile.Known ||
            !entity.TryGetComponent<Crop>(out var crop) ||
            !entity.TryGetComponent<Cuttable>(out var cuttable) || !cuttable.RemoveOnCut)
            return false;
        if (TimberbornNativeYieldRemovalPolicy.HasDeathRemoval(entity))
            return false;
        var yielder = cuttable.Yielder;
        if (yielder is null || !ReferenceEquals(crop.Yielder, yielder) ||
            !ReferenceEquals(cuttable.YielderSpec, yielder.YielderSpec) ||
            !ReferenceEquals(crop.GetComponent<EntityComponent>(), entity) ||
            !ReferenceEquals(cuttable.GetComponent<EntityComponent>(), entity) ||
            !ReferenceEquals(yielder.GetComponent<EntityComponent>(), entity))
            return false;
        return MatchesYield(entity, body, yielder);
    }

    private bool MatchesYield(EntityComponent entity, TimberbornInitialMaterialBody body, Yielder yielder)
    {
        var captured = SingleCuttable(body.Yields, body.Shape == TimberbornInitialBodyShape.Crop);
        if (captured is null || captured.ComponentName != yielder.ComponentName ||
            captured.DeclaredGoodId != yielder.YielderSpec.Yield.Id ||
            captured.DeclaredAmount != yielder.YielderSpec.Yield.Amount) return false;

        // Native GetComponents appends. Verify the exact named component and
        // discard references on every exit, including a failed native read.
        try
        {
            entity.GetComponents(_yielders);
            bool found = false;
            foreach (var value in _yielders)
            {
                if (value.ComponentName != yielder.ComponentName) continue;
                if (found || !ReferenceEquals(value, yielder)) return false;
                found = true;
            }
            return found;
        }
        finally { _yielders.Clear(); }
    }

    internal static TimberbornNamedYieldMaterial? SingleCuttable(
        IReadOnlyList<TimberbornNamedYieldMaterial> yields, bool crop)
    {
        if (crop && yields.Count != 1) return null;
        TimberbornNamedYieldMaterial? cuttable = null;
        for (int i = 0; i < yields.Count; i++)
        {
            var value = yields[i];
            if (value.Role != TimberbornCapturedYieldRole.Cuttable) continue;
            if (cuttable is not null || value.RemoveOnCut != crop) return null;
            cuttable = value;
        }
        return cuttable;
    }

    internal bool ObserveEmpty(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        if (!ObserveHarvest(entity, body)) return false;
        var inventory = entity.GetComponent<GoodStack>().Inventory;
        return inventory.IsEmpty && !body.Inventories.Any(value => value.Stock.Count != 0);
    }

    internal bool ObserveHarvest(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        // Most observed trees still have their wood. Reject that ordinary state before
        // inspecting the complete remnant topology and death-time yield policy.
        if (body.Shape != TimberbornInitialBodyShape.Tree ||
            !entity.TryGetComponent<Cuttable>(out var cuttable) || !cuttable.CanShowLeftoverModel ||
            cuttable.Yielder is null || !cuttable.Yielder.IsYieldRemoved ||
            !SupportsTree(entity, body) ||
            !entity.TryGetComponent<GoodStack>(out var stack) ||
            !ReferenceEquals(stack.GetComponent<EntityComponent>(), entity)) return false;
        var inventory = stack.Inventory;
        return inventory is not null && ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity);
    }
}
