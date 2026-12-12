using Timberborn.Goods;
using Timberborn.Persistence;
using Timberborn.WorldPersistence;
using Timberborn.Yielding;

namespace Wildfire.Timberborn.Compatibility;

// On builds that opt plants out of positive yield serialization only, save the
// otherwise missing remainder under the named plant component. No live ledger,
// private persistence flag mutation, or second copy of a native saved amount.
internal static class TimberbornPlantYieldSave
{
    private static readonly ComponentKey Key = new("Wildfire.PlantRemainderV1");
    private static readonly PropertyKey<string> Good = new("Good");
    private static readonly PropertyKey<int> Capacity = new("Capacity");
    private static readonly PropertyKey<int> Amount = new("Amount");

    internal static void SavePartial(Yielder yielder, IEntitySaver saver)
    {
        var contract = TimberbornYieldContract.Instance;
        if (contract.UsesNativePersistence(yielder)) return;
        var current = contract.Current(yielder);
        if (current.Amount == 0) return; // Native even when positive yields are omitted.
        var initial = contract.Initial(yielder);
        if (current.GoodId != initial.GoodId || current.Amount < 0 || current.Amount > initial.Amount)
            throw new InvalidOperationException("Plant yield is outside its native definition.");
        if (current.Amount == initial.Amount) return;

        var state = saver.GetComponent(Key, yielder.ComponentName);
        state.Set(Good, current.GoodId);
        state.Set(Capacity, initial.Amount);
        state.Set(Amount, current.Amount);
    }

    internal static void Restore(Yielder yielder, IEntityLoader loader, bool hasGrower)
    {
        var contract = TimberbornYieldContract.Instance;
        // Re-read native state after the grower, including the zero case.
        if (hasGrower) yielder.Load(loader);
        if (!loader.TryGetComponent(Key, yielder.ComponentName, out var state)) return;
        var initial = contract.Initial(yielder);
        var current = contract.Current(yielder);
        int amount = state.Get(Amount);
        if (contract.UsesNativePersistence(yielder) || initial.GoodId != state.Get(Good) ||
            initial.Amount != state.Get(Capacity) || amount <= 0 || amount >= initial.Amount ||
            current.GoodId != initial.GoodId || current.Amount != initial.Amount)
            throw new InvalidOperationException("Saved plant remainder conflicts with native yield.");
        contract.Quantity.SetValue(yielder, new GoodAmount(initial.GoodId, amount));
    }
}
