using Timberborn.InventorySystem;

namespace Wildfire.Timberborn.Resources;

internal static class WorkerReservations
{
    // A disabled or stale inventory still belongs to the reserving job until
    // it clears the reference. Native liveness checks can miss that claim.
    internal static bool HasAny(GoodReserver reserver) =>
        reserver.StockReservation.Inventory is not null || reserver.CapacityReservation.Inventory is not null;
}
