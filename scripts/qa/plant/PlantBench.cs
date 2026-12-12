using System.Reflection;
using System.Runtime.Serialization;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockSystem;
using Timberborn.Carrying;
using Timberborn.Cutting;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.GoodStackSystem;
using Timberborn.Growing;
using Timberborn.InventorySystem;
using Timberborn.NaturalResourcesLifecycle;
using Timberborn.ReservableSystem;
using Timberborn.TemplateSystem;
using Timberborn.SerializationSystem;
using Timberborn.TimeSystem;
using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using Timberborn.Yielding;
using UnityEngine;
using Wildfire.Timberborn.Compatibility;

namespace Wildfire.Research;

public static class PlantBench
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private static T Empty<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private static void Set(object holder,string name,object value)
    {
        var field=holder.GetType().GetField(name,Private) ?? typeof(BaseComponent).GetField(name,Private);
        if (field==null) throw new MissingFieldException(holder.GetType().FullName,name);
        field.SetValue(holder,value);
    }
    private static void Bind(GameObject host, params object[] parts)
    {
        // Keep Timberborn's real type lookup and Unity object liveness. Only
        // the cached associations normally built by the template factory are
        // supplied here. The fixture has no scene, map, movement or jobs.
        var assembly=typeof(BaseComponent).Assembly;
        var cacheType=assembly.GetType("Timberborn.BaseComponentSystem.ComponentCache",true);
        object cache=FormatterServices.GetUninitializedObject(cacheType);
        Set(cache,"<CachedGameObject>k__BackingField",host);
        Set(cache,"<CachedTransform>k__BackingField",host.transform);
        Set(cache,"_components",parts.ToList());
        var map=Activator.CreateInstance(assembly.GetType("Timberborn.BaseComponentSystem.TypeIndexMap",true));
        var list=cacheType.GetProperty("AllComponents").GetValue(cache);
        foreach (var type in parts.Select(c=>c.GetType()).Append(typeof(INamedComponent)).Distinct())
            map.GetType().GetMethod("CacheType").MakeGenericMethod(type).Invoke(map,new[]{list});
        Set(cache,"_typeIndexMap",map);
        foreach (var part in parts.OfType<BaseComponent>()) Set(part,"_componentCache",cache);
    }
    private sealed class Pine : IDisposable
    {
        private readonly GameObject host = new("Pine");
        internal readonly Yielder wood;
        internal readonly Cuttable cut = Empty<Cuttable>();
        internal readonly BlockObject block = Empty<BlockObject>();
        internal readonly Inventory pile = Empty<Inventory>();
        internal readonly LivingNaturalResource plant = new();
        internal readonly GoodCarrier carrier = Empty<GoodCarrier>();
        internal readonly YielderRemover worker;
        internal readonly EntityComponent entity = Empty<EntityComponent>();
        internal readonly TimberbornCuttableYieldLoadCorrection correction = new();
        internal int cuts;
        internal Pine(Guid id, bool mature=true)
        {
            var registry=new EntityRegistry();
            Set(entity,"<EntityId>k__BackingField",id);
            var goods=(IGoodService)FormatterServices.GetUninitializedObject(typeof(GoodAmount).Assembly.GetType("Timberborn.Goods.GoodService",true));
            Set(goods,"_goodSpecsById",new Dictionary<string,GoodSpec>{ ["Log"]=new GoodSpec { Id="Log" } });
            var serializer=new GoodAmountSerializer(new SerializedGoodValueSerializer(goods));
            var cargoType=typeof(GoodCarrier).Assembly.GetType("Timberborn.Carrying.CarriedGoodSerializer",true);
            Set(carrier,"_carriedGoodSerializer",Activator.CreateInstance(cargoType,serializer));
            wood=new Yielder(serializer);
            worker=new YielderRemover(serializer,new ReferenceSerializer(registry));
            Set(worker,"_goodCarrier",carrier);
            var tree=new TemplateSpec { TemplateName="Pine" };
            var yieldSpec=new YielderSpec { YielderComponentName="Cuttable", Yield=new GoodAmountSpec {Id="Log",Amount=2} };
            var spec=new CuttableSpec { Yielder=yieldSpec };
            var reserve=new Reservable();
            wood.Initialize(yieldSpec,spec.PersistYield,new GoodAmount("Log",2),null,"Cut");
            Set(wood,"<Reservable>k__BackingField",reserve);
            Set(wood,"<Enabled>k__BackingField",mature);
            var stack=Empty<GoodStack>();
            Set(pile,"_storage",new GoodRegistry());
            Set(stack,"<Inventory>k__BackingField",pile);
            var grow=Empty<Growable>();
            var triggerType=typeof(ITimeTrigger).Assembly.GetType("Timberborn.TimeSystem.TimeTrigger",true);
            var trigger=Activator.CreateInstance(triggerType,null,null,(Action)(()=>{}),5f);
            if (mature) triggerType.GetMethod("Finish").Invoke(trigger,null);
            Set(grow,"_timeTrigger",trigger);
            Bind(host,entity,tree,wood,spec,reserve,cut,block,plant,stack,grow,correction);
            registry.AddEntity(entity);
            cut.Awake();
            correction.Awake();
            cut.WasCut+=(_,_)=>cuts++;
        }
        public void Dispose() => UnityEngine.Object.DestroyImmediate(host);
    }

    private static void Require(bool result,string message)
    {
        if (!result) throw new InvalidDataException(message);
    }

    private enum Case { Control, Burned, Committed }
    private static int Logs(Case test) => test==Case.Burned ? 1 : 2;

    private static void Prepare(string file,Case test)
    {
        using var source=new Pine(Guid.NewGuid());
        source.cut.PostInitializeEntity();
        if (test==Case.Committed) source.worker.ReserveForRemoval(source.wood,source.wood.Yield);
        if (test!=Case.Control)
        {
            source.plant.Die();
            StandingSalvage.Damage(source.entity,110);
        }
        Require(source.wood.Yield.Amount==Logs(test) && source.cuts==0 && source.pile.TotalAmountInStock==0,
            "Unexpected harvest during fire");
        if (test!=Case.Committed) source.worker.ReserveForRemoval(source.wood,source.wood.Yield);
        Require(source.wood.Reservable.Reserved,"Reservation missing");
        Save(source,Guid.NewGuid(),file);
        Debug.Log($"BENCH {test} saved logs={Logs(test)} reserved=true cuts={source.cuts} loose={source.pile.TotalAmountInStock}");
    }

    private static void Save(Pine source,Guid workerId,string file)
    {
        var world=new SerializedWorld(global::Timberborn.Versioning.Version.Create("1.1.2.9-2ca4f6e-xsm"));
        var pine=new SerializedEntity(source.entity.EntityId,"Pine");
        var beaver=new SerializedEntity(workerId,"Worker");
        world.AddEntity(pine);
        world.AddEntity(beaver);
        var saver=new EntitySaver(pine);
        source.plant.Save(saver);
        source.wood.Save(saver);
        source.correction.Save(saver);
        var workerSaver=new EntitySaver(beaver);
        source.worker.Save(workerSaver);
        source.carrier.Save(workerSaver);
        // Unity's Json.NET lacks the one-argument JToken.WriteTo used by the
        // stream writer. Use the game's string overload in the editor.
        // NativePlantWorldTests exercises the game stream path separately.
        var serialize=typeof(WorldSerializer).GetMethod("SerializeSave",BindingFlags.Static|BindingFlags.NonPublic);
        var data=(SerializedObject)serialize.Invoke(null,new object[]{world});
        using var writer=new StreamWriter(new FileStream(file,FileMode.CreateNew));
        writer.Write(new SerializedObjectReaderWriter(null).WriteJson(data));
    }

    private static void Load(string file,Case test,string output)
    {
        using var stream=File.OpenRead(file);
        var world=new WorldSerializer(new SerializedObjectReaderWriter(null)).ReadFromSaveEntryStream(stream);
        var pine=world.Entities().Single(e=>e.TemplateName=="Pine");
        var beaver=world.Entities().Single(e=>e.TemplateName=="Worker");
        using var next=new Pine(pine.Id);
        var loader=new EntityLoader(pine);
        next.wood.Load(loader);
        next.plant.Load(loader);
        next.correction.Load(loader);
        var workerLoader=new EntityLoader(beaver);
        next.worker.Load(workerLoader);
        next.carrier.Load(workerLoader);
        next.correction.PreInitializeEntity();
        next.cut.PostInitializeEntity();
        next.worker.PostInitializeEntity();
        if (output==null)
        {
            Require(next.cuts==0,"Load repeated the cut");
            CheckStock(next,test);
            Debug.Log($"BENCH {test} reloaded stump cargo={Logs(test)} cuts={next.cuts}");
            return;
        }

        Require(next.wood.Reservable.Reserved && ReferenceEquals(next.worker.ReservedYielder,next.wood) &&
            next.plant.IsDead==(test!=Case.Control) && next.wood.Yield.Amount==Logs(test) &&
            next.cuts==0 && next.pile.TotalAmountInStock==0 && !next.carrier.IsCarrying,
            "Saved standing state or named worker reservation did not survive");
        int completions=0;
        next.worker.YieldReservationCompleted+=(_,_)=>completions++;
        next.worker.CompleteReservation();
        Require(next.cuts==1 && completions==1 && next.block.Overridable,"Expected one native cut and stump");
        CheckStock(next,test);
        Save(next,beaver.Id,output);
        Debug.Log($"BENCH {test} carried={Logs(test)} cuts={next.cuts} loose={next.pile.TotalAmountInStock} reserved={next.wood.Reservable.Reserved}");
    }

    private static void CheckStock(Pine pine,Case test)
    {
        var cargo=pine.carrier.CarriedGood.GoodAmount;
        Require(cargo.GoodId=="Log" && cargo.Amount==Logs(test) && pine.carrier.IsCarrying &&
            pine.pile.TotalAmountInStock==0 && pine.wood.IsYieldRemoved && !pine.wood.Reservable.Reserved &&
            !pine.worker.HasReservedYielder && pine.plant.IsDead,"Worker, stump or stack conservation failure");
    }

    private static void CheckSapling()
    {
        using var pine=new Pine(Guid.NewGuid(),false);
        pine.plant.Die();
        StandingSalvage.Damage(pine.entity,110);
        Require(!pine.wood.Enabled && pine.wood.Yield.Amount==0 && pine.cuts==0 &&
            pine.pile.TotalAmountInStock==0 && TimberbornYieldContract.Instance.Current(pine.wood).Amount==2,
            "Immature pine produced salvage or lost dormant stock");
        Debug.Log("BENCH sapling no harvest");
    }

    public static void Run()
    {
        string directory=Environment.GetEnvironmentVariable("PLANT_OUTPUT");
        string phase=Environment.GetEnvironmentVariable("PLANT_PHASE");
        if (phase=="save") CheckSapling();
        foreach (Case test in Enum.GetValues(typeof(Case)))
        {
            string standing=Path.Combine(directory,test+".json");
            string cut=Path.Combine(directory,test+"-cut.json");
            switch (phase)
            {
                case "save": Prepare(standing,test); break;
                case "load": Load(standing,test,cut); break;
                case "verify": Load(cut,test,null); break;
                default: throw new ArgumentException("Expected save, load or verify");
            }
        }
        Debug.Log($"BENCH complete {phase}");
    }
}
