using System;
using System.IO;
using Timberborn.BlockSystem;
using Timberborn.EntitySystem;
using Timberborn.Growing;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.TemplateSystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// Map-local fixture coordinates are x,y,elevation. Unity uses x,elevation,y.
internal sealed class GroveSite
{
    private readonly EntityRegistry entities;
    private readonly Vector3Int origin;
    private readonly Guid[] owners = new Guid[GroveFuel.Count];
    private readonly bool[] settled = new bool[GroveFuel.Count];
    private int deaths, alreadyDead;

    public bool LivingPatch { get; }
    public Vector3 Center => new(origin.x+8,origin.z+2,origin.y+4);

    public GroveSite(EntityRegistry entities, bool livingPatch)
    {
        this.entities=entities;
        LivingPatch=livingPatch;
        origin=livingPatch ? new Vector3Int(34,2,3) : new Vector3Int(16,0,4);
    }

    public Vector3Int Position(int index) =>
        origin + new Vector3Int(index%GroveFuel.Width,index/GroveFuel.Width,0);

    public int Populate(GroveFuel fuel, bool native, bool restored)
    {
        int count=0, dead=0, growing=0;
        double initialFuel=0;
        foreach (var entity in entities.Entities)
        {
            if (!entity.TryGetComponent(out BlockObject block) || !block.Positioned || block.IsPreview) continue;
            var c=block.Coordinates-origin;
            if (c.z!=0 || c.x<1 || c.x>14 || c.y<1 || c.y>6) continue;
            if (entity.GetComponent<TemplateSpec>().TemplateName!="Pine") continue;
            int i=c.x+c.y*GroveFuel.Width;
            if (owners[i]!=Guid.Empty || entity.EntityId==Guid.Empty)
                throw new InvalidDataException("Missing or duplicate pine identity");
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
                var state=TreeFuel.InitialPine(growth,living.IsDead);
                fuel.Restore(c.x,c.y,state);
                if (living.IsDead) dead++;
                if (growth<1) growing++;
                initialFuel+=state.Remaining;
            }
            else fuel.Plant(c.x,c.y);
            count++;
        }
        int expected=LivingPatch ? 59 : 47;
        if (count!=expected || fuel[67]==null)
            throw new InvalidDataException($"Expected {expected} pines with ignition tile. Found {count}.");
        for (int i=0; i<owners.Length; i++)
            if (fuel[i]!=null && owners[i]==Guid.Empty) throw new InvalidDataException("Orphaned fuel");
        if (native && !restored)
            Debug.Log($"GROVE native dead={dead} immature={growing} fuel={initialFuel:F6}");
        return count;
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

    // This intentionally changes the disposable living stand. Never find a
    // replacement by tile if the original pine was cut or otherwise removed.
    public void ApplyMortality(GroveFuel fuel, int tick)
    {
        if (!LivingPatch) throw new InvalidOperationException("Expected living fixture");
        for (int i=0; i<owners.Length; i++)
        {
            if (settled[i] || fuel[i]?.Damage!=PineDamage.Exhausted) continue;
            var tree=entities.GetEntity(owners[i]);
            if (!tree || tree.Deleted || !tree.Initialized || tree.EntityId!=owners[i] ||
                !tree.TryGetComponent(out BlockObject block) || !block.Positioned || block.IsPreview ||
                block.Coordinates!=Position(i) || tree.GetComponent<TemplateSpec>().TemplateName!="Pine")
                throw new InvalidDataException($"Original pine lost at {i}");
            var living=tree.GetComponent<LivingNaturalResource>();
            settled[i]=true;
            if (living.IsDead)
            {
                alreadyDead++;
                continue;
            }
            living.Die();
            if (!living.IsDead) throw new InvalidOperationException($"Death did not persist at {i}");
            Debug.Log($"GROVE death {tick} {i} {++deaths}");
        }
    }
}
