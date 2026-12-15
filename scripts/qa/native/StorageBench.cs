using Timberborn.BlockSystem;
using Timberborn.Emptying;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.Hauling;
using Timberborn.InventorySystem;
using Timberborn.StatusSystem;
using Timberborn.StockpilePrioritySystem;
using Timberborn.TemplateSystem;
using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using UnityEngine;
using Wildfire.Timberborn.Compatibility;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Native storage preferences on synthetic components. This does not delete
// a building or infer that an occupied stockpile is safe to replace.
internal sealed class StorageBench : IDisposable
{
    private readonly GameObject host = new("Storage");
    private readonly BlockObject block = Empty<BlockObject>();
    private readonly IPersistentEntity[] components;

    private StorageBench(string good)
    {
        var item = good ?? "Water";
        var goods = Goods(item);
        var inventory = Empty<Inventory>();
        var allower = new SingleGoodAllower(new SerializedGoodValueSerializer(goods));
        var hauling = new HaulPrioritizable();
        var empty = new Emptiable(null);
        // Normally created by Awake using the localized text and icon.
        Set(empty, "_emptyStatusToggle", StatusToggle.CreatePriorityStatus("Empty", "Empty"));
        var obtain = new GoodObtainer();
        var supply = new GoodSupplier();
        var priority = new StockpilePriority();
        Bind(host, block, allower, hauling, empty, obtain, supply, priority,
            inventory, new Inventories(), Empty<EntityComponent>(), new TemplateSpec { TemplateName = "Storage" });
        ConfigureStorage(inventory, goods, StorableGood.CreateGiveableAndTakeable(item), "Stockpile", 30);
        allower.Initialize(inventory);
        Require(inventory.Takes(item), "Fixture cannot receive the selected good");
        priority.Awake();
        components = new IPersistentEntity[] { allower, hauling, empty, obtain, supply };
    }

    internal static void Run(string phase, string directory)
    {
        if (phase == "verify") return;
        string path = Path.Combine(directory, "storage.json");
        var records = phase == "save" ? new List<SerializedEntity>() : ReadWorld(path).Entities().ToList();
        int count = 0;
        foreach (var good in new[] { "Water", "Log", "Gear", null })
        foreach (bool prioritize in new[] { false, true })
        foreach (TimberbornRebuildStorageMode mode in Enum.GetValues(typeof(TimberbornRebuildStorageMode)))
        {
            string name = $"Storage-{good ?? "unset"}-{prioritize}-{mode}";
            var expected = new TimberbornRebuildStorageSettings(good, prioritize, mode);
            using var store = new StorageBench(good);
            if (phase == "save")
            {
                expected.ApplyTo(store.block);
                var record = new SerializedEntity(Guid.NewGuid(), name);
                var saver = new EntitySaver(record);
                foreach (var component in store.components) component.Save(saver);
                records.Add(record);
            }
            else
            {
                var loader = new EntityLoader(records.Single(row => row.TemplateName == name));
                foreach (var component in store.components) component.Load(loader);
            }
            var actual = TimberbornRebuildStorageSettings.Capture(store.block);
            Require(actual == expected, $"Lost {name} on {phase}, got {actual}");
            count++;
        }
        Require(count == 32 && records.Count == count, "Unexpected storage settings matrix");
        if (phase == "save") WriteWorld(path, records.ToArray());
        Debug.Log($"BENCH {phase} matched {count} storage settings");
    }

    public void Dispose() => UnityEngine.Object.DestroyImmediate(host);
}
