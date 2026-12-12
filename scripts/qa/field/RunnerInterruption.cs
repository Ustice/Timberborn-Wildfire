#if RUNNER_DRILL
using Timberborn.BehaviorSystem;
using Timberborn.Buildings;
using Timberborn.Carrying;
using Timberborn.InventorySystem;
using Timberborn.WorkSystem;
using UnityEngine;

namespace Wildfire.Research;

// Exercise the same action as pausing a flag in the game. Keep observing
// the original worker and stockpile even after a backup takes the alarm.
internal sealed class RunnerInterruption
{
    private PausableBuilding building;
    private Workplace donor;
    private RunnerTrip worker;
    private Inventory tank;

    internal void Bind(RunnerDuty order,RunnerTrip current)
    {
        donor=order.Donor;
        building=donor.GetComponent<PausableBuilding>();
        tank=order.Plan.Source;
        worker=current;
        tank.InventoryStockChanged+=OnStock;
    }

    internal void Observe(RunnerDuty order,RunnerTrip current)
    {
        int step=order.Step;
        if (step<220 || step>800 || !order.Allow) return;
        if (step==220) Bind(order,current);
        var carrier=worker.GetComponent<GoodCarrier>();
        var reservations=worker.GetComponent<GoodReserver>();
        var manager=worker.GetComponent<BehaviorManager>();
        void Record(string name)
        {
            var hold=reservations.CapacityReservation.Inventory;
            var hands=carrier.IsCarrying ? carrier.CarriedGood.GoodAmount.GoodId : "empty";
            var where=hold ? hold==tank ? "source" : "other" : "none";
            Debug.Log($"SHIFT {name} {step} paused={building.Paused} same={worker.GetComponent<Worker>().Workplace==donor} workers={donor.NumberOfAssignedWorkers} task={manager.RunningExecutor.Name} hands={hands} slot={where} stock={tank.AmountInStock("Water")}");
        }
        if (step==220)
        {
            if (!order.Loaded || building.Paused || !manager.IsRunningExecutor<RunnerTrip>())
                throw new InvalidDataException("Expected a live loaded walk");
            Record("before");
            building.Pause();
            Record("pause");
        }
        else if (step==340)
        {
            building.Resume();
            Record("resume");
        }
        else Record("tick");
        if (step==800) tank.InventoryStockChanged-=OnStock;
    }

    private void OnStock(object sender,InventoryStockChangedEventArgs change)
    {
        if (change.GoodAmount.GoodId=="Water")
            Debug.Log($"SHIFT transfer {change.StockChangeType} amount={change.GoodAmount.Amount}");
    }
}
#endif
