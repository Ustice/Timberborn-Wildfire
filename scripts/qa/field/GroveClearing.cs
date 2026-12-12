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

namespace Wildfire.Research;

// A marked tree remains fuel until the host actually cuts it and hauls away
// its logs. The trial freezes the ignition clock during this preparation.
internal sealed class GroveClearing : IDisposable
{
    private readonly TreeCuttingArea area;
    private readonly Vector3Int[] coordinates;
    private readonly Target[] targets;
    private int ticks;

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

    public GroveClearing(TreeCuttingArea area,EntityRegistry entities,GroveSite site,int[] tiles)
    {
        this.area=area;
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

    public bool Advance(GroveFuel fuel,GroveTraffic traffic)
    {
        ticks++;
        var stock=traffic.Observe(-ticks);
        if (ticks>1200) throw new InvalidDataException("Native harvest did not finish within 720 game seconds");
        if (stock.OnSite!=0 || stock.Carried+stock.Delivered!=2*targets.Length) return false;
        if (!targets.All(t=>t.Ready)) return false;
        foreach (var target in targets) fuel.ClearBeforeStart(target.Tile);
        Debug.Log($"GROVE cleared {targets.Length} trees after {ticks} ticks");
        return true;
    }

    public void Dispose()
    {
        area.RemoveCoordinates(coordinates);
        foreach (var target in targets) target?.Dispose();
    }
}
