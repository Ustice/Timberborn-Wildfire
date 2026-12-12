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

    internal GroveIrrigation(GroveSite site,GroveFuel fuel,IThreadSafeWaterMap water,
                             IWaterService service,GroveTank tank)
    {
        this.water=water;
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
        foreach (var p in walls) service.AddFullObstacle(p);
        if (!tank.TrySupply(cells.Count)) return;
        foreach (var p in cells) service.AddCleanWater(p,1);
    }

    internal void Observe(int step)
    {
        if (step%40!=0 && step!=4) return;
        double volume=0;
        foreach (var p in cells) volume+=water.WaterDepth(p);
        Debug.Log(FormattableString.Invariant($"GROVE irrigation {step} {volume:R}"));
    }
}
