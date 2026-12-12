using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using Timberborn.Characters;
using Timberborn.EntitySystem;
using Timberborn.GameDistricts;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.MortalSystem;
using UnityEngine;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal sealed class WaterCarrier : IDisposable
{
    private readonly GameObject host = new("Water carrier");
    private readonly Inventory bucket = Empty<Inventory>();
    private readonly WardenEquipment equipment;
    internal int Stock => bucket.AmountInStock("Water");
    internal int Loads { get; private set; }

    private readonly EntityComponent owner = Empty<EntityComponent>();

    internal WaterCarrier(NativeResourceCoordinator resources, SerializedEntity saved = null)
    {
        SetState(owner, "_entityState", "Initialized");
        Set(owner, "<EntityId>k__BackingField", saved?.Id ?? Guid.NewGuid());
        var goods = Goods("Water");
        var serializer = new GoodAmountSerializer(new SerializedGoodValueSerializer(goods));
        foreach (string field in new[] { "_storage", "_reservedStock", "_reservedCapacity" })
            Set(bucket, field, new GoodRegistry());
        Set(bucket, "_allowedGoods", new StorableGoodRegistry());
        Set(bucket, "_goodRegistryValueSerializer", new GoodRegistryValueSerializer(serializer));
        equipment = new WardenEquipment(resources);
        var character = Empty<Character>();
        Set(character, "<Alive>k__BackingField", true);
        var mortal = Empty<Mortal>();
        Set(mortal, "_character", character);
        Bind(host, owner, bucket, new Inventories(), mortal, Empty<Citizen>(), character, equipment);
        var initializer = new InventoryInitializerFactory(goods).Create(bucket, 1, "Wildfire.WardenEquipment");
        initializer.AddAllowedGood(new StorableGoodAmount(StorableGood.CreateAsGivable("Water"), 1));
        initializer.Initialize();
        bucket.Enable();
        equipment.InitializeInventory(bucket);
        equipment.Awake();
        if (saved != null) bucket.Load(new EntityLoader(saved));
    }

    internal SerializedEntity Save()
    {
        var saved = new SerializedEntity(owner.EntityId, "Warden");
        bucket.Save(new EntitySaver(saved));
        return saved;
    }

    internal NaturalWaterFillResult Fill(TimberbornNaturalWaterSource source) =>
        equipment.TryFillFromNaturalSource(source, () => { }, () => Loads++);

    public void Dispose() => UnityEngine.Object.DestroyImmediate(host);
}
