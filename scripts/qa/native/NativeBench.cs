using Timberborn.TooltipSystem;
using Timberborn.Localization;
using System.Reflection;
using System.Runtime.Serialization;
using Timberborn.BaseComponentSystem;
using Timberborn.EntitySystem;
using Timberborn.WorldSerialization;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.SerializationSystem;
using Timberborn.WorldPersistence;
using UnityEngine;

namespace Wildfire.Research;

public static class NativeBench
{
    internal static ITooltipRegistrar Tips(ILoc words)
    {
        var assembly = typeof(ITooltipRegistrar).Assembly;
        var tooltip = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(
            assembly.GetType("Timberborn.TooltipSystem.Tooltip", true));
        return (ITooltipRegistrar)Activator.CreateInstance(assembly.GetType("Timberborn.TooltipSystem.TooltipRegistrar", true),
            tooltip, words, null, null, null);
    }

    public static void Run()
    {
        // Each phase starts in a fresh editor. Reject an unexpected preloaded
        // assembly even if the files copied beside the harness are correct.
        string build = Path.GetDirectoryName(typeof(NativeBench).Assembly.Location);
        foreach (var assembly in new[] { typeof(Core.PackedCell).Assembly, typeof(Timberborn.FireBell.BorrowedDutyExecutor).Assembly })
            Require(assembly.Location == Path.Combine(build, assembly.GetName().Name + ".dll"),
                "Unexpected assembly source for " + assembly.GetName().Name);
        string phase = Environment.GetEnvironmentVariable("NATIVE_PHASE");
        string directory = Environment.GetEnvironmentVariable("NATIVE_OUTPUT");
        if (phase == "street")
        {
            BucketWalkBench.Crossings(directory);
            Debug.Log("BENCH complete street");
            return;
        }
        StorageBench.Run(phase, directory);
        PlantBench.Run(phase, directory);
        if (phase == "save")
        {
            WalkBench.Run();
            AshWalkBench.Run();
            CourseBench.Run(directory);
            PondBench.Run(directory);
            WorkBench.Run();
            FertilizerBench.Run();
            FertilizerAreaBench.Run();
            IgnitionBench.Run();
            AlertBench.Run();
            BurnRangeBench.Run();
            BurnMapBench.Run();
            FieldViewBench.Run();
            if (Environment.GetEnvironmentVariable("SCORCH_PACKAGE") is { Length: > 0 } package) ScorchBench.Run(package);
            StockWarningBench.Run();
            ConstructionBench.Run();
            ClosureBench.Run();
            InventoryRoleBench.Run();
            TankBench.Run();
            VolunteerBench.Run();
            GearBench.Run();
            SprayBench.Run();
            AudioBench.Run();
            if (Environment.GetEnvironmentVariable("WILDFIRE_QA_SKIRT") is string sample) SkirtBench.Run(sample);
        }
        WardenWalkBench.Run(phase, directory);
        BucketWalkBench.Run(phase, directory);
        WaterBench.Run(phase, directory);
        CarryBench.Run(phase, directory);
        if (phase != "save") RelayBench.Run(phase, directory);
        BrigadeBench.Run(phase, directory);
        Debug.Log($"BENCH complete {phase}");
    }

    internal static IGoodService Goods(params string[] ids)
    {
        var goods = (IGoodService)FormatterServices.GetUninitializedObject(typeof(GoodAmount).Assembly.GetType("Timberborn.Goods.GoodService", true));
        Set(goods, "_goodSpecsById", ids.ToDictionary(id => id, id => new GoodSpec { Id = id }));
        return goods;
    }

    internal static void ConfigureStorage(Inventory bucket, IGoodService goods, string good, string name, int capacity = 1) =>
        ConfigureStorage(bucket, goods, StorableGood.CreateAsGivable(good), name, capacity);

    internal static void ConfigureStorage(Inventory bucket, IGoodService goods, StorableGood good, string name, int capacity = 1)
    {
        PrepareStorage(bucket, goods);
        var initializer = new InventoryInitializerFactory(goods).Create(bucket, capacity, name);
        initializer.AddAllowedGood(new StorableGoodAmount(good, capacity));
        initializer.Initialize();
        bucket.Enable();
    }

    internal static void PrepareStorage(Inventory bucket, IGoodService goods)
    {
        var serializer = new GoodAmountSerializer(new SerializedGoodValueSerializer(goods));
        foreach (string field in new[] { "_storage", "_reservedStock", "_reservedCapacity" })
            Set(bucket, field, new GoodRegistry());
        Set(bucket, "_allowedGoods", new StorableGoodRegistry());
        Set(bucket, "_goodRegistryValueSerializer", new GoodRegistryValueSerializer(serializer));
    }

    internal static SerializedWorld ReadWorld(string file)
    {
        using var stream = File.OpenRead(file);
        return new WorldSerializer(new SerializedObjectReaderWriter(null)).ReadFromSaveEntryStream(stream);
    }

    internal static void WriteWorld(string file, params SerializedEntity[] entities)
    {
        var world = new SerializedWorld(global::Timberborn.Versioning.Version.Create("1.1.2.9-2ca4f6e-xsm"));
        foreach (var entity in entities) world.AddEntity(entity);
        // Unity's Json.NET lacks the one-argument JToken.WriteTo used by the
        // stream writer. Use the game's string overload in the editor.
        // NativePlantWorldTests exercises the game stream path separately.
        var serialize = typeof(WorldSerializer).GetMethod("SerializeSave", BindingFlags.Static | BindingFlags.NonPublic);
        var data = (SerializedObject)serialize.Invoke(null, new object[] { world });
        using var writer = new StreamWriter(new FileStream(file, FileMode.CreateNew));
        writer.Write(new SerializedObjectReaderWriter(null).WriteJson(data));
    }

    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    internal static T Empty<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    internal static void SetState(object owner, string field, string value)
    {
        var type = owner.GetType().GetField(field, Private).FieldType;
        Set(owner, field, Enum.Parse(type, value));
    }

    internal static void Set(object holder, string name, object value)
    {
        var field = holder.GetType().GetField(name, Private) ?? typeof(BaseComponent).GetField(name, Private);
        if (field == null) throw new MissingFieldException(holder.GetType().FullName, name);
        field.SetValue(holder, value);
    }
    internal static void Bind(GameObject host, params object[] parts) => BindWithLookups(host, Array.Empty<Type>(), parts);

    internal static void BindWithLookups(GameObject host, Type[] missing, params object[] parts)
    {
        // Keep Timberborn's real type lookup and Unity object liveness. Only
        // the cached associations normally built by the template factory are
        // supplied here. The fixture has no settlement or job scheduler.
        var assembly = typeof(BaseComponent).Assembly;
        var cacheType = assembly.GetType("Timberborn.BaseComponentSystem.ComponentCache", true);
        object cache = FormatterServices.GetUninitializedObject(cacheType);
        Set(cache, "<CachedGameObject>k__BackingField", host);
        Set(cache, "<CachedTransform>k__BackingField", host.transform);
        Set(cache, "_components", parts.ToList());
        var map = Activator.CreateInstance(assembly.GetType("Timberborn.BaseComponentSystem.TypeIndexMap", true));
        var list = cacheType.GetProperty("AllComponents").GetValue(cache);
        var lookups = new[] {
            typeof(INamedComponent), typeof(IPersistentEntity), typeof(IPostLoadableEntity),
            typeof(global::Timberborn.BehaviorSystem.IExecutor), typeof(global::Timberborn.BehaviorSystem.Behavior),
            typeof(global::Timberborn.WorkSystem.WorkplaceBehavior),
            typeof(global::Timberborn.CharacterMovementSystem.IMovementSpeedAffector),
            typeof(global::Timberborn.WalkingSystem.WalkerSpeedManager),
            typeof(global::Timberborn.WalkingSystem.IWaterPenaltyModifier),
            typeof(global::Wildfire.Timberborn.Fertilizer.FertilizerSatchel),
            typeof(global::Wildfire.Timberborn.FireBell.FireBellStation),
            typeof(global::Wildfire.Timberborn.Mist.MistTower),
            typeof(global::Wildfire.Timberborn.FireResponse.WardenExecutor),
            typeof(global::Wildfire.Timberborn.FireBell.BorrowedDutyWorkplaceBehavior)
        };
        foreach (var type in parts.Select(c => c.GetType()).Concat(lookups).Concat(missing).Distinct())
            map.GetType().GetMethod("CacheType").MakeGenericMethod(type).Invoke(map, new[] { list });
        Set(cache, "_typeIndexMap", map);
        foreach (var part in parts.OfType<BaseComponent>()) Set(part, "_componentCache", cache);
    }
    internal static void Require(bool result, string message)
    {
        if (!result) throw new InvalidDataException(message);
    }
}
