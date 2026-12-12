#if RUNNER_DRILL
using Timberborn.BlockSystem;
using Timberborn.Carrying;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Stockpiles;
using UnityEngine;

namespace Wildfire.Research;

// Change storage only on the disposable map. Simulate a consumer freeing
// one space, without altering any beaver's hands or return reservation.
internal sealed class RunnerOutage(EntityRegistry registry)
{
    private Inventory small;
    private Inventory source;
    private int tick;
    private bool removed;
    internal bool Offline => removed || (source && !source.Enabled);
    internal string Storage => $"Small tank   {small.AmountInStock("Water")} / {small.Capacity}";

    internal void Observe(RunnerDuty duty,RunnerTrip worker)
    {
        int step=duty.Step;
        if (step<240 || step>800) return;
        tick=step;
        var carrier=worker.GetComponent<GoodCarrier>();
        var reserver=worker.GetComponent<GoodReserver>();
        if (step==240)
        {
            source=duty.Plan.Source;
            small=registry.Entities.Single(e=>e.TryGetComponent(out BlockObject block) &&
                block.Positioned && !block.IsPreview && block.Coordinates==new Vector3Int(23,18,4)
                && e.TryGetComponent(out Stockpile _)).GetComponent<Stockpile>().Inventory;
            if (!duty.Loaded || reserver.CapacityReservation.Inventory!=source)
                throw new InvalidDataException("Expected a reserved return");
            small.InventoryStockChanged+=Record;
            if (duty.Removal!=null)
            {
                duty.Removal.Remove(source);
                removed=true;
            }
            else
            {
                source.InventoryCapacityReservationChanged+=Release;
                source.Disable();
                Debug.Log($"OUTAGE disabled {step} eligible={duty.Routes.IsSource(source)} capacity={small.Capacity}");
            }
        }
        duty.Removal?.Observe(step);
        if (!removed && step==244) source.InventoryCapacityReservationChanged-=Release;
        if (step==280 && small.IsFull && small.HasUnreservedStock("Water"))
            small.TakeConsumed(new GoodAmount("Water",1));
        var held=reserver.CapacityReservation.Inventory;
        var slot=ReferenceEquals(held,source) ? "source" : ReferenceEquals(held,small) ? "small" : held ? "other" : "none";
        var hands=carrier.IsCarrying ? carrier.CarriedGood.GoodAmount.GoodId : "empty";
        // Once the source reopens, distinguish ordinary restocking from
        // a fire duty refund. Keep watching through the next timber job.
        if (step>480)
        {
            Debug.Log($"HAUL state {step} hands={hands} slot={slot} small={small.AmountInStock("Water")}");
            if (step==800) small.InventoryStockChanged-=Restock;
            return;
        }
        Debug.Log($"OUTAGE state {step} hands={hands} slot={slot} source={(removed ? -1 : source.AmountInStock("Water"))} held={(removed ? -1 : source.ReservedCapacity("Water"))} small={small.AmountInStock("Water")} free={small.UnreservedCapacity("Water")}");
        if (step!=480) return;
        small.InventoryStockChanged-=Record;
        small.InventoryStockChanged+=Restock;
        if (!removed) source.Enable();
    }

    private void Restock(object sender,InventoryStockChangedEventArgs change)
    {
        if (change.GoodAmount.GoodId=="Water")
            Debug.Log($"HAUL transfer {tick} {change.StockChangeType} amount={change.GoodAmount.Amount} small={small.AmountInStock("Water")}");
    }

    private void Release(object sender,InventoryReservationChangedEventArgs change)
    {
        if (change.GoodAmount.GoodId=="Water")
            Debug.Log($"OUTAGE capacity {tick} delta={change.GoodAmount.Amount}");
    }

    private void Record(object sender,InventoryStockChangedEventArgs change)
    {
        if (change.GoodAmount.GoodId=="Water")
            Debug.Log($"OUTAGE transfer {change.StockChangeType} amount={change.GoodAmount.Amount}");
    }
}
#endif
