using Timberborn.EntitySystem;
using Timberborn.InventorySystem;
using Timberborn.MortalSystem;
using Wildfire.Core;

namespace Wildfire.Timberborn.FireResponse;

public sealed partial class WardenEquipment
{
    // Volunteers hold no claim on drinking water while walking. Take a
    // single existing good at arrival, in the same transaction as loading
    // the bucket. The station's sprayer and shore credit are not involved.
    internal bool TryFillFromTank(Inventory tank, Func<bool> canCollect, Action loaded)
    {
        var bucket = Inventory;
        var owner = GetComponent<EntityComponent>();
        var mortal = GetComponent<Mortal>();
        if (!tank || ReferenceEquals(tank, bucket) || !LiveBucket(bucket, owner, mortal) ||
            !EmptyBucket(bucket)) return false;
        bool filled = false;
        _delivery.TransferInventory(() =>
        {
            if (!canCollect() || !tank.Enabled || !LiveBucket(bucket, owner, mortal) || !EmptyBucket(bucket) ||
                !WaterPickupSearch.HasSpareBucket(tank.Capacity, tank.UnreservedAmountInStock(WaterId))) return;
            int before = tank.AmountInStock(WaterId);
            tank.TakeExisting(Bucket);
            bool Debited() => tank && tank.Enabled && tank.AmountInStock(WaterId) == before - 1 &&
                LiveBucket(bucket, owner, mortal);
            if (!Debited() || !EmptyBucket(bucket))
                throw new InvalidOperationException("Tank or bucket changed during emergency withdrawal.");
            bucket.GiveExisting(Bucket);
            void RequireFilled()
            {
                if (!Debited() || !WardenEquipmentReturnStock.HasUnit(bucket) || !bucket.Enabled ||
                    !WardenEquipmentReturnStock.IsDedicatedInventory(bucket))
                    throw new InvalidOperationException("Emergency withdrawal did not transfer one water.");
            }
            RequireFilled();
            loaded();
            RequireFilled();
            filled = true;
        });
        return filled;
    }
}
