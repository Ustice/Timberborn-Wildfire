using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Carrying;
using Timberborn.InventorySystem;
using Timberborn.Goods;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Timberborn.Ash;

namespace Wildfire.Research;

public sealed partial class AshWatch
{
    private static string Trial => Path.Combine(GroveDrill.Directory, "ash-loss");
    public bool DestinationTest { get; } = File.Exists(Trial);
    private AshHarvestExecutor returning;
    private float until;
    private string test;
    private Inventory alternative;
    private bool withdrawn;
    private bool awaitingTreatment;
    private AshHaulerWatch haul;
    private AshInjuryWatch injury;

    public void ObserveDestination(Action<string> checkpoint, SpeedManager speed, Action quit, long revision)
    {
        if (test == null)
        {
            test = File.ReadAllText(Trial);
            if (test == "pile")
            {
                checkpoint("opening");
                quit();
                return;
            }
            OpenDestination(checkpoint);
            until = Time.unscaledTime + 45;
            speed.ChangeSpeed(1);
            return;
        }
        if (Time.unscaledTime > until) throw new InvalidDataException("Destination test stalled");
        // Recovery uses ordinary district hauling. Its duration varies with the route.
        if (haul != null)
        {
            if (haul.WaitForDelivery(speed, revision)) return;
            checkpoint("after");
            quit();
            return;
        }
        if (awaitingTreatment)
        {
            if (revision < 14) return;
            checkpoint("treatment");
            quit();
            return;
        }
        if (injury != null)
        {
            if (injury.WaitForRelease(speed)) return;
            injury = null;
        }
        if (test == "smoke") warehouseSmoke.Observe(returning, checkpoint, speed, revision);
        if (test == "withdraw" && !withdrawn)
        {
            if (revision < 3) return;
            WithdrawFilter(checkpoint);
            speed.ChangeSpeed(1);
            return;
        }
        if (test is "keep" or "injury" or "redirect" or "smoke" ? returning.Phase != AshHarvestPhase.Idle : revision < (withdrawn ? 10 : 5))
            return;
        ReportCargo();
        checkpoint("after");
        if (test == "injury-reload")
        {
            awaitingTreatment = true;
            speed.ChangeSpeed(1);
            return;
        }
        quit();
    }

    private void OpenDestination(Action<string> checkpoint)
    {
        if (test is "injury-delivery" or "injury-hauler" or "injury-hauler-reload")
        {
            var carrier = entities.Entities.Select(e => e.GetComponent<GoodCarrier>())
                .Single(c => c && c.IsCarrying && c.CarriedGood.GoodAmount.GoodId == "ContaminatedAsh");
            haul = new AshHaulerWatch(carrier, checkpoint, test);
            checkpoint("opening");
            return;
        }
        returning = entities.Entities.Select(e => e.GetComponent<AshHarvestExecutor>())
            .Single(w => w && w.Phase != AshHarvestPhase.Idle);
        ReportCargo();
        if (!returning.GetComponent<GoodCarrier>().IsCarrying)
            throw new InvalidDataException("Missing ash before first work tick");
        checkpoint("opening");
        if (test is "injury" or "injury-remove")
        {
            var watch = AshInjuryWatch.Start(returning, checkpoint);
            if (test == "injury") injury = watch;
        }
        if (test is "remove" or "injury-remove" or "redirect" or "blocked" or "withdraw" or "smoke")
        {
            RemoveFlag();
            checkpoint("deleted");
        }
    }

    private void RemoveFlag()
    {
        var reservation = returning.GetComponent<GoodReserver>().CapacityReservation;
        var inventory = reservation.Inventory;
        if (!inventory || inventory.GetComponent<BlockObject>().Coordinates != new Vector3Int(59, 65, 16)
            || inventory.GetComponent<FertileAshOutput>().Inventory != inventory
            || reservation.GoodAmount.GoodId is not ("FertileAsh" or "ContaminatedAsh") || reservation.GoodAmount.Amount != 1)
            throw new InvalidDataException("Wrong reserved flag");
        if (test is not ("remove" or "injury-remove")) OpenWarehouse(reservation.GoodAmount.GoodId);
        service.Delete(inventory.GetComponent<BlockObject>());
    }

    private void OpenWarehouse(string goodId)
    {
        var store = entities.Entities.Select(e => e.GetComponent<BlockObject>())
            .Single(b => b && b.Positioned && !b.IsPreview && b.IsFinished
                && b.Coordinates == new Vector3Int(61, 69, 16) && b.GetComponent<SingleGoodAllower>());
        var filter = store.GetComponent<SingleGoodAllower>();
        if (filter.AllowedGood != "Kohlrabi") throw new InvalidDataException("Wrong warehouse");
        var stock = store.GetComponentsAllocating<Inventory>().Single(i => i.ComponentName == "Stockpile");
        bool clear = test != "blocked";
        if (clear)
        {
            if (stock.UnreservedAmountInStock("Kohlrabi") != 106)
                throw new InvalidDataException("Expected 106 available kohlrabis");
            stock.TakeConsumed(new GoodAmount("Kohlrabi", 106));
        }
        if (test == "smoke") warehouseSmoke.Prepare(stock, goodId);
        alternative = stock;
        filter.Allow(goodId);
        if (stock.HasUnreservedCapacity(goodId) != clear)
            throw new InvalidDataException("Wrong warehouse capacity");
    }

    private void WithdrawFilter(Action<string> checkpoint)
    {
        var reserver = returning.GetComponent<GoodReserver>();
        var reservation = reserver.CapacityReservation;
        if (!reserver.HasReservedCapacity || reservation.Inventory != alternative)
            throw new InvalidDataException("Missing reservation at alternate warehouse");
        checkpoint("rerouted");
        alternative.GetComponent<SingleGoodAllower>().Allow("Kohlrabi");
        var goodId = reservation.GoodAmount.GoodId;
        Debug.Log($"ASH filter reserved={reserver.HasReservedCapacity} limit={alternative.LimitedAmount(goodId)}");
        checkpoint("withdrawn");
        withdrawn = true;
    }

    private void ReportCargo()
    {
        var hands = returning.GetComponent<GoodCarrier>();
        var reserved = returning.GetComponent<GoodReserver>().HasReservedCapacity;
        Debug.Log($"ASH destination phase={returning.Phase} carrying={hands.IsCarrying} reserved={reserved}");
    }
}
