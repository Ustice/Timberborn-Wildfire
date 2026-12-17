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
                EmptyStock(inventory)) continue;
            if (materialIndex == saved.Count || saved[materialIndex].Declaration != binding.Declaration ||
                !SameInventoryStockReading(saved[materialIndex], inventory)) return false;
            materialIndex++;
        }
        return materialIndex == saved.Count;
    }

    private static bool EmptyStock(Inventory inventory)
    {
        foreach (var good in inventory.Stock)
            if (good.Amount != 0 || string.IsNullOrWhiteSpace(good.GoodId)) return false;
        return true;
    }

    private static bool SameInventoryStockReading(TimberbornInventoryMaterial saved, Inventory inventory)
    {
        if (saved.Enabled != inventory.Enabled) return false;
        // Most native stores have zero or one good. A second nonzero row
        // must fail even when it repeats the same resource and amount.
        var stock = saved.Stock;
        var seen = stock.Count > 1 ? new HashSet<string>(StringComparer.Ordinal) : null;
        int count = 0;
        foreach (var good in inventory.Stock)
        {
            if (string.IsNullOrWhiteSpace(good.GoodId) || good.Amount < 0) return false;
            if (good.Amount == 0) continue;
            if (++count > stock.Count || seen is not null && !seen.Add(good.GoodId)) return false;
            int i = 0;
            while (i < stock.Count && stock[i].ResourceId != good.GoodId) i++;
            if (i == stock.Count || stock[i].Amount != good.Amount) return false;
        }
        return count == stock.Count;
    }
}
