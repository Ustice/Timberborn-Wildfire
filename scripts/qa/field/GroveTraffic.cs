using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Timberborn.Beavers;
using Timberborn.BlockSystem;
using Timberborn.Carrying;
using Timberborn.TemplateSystem;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.GoodStackSystem;
using Timberborn.InventorySystem;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

// Disposable trace. Use the same transform that Character.Save serializes.
// Local numbers identify samples only within a run. No names or native IDs.
internal sealed class GroveTraffic : IDisposable
{
    private readonly Dictionary<Character,int> indices=new();
    private readonly Inventory[] piles;
    private readonly List<Inventory> stores=new();
#if RUNNER_DRILL
    private readonly List<Inventory> north=new();
    internal int AtNorth { get; private set; }
#endif
    private readonly StreamWriter file;
    private readonly Vector3Int origin;
    private readonly CharacterPopulation population;

    internal GroveTraffic(string path, CharacterPopulation population, EntityRegistry entities, GroveSite site)
    {
        this.population=population;
        piles=new Inventory[site.Extent.Count];
        var corner=site.Position(0);
        origin=new Vector3Int(corner.x,corner.y,site.Datum);
        for (int i=0;i<piles.Length;i++)
        {
            var id=site.Owners[i];
            if (id==Guid.Empty) continue;
            piles[i]=entities.GetEntity(id).GetComponent<GoodStack>().Inventory;
        }
        var post=entities.Entities.Single(e=>e.TryGetComponent(out BlockObject b) && b.Positioned &&
            b.Coordinates==new Vector3Int(25,16,4) && e.GetComponent<TemplateSpec>().TemplateName=="LumberjackFlag.Folktails");
        post.GetComponents<Inventory>(stores);
        if (stores.Count==0) throw new InvalidDataException("Expected lumberjack flag inventory");
        file=new StreamWriter(new FileStream(Path.Combine(path,"traffic.csv"),FileMode.CreateNew,FileAccess.Write,FileShare.Read));
        const string columns="step,beaver,x,y,height,logs,piles,flag,slowed,water";
#if RUNNER_DRILL
        var second=entities.Entities.SingleOrDefault(e=>e.TryGetComponent(out BlockObject b) && b.Positioned &&
            b.Coordinates==new Vector3Int(25,24,4) && e.GetComponent<TemplateSpec>().TemplateName=="LumberjackFlag.Folktails");
        if (second) second.GetComponents<Inventory>(north);
        file.WriteLine(columns+",north,post");
#else
        file.WriteLine(columns);
#endif
    }

    internal int AtFlag { get; private set; }

    internal (int OnSite,int Carried,int Delivered) Observe(int step)
    {
        int logs=0;
        foreach (var pile in piles)
            if (pile && pile.Enabled) logs+=pile.AmountInStock("Log");
        int flag=0;
        foreach (var store in stores) flag+=store.AmountInStock("Log");
#if RUNNER_DRILL
        int other=0;
        foreach (var store in north) other+=store.AmountInStock("Log");
        AtNorth=other;
#endif
        int carriedLogs=0;
        foreach (var actor in population.Characters)
        {
            if (!actor.Alive || !actor.TryGetComponent(out Beaver _)) continue;
            if (!indices.TryGetValue(actor,out int key))
            {
                key=indices.Count;
                indices.Add(actor,key);
            }
            Vector3 p=actor.Transform.position;
            var carrier=actor.GetComponent<GoodCarrier>();
            var cargo=carrier && carrier.IsCarrying ? carrier.CarriedGood.GoodAmount : default;
            int carried=cargo.GoodId=="Log" ? cargo.Amount : 0;
            carriedLogs+=carried;
            int water=cargo.GoodId=="Water" ? cargo.Amount : 0;
            int slowed=carrier && carrier.IsMovementSlowed ? 1 : 0;
            file.Write(FormattableString.Invariant($"{step},{key},{p.x-origin.x:R},{p.z-origin.y:R},{p.y-origin.z:R},{carried},{logs},{flag},{slowed},{water}"));
#if RUNNER_DRILL
            var job=actor.GetComponent<global::Timberborn.WorkSystem.Worker>()?.Workplace;
            var post=job ? job.GetComponent<BlockObject>().Coordinates.y : -1;
            file.Write($",{other},{post}");
#endif
            file.WriteLine();
        }
        AtFlag=flag;
        return (logs,carriedLogs,flag);
    }

    public void Dispose() => file.Dispose();
}
