using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.TemplateSystem;
using Timberborn.WorldPersistence;
using Timberborn.WorldSerialization;
using UnityEngine;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Resources;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// One station visit at a time. The crew and both ends have independent
// native inventories. There is no persisted position counter or water ledger.
internal sealed class BrigadeBench : IDisposable
{
    internal sealed class Store : IDisposable
    {
        private readonly GameObject host;
        private readonly EntityComponent owner = Empty<EntityComponent>();
        internal readonly Inventory Items = Empty<Inventory>();
        internal int Water => Items.AmountInStock("Water");
        internal Store(string name, SerializedEntity saved = null)
        {
            host = new GameObject(name);
            Set(owner, "<EntityId>k__BackingField", saved?.Id ?? Guid.NewGuid());
            SetState(owner, "_entityState", "Initialized");
            Bind(host, owner, new TemplateSpec { TemplateName = name }, Items, new Inventories());
            ConfigureStorage(Items, Goods("Water"), "Water", name, 30);
            if (saved != null) Items.Load(new EntityLoader(saved));
        }
        internal SerializedEntity Save()
        {
            var data = new SerializedEntity(owner.EntityId, host.name);
            Items.Save(new EntitySaver(data));
            return data;
        }
        public void Dispose() => UnityEngine.Object.DestroyImmediate(host);
    }

    private readonly Store supply, receiver;
    private readonly WaterCarrier[] workers;
    private readonly NativeResourceCoordinator resources = new();
    private readonly int reserve;
    private BrigadeBench(string file, int reserve)
    {
        this.reserve = reserve;
        var saved = file == null ? Array.Empty<SerializedEntity>() : ReadWorld(file).Entities().ToArray();
        supply = new Store("Supply", saved.SingleOrDefault(e => e.TemplateName == "Supply"));
        receiver = new Store("Receiver", saved.SingleOrDefault(e => e.TemplateName == "Receiver"));
        var crew = saved.Where(e => e.TemplateName == "Warden").ToArray();
        Require(file == null || (saved.Length == 5 && crew.Length == 3), "Incomplete brigade save");
        workers = Enumerable.Range(0, 3).Select(i => new WaterCarrier(resources, file == null ? null : crew[i])).ToArray();
        if (file == null) supply.Items.GiveProduced(new GoodAmount("Water", 30));
        Check();
    }

    private void Check()
    {
        resources.ThrowIfSaveUnsafe();
        Require(workers.All(w => !w.Hands.IsCarrying && !w.Reserver.HasReservedCapacity && !w.Reserver.HasReservedStock &&
            w.Bucket.ReservedCapacity("Water") == 0 && w.Stock is 0 or 1), "Stale reservation or unexpected cargo");
        Require(supply.Water >= reserve && supply.Items.UnreservedAmountInStock("Water") == supply.Water &&
            receiver.Items.ReservedCapacity("Water") == 0 && supply.Items.ReservedCapacity("Water") == 0 &&
            supply.Water + receiver.Water + workers.Sum(w => w.Stock) == 30, "Water budget changed");
    }

    private void Step()
    {
        // A recipient must have freed its previous unit before a pass.
        if (workers[2].Stock == 1) workers[2].Pass(receiver.Items);
        for (int i = 1; i >= 0; i--) if (workers[i].Stock == 1) workers[i].Pass(workers[i + 1].Bucket);
        if (supply.Water > reserve)
        {
            var first = workers[0];
            first.Reserver.ReserveExactStockAmount(supply.Items, WardenEquipment.Bucket);
            Require(first.Equipment.TryFill(supply.Items, first.Reserver), "Tank pickup rejected");
        }
        Check();
    }

    private void Record(TextWriter log)
    {
        Check();
        log.WriteLine($"{supply.Water},{workers[0].Stock},{workers[1].Stock},{workers[2].Stock},{receiver.Water}");
    }

    private void Save(string path)
    {
        Check();
        WriteWorld(path, supply.Save(), receiver.Save(), workers[0].Save(), workers[1].Save(), workers[2].Save());
    }

    internal static void Run(string phase, string directory)
    {
        string partial = Path.Combine(directory, "brigade.json");
        if (phase == "save")
        {
            using var start = new BrigadeBench(null, 0);
            using var log = File.CreateText(Path.Combine(directory, "brigade.csv"));
            start.Record(log);
            for (int i = 0; i < 15; i++)
            {
                start.Step();
                start.Record(log);
            }
            Require(start.supply.Water == 15 && start.receiver.Water == 12 && start.workers.All(w => w.Stock == 1),
                "Expected three full buckets at interruption");
            start.Save(partial);
            Debug.Log("BENCH interrupted supply=15 buckets=3 received=12");
            return;
        }

        foreach (var (name, keep, final) in new[] { ("finish", 0, 30), ("protect", 10, 20), ("recall", 0, 12) })
        {
            string output = Path.Combine(directory, name + ".json");
            using var branch = new BrigadeBench(phase == "load" ? partial : output, keep);
            if (phase == "load")
            {
                using var log = File.CreateText(Path.Combine(directory, name + ".csv"));
                branch.Record(log);
                if (name == "recall")
                {
                    foreach (var worker in branch.workers)
                    {
                        worker.Pass(branch.supply.Items);
                        branch.Record(log);
                    }
                }
                else
                {
                    for (int i = 0; i < final - 12; i++)
                    {
                        branch.Step();
                        branch.Record(log);
                    }
                }
                branch.Save(output);
            }
            branch.Check();
            Require(branch.supply.Water == 30 - final && branch.receiver.Water == final &&
                branch.workers.All(w => w.Stock == 0), "Final brigade balance changed");
            Debug.Log($"BENCH {phase} {name} supply={branch.supply.Water} buckets=0 received={branch.receiver.Water}");
        }
    }

    public void Dispose()
    {
        foreach (var worker in workers) worker.Dispose();
        supply.Dispose();
        receiver.Dispose();
    }
}
