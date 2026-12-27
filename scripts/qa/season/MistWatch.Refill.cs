#if MIST_TRIAL
using System;
using System.IO;
using System.Linq;
using Timberborn.Carrying;
using Timberborn.InventorySystem;
using Timberborn.WorkSystem;
using UnityEngine;
using UnityEngine.UIElements;
using Wildfire.Core;
using Wildfire.Timberborn.Mist;

namespace Wildfire.Research;

public sealed partial class MistWatch
{
    private bool refill, carrying, hold;
    private int refilled;
    private bool sawIncoming;

    // The panel refreshes independently of the simulation. Look for the two
    // notices together during the walk and let the delivery settle before checking again.
    private void CheckRefillPanel(int stock, int incoming)
    {
        var status = TowerStatus;
        var delivery = status?.parent?.Q<Label>("WildfireMistIncoming");
        static bool Visible(Label line) => line?.panel != null && line.worldBound.height > 0 &&
            line.resolvedStyle.display == DisplayStyle.Flex;
        bool holding = Visible(status) && status.text == loc.T("Wildfire.MistTower.Holding");
        if (stock == 0 && incoming > 0 && holding && Visible(delivery) &&
            delivery.text == loc.T("Wildfire.Warden.Incoming", incoming))
            sawIncoming = true;

        if (refilled > 0 && step == refilled + 4 && (!sawIncoming || !holding || Visible(delivery)))
            throw new InvalidDataException("Tower must show the booked refill alongside the reserve until delivery");
    }

    private int WaterInTransit()
    {
        foreach (var worker in tower.GetComponent<Workplace>().AssignedWorkers)
        {
            var goods = worker.GetComponent<GoodCarrier>();
            if (!goods.IsCarrying || goods.CarriedGood.GoodAmount.GoodId != "Water") continue;
            var reservation = worker.GetComponent<GoodReserver>().CapacityReservation;
            if (reservation.Inventory == tower.Tank) return goods.CarriedGood.GoodAmount.Amount;
        }
        return 0;
    }

    // The refill save starts just south of the crossing, after pickup.
    // Challenge the native route without moving the operator or changing stock.
    private Worker returningWorker;

    private void ObserveReturn(Action<string> save, Action quit)
    {
        if (!tower)
        {
            tower = entities.Entities.Select(e => e.GetComponent<MistTower>()).Single(t => t);
            returningWorker = tower.GetComponent<Workplace>().AssignedWorkers.Single();
            deadline = Time.realtimeSinceStartup + 100;
            speed.ChangeSpeed(1);
        }
        if (Time.realtimeSinceStartup > deadline) throw new InvalidDataException("Return trip timed out");
        if (field.Revision == revision) return;
        revision = field.Revision;
        var point = returningWorker.Transform.position;
        var data = IncidentWatch.ReadField(field);
        int smoke = 0, tainted = 0, sources = 0;
        for (int x = 26; x <= 28; x++)
        for (int y = 24; y <= 25; y++)
        {
            int at = grid.ToIndex(x, y, 4);
            if (PackedCell.Terrain(data.Cells[at]) != 0) continue;
            var gas = WildfireTransportFieldState.Unpack(data.TransportFields[at]);
            smoke += gas.Smoke;
            if (gas.SmokeContamination > 0) tainted += gas.Smoke;
            if (modeName == "return-smoke" && step < 10)
            {
                runtime.RegisterChange(new FireSimChange(at, SetSmoke: 6, SetSmokeContamination: 5));
                sources++;
            }
        }
        Debug.Log($"MIST return={step} tick={clock.CompletedSteps} cargo={WaterInTransit()} " +
            $"held={tower.Tank.ReservedCapacity("Water")} water={tower.Tank.AmountInStock("Water")} " +
            $"staffed={tower.Staffed} safe={field.SafePosition(point)} smoke={smoke} tainted={tainted} sources={sources}");
        if (step++ == 40)
        {
            save("final");
            quit();
        }
    }

    // Three pulses heat air at the outer end of the street. Keep the
    // entrance clear so the operator can still leave for the refill.
    private void HeatRoad(Vector3Int start, Vector3Int across)
    {
        var data = IncidentWatch.ReadField(field);
        for (int i = 4; i <= 6; i++)
        for (int y = 0; y <= 2; y++)
        for (int z = 1; z <= 3; z++)
        {
            var p = start + i * across;
            int at = grid.ToIndex(p.x, p.y + y, p.z + z);
            if (PackedCell.Fuel(data.Cells[at]) == 0 && PackedCell.Terrain(data.Cells[at]) == 0)
                runtime.RegisterChange(new FireSimChange(at, SetHeat: 15));
        }
    }

    private void ObserveRefill(Vector3Int start, Vector3Int across, int stock, Action<string> checkpoint, Action quit)
    {
        if (step > 120) throw new InvalidDataException("No mist refill");
        int incoming = tower.Tank.ReservedCapacity("Water");
        int cargo = WaterInTransit();
        var cells = IncidentWatch.ReadField(field).Cells;
        int heat = 0, wet = 0, peak = 0;
        for (int i = 0; i < MistCurtain.Width; i++)
        for (int z = 0; z <= 1; z++)
        {
            var p = start + i * across;
            var cell = cells[grid.ToIndex(p.x, p.y, p.z + z)];
            heat += PackedCell.Heat(cell);
            wet += PackedCell.Water(cell);
            peak = Math.Max(peak, (int)PackedCell.Heat(cell));
        }
        Debug.Log($"MIST refill={step} water={stock} reserved={incoming} cargo={cargo} staffed={tower.Staffed} state={tower.Cloud.Packed} reserve={tower.Reserve} heat={heat} peak={peak} wet={wet}");
        if (carrying) CheckRefillPanel(stock, incoming);
        if (hold)
        {
            if (stock != 3 || !tower.Staffed || tower.Cloud.Active)
                throw new InvalidDataException("High reserve control changed");
            if (step is 1 or 7 or 13) HeatRoad(start, across);
            if (step == 19) { checkpoint("held"); quit(); }
            return;
        }
        if (!carrying)
        {
            if (stock > 0)
            {
                if (step > 18) throw new InvalidDataException("Three heat pulses failed to empty the tank");
                if (step is 1 or 7 or 13) HeatRoad(start, across);
                return;
            }
            if (cargo == 0) return;
            if (incoming != 4 || cargo != 4 || tower.Cloud.Active)
                throw new InvalidDataException("Expected four water en route after three complete sprays");
            carrying = true;
            tower.SetReserve(200);
            checkpoint("carrying");
            speed.ChangeSpeed(3);
            return;
        }
        if (stock == 0) return;
        if (refilled == 0)
        {
            if (stock != 4 || incoming != 0 || cargo != 0)
                throw new InvalidDataException("Incomplete refill");
            if (!tower.Staffed) return;
            checkpoint("full");
            speed.ChangeSpeed(3);
            refilled = step;
        }
        if (step - refilled < 5)
        {
            if (tower.Cloud.Active || stock != 4) throw new InvalidDataException("Spent water below reserve");
            if (step == refilled) HeatRoad(start, across);
            return;
        }
        if (tower.Cloud.Active)
        {
            if (stock != 3 || tower.Reserve != 40) throw new InvalidDataException("Wrong spray after refill");
            checkpoint("spray");
            quit();
            return;
        }
        tower.SetReserve(40);
        if ((step - refilled) % 6 == 5) HeatRoad(start, across);
    }
}
#endif
