using System.Collections.Immutable;
using Timberborn.Buildings;
using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.Goods;
using Timberborn.InventorySystem;
using UnityEngine;
using Wildfire.Timberborn.Mapping;
using Wildfire.Timberborn.Runtime;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class ConstructionBench
{
    internal static void Run()
    {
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
            bool Matches() => TimberbornInitialWorldProjectionProvider.MatchesSite(owner, building, site, body, [binding]);
            Require(Matches(), "Simple construction stock could not be verified");
            Require(!TimberbornInitialWorldProjectionProvider.MatchesSite(default, building, site, body, [binding]),
                "A missing component cache cannot establish ownership");
            Require(!TimberbornInitialWorldProjectionProvider.MatchesSite(owner, building, site, body, [binding, binding]),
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
}
