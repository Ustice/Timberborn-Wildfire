using Timberborn.Carrying;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Wildfire.Timberborn.Resources;

namespace Wildfire.Timberborn.Beavers.Emergency;

internal static class CarryDeliveryReservation
{
    internal static bool IsDelivery(CarriedGood goods) =>
        goods.Type is CarriedGoodType.Available or CarriedGoodType.Unavailable && goods.GoodAmount.Amount > 0;

    private static bool CanDeliver(GoodCarrier carrier, GoodReserver reserver) =>
        IsDelivery(carrier.CarriedGood) && reserver.StockReservation.Inventory is null;

    internal static bool Matches(GoodCarrier carrier, GoodReserver reserver) =>
        CanDeliver(carrier, reserver) && reserver.HasReservedCapacity &&
        carrier.CarriedGood.GoodAmount.Equals(reserver.CapacityReservation.GoodAmount);

    internal static bool CanRecover(GoodCarrier carrier, GoodReserver reserver)
    {
        if (!CanDeliver(carrier, reserver)) return false;
        var slot = reserver.CapacityReservation;
        // Loading can clear the slot. Demolition leaves a managed reference after
        // the host dies. Only replace our own lost transfer, never a disabled store.
        return slot.Inventory is null ||
            (!slot.Inventory && WorkerReservations.MatchesTransfer(slot, carrier.CarriedGood.GoodAmount));
    }

    internal static bool TryRecover(INativeResourceMutationGuard guard, GoodCarrier carrier, GoodReserver reserver,
        Func<GoodAmount, Inventory?> select, Func<Inventory, bool> stillEligible)
    {
        if (!CanRecover(carrier, reserver)) return false;
        var previous = reserver.CapacityReservation.Inventory;
        var cargo = carrier.CarriedGood;
        var amount = cargo.GoodAmount;
        var target = select(amount);
        if (target is null || !target) return false;

        bool Current() => target && target.Enabled && stillEligible(target) &&
            CanDeliver(carrier, reserver) && cargo.Type == carrier.CarriedGood.Type &&
            amount.Equals(carrier.CarriedGood.GoodAmount);

        bool reserved = false;
        guard.TransferInventory(() =>
        {
            if (!Current() || !ReferenceEquals(previous, reserver.CapacityReservation.Inventory) ||
                !target.HasUnreservedCapacity(amount)) return;
            int before = target.ReservedCapacity(amount.GoodId);
            reserver.ReserveCapacity(target, amount);
            if (!Current() || !Matches(carrier, reserver) || !ReferenceEquals(target, reserver.CapacityReservation.Inventory) ||
                target.ReservedCapacity(amount.GoodId) != before + amount.Amount)
                throw new InvalidOperationException("Emergency replacement capacity changed during reservation.");
            reserved = true;
        });
        return reserved;
    }
}
