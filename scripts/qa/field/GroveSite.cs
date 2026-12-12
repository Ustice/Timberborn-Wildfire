using System;
using System.IO;
using System.Collections.Generic;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Cutting;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.TemplateSystem;
using Timberborn.TerrainSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// Map-local fixture coordinates are x,y,elevation. Unity uses x,elevation,y.
internal sealed class GroveSite
{
    private readonly EntityRegistry entities;
    private readonly Vector3Int origin;
    private readonly Guid[] owners;
    private readonly HashSet<int> hostDeaths=new();
    private readonly bool[] settled,priorDead;
    private readonly SalvageDelay delay;
    private readonly List<int> pending=new();
    private int deaths, alreadyDead;

    public bool LivingPatch { get; }
    public GroveExtent Extent { get; }
    public Vector3 Center => new(origin.x+Extent.Columns/2,origin.z+2,origin.y+Extent.Rows/2);

    public GroveSite(EntityRegistry entities, bool livingPatch, SalvageDelay delay=null, bool forest=false)
    {
        this.entities=entities;
        this.delay=delay;
        LivingPatch=livingPatch;
        Extent=forest ? GroveTrial.ForestExtent : GroveExtent.Standard;
        owners=new Guid[Extent.Count];
        settled=new bool[Extent.Count];
        priorDead=new bool[Extent.Count];
        origin=forest ? new Vector3Int(26,0,3) : livingPatch ? new Vector3Int(34,2,3) : new Vector3Int(16,0,4);
    }

    public int Datum => origin.z;

    public Vector3Int Position(int index) => new(
        origin.x+index%Extent.Columns,origin.y+index/Extent.Columns,
        terrainHeights==null ? Datum : terrainHeights[index]);

    public ReadOnlySpan<Guid> Owners => owners;
    public ReadOnlySpan<bool> PriorDead => priorDead;

    private int[] terrainHeights;
    private bool ridgePines;
    internal bool GroundAt(int tile) => terrainHeights==null || terrainHeights[tile]>0;

    // The flat experiments ignore all other elevations. The terrain trial uses
    // the topmost surface, never the contents of a cave or a later earthwork.
    internal int[] ReadHeights(ITerrainService terrain,bool includeRidge)
    {
        ridgePines=includeRidge;
        if (!LivingPatch) throw new InvalidOperationException("Expected the original living stand");
        var heights=new int[Extent.Count];
        for (int i=0;i<heights.Length;i++)
        {
            var column=Position(i);
            column.z=terrain.MaxTerrainHeight-1;
            heights[i]=terrain.GetTerrainHeightBelow(column);
        }
        terrainHeights=heights;
        Debug.Log($"GROVE heights {string.Join(",",terrainHeights)}");
        return terrainHeights;
    }

    public int BindIncident(GroveFuel fuel,Guid[] saved,bool[] prior,int harvested)
    {
        if (fuel.Extent.Columns!=Extent.Columns || fuel.Extent.Rows!=Extent.Rows ||
            saved.Length!=owners.Length || prior.Length!=owners.Length)
            throw new InvalidDataException("Wrong incident footprint");
        int count=0;
        for (int i=0;i<saved.Length;i++)
        {
            if (i==harvested)
            {
                if (saved[i]==Guid.Empty || prior[i] || fuel[i]!=null)
                    throw new InvalidDataException("Harvest and checkpoint disagree");
                owners[i]=saved[i];
                if (!Original(i).IsDead || !entities.GetEntity(saved[i]).GetComponent<Cuttable>().Yielder.IsYieldRemoved)
                    throw new InvalidDataException("Expected the original harvested stump");
                Debug.Log($"GROVE confirmed harvest {i}");
                continue;
            }
            if ((saved[i]==Guid.Empty)!=(fuel[i]==null))
                throw new InvalidDataException("Fire and pine layout disagree");
            if (saved[i]==Guid.Empty) continue;
            owners[i]=saved[i];
            bool exhausted=fuel[i].Damage==PineDamage.Exhausted;
            priorDead[i]=prior[i];
            // Preserve the exhausted record even if a new sapling occupies
            // the cell. It no longer owns a native mortality action.
            if (exhausted && !entities.GetEntity(saved[i]))
                Debug.Log($"GROVE retired exhausted owner {i} during fire");
            else if (Original(i).IsDead!=(prior[i] || exhausted))
                throw new InvalidDataException($"Native mortality differs at {i}");
            settled[i]=exhausted;
            if (exhausted) alreadyDead++;
            count++;
        }
        Debug.Log($"GROVE bound {count} original pines, {alreadyDead} previously exhausted");
        return count;
    }

    public string CaptureScars(GroveFuel fuel) => GroveScars.Capture(fuel,owners);

    public int RestoreScars(GroveFuel fuel, string payload)
    {
        var scars=GroveScars.Read(payload,Extent.Count);
        int total=scars.Count;
        int trees=Populate(fuel,true,false,scars,out int harvestedScars);
        total-=harvestedScars;
        // Native growth can replace a burned pine before we save. Only
        // retire exhausted owners that have actually left the registry.
        foreach (var entry in scars)
        {
            if (entry.Value.Remaining!=0 || entities.GetEntity(entry.Key))
                throw new InvalidDataException("Missing living scar or moved pine in the trial");
        }
        if (scars.Count>0) Debug.Log($"GROVE retired {scars.Count} absent exhausted owners");
        total-=scars.Count;
        double spent=0;
        for (int i=0;i<owners.Length;i++) spent+=fuel[i]?.Spent ?? 0;
        Debug.Log(FormattableString.Invariant($"GROVE scars restored {total} spent={spent:F6} trees={trees}"));
        return trees;
    }

    public int Populate(GroveFuel fuel, bool native, bool restored) => Populate(fuel,native,restored,null,out _);

    private int Populate(GroveFuel fuel, bool native, bool restored, Dictionary<Guid,PineScar> scars,
        out int harvestedScars)
    {
        harvestedScars=0;
        int count=0, dead=0, growing=0, stumps=0;
        double initialFuel=0;
        foreach (var entity in entities.Entities)
        {
            if (!entity.TryGetComponent(out BlockObject block) || !block.Positioned || block.IsPreview) continue;
            var c=block.Coordinates-origin;
            if ((!ridgePines && c.z!=0) || c.x<1 || c.x>=Extent.Columns-1 || c.y<1 || c.y>=Extent.Rows-1) continue;
            if (entity.GetComponent<TemplateSpec>().TemplateName!="Pine") continue;
            int i=c.x+c.y*Extent.Columns;
            if (owners[i]!=Guid.Empty || entity.EntityId==Guid.Empty)
                throw new InvalidDataException("Missing or duplicate pine identity");
            if (block.Coordinates!=Position(i))
                throw new InvalidDataException("Expected a pine on the sampled surface");
            // A mature harvested pine can remain in the registry with growth 1.
            // A zero cuttable yield leaves no standing wood. Keep an exhausted
            // fire scar for its history but never give a stump fresh fuel.
            if (native && !restored && entity.GetComponent<Cuttable>().Yielder.IsYieldRemoved)
            {
                if (!entity.GetComponent<LivingNaturalResource>().IsDead)
                    throw new InvalidDataException("Living pine with no standing yield");
                if (scars==null || !scars.TryGetValue(entity.EntityId,out var old) || old.Remaining>0)
                {
                    if (scars!=null && scars.Remove(entity.EntityId)) harvestedScars++;
                    stumps++;
                    Debug.Log($"GROVE stump {i}");
                    continue;
                }
            }
            owners[i]=entity.EntityId;
            if (restored)
            {
                if (fuel[i]==null) throw new InvalidDataException("Saved pine layout changed");
            }
            else if (native)
            {
                var growable=entity.GetComponent<Growable>();
                var living=entity.GetComponent<LivingNaturalResource>();
                float growth=growable.IsGrown ? 1f : growable.GrowthProgress;
                priorDead[i]=living.IsDead;
                var state=TreeFuel.InitialPine(growth,living.IsDead);
                if (scars!=null && scars.TryGetValue(entity.EntityId,out var scar))
                {
                    if (scar.Remaining==0 && !living.IsDead)
                        throw new InvalidDataException("Exhausted original tree is still alive");
                    state=scar.Reapply(growth,living.IsDead);
                    settled[i]=scar.Remaining==0;
                    scars.Remove(entity.EntityId);
                    Debug.Log(FormattableString.Invariant($"GROVE scar tile={i} initial={state.Initial:R} remaining={state.Remaining:R}"));
                }
                else if (scars!=null)
                    Debug.Log(FormattableString.Invariant($"GROVE fresh tile={i} growth={growth:R} available={state.Remaining:R} dead={living.IsDead}"));
                fuel.Restore(c.x,c.y,state);
                if (living.IsDead) dead++;
                if (growth<1) growing++;
                initialFuel+=state.Remaining;
            }
            else fuel.Plant(c.x,c.y);
            count++;
        }
        int expected=Extent==GroveTrial.ForestExtent ? 140 : ridgePines ? 66 : LivingPatch ? 59 : 47;
        if ((scars==null ? count!=expected : count+stumps<expected) || fuel[Extent==GroveTrial.ForestExtent ? GroveTrial.ForestIndex(67) : 67]==null)
            throw new InvalidDataException($"Expected {expected} pines with ignition tile. Found {count}.");
        for (int i=0; i<owners.Length; i++)
            if (fuel[i]!=null && owners[i]==Guid.Empty) throw new InvalidDataException("Orphaned fuel");
        if (native && !restored)
            Debug.Log($"GROVE native dead={dead} immature={growing} fuel={initialFuel:F6}");
        return count;
    }

    public void ReportCutoff(GroveFuel fuel)
    {
        var caught=new List<int>();
        for (int i=0;i<owners.Length;i++)
            if (fuel[i]?.Spent>0) caught.Add(i);
        Debug.Log($"GROVE cutoff {string.Join(" ",caught)}");
    }

    public void Report(GroveFuel fuel)
    {
        int intact=0, scorched=0, exhausted=0;
        for (int i=0; i<owners.Length; i++)
        {
            switch (fuel[i]?.Damage)
            {
                case PineDamage.Intact: intact++; break;
                case PineDamage.Scorched: scorched++; break;
                case PineDamage.Exhausted: exhausted++; break;
            }
        }
        Debug.Log($"GROVE outcome intact={intact} scorched={scorched} exhausted={exhausted} deaths={deaths} alreadyDead={alreadyDead}");
    }

    private LivingNaturalResource Original(int i)
    {
        var tree=entities.GetEntity(owners[i]);
        if (!tree || tree.Deleted || !tree.Initialized || tree.EntityId!=owners[i] ||
            !tree.TryGetComponent(out BlockObject block) || !block.Positioned || block.IsPreview ||
            block.Coordinates!=Position(i) || tree.GetComponent<TemplateSpec>().TemplateName!="Pine")
            throw new InvalidDataException($"Original pine lost at {i}");
        return tree.GetComponent<LivingNaturalResource>();
    }

    // Separate deaths observed before the fire acts from the ones it requests.
    // The host may kill a standing pine while the solver still sees fuel.
    internal void ObserveHostDeaths(int step)
    {
        for (int i=0;i<owners.Length;i++)
        {
            if (owners[i]==Guid.Empty || settled[i] || hostDeaths.Contains(i)) continue;
            if (!Original(i).IsDead) continue;
            hostDeaths.Add(i);
            Debug.Log($"GROVE host-death {step} {i}");
        }
    }

    // This intentionally changes the disposable living stand. Never find a
    // replacement by tile if the original pine was cut or otherwise removed.
    public void ApplyMortality(GroveFuel fuel, int tick, bool fell)
    {
        if (!LivingPatch) throw new InvalidOperationException("Expected living fixture");
        for (int i=0; i<owners.Length; i++)
        {
            if (settled[i] || fuel[i]?.Damage!=PineDamage.Exhausted) continue;
            var living=Original(i);
            settled[i]=true;
            if (living.IsDead)
            {
                alreadyDead++;
                continue;
            }
            living.Die();
            if (!living.IsDead) throw new InvalidOperationException($"Death did not persist at {i}");
            Debug.Log($"GROVE death {tick} {i} {++deaths}");
#if STANDING_SALVAGE
            StandingSalvage.Damage(entities.GetEntity(owners[i]),i);
#endif
            if (fell) pending.Add(i);
        }
        if (delay!=null && !delay.Observe(tick,fuel)) return;
        foreach (int i in pending)
        {
            // A job or a sapling may have replaced the dead tree while
            // we waited. Never use another tree at the same coordinates.
            var tree=entities.GetEntity(owners[i]);
            if (!tree || tree.Deleted) continue;
            if (Original(i).IsDead && FallenPine.TryFell(tree))
                Debug.Log($"GROVE fallen {tick} {i}");
        }
        pending.Clear();
    }
}
