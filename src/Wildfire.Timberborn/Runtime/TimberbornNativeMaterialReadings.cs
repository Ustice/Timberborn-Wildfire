using Timberborn.Common;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Gathering;
using Timberborn.Goods;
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
            if (_yielders.Count > 1)
                _yielders.Sort(static (a, b) => StringComparer.Ordinal.Compare(a.ComponentName, b.ComponentName));
            return MatchYielders(new(entity), saved, _yielders, entity.GetComponent<Cuttable>(), entity.GetComponent<Gatherable>());
        }
        finally { _yielders.Clear(); }
    }

    private static Yielder[] OrderedYielders(NativeListSnapshot<object> components) =>
        components.Items.OfType<Yielder>().OrderBy(y => y.ComponentName, StringComparer.Ordinal).ToArray();

    private static bool MatchYielders(NativeComponentOwner owner, IReadOnlyList<TimberbornNamedYieldMaterial> saved,
        IReadOnlyList<Yielder> named, Cuttable? cuttable, Gatherable? gatherable)
    {
        return SameYieldOwners(owner, named) && SameYieldValues(saved, named, cuttable, gatherable);
    }

    private static bool SameYieldOwners(NativeComponentOwner owner, IReadOnlyList<Yielder> named)
    {
        // Retained plants and simple bodies use arrays. Keep Mono off the
        // interface indexer for every yielder in the settled walk.
        if (named is Yielder[] captured)
        {
            foreach (var yielder in captured)
                if (!owner.Owns(yielder)) return false;
            return true;
        }
        for (int i = 0; i < named.Count; i++)
            if (!owner.Owns(named[i])) return false;
        return true;
    }

    private static bool SameYieldValues(IReadOnlyList<TimberbornNamedYieldMaterial> saved,
        IReadOnlyList<Yielder> named, Cuttable? cuttable, Gatherable? gatherable)
    {
        if (named.Count != saved.Count) return false;
        bool foundCuttable = cuttable is null, foundGatherable = gatherable is null;
        for (int index = 0; index < named.Count; index++)
        {
            var yielder = named[index];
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

    // DecreaseYield can run after removal. Never project a negative remainder
    // as fuel or mutate the game's counter during a read.
    private static GoodAmount AvailableYield(Yielder yielder)
    {
        var actual = yielder.Yield;
        return actual.Amount < 0 ? new(actual.GoodId, 0) : actual;
    }

    private static bool SameNamedYieldReading(TimberbornNamedYieldMaterial saved, Yielder yielder,
        TimberbornCapturedYieldRole role, bool removeOnCut)
    {
        var spec = yielder.YielderSpec;
        if (spec?.Yield is null || spec.YielderComponentName != yielder.ComponentName) return false;
        var actual = AvailableYield(yielder);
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
                HasStockCount(inventory.Stock, 0)) continue;
            if (materialIndex == saved.Count || saved[materialIndex].Declaration != binding.Declaration ||
                !SameInventoryStockReading(saved[materialIndex], inventory)) return false;
            materialIndex++;
        }
        return materialIndex == saved.Count;
    }

    private static bool HasStockCount(ReadOnlyList<GoodAmount> current, int expected)
    {
        int count = 0;
        foreach (var good in current)
        {
            if (string.IsNullOrWhiteSpace(good.GoodId) || good.Amount < 0) return false;
            if (good.Amount > 0 && ++count > expected) return false;
        }
        return count == expected;
    }

    private static bool SameInventoryStockReading(TimberbornInventoryMaterial saved, Inventory inventory)
    {
        if (saved.Enabled != inventory.Enabled) return false;
        var stock = saved.Stock;
        var current = inventory.Stock;
        if (!HasStockCount(current, stock.Count)) return false;

        // Capture guarantees distinct, positive goods. If every one is
        // present, the equal row count leaves no room for duplicates.
        for (int i = 0; i < stock.Count; i++)
            if (!ContainsStock(current, stock[i])) return false;
        return true;
    }

    private static bool ContainsStock(ReadOnlyList<GoodAmount> current, TimberbornStoredGoodStack expected)
    {
        foreach (var good in current)
            if (good.GoodId == expected.ResourceId && good.Amount == expected.Amount) return true;
        return false;
    }
}
