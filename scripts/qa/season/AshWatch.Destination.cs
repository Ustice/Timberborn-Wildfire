using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.Carrying;
using Timberborn.InventorySystem;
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
            returning = entities.Entities.Select(e => e.GetComponent<AshHarvestExecutor>())
                .Single(w => w && w.Phase != AshHarvestPhase.Idle);
            ReportCargo();
            if (!returning.GetComponent<GoodCarrier>().IsCarrying)
                throw new InvalidDataException("Missing ash before first work tick");
            checkpoint("opening");
            if (test == "remove")
            {
                var reservation = returning.GetComponent<GoodReserver>().CapacityReservation;
                var inventory = reservation.Inventory;
                if (!inventory || inventory.GetComponent<BlockObject>().Coordinates != new Vector3Int(59, 65, 16)
                    || inventory.GetComponent<FertileAshOutput>().Inventory != inventory
                    || reservation.GoodAmount.GoodId != "FertileAsh" || reservation.GoodAmount.Amount != 1)
                    throw new InvalidDataException("Wrong reserved flag");
                service.Delete(inventory.GetComponent<BlockObject>());
            }
            until = Time.unscaledTime + 45;
            speed.ChangeSpeed(1);
            return;
        }
        if (Time.unscaledTime > until) throw new InvalidDataException("Destination test stalled");
        if (test == "keep" ? returning.Phase != AshHarvestPhase.Idle : revision < 5) return;
        ReportCargo();
        checkpoint("after");
        quit();
    }

    private void ReportCargo()
    {
        var hands = returning.GetComponent<GoodCarrier>();
        var reserved = returning.GetComponent<GoodReserver>().HasReservedCapacity;
        Debug.Log($"ASH destination phase={returning.Phase} carrying={hands.IsCarrying} reserved={reserved}");
    }
}
