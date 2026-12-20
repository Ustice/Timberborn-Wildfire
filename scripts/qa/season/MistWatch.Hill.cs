#if MIST_TRIAL
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.CameraSystem;
using Timberborn.InventorySystem;
using Timberborn.PrioritySystem;
using Timberborn.WorkSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.Mist;

namespace Wildfire.Research;

public sealed partial class MistWatch
{
    private void WaterChanged(object sender, InventoryStockChangedEventArgs change)
    {
        // A delivery and the first spray can both occur between two field samples.
        Debug.Log($"HILL transfer={change.StockChangeType} water={tower.Tank.AmountInStock("Water")}");
    }

    private Inventory bellReturns;

    private void ObserveReturns(object sender, InventoryStockChangedEventArgs change) =>
        Debug.Log($"HILL bell={bellReturns.AmountInStock("Water")}");

    private void Recall()
    {
        // End participation at workplaces. Leave the bell open to deposits.
        var bell = entities.Entities.Select(e => e.GetComponent<FireBellStation>()).Single(b => b);
        bellReturns = bell.Returns;
        bellReturns.InventoryStockChanged += ObserveReturns;
        foreach (var entity in entities.Entities)
            if (entity.GetComponent<FireBrigadeWorkplace>() is { Supported: true } donor)
                donor.SetVolunteers(false);
    }

    private void StartHill(bool setup)
    {
        district.Prepare("rejoin");
        if (setup)
        {
            var bell = entities.Entities.Select(e => e.GetComponent<FireBellStation>()).Single(b => b);
            typeof(FireBellStation).GetProperty("AllowTankWater", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(bell, true);
            district.ClearPlot("Pine", 34, 21, 2, 2, 4);
            tower = district.AddByRoad("Wildfire.MistTower.Folktails", new Vector3Int(36, 22, 4)).GetComponent<MistTower>();
            tower.GetComponent<WorkplacePriority>().SetPriority(Priority.VeryHigh);
        }
        else
        {
            tower = entities.Entities.Select(e => e.GetComponent<MistTower>()).Single(t => t);
            if (modeName == "hill-hold") tower.SetReserve(200);
            if (modeName == "hill-recall") Recall();
        }
        tower.Tank.InventoryStockChanged += WaterChanged;
        selection.Select(tower);
        camera.RestoreState(new CameraState(new Vector3(35, 4, 22), .4f, 8, 39));
        deadline = Time.realtimeSinceStartup + 120;
        speed.ChangeSpeed(setup ? 3 : 1);
    }

    private void ObserveHill(Action<string> checkpoint, Action quit)
    {
        bool setup = modeName == "hill-setup";
        if (!tower) StartHill(setup);
        if (Time.realtimeSinceStartup > deadline) throw new InvalidDataException("Hillside timeout");
        if (step == clock.CompletedSteps) return;
        step = clock.CompletedSteps;
        int stock = tower.Tank.AmountInStock("Water");
        if (setup)
        {
            if (step % 20 == 1) Debug.Log($"HILL warmup={step} water={stock} present={tower.Staffed}");
            if (!tower.Staffed || stock != 4) return;
            tower.Tank.InventoryStockChanged -= WaterChanged;
            checkpoint("ready");
            quit();
            return;
        }
        district.Observe(clock.LastTick);
        if (!tower.TryLine(out var start, out var across)) throw new InvalidDataException("Lost road");
        var data = IncidentWatch.ReadField(field);
        int smoke = 0, ash = 0, heat = 0;
        for (int i = 0; i < MistCurtain.Width; i++)
        {
            var p = start + across * i;
            int index = grid.ToIndex(p.x, p.y, p.z);
            var floor = WildfireTransportFieldState.Unpack(data.TransportFields[index]);
            ash += floor.Ash;
            int head = index + grid.Width * grid.Height;
            heat += PackedCell.Heat(data.Cells[index]) + PackedCell.Heat(data.Cells[head]);
            smoke += floor.Smoke + WildfireTransportFieldState.Unpack(data.TransportFields[head]).Smoke;
        }
        int flame = PackedCell.BurningLevel(data.Cells[grid.ToIndex(34, 23, 4)]);
        Debug.Log($"HILL tick={clock.LastTick} flame={flame} heat={heat} smoke={smoke} ash={ash} water={stock} present={tower.Staffed} cloud={tower.Cloud.Packed}");
        if (step == 20) FrameWatch.Screenshot(FileAt("street.png"));
        if (step < 80) return;
        tower.Tank.InventoryStockChanged -= WaterChanged;
        if (bellReturns) bellReturns.InventoryStockChanged -= ObserveReturns;
        checkpoint("end");
        quit();
    }
}
#endif
