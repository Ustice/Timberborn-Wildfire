using System;
using System.IO;
using System.Linq;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.GoodStackSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// A fresh Timberborn process owns the entire harvest. Observe the cut and
// each inventory handoff without simulating a worker or crediting goods.
internal sealed class GroveRecovery : IDisposable
{
    private const int Tile=110;
    private readonly TreeCuttingArea area;
    private readonly Vector3Int[] coordinates;
    private readonly Cuttable cut;
    private int ticks,cuts;
    private bool carried;

    internal GroveRecovery(TreeCuttingArea area,EntityRegistry entities,GroveSite site,GroveFuel fuel)
    {
        if (fuel[Tile]?.Damage!=PineDamage.Exhausted || !site.PriorDead[Tile] || area.CuttingArea.Any())
            throw new InvalidDataException("Expected a dead burned pine and no cutting orders");
        var tree=entities.GetEntity(site.Owners[Tile]);
        cut=tree.GetComponent<Cuttable>();
        var offer=cut.Yielder.Yield;
        if (offer.GoodId!="Log" || offer.Amount!=1 || tree.GetComponent<GoodStack>().Inventory.TotalAmountInStock!=0)
            throw new InvalidDataException($"Expected one standing log after reload, found {offer.Amount}");
        this.area=area;
        coordinates=new[]{site.Position(Tile)};
        cut.WasCut+=ObserveCut;
        try
        {
            area.AddCoordinates(coordinates);
            if (!area.HasYielder(coordinates[0])) throw new InvalidDataException("Missing standing timber");
        }
        catch { Dispose(); throw; }
        Debug.Log("GROVE recover marked 110 logs=1");
    }

    private void ObserveCut(object sender,EventArgs args) => cuts++;

    internal bool Tick(GroveTraffic traffic)
    {
        var (pile,cargo,flag)=traffic.Observe(++ticks);
        if (ticks>1200 || cuts>1 || pile+cargo+flag>1 || (cuts==0 && pile+cargo+flag!=0))
            throw new InvalidDataException($"Invalid harvest at tick {ticks}, cut={cuts} pile={pile} cargo={cargo} flag={flag}");
        if (cargo==1) carried=true;
        if (flag==0) return false;
        if (!carried || cuts!=1) throw new InvalidDataException("Missing cut or carrier");
        Debug.Log($"GROVE recovered 110 carried=1 flag=1 ticks={ticks}");
        return true;
    }

    public void Dispose()
    {
        if (cut) cut.WasCut-=ObserveCut;
        area.RemoveCoordinates(coordinates);
    }
}
