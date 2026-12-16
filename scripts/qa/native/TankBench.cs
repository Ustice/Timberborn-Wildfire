using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using Timberborn.Stockpiles;
using Timberborn.TemplateSystem;
using UnityEngine;
using Wildfire.Core;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Persistence;
using Wildfire.Timberborn.FireSafety;
using Wildfire.Timberborn.Runtime;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

// Drive real inventory reservations and the owned withdrawal path with supplied fire damage.
internal static class TankBench
{
    // The template factory normally caches negative component lookups too.
    private static readonly Type[] OtherRoles = {
        typeof(global::Timberborn.SimpleOutputBuildings.SimpleOutputInventory),
        typeof(global::Timberborn.GoodStackSystem.GoodStack), typeof(global::Timberborn.Reproduction.BreedingPod),
        typeof(global::Timberborn.GoodConsumingBuildingSystem.GoodConsumingBuilding),
        typeof(global::Timberborn.Workshops.Manufactory), typeof(global::Timberborn.RecoveredGoodSystem.RecoveredGoodStack),
        typeof(Wildfire.Timberborn.FireResponse.WardenStation), typeof(Wildfire.Timberborn.Ash.FertileAshOutput),
        typeof(Wildfire.Timberborn.Ash.SoapDish), typeof(global::Timberborn.ConstructionSites.ConstructionSite)
    };

    internal static void Run()
    {
        Check("SmallTank.Folktails", "WildfireSunflowerOil", 1);
        Check("LargeTank.IronTeeth", "CanolaOil", 1);
        Check("MediumTank.Folktails", "Biofuel", 2);
        Check("SmallTank.IronTeeth", "Water", 0);
    }

    private static void Check(string template, string good, int cost)
    {
        var host = new GameObject(template);
        var warning = new SelectedStockWarnings();
        try
        {
            var registry = new EntityRegistry();
            var entity = Empty<EntityComponent>();
            Set(entity, "<EntityId>k__BackingField", Guid.NewGuid());
            SetState(entity, "_entityState", "Initialized");
            var inventory = Empty<Inventory>();
            var store = Empty<Stockpile>();
            BindWithLookups(host, OtherRoles, entity, inventory, new Inventories(), store, new TemplateSpec { TemplateName = template });
            Set(store, "<Inventory>k__BackingField", inventory);
            ConfigureStorage(inventory, Goods(good), StorableGood.CreateGiveableAndTakeable(good), "Stockpile", 30);
            registry.AddEntity(entity);
            var declaration = TimberbornNativeInventoryRoles.Capture(entity).Single().Declaration;
            string instance = template + "(Clone)";
            var witness = new OwnedNativeDefinitionWitness(entity.EntityId, instance, TimberbornInitialBodyShape.Stockpile,
                TimberbornBurnableCatalog.Default.Lookup(instance), [new(0, 0, 0)], [], [], [declaration]);
            var owner = TimberbornOwnedStorageRegistration.FromWitness(witness);
            Require(owner.IsTank, "Saved tank instance was not recognized");
            var flares = new List<OilFlare>();
            var sink = new TimberbornOwnedStorageBurnSink(new TimberbornOwnedStorageInventoryApi(registry),
                NullTimberbornStoredGoodHazardConsequenceSink.Instance, TimberbornResourceFuelCatalog.Default,
                _ => owner) { Flare = flares.Add };
            var one = new GoodAmount(good, 1);
            warning.Watch(entity);
            Require(warning.Read().Length == 0, "Empty tank warned");
            inventory.GiveExisting(one);
            Require(warning.Dirty, "Missed a tank delivery");
            inventory.ReserveStock(one);
            Require(cost == 0 ? warning.Read().Length == 0 : warning.Read().Single().Key == "Wildfire.Stock.OilTank",
                "Wrong tank warning for reserved stock");
            Burn(4, 2, 0);
            Require(flares.Count == 0 && inventory.AmountInStock(good) == 1, "Burned reserved cargo");
            inventory.UnreserveStock(one);
            if (cost == 2)
            {
                Burn(5, 2, 0);
                Require(flares.Count == 0, "Flared on partial fuel credit");
            }
            Burn(6, 3, cost == 0 ? 0 : 1);
            Burn(7, 4, 0);
            Require(inventory.AmountInStock(good) == (cost == 0 ? 1 : 0), "Wrong remaining tank contents");
            Require(cost == 0 ? flares.Count == 0 : flares.Single() == new OilFlare(3, 1), "Wrong flare origin");
            Require((cost == 0 || warning.Dirty) && warning.Read().Length == 0, "Stale oil warning");
            Debug.Log($"BENCH tank {template} {good} paid flares={flares.Count}");

            void Burn(uint tick, int cell, int expected)
            {
                var delta = new CellDelta(cell, PackedCell.Pack(3, 10, 3, 0, 1, 3), PackedCell.Pack(2, 10, 3, 0, 1, 3), 1, 1);
                var decision = new TimberbornOwnedBurnDecision(TimberbornFireCellDeltaDecision.FromDelta(delta),
                    entity.EntityId, owner.TargetKey, owner.Family);
                var effects = sink.ApplyOwnedConsequences(tick, new[] { decision });
                Require(effects.DestroyedItems == expected && effects.LossCell == (expected > 0 ? cell : (int?)null) &&
                        effects.ExplosiveBlasts == 0 && effects.ContaminationPulseCells == 0,
                    $"Wrong tank loss for {good} at {tick}: {effects}");
            }
        }
        finally
        {
            warning.Clear();
            UnityEngine.Object.DestroyImmediate(host);
        }
    }
}
