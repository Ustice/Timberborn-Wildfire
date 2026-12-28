using System.Collections.Immutable;
using Timberborn.Buildings;
using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.GoodStackSystem;
using Timberborn.InventorySystem;
using Timberborn.Stockpiles;
using UnityEngine;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Runtime;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class ConstructionBench
{
    internal static void Run()
    {
        ConstructionSafetyBench.Run();
        CheckSharedLiveness();
        CheckWorkingStock();
        var host = new GameObject("Platform");
        try
        {
            var entity = Empty<EntityComponent>();
            var building = Empty<Building>();
            var site = Empty<ConstructionSite>();
            var inventory = Empty<Inventory>();
            Bind(host, entity, building, site, inventory, new Inventories());
            ConfigureStorage(inventory, Goods("Log"), "Log", "Materials", 4);
            Set(site, "<Inventory>k__BackingField", inventory);
            Set(building, "<Spec>k__BackingField", new BuildingSpec
            {
                BuildingCost = ImmutableArray.Create(new GoodAmountSpec { Id = "Log", Amount = 2 })
            });

            var declaration = new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.ConstructionSite, "Materials");
            var body = new TimberbornInitialMaterialBody(Guid.NewGuid(), "Platform.Folktails",
                TimberbornInitialBodyShape.Infrastructure, [new(default, 0)], [], [new(declaration, true, [])], [new("Log", 2)]);
            var binding = new TimberbornDeclaredInventory(declaration, inventory);
            var owner = NativeComponentOwner.SharedCacheOnly(entity);
            var stock = new TimberbornInitialWorldProjectionProvider.SiteStock(building, site, null);
            bool Matches() => stock.Matches(owner, body, [binding]);
            Require(Matches(), "Simple construction stock could not be verified");
            Require(!stock.Matches(default, body, [binding]),
                "A missing component cache cannot establish ownership");
            Require(!stock.Matches(owner, body, [binding, binding]),
                "A second inventory cannot use the site reader");
            var log = new GoodAmount("Log", 1);
            inventory.GiveExisting(log);
            Require(!Matches(), "A delivery did not invalidate the captured stock");
            inventory.TakeExisting(log);
            inventory.Disable();
            Require(!Matches(), "Disabled construction inventory was accepted");
            inventory.Enable();
            Require(Matches(), "The original construction stock should match again");
            Set(site, "<Inventory>k__BackingField", Empty<Inventory>());
            Require(!Matches(), "Rebound construction inventory was accepted");
            Set(site, "<Inventory>k__BackingField", inventory);
            Set(inventory, "<ComponentName>k__BackingField", "Replacement");
            Require(!Matches(), "A changed inventory name was accepted");
            Set(inventory, "<ComponentName>k__BackingField", declaration.ComponentName);
            Require(Matches(), "Construction links should match again");
            Set(building, "<Spec>k__BackingField", new BuildingSpec { BuildingCost = ImmutableArray<GoodAmountSpec>.Empty });
            Require(!Matches(), "Changed construction cost was accepted");
            Debug.Log("BENCH construction delivery, disabled stock, rebinding and changed costs");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    private static void CheckWorkingStock()
    {
        var host = new GameObject("Working stock");
        try
        {
            var entity = Empty<EntityComponent>();
            var building = Empty<Building>();
            var site = Empty<ConstructionSite>();
            var store = Empty<Stockpile>();
            var materials = Empty<Inventory>();
            var output = Empty<Inventory>();
            Bind(host, entity, building, site, store, materials, output, new Inventories());
            ConfigureStorage(materials, Goods("Log"), "Log", "Materials", 4);
            ConfigureStorage(output, Goods("Log"), "Log", "Stockpile", 4);
            Set(site, "<Inventory>k__BackingField", materials);
            Set(store, "<Inventory>k__BackingField", output);
            Set(building, "<Spec>k__BackingField", new BuildingSpec
            {
                BuildingCost = ImmutableArray.Create(new GoodAmountSpec { Id = "Log", Amount = 2 })
            });
            var paid = new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.ConstructionSite, "Materials");
            var working = new TimberbornInventoryDeclaration(TimberbornNativeInventoryRole.Stockpile, "Stockpile");
            var body = new TimberbornInitialMaterialBody(Guid.NewGuid(), "SmallWarehouse.Folktails",
                TimberbornInitialBodyShape.Stockpile, [new(default, 0)], [],
                [new(working, true, []), new(paid, true, [])], [new("Log", 2)]);
            var owner = NativeComponentOwner.SharedCacheOnly(entity);
            var stock = new TimberbornInitialWorldProjectionProvider.SiteStock(building, site, store);
            TimberbornDeclaredInventory[] bindings = [new(working, output), new(paid, materials)];
            bool Matches() => stock.Matches(owner, body, bindings);
            Require(Matches(), "Two-inventory building did not match its capture");
            Require(!stock.Matches(owner, body, [bindings[1]]), "Working inventory was omitted");
            var log = new GoodAmount("Log", 1);
            foreach (var inventory in new[] { output, materials })
            {
                inventory.GiveExisting(log);
                Require(!Matches(), "Changed stock was missed in " + inventory.ComponentName);
                inventory.TakeExisting(log);
                Require(Matches(), "Removing the delivery did not restore the captured stock");
            }
            Set(store, "<Inventory>k__BackingField", materials);
            Require(!Matches(), "Working stock rebound to the construction inventory");
            Debug.Log("BENCH independent working and construction stock, missing role and rebound inventory");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }

    private static void CheckSharedLiveness()
    {
        var host = new GameObject("Shared inventory host");
        var entity = Empty<EntityComponent>();
        var site = Empty<ConstructionSite>();
        var stack = Empty<GoodStack>();
        var stock = Empty<Inventory>();
        try
        {
            Bind(host, entity, site, stack, stock);
            var owner = NativeComponentOwner.SharedCacheOnly(entity);
            Require(owner.Owns(entity) && owner.Owns(site) && owner.Owns(stack) && owner.Owns(stock),
                "The shared component cache did not match");
            Require(entity && site && stack && stock, "A component of a live host was invalid");

            // A different cache can still point at the very same GameObject.
            var other = Empty<Inventory>();
            Bind(host, other);
            Require(other && !owner.Owns(other), "A live inventory from another cache matched");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
        Require(!entity && !site && !stack && !stock, "Liveness differed after destroying the shared host");
    }
}
