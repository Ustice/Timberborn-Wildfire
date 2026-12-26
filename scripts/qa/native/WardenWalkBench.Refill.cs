using Timberborn.BehaviorSystem;
using Timberborn.InventorySystem;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed partial class WardenWalkBench
{
    // Use the two live one-unit inventories as endpoints. The native
    // reserver only decrements physical claims on live entities.
    private void CheckSupplyBookings()
    {
        var water = WardenEquipment.Bucket;
        var routes = new SupplyRoutes(field, null, resources);
        bool Book() => routes.TryBook(reserver, supply, tank, water);

        void ClaimSpace(object sender, InventoryChangedEventArgs args)
        {
            supply.InventoryChanged -= ClaimSpace;
            reserver.ReserveCapacity(tank, water);
        }
        supply.InventoryChanged += ClaimSpace;
        Require(!Book() && reserver.HasReservedCapacity && tank.ReservedCapacity("Water") == 1 &&
            !reserver.HasReservedStock && supply.HasUnreservedStock(water), "Supply replaced a competing capacity claim");
        reserver.UnreserveCapacity();

        void CancelPickup(object sender, InventoryChangedEventArgs args)
        {
            tank.InventoryChanged -= CancelPickup;
            reserver.UnreserveStock();
        }
        tank.InventoryChanged += CancelPickup;
        Require(!Book() && !WorkerReservations.HasAny(reserver) && tank.HasUnreservedCapacity(water) &&
            supply.HasUnreservedStock(water), "Cancelled pickup left a supply booking");

        Require(Book() && reserver.HasReservedStock && reserver.HasReservedCapacity &&
            !supply.HasUnreservedStock(water) && !tank.HasUnreservedCapacity(water), "Could not book a fresh supply pair");
        resources.ThrowIfSaveUnsafe();
        reserver.UnreserveCapacity();
        reserver.UnreserveStock();
    }

    private static void CheckRefillClaims(Func<WardenWalkBench> restore)
    {
        using (var interrupted = restore())
        {
            interrupted.InterruptRefill();
            interrupted.FinishInterruption();
            Require(!WorkerReservations.HasAny(interrupted.reserver), "Idle Warden kept a claim");
        }
        using (var rebooked = restore())
        {
            rebooked.InterruptRefill();
            rebooked.RebookBeforeFinish();
        }
        using (var replaced = restore()) replaced.ReplaceRefill();
        Debug.Log("BENCH Warden released the refill once and preserved later claims");
    }

    private void InterruptRefill()
    {
        Require(reserver.HasReservedStock && supply.UnreservedAmountInStock("Water") == 0,
            "Expected a restored refill claim");
        int releases = 0;
        void OnRelease(object sender, InventoryChangedEventArgs args)
        {
            // Timberborn makes the unit available before clearing the worker's raw claim.
            Require(actor.Phase == WardenPhase.Returning && supply.UnreservedAmountInStock("Water") == 1 &&
                ReferenceEquals(reserver.StockReservation.Inventory, supply), "Unexpected refill release order");
            try { resources.ThrowIfSaveUnsafe(); }
            catch (InvalidOperationException) { releases++; return; }
            throw new InvalidOperationException("A half-released Warden refill permitted saving");
        }

        Set(need, "<IsCritical>k__BackingField", true);
        supply.InventoryChanged += OnRelease;
        try
        {
            Require(actor.Tick(.01f) == ExecutorStatus.Running && actor.Phase == WardenPhase.Returning &&
                !WorkerReservations.HasAny(reserver) && supply.UnreservedAmountInStock("Water") == 1,
                "Critical need left the station water reserved");
        }
        finally { supply.InventoryChanged -= OnRelease; }
        Require(releases == 1, "Expected a single guarded refill release");
        resources.ThrowIfSaveUnsafe();
    }

    private void FinishInterruption()
    {
        Require(actor.Tick(.01f) == ExecutorStatus.Success && actor.Phase == WardenPhase.Idle &&
            tank.IsEmpty && supply.AmountInStock("Water") == 1 && actor.SprayNumber == 0,
            "Interrupted refill spent water or kept the worker");
        resources.ThrowIfSaveUnsafe();
    }

    private void RebookBeforeFinish()
    {
        // Reuse the same reserver during the one-tick handoff. Even an identical
        // claim at the same station now belongs to a different job.
        reserver.ReserveExactStockAmount(supply, WardenEquipment.Bucket);
        FinishInterruption();
        Require(reserver.HasReservedStock && supply.UnreservedAmountInStock("Water") == 0,
            "Finishing the interrupted trip released a later stock claim");
        reserver.UnreserveStock();
        resources.ThrowIfSaveUnsafe();
    }

    private void ReplaceRefill()
    {
        // Same station, same good and count, different native reservation.
        reserver.ReserveNotLessThanStockAmount(supply, WardenEquipment.Bucket);
        for (int ticks = 0; actor.Phase == WardenPhase.Fetching && ticks < 100; ticks++) Advance();
        Require(actor.Phase == WardenPhase.Returning && actor.ResponseReason == WardenResponseReason.NoWater &&
            field.AtSafeEndpoint(host.transform.position, Door) && tank.IsEmpty && actor.SprayNumber == 0,
            "A different stock claim authorized a refill");
        Require(reserver.HasReservedStock && !reserver.StockReservation.FixedAmount &&
            supply.AmountInStock("Water") == 1 && supply.UnreservedAmountInStock("Water") == 0,
            "Interrupted refill released another job's water");
        reserver.UnreserveStock();
        resources.ThrowIfSaveUnsafe();
    }

    private void InterruptAndRefill()
    {
        uint sprays = actor.SprayNumber;
        Set(need, "<IsCritical>k__BackingField", true);
        Require(actor.Phase == WardenPhase.Returning && actor.Tick(.01f) == ExecutorStatus.Success &&
            actor.Phase == WardenPhase.Idle && actor.ResponseReason == WardenResponseReason.Interrupted,
            "Critical need did not end the return");

        Set(need, "<IsCritical>k__BackingField", false);
        supply.GiveProduced(WardenEquipment.Bucket);
        walks.Clear();
        Require(actor.TryLaunch(station) && reserver.HasReservedStock, "Missing second refill reservation");
        Advance();
        Require(actor.Phase == WardenPhase.Fetching && reserver.HasReservedStock,
            $"Previous return interrupted refill: {actor.Status}, reserved={reserver.HasReservedStock}");
        Aim(new[] { Door, West }, 1);
        Commit(sprays + 1);
        Debug.Log("BENCH Warden refilled and sprayed after interrupted return");
    }
}
