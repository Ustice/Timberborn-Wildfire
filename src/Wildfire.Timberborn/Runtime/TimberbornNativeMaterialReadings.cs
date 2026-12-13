using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.InventorySystem;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Runtime;

public sealed partial class TimberbornInitialWorldProjectionProvider
{
    // The projection provider is scoped to a guarded, synchronous native read. GetComponents
    // appends into the caller's list, so release references even on a rejected observation.
    private readonly List<Yielder> _yielders = new();
    private readonly List<Inventory> _inventories = new();

    // Compare native facts with an immutable capture. Do not rebuild profiles or
    // normalized material records merely to verify the end of a planning scope.
    private bool SameYieldReadings(EntityComponent entity, IReadOnlyList<TimberbornNamedYieldMaterial> saved)
    {
        try
        {
            entity.GetComponents(_yielders);
            return MatchYielders(entity, saved, _yielders);
        }
        finally { _yielders.Clear(); }
    }

    private static bool MatchYielders(EntityComponent entity, IReadOnlyList<TimberbornNamedYieldMaterial> saved,
        List<Yielder> named)
    {
        if (named.Count != saved.Count) return false;
        entity.TryGetComponent<Cuttable>(out var cuttable);
        entity.TryGetComponent<Gatherable>(out var gatherable);
        bool foundCuttable = cuttable is null, foundGatherable = gatherable is null;
        if (named.Count > 1) named.Sort((a, b) => StringComparer.Ordinal.Compare(a.ComponentName, b.ComponentName));
        for (int index = 0; index < named.Count; index++)
        {
            var yielder = named[index];
            if (!ReferenceEquals(yielder.GetComponent<EntityComponent>(), entity)) return false;
            bool cut = ReferenceEquals(cuttable?.Yielder, yielder);
            bool gather = ReferenceEquals(gatherable?.Yielder, yielder);
            foundCuttable |= cut;
            foundGatherable |= gather;
            var role = cut ? TimberbornCapturedYieldRole.Cuttable :
                gather ? TimberbornCapturedYieldRole.Gatherable : TimberbornCapturedYieldRole.Unclassified;
            if (!SameNamedYieldReading(saved[index], yielder, role,
                    role == TimberbornCapturedYieldRole.Cuttable && cuttable!.RemoveOnCut)) return false;
        }
        return foundCuttable && foundGatherable;
    }

    private static bool SameNamedYieldReading(TimberbornNamedYieldMaterial saved, Yielder yielder,
        TimberbornCapturedYieldRole role, bool removeOnCut)
    {
        var spec = yielder.YielderSpec;
        if (spec?.Yield is null || spec.YielderComponentName != yielder.ComponentName) return false;
        var actual = yielder.Yield;
        return saved.Role == role && saved.ComponentName == yielder.ComponentName &&
            saved.ActualGoodId == (actual.GoodId ?? "") && saved.ActualAmount == actual.Amount &&
            saved.DeclaredGoodId == spec.Yield.Id && saved.DeclaredAmount == spec.Yield.Amount &&
            saved.RemoveOnCut == removeOnCut && saved.YieldEnabled == yielder.Enabled;
    }

    private static bool SameInventoryMaterialReadings(IReadOnlyList<TimberbornInventoryMaterial> saved,
        IReadOnlyList<TimberbornDeclaredInventory> current)
    {
        int materialIndex = 0;
        for (int i = 0; i < current.Count; i++)
        {
            var binding = current[i];
            var inventory = binding.Inventory;
            // Dormant empty harvest stacks remain declarations, without material.
            if (binding.Declaration.Role == TimberbornNativeInventoryRole.GoodStack && !inventory.Enabled &&
                !inventory.Stock.Any(good => good.Amount != 0 || string.IsNullOrWhiteSpace(good.GoodId))) continue;
            if (materialIndex == saved.Count || saved[materialIndex].Declaration != binding.Declaration ||
                !SameInventoryStockReading(saved[materialIndex], inventory)) return false;
            materialIndex++;
        }
        return materialIndex == saved.Count;
    }

    private static bool SameInventoryStockReading(TimberbornInventoryMaterial saved, Inventory inventory)
    {
        if (saved.Enabled != inventory.Enabled) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var good in inventory.Stock)
        {
            if (string.IsNullOrWhiteSpace(good.GoodId) || good.Amount < 0) return false;
            if (good.Amount == 0) continue;
            if (!seen.Add(good.GoodId) || !saved.Stock.Any(expected =>
                    expected.ResourceId == good.GoodId && expected.Amount == good.Amount)) return false;
        }
        return seen.Count == saved.Stock.Count;
    }
}
