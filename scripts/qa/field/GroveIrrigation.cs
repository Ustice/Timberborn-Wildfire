using System;
using System.Collections.Generic;
using System.IO;
using Timberborn.WaterSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// A reservoir in the old riverbed. The fixture starts dry. Only native
// soil transport can carry moisture across the bank to a pine's roots.
internal sealed class GroveIrrigation
{
    private readonly List<Vector3Int> cells=new();
    private readonly IThreadSafeWaterMap water;
    private readonly IWaterService service;
    private readonly GroveTank tank;
    private readonly PondOrder order;
    private readonly Vector3Int outlet;
    private bool burning;


    internal GroveIrrigation(GroveSite site,GroveFuel fuel,IThreadSafeWaterMap water,
                             IWaterService service,GroveTank tank,PondOrder order)
    {
        this.water=water;
        this.service=service;
        this.tank=tank;
        this.order=order;
        if (order is { Direct:true })
        {
            // The open plot has no artificial banks. Keep the nozzle fixed
            // even if the original pine burns through before the last pour.
            outlet=site.Position(order.OutletTile);
            if (fuel[order.OutletTile]==null || !water.TryGetColumnFloor(outlet,out int baseZ) ||
                baseZ!=outlet.z || water.WaterDepth(outlet)!=0)
                throw new InvalidDataException("Expected a dry tree at the spark");
            cells.Add(outlet);
            return;
        }
        var walls=new List<Vector3Int>();
        for (int y=8;y<=11;y++)
        for (int x=10;x<=14;x++)
        {
            bool bank=x==10 || x==14;
            bool end=y==8 || y==11;
            if (bank && end) continue;
            int i=x+y*site.Extent.Columns;
            var p=site.Position(i);
            if (!water.TryGetColumnFloor(p,out int floor) || floor!=p.z ||
                p.z>site.Datum || water.ColumnCeiling(p)<site.Datum+2 || water.WaterDepth(p)>0)
                throw new InvalidDataException($"Expected an empty riverbed at {p}");
            if (bank || end)
            {
                for (int level=p.z;level<site.Datum+2;level++) walls.Add(new Vector3Int(p.x,p.y,level));
            }
            else
            {
                if (p.z!=site.Datum || fuel[i]!=null) throw new InvalidDataException("Expected a clear pond");
                cells.Add(p);
            }
        }
        if (order!=null)
        {
            outlet=site.Position(order.OutletTile);
            if (!cells.Contains(outlet)) throw new InvalidDataException("Outlet outside the pond");
        }
        foreach (var p in walls) service.AddFullObstacle(p);
        if (order!=null || !tank.TrySupply(cells.Count)) return;
        foreach (var p in cells) service.AddCleanWater(p,1);
    }

    internal bool SpentAndDry()
    {
        if (order==null || !order.Finished) return false;
        foreach (var p in cells) if (water.WaterDepth(p)!=0) return false;
        return true;
    }

    internal void ReportFire(int active)=>burning=active>0;

    private bool Deliver()=>tank.TryBucket(service,outlet);

    internal void Observe(int step)
    {
        if (order!=null)
        {
            int tick=step/4;
            bool due=order.Next==tick;
            order.Advance(tick,burning,Deliver);
            if (due) Debug.Log($"GROVE pond delivery tick={tick} delivered={order.Delivered} denied={order.Denied} tile={order.OutletTile}");
        }
        if (step%40!=0 && step!=4) return;
        double volume=0;
        foreach (var p in cells) volume+=water.WaterDepth(p);
        Debug.Log(FormattableString.Invariant($"GROVE irrigation {step} {volume:R}"));
    }
}
