using System;
using System.IO;
using System.Linq;
using Timberborn.BlockingSystem;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Stockpiles;
using Timberborn.TimeSystem;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Research;

// Withdraw the destination after loading an already booked return. Other jobs
// can run while the farmer waits for somewhere to put the cancelled dose.
internal sealed class SatchelReturn(EntityRegistry entities, BlockObject warehouse, bool blockReturn)
{
    private const string Ash = "FertileAsh";
    private FertilizerSatchel satchel;
    private FertilizerRecoveryExecutor job;
    private SingleGoodAllower filter;
    private bool reopened, rebooked;
    private Inventory storage;

    private void CapacityChanged(object sender, InventoryReservationChangedEventArgs args) =>
        UnityEngine.Debug.Log($"SATCHEL held={storage.ReservedCapacity(Ash)} stock={storage.AmountInStock(Ash)}");

    internal void Observe(Action<string> checkpoint, SpeedManager speed, Action quit, long revision)
    {
        if (satchel == null)
        {
            satchel = entities.Entities.Select(e => e.GetComponent<FertilizerSatchel>()).Single(s => s && s.Loaded);
            job = satchel.GetComponent<FertilizerRecoveryExecutor>();
            filter = warehouse.GetComponent<SingleGoodAllower>();
            if (filter.AllowedGood != Ash || !job.Active)
                throw new InvalidDataException("Missing return to the ash warehouse on load");
            checkpoint("loaded");
            filter.Disallow();
            checkpoint("closed");
            // Changing the filter alone can leave the booked inventory valid.
            if (blockReturn)
            {
                var access = warehouse.GetComponent<BlockableObject>();
                access.Block(this);
                if (access.IsUnblocked) throw new InvalidDataException("Warehouse did not close");
            }
            speed.ChangeSpeed(2);
        }
        else if (!satchel.Loaded || revision >= 96)
        {
            if (storage) storage.InventoryCapacityReservationChanged -= CapacityChanged;
            checkpoint("end");
            quit();
        }
        else if (!reopened && revision >= 12)
        {
            checkpoint("waiting");
            if (blockReturn)
            {
                var access = warehouse.GetComponent<BlockableObject>();
                access.Unblock(this);
                if (!access.IsUnblocked) throw new InvalidDataException("Warehouse did not reopen");
            }
            storage = warehouse.GetComponent<Stockpile>().Inventory;
            storage.InventoryCapacityReservationChanged += CapacityChanged;
            UnityEngine.Debug.Log("SATCHEL watching");
            filter.Allow(Ash);
            reopened = true;
            speed.ChangeSpeed(2);
        }
        else if (reopened && !rebooked && job.Active)
        {
            checkpoint("rebooked");
            rebooked = true;
            speed.ChangeSpeed(2);
        }
    }
}
