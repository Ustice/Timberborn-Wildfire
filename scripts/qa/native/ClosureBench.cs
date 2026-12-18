using System.Reflection;
using Timberborn.BaseComponentSystem;
using Timberborn.BlockingSystem;
using Timberborn.Buildings;
using Timberborn.EntitySystem;
using Timberborn.StatusSystem;
using Timberborn.TemplateSystem;
using UnityEngine;
using Wildfire.Timberborn.Consequences;
using Wildfire.Timberborn.FireSafety;
using static Wildfire.Research.NativeBench;

namespace Wildfire.Research;

internal static class ClosureBench
{
    internal static void Run()
    {
        var host = new GameObject("Closure");
        try
        {
            var entity = Empty<EntityComponent>();
            Set(entity, "<EntityId>k__BackingField", Guid.NewGuid());
            SetState(entity, "_entityState", "Initialized");
            var building = Empty<Building>();
            var first = new BlockableObject();
            var status = Empty<OwnedStructureFireStatus>();
            Set(status, "_danger", StatusToggle.CreatePriorityStatus("Hot", "Hot"));
            Set(status, "_damage", StatusToggle.CreatePriorityStatus("Damage", "Damage"));
            BindWithLookups(host, new[] { typeof(global::Timberborn.BlockSystem.BlockObject) },
                entity, building, first, status, new TemplateSpec { TemplateName = "Closure" });

            var registry = new EntityRegistry();
            registry.AddEntity(entity);
            var api = new TimberbornOwnedStructureClosureApi(registry);
            TimberbornOwnedStructureClosureResult Apply(bool hot) =>
                api.Synchronize(new[] { new TimberbornOwnedStructureClosure(entity.EntityId, false, hot) });

            Require(Apply(false).Open == 1, "Cold building is unavailable");
            var captured = status.ClosureComponents;
            Require(captured is not null && captured.Matches(entity, status), "No native closure link");
            Require(Apply(false).Open == 1 && ReferenceEquals(captured, status.ClosureComponents),
                "Rebuilt an unchanged closure link");

            // Replace the blocker in place without changing list length or
            // component type. Only the replacement may receive the fire token.
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var cache = typeof(BaseComponent).GetField("_componentCache", flags).GetValue(entity);
            var components = (List<object>)cache.GetType().GetField("_components", flags).GetValue(cache);
            var next = new BlockableObject();
            Set(next, "_componentCache", cache);
            components[components.IndexOf(first)] = next;
            Require(!captured.Matches(entity, status), "Accepted a replaced blocker");
            Require(Apply(true).Closed == 1 && first.IsUnblocked && !next.IsUnblocked && status.Matches(false, true),
                "Closure missed its replacement blocker");
            Require(Apply(false).Open == 1 && next.IsUnblocked && status.Matches(false, false),
                "Reopening retained the fire block");

            var current = status.ClosureComponents;
            Bind(host, building);
            Require(!current.Matches(entity, status), "Accepted a building linked to another cache");
            registry.RemoveEntity(entity);
            Require(Apply(true).Unavailable == 1 && next.IsUnblocked, "Closed a deleted entity");
            Debug.Log("BENCH closure preflight, replaced blocker, reopening, changed cache and removal");
        }
        finally { UnityEngine.Object.DestroyImmediate(host); }
    }
}
