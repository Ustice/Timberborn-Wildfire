#if MIST_TRIAL
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.BehaviorSystem;
using Timberborn.CameraSystem;
using Timberborn.InventorySystem;
using Timberborn.PrioritySystem;
using Timberborn.WorkSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.Mist;

namespace Wildfire.Research;

public sealed partial class MistWatch
{
    private bool FollowRefill => modeName is "hill-route" or "hill-route-tank";

    private void WaterChanged(object sender, InventoryStockChangedEventArgs change)
    {
        // A delivery and the first spray can both occur between two field samples.
        Debug.Log($"HILL transfer={change.StockChangeType} water={tower.Tank.AmountInStock("Water")}");
    }

    private void StartHill(bool setup)
    {
        district.Prepare(modeName switch
        {
            "hill-recall" => "recall",
            "hill-settle" => "recalled",
            _ => "rejoin"
        });
        if (modeName is "hill-recall" or "hill-settle") district.FollowReturns(clock);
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
        }
        tower.Tank.InventoryStockChanged += WaterChanged;
        selection.Select(tower);
        camera.RestoreState(new CameraState(new Vector3(35, 4, 22), .4f, 8, 39));
        deadline = Time.realtimeSinceStartup + (FollowRefill ? 240 : 120);
        speed.ChangeSpeed(setup || modeName == "hill-settle" ? 3 : FollowRefill ? 2 : 1);
    }

    private string RefillStatus()
    {
        var worker = tower.GetComponent<Workplace>().AssignedWorkers.Single();
        int actor = clock.TrafficIndex(worker.GetComponent<BehaviorManager>());
        if (actor < 0) throw new InvalidDataException("Tower operator missing from traffic");
        var status = TowerStatus;
        bool waiting = status?.panel != null && status.worldBound.height > 0 &&
            status.resolvedStyle.display == DisplayStyle.Flex && status.text == loc.T("Wildfire.MistTower.NoRoute");
        if (waiting && !sawBlock) FrameWatch.Screenshot(FileAt("route.png"));
        sawBlock |= waiting;
        return $" actor={actor} waiting={waiting}";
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
        string refill = FollowRefill ? RefillStatus() : "";
        Debug.Log($"HILL tick={clock.LastTick} flame={flame} heat={heat} smoke={smoke} ash={ash} water={stock} present={tower.Staffed} cloud={tower.Cloud.Packed}{refill}");
        if (step == 20) FrameWatch.Screenshot(FileAt("street.png"));
        if (step < (modeName == "hill-settle" ? 240 : FollowRefill ? 160 : 80)) return;
        tower.Tank.InventoryStockChanged -= WaterChanged;
        checkpoint("end");
        quit();
    }
}
#endif
