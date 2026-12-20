using Timberborn.InventorySystem;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;

namespace Wildfire.Timberborn.Resources;

// A return walk predicts one future deposit. Give the next walker a
// different destination if those already on the way would fill this one.
// Timberborn can still use the space. Only arrival reserves real capacity.
// Loaded games replan their walks, so there is no extra state to persist.
internal sealed class PendingWaterReturns
{
    private readonly Dictionary<BorrowedDutyExecutor, Inventory> _walking = new();

    // A selected store can inspect just the walks in progress without
    // copying the ledger or polling every beaver in the district.
    public Dictionary<BorrowedDutyExecutor, Inventory>.Enumerator GetEnumerator() => _walking.GetEnumerator();

    internal bool HasRoom(Inventory destination)
    {
        int free = destination.UnreservedCapacity(WardenEquipment.WaterId);
        if (free <= 0) return false;
        if (free > _walking.Count) return true;
        foreach (var target in _walking.Values)
        {
            if (!ReferenceEquals(target, destination)) continue;
            if (--free == 0) return false;
        }
        return true;
    }

    internal bool TryStart(BorrowedDutyExecutor worker, Inventory destination) =>
        HasRoom(destination) && _walking.TryAdd(worker, destination);

    internal void Finish(BorrowedDutyExecutor worker) => _walking.Remove(worker);
}
