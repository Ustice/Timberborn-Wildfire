using System;
using System.IO;
using System.Linq;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TimeSystem;
using Wildfire.Timberborn.Fertilizer;

namespace Wildfire.Research;

// Withdraw the destination after loading an already booked return. Other jobs
// can run while the farmer waits for somewhere to put the cancelled dose.
internal sealed class SatchelReturn(EntityRegistry entities, BlockObject warehouse)
{
    private const string Ash = "FertileAsh";
    private FertilizerSatchel satchel;
    private FertilizerRecoveryExecutor job;
    private SingleGoodAllower filter;
    private bool reopened, rebooked;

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
            speed.ChangeSpeed(2);
        }
        else if (!satchel.Loaded || revision >= 96)
        {
            checkpoint("end");
            quit();
        }
        else if (!reopened && revision >= 12)
        {
            checkpoint("waiting");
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
