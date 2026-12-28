using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Fields;
using Timberborn.Gathering;
using Timberborn.Forestry;
using Timberborn.GoodStackSystem;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Runtime;

/// <summary>Native plant composition at the current read. Never grants fresh material.</summary>
internal sealed class TimberbornPlantEvidence
{
    private readonly List<Yielder> _yielders = new();

    internal readonly record struct TreeEvidence(bool Supported, bool Harvested, bool Empty)
    {
        // The stack must belong to this tree and represent removed wood.
        internal static TreeEvidence FromSupported(TimberbornInitialMaterialBody body, GoodStack? harvest) =>
            new(true, harvest is not null, harvest is not null && harvest.Inventory.IsEmpty && !body.HasCapturedStock());
    }

    internal TreeEvidence ObserveTree(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        if (body.Shape != TimberbornInitialBodyShape.Tree ||
            !entity.TryGetComponent<Cuttable>(out var cut) || !SupportsTree(entity, body, cut))
            return default;
        return TreeEvidence.FromSupported(body, HasRemovedWood(cut) ? OwnedStack(entity) : null);
    }

    // Body capture only needs harvest status. Reject standing trees before checking
    // the full native composition, and leave stock readings to the lifecycle check.
    internal bool ObserveHarvest(EntityComponent entity, TimberbornInitialMaterialBody body) =>
        body.Shape == TimberbornInitialBodyShape.Tree &&
        entity.TryGetComponent<Cuttable>(out var cut) && HasRemovedWood(cut) &&
        SupportsTree(entity, body, cut) && OwnedStack(entity) is not null;

    // The current body read already established removal, yield ownership and
    // death. Its material count alone cannot prove the live stack is empty.
    internal static bool HasEmptyHarvestStack(EntityComponent entity, TimberbornInitialMaterialBody matched) =>
        matched.IsHarvestedTree && TreeEvidence.FromSupported(matched, OwnedStack(entity)).Empty;

    internal static bool HasRemovedWood(Cuttable? cut) =>
        cut is not null && cut.CanShowLeftoverModel && cut.Yielder is { IsYieldRemoved: true };

    private static GoodStack? OwnedStack(EntityComponent entity)
    {
        if (!entity.TryGetComponent<GoodStack>(out var stack) ||
            !ReferenceEquals(stack.GetComponent<EntityComponent>(), entity)) return null;
        var inventory = stack.Inventory;
        return inventory is not null && ReferenceEquals(inventory.GetComponent<EntityComponent>(), entity) ? stack : null;
    }

    private bool SupportsTree(EntityComponent entity, TimberbornInitialMaterialBody body, Cuttable cut) =>
        !cut.RemoveOnCut && entity.TryGetComponent<TreeComponent>(out var tree) &&
        ReadTree(new(entity), tree, cut) is { } yielder && !TimberbornNativeYieldRemovalPolicy.HasDeathRemoval(entity) &&
        MatchesYield(entity, body, yielder);

    private static Yielder? ReadTree(NativeComponentOwner owner, TreeComponent tree, Cuttable cuttable)
    {
        var yielder = cuttable.Yielder;
        if (yielder is null || !ReferenceEquals(cuttable.YielderSpec, yielder.YielderSpec) ||
            !owner.Owns(tree) ||
            !owner.Owns(cuttable) ||
            !owner.Owns(yielder))
            return null;
        return yielder;
    }

    // The capture has already matched every named yield to its native role and owner.
    // A standing bush can die with berries still enabled, unlike a cuttable crop.
    internal static bool SupportsBush(EntityComponent entity, TimberbornInitialMaterialBody body) =>
        body.Shape == TimberbornInitialBodyShape.Vegetation &&
        entity.TryGetComponent<Gatherable>(out var gather) && HasBushYield(entity, body, gather) &&
        !TimberbornNativeYieldRemovalPolicy.HasDeathRemoval(entity);

    // Components can retain their identities while the live yield link changes.
    internal static bool HasBushYield(EntityComponent entity, TimberbornInitialMaterialBody body, Gatherable? gather) =>
        body.BodyProfile is { Known: true, Type: "bush" } && gather is not null &&
        body.Yields.Count == 1 && body.Yields[0] is { Role: TimberbornCapturedYieldRole.Gatherable, RemoveOnCut: false } &&
        ReferenceEquals(gather.GetComponent<EntityComponent>(), entity) &&
        ReferenceEquals(gather.YielderSpec, gather.Yielder.YielderSpec);

    internal bool SupportsCrop(EntityComponent entity, TimberbornInitialMaterialBody body) =>
        CropYielder(entity, body) is { } yielder && !TimberbornNativeYieldRemovalPolicy.HasDeathRemoval(entity) &&
        MatchesYield(entity, body, yielder);

    private static Yielder? CropYielder(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        if (body.Shape != TimberbornInitialBodyShape.Crop || !body.BodyProfile.Known ||
            !entity.TryGetComponent<Crop>(out var crop) ||
            !entity.TryGetComponent<Cuttable>(out var cuttable) || !cuttable.RemoveOnCut)
            return null;
        return ReadCrop(new(entity), crop, cuttable);
    }

    private static Yielder? ReadCrop(NativeComponentOwner owner, Crop crop, Cuttable cuttable)
    {
        var yielder = cuttable.Yielder;
        if (yielder is null || !ReferenceEquals(crop.Yielder, yielder) ||
            !ReferenceEquals(cuttable.YielderSpec, yielder.YielderSpec) ||
            !owner.Owns(crop) ||
            !owner.Owns(cuttable) ||
            !owner.Owns(yielder))
            return null;
        return yielder;
    }

    // Valid only after matching every component reference in order and
    // verifying the live named yields. Never cache the current role links.
    internal readonly record struct YieldLinks(TreeComponent? Tree, Crop? Crop, Cuttable? Cut, string? ExpectedName)
    {
        internal bool Supports(NativeComponentOwner owner)
        {
            if (Cut is null || ExpectedName is null) return false;
            var yielder = Cut.RemoveOnCut switch
            {
                true when Crop is not null => ReadCrop(owner, Crop, Cut),
                false when Tree is not null => ReadTree(owner, Tree, Cut),
                _ => null
            };
            return yielder is not null && ExpectedName == yielder.ComponentName;
        }
    }

    internal static YieldLinks BindYield(EntityComponent entity, TimberbornInitialMaterialBody body)
    {
        bool crop = body.Shape == TimberbornInitialBodyShape.Crop;
        return new(body.Shape == TimberbornInitialBodyShape.Tree ? entity.GetComponent<TreeComponent>() : null,
            crop && body.BodyProfile.Known ? entity.GetComponent<Crop>() : null,
            entity.GetComponent<Cuttable>(), SingleCuttable(body.Yields, crop)?.ComponentName);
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
}
