using System;
using System.Collections.Generic;
using System.IO;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.SoilMoistureSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// Observe each pine's own dry-state component. Compare it to the soil service
// at the block's base so an event arriving one host tick late is visible.
internal sealed class GroveRoots : IDisposable
{
    private readonly ISoilMoistureService moisture;
    private readonly List<(int Tile, DryObject Dry, LivingNaturalResource Living, Vector3Int Base)> plants=new();
    private readonly byte[] previous;
    private readonly RootSupply[] supply;
    internal ReadOnlySpan<RootSupply> Supply => supply;
    private readonly StreamWriter changes;

    internal GroveRoots(string path,EntityRegistry registry,ISoilMoistureService moisture,GroveSite site)
    {
        this.moisture=moisture;
        previous=new byte[site.Extent.Count];
        supply=new RootSupply[site.Extent.Count];
        for (int i=0;i<previous.Length;i++)
        {
            var id=site.Owners[i];
            if (id==Guid.Empty || site.PriorDead[i]) continue;
            var tree=registry.GetEntity(id);
            var position=tree.GetComponent<BlockObject>().CoordinatesAtBaseZ;
            if (position!=site.Position(i) || !tree.TryGetComponent(out DryObject dry))
                throw new InvalidDataException($"Cannot locate pine roots at {i}");
            plants.Add((i,dry,tree.GetComponent<LivingNaturalResource>(),position));
        }
        changes=new StreamWriter(new FileStream(Path.Combine(path,"roots.csv"),FileMode.CreateNew,FileAccess.Write,FileShare.Read));
        changes.WriteLine("step,tile,alive,moist,soil");
    }

    internal void Observe(int step,GroveFuel fuel)
    {
        int hydrated=0,alive=0,mismatch=0,updates=0;
        foreach (var (tile,dry,living,position) in plants)
        {
            bool standing=fuel[tile]?.Remaining>0 && living && !living.IsDead;
            bool moist=standing && !dry.IsDry;
            bool soil=standing && moisture.SoilIsMoist(position);
            if (standing) alive++;
            supply[tile]=moist ? RootSupply.Full : default;
            if (moist) hydrated++;
            if (moist!=soil) mismatch++;
            byte state=(byte)(1+(standing ? 1 : 0)+(moist ? 2 : 0)+(soil ? 4 : 0));
            if (previous[tile]==state) continue;
            previous[tile]=state;
            changes.WriteLine($"{step},{tile},{standing},{moist},{soil}");
            updates++;
        }
        if (updates==0) return;
        changes.Flush();
        Debug.Log($"GROVE roots {step} hydrated={hydrated} living={alive} disagreements={mismatch}");
    }

    public void Dispose() => changes.Dispose();
}
