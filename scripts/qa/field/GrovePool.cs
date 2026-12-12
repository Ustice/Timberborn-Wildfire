using System;
using Timberborn.WaterSystem;
using UnityEngine;

namespace Wildfire.Research;

// A paired water-quality test on one fixed patch. Only Timberborn decides
// which root zones become contaminated. The probe never sets soil values.
internal static class GrovePool
{
    internal static void Observe(GroveSite site,IThreadSafeWaterMap water,IWaterService service,int step,bool badwater)
    {
        var center=site.Position(103);
        if (step==0)
        {
            var walls=new[]{Vector3Int.left,Vector3Int.right,Vector3Int.up,Vector3Int.down};
            void Check(Vector3Int p)
            {
                if (!water.TryGetColumnFloor(p,out int floor) || floor!=p.z ||
                    water.ColumnCeiling(p)<p.z+2 || water.WaterDepth(p)>0)
                    throw new InvalidOperationException("Expected dry level ground at the test pool");
            }
            Check(center);
            foreach (var wall in walls) Check(center+wall);
            foreach (var wall in walls) service.AddFullObstacle(center+wall);
            if (badwater) service.AddContaminatedWater(center,.8f);
            else service.AddCleanWater(center,.8f);
        }
        if (step%40==0)
            Debug.Log(FormattableString.Invariant($"GROVE pool {step} {water.WaterDepth(center):R} {water.ColumnContamination(center):R}"));
    }
}
