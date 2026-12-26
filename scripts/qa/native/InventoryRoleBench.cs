using Timberborn.ConstructionSites;
using Timberborn.EntitySystem;
using Timberborn.GoodConsumingBuildingSystem;
using Timberborn.GoodStackSystem;
using Timberborn.InventorySystem;
using Timberborn.RecoveredGoodSystem;
using Timberborn.Reproduction;
using Timberborn.SimpleOutputBuildings;
using Timberborn.Stockpiles;
using Timberborn.Workshops;
using UnityEngine;
using Wildfire.Timberborn.Ash;
using Wildfire.Timberborn.FireBell;
using Wildfire.Timberborn.FireResponse;
using Wildfire.Timberborn.Mist;
using Wildfire.Timberborn.Runtime;
using static Wildfire.Research.NativeBench;
using Role = Wildfire.Timberborn.Mapping.TimberbornNativeInventoryRole;

namespace Wildfire.Research;

// Supply the template cache, including negative lookups, for one owner at a time.
// No storage is initialized. Discovery and revalidation must not read stock.
internal static class InventoryRoleBench
{
    private static readonly (Role Role, Type Owner, string Property)[] Cases =
    [
        (Role.Stockpile, typeof(Stockpile), "Inventory"),
        (Role.SimpleOutput, typeof(SimpleOutputInventory), "Inventory"),
        (Role.GoodStack, typeof(GoodStack), "Inventory"),
        (Role.Manufactory, typeof(Manufactory), "Inventory"),
        (Role.RecoveredGoodStack, typeof(RecoveredGoodStack), "Inventory"),
        (Role.WardenStation, typeof(WardenStation), "Inventory"),
        (Role.FertileAshOutput, typeof(FertileAshOutput), "Inventory"),
        (Role.ConstructionSite, typeof(ConstructionSite), "Inventory"),
        (Role.BreedingPod, typeof(BreedingPod), "Inventory"),
        (Role.SoapDish, typeof(SoapDish), "Inventory"),
        (Role.GoodConsumingBuilding, typeof(GoodConsumingBuilding), "Inventory"),
        (Role.BucketReturns, typeof(FireBellStation), "Returns"),
        (Role.MistWater, typeof(MistTower), "Tank")
    ];

    internal static readonly Type[] Lookups = Cases.Select(test => test.Owner).Append(typeof(Inventory)).ToArray();

    internal static void Run()
    {
        Require(Cases.Select(test => test.Role).SequenceEqual(Enum.GetValues(typeof(Role)).Cast<Role>()),
            "Native inventory coverage must include every saved role in order");
        foreach (var (role, type, property) in Cases)
        {
            var host = new GameObject(role.ToString());
            try
            {
                var entity = Empty<EntityComponent>();
                var inventory = Empty<Inventory>();
                var owner = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
                BindWithLookups(host, Lookups, entity, inventory, owner);
                Set(inventory, "<ComponentName>k__BackingField", "Store");
                void Assign(Inventory value) => Set(owner, $"<{property}>k__BackingField", value);
                Assign(inventory);

                var components = NativeListSnapshot<object>.Revision(entity.AllComponents);
                var captured = TimberbornNativeInventoryRoles.Capture(entity);
                var binding = captured.Single();
                Require(binding.Declaration.Role == role && ReferenceEquals(binding.Inventory, inventory),
                    $"Wrong native role for {type.Name}");
                var scratch = new List<Inventory>();
                void Check(bool expected, string state)
                {
                    bool retained = TimberbornNativeInventoryRoles.Matches(entity, captured, components, scratch);
                    Require(retained == expected && scratch.Count == 0, $"Wrong retained {role} result for {state}");
                    bool full = TimberbornNativeInventoryRoles.Matches(entity, captured, default, scratch);
                    Require(full == expected && scratch.Count == 0, $"Wrong full {role} result for {state}");
                }

                Check(true, "live inventory");
                Assign(null);
                Check(false, "missing inventory");
                Assign(Empty<Inventory>());
                Check(false, "rebound inventory");
                Assign(inventory);
                Set(inventory, "<ComponentName>k__BackingField", "Changed");
                Check(false, "renamed inventory");
                Set(inventory, "<ComponentName>k__BackingField", "Store");
                Check(true, "restored inventory");
                BindWithLookups(host, Lookups, entity, inventory, owner, Empty<Inventory>());
                Check(false, "new unclaimed inventory");

                // A broken owner joining an empty body still claims a role.
                BindWithLookups(host, Lookups, entity);
                var emptyComponents = NativeListSnapshot<object>.Revision(entity.AllComponents);
                var empty = TimberbornNativeInventoryRoles.Capture(entity);
                Assign(null);
                BindWithLookups(host, Lookups, entity, owner);
                Require(!TimberbornNativeInventoryRoles.Matches(entity, empty, emptyComponents, scratch),
                    $"Lost {role} when both the inventory and its property were missing");
            }
            finally { UnityEngine.Object.DestroyImmediate(host); }
        }
        Debug.Log($"BENCH matched and rebound {Cases.Length} native inventory roles");
    }
}
