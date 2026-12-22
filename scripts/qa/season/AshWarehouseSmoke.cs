using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Timberborn.Carrying;
using Timberborn.CharacterNavigation;
using Timberborn.GameDistricts;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Navigation;
using Timberborn.TimeSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;
using Wildfire.Timberborn.Simulation;

namespace Wildfire.Research;

// Obscure the warehouse that actually received the first reservation.
// Only the safety observation changes. Native hands, reservations and walks stay live.
public sealed class AshWarehouseSmoke(DistrictWatch district, FireSafetyField field, TimberbornFireRuntime runtime)
{
    private Inventory original, added, blocked;
    private bool redirected;

    internal void Prepare(Inventory store, string good)
    {
        original = store;
        var second = district.AddByRoad("SmallWarehouse.IronTeeth", new Vector3Int(49, 68, 16));
        added = second.GetComponentsAllocating<Inventory>().Single(i => i.ComponentName == "Stockpile");
        second.GetComponent<SingleGoodAllower>().Allow(good);
    }

    internal void Observe(AshHarvestExecutor worker, Action<string> checkpoint, SpeedManager speed, long revision)
    {
        if (revision < 3 || redirected) return;
        var reservation = worker.GetComponent<GoodReserver>().CapacityReservation;
        var current = reservation.Inventory;
        if (!current || current == blocked) return;
        if (current != original && current != added) throw new InvalidDataException("Unexpected ash destination");

        if (!blocked)
        {
            checkpoint("first");
            blocked = current;
            Obscure(Entrances(blocked));
        }
        else
        {
            var from = worker.GetComponent<Navigator>().CurrentAccessOrPosition();
            var picker = worker.GetComponent<Citizen>().AssignedDistrict.GetComponent<DistrictInventoryPicker>();
            var preferred = picker.ClosestInventoryWithCapacity(from, reservation.GoodAmount, out _);
            if (preferred != blocked || Entrances(blocked).Any(field.SafePosition) ||
                !Entrances(current).Any(p => field.SafeRoute(from, p, escaping: true)))
                throw new InvalidDataException("Expected a blocked first choice and a safe alternative");
            checkpoint("alternate");
            redirected = true;
        }
        speed.ChangeSpeed(2);
    }

    private static IEnumerable<Vector3> Entrances(Inventory store) =>
        store.GetComponentsAllocating<Accessible>().Where(a => a.ValidAccessible).SelectMany(a => a.Accesses);

    private void Obscure(IEnumerable<Vector3> points)
    {
        var cells = points.Select(p => Mathf.FloorToInt(p.x) + 128 * Mathf.FloorToInt(p.z) +
            128 * 128 * (Mathf.FloorToInt(p.y) + 1)).Distinct().ToArray();
        var member = typeof(TimberbornFireRuntime).GetField("_observedTransportReader",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (cells.Length == 0 || member?.GetValue(runtime) is not ITimberbornTransportFieldReader reader)
            throw new InvalidDataException("Missing ash delivery entrance or air observation");
        member.SetValue(runtime, new Plume(reader, cells));
    }

    private sealed class Plume(ITimberbornTransportFieldReader reader, int[] cells) : ITimberbornTransportFieldReader
    {
        public IReadOnlyList<uint> ReadTransportFields()
        {
            var copy = reader.ReadTransportFields().ToArray();
            if (copy.Length != 128 * 128 * 33) throw new InvalidDataException("Unexpected ash trial grid");
            var smoke = new WildfireTransportFieldState(0, 3, 0, 0, 0, false).Pack();
            foreach (var cell in cells) copy[cell] |= smoke;
            return copy;
        }
    }
}
