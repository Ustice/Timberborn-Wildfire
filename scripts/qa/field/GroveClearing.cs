using System;
using System.IO;
using System.Linq;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.GoodStackSystem;
using Timberborn.InventorySystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Playground;

namespace Wildfire.Research;

// A marked tree remains fuel until the host actually cuts it and hauls away
// its logs. An optional deadline lets the fire start during preparation.
internal sealed class GroveClearing : IDisposable
{
    private readonly TreeCuttingArea area;
    private readonly Vector3Int[] coordinates;
    private readonly Target[] targets;
    private readonly int? preparation;
    private int ticks;
    internal bool Complete { get; private set; }

    private sealed class Target : IDisposable
    {
        private readonly Cuttable cuttable;
        private readonly Inventory stack;
        public readonly int Tile;
        private bool cut;

        public Target(int tile,EntityComponent pine)
        {
            Tile=tile;
            cuttable=pine.GetComponent<Cuttable>();
            stack=pine.GetComponent<GoodStack>().Inventory;
            var offer=cuttable.Yielder.Yield;
            if (offer.GoodId!="Log" || offer.Amount!=2 || stack.TotalAmountInStock!=0)
                throw new InvalidDataException($"Expected two logs in the standing pine at {tile}");
            cuttable.WasCut+=OnCut;
        }

        private void OnCut(object sender,EventArgs args)
        {
            cut=true;
            Debug.Log($"GROVE cut {Tile}");
        }

        public bool Ready => cut && (!stack || !stack.Enabled || stack.TotalAmountInStock==0);
        public void Dispose()
        {
            if (cuttable) cuttable.WasCut-=OnCut;
        }
    }

    public GroveClearing(TreeCuttingArea area,EntityRegistry entities,GroveSite site,int[] tiles,int? preparation)
    {
        this.area=area;
        this.preparation=preparation;
        if (area.CuttingArea.Any()) throw new InvalidDataException("Expected no existing cutting orders");
        coordinates=tiles.Select(site.Position).ToArray();
        targets=new Target[tiles.Length];
        try
        {
            for (int j=0;j<tiles.Length;j++)
            {
                int tile=tiles[j];
                targets[j]=new Target(tile,entities.GetEntity(site.Owners[tile]));
            }
            area.AddCoordinates(coordinates);
            if (!coordinates.All(area.HasYielder)) throw new InvalidDataException("Missing standing pine");
            Debug.Log($"GROVE marked {string.Join(",",tiles)}");
        }
        catch { Dispose(); throw; }
    }

    // Sample the worker once per host tick. When work overlaps the fire,
    // positive timestamps identify the exchange about to start.
    public bool HoldClock(GroveVolume grove,GroveTraffic traffic)
    {
        ticks++;
        bool hold=preparation==null || ticks<=preparation.Value;
        var stock=traffic.Observe(hold ? -ticks : grove.Tick+GroveVolume.Interval);
        if (ticks>1200) throw new InvalidDataException("Native harvest did not finish within 720 game seconds");
        if (Complete || stock.OnSite!=0 || stock.Carried+stock.Delivered!=2*targets.Length) return hold;
        if (!targets.All(t=>t.Ready)) return hold;
        foreach (var target in targets)
        {
            if (grove.Tick==0) grove.Fuel.ClearBeforeStart(target.Tile);
            else grove.HarvestUnburned(target.Tile);
        }
        Complete=true;
        Debug.Log($"GROVE cleared {targets.Length} trees after {ticks} ticks");
        Debug.Log($"GROVE pickup before step {grove.Tick+1}");
        return hold;
    }

    internal bool Released => Complete && (preparation==null || ticks>=preparation.Value);

    public bool CancelIfBurning(GroveVolume grove)
    {
        if (Complete || preparation==null) return false;
        int tile=targets[0].Tile;
        if (grove.Fuel[tile].Damage==PineDamage.Intact) return false;
        Debug.Log($"GROVE cancelled {tile} at {grove.Tick}");
        return true;
    }

    public void Dispose()
    {
        area.RemoveCoordinates(coordinates);
        foreach (var target in targets) target?.Dispose();
    }
}
