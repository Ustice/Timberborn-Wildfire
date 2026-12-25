using Timberborn.Goods;
using Timberborn.InventorySystem;

namespace Wildfire.Timberborn.Resources;

internal static class WorkerReservations
{
    // A disabled or stale inventory still belongs to the reserving job until
    // it clears the reference. Native liveness checks can miss that claim.
    internal static bool HasAny(GoodReserver reserver) =>
        reserver.StockReservation.Inventory is not null || reserver.CapacityReservation.Inventory is not null;

    // A transfer moves the specified goods intact. Native consumption and
    // variable loads can name the same inventory but belong to other jobs.
    internal static bool MatchesTransfer(Inventory? inventory, GoodReservation reservation, GoodAmount load) =>
        inventory is not null && ReferenceEquals(reservation.Inventory, inventory) &&
        reservation.FixedAmount && !reservation.ConsumeGood &&
        reservation.GoodAmount.GoodId == load.GoodId && reservation.GoodAmount.Amount == load.Amount;
}
