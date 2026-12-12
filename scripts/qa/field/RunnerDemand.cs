#if RUNNER_DRILL
using Timberborn.Goods;
using Timberborn.InventorySystem;
using UnityEngine;

namespace Wildfire.Research;

// A competing order claims stock after dispatch but before withdrawal.
// Use native reservations, never subtract goods or change the worker.
internal sealed class RunnerDemand
{
    private Inventory source;
    private GoodAmount claim;

    internal void Observe(RunnerDuty duty)
    {
        if (duty.Step==200)
        {
            source=duty.Plan?.Source;
            if (!source || duty.Loaded || duty.Complete)
                throw new InvalidDataException("Expected worker at first pickup");
            int free=source.UnreservedAmountInStock("Water");
            if (free<=120) throw new InvalidDataException("Expected enough at dispatch");
            claim=new GoodAmount("Water",free-20);
            source.ReserveStock(claim);
            Debug.Log($"DEMAND held 200 minimum={duty.Reserve.Protected} stock={source.AmountInStock("Water")} free={free} reserved={claim.Amount} left={source.UnreservedAmountInStock("Water")}");
        }
        if (duty.Step!=240) return;
        int before=source.UnreservedAmountInStock("Water");
        source.UnreserveStock(claim);
        Debug.Log($"DEMAND released 240 before={before} after={source.UnreservedAmountInStock("Water")}");
    }
}
#endif
