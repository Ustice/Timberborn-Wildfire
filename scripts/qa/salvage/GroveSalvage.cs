using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bindito.Core;
using Timberborn.BlockSystem;
using Timberborn.CameraSystem;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Forestry;
using Timberborn.Goods;
using Timberborn.GoodStackSystem;
using Timberborn.GameSaveRuntimeSystem;
using Timberborn.InventorySystem;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.Persistence;
using Timberborn.SingletonSystem;
using Timberborn.TemplateSystem;
using Timberborn.TickSystem;
using Timberborn.TimeSystem;
using Timberborn.WorldPersistence;
using UnityEngine;
using Wildfire.Core;

namespace Wildfire.Research;

[Context("Game")]
public sealed class SalvageConfiguration : Configurator
{
    protected override void Configure() => Bind<GroveSalvage>().AsSingleton();
}

// Aftermath lab. Designate a cutting area once, then only observe the settlement.
public sealed class GroveSalvage(GameLoader loader, SpeedManager speed, CameraService camera,
    EntityRegistry entities, TreeCuttingArea area, ISingletonLoader saves,
    Ticker ticker, GameSaver gameSaver) : ILoadableSingleton, ISaveableSingleton,
    ITickableSingleton, IUpdatableSingleton
{
    private readonly string path=Environment.GetEnvironmentVariable("FIELD_DIR");
    private static readonly SingletonKey Section=new("WildfireGroveResearch");
    private static readonly PropertyKey<string> Scars=new("LivingScarsV1");
    private string scars;
    private int frames, tick, cuts, initial;
    private bool finished;
    private readonly List<Inventory> stores=new();
    private int Logs => stores.Sum(i=>i.AmountInStock("Log"));

    public void Load()
    {
        if (loader.LoadedSave?.SaveName=="QA-Grove44-Disposable" && !string.IsNullOrEmpty(path) &&
            saves.TryGetSingleton(Section,out var state) && state.Has(Scars))
            scars=state.Get(Scars);
    }

    public void Save(ISingletonSaver saver)
    {
        if (scars!=null) saver.GetSingleton(Section).Set(Scars,scars);
    }

    // A reduction in native cuttable yield fells the tree. The remainder
    // must be accounted for in the on-site inventory instead of the tree.
    private void FallenLog()
    {
        const int index=101;
        if (area.CuttingArea.Any()) throw new InvalidDataException("Expected no cutting area");
        var site=new GroveSite(entities,true);
        var fuel=new GroveFuel();
        site.RestoreScars(fuel,scars);
        var tree=entities.GetEntity(site.Owners[index]);
        if (fuel[index].Damage!=PineDamage.Exhausted || !tree.GetComponent<LivingNaturalResource>().IsDead)
            throw new InvalidDataException("Expected exhausted original pine");
        var cut=tree.GetComponent<Cuttable>();
        var pile=tree.GetComponent<GoodStack>().Inventory;
        var offer=cut.Yielder.Yield;
        int logs=pile.AmountInStock("Log");
        if (offer.GoodId!="Log") throw new InvalidDataException("Expected log yield");
        if (offer.Amount==2 && logs==0)
        {
            cut.WasCut+=(_,_)=>cuts++;
            cut.Yielder.DecreaseYield(new GoodAmount("Log",1));
            if (cuts!=1) throw new InvalidDataException("Expected a native cut");
        }
        else if (offer.Amount!=0 || logs!=1)
            throw new InvalidDataException("Expected one uncollected log");
        Debug.Log($"SALVAGE fall original={offer.Amount} pile={logs} cuts={cuts} remaining={cut.Yielder.Yield.Amount} stacked={pile.AmountInStock("Log")}");
        if (!cut.Yielder.IsYieldRemoved || pile.AmountInStock("Log")!=1)
            throw new InvalidDataException("Missing fallen log");
    }

    private void Mark()
    {
        var site=new GroveSite(entities,true);
        var fuel=new GroveFuel();
        site.RestoreScars(fuel,scars);
        var positions=new List<Vector3Int>();
        for (int i=0;i<GroveFuel.Count;i++)
        {
            if (fuel[i]?.Damage!=PineDamage.Exhausted) continue;
            var tree=entities.GetEntity(site.Owners[i]);
            if (!tree.GetComponent<LivingNaturalResource>().IsDead)
                throw new InvalidDataException("Expected a dead tree");
            var cut=tree.GetComponent<Cuttable>();
            var y=cut.Yielder;
            Debug.Log($"SALVAGE offer {i} yielding={y.IsYielding} {y.Yield.GoodId} {y.Yield.Amount}");
            int tile=i;
            cut.WasCut+=(_,_)=>Debug.Log($"SALVAGE cut {tick} {tile} {++cuts}");
            positions.Add(site.Position(i));
        }
        var post=entities.Entities.Single(e=>e.TryGetComponent(out BlockObject b) && b.Positioned &&
            b.Coordinates==new Vector3Int(25,16,4) && e.GetComponent<TemplateSpec>().TemplateName=="LumberjackFlag.Folktails");
        post.GetComponents<Inventory>(stores);
        Debug.Log($"SALVAGE inventories {string.Join(",",stores.Select(i=>i.ComponentName))}");
        initial=Logs;
        if (stores.Count==0 || positions.Count==0) throw new InvalidDataException("Expected flag and burned trees");
        if (area.CuttingArea.Any())
        {
            if (initial!=2 || !new HashSet<Vector3Int>(area.CuttingArea).SetEquals(positions))
                throw new InvalidDataException("Expected one delivery and an unchanged cutting area");
        }
        else
        {
            if (initial!=0) throw new InvalidDataException("Expected an empty flag");
            area.AddCoordinates(positions);
        }
        Debug.Log($"SALVAGE area {area.CuttingArea.Count()} selected={area.YieldersInArea.Count()}");
        camera.RestoreState(new CameraState(site.Center+new Vector3(-5,0,5),-1.75f,0,45));
        speed.ChangeSpeed(3);
    }

    public void Tick()
    {
        if (!finished && stores.Count>0 && ++tick%100==0)
            Debug.Log($"SALVAGE tick {tick} cuts={cuts}");
    }

    public void UpdateSingleton()
    {
        if (finished || loader.LoadedSave?.SaveName!="QA-Grove44-Disposable" || string.IsNullOrEmpty(path)) return;
        try
        {
            if (++frames<60) { speed.ChangeSpeed(0); return; }
            if (scars==null) throw new InvalidDataException("Expected an exported fire aftermath");
            if (File.Exists(Path.Combine(path,"fallen-log"))) FallenLog();
            else
            {
                if (frames==60) Mark();
                if (tick<1200 && Logs<=initial) return;
            }
            speed.ChangeSpeed(0);
            finished=true;
            ticker.FinishFullTick();
            Debug.Log($"SALVAGE finish {tick} cuts={cuts} logs={Logs}");
            using var stream=new FileStream(Path.Combine(path,"harvest.timber"),FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None);
            gameSaver.SaveWithoutFinishingTick(stream);
        }
        catch (Exception e) { finished=true; Debug.LogException(e); }
        if (finished) Debug.Log("STAND done");
    }
}
